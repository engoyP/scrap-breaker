using UnityEngine;

namespace ScrapBreaker
{
    public sealed class ToolController : MonoBehaviour
    {
        public ToolData[] tools;
        public int index;
        public float heat;
        public bool overheated;
        public bool Cutting { get; private set; }
        public ToolData Current => tools[index];
        GameObject[] models;
        float delay, recoil, charge, contactAudio;
        bool drive;

        public void Setup(Transform cameraRoot)
        {
            models = new GameObject[tools.Length];
            for (int i = 0; i < tools.Length; i++)
            {
                models[i] = Instantiate(tools[i].model, cameraRoot, false);
                models[i].SetActive(i == index);
            }
            Pose();
        }

        void Pose()
        {
            var model = models[index].transform;
            model.localPosition = index == 0 ? new Vector3(.31f,-.31f,.58f) : new Vector3(.32f,-.3f,.46f);
            model.localRotation = Quaternion.Euler(index == 0 ? 14 + recoil * 60 - charge * 24 : -6 + recoil * 4,
                                                   -17, index == 0 ? 16 : 0);
        }

        public void SetDriving(bool driving)
        {
            drive = driving;
            models[index].SetActive(!drive);
            Cutting = false;
            charge = 0;
        }

        public void Tick(GameBootstrap game)
        {
            float dt = Time.deltaTime;
            delay -= dt;
            contactAudio -= dt;
            recoil = Mathf.MoveTowards(recoil, 0, dt * 4);
            int slot = index;
            if (Input.GetKeyDown(KeyCode.Alpha1)) slot = 0;
            if (Input.GetKeyDown(KeyCode.Alpha2)) slot = 1;
            if (Input.mouseScrollDelta.y != 0) slot = 1 - index;
            if (slot != index && (slot == 0 || game.Economy.Owns(Upgrade.Saw)))
            {
                models[index].SetActive(false);
                index = slot;
                models[index].SetActive(true);
                charge = 0;
            }
            game.aim.Scan(game.player.view, game.trike, Current.range);
            bool secondary = Input.GetMouseButtonDown(1);
            var part = game.aim.Target;
            bool blocked = part && Current.level < part.data.tier;
            bool push = index == 1 && secondary && delay <= 0 && !overheated;
            bool held = index == 1 && Input.GetMouseButton(0);
            if (blocked && !overheated && (held || push)) game.sound.Hit(part.data.wood, true);
            Cutting = SawHeat.Tick(ref heat, ref overheated, dt, game.Perks.Rank(Perk.Cooling),
                held, push, part && !blocked);
            float damage = 0;
            if (Cutting)
            {
                damage = push ? 85 : Current.damage * dt;
                if (push) delay = .45f;
            }
            else if (index == 0)
            {
                if (Input.GetMouseButton(1)) charge = Mathf.Min(1, charge + dt);
                if (delay <= 0 && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonUp(1)))
                {
                    damage = Current.damage * (1 + .8f * charge);
                    recoil = 1;
                    delay = Current.interval;
                }
                if (!Input.GetMouseButton(1)) charge = 0;
            }
            Pose();
            if (!part || damage <= 0) return;

            if (blocked || contactAudio <= 0)
            {
                game.sound.Hit(part.data.wood, blocked);
                contactAudio = .14f;
            }
            if (blocked) return;
            if (index == 1 && part.data.wood) damage *= 1.3f;
            game.ProgressChanged();
            int count = part.ApplyDamage(Current.level, damage * (1 + game.Perks.Rank(Perk.Power) * .15f));
            if (count > 0) game.Drop(part, count, game.aim.Point);
            if (part.state.hp == 0) game.Break(part);
        }
    }
}
