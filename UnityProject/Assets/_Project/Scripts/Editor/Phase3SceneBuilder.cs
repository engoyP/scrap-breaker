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

            // 6. Build Dramatic Architectural Landmarks for All 6 Zones
            BuildZoneArchitecture_T1Yard(worldStatic);
            BuildZoneArchitecture_T2Garage(worldStatic);
            BuildZoneArchitecture_T3SteelMill(worldStatic);
            BuildZoneArchitecture_T4Shipyard(worldStatic);
            BuildZoneArchitecture_T5EnergyPit(worldStatic);
            BuildZoneArchitecture_T6TitanPlaza(worldStatic);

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

            // 9. Populate 126 Authored Scrap Parts across T1..T6 with verified zero-perk Act budget closure!
            var partTransforms = new List<Transform>();
            var template = new List<Phase3PartState>();
            int nextId = 1;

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

            // --- T1 Light Yard (18 parts, all Lv.1, total base = $924; starter pair = 12 pcs / $60) ---
            SpawnPart(cratePrefab, new Vector3(-1.4f, 0f, -76f), 4f, 1.05f, 1001, 1, 1, 50, 6, 5, 0, "起步木箱 A", -1, false, false, false, true);
            SpawnPart(cratePrefab, new Vector3(1.4f, 0f, -76f), -6f, 1.05f, 1002, 1, 1, 50, 6, 5, 0, "起步木箱 B", -1, false, false, false, true);
            Vector3[] t1Spots =
            {
                new Vector3(-16f, 0f, -70f), new Vector3(-22f, 0f, -64f), new Vector3(-28f, 0f, -56f), new Vector3(-14f, 0f, -54f),
                new Vector3(-36f, 0f, -66f), new Vector3(-44f, 0f, -52f), new Vector3(-10f, 0f, -44f), new Vector3(-24f, 0f, -42f),
                new Vector3(16f, 0f, -70f),  new Vector3(24f, 0f, -64f),  new Vector3(32f, 0f, -58f),  new Vector3(14f, 0f, -52f),
                new Vector3(40f, 0f, -66f),  new Vector3(48f, 0f, -52f),  new Vector3(12f, 0f, -42f),  new Vector3(28f, 0f, -44f)
            };
            GameObject[] t1Prefabs = { cratePrefab, tirePrefab, drumPrefab };
            string[] t1Labels = { "工业木箱", "废弃轮胎堆", "锈蚀铁皮桶" };
            for (int i = 0; i < t1Spots.Length; i++)
            {
                int k = i % 3;
                SpawnPart(t1Prefabs[k], t1Spots[i], i * 27f, 1.08f, 1010 + i, 1, 1, 65 + k * 20, 6, 9, 0, t1Labels[k], -1, false, false, false, k == 0);
            }

            // --- T2 Auto Garage (West: 15 parts, all Lv.2, total base = $6,760) ---
            for (int i = 0; i < 10; i++)
            {
                float x = i < 5 ? -56f - i * 12f : -58f - (i - 5) * 12f;
                float z = i < 5 ? -14f : 18f;
                SpawnPart(carPrefab, new Vector3(x, 0f, z), (i % 2 == 0 ? 6f : 174f), 1.08f, 2000 + i, 2, 2, 420, 14, 32, 1, "报废轿车");
            }
            Vector3[] t2Gens =
            {
                new Vector3(-52f, 0f, 2f), new Vector3(-72f, 0f, 2f), new Vector3(-92f, 0f, 2f),
                new Vector3(-64f, 0f, 34f), new Vector3(-88f, 0f, 34f)
            };
            for (int i = 0; i < t2Gens.Length; i++)
                SpawnPart(genPrefab, t2Gens[i], i * 40f, 1.15f, 2020 + i, 2, 2, 520, 12, 38, 1, "柴油发电机");

            // --- T3 Rust Steel Mill (East: 8 Lv.3 ground先行 + 18 Lv.4 mill/upper deck = 26 parts, total base = $85,460) ---
            for (int i = 0; i < 8; i++)
            {
                float x = 48f + (i % 4) * 11f;
                float z = i < 4 ? -22f : -12f;
                SpawnPart(girderPrefab, new Vector3(x, 0f, z), (i % 2 == 0 ? 0f : 90f), 1.12f, 3000 + i, 3, 3, 1400, 20, 110, 1, "炼钢外围钢梁");
            }
            for (int i = 0; i < 10; i++)
            {
                float x = 54f + (i % 5) * 13f;
                float z = i < 5 ? 6f : 36f;
                SpawnPart(i % 3 == 0 ? genPrefab : girderPrefab, new Vector3(x, 0f, z), i * 18f, 1.25f, 3020 + i, 3, 4, 2600, 26, 145, 1, "重型高炉钢构");
            }
            // Upper Steel Mill Deck (Y = 4.5m, accessible via two wide steel ramps!)
            for (int i = 0; i < 8; i++)
            {
                float x = 68f + (i % 4) * 10f;
                float z = i < 4 ? 14f : 26f;
                SpawnPart(girderPrefab, new Vector3(x, 4.5f, z), 90f, 1.2f, 3040 + i, 3, 4, 2900, 26, 145, 1, "二层行车桁架");
            }

            // --- T4 Heavy Shipyard (North-West: 10 Lv.5先行 + 14 Lv.6 = 24 parts, total base = $363,480) ---
            for (int i = 0; i < 10; i++)
            {
                float x = -46f - (i % 5) * 15f;
                float z = i < 5 ? 59f : 71f;
                SpawnPart(excavatorPrefab, new Vector3(x, 0f, z), (i % 2 == 0 ? 15f : -165f), 1.28f, 4000 + i, 4, 5, 6200, 36, 340, 1, "报废重型挖掘机");
            }
            // Upper Drydock Deck (Y = 3.0m)
            for (int i = 0; i < 14; i++)
            {
                float x = -46f - (i % 7) * 11f;
                float z = i < 7 ? 94f : 110f;
                SpawnPart(i % 2 == 0 ? excavatorPrefab : girderPrefab, new Vector3(x, 3.0f, z), i * 22f, 1.38f, 4020 + i, 4, 6, 9800, 42, 410, 2, "干船坞重型龙门残骸");
            }

            // --- T5 Sunken Energy Pit (North-East, Y = -8.0m: 8 Lv.6先行 + 22 Lv.7 = 30 parts, total base = $2,095,200) ---
            // 8 Lv.6 units near the pit rim & ramp landing so Lv.6 Plasma Cutter can fund Lv.7 Magnet Cannon ($360k)!
            Vector3[] t5Lv6Spots =
            {
                new Vector3(44f, 0f, 50f), new Vector3(54f, 0f, 50f), new Vector3(82f, 0f, 50f), new Vector3(96f, 0f, 50f),
                new Vector3(42f, -8f, 70f), new Vector3(42f, -8f, 84f), new Vector3(88f, -8f, 70f), new Vector3(88f, -8f, 84f)
            };
            for (int i = 0; i < t5Lv6Spots.Length; i++)
                SpawnPart(transformerPrefab, t5Lv6Spots[i], i * 45f, 1.35f, 5000 + i, 5, 6, 18500, 60, 900, 1, "高压变电站节点");

            for (int i = 0; i < 22; i++)
            {
                int col = i % 6;
                int row = i / 6;
                float x = 40f + col * 15f;
                float z = 94f + row * 8.5f;
                bool useWing = (i % 3 == 0);
                SpawnPart(useWing ? armorWingPrefab : transformerPrefab, new Vector3(x, -8f, z), i * 30f, useWing ? 1.35f : 1.45f,
                    5020 + i, 5, 7, 32000, 72, 1050, 2, useWing ? "深坑机甲装甲残骸" : "深坑超高压能源阵");
            }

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

            SpawnPointLight("Hub_Light_SafeGreen", new Vector3(14f, 4.5f, -92f), "2CE89B", 18f, 24f, hubRoot);
            SpawnPointLight("Hub_Light_WarmWork", new Vector3(0f, 5.5f, -90f), "FFF2CC", 20f, 26f, hubRoot);
            SpawnPointLight("Hub_Light_GarageCyan", new Vector3(-16f, 4.4f, -98f), "00F0FF", 14f, 20f, hubRoot);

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
            SpawnPointLight("T2_BayLight1", new Vector3(-76f, 6.0f, -14f), "FF9F1C", 24f, 34f, root);
            SpawnPointLight("T2_BayLight2", new Vector3(-76f, 6.0f, 18f), "FF9F1C", 24f, 34f, root);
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

            SpawnPointLight("T3_FurnaceLight1", new Vector3(84f, 11f, 20f), "FF6B2B", 34f, 48f, root);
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

            SpawnPointLight("T4_DockLight", new Vector3(-78f, 14f, 96f), "4CC9F0", 36f, 52f, root);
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
            SpawnPointLight("T5_PitArcLight1", new Vector3(72f, 0f, 102f), "B5179E", 42f, 58f, root);
            SpawnPointLight("T5_PitArcLight2", new Vector3(106f, -1f, 104f), "00F0FF", 32f, 46f, root);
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

            // Central Hero Lights illuminating the 12-part Sleeping Titan
            SpawnPointLight("T6_CoreHeroLight", new Vector3(0f, 12f, 14f), "00F0FF", 55f, 55f, root);
            SpawnPointLight("T6_PlazaRimLight", new Vector3(0f, 6f, -2f), "FFD23F", 22f, 36f, root);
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
            moon.color = Hex("7FA6D9");
            moon.intensity = 0.90f;
            moon.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            moon.shadows = LightShadows.Soft;
            RenderSettings.sun = moon;
            RenderSettings.skybox = skyMat;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("1F3154");
            RenderSettings.ambientEquatorColor = Hex("16223A");
            RenderSettings.ambientGroundColor = Hex("0C121E");
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Hex("0E172A");
            RenderSettings.fogDensity = 0.0042f; // Tuned for 260m sightlines so Titan Plaza glows across the yard!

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
            if (renderer.rendererFeatures.Count == 0)
            {
                var ao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ao.name = "Yard SSAO";
                var fields = new SerializedObject(ao);
                var settings = fields.FindProperty("m_Settings");
                settings.FindPropertyRelative("Intensity").floatValue = 0.45f;
                settings.FindPropertyRelative("Radius").floatValue = 0.35f;
                settings.FindPropertyRelative("DirectLightingStrength").floatValue = 0.25f;
                fields.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.AddObjectToAsset(ao, renderer);
                renderer.rendererFeatures.Add(ao);
                renderer.SetDirty();
            }

            string urpPath = SharedGenerated + "ColdNightURP.asset";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(urpPath);
            if (!pipeline)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, urpPath);
            }
            pipeline.shadowDistance = 90f;
            pipeline.supportsHDR = true;
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            EditorUtility.SetDirty(pipeline);

            litPaletteMat = LoadOrCreateMaterial(SharedGenerated + "ColdNightLit.mat", "Universal Render Pipeline/Lit");
            litPaletteMat.SetTexture("_BaseMap", ConfigurePaletteMap("albedo", true));
            litPaletteMat.SetTexture("_MetallicGlossMap", ConfigurePaletteMap("metallic_smooth", false));
            litPaletteMat.SetTexture("_EmissionMap", ConfigurePaletteMap("emission", true));
            litPaletteMat.SetColor("_EmissionColor", Color.white * 2.2f);
            litPaletteMat.SetFloat("_Smoothness", 1f);
            litPaletteMat.SetFloat("_SmoothnessTextureChannel", 0f);
            litPaletteMat.EnableKeyword("_METALLICSPECGLOSSMAP");
            litPaletteMat.EnableKeyword("_EMISSION");
            litPaletteMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

            matAsphalt = MakeSolidMat("P3_Asphalt", "141B29", 0.12f, 0.22f);
            matRoad = MakeSolidMat("P3_Road", "1F2A3E", 0.18f, 0.35f);
            matConcrete = MakeSolidMat("P3_Concrete", "2A3548", 0.10f, 0.25f);
            matRustSteel = MakeSolidMat("P3_RustSteel", "4B352D", 0.68f, 0.35f);
            matDarkSteel = MakeSolidMat("P3_DarkSteel", "232E42", 0.72f, 0.45f);
            matPitRock = MakeSolidMat("P3_PitRock", "0F1524", 0.25f, 0.30f);

            matGlowGreen = MakeEmissiveMat("P3_GlowGreen", "2CE89B", 2.4f);
            matGlowCyan = MakeEmissiveMat("P3_GlowCyan", "00F0FF", 2.8f);
            matGlowAmber = MakeEmissiveMat("P3_GlowAmber", "FF9F1C", 2.4f);
            matGlowMagenta = MakeEmissiveMat("P3_GlowMagenta", "C940FF", 2.6f);

            skyMat = LoadOrCreateMaterial(SharedGenerated + "NightSky.mat", "ScrapBreaker/ColdNight");

            volumeProfile = LoadOrCreateData<VolumeProfile>(SharedGenerated + "ColdNightVolume.asset");
            var bloom = GetOrAddVolumeSetting<Bloom>(volumeProfile);
            bloom.threshold.Override(1.15f);
            bloom.intensity.Override(0.45f);
            bloom.scatter.Override(0.64f);
            GetOrAddVolumeSetting<Tonemapping>(volumeProfile).mode.Override(TonemappingMode.ACES);
            var grade = GetOrAddVolumeSetting<ColorAdjustments>(volumeProfile);
            grade.postExposure.Override(0.18f);
            grade.contrast.Override(8f);
            grade.saturation.Override(6f);
            foreach (var c in volumeProfile.components) EditorUtility.SetDirty(c);
        }

        static Material MakeSolidMat(string name, string hex, float metallic, float smoothness)
        {
            var m = LoadOrCreateMaterial(Generated + name + ".mat", "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", Hex(hex));
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            return m;
        }

        static Material MakeEmissiveMat(string name, string hex, float emissionIntensity)
        {
            var m = LoadOrCreateMaterial(Generated + name + ".mat", "Universal Render Pipeline/Lit");
            Color c = Hex(hex);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Metallic", 0.2f);
            m.SetFloat("_Smoothness", 0.8f);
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
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                var shader = Shader.Find(shaderName);
                if (!shader) throw new InvalidDataException("Missing shader: " + shaderName);
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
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
