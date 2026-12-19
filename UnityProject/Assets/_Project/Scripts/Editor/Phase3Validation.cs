using System;
using System.Collections.Generic;
using System.IO;
using ScrapBreaker.Phase2;
using ScrapBreaker.Phase3;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ScrapBreaker
{
    public static class Phase3Validation
    {
        const string Root = "Assets/_Project/";
        const int GroundLayer = 9;

        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException("Phase 3 validation failed at " + message);
        }

        [MenuItem("Scrap Breaker/Validate Phase 3")]
        public static void Validate()
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode, "switch to Edit Mode");
            Scene scene = SceneManager.GetActiveScene();
            Physics.SyncTransforms();
            var boots = new List<Phase3RuntimeBootstrap>();
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool globalVolume = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                Check(!root.name.EndsWith("_LOD1", StringComparison.Ordinal) && !root.name.EndsWith("_LOD2", StringComparison.Ordinal),
                    "orphan LOD object at scene root: " + root.name);
                boots.AddRange(root.GetComponentsInChildren<Phase3RuntimeBootstrap>(true));
                foreach (var volume in root.GetComponentsInChildren<Volume>())
                    if (volume.isGlobal && volume.isActiveAndEnabled && volume.sharedProfile) globalVolume = true;
                // Only driving surfaces count. The perimeter walls alone could hide a missing floor.
                foreach (var col in root.GetComponentsInChildren<Collider>())
                    if (col.gameObject.layer == GroundLayer && col.enabled && !col.isTrigger) bounds.Encapsulate(col.bounds);
            }
            Check(boots.Count == 1 && boots[0].isActiveAndEnabled, "open the generated Phase 3 world");
            var b = boots[0];
            Check(WorldChunkGrid.WorldSize == 260 && WorldChunkGrid.GridDim == 4 &&
                  WorldChunkGrid.ChunkSize == 65 && bounds.min.x <= -130 && bounds.max.x >= 130 &&
                  bounds.min.z <= -130 && bounds.max.z >= 130, "260 m ground bounds");
            Check(globalVolume && RenderSettings.skybox && RenderSettings.sun, "Cold Night lighting and volume");
            Check(b.player && b.player.view && b.player.GetComponent<CharacterController>() &&
                  b.player.view.GetComponent<AudioListener>() && b.player.view.GetComponent<MasterCeiling>(),
                "player, controller, camera, listener and master limiter");
            var sparksRenderer = b.hitSparks ? b.hitSparks.GetComponent<ParticleSystemRenderer>() : null;
            Check(b.hubTransform && b.unloadPlatformTransform && b.hubTransform != b.unloadPlatformTransform &&
                  b.hubTransform.GetComponent<Collider>() && b.unloadPlatformTransform.GetComponent<Collider>() &&
                  sparksRenderer && sparksRenderer.sharedMaterial,
                "hub, unload deck and hit sparks");
            Check(b.state != null && b.authoredTemplate != null && b.authoredTemplate.Count >= 6000,
                "initial state and 6000+ massive Scrap-Mountain authored parts");
            CheckModels(b);
            CheckAudio(b);
            CheckLayout(b);

            // Use the runtime factory so this also detects regressions in new-game initialization.
            Phase3SaveSnapshot fresh = b.CreateFreshSnapshot();
            Check(fresh != null && b.ValidateSnapshot(fresh) && fresh.Validate(b.authoredTemplate),
                "fresh snapshot, inventory conservation and Titan links");
            Check(fresh.titan.TotalRemainingArmorParts == 12 && fresh.titan.currentUnlockedGroup == 0 &&
                  !fresh.titan.coreUnlocked && !fresh.victory && b.state.titan != null &&
                  b.state.titan.corePartId == fresh.titan.corePartId, "four intact Titan groups and locked core");
            for (int g = 0; g < 4; g++)
            {
                var ids = b.state.titan.GetGroupIds(g);
                Check(ids != null && ids.Length == 3 && new HashSet<int>(ids).SetEquals(fresh.titan.GetGroupIds(g)),
                    $"authored Titan group {g} vs. runtime");
            }
            CheckScatter(fresh.parts);
            long margin = CheckProgression(fresh.parts, out long revenue);
            CheckRecovery(b, fresh);
            Debug.Log($"Phase 3 passed. 260 m world, 16 chunks, {fresh.parts.Count} parts, 32 models, " +
                $"8 clear ramps, scatter, audio routes, new game and atomic recovery. " +
                $"T1–T5 base sales ${revenue:N0} cover Lv.8 with ${margin:N0} left.");
        }

        static void CheckLayout(Phase3RuntimeBootstrap b)
        {
            Check(b.chunkRoots != null && b.chunkRoots.Length == WorldChunkGrid.TotalChunks,
                "16 chunk roots");
            var roots = new HashSet<Transform>();
            var physics = b.gameObject.scene.GetPhysicsScene();
            for (int i = 0; i < b.chunkRoots.Length; i++)
            {
                var root = b.chunkRoots[i];
                Check(root && root.gameObject.scene == b.gameObject.scene && roots.Add(root),
                    $"missing or duplicate chunk {i}");
                Check(!b.transform.IsChildOf(root) && !b.player.transform.IsChildOf(root),
                    $"chunk {i} would disable the player or bootstrap");
                // Empty corner chunks still need support for moving vehicles and their passengers.
                float x = (i % WorldChunkGrid.GridDim + .5f) * WorldChunkGrid.ChunkSize - WorldChunkGrid.WorldHalfSize;
                float z = (i / WorldChunkGrid.GridDim + .5f) * WorldChunkGrid.ChunkSize - WorldChunkGrid.WorldHalfSize;
                Check(physics.Raycast(new Vector3(x, 35, z), Vector3.down, 50f, 1 << GroundLayer,
                    QueryTriggerInteraction.Ignore), $"missing ground near chunk {i} center");
            }
            foreach (var root in roots)
                for (var parent = root.parent; parent; parent = parent.parent)
                    Check(!roots.Contains(parent), $"nested chunk {root.name}");

            Check(b.partTransforms != null && b.partTransforms.Length == b.authoredTemplate.Count,
                "one transform per authored part");
            var seen = new HashSet<Transform>();
            var zones = new int[7];
            var groups = new int[4];
            int cores = 0;
            for (int i = 0; i < b.partTransforms.Length; i++)
            {
                var p = b.authoredTemplate[i];
                var tr = b.partTransforms[i];
                Check(p != null && p.id > 0 && tr && seen.Add(tr), $"part or duplicate transform at index {i}");
                var pos = tr.position;
                Check(Vec3.IsFinite(p.position) && Mathf.Abs(pos.x) <= WorldChunkGrid.WorldHalfSize &&
                      Mathf.Abs(pos.z) <= WorldChunkGrid.WorldHalfSize &&
                      Vec3.Distance(p.position, new Vec3(pos.x, pos.y, pos.z)) <= .02f,
                    $"part {p.id} position vs. template");
                int chunk = WorldChunkGrid.GetChunkIndex(p.position);
                Check(p.chunkIndex == chunk && tr.IsChildOf(b.chunkRoots[chunk]), $"part {p.id} in chunk {chunk}");
                var collider = tr.GetComponent<Collider>();
                var mesh = tr.GetComponentInChildren<MeshFilter>(true);
                var renderer = tr.GetComponentInChildren<MeshRenderer>(true);
                Check(collider && collider.enabled && !collider.isTrigger && mesh && mesh.sharedMesh &&
                      renderer && renderer.sharedMaterial, $"part {p.id} hitbox, mesh and material");
                var lg = tr.GetComponent<LODGroup>();
                if (lg != null)
                {
                    var lods = lg.GetLODs();
                    Check(lods != null && lods.Length >= 2 && lods[lods.Length - 1].screenRelativeTransitionHeight <= 0.001f,
                        $"part {p.id} LODGroup full-distance visibility");
                    for (int l = 0; l < lods.Length; l++)
                    {
                        var rs = lods[l].renderers;
                        Check(rs != null && rs.Length > 0, $"part {p.id} LOD{l} renderers");
                        for (int r = 0; r < rs.Length; r++)
                            Check(rs[r] != null && rs[r].transform.IsChildOf(tr), $"part {p.id} LOD{l} valid child renderer");
                    }
                }
                Check(p.zoneId >= 1 && p.zoneId <= 6 && p.requiredToolLevel >= 1 && p.requiredToolLevel <= 8 &&
                      (p.zoneId == 6 || p.requiredToolLevel < 8) &&
                      p.maxHp > 0 && p.pieces >= 3 && p.unitPrice > 0 && p.unitPrice <= 10000 &&
                      p.pickupKind >= 0 && p.pickupKind < b.loosePickupPrefabs.Length,
                    $"part {p.id} zone, hardness, HP or payout");
                zones[p.zoneId]++;
                if (p.isTitanCore)
                {
                    Check(p.zoneId == 6 && p.requiredToolLevel == 8, $"Lv.8 central core {p.id}");
                    cores++;
                }
                else if (p.isTitanPart)
                {
                    Check(p.zoneId == 6 && p.titanGroup >= 0 && p.titanGroup < 4, $"Titan armor {p.id}");
                    groups[p.titanGroup]++;
                }
            }
            for (int i = 1; i <= 6; i++) Check(zones[i] > 0, $"T{i} has no parts");
            for (int i = 0; i < 4; i++) Check(groups[i] == 3, $"three armor parts in Titan group {i}");
            Check(cores == 1, "exactly one Titan core");

            // Check the actual inclined surface AND the full vehicle corridor. Sparse point
            // samples alone miss short piles between probes, especially on the long pit ramp.
            var ramps = new (string name, Vector3 a, Vector3 b)[]
            {
                ("Pit_MainDriveRamp", new Vector3(65f, 0f, 56f), new Vector3(65f, -8f, 90f)),
                ("T3_RampWest", new Vector3(46f, 0f, 20f), new Vector3(62f, 4.5f, 20f)),
                ("T3_RampSouth", new Vector3(74f, 0f, -6f), new Vector3(74f, 4.5f, 9f)),
                ("T4_DrydockRamp", new Vector3(-68f, 0f, 75f), new Vector3(-68f, 3.0f, 87f)),
                ("T6_RampSouth", new Vector3(0f, 0f, -27f), new Vector3(0f, 2.5f, -13f)),
                ("T6_RampNorth", new Vector3(0f, 0f, 55f), new Vector3(0f, 2.5f, 41f)),
                ("T6_RampWest", new Vector3(-41f, 0f, 14f), new Vector3(-27f, 2.5f, 14f)),
                ("T6_RampEast", new Vector3(41f, 0f, 14f), new Vector3(27f, 2.5f, 14f))
            };
            var buffer = new Collider[1];
            foreach (var r in ramps)
            {
                Vector3 axis = r.b - r.a;
                Vector3 mid = (r.a + r.b)*.5f;
                Quaternion slope = Quaternion.LookRotation(axis,Vector3.up);
                Check(physics.Raycast(mid + Vector3.up*2,Vector3.down,out RaycastHit center,3,
                    1 << GroundLayer,QueryTriggerInteraction.Ignore) && center.collider.name == r.name,
                    $"missing drive surface {r.name}");
                int steps = Mathf.CeilToInt(axis.magnitude);
                for (int s = 0; s <= steps; s++)
                {
                    Vector3 sample = Vector3.Lerp(r.a,r.b,(float)s/steps);
                    var ray = new Ray(sample + Vector3.up*2,Vector3.down);
                    Check(center.collider.Raycast(ray,out RaycastHit hit,3) &&
                          Mathf.Abs(hit.point.y-sample.y) < .05f && hit.normal.y >= .7f,
                        $"ramp height or slope at {r.name} step {s}/{steps}");
                }
                // Lower face sits 40 cm above the deck, clearing the overlapping road lip.
                // Include layer 9 so a misplaced retaining wall cannot pass as a road.
                int n = physics.OverlapBox(mid + Vector3.up*1.9f,new Vector3(1.6f,1.5f,axis.magnitude*.5f),
                    buffer,slope,Physics.AllLayers,QueryTriggerInteraction.Ignore);
                Check(n == 0, $"obstacle on {r.name}" + (n > 0 ? " (" + buffer[0].name + ")" : ""));
            }
        }

        static void CheckModels(Phase3RuntimeBootstrap b)
        {
            // Scene names may change. Compare the imported meshes to catch swapped prefab slots.
            Mesh Model(string name)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Art/Models/" + name + ".glb");
                var filter = asset ? asset.GetComponentInChildren<MeshFilter>(true) : null;
                Check(filter && filter.sharedMesh && filter.sharedMesh.vertexCount > 0, name + ".glb");
                return filter.sharedMesh;
            }
            void Slot(string name, GameObject assigned)
            {
                var mesh = Model(name);
                Check(assigned && assigned.GetComponentInChildren<MeshRenderer>(true), name + " renderer");
                foreach (var mf in assigned.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh == mesh) return;
                Check(false, name + " prefab slot has the wrong mesh");
            }

            Check(b.toolModelPrefabs != null && b.toolModelPrefabs.Length == 8 &&
                  b.vehicleTransforms != null && b.vehicleTransforms.Length == 3 &&
                  b.loosePickupPrefabs != null && b.loosePickupPrefabs.Length == 3,
                "eight tools, three vehicles and three pickup slots");
            for (int i = 0; i < 8; i++)
                Slot(Phase3Catalog.Tools[i].modelName, b.toolModelPrefabs[i]);
            Check(b.state.vehicles != null && b.state.vehicles.Count == 3, "garage state");
            for (int i = 0; i < 3; i++)
            {
                var vehicle = b.vehicleTransforms[i];
                var saved = b.state.vehicles[i];
                Check(vehicle && vehicle.gameObject.scene == b.gameObject.scene && vehicle.GetComponent<Collider>() &&
                      saved != null && (int)saved.kind == i && saved.Valid && !saved.owned, $"garage slot {i}");
                var pos = vehicle.position;
                Check(Vec3.Distance(saved.garageSlotPos, new Vec3(pos.x, pos.y, pos.z)) <= .02f &&
                      Vec3.Distance(saved.position, saved.garageSlotPos) <= .02f, $"recall anchor {i}");
                Slot(VehicleCatalog.Specs[i].modelName, vehicle.gameObject);
            }
            Slot("Hub_RecyclingStation", b.hubTransform.gameObject);
            Slot("Drone_Hauler", b.droneModelPrefab);
            Slot("Gadget_C4", b.c4ModelPrefab);
            Slot("Pickup_CompressedOrb", b.compressedOrbPrefab);
            Slot("Pickup_MetalChunk", b.loosePickupPrefabs[0]);
            Slot("Pickup_CircuitCore", b.loosePickupPrefabs[1]);
            Slot("Pickup_RareGold", b.loosePickupPrefabs[2]);
            foreach (var name in new[] {
                "Scrap_WoodCrate", "Scrap_TireStack", "Scrap_OilDrum", "Scrap_CarWreck", "Scrap_Generator",
                "Scrap_SteelGirder", "Scrap_ExcavatorWreck", "Scrap_TransformerBank", "Scrap_TitanArmorWing",
                "Titan_OuterPlate", "Titan_Core", "Gadget_CryoSpray", "Gadget_AcidBomb", "Gadget_BlackHole"
            }) Model(name);
        }

        static void CheckAudio(Phase3RuntimeBootstrap b)
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(Root + "Audio/ColdNight.mixer");
            Check(mixer && b.sfxSource && b.bgmSourceA && b.bgmSourceB && b.bgmSourceA != b.bgmSourceB &&
                  b.sfxSource != b.bgmSourceA && b.sfxSource != b.bgmSourceB,
                "Cold Night mixer and independent crossfade sources");
            foreach (var bus in new[] { "Music", "MusicDuck", "SFX", "Ambience", "UI" })
                Check(mixer.FindMatchingGroups(bus).Length > 0 && mixer.GetFloat(bus + "Volume", out _),
                    bus + " mixer bus and volume");
            foreach (var source in new[] { b.sfxSource, b.bgmSourceA, b.bgmSourceB })
            {
                var group = source.outputAudioMixerGroup;
                Check(group && group.audioMixer == mixer && (source == b.sfxSource
                    ? group.name == "SFX" : group.name == "Music" || group.name == "MusicDuck"),
                    source == b.sfxSource ? "SFX routing" : "music routing");
            }
            void Clips(string prefix, params AudioClip[] clips)
            {
                var seen = new HashSet<AudioClip>();
                for (int i = 0; i < clips.Length; i++)
                {
                    var clip = clips[i];
                    Check(clip && clip.samples > 0 && clip.name.StartsWith(prefix, StringComparison.Ordinal) &&
                          seen.Add(clip), $"missing, invalid or duplicate {prefix} clip at slot {i}");
                }
            }
            Clips("bgm_", b.bgmHub, b.bgmRuinsBase, b.bgmRuinsIntense, b.bgmDeepPit, b.bgmTitan);
            Clips("sfx_", b.sfxHitWood, b.sfxHitMetal, b.sfxHitBlocked, b.sfxBreakBurst, b.sfxPickupPip,
                b.sfxSellTick, b.sfxSellComplete, b.sfxBagFull, b.sfxPerkAppear, b.sfxPerkSelect, b.sfxUiClick,
                b.sfxSawLoop, b.sfxSawOverheat, b.sfxTrikeDump, b.sfxBreakerHit, b.sfxBreakerSlam, b.sfxC4Plant,
                b.sfxC4Beep, b.sfxC4Explode, b.sfxCryoSpray, b.sfxCryoShatter, b.sfxAcidSplash, b.sfxBlackHolePull,
                b.sfxBlackHoleCollapse, b.sfxDroneHum, b.sfxDroneDeliver, b.sfxTitanPartDown, b.sfxTitanCoreUnlock);
        }

        static void CheckScatter(List<Phase3PartState> parts)
        {
            var run = new Phase3SaveSnapshot();
            // Cover a one-shot break and every possible remainder after HP thresholds.
            foreach (var p in parts)
            for (int paid = 0; paid <= 3; paid++)
            {
                int count = p.pieces - paid;
                int first = run.nextPileId;
                int batch = run.nextBatchId;
                Phase3RuntimeBootstrap.AppendLooseDrops(run,p,count,true);
                int expected = count <= 1 ? count : count < 5 ? 2 : count < 12 ? 3 : 4;
                Check(run.groundPiles.Count == expected, $"scatter count for part {p.id}, paid {paid}");
                long value = 0, refined = 0;
                int raw = 0;
                for (int i = 0; i < run.groundPiles.Count; i++)
                {
                    var pile = run.groundPiles[i];
                    Check(pile.Valid && pile.pileId == first++ && pile.visualKind == p.pickupKind &&
                          pile.stock.TotalRefinedBaseValue == (i == 0 ? p.unitPrice : 0) &&
                          Mathf.Abs(pile.position.x) <= 128.5f && Mathf.Abs(pile.position.z) <= 128.5f,
                        $"invalid pile for part {p.id}");
                    for (int j = 0; j < i; j++)
                        Check(Vec3.SqrDistance(pile.position,run.groundPiles[j].position) > .01f,
                            $"overlapping scatter for part {p.id}");
                    foreach (var item in pile.stock.batches)
                        Check(!item.isCompressed && item.batchId == batch++ && item.items[0].unitBasePrice == p.unitPrice,
                            $"scatter batch for part {p.id}");
                    raw += pile.stock.TotalRawCount;
                    value += pile.stock.TotalBaseValue;
                    refined += pile.stock.TotalRefinedBaseValue;
                }
                Check(raw == count && value == (long)count*p.unitPrice && refined == (count > 0 ? p.unitPrice : 0) &&
                      first == run.nextPileId && batch == run.nextBatchId, $"scatter conservation for part {p.id}");
                run.groundPiles.Clear();
            }
        }

        static long CheckProgression(List<Phase3PartState> parts,out long revenue)
        {
            // Harvest each eligible part once, at its own hardness. No grants, T6, perks or gadgets.
            var run = new Phase3SaveSnapshot();
            var economy = run.economy;
            long expectedBase = 0;
            int expectedRaw = 0;
            for (int level = 1; level < 8; level++)
            {
                foreach (var p in parts)
                {
                    if (p.zoneId > 5 || p.requiredToolLevel != level) continue;
                    Check(!p.isLocked && !p.isTitanPart && !p.isTitanCore, $"inaccessible T1–T5 part {p.id}");
                    expectedBase += (long)p.pieces*p.unitPrice;
                    expectedRaw += p.pieces;
                    Phase3RuntimeBootstrap.AppendLooseDrops(run,p,p.pieces,false);
                    foreach (var pile in run.groundPiles)
                    {
                        while (pile.stock.TotalRawCount > 0)
                        {
                            int count = BatchTransferService.TryTransfer(pile.stock,economy.bag,ref run.nextBatchId);
                            Check(count > 0 && economy.SellInventory(economy.bag) == count, $"base sale of part {p.id}");
                        }
                    }
                    run.groundPiles.Clear();
                }
                Check(economy.soldRawCount == expectedRaw && economy.soldBaseValue == expectedBase &&
                      economy.soldBonusValue == 0, $"raw pieces or price changed before Lv.{level+1}");
                long shortfall = Phase3Catalog.Tools[level].price - economy.wallet;
                Check(economy.BuyNextTool(), $"Lv.{level} to Lv.{level + 1} needs another ${shortfall:N0}");
            }
            Check(economy.highestToolLevel == 8 && economy.soldBonusValue == 0 &&
                  economy.wallet + economy.spentTotal == economy.soldBaseValue, "Lv.8 unmodified base proceeds");
            revenue = economy.soldBaseValue;
            return economy.wallet;
        }

        static void CheckRecovery(Phase3RuntimeBootstrap b, Phase3SaveSnapshot fresh)
        {
            string dir = Path.Combine(Application.temporaryCachePath, "Phase3Validation-" + Guid.NewGuid().ToString("N"));
            var storage = new Phase2AtomicSaveStorage(dir, "phase3_world.json");
            Phase3SaveSnapshot Load() => storage.LoadWithBackup(raw =>
            {
                var snapshot = JsonUtility.FromJson<Phase3SaveSnapshot>(raw);
                return snapshot != null && b.ValidateSnapshot(snapshot) ? snapshot : null;
            });
            try
            {
                string original = JsonUtility.ToJson(fresh);
                storage.WriteAtomic(original);
                Check(Load() != null && !storage.RecoveredFromBackup, "new game round trip");
                storage.WriteAtomic(JsonUtility.ToJson(fresh, true));
                Check(!File.Exists(storage.TempPath) && File.ReadAllText(storage.BackupPath) == original,
                    "atomic replacement and backup rotation");
                File.WriteAllText(storage.SavePath, "{}");
                var restored = Load();
                Check(restored != null && storage.RecoveredFromBackup && restored.Validate(b.authoredTemplate),
                    "restore valid .bak after corrupt primary");
                storage.WriteAtomic(JsonUtility.ToJson(restored));
                Check(File.ReadAllText(storage.BackupPath) == original && Load() != null &&
                      !storage.RecoveredFromBackup, "preserve good backup after primary repair");
                File.WriteAllText(storage.SavePath, "{}");
                File.WriteAllText(storage.BackupPath, "[]");
                bool refused = false;
                try { Load(); }
                catch (InvalidDataException) { refused = true; }
                Check(refused && File.ReadAllText(storage.SavePath) == "{}" &&
                      File.ReadAllText(storage.BackupPath) == "[]", "preserve two corrupt files");
            }
            finally
            {
                File.Delete(storage.TempPath);
                File.Delete(storage.BackupPath);
                File.Delete(storage.SavePath);
                Directory.Delete(dir);
            }
        }
    }
}
