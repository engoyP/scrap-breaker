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
            Check(scene.path == Phase3SceneBuilder.ScenePath && File.Exists(scene.path), "open the saved Phase 3 world");
            long bytes = new FileInfo(scene.path).Length;
            Check(bytes > 0 && bytes < Phase3SceneBuilder.SceneByteLimit, $"compact scene size ({bytes:N0} bytes)");
            Physics.SyncTransforms();
            var boots = new List<Phase3RuntimeBootstrap>();
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool globalVolume = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                Check(!root.name.EndsWith("_LOD1", StringComparison.Ordinal) && !root.name.EndsWith("_LOD2", StringComparison.Ordinal),
                    "orphan LOD object at scene root: " + root.name);
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    Check(!t.name.StartsWith("Part_", StringComparison.Ordinal), "serialized Part_* object");
                boots.AddRange(root.GetComponentsInChildren<Phase3RuntimeBootstrap>(true));
                foreach (var volume in root.GetComponentsInChildren<Volume>())
                    if (volume.isGlobal && volume.isActiveAndEnabled && volume.sharedProfile) globalVolume = true;
                // Only driving surfaces count. The perimeter walls alone could hide a missing floor.
                foreach (var col in root.GetComponentsInChildren<Collider>())
                    if (col.gameObject.layer == GroundLayer && col.enabled && !col.isTrigger) bounds.Encapsulate(col.bounds);
            }
            Check(boots.Count == 1 && boots[0].isActiveAndEnabled, "open the generated Phase 3 world");
            var b = boots[0];
            Check(WorldChunkGrid.WorldSize == 390 && WorldChunkGrid.WorldHalfSize == 195 &&
                  WorldChunkGrid.GridDim == 6 && WorldChunkGrid.TotalChunks == 36 && WorldChunkGrid.ChunkSize == 65 &&
                  bounds.min.x <= -195 && bounds.max.x >= 195 && bounds.min.z <= -195 && bounds.max.z >= 195,
                "390 m ground bounds and 6 x 6 chunk grid");
            Check(globalVolume && RenderSettings.skybox && RenderSettings.sun, "Cold Night lighting and volume");
            Check(b.player && b.player.view && b.player.GetComponent<CharacterController>() &&
                  b.player.view.GetComponent<AudioListener>() && b.player.view.GetComponent<MasterCeiling>(),
                "player, controller, camera, listener and master limiter");
            var sparksRenderer = b.hitSparks ? b.hitSparks.GetComponent<ParticleSystemRenderer>() : null;
            Check(b.hubTransform && b.unloadPlatformTransform && b.hubTransform != b.unloadPlatformTransform &&
                  b.hubTransform.GetComponent<Collider>() && b.unloadPlatformTransform.GetComponent<Collider>() &&
                  sparksRenderer && sparksRenderer.sharedMaterial,
                "hub, unload deck and hit sparks");
            Check(b.state != null && b.state.parts != null && b.state.parts.Count == 0 &&
                  (b.authoredTemplate == null || b.authoredTemplate.Count == 0) &&
                  (b.partTransforms == null || b.partTransforms.Length == 0), "empty scene catalog and runtime view slots");
            CheckModels(b);
            CheckAudio(b);
            CheckArchitecture(b);

            // Hydration replaces a serialized list. Never leave it populated in Edit Mode,
            // even if a later validation check throws or the scene is saved again.
            var emptyTemplate = b.authoredTemplate;
            try
            {
                b.EnsureCatalogTemplate();
                CheckLayout(b);
                CheckNewGame(b, bytes);
            }
            finally { b.authoredTemplate = emptyTemplate; }
        }

        static void CheckArchitecture(Phase3RuntimeBootstrap b)
        {
            var scene = b.gameObject.scene;
            T Required<T>(string name) where T : Component
            {
                var go = GameObject.Find(name);
                var component = go && go.scene == scene ? go.GetComponent<T>() : null;
                Check(component, "missing " + name);
                return component;
            }
            void Block(string name, Vector3 position, Vector3 size)
            {
                var box = Required<BoxCollider>(name);
                Check(box.enabled && !box.isTrigger && box.gameObject.layer == GroundLayer &&
                    Vector3.Distance(box.bounds.center, position) < .01f && Vector3.Distance(box.bounds.size, size) < .01f,
                    name + " driving surface");
            }

            Block("Ground_WestMain", new Vector3(-82.5f, -.5f, 0), new Vector3(225, 1, 390));
            Block("Ground_SouthEast", new Vector3(112.5f, -.5f, -69.5f), new Vector3(165, 1, 251));
            Block("Ground_T5_DeepPitFloor", new Vector3(112.5f, -8.5f, 125.5f), new Vector3(165, 1, 139));
            Block("PitWall_SouthM", new Vector3(107.5f, -4, 55.5f), new Vector3(67, 8, 1));
            Block("PitWall_SouthR", new Vector3(177, -4, 55.5f), new Vector3(36, 8, 1));
            Block("Road_NorthRing", new Vector3(1, .02f, 52), new Vector3(314, .04f, 10));
            Block("Road_EastMain", new Vector3(108, .02f, -34), new Vector3(164, .04f, 10));
            Block("Road_SouthRing", new Vector3(0, .02f, -146), new Vector3(302, .04f, 10));
            Block("T3_UpperDeck", new Vector3(83, 4.25f, 20), new Vector3(42, .5f, 22));
            Block("T4_DrydockPlatform", new Vector3(-78, 1.5f, 104), new Vector3(84, 3, 34));
            Block("T4_OuterDrydockPlatform", new Vector3(-151, 1.5f, 121), new Vector3(62, 3, 68));
            Block("T6_PlazaBase", new Vector3(0, 1.25f, 14), new Vector3(54, 2.5f, 54));
            Check(b.hubTransform.position == new Vector3(0, 0, -98) &&
                b.unloadPlatformTransform.position == new Vector3(14, .08f, -92), "Hub and unloading platform anchors");
            Check(b.player.view.farClipPlane >= 720 && Mathf.Approximately(b.player.view.fieldOfView, 70f) &&
                RenderSettings.fog && Mathf.Approximately(RenderSettings.fogDensity, .00115f), "camera and fog");
            Check(Required<ReflectionProbe>("World_SkyReflectionProbe").size == new Vector3(420, 110, 420),
                "reflection probe coverage");
            var motes = Required<ParticleSystem>("World_ColdNightMotes");
            Check(motes.main.maxParticles == 140 && motes.shape.scale == new Vector3(350, 14, 350), "ambient mote volume");
        }

        static void CheckNewGame(Phase3RuntimeBootstrap b, long bytes)
        {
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
            Debug.Log($"Phase 3 passed. 390 m world, 36 chunks, {bytes:N0} scene bytes, {fresh.parts.Count:N0} parts, " +
                $"32 models, 11 three-level prefabs, 10 clear ramps, scatter, audio routes, new game and atomic recovery. " +
                $"T1–T5 base sales ${revenue:N0} cover Lv.8 with ${margin:N0} left.");
        }

        static void CheckLayout(Phase3RuntimeBootstrap b)
        {
            Check(b.chunkRoots != null && b.chunkRoots.Length == WorldChunkGrid.TotalChunks,
                "36 chunk roots");
            var roots = new HashSet<Transform>();
            var physics = b.gameObject.scene.GetPhysicsScene();
            for (int i = 0; i < b.chunkRoots.Length; i++)
            {
                var root = b.chunkRoots[i];
                Check(root && root.gameObject.scene == b.gameObject.scene && roots.Add(root) && root.childCount == 0 &&
                    root.name == $"Chunk_{i % WorldChunkGrid.GridDim}_{i / WorldChunkGrid.GridDim}" &&
                    root.parent && root.parent.name == "World_Chunks_6x6" && root.parent.childCount == b.chunkRoots.Length,
                    $"missing, misplaced, nonempty or duplicate chunk {i}");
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

            var catalog = Phase3WorldCatalog.BuildCatalog();
            CheckCatalog(b, catalog);
            CheckRamps(b, catalog, physics);
        }

        static bool SamePart(Phase3PartState p, Phase3PartState expected)
        {
            return p != null && expected != null && p.id == expected.id && p.parentObjectId == expected.parentObjectId &&
                p.zoneId == expected.zoneId && p.chunkIndex == expected.chunkIndex && p.displayName == expected.displayName &&
                Vec3.SqrDistance(p.position, expected.position) == 0 && p.requiredToolLevel == expected.requiredToolLevel &&
                p.maxHp == expected.maxHp && p.hp == expected.hp && p.pieces == expected.pieces && p.unitPrice == expected.unitPrice &&
                p.pickupKind == expected.pickupKind && p.paidMask == expected.paidMask && p.isWood == expected.isWood &&
                p.isTitanPart == expected.isTitanPart && p.isTitanCore == expected.isTitanCore && p.isLocked == expected.isLocked &&
                p.titanGroup == expected.titanGroup && p.meltStacks == expected.meltStacks && p.resonantMarked == expected.resonantMarked &&
                p.status != null && expected.status != null && p.status.Valid &&
                p.status.cryoRemaining == expected.status.cryoRemaining && p.status.acidRemaining == expected.status.acidRemaining &&
                p.status.acidNextTickDelay == expected.status.acidNextTickDelay && p.status.acidCasterLevel == expected.status.acidCasterLevel;
        }

        static void CheckCatalog(Phase3RuntimeBootstrap b, Phase3WorldCatalogData catalog)
        {
            var parts = b.authoredTemplate;
            Check(parts != null && parts.Count > Phase3WorldCatalog.PrefixV2PartCount &&
                catalog.template.Count == parts.Count && catalog.placements.Length == parts.Count, "catalog/template size");
            var legacyZones = new int[7];
            var outerZones = new int[6];
            var groups = new[] { catalog.group0Ids, catalog.group1Ids, catalog.group2Ids, catalog.group3Ids };
            var groupCounts = new int[4];
            int cores = 0, legacyWings = 0;
            long hp = 0, pieces = 0, prices = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                var placement = catalog.placements[i];
                if (!SamePart(p, catalog.template[i]) || p.id != i + 1 || placement.partId != p.id ||
                    placement.parentObjectId != p.parentObjectId || !(placement.scale > 0) || float.IsInfinity(placement.scale) ||
                    float.IsInfinity(placement.yawDeg) || float.IsNaN(placement.yawDeg))
                    Check(false, $"catalog/template/placement mismatch at index {i}");
                if (!Vec3.IsFinite(p.position) || Math.Abs(p.position.x) > WorldChunkGrid.WorldHalfSize ||
                    Math.Abs(p.position.z) > WorldChunkGrid.WorldHalfSize || p.chunkIndex != WorldChunkGrid.GetChunkIndex(p.position) ||
                    p.chunkIndex < 0 || p.chunkIndex >= WorldChunkGrid.TotalChunks || p.zoneId < 1 || p.zoneId > 6 ||
                    p.requiredToolLevel < 1 || p.requiredToolLevel > 8 || p.maxHp <= 0 || p.hp != p.maxHp || p.paidMask != 0 ||
                    p.pieces < 3 || p.unitPrice <= 0 || p.unitPrice > 10000 || p.pickupKind < 0 || p.pickupKind > 2)
                    Check(false, $"part {p.id} position, chunk, zone, hardness, HP or payout");

                if (p.isTitanCore)
                {
                    Check(!p.isTitanPart && p.zoneId == 6 && p.titanGroup == 4 && p.isLocked && p.requiredToolLevel == 8 &&
                        p.id == catalog.corePartId && placement.prefabKind == (byte)ScrapPrefabKind.TitanCore &&
                        Vec3.SqrDistance(p.position, new Vec3(0, 2.5f, 14)) < .0001f, "locked Lv.8 core at plaza center");
                    cores++;
                }
                else if (p.isTitanPart)
                {
                    int g = p.titanGroup;
                    Check(p.zoneId == 6 && g >= 0 && g < 4 && p.isLocked == (g != 0) && p.requiredToolLevel == (g < 2 ? 7 : 8) &&
                        placement.prefabKind == (g == 0 || g == 3 ? 8 : 9) && groups[g] != null &&
                        groups[g].Length == 3 && Array.IndexOf(groups[g], p.id) >= 0, $"Titan armor {p.id}");
                    groupCounts[g]++;
                }
                else
                {
                    // Legacy Lv.7 salvage uses the same wing mesh as groups 0 and 3.
                    bool wing = placement.prefabKind == (byte)ScrapPrefabKind.TitanArmorWing;
                    if (p.zoneId > 5 || p.requiredToolLevel > 7 || p.titanGroup != -1 || p.isLocked || placement.scale > 1.60f ||
                        (wing ? p.zoneId != 5 || p.requiredToolLevel != 7 : placement.prefabKind >= Phase3WorldCatalog.ScrapPrefabCount))
                        Check(false, $"ordinary salvage {p.id} cannot use the near/far renderer");
                    if (wing && p.id <= Phase3WorldCatalog.PrefixV2PartCount) legacyWings++;
                }

                // Old saves retain authored zone labels, including starter crates in the Hub.
                if (p.id <= Phase3WorldCatalog.PrefixV2PartCount)
                {
                    legacyZones[p.zoneId]++;
                    hp += p.maxHp;
                    pieces += p.pieces;
                    prices += p.unitPrice;
                    if (p.id == Phase3WorldCatalog.PrefixV1PartCount)
                        Check(hp == 16554062 && pieces == 47227 && prices == 727247, "9,839-part save prefix");
                    if (p.id == Phase3WorldCatalog.PrefixV2PartCount)
                        Check(hp == 22406778 && pieces == 70793 && prices == 1046135 && legacyWings == 275,
                            "16,462-part save prefix and shared T5 wings");
                }
                else
                {
                    if (p.zoneId > 5 || p.zoneId != (int)WorldChunkGrid.GetZoneAt(p.position))
                        Check(false, $"expanded zone for part {p.id}");
                    if (Math.Abs(p.position.x) > 130 || Math.Abs(p.position.z) > 130) outerZones[p.zoneId]++;
                }
            }
            var expectedZones = new[] { 0, 7695, 2894, 2211, 1719, 1930, 13 };
            for (int z = 1; z <= 6; z++)
                Check(legacyZones[z] == expectedZones[z] && (z == 6 || outerZones[z] > 0), $"T{z} legacy and expanded coverage");
            for (int g = 0; g < 4; g++) Check(groupCounts[g] == 3, $"three armor parts in Titan group {g}");
            Check(cores == 1, "exactly one Titan core");
        }

        static void CheckRamps(Phase3RuntimeBootstrap b, Phase3WorldCatalogData catalog, PhysicsScene physics)
        {
            // Check the actual inclined surface AND the full vehicle corridor. Sparse point
            // samples alone miss short piles between probes, especially on the long pit ramp.
            var ramps = new (string name, Vector3 a, Vector3 b, float width)[]
            {
                ("Pit_MainDriveRamp", new Vector3(65f, 0f, 56f), new Vector3(65f, -8f, 90f), 18f),
                ("Pit_EastDriveRamp", new Vector3(150f, 0f, 56f), new Vector3(150f, -8f, 90f), 18f),
                ("T3_RampWest", new Vector3(46f, 0f, 20f), new Vector3(62f, 4.5f, 20f), 10f),
                ("T3_RampSouth", new Vector3(74f, 0f, -6f), new Vector3(74f, 4.5f, 9f), 10f),
                ("T4_DrydockRamp", new Vector3(-68f, 0f, 75f), new Vector3(-68f, 3.0f, 87f), 14f),
                ("T4_OuterDrydockRamp", new Vector3(-148f, 0f, 75f), new Vector3(-148f, 3f, 87f), 14f),
                ("T6_RampSouth", new Vector3(0f, 0f, -27f), new Vector3(0f, 2.5f, -13f), 14f),
                ("T6_RampNorth", new Vector3(0f, 0f, 55f), new Vector3(0f, 2.5f, 41f), 14f),
                ("T6_RampWest", new Vector3(-41f, 0f, 14f), new Vector3(-27f, 2.5f, 14f), 14f),
                ("T6_RampEast", new Vector3(41f, 0f, 14f), new Vector3(27f, 2.5f, 14f), 14f)
            };
            var buffer = new Collider[1];
            // Runtime piles have no scene colliders. Use the exact same prefab boxes,
            // placement yaw and uniform scale without instantiating the catalog here.
            var boxes = new Bounds[b.scrapPrefabs.Length + b.titanPrefabs.Length];
            for (int k = 0; k < boxes.Length; k++)
            {
                var prefab = k < b.scrapPrefabs.Length ? b.scrapPrefabs[k] : b.titanPrefabs[k - b.scrapPrefabs.Length];
                var box = prefab.GetComponent<BoxCollider>();
                boxes[k] = new Bounds(box.center, box.size);
            }
            foreach (var r in ramps)
            {
                Vector3 axis = r.b - r.a;
                Vector3 mid = (r.a + r.b)*.5f;
                Quaternion slope = Quaternion.LookRotation(axis,Vector3.up);
                Check(physics.Raycast(mid + Vector3.up*2,Vector3.down,out RaycastHit center,3,
                    1 << GroundLayer,QueryTriggerInteraction.Ignore) && center.collider.name == r.name,
                    $"missing drive surface {r.name}");
                Check(center.collider is BoxCollider deck &&
                    Mathf.Abs(deck.size.x * deck.transform.lossyScale.x - r.width) < .01f, $"width of {r.name}");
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
                var corridor = mid + Vector3.up * 1.9f;
                var half = new Vector3(1.6f, 1.5f, axis.magnitude * .5f);
                int n = physics.OverlapBox(corridor, half, buffer, slope, Physics.AllLayers, QueryTriggerInteraction.Ignore);
                Check(n == 0, $"obstacle on {r.name}" + (n > 0 ? " (" + buffer[0].name + ")" : ""));
                var toRamp = Quaternion.Inverse(slope);
                for (int i = 0; i < catalog.placements.Length; i++)
                {
                    var placement = catalog.placements[i];
                    var p = catalog.template[i];
                    var box = boxes[placement.prefabKind];
                    Vector3 offset = new Vector3(p.position.x, p.position.y, p.position.z) - corridor;
                    float reach = half.magnitude + (box.center.magnitude + box.extents.magnitude) * placement.scale;
                    if (offset.sqrMagnitude > reach * reach) continue;
                    var rotation = toRamp * Quaternion.Euler(0, placement.yawDeg, 0);
                    var delta = toRamp * offset + rotation * (box.center * placement.scale);
                    if (IntersectsCorridor(half, delta, rotation, box.extents * placement.scale))
                        Check(false, $"catalog part {p.id} blocks {r.name}");
                }
            }
        }

        // Separating-axis test in ramp space. The two boxes can differ in both yaw and pitch.
        static bool IntersectsCorridor(Vector3 half, Vector3 delta, Quaternion rotation, Vector3 extents)
        {
            Vector3 x = rotation * Vector3.right, y = rotation * Vector3.up, z = rotation * Vector3.forward;
            bool Separated(Vector3 axis)
            {
                float radius = half.x * Mathf.Abs(axis.x) + half.y * Mathf.Abs(axis.y) + half.z * Mathf.Abs(axis.z) +
                    extents.x * Mathf.Abs(Vector3.Dot(x, axis)) + extents.y * Mathf.Abs(Vector3.Dot(y, axis)) +
                    extents.z * Mathf.Abs(Vector3.Dot(z, axis));
                return Mathf.Abs(Vector3.Dot(delta, axis)) > radius;
            }
            bool CrossSeparated(Vector3 axis) => Separated(Vector3.Cross(axis, x)) ||
                Separated(Vector3.Cross(axis, y)) || Separated(Vector3.Cross(axis, z));
            return !(Separated(Vector3.right) || Separated(Vector3.up) || Separated(Vector3.forward) ||
                Separated(x) || Separated(y) || Separated(z) || CrossSeparated(Vector3.right) ||
                CrossSeparated(Vector3.up) || CrossSeparated(Vector3.forward));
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
            foreach (var name in new[] { "Gadget_CryoSpray", "Gadget_AcidBomb", "Gadget_BlackHole" }) Model(name);

            Check(b.scrapMaterial && b.scrapMaterial == AssetDatabase.LoadAssetAtPath<Material>(Root + "Generated/ColdNightLit.mat") &&
                b.scrapMaterial.shader && b.scrapMaterial.shader.name == "ScrapBreaker/IndustrialPropPBR" &&
                b.scrapMaterial.enableInstancing, "instanced ColdNightLit material");
            Check(b.scrapPrefabs != null && b.scrapPrefabs.Length == 8 && b.titanPrefabs != null && b.titanPrefabs.Length == 3,
                "eight scrap and three Titan prefab slots");
            string[] names = { "Scrap_WoodCrate", "Scrap_TireStack", "Scrap_OilDrum", "Scrap_CarWreck", "Scrap_Generator",
                "Scrap_SteelGirder", "Scrap_ExcavatorWreck", "Scrap_TransformerBank", "Scrap_TitanArmorWing",
                "Titan_OuterPlate", "Titan_Core" };
            for (int k = 0; k < names.Length; k++)
            {
                var prefab = k < 8 ? b.scrapPrefabs[k] : b.titanPrefabs[k - 8];
                CheckPrefab(names[k], prefab, Model(names[k]), k <= 8 ? b.scrapMaterial : null);
            }
        }

        static void CheckPrefab(string name, GameObject prefab, Mesh original, Material farMaterial)
        {
            Check(prefab && prefab.activeSelf && prefab.transform.localScale == Vector3.one &&
                prefab == AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Generated/Phase3/" + name + ".prefab"),
                name + " prefab slot");
            var box = prefab.GetComponent<BoxCollider>();
            var lg = prefab.GetComponent<LODGroup>();
            Check(box && box.enabled && !box.isTrigger && box.size.x > 0 && box.size.y > 0 && box.size.z > 0 &&
                prefab.GetComponentsInChildren<Collider>(true).Length == 1, name + " root hitbox");
            Check(lg && lg.enabled && lg.size > 0 && lg.lodCount == 3 && lg.fadeMode == LODFadeMode.None,
                name + " three discrete LODs");
            var lods = lg.GetLODs();
            float t0 = lods[0].screenRelativeTransitionHeight, t1 = lods[1].screenRelativeTransitionHeight;
            float t2 = lods[2].screenRelativeTransitionHeight;
            float scaledHeight = lg.size * 1.60f * 1.25f / 1.400415f;
            Check(t0 <= 1 && t0 > t1 && t1 > t2 && t2 > 0 && t2 <= .0005f &&
                Mathf.Approximately(t1, Mathf.Max(.048f, scaledHeight / 42f)) &&
                Mathf.Approximately(t0, Mathf.Max(.13f, t1 * 1.9f)) && scaledHeight / t1 <= 42.001f &&
                lg.size * .72f * .88f / (1.400415f * t2) > WorldChunkGrid.WorldSize * Mathf.Sqrt(2f),
                name + " LOD2 handoff and full diagonal visibility");
            var seen = new HashSet<Renderer>();
            for (int level = 0; level < 3; level++)
            {
                var renderers = lods[level].renderers;
                Check(renderers != null && renderers.Length == 1, $"{name} LOD{level} single mesh");
                var r = renderers[0] as MeshRenderer;
                Check(r && seen.Add(r) && r.enabled && r.gameObject.activeSelf && r.transform.IsChildOf(prefab.transform) &&
                    (level == 0 || (r.transform != prefab.transform && r.name.EndsWith("_LOD" + level, StringComparison.Ordinal))) &&
                    r.shadowCastingMode == (level == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off) &&
                    r.sharedMaterial && (!farMaterial || r.sharedMaterial == farMaterial), $"{name} LOD{level} renderer and material");
                var filter = r.GetComponent<MeshFilter>();
                var mesh = filter ? filter.sharedMesh : null;
                Check(mesh && mesh.vertexCount > 0 && mesh.subMeshCount == 1 && mesh.GetIndexCount(0) >= 3 &&
                    (level != 0 || mesh == original), $"{name} LOD{level} mesh");
                if (level != 0) continue;

                // FitLocalBoxCollider uses LOD0 only and a minimum width on thin axes.
                var toRoot = prefab.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                var source = original.bounds;
                var local = new Bounds(toRoot.MultiplyPoint3x4(source.center), Vector3.zero);
                for (int i = 0; i < 8; i++)
                    local.Encapsulate(toRoot.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? source.min.x : source.max.x,
                        (i & 2) == 0 ? source.min.y : source.max.y, (i & 4) == 0 ? source.min.z : source.max.z)));
                Check(Vector3.Distance(box.center, local.center) < .001f &&
                    Vector3.Distance(box.size, Vector3.Max(local.size, Vector3.one * .45f)) < .001f,
                    name + " baked collider matches LOD0 bounds");
            }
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

        // Format diagnostics only on failure. A full scatter pass checks over 100,000 breaks.
        static void CheckPart(bool condition, string reason, int partId, int paid)
        {
            if (!condition) Check(false, $"{reason} for part {partId}, paid {paid}");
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
                CheckPart(run.groundPiles.Count == expected, "scatter count", p.id, paid);
                long value = 0, refined = 0;
                int raw = 0;
                for (int i = 0; i < run.groundPiles.Count; i++)
                {
                    var pile = run.groundPiles[i];
                    CheckPart(pile.Valid && pile.pileId == first++ && pile.visualKind == p.pickupKind &&
                          pile.stock.TotalRefinedBaseValue == (i == 0 ? p.unitPrice : 0) &&
                          Mathf.Abs(pile.position.x) <= 193.5f && Mathf.Abs(pile.position.z) <= 193.5f &&
                          Vec3.SqrDistance(pile.position, p.position) <= 1.401f * 1.401f,
                        "invalid pile", p.id, paid);
                    for (int j = 0; j < i; j++)
                        CheckPart(Vec3.SqrDistance(pile.position,run.groundPiles[j].position) > .01f,
                            "overlapping scatter", p.id, paid);
                    foreach (var item in pile.stock.batches)
                        CheckPart(!item.isCompressed && item.batchId == batch++ && item.items[0].unitBasePrice == p.unitPrice,
                            "scatter batch", p.id, paid);
                    raw += pile.stock.TotalRawCount;
                    value += pile.stock.TotalBaseValue;
                    refined += pile.stock.TotalRefinedBaseValue;
                }
                CheckPart(raw == count && value == (long)count*p.unitPrice && refined == (count > 0 ? p.unitPrice : 0) &&
                      first == run.nextPileId && batch == run.nextBatchId, "scatter conservation", p.id, paid);
                run.groundPiles.Clear();
            }

            // Catalog centers stop short of the walls. Test all four clamp corners explicitly.
            var edge = new Phase3PartState { pickupKind = 0, unitPrice = 2, pieces = 3 };
            foreach (int x in new[] { -1, 1 })
            foreach (int z in new[] { -1, 1 })
            {
                edge.position = new Vec3(194f * x, 0, 194f * z);
                Phase3RuntimeBootstrap.AppendLooseDrops(run, edge, 1, true);
                Check(run.groundPiles.Count == 1 && run.groundPiles[0].position.x == 193.5f * x &&
                    run.groundPiles[0].position.z == 193.5f * z, "perimeter scatter clamp");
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
                // Distinguish the two valid saves without expanding every part into pretty-printed JSON.
                var second = b.CreateFreshSnapshot();
                second.runSeed = second.perks.seed = fresh.runSeed == 0 ? 1 : 0;
                storage.WriteAtomic(JsonUtility.ToJson(second));
                Check(!File.Exists(storage.TempPath) && File.ReadAllText(storage.BackupPath) == original,
                    "atomic replacement and backup rotation");
                Check(Load()?.runSeed == second.runSeed && !storage.RecoveredFromBackup, "read new primary after rotation");
                File.WriteAllText(storage.SavePath, "{}");
                var restored = Load();
                Check(restored != null && restored.runSeed == fresh.runSeed &&
                      storage.RecoveredFromBackup && restored.Validate(b.authoredTemplate),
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
