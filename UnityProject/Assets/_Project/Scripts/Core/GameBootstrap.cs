using System;
using UnityEngine;

namespace ScrapBreaker
{
    public sealed class GameBootstrap : MonoBehaviour
    {
        public FirstPersonController player;
        public ToolController tool;
        public AudioManager sound;
        public DumpTrikeController trike;
        public ShopTerminal terminal;
        public HubUnloadZone platform;
        public ScrapPart[] parts;
        public GameObject[] pickups;
        public PerkData[] cards;
        public ParticleSystem sparks;
        public readonly PlayerStateMachine state = new PlayerStateMachine();
        public readonly InteractionRaycaster aim = new InteractionRaycaster();
        public EconomyManager Economy { get; private set; } = new EconomyManager();
        public PerkDraftSystem Perks { get; private set; } = new PerkDraftSystem();
        public int Cleared { get; private set; }
        public bool AtHub => terminal.Nearby(player.Position);
        public Vector3 Beacon(out string label)
        {
            if (state.Driving)
            {
                label = "卸货坪";
                return platform.transform.position;
            }
            if (Cleared == parts.Length && Economy.bag.count < Economy.bag.capacity &&
                grid.TryNearest(player.Position, out var loose))
            {
                label = "剩余零件";
                return loose;
            }
            if (Cleared == parts.Length && Economy.bag.count == 0 && Economy.cargo.count > 0)
            {
                label = "三轮车";
                return trike.transform.position;
            }
            label = "回收站";
            return terminal.transform.position;
        }
        public string Objective
        {
            get
            {
                if (Cleared == parts.Length) return "收齐散落零件并交付背包和车斗";
                if (Economy.sold == 0) return "拆开两个木箱  ·  收齐 12 件后回站";
                if (!Economy.Owns(Upgrade.Saw)) return "回收轻废品  ·  $420 解锁圆锯";
                if (!Economy.Owns(Upgrade.Trike)) return "北侧车场  ·  $1200 解锁三轮车";
                return "清空堆场  ·  回站后按 R 召回三轮车";
            }
        }
        bool InDelivery => (player.Position - terminal.transform.position).sqrMagnitude <= 9;
        public string Message { get; private set; }
        public bool Failed { get; private set; }

        SpatialGrid grid;
        SaveManager saves;
        bool manualRequested, ready, victory, wasAtHub;
        float messageUntil, intensityUntil;
        Vector3 spawn;

        void Start()
        {
            spawn = player.Position;
            grid = new SpatialGrid(pickups);
            saves = new SaveManager();
            Perks.seed = Environment.TickCount;
            try
            {
                var save = saves.Load(parts);
                if (save != null) Restore(save);
                else player.Place(spawn, 0);
            }
            catch (Exception ex)
            {
                Failed = true;
                Message = ex.Message;
                Debug.LogException(ex);
                return;
            }
            trike.gameObject.SetActive(Economy.Owns(Upgrade.Trike));
            tool.Setup(player.view.transform);
            wasAtHub = InDelivery;
            ready = true;
            if (victory) Panel(PlayMode.Victory);
            else if (Perks.pending.Length != 0) Panel(PlayMode.Draft);
            else Panel(PlayMode.Walk);
        }

