using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ScrapBreaker.Phase2;
using ScrapBreaker.Phase3;
using Object = UnityEngine.Object;

namespace ScrapBreaker
{
    public static class Phase3SceneBuilder
    {
        const string Root = "Assets/_Project/";
        const string SharedGenerated = Root + "Generated/";
        const string Generated = Root + "Generated/Phase3/";
        const string ScenePath = Root + "Scenes/Phase3_World.unity";

        static Material litPaletteMat;
        static Material matAsphalt, matRoad, matConcrete, matRustSteel, matDarkSteel, matPitRock;
        static Material matGlowGreen, matGlowCyan, matGlowAmber, matGlowMagenta;

        [MenuItem("Scrap Breaker/Build Phase 3 World (260m)")]
        public static void BuildPhase3World()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Directory.CreateDirectory(SharedGenerated);
            Directory.CreateDirectory(Generated);
            Directory.CreateDirectory(Root + "Scenes");
            AssetDatabase.Refresh();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EnsurePipelineAndMaterials(out var skyMat, out var volumeProfile);

            // 1. Cold Night Atmosphere & Global Post-Processing
            SetupAtmosphere(skyMat, volumeProfile);

            // 2. Persistent static terrain, sunken -8m T5 pit, elevated +4.5m T3 mill, +3m T4 shipyard, +2.5m T6 Titan plaza & roads
            var worldStatic = new GameObject("World_StaticArchitecture").transform;
            BuildTerrainAndBoundaries(worldStatic);
            BuildRoadNetworkAndLamps(worldStatic);

            // 3. 4x4 Chunk Roots (65m x 65m each covering [-130, 130]^2)
            var chunksParent = new GameObject("World_Chunks_4x4").transform;
            var chunkRoots = new Transform[WorldChunkGrid.TotalChunks];
            for (int cz = 0; cz < WorldChunkGrid.GridDim; cz++)
            {
                for (int cx = 0; cx < WorldChunkGrid.GridDim; cx++)
                {
                    int idx = cz * WorldChunkGrid.GridDim + cx;
                    var go = new GameObject("Chunk_" + cx + "_" + cz);
                    go.transform.SetParent(chunksParent, false);
                    chunkRoots[idx] = go.transform;
                }
            }

            // 4. Import all 3D models onto shared ColdNightLit SRP-batched material
            var hubPrefab = LoadModel("Hub_RecyclingStation");
            var dronePrefab = LoadModel("Drone_Hauler");
            var c4Prefab = LoadModel("Gadget_C4");
            var orbPrefab = LoadModel("Pickup_CompressedOrb");
            var pMetal = LoadModel("Pickup_MetalChunk");
            var pCircuit = LoadModel("Pickup_CircuitCore");
            var pGold = LoadModel("Pickup_RareGold");

            var toolPrefabs = new GameObject[8];
            for (int i = 0; i < 8; i++) toolPrefabs[i] = LoadModel(Phase3Catalog.Tools[i].modelName);

            var vehiclePrefabs = new GameObject[3];
            for (int i = 0; i < 3; i++) vehiclePrefabs[i] = LoadModel(VehicleCatalog.Specs[i].modelName);

            var cratePrefab = LoadModel("Scrap_WoodCrate");
            var tirePrefab = LoadModel("Scrap_TireStack");
            var drumPrefab = LoadModel("Scrap_OilDrum");
            var carPrefab = LoadModel("Scrap_CarWreck");
            var genPrefab = LoadModel("Scrap_Generator");
            var girderPrefab = LoadModel("Scrap_SteelGirder");
            var excavatorPrefab = LoadModel("Scrap_ExcavatorWreck");
            var transformerPrefab = LoadModel("Scrap_TransformerBank");
            var armorWingPrefab = LoadModel("Scrap_TitanArmorWing");
            var titanPlatePrefab = LoadModel("Titan_OuterPlate");
            var titanCorePrefab = LoadModel("Titan_Core");

            // 5. Build Central-South Hub Safe Station + Unload Platform + 3 Vehicle Garages
            Vector3 hubPos = new Vector3(0f, 0f, -98f);
            var hub = (GameObject)PrefabUtility.InstantiatePrefab(hubPrefab);
            hub.name = "Hub_RecyclingStation";
            hub.transform.position = hubPos;
            hub.transform.localScale = Vector3.one * 1.35f;
            FitLocalBoxCollider(hub);

            var unloadPlatform = BuildHubComplex(worldStatic, hubPos);

            // Spawn 3 real vehicle prefabs in their dedicated garage slots (hidden until purchased at runtime)
            Vector3[] garageSlots =
            {
                new Vector3(-16f, 0f, -94f), // DumpTrike
                new Vector3(-22f, 0f, -104f), // CrawlerMech
                new Vector3(-10f, 0.35f, -106f) // HoverSkiff
            };
            var vehicleTransforms = new Transform[3];
            for (int i = 0; i < 3; i++)
            {
                var vGo = (GameObject)PrefabUtility.InstantiatePrefab(vehiclePrefabs[i]);
                vGo.name = VehicleCatalog.Specs[i].modelName;
                vGo.transform.position = garageSlots[i];
                vGo.transform.localScale = i == 1 ? Vector3.one * 1.25f : Vector3.one * 1.15f;
                vGo.layer = 8;
                FitLocalBoxCollider(vGo);
                vehicleTransforms[i] = vGo.transform;
            }

            // 6. Build Dramatic Architectural Landmarks for All 6 Zones + Jackpot Vein Sightline Beacons & Ambient Motes
            BuildZoneArchitecture_T1Yard(worldStatic);
            BuildZoneArchitecture_T2Garage(worldStatic);
            BuildZoneArchitecture_T3SteelMill(worldStatic);
            BuildZoneArchitecture_T4Shipyard(worldStatic);
            BuildZoneArchitecture_T5EnergyPit(worldStatic);
            BuildZoneArchitecture_T6TitanPlaza(worldStatic);
            BuildJackpotVeinBeacons(worldStatic);
            BuildAmbientMotes(worldStatic);

            // 7. Player Operator & Helmet Camera (with MasterCeiling & Post-Processing)
            var operatorObj = new GameObject("Operator").AddComponent<FirstPersonController>();
            operatorObj.gameObject.layer = 10;
            var cc = operatorObj.GetComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.31f; cc.center = Vector3.up * 0.9f;
            var cam = new GameObject("Helmet").AddComponent<Camera>();
            cam.tag = "MainCamera"; cam.nearClipPlane = 0.035f; cam.farClipPlane = 420f; cam.fieldOfView = 70f;
            cam.gameObject.AddComponent<AudioListener>();
            cam.gameObject.AddComponent<MasterCeiling>();
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            operatorObj.view = cam;
            operatorObj.Place(new Vector3(0f, 0.05f, -86f), 0f); // Facing North straight toward T1 & glowing Titan Core!

            // 8. Wire Phase3RuntimeBootstrap with full AudioMixer buses, 5 BGM tracks, 30+ SFX, sparks & 126 authored parts
            var boot = new GameObject("Phase3_WorldBootstrap").AddComponent<Phase3RuntimeBootstrap>();
            boot.player = operatorObj;
            boot.hubTransform = hub.transform;
            boot.unloadPlatformTransform = unloadPlatform;
            boot.chunkRoots = chunkRoots;
            boot.vehicleTransforms = vehicleTransforms;
            boot.toolModelPrefabs = toolPrefabs;
            boot.droneModelPrefab = dronePrefab;
            boot.c4ModelPrefab = c4Prefab;
            boot.compressedOrbPrefab = orbPrefab;
            boot.loosePickupPrefabs = new[] { pMetal, pCircuit, pGold };
            boot.hitSparks = BuildHitSparks();
            ConfigureAudio(boot);

            // 9. Populate 453 High-Density Clustered Scrap Parts across T1..T6 (3.6x denser "Scrap Vein" layout + verified zero-perk Act closure!)
            var partTransforms = new List<Transform>();
            var template = new List<Phase3PartState>();
            int nextId = 1;
            int nextParentId = 1000;

            int SpawnPart(
                GameObject prefab, Vector3 pos, float yaw, float scale,
                int parentObjId, int zoneId, int reqLvl, int hp, int pieces, int unitPrice, int kind,
                string label, int titanGroup = -1, bool locked = false, bool isTitanPart = false,
                bool isTitanCore = false, bool isWood = false)
            {
                int myId = nextId++;
                Vec3 vPos = new Vec3(pos.x, pos.y, pos.z);
                int chunkIdx = WorldChunkGrid.GetChunkIndex(vPos);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.name = "Part_" + myId + "_" + label;
                go.transform.SetParent(chunkRoots[chunkIdx], true);
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
                go.transform.localScale = Vector3.one * scale;
                FitLocalBoxCollider(go);
                partTransforms.Add(go.transform);
                template.Add(new Phase3PartState
                {
                    id = myId, parentObjectId = parentObjId, zoneId = zoneId,
                    requiredToolLevel = reqLvl, maxHp = hp, hp = hp, pieces = pieces,
                    unitPrice = unitPrice, pickupKind = kind, titanGroup = titanGroup,
                    chunkIndex = chunkIdx, isLocked = locked, isTitanPart = isTitanPart,
                    isTitanCore = isTitanCore, isWood = isWood, displayName = label,
                    position = vPos
                });
                return myId;
            }

