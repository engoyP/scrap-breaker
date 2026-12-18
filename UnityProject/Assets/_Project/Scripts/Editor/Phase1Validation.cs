using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ScrapBreaker
{
    public static class Phase1Validation
    {
        static void Check(bool condition, string step)
        {
            if (!condition) throw new InvalidDataException("Phase 1 validation failed at " + step);
        }

        [MenuItem("Scrap Breaker/Validate Phase 1")]
        public static void Validate()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<GameBootstrap>();
            Check(!EditorApplication.isPlayingOrWillChangePlaymode && game && game.parts.Length == 31,
                "open the generated Phase1 scene in Edit Mode");
            Check(game.tool.tools.Length == 2 && game.cards.Length == 6 && game.pickups.Length == 3,
                "scene references");
            foreach (var bus in new[] {"Music", "MusicDuck", "SFX", "Ambience", "UI"})
                Check(game.sound.mixer.GetFloat(bus + "Volume", out _), bus);
            var layout = game.parts;
            var states = Array.ConvertAll(layout, part => new PartState { id = part.state.id, hp = part.data.hp });
            var economy = new EconomyManager();
            for (int i = 0; i < 20; i++)
            {
                var data = layout[i].data;
                int count = states[i].Hit(2, data.tier, data.hp, data.hp, data.pieces);
                economy.sold += count;
                economy.soldBase += count * data.price;
                if (i == 1) Check(economy.sold == 12 && economy.soldBase == 60, "starter crates");
            }
            economy.wallet = economy.soldBase;
            Check(economy.Buy(Upgrade.Saw) && economy.Buy(Upgrade.Trike), "purchases");
            var partData = layout[20].data;
            economy.cargo.count = states[20].Hit(2, partData.tier, partData.hp * .26f, partData.hp, partData.pieces);
            economy.cargo.baseValue = economy.cargo.count * partData.price;
            var draft = new PerkDraftSystem { seed = 147 };
            draft.Refresh(economy, 20, layout.Length);
            var save = new SaveDataSchema {
                version = 1, parts = states, piles = Array.Empty<PileState>(), economy = economy, perks = draft,
                playerPosition = game.player.Position, trikePosition = game.platform.transform.position,
                driving = true, unloadLock = true, tool = 1, heat = .92f, overheated = true
            };
            string directory = Path.Combine(Application.temporaryCachePath, "ScrapTest-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "phase1.json");
            Directory.CreateDirectory(directory);
            try
            {
                var manager = new SaveManager(directory);
                manager.Request(0);
                manager.Request(2);
                Check(!manager.Due(2.99f) && manager.Due(3), "bounded coalescing");
                manager.Request(2, true);
                Check(manager.Due(2), "immediate checkpoint");
                manager.Commit(save, layout);
                Check(!manager.Due(4), "clear committed requests");
                var load = manager.Load(layout);
                Check(load.parts[20].paidMask == 1 && Mathf.Approximately(load.parts[20].hp, states[20].hp)
                    && load.economy.cargo.count == 1 && load.unloadLock && load.driving && load.overheated,
                    "partial damage, cargo and locks");
                Check(load.perks.pending.Length == 3 && string.Join(",", load.perks.pending) ==
                    string.Join(",", draft.pending), "pending draft order");
                load.perks.pending[0] = load.perks.pending[1];
                Check(!load.Valid(layout), "reject altered draft");
                load.perks.pending[0] = draft.pending[0];
                Check(load.parts[20].Hit(2, 2, partData.hp, partData.hp, partData.pieces) == partData.pieces - 1,
                    "remaining payout");
                Check(!load.Valid(layout), "reject unaccounted drops");
                save.heat = .65f;
                manager.Commit(save, layout);
                File.WriteAllText(path, "{}");
                var recovered = manager.Load(layout);
                Check(Mathf.Approximately(recovered.heat, .92f), "backup recovery");
                manager.Commit(recovered, layout);
                Check(manager.Load(layout).Valid(layout), "repaired primary");
            }
            finally
            {
                foreach (var suffix in new[] {"", ".bak", ".tmp"}) File.Delete(path + suffix);
                Directory.Delete(directory);
            }
            // Use an isolated zone so the authored lock and scene stay untouched.
            var fixture = new GameObject("Unload test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var zone = fixture.AddComponent<HubUnloadZone>();
                Check(!zone.RequestSale(Vector3.zero, 4, true) && !zone.RequestSale(Vector3.zero, 0, false)
                    && zone.RequestSale(Vector3.zero, 0, true) && !zone.RequestSale(Vector3.zero, 0, true)
                    && !zone.RequestSale(Vector3.right * 5, 0, true) && zone.RequestSale(Vector3.zero, 0, true),
                    "one unload per arrival");
            }
            finally { UnityEngine.Object.DestroyImmediate(fixture); }
            Debug.Log("Phase 1 scene, mixer, save recovery, payout and unload checks passed.");
        }
    }
}