        void Restore(SaveDataSchema save)
        {
            Economy = save.economy;
            Perks = save.perks;
            victory = save.victory;
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].state = save.parts[i];
                parts[i].gameObject.SetActive(save.parts[i].hp > 0);
                if (save.parts[i].hp == 0) Cleared++;
            }
            foreach (var pile in save.piles) grid.Add(pile);
            trike.gameObject.SetActive(Economy.Owns(Upgrade.Trike));
            Physics.SyncTransforms();
            trike.RestoreParking(save.trikePosition, save.trikeHeading);
            platform.locked = save.unloadLock || platform.Contains(trike.transform.position);
            tool.index = save.tool;
            tool.heat = save.heat;
            tool.overheated = save.overheated;
            Physics.SyncTransforms();
            var point = save.playerPosition;
            if (save.driving && !trike.TryExit(out point)) point = new Vector3(0,.04f,4);
            if (Physics.CheckCapsule(point + Vector3.up * .32f, point + Vector3.up * 1.48f,
                .31f, (1 << 0) | (1 << 8), QueryTriggerInteraction.Ignore))
                point = new Vector3(-6,.04f,-12.2f);
            player.Place(point, save.heading);
        }

        public void Panel(PlayMode mode)
        {
            if (mode == PlayMode.Walk || mode == PlayMode.Drive) state.Resume();
            else state.Show(mode);
            Cursor.lockState = state.Interactive ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !state.Interactive;
            if (mode == PlayMode.Draft) sound.Card(false);
        }

        public void Notice(string text)
        {
            Message = text;
            messageUntil = Time.time + 2;
        }

        public void Purchase(Upgrade upgrade)
        {
            if (state.Mode != PlayMode.Shop) return;
            if (upgrade == Upgrade.Trike && !trike.Recall())
            {
                Notice("请先离开三轮车位");
                return;
            }
            if (!Economy.Buy(upgrade)) return;
            if (upgrade == Upgrade.Trike) trike.gameObject.SetActive(true);
            Checkpoint();
        }

        public void Pick(int index)
        {
            if (state.Mode != PlayMode.Draft) return;
            Perks.Choose(index, Economy);
            sound.Card(true);
            Panel(PlayMode.Walk);
            Resolve();
            Checkpoint();
        }

        void Sell(InventorySystem inventory)
        {
            int units = Economy.Sell(inventory, Perks.SortingPercent);
            if (units == 0) return;
            sound.Sale(units);
            Checkpoint();
        }

        public void Drop(ScrapPart part, int count, Vector3 hit)
        {
            Vector3 away = player.Position - hit;
            away.y = 0;
            var p = hit + away.normalized * .42f;
            p.y = .12f;
            grid.Add(new PileState { kind = part.data.pickup, position = p,
                stock = new InventorySystem(count) {count = count, baseValue = count * part.data.price} });
            intensityUntil = Time.time + 2;
        }

        public void Break(ScrapPart part)
        {
            Cleared++;
            sound.Burst(part.data.tier == 2);
            sparks.transform.position = aim.Point;
            sparks.Emit(16);
            ProgressChanged();
        }

        void Update()
        {
            if (!ready) return;
            if (Time.time > messageUntil) Message = null;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (state.Interactive) Panel(PlayMode.Pause);
                else if (state.Mode == PlayMode.Shop || state.Mode == PlayMode.Pause) Panel(PlayMode.Walk);
            }
            if (state.Interactive)
            {
                if (Input.GetKeyDown(KeyCode.F5)) { Checkpoint(); manualRequested = true; }
                if (state.Driving) Drive();
                else Walk();
                Resolve();
            }
            var position = state.Driving ? trike.transform.position : player.Position;
            sound.Mix(terminal.Nearby(position), intensityUntil > Time.time || Mathf.Abs(trike.Speed) > 9,
                state.Mode == PlayMode.Draft || state.Mode == PlayMode.Victory,
                state.Mode == PlayMode.Walk && tool.Cutting, tool.heat);
        }

        void Resolve()
        {
            Perks.Refresh(Economy, Cleared, parts.Length);
            if (Perks.pending.Length > 0 && state.Interactive)
            {
                Panel(PlayMode.Draft);
                Checkpoint();
            }
            if (!victory && state.Interactive && Cleared == parts.Length &&
                Economy.sold == TotalPieces())
            {
                victory = true;
                Checkpoint();
                Panel(PlayMode.Victory);
            }
        }

        int TotalPieces()
        {
            int count = 0;
            foreach (var part in parts) count += part.data.pieces;
            return count;
        }

        void Walk()
        {
            player.Walk(1 + .1f * Perks.Rank(Perk.Speed));
            if (player.Position.y < -3) player.Place(spawn, 0);
            tool.Tick(this);
            var bag = Economy.bag;
            float reach = (Economy.Owns(Upgrade.Magnet) ? 3 : 1.25f) + Perks.Rank(Perk.Reach);
            int units = grid.Collect(player.Position, reach, bag);
            if (units > 0) { ProgressChanged(); sound.Pickup(bag.count == bag.capacity); }
            bool home = AtHub;
            if (InDelivery && (!wasAtHub || units > 0)) Sell(bag);
            wasAtHub = InDelivery;
            if (Input.GetKeyDown(KeyCode.R) && Economy.Owns(Upgrade.Trike))
            {
                if (!home) Notice("回站后按 R 召回三轮车");
                else if (trike.Recall()) { platform.locked = false; Checkpoint(); }
                else Notice("车位被占用");
                return;
            }
            if (Input.GetKeyDown(KeyCode.E))
            {
                if (aim.AtBed)
                {
                    bool take = Input.GetKey(KeyCode.LeftShift);
                    int moved = trike.bed.Transfer(Economy, take);
                    if (moved > 0)
                    {
                        sound.Pickup(take && bag.count == bag.capacity);
                        if (home && take) Sell(bag);
                        ProgressChanged();
                    }
                }
                else if (aim.AtSeat)
                {
                    player.Board(trike.transform);
                    tool.SetDriving(true);
                    state.SetVehicle(true);
                }
            }
            if (home && state.Mode == PlayMode.Walk && Input.GetKeyDown(KeyCode.F))
            {
                Sell(bag);
                Perks.Refresh(Economy, Cleared, parts.Length);
                if (Perks.pending.Length == 0) Panel(PlayMode.Shop);
            }
        }

        void Drive()
        {
            bool fallen = trike.transform.position.y < -3;
            if (fallen || Input.GetKeyDown(KeyCode.R))
            {
                if (fallen ? trike.Recall() : trike.RecoverNearby() || trike.Recall())
                {
                    platform.locked = platform.Contains(trike.transform.position);
                    Checkpoint();
                }
                else Notice("车位被占用");
                return;
            }
            trike.Drive();
            Physics.SyncTransforms();
            if (platform.RequestSale(trike.transform.position, trike.Speed, true)) Sell(Economy.cargo);
            if (Input.GetKeyDown(KeyCode.E))
            {
                if (!trike.TryExit(out var point)) { Notice("出口被挡，按 R 脱困"); return; }
                player.Place(point, trike.transform.eulerAngles.y);
                tool.SetDriving(false);
                state.SetVehicle(false);
                wasAtHub = false;
            }
        }

        public void ProgressChanged() => saves.Request(Time.unscaledTime);
        void Checkpoint() => saves.Request(Time.unscaledTime, true);
        void LateUpdate() { if (ready && saves.Due(Time.unscaledTime)) Commit(manualRequested); }
        void OnApplicationQuit() => Save();
        void OnApplicationPause(bool pause) { if (pause) Save(); }

        public void Save() => Commit(true);

        void Commit(bool manual)
        {
            if (!ready) return;
            var states = new PartState[parts.Length];
            for (int i = 0; i < parts.Length; i++) states[i] = parts[i].state;
            try
            {
                saves.Commit(new SaveDataSchema {
                    version = 1, economy = Economy, parts = states, perks = Perks, piles = grid.Snapshot(),
                    playerPosition = player.Position, heading = player.transform.eulerAngles.y,
                    trikePosition = trike.transform.position, trikeHeading = trike.transform.eulerAngles.y,
                    driving = state.Driving, heat = tool.heat, tool = tool.index, overheated = tool.overheated,
                    unloadLock = platform.locked, victory = victory
                }, parts);
                manualRequested = false;
                if (manual) Notice("已保存");
            }
            catch (Exception ex) { saves.Retry(Time.unscaledTime); Notice("保存失败"); Debug.LogException(ex); }
        }
    }
}