            // Deterministic golden-angle multi-prop cluster spawner ("Scrap Vein" density pattern with optional 2nd-tier vertical stack)
            void SpawnCluster(
                Vector3 center, int count, float radius, float baseScale,
                int zoneId, int reqLvl, int hp, int pieces, int unitPrice, int kind,
                GameObject[] prefabs, string[] labels, bool[] woodFlags, bool allowStack = false)
            {
                int clusterParent = nextParentId++;
                for (int k = 0; k < count; k++)
                {
                    Vector3 pos = center;
                    if (k > 0)
                    {
                        float angle = (clusterParent * 1.618f + (k - 1) * (Mathf.PI * 2f / Mathf.Max(1, count - 1)));
                        float r = radius * (0.82f + 0.18f * ((k + clusterParent) % 2));
                        pos.x = Mathf.Clamp(center.x + Mathf.Cos(angle) * r, -126f, 126f);
                        pos.z = Mathf.Clamp(center.z + Mathf.Sin(angle) * r, -126f, 126f);
                    }
                    int pIdx = (clusterParent + k) % prefabs.Length;
                    float yaw = ((clusterParent * 37 + k * 63) % 360);
                    float sc = baseScale * (k == 0 ? 1.06f : 0.94f + 0.08f * (k % 2));
                    SpawnPart(prefabs[pIdx], pos, yaw, sc, clusterParent, zoneId, reqLvl,
                        hp, pieces, unitPrice, kind, labels[pIdx], -1, false, false, false, woodFlags[pIdx]);
                }
                if (allowStack)
                {
                    int topIdx = (clusterParent + count) % prefabs.Length;
                    Vector3 stackPos = new Vector3(center.x, center.y + 1.08f * baseScale, center.z);
                    float yaw = ((clusterParent * 53 + 27) % 360);
                    SpawnPart(prefabs[topIdx], stackPos, yaw, baseScale * 0.88f, clusterParent, zoneId, reqLvl,
                        hp, pieces, unitPrice, kind, "堆叠·" + labels[topIdx], -1, false, false, false, woodFlags[topIdx]);
                }
            }

            GameObject[] t1Prefabs = { cratePrefab, tirePrefab, drumPrefab };
            string[] t1Labels = { "工业木箱", "废弃轮胎堆", "锈蚀铁皮桶" };
            bool[] t1Wood = { true, false, false };

            // --- T1 Light Yard (90 parts, all Lv.1, total base = $2,220; dense Hub gate starter + roadside breadcrumbs + 15 yard islands) ---
            SpawnPart(cratePrefab, new Vector3(-1.8f, 0f, -76f), 6f, 1.05f, 1001, 1, 1, 40, 4, 5, 0, "起步木箱 A", -1, false, false, false, true);
            SpawnPart(cratePrefab, new Vector3(1.8f, 0f, -76f), -8f, 1.05f, 1002, 1, 1, 40, 4, 5, 0, "起步木箱 B", -1, false, false, false, true);
            SpawnPart(drumPrefab, new Vector3(-3.8f, 0f, -74.5f), 22f, 1.02f, 1003, 1, 1, 45, 4, 5, 0, "起步铁桶 A", -1, false, false, false, false);
            SpawnPart(drumPrefab, new Vector3(3.8f, 0f, -74.5f), -18f, 1.02f, 1004, 1, 1, 45, 4, 5, 0, "起步铁桶 B", -1, false, false, false, false);
            SpawnPart(tirePrefab, new Vector3(-2.6f, 0f, -72.2f), 40f, 1.0f, 1005, 1, 1, 45, 4, 5, 0, "起步轮胎堆 A", -1, false, false, false, false);
            SpawnPart(tirePrefab, new Vector3(2.6f, 0f, -72.2f), -35f, 1.0f, 1006, 1, 1, 45, 4, 5, 0, "起步轮胎堆 B", -1, false, false, false, false);

            // Roadside breadcrumb clusters along Central South Highway (8 clusters x 3 = 24 parts)
            Vector3[] t1Roadside =
            {
                new Vector3(-9.5f, 0f, -68f), new Vector3(9.5f, 0f, -68f),
                new Vector3(-9.5f, 0f, -58f), new Vector3(9.5f, 0f, -58f),
                new Vector3(-9.5f, 0f, -48f), new Vector3(9.5f, 0f, -48f),
                new Vector3(-9.5f, 0f, -38f), new Vector3(9.5f, 0f, -38f)
            };
            for (int i = 0; i < t1Roadside.Length; i++)
                SpawnCluster(t1Roadside[i], 3, 2.0f, 1.04f, 1, 1, 52, 5, 5, 0, t1Prefabs, t1Labels, t1Wood);

            // 15 T1 Yard Salvage Islands across South-West & South-East (15 clusters x 4 = 60 parts)
            Vector3[] t1Islands =
            {
                new Vector3(-19f, 0f, -67f), new Vector3(-29f, 0f, -58f), new Vector3(-20f, 0f, -46f),
                new Vector3(-40f, 0f, -66f), new Vector3(-42f, 0f, -48f), new Vector3(-62f, 0f, -58f),
                new Vector3(-82f, 0f, -56f), new Vector3(-102f, 0f, -58f),
                new Vector3(19f, 0f, -67f),  new Vector3(31f, 0f, -58f),  new Vector3(22f, 0f, -46f),
                new Vector3(44f, 0f, -66f),  new Vector3(64f, 0f, -58f),  new Vector3(84f, 0f, -56f),
                new Vector3(104f, 0f, -58f)
            };
            for (int i = 0; i < t1Islands.Length; i++)
                SpawnCluster(t1Islands[i], 4, 2.5f, 1.08f, 1, 1, 58, 5, 5, 0, t1Prefabs, t1Labels, t1Wood, true);

            // --- T2 Auto Garage (West: 78 parts, all Lv.2, total base = $12,400) ---
            // 10 Car Wrecks inside the 2 carport bays, each surrounded by 3 tight scrap props (40 parts)
            for (int i = 0; i < 10; i++)
            {
                float x = i < 5 ? -56f - i * 12f : -58f - (i - 5) * 12f;
                float z = i < 5 ? -14f : 18f;
                Vector3 cPos = new Vector3(x, 0f, z);
                int pid = nextParentId++;
                SpawnPart(carPrefab, cPos, (i % 2 == 0 ? 6f : 174f), 1.08f, pid, 2, 2, 340, 12, 22, 1, "报废轿车");
                for (int s = 0; s < 3; s++)
                {
                    float ang = s * 2.094f + i * 0.7f;
                    Vector3 sub = cPos + new Vector3(Mathf.Cos(ang) * 2.9f, 0f, Mathf.Sin(ang) * 2.6f);
                    int k = (i + s) % 3;
                    SpawnPart(t1Prefabs[k], sub, ang * Mathf.Rad2Deg, 1.06f, pid, 2, 2, 240, 8, 16, 1, "汽修废料·" + t1Labels[k], -1, false, false, false, k == 0);
                }
            }
            // 8 Diesel Generators + 3 satellite props each (32 parts)
            Vector3[] t2Gens =
            {
                new Vector3(-52f, 0f, 2f), new Vector3(-68f, 0f, 2f), new Vector3(-84f, 0f, 2f), new Vector3(-102f, 0f, 2f),
                new Vector3(-56f, 0f, 34f), new Vector3(-74f, 0f, 34f), new Vector3(-92f, 0f, 34f), new Vector3(-108f, 0f, 34f)
            };
            for (int i = 0; i < t2Gens.Length; i++)
            {
                int pid = nextParentId++;
                SpawnPart(genPrefab, t2Gens[i], i * 40f, 1.15f, pid, 2, 2, 390, 10, 26, 1, "柴油发电机");
                for (int s = 0; s < 3; s++)
                {
                    float ang = s * 2.094f + i * 0.9f;
                    Vector3 sub = t2Gens[i] + new Vector3(Mathf.Cos(ang) * 2.7f, 0f, Mathf.Sin(ang) * 2.7f);
                    int k = (i + s + 1) % 3;
                    SpawnPart(t1Prefabs[k], sub, ang * Mathf.Rad2Deg, 1.04f, pid, 2, 2, 240, 8, 16, 1, "车间备件·" + t1Labels[k], -1, false, false, false, k == 0);
                }
            }
            // 2 Roadside West Salvage Clusters (stacked)
            SpawnCluster(new Vector3(-52f, 0f, -26f), 3, 2.4f, 1.06f, 2, 2, 260, 8, 16, 1, t1Prefabs, t1Labels, t1Wood, true);
            SpawnCluster(new Vector3(-86f, 0f, -26f), 3, 2.4f, 1.06f, 2, 2, 260, 8, 16, 1, t1Prefabs, t1Labels, t1Wood, true);

            // --- T3 Rust Steel Mill (East: 36 Lv.3 outer + 60 Lv.4 mill/upper deck = 96 parts, total base = $108,720) ---
            GameObject[] t3Lv3Prefabs = { girderPrefab, drumPrefab, genPrefab };
            string[] t3Lv3Labels = { "炼钢外围钢梁", "重型废料桶组", "废弃鼓风机" };
            bool[] t3Wood = { false, false, false };
            Vector3[] t3Lv3Clusters =
            {
                new Vector3(48f, 0f, -24f), new Vector3(60f, 0f, -24f), new Vector3(72f, 0f, -24f), new Vector3(84f, 0f, -24f),
                new Vector3(96f, 0f, -24f), new Vector3(110f, 0f, -24f),
                new Vector3(48f, 0f, -13f), new Vector3(60f, 0f, -13f), new Vector3(88f, 0f, -13f), new Vector3(100f, 0f, -13f),
                new Vector3(112f, 0f, -13f), new Vector3(116f, 0f, -2f)
            };
            for (int i = 0; i < t3Lv3Clusters.Length; i++)
                SpawnCluster(t3Lv3Clusters[i], 3, 2.4f, 1.12f, 3, 3, 1050, 14, 55, 1, t3Lv3Prefabs, t3Lv3Labels, t3Wood, i % 2 == 0);

            GameObject[] t3Lv4Prefabs = { girderPrefab, genPrefab, girderPrefab };
            string[] t3Lv4Labels = { "重型高炉钢构", "高炉配电模块", "轧钢支撑梁" };
            Vector3[] t3Lv4Ground =
            {
                new Vector3(54f, 0f, 4f), new Vector3(66f, 0f, 4f), new Vector3(88f, 0f, 4f), new Vector3(100f, 0f, 4f),
                new Vector3(112f, 0f, 4f), new Vector3(118f, 0f, 20f),
                new Vector3(54f, 0f, 37f), new Vector3(66f, 0f, 37f), new Vector3(78f, 0f, 37f), new Vector3(90f, 0f, 37f),
                new Vector3(102f, 0f, 37f), new Vector3(114f, 0f, 37f)
            };
            for (int i = 0; i < t3Lv4Ground.Length; i++)
                SpawnCluster(t3Lv4Ground[i], 3, 2.5f, 1.18f, 3, 4, 1950, 18, 75, 1, t3Lv4Prefabs, t3Lv4Labels, t3Wood);

            // Upper Steel Mill Mezzanine Deck (Y = 4.5m, 8 clusters x 3 = 24 parts, keeping West & South ramp landings clear)
            Vector3[] t3Upper =
            {
                new Vector3(70f, 4.5f, 15f), new Vector3(80f, 4.5f, 15f), new Vector3(90f, 4.5f, 15f), new Vector3(99f, 4.5f, 15f),
                new Vector3(70f, 4.5f, 25f), new Vector3(80f, 4.5f, 25f), new Vector3(90f, 4.5f, 25f), new Vector3(99f, 4.5f, 25f)
            };
            for (int i = 0; i < t3Upper.Length; i++)
                SpawnCluster(t3Upper[i], 3, 2.2f, 1.16f, 3, 4, 2100, 18, 75, 1, t3Lv4Prefabs, t3Lv4Labels, t3Wood);

            // --- T4 Heavy Shipyard (North-West: 36 Lv.5 lower + 48 Lv.6 drydock = 84 parts, total base = $400,320) ---
            GameObject[] t4Lv5Prefabs = { excavatorPrefab, girderPrefab, genPrefab };
            string[] t4Lv5Labels = { "报废重型挖掘机", "船坞重钢梁", "船用柴油机组" };
            Vector3[] t4Lv5Clusters =
            {
                new Vector3(-46f, 0f, 59f), new Vector3(-61f, 0f, 59f), new Vector3(-76f, 0f, 59f), new Vector3(-91f, 0f, 59f), new Vector3(-108f, 0f, 59f),
                new Vector3(-46f, 0f, 70f), new Vector3(-56f, 0f, 70f), new Vector3(-82f, 0f, 70f), new Vector3(-96f, 0f, 70f), new Vector3(-112f, 0f, 70f),
                new Vector3(-94f, 0f, 81f), new Vector3(-112f, 0f, 81f)
            };
            for (int i = 0; i < t4Lv5Clusters.Length; i++)
                SpawnCluster(t4Lv5Clusters[i], 3, 2.8f, 1.22f, 4, 5, 4800, 24, 160, 1, t4Lv5Prefabs, t4Lv5Labels, t3Wood);

            // Upper Drydock Deck (Y = 3.0m, 16 clusters x 3 = 48 parts, keeping T4_DrydockRamp landing at X=-68, Z=87 clear)
            GameObject[] t4Lv6Prefabs = { excavatorPrefab, girderPrefab, transformerPrefab };
            string[] t4Lv6Labels = { "干船坞龙门残骸", "船体装甲桁架", "港口变电箱" };
            Vector3[] t4Lv6Clusters =
            {
                new Vector3(-44f, 3.0f, 94f), new Vector3(-56f, 3.0f, 94f), new Vector3(-80f, 3.0f, 94f), new Vector3(-94f, 3.0f, 94f), new Vector3(-110f, 3.0f, 94f),
                new Vector3(-44f, 3.0f, 105f), new Vector3(-58f, 3.0f, 105f), new Vector3(-72f, 3.0f, 105f), new Vector3(-86f, 3.0f, 105f), new Vector3(-100f, 3.0f, 105f), new Vector3(-114f, 3.0f, 105f),
                new Vector3(-48f, 3.0f, 116f), new Vector3(-64f, 3.0f, 116f), new Vector3(-80f, 3.0f, 116f), new Vector3(-96f, 3.0f, 116f), new Vector3(-112f, 3.0f, 116f)
            };
            for (int i = 0; i < t4Lv6Clusters.Length; i++)
                SpawnCluster(t4Lv6Clusters[i], 3, 2.7f, 1.28f, 4, 6, 7600, 26, 210, 2, t4Lv6Prefabs, t4Lv6Labels, t3Wood);

            // --- T5 Sunken Energy Pit (North-East: 24 Lv.6 staging + 68 Lv.7 deep pit = 92 parts, total base = $2,195,040) ---
            GameObject[] t5Lv6Prefabs = { transformerPrefab, girderPrefab, genPrefab };
            string[] t5Lv6Labels = { "高压变电站节点", "深坑电缆桁架", "稳压电容柜" };
            Vector3[] t5Lv6Clusters =
            {
                new Vector3(42f, 0f, 50f), new Vector3(50f, 0f, 50f), new Vector3(84f, 0f, 50f), new Vector3(102f, 0f, 50f),
                new Vector3(42f, -8f, 70f), new Vector3(42f, -8f, 84f), new Vector3(88f, -8f, 70f), new Vector3(104f, -8f, 82f)
            };
            for (int i = 0; i < t5Lv6Clusters.Length; i++)
                SpawnCluster(t5Lv6Clusters[i], 3, 2.7f, 1.28f, 5, 6, 13500, 34, 520, 1, t5Lv6Prefabs, t5Lv6Labels, t3Wood);

            GameObject[] t5Lv7Prefabs = { transformerPrefab, armorWingPrefab, transformerPrefab, girderPrefab };
            string[] t5Lv7Labels = { "深坑超高压能源阵", "深坑机甲装甲残骸", "高能反应堆电容", "超导支撑骨架" };
            bool[] t5Wood = { false, false, false, false };
            Vector3[] t5Lv7Clusters =
            {
                new Vector3(40f, -8f, 96f), new Vector3(56f, -8f, 96f), new Vector3(74f, -8f, 96f), new Vector3(90f, -8f, 96f), new Vector3(106f, -8f, 96f), new Vector3(120f, -8f, 96f),
                new Vector3(40f, -8f, 108f), new Vector3(56f, -8f, 108f), new Vector3(72f, -8f, 108f), new Vector3(88f, -8f, 108f), new Vector3(104f, -8f, 108f), new Vector3(120f, -8f, 108f),
                new Vector3(44f, -8f, 120f), new Vector3(62f, -8f, 120f), new Vector3(80f, -8f, 120f), new Vector3(98f, -8f, 120f), new Vector3(114f, -8f, 120f)
            };
            for (int i = 0; i < t5Lv7Clusters.Length; i++)
                SpawnCluster(t5Lv7Clusters[i], 4, 3.0f, 1.32f, 5, 7, 22000, 42, 620, 2, t5Lv7Prefabs, t5Lv7Labels, t5Wood);

            // --- T6 Center Titan Reactor Plaza (Y = +2.5m, center (0, 2.5, 14): 12 Parts in 4 Locked Groups + Quantum-Only Core!) ---
            Vector3 titanCenter = new Vector3(0f, 2.5f, 14f);
            int[] g0 = new int[3], g1 = new int[3], g2 = new int[3], g3 = new int[3];

            // Group 0: Outer Shield Wings (radius 14.5m, Lv.7, unlocked at start)
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f;
                float rad = ang * Mathf.Deg2Rad;
                Vector3 p = titanCenter + new Vector3(Mathf.Sin(rad) * 14.5f, 0f, Mathf.Cos(rad) * 14.5f);
                g0[i] = SpawnPart(armorWingPrefab, p, ang + 180f, 1.75f, 9000, 6, 7, 180000, 25, 2000, 2, "泰坦 I 组·外环护盾翼", 0, false, true, false);
            }
            // Group 1: Secondary Cooling Plates (radius 10.5m, Lv.7, locked until Group 0 cleared)
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f + 60f;
                float rad = ang * Mathf.Deg2Rad;
                Vector3 p = titanCenter + new Vector3(Mathf.Sin(rad) * 10.5f, 0f, Mathf.Cos(rad) * 10.5f);
                g1[i] = SpawnPart(titanPlatePrefab, p, ang + 180f, 1.55f, 9000, 6, 7, 240000, 28, 2400, 2, "泰坦 II 组·冷却外甲", 1, true, true, false);
            }
            // Group 2: Inner Stabilizer Armor (radius 7.2m, Lv.8, locked until Group 1 cleared)
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f;
                float rad = ang * Mathf.Deg2Rad;
                Vector3 p = titanCenter + new Vector3(Mathf.Sin(rad) * 7.2f, 0.4f, Mathf.Cos(rad) * 7.2f);
                g2[i] = SpawnPart(titanPlatePrefab, p, ang + 180f, 1.65f, 9000, 6, 8, 320000, 30, 2800, 2, "泰坦 III 组·稳压内甲", 2, true, true, false);
            }
            // Group 3: Core Containment Wings (radius 4.6m, Lv.8, locked until Group 2 cleared)
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f + 60f;
                float rad = ang * Mathf.Deg2Rad;
                Vector3 p = titanCenter + new Vector3(Mathf.Sin(rad) * 4.6f, 1.0f, Mathf.Cos(rad) * 4.6f);
                g3[i] = SpawnPart(armorWingPrefab, p, ang + 180f, 1.45f, 9000, 6, 8, 380000, 32, 3200, 2, "泰坦 IV 组·核心约束翼", 3, true, true, false);
            }
            // Final Core: Towering Central Reactor Core (Lv.8 Quantum Handheld ONLY!)
            int coreId = SpawnPart(titanCorePrefab, titanCenter, 0f, 2.4f, 9000, 6, 8, 450000, 40, 4000, 2, "沉睡泰坦·终极核心", 4, true, false, true);

            // Configure initial snapshot template & vehicles
            boot.partTransforms = partTransforms.ToArray();
            boot.authoredTemplate = template;
            boot.state.titan.group0Ids = g0;
            boot.state.titan.group1Ids = g1;
            boot.state.titan.group2Ids = g2;
            boot.state.titan.group3Ids = g3;
            boot.state.titan.corePartId = coreId;
            boot.state.vehicles.Clear();
            for (int i = 0; i < 3; i++)
            {
                var spec = VehicleCatalog.Specs[i];
                Vec3 slot = new Vec3(garageSlots[i].x, garageSlots[i].y, garageSlots[i].z);
                boot.state.vehicles.Add(new VehicleState
                {
                    vehicleId = spec.vehicleId,
                    kind = spec.kind,
                    owned = false,
                    cargoTier = 0,
                    position = slot,
                    garageSlotPos = slot,
                    yawDegrees = 0f,
                    unloadLock = true,
                    cargo = new BatchInventory(spec.cargoCapacities[0])
                });
            }

            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Failed to save " + ScenePath);
            RegisterSceneInBuildSettings(ScenePath);
            Debug.Log("Phase 3 World (260m x 260m) built successfully: " + template.Count + " parts across 6 tiers, 16 chunks, 3 vehicles, 12-part Titan.");
        }

        // =========================================================================
        // TERRAIN, RAMP & LANDMARK ARCHITECTURE HELPERS
        // =========================================================================

        static void BuildTerrainAndBoundaries(Transform parent)
        {
            // Seamless split floor leaving [-130..30] & [30..130, -130..56] at Y=0, and NE pit [30..130, 56..130] sunken to Y=-8m!
            AddBlock("Ground_WestMain", new Vector3(-50f, -0.5f, 0f), new Vector3(160f, 1f, 260f), matAsphalt, parent, 9);
            AddBlock("Ground_SouthEast", new Vector3(80f, -0.5f, -37f), new Vector3(100f, 1f, 186f), matAsphalt, parent, 9);
            AddBlock("Ground_T5_DeepPitFloor", new Vector3(80f, -8.5f, 93f), new Vector3(100f, 1f, 74f), matPitRock, parent, 9);

            // Sunken pit retaining walls (leaving an 18m-wide ramp cut at X in [56..74], Z=56)
            AddBlock("PitWall_West", new Vector3(29.5f, -4f, 93f), new Vector3(1f, 8f, 74f), matConcrete, parent, 9);
            AddBlock("PitWall_SouthL", new Vector3(43f, -4f, 55.5f), new Vector3(26f, 8f, 1f), matConcrete, parent, 9);
            AddBlock("PitWall_SouthR", new Vector3(102f, -4f, 55.5f), new Vector3(56f, 8f, 1f), matConcrete, parent, 9);

            // Wide driveable ramp into T5 Energy Deep Pit (flush with Ground_SouthEast edge Z=56, Y=0 down to Z=90, Y=-8m)
            AddRamp("Pit_MainDriveRamp", new Vector3(65f, 0f, 56f), new Vector3(65f, -8f, 90f), 18f, matRoad, parent, 9);
            AddRamp("Pit_RampRailL", new Vector3(55.7f, 0.5f, 56f), new Vector3(55.7f, -7.5f, 90f), 0.6f, matGlowMagenta, parent, 0);
            AddRamp("Pit_RampRailR", new Vector3(74.3f, 0.5f, 56f), new Vector3(74.3f, -7.5f, 90f), 0.6f, matGlowCyan, parent, 0);

            // Perimeter industrial fortress walls around 260m x 260m world
            AddBlock("Perimeter_West", new Vector3(-130.5f, 4f, 0f), new Vector3(1f, 10f, 262f), matDarkSteel, parent, 0);
            AddBlock("Perimeter_East", new Vector3(130.5f, 4f, 0f), new Vector3(1f, 10f, 262f), matDarkSteel, parent, 0);
            AddBlock("Perimeter_South", new Vector3(0f, 4f, -130.5f), new Vector3(262f, 10f, 1f), matDarkSteel, parent, 0);
            AddBlock("Perimeter_North", new Vector3(0f, 4f, 130.5f), new Vector3(262f, 10f, 1f), matDarkSteel, parent, 0);
            // Pit-depth outer backing walls on NE corner
            AddBlock("Perimeter_EastPit", new Vector3(130.5f, -4f, 93f), new Vector3(1f, 8f, 76f), matPitRock, parent, 0);
            AddBlock("Perimeter_NorthPit", new Vector3(80f, -4f, 130.5f), new Vector3(102f, 8f, 1f), matPitRock, parent, 0);
        }

        static Transform BuildHubComplex(Transform parent, Vector3 hubPos)
        {
            var hubRoot = new GameObject("Hub_Complex").transform;
            hubRoot.SetParent(parent, false);

            // Concrete apron pad
            AddBlock("Hub_Apron", new Vector3(0f, 0.03f, -96f), new Vector3(56f, 0.06f, 36f), matConcrete, hubRoot, 9);
            // Safe-Green Unload Platform (large drive-in crusher bay for vehicles!)
            var platform = AddBlock("Hub_UnloadPlatform", new Vector3(14f, 0.08f, -92f), new Vector3(18f, 0.12f, 14f), matDarkSteel, hubRoot, 9);
            AddDecorBlock("Hub_UnloadTrimN", new Vector3(14f, 0.16f, -85f), new Vector3(18.2f, 0.08f, 0.35f), matGlowGreen, hubRoot);
            AddDecorBlock("Hub_UnloadTrimS", new Vector3(14f, 0.16f, -99f), new Vector3(18.2f, 0.08f, 0.35f), matGlowGreen, hubRoot);
            AddDecorBlock("Hub_UnloadTrimE", new Vector3(23f, 0.16f, -92f), new Vector3(0.35f, 0.08f, 14.2f), matGlowGreen, hubRoot);
            AddDecorBlock("Hub_UnloadTrimW", new Vector3(5f, 0.16f, -92f), new Vector3(0.35f, 0.08f, 14.2f), matGlowGreen, hubRoot);

            // 3 Vehicle Garage Bays (West side of Hub)
            AddBlock("Garage_CanopyRoof", new Vector3(-16f, 5.2f, -99f), new Vector3(20f, 0.35f, 18f), matDarkSteel, hubRoot, 0);
            AddBlock("Garage_PillarNW", new Vector3(-25.5f, 2.6f, -90.5f), new Vector3(0.6f, 5.2f, 0.6f), matRustSteel, hubRoot, 0);
            AddBlock("Garage_PillarNE", new Vector3(-6.5f, 2.6f, -90.5f), new Vector3(0.6f, 5.2f, 0.6f), matRustSteel, hubRoot, 0);
            AddBlock("Garage_PillarSW", new Vector3(-25.5f, 2.6f, -107.5f), new Vector3(0.6f, 5.2f, 0.6f), matRustSteel, hubRoot, 0);
            AddBlock("Garage_PillarSE", new Vector3(-6.5f, 2.6f, -107.5f), new Vector3(0.6f, 5.2f, 0.6f), matRustSteel, hubRoot, 0);
            AddBlock("Garage_SignStrip", new Vector3(-16f, 5.15f, -90f), new Vector3(16f, 0.25f, 0.2f), matGlowCyan, hubRoot, 0);

            // Hub North Exit Neon Gantry Arch
            BuildGantryArch("Hub_NorthArch", new Vector3(0f, 0f, -79f), 16f, 8.5f, 0f, matGlowGreen, hubRoot);

            SpawnPointLight("Hub_Light_SafeGreen", new Vector3(14f, 4.5f, -92f), "6EC9A4", 12f, 22f, hubRoot);
            SpawnPointLight("Hub_Light_WarmWork", new Vector3(0f, 5.5f, -90f), "F2E4CC", 16f, 26f, hubRoot);
            SpawnPointLight("Hub_Light_GarageCyan", new Vector3(-16f, 4.4f, -98f), "B2CCE0", 12f, 22f, hubRoot);

            return platform.transform;
        }

        static void BuildRoadNetworkAndLamps(Transform parent)
        {
            var roadRoot = new GameObject("World_RoadNetwork").transform;
            roadRoot.SetParent(parent, false);

            // Central North-South Highway (Hub -> Titan Plaza South Ramp)
            AddBlock("Road_CentralSouth", new Vector3(0f, 0.02f, -53f), new Vector3(12f, 0.04f, 52f), matRoad, roadRoot, 9);
            // West-East Cross Highway (T2 Auto Garage <-> Titan Plaza <-> T3 Steel Mill)
            AddBlock("Road_WestMain", new Vector3(-78f, 0.02f, -34f), new Vector3(104f, 0.04f, 10f), matRoad, roadRoot, 9);
            AddBlock("Road_EastMain", new Vector3(78f, 0.02f, -34f), new Vector3(104f, 0.04f, 10f), matRoad, roadRoot, 9);
            // North Ring Highway (T4 Shipyard <-> Titan Plaza North <-> T5 Pit Ramp Entrance)
            AddBlock("Road_NorthRing", new Vector3(0f, 0.02f, 52f), new Vector3(160f, 0.04f, 10f), matRoad, roadRoot, 9);

            // Street Lamp Towers along Main Boulevards
            Vector3[] lampPositions =
            {
                new Vector3(-7.5f, 0f, -66f), new Vector3(7.5f, 0f, -66f),
                new Vector3(-7.5f, 0f, -44f), new Vector3(7.5f, 0f, -44f),
                new Vector3(-42f, 0f, -28f),  new Vector3(42f, 0f, -28f),
                new Vector3(-42f, 0f, 46f),   new Vector3(42f, 0f, 46f),
                new Vector3(-80f, 0f, 46f),   new Vector3(65f, 0f, 46f)
            };
            for (int i = 0; i < lampPositions.Length; i++)
                BuildStreetLamp("Lamp_" + i, lampPositions[i], i >= 8 ? matGlowMagenta : matGlowAmber, roadRoot);
        }

        static void BuildZoneArchitecture_T1Yard(Transform parent)
        {
            var root = new GameObject("Arch_T1_LightYard").transform;
            root.SetParent(parent, false);
            // Low perimeter divider walls & salvage yard stalls
            AddBlock("T1_DividerW", new Vector3(-30f, 1.0f, -72f), new Vector3(24f, 2f, 0.6f), matConcrete, root, 0);
            AddBlock("T1_DividerE", new Vector3(30f, 1.0f, -72f), new Vector3(24f, 2f, 0.6f), matConcrete, root, 0);
            AddBlock("T1_ContainerWallW", new Vector3(-48f, 1.8f, -60f), new Vector3(3.2f, 3.6f, 12f), matRustSteel, root, 0);
            AddBlock("T1_ContainerWallE", new Vector3(52f, 1.8f, -60f), new Vector3(3.2f, 3.6f, 12f), matRustSteel, root, 0);
        }

        static void BuildZoneArchitecture_T2Garage(Transform parent)
        {
            var root = new GameObject("Arch_T2_AutoGarage").transform;
            root.SetParent(parent, false);
            BuildGantryArch("T2_EntryArch", new Vector3(-40f, 0f, 2f), 14f, 8f, 90f, matGlowAmber, root);

            // Two large open-sided industrial carport bays
            for (int bay = 0; bay < 2; bay++)
            {
                float cz = bay == 0 ? -14f : 18f;
                AddBlock("T2_Roof_" + bay, new Vector3(-80f, 6.8f, cz), new Vector3(62f, 0.45f, 15f), matDarkSteel, root, 0);
                AddBlock("T2_Trim_" + bay, new Vector3(-80f, 6.55f, cz + 7.5f), new Vector3(60f, 0.25f, 0.25f), matGlowAmber, root, 0);
                for (int p = 0; p < 5; p++)
                {
                    float px = -108f + p * 14f;
                    AddBlock("T2_ColN_" + bay + "_" + p, new Vector3(px, 3.4f, cz + 6.8f), new Vector3(0.7f, 6.8f, 0.7f), matRustSteel, root, 0);
                    AddBlock("T2_ColS_" + bay + "_" + p, new Vector3(px, 3.4f, cz - 6.8f), new Vector3(0.7f, 6.8f, 0.7f), matRustSteel, root, 0);
                }
            }
            SpawnPointLight("T2_BayLight1", new Vector3(-76f, 6.0f, -14f), "E8AE72", 16f, 34f, root);
            SpawnPointLight("T2_BayLight2", new Vector3(-76f, 6.0f, 18f), "E8AE72", 16f, 34f, root);
        }

        static void BuildZoneArchitecture_T3SteelMill(Transform parent)
        {
            var root = new GameObject("Arch_T3_SteelMill").transform;
            root.SetParent(parent, false);
            BuildGantryArch("T3_EntryArch", new Vector3(40f, 0f, 14f), 16f, 9f, 90f, matGlowAmber, root);

            // Towering 15m steel mill skeletal hall + chimney stacks
            for (int i = 0; i < 5; i++)
            {
                float x = 50f + i * 16f;
                AddBlock("T3_PillarS_" + i, new Vector3(x, 7.5f, -4f), new Vector3(1.1f, 15f, 1.1f), matRustSteel, root, 0);
                AddBlock("T3_PillarN_" + i, new Vector3(x, 7.5f, 44f), new Vector3(1.1f, 15f, 1.1f), matRustSteel, root, 0);
                AddBlock("T3_RoofTruss_" + i, new Vector3(x, 14.8f, 20f), new Vector3(1.0f, 1.2f, 50f), matRustSteel, root, 0);
            }
            AddBlock("T3_RoofSpine", new Vector3(82f, 15.6f, 20f), new Vector3(68f, 0.8f, 4f), matDarkSteel, root, 0);
            // Two towering smelter chimneys
            AddBlock("T3_Smokestack1", new Vector3(114f, 13f, 8f), new Vector3(4.5f, 26f, 4.5f), matRustSteel, root, 0);
            AddBlock("T3_Smokestack2", new Vector3(114f, 13f, 28f), new Vector3(4.5f, 26f, 4.5f), matRustSteel, root, 0);
            AddBlock("T3_FurnaceGlow", new Vector3(111.5f, 4f, 18f), new Vector3(0.4f, 6f, 14f), matGlowAmber, root, 0);

            // Walkable/Driveable +4.5m Elevated Steel Mezzanine Deck + 2 Wide Steel Ramps (centered cleanly between pillars at X=66 and X=82)
            AddBlock("T3_UpperDeck", new Vector3(83f, 4.25f, 20f), new Vector3(42f, 0.5f, 22f), matDarkSteel, root, 9);
            AddRamp("T3_RampWest", new Vector3(46f, 0f, 20f), new Vector3(62f, 4.5f, 20f), 10f, matRoad, root, 9);
            AddRamp("T3_RampSouth", new Vector3(74f, 0f, -6f), new Vector3(74f, 4.5f, 9f), 10f, matRoad, root, 9);

            SpawnPointLight("T3_FurnaceLight1", new Vector3(84f, 11f, 20f), "E08B58", 22f, 48f, root);
        }

        static void BuildZoneArchitecture_T4Shipyard(Transform parent)
        {
            var root = new GameObject("Arch_T4_Shipyard").transform;
            root.SetParent(parent, false);
            BuildGantryArch("T4_EntryArch", new Vector3(-76f, 0f, 54f), 18f, 10f, 0f, matGlowCyan, root);

            // +3.0m Elevated Concrete Drydock Platform + Wide Ramp
            AddBlock("T4_DrydockPlatform", new Vector3(-78f, 1.5f, 104f), new Vector3(84f, 3.0f, 34f), matConcrete, root, 9);
            AddRamp("T4_DrydockRamp", new Vector3(-68f, 0f, 75f), new Vector3(-68f, 3.0f, 87f), 14f, matRoad, root, 9);

            // Iconic 22m-tall Heavy Port Gantry Crane spanning the drydock
            AddBlock("T4_CraneLegSW", new Vector3(-104f, 11f, 86f), new Vector3(2.2f, 22f, 2.2f), matRustSteel, root, 0);
            AddBlock("T4_CraneLegSE", new Vector3(-52f, 11f, 86f), new Vector3(2.2f, 22f, 2.2f), matRustSteel, root, 0);
            AddBlock("T4_CraneLegNW", new Vector3(-104f, 11f, 118f), new Vector3(2.2f, 22f, 2.2f), matRustSteel, root, 0);
            AddBlock("T4_CraneLegNE", new Vector3(-52f, 11f, 118f), new Vector3(2.2f, 22f, 2.2f), matRustSteel, root, 0);
            AddBlock("T4_CraneBridgeS", new Vector3(-78f, 21.5f, 86f), new Vector3(64f, 2.4f, 2.6f), matRustSteel, root, 0);
            AddBlock("T4_CraneBridgeN", new Vector3(-78f, 21.5f, 118f), new Vector3(64f, 2.4f, 2.6f), matRustSteel, root, 0);
            AddBlock("T4_CraneBeamW", new Vector3(-104f, 21.5f, 102f), new Vector3(2.4f, 2.4f, 36f), matDarkSteel, root, 0);
            AddBlock("T4_CraneBeamE", new Vector3(-52f, 21.5f, 102f), new Vector3(2.4f, 2.4f, 36f), matDarkSteel, root, 0);
            AddBlock("T4_CraneBeacon", new Vector3(-78f, 23.2f, 86f), new Vector3(12f, 0.5f, 0.5f), matGlowCyan, root, 0);

            SpawnPointLight("T4_DockLight", new Vector3(-78f, 14f, 96f), "A8CBE0", 22f, 52f, root);
        }

        static void BuildZoneArchitecture_T5EnergyPit(Transform parent)
        {
            var root = new GameObject("Arch_T5_EnergyPit").transform;
            root.SetParent(parent, false);
            BuildGantryArch("T5_PitEntryArch", new Vector3(65f, 0f, 56f), 20f, 10.5f, 0f, matGlowMagenta, root);

            // 4 Towering Energy Obelisk Pylons rising from the -8m pit floor up to +10m!
            Vector3[] pylons =
            {
                new Vector3(38f, -8f, 64f), new Vector3(120f, -8f, 64f),
                new Vector3(38f, -8f, 122f), new Vector3(120f, -8f, 122f)
            };
            for (int i = 0; i < pylons.Length; i++)
            {
                AddBlock("T5_PylonBody_" + i, pylons[i] + new Vector3(0f, 9f, 0f), new Vector3(2.6f, 18f, 2.6f), matDarkSteel, root, 0);
                AddBlock("T5_PylonArc_" + i, pylons[i] + new Vector3(0f, 12f, 0f), new Vector3(2.9f, 7f, 0.5f), matGlowMagenta, root, 0);
            }
            // High-voltage conduit strip running across pit floor (non-colliding decor so vehicles glide smoothly)
            AddDecorBlock("T5_PitConduit", new Vector3(80f, -7.95f, 102f), new Vector3(86f, 0.1f, 1.4f), matGlowCyan, root);
            SpawnPointLight("T5_PitArcLight1", new Vector3(72f, 0f, 102f), "8C68B8", 24f, 54f, root);
            SpawnPointLight("T5_PitArcLight2", new Vector3(106f, -1f, 104f), "69B4C9", 20f, 46f, root);
        }

        static void BuildZoneArchitecture_T6TitanPlaza(Transform parent)
        {
            var root = new GameObject("Arch_T6_TitanPlaza").transform;
            root.SetParent(parent, false);
            Vector3 c = new Vector3(0f, 0f, 14f);

            // Monumental +2.5m Elevated Plaza Base with 4 Wide Cardinal Ramps (100% driveable & walkable)
            AddBlock("T6_PlazaBase", new Vector3(c.x, 1.25f, c.z), new Vector3(54f, 2.5f, 54f), matConcrete, root, 9);
            AddRamp("T6_RampSouth", new Vector3(0f, 0f, -27f), new Vector3(0f, 2.5f, -13f), 14f, matRoad, root, 9);
            AddRamp("T6_RampNorth", new Vector3(0f, 0f, 55f), new Vector3(0f, 2.5f, 41f), 14f, matRoad, root, 9);
            AddRamp("T6_RampWest", new Vector3(-41f, 0f, 14f), new Vector3(-27f, 2.5f, 14f), 14f, matRoad, root, 9);
            AddRamp("T6_RampEast", new Vector3(41f, 0f, 14f), new Vector3(27f, 2.5f, 14f), 14f, matRoad, root, 9);

            // Glowing Cyan Energy Perimeter Strips around the Plaza Deck (non-colliding decor so vehicles drive smoothly off all 4 ramps)
            AddDecorBlock("T6_GlowN", new Vector3(0f, 2.55f, 40.5f), new Vector3(52f, 0.12f, 0.5f), matGlowCyan, root);
            AddDecorBlock("T6_GlowS", new Vector3(0f, 2.55f, -12.5f), new Vector3(52f, 0.12f, 0.5f), matGlowCyan, root);
            AddDecorBlock("T6_GlowW", new Vector3(-26.5f, 2.55f, 14f), new Vector3(0.5f, 0.12f, 52f), matGlowCyan, root);
            AddDecorBlock("T6_GlowE", new Vector3(26.5f, 2.55f, 14f), new Vector3(0.5f, 0.12f, 52f), matGlowCyan, root);

            // 4 Towering 22m Spotlight Monolith Towers visible from the entire 260m map!
            Vector3[] corners =
            {
                new Vector3(-24f, 2.5f, -10f), new Vector3(24f, 2.5f, -10f),
                new Vector3(-24f, 2.5f, 38f),  new Vector3(24f, 2.5f, 38f)
            };
            for (int i = 0; i < corners.Length; i++)
            {
                AddBlock("T6_Tower_" + i, corners[i] + new Vector3(0f, 10f, 0f), new Vector3(2.4f, 20f, 2.4f), matDarkSteel, root, 0);
                AddBlock("T6_TowerBeacon_" + i, corners[i] + new Vector3(0f, 17f, 0f), new Vector3(2.8f, 4.5f, 2.8f), matGlowCyan, root, 0);
            }

            // Central Hero Lights illuminating the 12-part Sleeping Titan (restrained reactor teal + warm tungsten rim)
            SpawnPointLight("T6_CoreHeroLight", new Vector3(0f, 12f, 14f), "56BED1", 30f, 52f, root);
            SpawnPointLight("T6_PlazaRimLight", new Vector3(0f, 6f, -2f), "E6C28A", 14f, 36f, root);
        }

        static void BuildJackpotVeinBeacons(Transform parent)
        {
            var root = new GameObject("World_JackpotVeinBeacons").transform;
            root.SetParent(parent, false);

            void Beacon(string name, Vector3 pos, float height, Material glowMat, string lightHex)
            {
                // Grounded industrial mast + restrained beacon cap (no gaudy neon walls)
                AddDecorBlock(name + "_Mast", pos + new Vector3(0f, height * 0.5f, 0f), new Vector3(0.14f, height, 0.14f), matDarkSteel, root);
                AddDecorBlock(name + "_Cap", pos + new Vector3(0f, height + 0.35f, 0f), new Vector3(0.32f, 0.7f, 0.32f), glowMat, root);
                SpawnPointLight(name + "_Light", pos + new Vector3(0f, 4.6f, 0f), lightHex, 10f, 20f, root);
            }

            Beacon("Vein_T2_WestCore", new Vector3(-84f, 0f, 2f), 7.5f, matGlowAmber, "E8A65E");
            Beacon("Vein_T3_UpperMill", new Vector3(84f, 4.5f, 20f), 8.5f, matGlowAmber, "E08A4F");
            Beacon("Vein_T4_Drydock", new Vector3(-86f, 3.0f, 105f), 9.5f, matGlowCyan, "7EC4DB");
            Beacon("Vein_T5_DeepPitW", new Vector3(56f, -8.0f, 108f), 11f, matGlowMagenta, "9C72C9");
            Beacon("Vein_T5_DeepPitE", new Vector3(104f, -8.0f, 108f), 11f, matGlowCyan, "6BB9CC");
        }

        static void BuildAmbientMotes(Transform parent)
        {
            var motes = new GameObject("World_ColdNightMotes").AddComponent<ParticleSystem>();
            motes.transform.SetParent(parent, false);
            motes.transform.position = new Vector3(0f, 8f, 0f);
            var main = motes.main;
            main.loop = true;
            main.playOnAwake = true;
            main.maxParticles = 120;
            main.startLifetime = 9f;
            main.startSpeed = 0.45f;
            main.startSize = 0.14f;
            main.startColor = new ParticleSystem.MinMaxGradient(Hex("00F0FF"), Hex("FF9F1C"));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = motes.emission;
            emission.rateOverTime = 14f;
            var shape = motes.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(210f, 14f, 210f);
            motes.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                LoadOrCreateMaterial(SharedGenerated + "BreakChips.mat", "Universal Render Pipeline/Particles/Unlit");
        }

        static void BuildGantryArch(string name, Vector3 groundCenter, float span, float height, float yawDeg, Material glowMat, Transform parent)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.SetPositionAndRotation(groundCenter, Quaternion.Euler(0f, yawDeg, 0f));
            AddBlock("LegL", new Vector3(-span * 0.5f, height * 0.5f, 0f), new Vector3(1.0f, height, 1.0f), matDarkSteel, g, 0);
            AddBlock("LegR", new Vector3(span * 0.5f, height * 0.5f, 0f), new Vector3(1.0f, height, 1.0f), matDarkSteel, g, 0);
            AddBlock("CrossBeam", new Vector3(0f, height, 0f), new Vector3(span + 1.4f, 1.1f, 1.2f), matDarkSteel, g, 0);
            AddBlock("NeonBar", new Vector3(0f, height - 0.65f, 0f), new Vector3(span - 1.5f, 0.3f, 0.35f), glowMat, g, 0);
        }

        static void BuildStreetLamp(string name, Vector3 pos, Material glowMat, Transform parent)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.position = pos;
            AddBlock("Pole", new Vector3(0f, 4.5f, 0f), new Vector3(0.35f, 9f, 0.35f), matDarkSteel, g, 0);
            AddBlock("Arm", new Vector3(0f, 8.9f, 0f), new Vector3(2.2f, 0.25f, 0.35f), matDarkSteel, g, 0);
            AddBlock("Bulb", new Vector3(0f, 8.7f, 0f), new Vector3(1.6f, 0.2f, 0.45f), glowMat, g, 0);
        }

        static GameObject AddBlock(string name, Vector3 localPos, Vector3 scale, Material mat, Transform parent, int layer)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        static GameObject AddDecorBlock(string name, Vector3 localPos, Vector3 scale, Material mat, Transform parent)
        {
            var go = AddBlock(name, localPos, scale, mat, parent, 0);
            var col = go.GetComponent<Collider>();
            if (col) Object.DestroyImmediate(col);
            return go;
        }

        // Mathematically exact ramp whose top surface connects startTop to endTop with zero lip or gap!
        static GameObject AddRamp(string name, Vector3 startTop, Vector3 endTop, float width, Material mat, Transform parent, int layer)
        {
            Vector3 delta = endTop - startTop;
            float len = delta.magnitude;
            Vector3 forward = delta / len;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 up = Vector3.Cross(forward, right).normalized;
            Quaternion rot = Quaternion.LookRotation(forward, up);
            Vector3 midTop = (startTop + endTop) * 0.5f;
            const float thickness = 1.0f;

            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(midTop - up * (thickness * 0.5f), rot);
            go.transform.localScale = new Vector3(width, thickness, len + 0.3f);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        static void SpawnPointLight(string name, Vector3 pos, string hex, float intensity, float range, Transform parent)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.type = LightType.Point;
            l.transform.SetParent(parent, false);
            l.transform.position = pos;
            l.color = Hex(hex);
            l.intensity = intensity;
            l.range = range;
        }

        // =========================================================================
        // ASSETS, AUDIO, PIPELINE & COLLIDER HELPERS
        // =========================================================================

        static void SetupAtmosphere(Material skyMat, VolumeProfile volumeProfile)
        {
            var moon = new GameObject("Moon").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = Hex("9BB8DC");
            moon.intensity = 1.05f;
            moon.transform.rotation = Quaternion.Euler(38f, -32f, 0f);
            moon.shadows = LightShadows.Soft;
            moon.shadowBias = 0.04f;
            moon.shadowNormalBias = 0.35f;
            RenderSettings.sun = moon;

            // Align skybox moon disc & Mie scatter halo with the exact directional light angle
            Vector3 toMoon = -moon.transform.forward;
            skyMat.SetVector("_MoonDir", new Vector4(toMoon.x, toMoon.y, toMoon.z, 0f));
            RenderSettings.skybox = skyMat;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("243042");
            RenderSettings.ambientEquatorColor = Hex("1D232E");
            RenderSettings.ambientGroundColor = Hex("111419");
            RenderSettings.reflectionIntensity = 1.0f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Hex("141A24");
            RenderSettings.fogDensity = 0.0036f;

            // Global sky reflection probe so brushed steel & damp asphalt reflect the moonlit sky instead of dead black
            var probeGo = new GameObject("World_SkyReflectionProbe");
            probeGo.transform.position = new Vector3(0f, 18f, 0f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.size = new Vector3(280f, 90f, 280f);
            probe.resolution = 256;
            probe.intensity = 0.9f;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;

            var vol = new GameObject("ColdNight_GlobalVolume").AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = volumeProfile;
        }

        static GameObject LoadModel(string name)
        {
            string path = Root + "Art/Models/" + name + ".glb";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) throw new FileNotFoundException("Missing model: " + path);
            var inst = Object.Instantiate(prefab);
            inst.name = name;
            foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterial = litPaletteMat;
            string outPrefab = Generated + name + ".prefab";
            var saved = PrefabUtility.SaveAsPrefabAsset(inst, outPrefab);
            Object.DestroyImmediate(inst);
            return saved;
        }

        static void FitLocalBoxCollider(GameObject root)
        {
            var box = root.GetComponent<BoxCollider>();
            if (!box) box = root.AddComponent<BoxCollider>();
            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            bool hasBounds = false;
            Bounds localBounds = new Bounds();
            Matrix4x4 rootInv = root.transform.worldToLocalMatrix;

            for (int i = 0; i < filters.Length; i++)
            {
                var mesh = filters[i].sharedMesh;
                if (!mesh) continue;
                Bounds mb = mesh.bounds;
                Matrix4x4 toRoot = rootInv * filters[i].transform.localToWorldMatrix;
                Vector3 min = mb.min;
                Vector3 max = mb.max;
                for (int cx = 0; cx < 2; cx++)
                for (int cy = 0; cy < 2; cy++)
                for (int cz = 0; cz < 2; cz++)
                {
                    Vector3 corner = new Vector3(cx == 0 ? min.x : max.x, cy == 0 ? min.y : max.y, cz == 0 ? min.z : max.z);
                    Vector3 p = toRoot.MultiplyPoint3x4(corner);
                    if (!hasBounds) { localBounds = new Bounds(p, Vector3.zero); hasBounds = true; }
                    else localBounds.Encapsulate(p);
                }
            }

            if (hasBounds)
            {
                box.center = localBounds.center;
                box.size = new Vector3(
                    Mathf.Max(0.45f, localBounds.size.x),
                    Mathf.Max(0.45f, localBounds.size.y),
                    Mathf.Max(0.45f, localBounds.size.z));
            }
        }

        static ParticleSystem BuildHitSparks()
        {
            var sparks = new GameObject("Phase3_HitSparks").AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 96;
            main.startLifetime = 0.35f;
            main.startSpeed = 4.2f;
            main.startSize = 0.08f;
            main.startColor = Hex("FF9F1C");
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1.1f;
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.22f;
            sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                LoadOrCreateMaterial(SharedGenerated + "BreakChips.mat", "Universal Render Pipeline/Particles/Unlit");
            return sparks;
        }

        static void ConfigureAudio(Phase3RuntimeBootstrap boot)
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(Root + "Audio/ColdNight.mixer");
            if (!mixer) throw new FileNotFoundException("Missing AudioMixer: " + Root + "Audio/ColdNight.mixer");
            var sfxGroups = mixer.FindMatchingGroups("SFX");
            var musicGroups = mixer.FindMatchingGroups("MusicDuck");
            if (musicGroups == null || musicGroups.Length == 0) musicGroups = mixer.FindMatchingGroups("Music");
            if (sfxGroups == null || sfxGroups.Length == 0 || musicGroups == null || musicGroups.Length == 0)
                throw new InvalidDataException("ColdNight.mixer missing SFX or Music groups.");

            boot.sfxSource = boot.gameObject.AddComponent<AudioSource>();
            boot.sfxSource.playOnAwake = false;
            boot.sfxSource.spatialBlend = 0f;
            boot.sfxSource.outputAudioMixerGroup = sfxGroups[0];

            boot.bgmSourceA = boot.gameObject.AddComponent<AudioSource>();
            boot.bgmSourceA.playOnAwake = false;
            boot.bgmSourceA.loop = true;
            boot.bgmSourceA.spatialBlend = 0f;
            boot.bgmSourceA.outputAudioMixerGroup = musicGroups[0];

            boot.bgmSourceB = boot.gameObject.AddComponent<AudioSource>();
            boot.bgmSourceB.playOnAwake = false;
            boot.bgmSourceB.loop = true;
            boot.bgmSourceB.spatialBlend = 0f;
            boot.bgmSourceB.outputAudioMixerGroup = musicGroups[0];

            AudioClip LoadBgm(string n)
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "Audio/bgm/" + n + ".ogg");
                if (!c) c = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "Audio/bgm/" + n + ".wav");
                if (!c) throw new FileNotFoundException("Missing BGM clip: " + n);
                return c;
            }
            AudioClip LoadSfx(string n)
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "Audio/sfx/" + n + ".wav");
                if (!c) throw new FileNotFoundException("Missing SFX clip: " + n);
                return c;
            }

            boot.bgmHub = LoadBgm("bgm_hub_chill");
            boot.bgmRuinsBase = LoadBgm("bgm_ruins_t1_t2_base");
            boot.bgmRuinsIntense = LoadBgm("bgm_ruins_t1_t2_intense");
            boot.bgmDeepPit = LoadBgm("bgm_deep_pit_t5");
            boot.bgmTitan = LoadBgm("bgm_titan_preview");

            boot.sfxHitWood = LoadSfx("sfx_hit_wood_01");
            boot.sfxHitMetal = LoadSfx("sfx_hit_metal_01");
            boot.sfxHitBlocked = LoadSfx("sfx_hit_blocked_01");
            boot.sfxBreakBurst = LoadSfx("sfx_break_burst");
            boot.sfxPickupPip = LoadSfx("sfx_pickup_pip");
            boot.sfxSellTick = LoadSfx("sfx_sell_coin_tick");
            boot.sfxSellComplete = LoadSfx("sfx_sell_complete");
            boot.sfxBagFull = LoadSfx("sfx_bag_full");
            boot.sfxPerkAppear = LoadSfx("sfx_perk_appear");
            boot.sfxPerkSelect = LoadSfx("sfx_perk_select");
            boot.sfxUiClick = LoadSfx("sfx_ui_click");
            boot.sfxSawLoop = LoadSfx("sfx_saw_loop");
            boot.sfxSawOverheat = LoadSfx("sfx_saw_overheat");
            boot.sfxTrikeDump = LoadSfx("sfx_trike_dump");
            boot.sfxBreakerHit = LoadSfx("sfx_breaker_hit");
            boot.sfxBreakerSlam = LoadSfx("sfx_breaker_slam");
            boot.sfxC4Plant = LoadSfx("sfx_c4_plant");
            boot.sfxC4Beep = LoadSfx("sfx_c4_beep");
            boot.sfxC4Explode = LoadSfx("sfx_c4_explode");
            boot.sfxCryoSpray = LoadSfx("sfx_cryo_spray");
            boot.sfxCryoShatter = LoadSfx("sfx_cryo_shatter");
            boot.sfxAcidSplash = LoadSfx("sfx_acid_splash");
            boot.sfxBlackHolePull = LoadSfx("sfx_blackhole_pull");
            boot.sfxBlackHoleCollapse = LoadSfx("sfx_blackhole_collapse");
            boot.sfxDroneHum = LoadSfx("sfx_drone_hum");
            boot.sfxDroneDeliver = LoadSfx("sfx_drone_deliver");
            boot.sfxTitanPartDown = LoadSfx("sfx_titan_part_down");
            boot.sfxTitanCoreUnlock = LoadSfx("sfx_titan_core_unlock");
        }

        static void EnsurePipelineAndMaterials(out Material skyMat, out VolumeProfile volumeProfile)
        {
            var renderer = LoadOrCreateData<UniversalRendererData>(SharedGenerated + "ColdNightRenderer.asset");
            ScreenSpaceAmbientOcclusion ao = null;
            for (int i = 0; i < renderer.rendererFeatures.Count; i++)
                if (renderer.rendererFeatures[i] is ScreenSpaceAmbientOcclusion existingAo) { ao = existingAo; break; }
            if (!ao)
            {
                ao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ao.name = "Yard SSAO";
                AssetDatabase.AddObjectToAsset(ao, renderer);
                renderer.rendererFeatures.Add(ao);
            }
            var aoFields = new SerializedObject(ao);
            var aoSettings = aoFields.FindProperty("m_Settings");
            if (aoSettings != null)
            {
                var pInt = aoSettings.FindPropertyRelative("Intensity");
                if (pInt != null) pInt.floatValue = 0.72f;
                var pRad = aoSettings.FindPropertyRelative("Radius");
                if (pRad != null) pRad.floatValue = 0.45f;
                var pDir = aoSettings.FindPropertyRelative("DirectLightingStrength");
                if (pDir != null) pDir.floatValue = 0.30f;
            }
            aoFields.ApplyModifiedPropertiesWithoutUndo();
            renderer.SetDirty();

            string urpPath = SharedGenerated + "ColdNightURP.asset";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(urpPath);
            if (!pipeline)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, urpPath);
            }
            pipeline.shadowDistance = 120f;
            pipeline.shadowCascadeCount = 4;
            pipeline.msaaSampleCount = 4;
            pipeline.supportsHDR = true;
            pipeline.maxAdditionalLightsCount = 8;
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            EditorUtility.SetDirty(pipeline);

            // Restrained PBR palette material for GLB models: lower smoothness & emission to eliminate plastic toy sheen
            litPaletteMat = LoadOrCreateMaterial(SharedGenerated + "ColdNightLit.mat", "Universal Render Pipeline/Lit");
            litPaletteMat.SetTexture("_BaseMap", ConfigurePaletteMap("albedo", true));
            litPaletteMat.SetTexture("_MetallicGlossMap", ConfigurePaletteMap("metallic_smooth", false));
            litPaletteMat.SetTexture("_EmissionMap", ConfigurePaletteMap("emission", true));
            litPaletteMat.SetColor("_EmissionColor", Color.white * 1.15f);
            litPaletteMat.SetFloat("_Smoothness", 0.72f);
            litPaletteMat.SetFloat("_SmoothnessTextureChannel", 0f);
            litPaletteMat.EnableKeyword("_METALLICSPECGLOSSMAP");
            litPaletteMat.EnableKeyword("_EMISSION");
            litPaletteMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

            // World-space triplanar weathered industrial PBR materials (real roughness variation, seams & micro-normals!)
            matAsphalt = MakeWorldPbrMat("P3_Asphalt", "1A2029", "10141B", 0.04f, 0.16f, 0.42f, 2.8f, 0.14f, 0.12f, 0.15f, 0.45f);
            matRoad = MakeWorldPbrMat("P3_Road", "222933", "141920", 0.06f, 0.22f, 0.38f, 2.4f, 0.18f, 0.18f, 0.30f, 0.42f);
            matConcrete = MakeWorldPbrMat("P3_Concrete", "363E49", "242A33", 0.02f, 0.12f, 0.18f, 3.2f, 0.22f, 0.25f, 0.48f, 0.50f);
            matRustSteel = MakeWorldPbrMat("P3_RustSteel", "5A3D31", "33221C", 0.62f, 0.28f, 0.34f, 3.6f, 0.28f, 0.35f, 0.42f, 0.55f);
            matDarkSteel = MakeWorldPbrMat("P3_DarkSteel", "29313C", "191E26", 0.74f, 0.38f, 0.32f, 3.0f, 0.24f, 0.38f, 0.45f, 0.40f);
            matPitRock = MakeWorldPbrMat("P3_PitRock", "191D24", "0E1117", 0.08f, 0.14f, 0.30f, 2.2f, 0.16f, 0.08f, 0.12f, 0.65f);

            // Grounded industrial practical emissives (restrained HDR so Bloom only halos true light fixtures)
            matGlowGreen = MakeEmissiveMat("P3_GlowGreen", "38B884", 1.25f);
            matGlowCyan = MakeEmissiveMat("P3_GlowCyan", "3CBAD4", 1.45f);
            matGlowAmber = MakeEmissiveMat("P3_GlowAmber", "E69B4C", 1.35f);
            matGlowMagenta = MakeEmissiveMat("P3_GlowMagenta", "8E52C4", 1.30f);

            skyMat = LoadOrCreateMaterial(SharedGenerated + "NightSky.mat", "ScrapBreaker/ColdNight");

            // Filmic industrial color grading: ACES + subtle desaturation + tight Bloom + subtle Vignette
            volumeProfile = LoadOrCreateData<VolumeProfile>(SharedGenerated + "ColdNightVolume.asset");
            var bloom = GetOrAddVolumeSetting<Bloom>(volumeProfile);
            bloom.threshold.Override(1.35f);
            bloom.intensity.Override(0.22f);
            bloom.scatter.Override(0.58f);
            GetOrAddVolumeSetting<Tonemapping>(volumeProfile).mode.Override(TonemappingMode.ACES);
            var grade = GetOrAddVolumeSetting<ColorAdjustments>(volumeProfile);
            grade.postExposure.Override(0.08f);
            grade.contrast.Override(12f);
            grade.saturation.Override(-8f);
            var vignette = GetOrAddVolumeSetting<Vignette>(volumeProfile);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.45f);
            foreach (var c in volumeProfile.components) EditorUtility.SetDirty(c);
        }

        static Material MakeWorldPbrMat(
            string name, string baseHex, string altHex,
            float metallic, float smoothness, float smoothnessVar,
            float grainScale, float macroScale, float panelScale,
            float seamStrength, float bumpStrength)
        {
            var m = LoadOrCreateMaterial(Generated + name + ".mat", "ScrapBreaker/IndustrialWorldPBR");
            m.SetColor("_BaseColor", Hex(baseHex));
            m.SetColor("_AltColor", Hex(altHex));
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_SmoothnessVar", smoothnessVar);
            m.SetFloat("_GrainScale", grainScale);
            m.SetFloat("_MacroScale", macroScale);
            m.SetFloat("_PanelScale", panelScale);
            m.SetFloat("_SeamStrength", seamStrength);
            m.SetFloat("_BumpStrength", bumpStrength);
            return m;
        }

        static Material MakeEmissiveMat(string name, string hex, float emissionIntensity)
        {
            var m = LoadOrCreateMaterial(Generated + name + ".mat", "Universal Render Pipeline/Lit");
            Color c = Hex(hex);
            m.SetColor("_BaseColor", c * 0.85f);
            m.SetFloat("_Metallic", 0.1f);
            m.SetFloat("_Smoothness", 0.55f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * emissionIntensity);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return m;
        }

        static Texture2D ConfigurePaletteMap(string id, bool srgb)
        {
            string path = Root + "Art/Textures/palette_" + id + "_512.png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer != null)
            {
                importer.sRGBTexture = srgb;
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!tex) throw new FileNotFoundException("Missing palette texture: " + path);
            return tex;
        }

        static T LoadOrCreateData<T>(string path) where T : ScriptableObject
        {
            var item = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!item)
            {
                item = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(item, path);
            }
            EditorUtility.SetDirty(item);
            return item;
        }

        static Material LoadOrCreateMaterial(string path, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (!shader) throw new InvalidDataException("Missing shader: " + shaderName);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static T GetOrAddVolumeSetting<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet<T>(out var item)) return item;
            item = profile.Add<T>(false);
            AssetDatabase.AddObjectToAsset(item, profile);
            return item;
        }

        static Color Hex(string code)
        {
            ColorUtility.TryParseHtmlString("#" + code, out var color);
            return color;
        }

        static void RegisterSceneInBuildSettings(string scenePath)
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool found = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].path, scenePath, StringComparison.OrdinalIgnoreCase))
                {
                    list[i].enabled = true;
                    found = true;
                    break;
                }
            }
            if (!found) list.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
