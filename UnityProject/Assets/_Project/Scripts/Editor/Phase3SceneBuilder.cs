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

        static Material litPaletteMat, litHeroMat;
        static Material matAsphalt, matRoad, matConcrete, matRustSteel, matDarkSteel, matPitRock, matHazardPaint;
        static Material matGlowGreen, matGlowCyan, matGlowAmber, matGlowMagenta;
        static Material matConeAmber, matConeCyan, matConeGreen, matConeMagenta;
        static Material matWeaponBeam, matWeaponRing, matWeaponGlowParticle;
        static Mesh sharedConeMesh;

        [MenuItem("Scrap Breaker/Build Phase 3 World (260m)")]
        public static void BuildPhase3World()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Directory.CreateDirectory(SharedGenerated);
            Directory.CreateDirectory(Generated);
            Directory.CreateDirectory(Generated + "LOD");
            Directory.CreateDirectory(Root + "Scenes");
            AssetDatabase.Refresh();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EnsurePipelineAndMaterials(out var skyMat, out var volumeProfile);
            sharedConeMesh = EnsureLightConeMesh();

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

            // 4. Import all 3D models onto SRP-batched & GPU-instanced IndustrialPropPBR materials + automatic LOD1 for high-poly scrap!
            var hubPrefab = LoadModel("Hub_RecyclingStation", litHeroMat, castShadows: true, generateLod1: false);
            var dronePrefab = LoadModel("Drone_Hauler", litHeroMat, castShadows: true, generateLod1: false);
            var c4Prefab = LoadModel("Gadget_C4", litHeroMat, castShadows: false, generateLod1: false);
            var orbPrefab = LoadModel("Pickup_CompressedOrb", litHeroMat, castShadows: false, generateLod1: true);
            var pMetal = LoadModel("Pickup_MetalChunk", litHeroMat, castShadows: false, generateLod1: true);
            var pCircuit = LoadModel("Pickup_CircuitCore", litHeroMat, castShadows: false, generateLod1: false);
            var pGold = LoadModel("Pickup_RareGold", litHeroMat, castShadows: false, generateLod1: true);

            var toolPrefabs = new GameObject[8];
            for (int i = 0; i < 8; i++) toolPrefabs[i] = LoadModel(Phase3Catalog.Tools[i].modelName, litHeroMat, castShadows: false, generateLod1: false);

            var vehiclePrefabs = new GameObject[3];
            for (int i = 0; i < 3; i++) vehiclePrefabs[i] = LoadModel(VehicleCatalog.Specs[i].modelName, litHeroMat, castShadows: true, generateLod1: false);

            var cratePrefab = LoadModel("Scrap_WoodCrate", litPaletteMat, castShadows: true, generateLod1: true);
            var tirePrefab = LoadModel("Scrap_TireStack", litPaletteMat, castShadows: true, generateLod1: true);
            var drumPrefab = LoadModel("Scrap_OilDrum", litPaletteMat, castShadows: true, generateLod1: true);
            var carPrefab = LoadModel("Scrap_CarWreck", litPaletteMat, castShadows: true, generateLod1: true);
            var genPrefab = LoadModel("Scrap_Generator", litPaletteMat, castShadows: true, generateLod1: true);
            var girderPrefab = LoadModel("Scrap_SteelGirder", litPaletteMat, castShadows: true, generateLod1: true);
            var excavatorPrefab = LoadModel("Scrap_ExcavatorWreck", litPaletteMat, castShadows: true, generateLod1: true);
            var transformerPrefab = LoadModel("Scrap_TransformerBank", litPaletteMat, castShadows: true, generateLod1: true);
            var armorWingPrefab = LoadModel("Scrap_TitanArmorWing", litHeroMat, castShadows: true, generateLod1: false);
            var titanPlatePrefab = LoadModel("Titan_OuterPlate", litHeroMat, castShadows: true, generateLod1: false);
            var titanCorePrefab = LoadModel("Titan_Core", litHeroMat, castShadows: true, generateLod1: false);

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
            cam.tag = "MainCamera"; cam.nearClipPlane = 0.035f; cam.farClipPlane = 460f; cam.fieldOfView = 70f;
            cam.gameObject.AddComponent<AudioListener>();
            cam.gameObject.AddComponent<MasterCeiling>();
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality = AntialiasingQuality.Medium;
            camData.dithering = true;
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
            boot.hitBurst = BuildHitBurst();
            boot.weaponBeamMaterial = matWeaponBeam;
            boot.weaponRingMaterial = matWeaponRing;
            ConfigureAudio(boot);

            // 9. Populate ~1,500 Ultra-Dense "Scrap Sea" Clustered Parts across T1..T6 (continuous 2-4m spacing, 0 ramp collisions, verified zero-perk Act closure!)
            var partTransforms = new List<Transform>();
            var template = new List<Phase3PartState>();
            int nextId = 1;
            int nextParentId = 1000;

            bool IsClearForScrap(Vector3 p)
            {
                float x = p.x, z = p.z;
                if (Mathf.Abs(x) > 125.5f || Mathf.Abs(z) > 125.5f) return false;
                // Hub apron, garages, unload deck & spawn safe zone
                if (x >= -30f && x <= 27f && z >= -116f && z <= -78f) return false;
                // Central North-South exit highway narrow passable lane (dense scrap walls press right up to x = +-4.5m!)
                if (x >= -2.8f && x <= 2.8f && z >= -78f && z <= -27f) return false;
                // T6 Titan Plaza deck footprint
                if (x >= -29f && x <= 29f && z >= -15f && z <= 43f) return false;
                // All 8 driveable ramps with generous 3.8m lateral clearance (guarantees Phase3Validation 8-ramp pass)
                if (x >= 52f && x <= 78f && z >= 52f && z <= 93f) return false;   // Pit_MainDriveRamp
                if (x >= 42f && x <= 66f && z >= 12f && z <= 28f) return false;   // T3_RampWest
                if (x >= 66f && x <= 82f && z >= -10f && z <= 12f) return false;  // T3_RampSouth
                if (x >= -78f && x <= -58f && z >= 71f && z <= 91f) return false; // T4_DrydockRamp
                if (x >= -10f && x <= 10f && z >= -31f && z <= -11f) return false;// T6_RampSouth
                if (x >= -10f && x <= 10f && z >= 39f && z <= 59f) return false;  // T6_RampNorth
                if (x >= -45f && x <= -25f && z >= 4f && z <= 24f) return false;  // T6_RampWest
                if (x >= 25f && x <= 45f && z >= 4f && z <= 24f) return false;    // T6_RampEast
                // T5 Pit retaining walls
                if (x >= 26f && x <= 33f && z >= 53f) return false;
                if (x >= 28f && z >= 52f && z <= 59f) return false;
                // T3 Steel Mill smokestacks & columns
                if ((x >= 109f && x <= 119f) && ((z >= 3f && z <= 13f) || (z >= 23f && z <= 33f))) return false;
                if (x >= 47f && x <= 117f && (Mathf.Abs(z + 4f) < 2.2f || Mathf.Abs(z - 44f) < 2.2f)) return false;
                // T4 Crane legs & T5 Pylons
                if ((Mathf.Abs(x + 104f) < 3.4f || Mathf.Abs(x + 52f) < 3.4f) && (Mathf.Abs(z - 86f) < 3.4f || Mathf.Abs(z - 118f) < 3.4f)) return false;
                if ((Mathf.Abs(x - 38f) < 3.6f || Mathf.Abs(x - 120f) < 3.6f) && (Mathf.Abs(z - 64f) < 3.6f || Mathf.Abs(z - 122f) < 3.6f)) return false;
                return true;
            }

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

            // Deterministic tightly-packed multi-prop cluster spawner with 1-tier or 2-tier (3-high pyramid) vertical stacking!
            void SpawnCluster(
                Vector3 center, int count, float radius, float baseScale,
                int zoneId, int reqLvl, int hp, int pieces, int unitPrice, int kind,
                GameObject[] prefabs, string[] labels, bool[] woodFlags, int stackTiers = 1)
            {
                if (!IsClearForScrap(center)) return;
                int clusterParent = nextParentId++;
                for (int k = 0; k < count; k++)
                {
                    Vector3 pos = center;
                    if (k > 0)
                    {
                        float angle = clusterParent * 1.618f + (k - 1) * (Mathf.PI * 2f / Mathf.Max(1, count - 1));
                        float r = radius * (0.74f + 0.26f * ((k + clusterParent) % 2));
                        pos.x = Mathf.Clamp(center.x + Mathf.Cos(angle) * r, -125.5f, 125.5f);
                        pos.z = Mathf.Clamp(center.z + Mathf.Sin(angle) * r, -125.5f, 125.5f);
                        if (!IsClearForScrap(pos)) continue;
                    }
                    int pIdx = (clusterParent + k) % prefabs.Length;
                    float yaw = (clusterParent * 37 + k * 63) % 360;
                    float sc = baseScale * (k == 0 ? 1.12f : 0.98f + 0.12f * (k % 2));
                    SpawnPart(prefabs[pIdx], pos, yaw, sc, clusterParent, zoneId, reqLvl,
                        hp, pieces, unitPrice, kind, labels[pIdx], -1, false, false, false, woodFlags[pIdx]);
                }
                for (int tier = 1; tier <= stackTiers; tier++)
                {
                    int topIdx = (clusterParent + count + tier) % prefabs.Length;
                    Vector3 stackPos = new Vector3(center.x, center.y + (tier * 1.02f) * baseScale, center.z);
                    float yaw = (clusterParent * 53 + tier * 41) % 360;
                    float sc = baseScale * (tier == 1 ? 0.94f : 0.82f);
                    SpawnPart(prefabs[topIdx], stackPos, yaw, sc, clusterParent, zoneId, reqLvl,
                        hp, pieces, unitPrice, kind, "堆叠·" + labels[topIdx], -1, false, false, false, woodFlags[topIdx]);
                }
            }

            // Continuous jittered grid filler: wall-to-wall dense scrap mountains across the entire 260m world!
            void FillScrapField(
                float xMin, float xMax, float zMin, float zMax, float y,
                float stepX, float stepZ, int perCluster, float clusterRadius, float baseScale,
                int zoneId, int reqLvl, int hp, int pieces, int unitPrice, int kind,
                GameObject[] prefabs, string[] labels, bool[] woodFlags, int maxStackTiers)
            {
                int row = 0;
                for (float z = zMin; z <= zMax + 0.01f; z += stepZ, row++)
                {
                    int col = 0;
                    for (float x = xMin; x <= xMax + 0.01f; x += stepX, col++)
                    {
                        int h = row * 73 + col * 137 + zoneId * 19;
                        float jx = ((h % 9) - 4) * 0.22f;
                        float jz = (((h / 9) % 9) - 4) * 0.22f;
                        Vector3 c = new Vector3(Mathf.Clamp(x + jx, xMin, xMax), y, Mathf.Clamp(z + jz, zMin, zMax));
                        int tiers = maxStackTiers <= 0 ? 0 : (((row + col) % 3 == 0) ? maxStackTiers : 1);
                        SpawnCluster(c, perCluster, clusterRadius, baseScale, zoneId, reqLvl, hp, pieces, unitPrice, kind,
                            prefabs, labels, woodFlags, tiers);
                    }
                }
            }

            GameObject[] t1Prefabs = { cratePrefab, tirePrefab, drumPrefab };
            string[] t1Labels = { "工业木箱", "废弃轮胎堆", "锈蚀铁皮桶" };
            bool[] t1Wood = { true, false, false };

            // --- T1 Light Yard (Lv.1): Wall-to-wall packed scrap mountains right outside Hub gate! ---
            SpawnPart(cratePrefab, new Vector3(-2.0f, 0f, -76.5f), 6f, 1.10f, 1001, 1, 1, 22, 3, 2, 0, "起步木箱 A", -1, false, false, false, true);
            SpawnPart(cratePrefab, new Vector3(2.0f, 0f, -76.5f), -8f, 1.10f, 1002, 1, 1, 22, 3, 2, 0, "起步木箱 B", -1, false, false, false, true);
            SpawnPart(drumPrefab, new Vector3(-3.8f, 0f, -75.0f), 22f, 1.08f, 1003, 1, 1, 24, 3, 2, 0, "起步铁桶 A", -1, false, false, false, false);
            SpawnPart(drumPrefab, new Vector3(3.8f, 0f, -75.0f), -18f, 1.08f, 1004, 1, 1, 24, 3, 2, 0, "起步铁桶 B", -1, false, false, false, false);
            SpawnPart(tirePrefab, new Vector3(-2.6f, 0f, -72.8f), 40f, 1.06f, 1005, 1, 1, 24, 3, 2, 0, "起步轮胎堆 A", -1, false, false, false, false);
            SpawnPart(tirePrefab, new Vector3(2.6f, 0f, -72.8f), -35f, 1.06f, 1006, 1, 1, 24, 3, 2, 0, "起步轮胎堆 B", -1, false, false, false, false);
            SpawnPart(cratePrefab, new Vector3(-2.0f, 1.12f, -76.5f), 28f, 0.96f, 1001, 1, 1, 20, 3, 2, 0, "堆叠·起步木箱 A", -1, false, false, false, true);
            SpawnPart(cratePrefab, new Vector3(2.0f, 1.12f, -76.5f), -24f, 0.96f, 1002, 1, 1, 20, 3, 2, 0, "堆叠·起步木箱 B", -1, false, false, false, true);

            // Shoulder-to-shoulder T1 scrap sea covering South / SW / SE yard (4.5m grid, 5 props + 2-3 high pyramid stacks!)
            FillScrapField(-123f, 123f, -77f, -29f, 0f, 4.6f, 4.4f, 5, 1.55f, 1.12f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 2);
            // Extra dense scrap walls right along Central South Highway shoulders!
            for (float z = -76f; z <= -29f; z += 3.2f)
            {
                SpawnCluster(new Vector3(-4.4f, 0f, z), 3, 1.25f, 1.08f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 2);
                SpawnCluster(new Vector3(4.4f, 0f, z), 3, 1.25f, 1.08f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 2);
            }

            // --- T2 Auto Garage (West, Lv.2): Bumper-to-bumper wrecked car & stacked salvage sea ---
            GameObject[] t2Prefabs = { carPrefab, tirePrefab, drumPrefab, genPrefab, cratePrefab };
            string[] t2Labels = { "报废轿车", "汽修轮胎堆", "机油废桶", "柴油发电机", "汽修零件箱" };
            bool[] t2Wood = { false, false, false, false, true };
            FillScrapField(-123f, -31f, -28f, 49f, 0f, 5.0f, 4.8f, 5, 1.75f, 1.12f, 2, 2, 130, 3, 8, 1, t2Prefabs, t2Labels, t2Wood, 2);

            // --- T3 Rust Steel Mill (East, Lv.3 outer + Lv.4 furnace floor & +4.5m upper deck) ---
            GameObject[] t3Lv3Prefabs = { girderPrefab, drumPrefab, genPrefab };
            string[] t3Lv3Labels = { "炼钢外围钢梁", "重型废料桶组", "废弃鼓风机" };
            bool[] t3Wood = { false, false, false };
            FillScrapField(31f, 123f, -28f, -7f, 0f, 4.6f, 4.5f, 5, 1.65f, 1.15f, 3, 3, 380, 4, 32, 1, t3Lv3Prefabs, t3Lv3Labels, t3Wood, 2);

            GameObject[] t3Lv4Prefabs = { girderPrefab, genPrefab, girderPrefab };
            string[] t3Lv4Labels = { "重型高炉钢构", "高炉配电模块", "轧钢支撑梁" };
            FillScrapField(42f, 123f, -1f, 42f, 0f, 5.0f, 4.8f, 5, 1.75f, 1.20f, 3, 4, 720, 5, 48, 1, t3Lv4Prefabs, t3Lv4Labels, t3Wood, 2);
            // Upper Steel Mill Mezzanine Deck (Y = 4.5m, packed steel trusses!)
            FillScrapField(64f, 102f, 11f, 29f, 4.5f, 4.4f, 4.2f, 4, 1.50f, 1.15f, 3, 4, 760, 5, 48, 1, t3Lv4Prefabs, t3Lv4Labels, t3Wood, 2);

            // --- T4 Heavy Shipyard (North-West, Lv.5 lower + Lv.6 +3.0m drydock) ---
            GameObject[] t4Lv5Prefabs = { excavatorPrefab, girderPrefab, genPrefab };
            string[] t4Lv5Labels = { "报废重型挖掘机", "船坞重钢梁", "船用柴油机组" };
            FillScrapField(-123f, -33f, 52f, 84f, 0f, 5.4f, 5.0f, 5, 1.90f, 1.22f, 4, 5, 1650, 6, 115, 1, t4Lv5Prefabs, t4Lv5Labels, t3Wood, 1);

            GameObject[] t4Lv6Prefabs = { excavatorPrefab, girderPrefab, transformerPrefab };
            string[] t4Lv6Labels = { "干船坞龙门残骸", "船体装甲桁架", "港口变电箱" };
            FillScrapField(-118f, -38f, 90f, 118f, 3.0f, 5.2f, 5.0f, 5, 1.85f, 1.25f, 4, 6, 2800, 7, 165, 2, t4Lv6Prefabs, t4Lv6Labels, t3Wood, 1);

            // --- T5 Sunken Energy Pit (North-East, Lv.6 rim/flanks + Lv.7 deep pit floor) ---
            GameObject[] t5Lv6Prefabs = { transformerPrefab, girderPrefab, genPrefab };
            string[] t5Lv6Labels = { "高压变电站节点", "深坑电缆桁架", "稳压电容柜" };
            FillScrapField(34f, 123f, 49f, 50.5f, 0f, 4.8f, 4.0f, 4, 1.60f, 1.22f, 5, 6, 4400, 10, 230, 1, t5Lv6Prefabs, t5Lv6Labels, t3Wood, 1);
            FillScrapField(34f, 123f, 60f, 89f, -8.0f, 5.2f, 4.8f, 5, 1.85f, 1.25f, 5, 6, 4800, 10, 230, 1, t5Lv6Prefabs, t5Lv6Labels, t3Wood, 1);

            GameObject[] t5Lv7Prefabs = { transformerPrefab, armorWingPrefab, transformerPrefab, girderPrefab };
            string[] t5Lv7Labels = { "深坑超高压能源阵", "深坑机甲装甲残骸", "高能反应堆电容", "超导支撑骨架" };
            bool[] t5Wood = { false, false, false, false };
            FillScrapField(34f, 123f, 93f, 123f, -8.0f, 5.2f, 4.8f, 5, 1.95f, 1.28f, 5, 7, 8200, 12, 410, 2, t5Lv7Prefabs, t5Lv7Labels, t5Wood, 2);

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

            // =========================================================================
            // ULTRA-DENSE INFILL & TOWERING MOUND PASS (Appended as IDs 9840+ so existing
            // 9,839-part saves migrate 100% losslessly with exact prefix preservation!)
            // Chunky 1.26x-1.40x scale + 3-4 high stacks close every alley & empty Hub flank!
            // =========================================================================
            // 1. T1 Staggered Alley Infill (closes every bare gap across South yard with towering mounds)
            FillScrapField(-120.7f, 120.7f, -74.8f, -31.2f, 0f, 4.6f, 4.4f, 2, 1.35f, 1.32f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 3);
            // 2. T1 West & East Hub-Flanking Junkyard Basins (fills the previously bare asphalt flanks beside Hub!)
            FillScrapField(-122f, -33.5f, -120f, -80f, 0f, 5.2f, 5.0f, 4, 1.55f, 1.30f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 3);
            FillScrapField(30.5f, 122f, -120f, -80f, 0f, 5.2f, 5.0f, 4, 1.55f, 1.30f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 3);
            // 3. Extra Dense Highway Shoulder Mounds right outside Hub North Arch
            for (float z = -75.5f; z <= -30f; z += 3.2f)
            {
                SpawnCluster(new Vector3(-7.0f, 0f, z), 2, 1.35f, 1.30f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 3);
                SpawnCluster(new Vector3(7.0f, 0f, z), 2, 1.35f, 1.30f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 3);
            }
            // 4. T2 Auto Garage Staggered Infill (Lv.2)
            FillScrapField(-120.5f, -33.5f, -25.6f, 46.6f, 0f, 5.0f, 4.8f, 2, 1.65f, 1.32f, 2, 2, 130, 3, 8, 1, t2Prefabs, t2Labels, t2Wood, 2);
            // 5. T3 Rust Steel Mill Staggered Infill (Lv.3 + Lv.4 + +4.5m Mezzanine)
            FillScrapField(33.3f, 120.7f, -25.8f, -9.2f, 0f, 4.6f, 4.5f, 2, 1.55f, 1.32f, 3, 3, 380, 3, 32, 1, t3Lv3Prefabs, t3Lv3Labels, t3Wood, 2);
            FillScrapField(44.5f, 120.5f, 1.4f, 39.6f, 0f, 5.0f, 4.8f, 2, 1.65f, 1.35f, 3, 4, 720, 4, 48, 1, t3Lv4Prefabs, t3Lv4Labels, t3Wood, 2);
            FillScrapField(66.2f, 99.8f, 13.1f, 26.9f, 4.5f, 4.4f, 4.2f, 2, 1.45f, 1.30f, 3, 4, 760, 4, 48, 1, t3Lv4Prefabs, t3Lv4Labels, t3Wood, 2);
            // 6. T4 Heavy Shipyard Staggered Infill (Lv.5 + Lv.6 Drydock)
            FillScrapField(-120.3f, -35.7f, 54.5f, 81.5f, 0f, 5.4f, 5.0f, 2, 1.75f, 1.36f, 4, 5, 1650, 4, 115, 1, t4Lv5Prefabs, t4Lv5Labels, t3Wood, 2);
            FillScrapField(-115.4f, -40.6f, 92.5f, 115.5f, 3.0f, 5.2f, 5.0f, 2, 1.75f, 1.38f, 4, 6, 2800, 5, 165, 2, t4Lv6Prefabs, t4Lv6Labels, t3Wood, 2);
            // 7. T5 Sunken Energy Pit Staggered Infill (Lv.6 + Lv.7 Deep Pit)
            FillScrapField(36.6f, 120.4f, 62.4f, 86.6f, -8.0f, 5.2f, 4.8f, 2, 1.75f, 1.38f, 5, 6, 4800, 6, 230, 1, t5Lv6Prefabs, t5Lv6Labels, t3Wood, 2);
            FillScrapField(36.6f, 120.4f, 95.4f, 120.6f, -8.0f, 5.2f, 4.8f, 2, 1.85f, 1.40f, 5, 7, 8200, 8, 410, 2, t5Lv7Prefabs, t5Lv7Labels, t5Wood, 3);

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
            // Weathered hazard safety stripes flanking unload bay and garage entry
            for (int s = 0; s < 5; s++)
            {
                AddDecorBlock("Hub_HazardN_" + s, new Vector3(7f + s * 3.5f, 0.075f, -83.8f), new Vector3(1.8f, 0.02f, 0.45f), matHazardPaint, hubRoot);
                AddDecorBlock("Hub_GarageBayLine_" + s, new Vector3(-24f + s * 4.0f, 0.075f, -88.5f), new Vector3(0.28f, 0.02f, 3.6f), matHazardPaint, hubRoot);
            }

            // 3 Vehicle Garage Bays (West side of Hub)
            AddBlock("Garage_CanopyRoof", new Vector3(-16f, 5.2f, -99f), new Vector3(20f, 0.35f, 18f), matDarkSteel, hubRoot, 0);
            AddBlock("Garage_PillarNW", new Vector3(-25.5f, 2.6f, -90.5f), new Vector3(0.6f, 5.2f, 0.6f), matRustSteel, hubRoot, 0);
            AddBlock("Garage_PillarNE", new Vector3(-6.5f, 2.6f, -90.5f), new Vector3(0.6f, 5.2f, 0.6f), matRustSteel, hubRoot, 0);
            AddBlock("Garage_PillarSW", new Vector3(-25.5f, 2.6f, -107.5f), new Vector3(0.6f, 5.2f, 0.6f), matRustSteel, hubRoot, 0);
            AddBlock("Garage_PillarSE", new Vector3(-6.5f, 2.6f, -107.5f), new Vector3(0.6f, 5.2f, 0.6f), matRustSteel, hubRoot, 0);
            AddBlock("Garage_SignStrip", new Vector3(-16f, 5.15f, -90f), new Vector3(16f, 0.25f, 0.2f), matGlowCyan, hubRoot, 0);

            // Hub North Exit Neon Gantry Arch + subtle atmospheric exit light shafts
            BuildGantryArch("Hub_NorthArch", new Vector3(0f, 0f, -79f), 16f, 8.5f, 0f, matGlowGreen, hubRoot);
            SpawnVolumetricCone("Hub_ArchShaftL", new Vector3(-4.2f, 7.8f, -79f), 7.6f, 3.4f, matConeGreen, hubRoot);
            SpawnVolumetricCone("Hub_ArchShaftR", new Vector3(4.2f, 7.8f, -79f), 7.6f, 3.4f, matConeGreen, hubRoot);

            SpawnPointLight("Hub_Light_SafeGreen", new Vector3(14f, 4.5f, -92f), "6EC9A4", 13f, 24f, hubRoot);
            SpawnPointLight("Hub_Light_WarmWork", new Vector3(0f, 5.5f, -90f), "F5E0BE", 17f, 28f, hubRoot);
            SpawnPointLight("Hub_Light_NorthArchWarm", new Vector3(0f, 7.2f, -79f), "F0B46A", 14f, 24f, hubRoot);
            SpawnPointLight("Hub_Light_GarageCyan", new Vector3(-16f, 4.4f, -98f), "A8CBE6", 13f, 24f, hubRoot);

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

            // Weathered industrial dashed lane markings (zero-collider decor, statically batched)
            for (float z = -74f; z <= -32f; z += 6.5f)
                AddDecorBlock("Dash_S_" + (int)z, new Vector3(0f, 0.048f, z), new Vector3(0.24f, 0.015f, 3.0f), matHazardPaint, roadRoot);
            for (float x = -118f; x <= -34f; x += 8.0f)
                AddDecorBlock("Dash_W_" + (int)x, new Vector3(x, 0.048f, -34f), new Vector3(3.4f, 0.015f, 0.24f), matHazardPaint, roadRoot);
            for (float x = 34f; x <= 118f; x += 8.0f)
                AddDecorBlock("Dash_E_" + (int)x, new Vector3(x, 0.048f, -34f), new Vector3(3.4f, 0.015f, 0.24f), matHazardPaint, roadRoot);
            for (float x = -72f; x <= 72f; x += 8.0f)
                AddDecorBlock("Dash_N_" + (int)x, new Vector3(x, 0.048f, 52f), new Vector3(3.4f, 0.015f, 0.24f), matHazardPaint, roadRoot);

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
                BuildStreetLamp("Lamp_" + i, lampPositions[i], i >= 8 ? matGlowMagenta : matGlowAmber, i >= 8 ? matConeCyan : matConeAmber, roadRoot);

            // Warm industrial sodium light pools onto rain-damp asphalt (no shadow maps = minimal GPU cost, huge wet-night depth!)
            SpawnPointLight("Road_SodiumPool_S1", new Vector3(0f, 7.6f, -66f), "E8A65C", 15f, 26f, roadRoot);
            SpawnPointLight("Road_SodiumPool_S2", new Vector3(0f, 7.6f, -44f), "E8A65C", 15f, 26f, roadRoot);
            SpawnPointLight("Road_SodiumPool_W", new Vector3(-42f, 7.6f, -28f), "E8A65C", 14f, 24f, roadRoot);
            SpawnPointLight("Road_SodiumPool_E", new Vector3(42f, 7.6f, -28f), "E8A65C", 14f, 24f, roadRoot);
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
            // Warm sodium flank floodlights illuminating the dense Hub-flanking scrap mountains with crisp side-lighting
            BuildStreetLamp("T1_FlankLampW", new Vector3(-56f, 0f, -86f), matGlowAmber, matConeAmber, root);
            BuildStreetLamp("T1_FlankLampE", new Vector3(56f, 0f, -86f), matGlowAmber, matConeAmber, root);
            SpawnPointLight("T1_FlankPoolW", new Vector3(-56f, 7.6f, -86f), "ECA65A", 16f, 30f, root);
            SpawnPointLight("T1_FlankPoolE", new Vector3(56f, 7.6f, -86f), "ECA65A", 16f, 30f, root);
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
            SpawnPointLight("T3_FurnaceMouthGlow", new Vector3(107f, 4.8f, 18f), "FF7B36", 24f, 34f, root);
            SpawnVolumetricCone("T3_FurnaceShaft", new Vector3(106f, 14.2f, 18f), 14.0f, 6.8f, matConeAmber, root);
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
            // Suspended hoist trolley, cables & weathered yellow spreader bar for iconic shipyard silhouette
            AddDecorBlock("T4_HoistTrolley", new Vector3(-78f, 19.6f, 102f), new Vector3(6.2f, 1.8f, 5.2f), matDarkSteel, root);
            AddDecorBlock("T4_HoistCableL", new Vector3(-79.6f, 14.0f, 102f), new Vector3(0.16f, 10.5f, 0.16f), matRustSteel, root);
            AddDecorBlock("T4_HoistCableR", new Vector3(-76.4f, 14.0f, 102f), new Vector3(0.16f, 10.5f, 0.16f), matRustSteel, root);
            AddDecorBlock("T4_HoistSpreader", new Vector3(-78f, 8.8f, 102f), new Vector3(4.2f, 0.65f, 1.4f), matHazardPaint, root);

            SpawnPointLight("T4_DockLight", new Vector3(-78f, 14f, 96f), "A8CBE0", 24f, 54f, root);
            SpawnVolumetricCone("T4_CraneShaftS", new Vector3(-78f, 19.2f, 92f), 16.0f, 7.2f, matConeCyan, root);
            SpawnVolumetricCone("T4_CraneShaftN", new Vector3(-78f, 19.2f, 112f), 16.0f, 7.2f, matConeCyan, root);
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
                SpawnVolumetricCone("T5_PylonShaft_" + i, pylons[i] + new Vector3(0f, 11.5f, 0f), 11.5f, 5.2f, matConeMagenta, root);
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
                SpawnVolumetricCone("T6_TowerShaft_" + i, corners[i] + new Vector3(0f, 15.2f, 0f), 14.8f, 6.2f, matConeCyan, root);
            }
            // Floor reactor power conduits feeding into the Sleeping Titan Core (zero-collider decor)
            AddDecorBlock("T6_ConduitNS", new Vector3(0f, 2.54f, 14f), new Vector3(0.42f, 0.04f, 44f), matGlowCyan, root);
            AddDecorBlock("T6_ConduitEW", new Vector3(0f, 2.54f, 14f), new Vector3(44f, 0.04f, 0.42f), matGlowCyan, root);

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
            motes.transform.position = new Vector3(0f, 7.5f, 0f);
            var main = motes.main;
            main.loop = true;
            main.playOnAwake = true;
            main.maxParticles = 96;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6.5f, 11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.20f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.055f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(Hex("8EB8D8"), Hex("E8AE68"));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = motes.emission;
            emission.rateOverTime = 11f;
            var shape = motes.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(195f, 13f, 195f);
            var colLife = motes.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.45f, 0.22f), new GradientAlphaKey(0.38f, 0.78f), new GradientAlphaKey(0f, 1f) });
            colLife.color = grad;
            var pr = motes.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = matWeaponGlowParticle;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
        }

        static void BuildGantryArch(string name, Vector3 groundCenter, float span, float height, float yawDeg, Material glowMat, Transform parent)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.SetPositionAndRotation(groundCenter, Quaternion.Euler(0f, yawDeg, 0f));
            AddBlock("LegL", new Vector3(-span * 0.5f, height * 0.5f, 0f), new Vector3(1.0f, height, 1.0f), matDarkSteel, g, 0);
            AddBlock("LegR", new Vector3(span * 0.5f, height * 0.5f, 0f), new Vector3(1.0f, height, 1.0f), matDarkSteel, g, 0);
            AddDecorBlock("BaseL", new Vector3(-span * 0.5f, 0.45f, 0f), new Vector3(1.45f, 0.9f, 1.45f), matConcrete, g);
            AddDecorBlock("BaseR", new Vector3(span * 0.5f, 0.45f, 0f), new Vector3(1.45f, 0.9f, 1.45f), matConcrete, g);
            AddBlock("CrossBeam", new Vector3(0f, height, 0f), new Vector3(span + 1.6f, 1.15f, 1.25f), matDarkSteel, g, 0);
            AddDecorBlock("TopRib", new Vector3(0f, height + 0.75f, 0f), new Vector3(span + 0.6f, 0.35f, 0.65f), matRustSteel, g);
            AddDecorBlock("GussetL", new Vector3(-span * 0.5f + 1.0f, height - 1.15f, 0f), new Vector3(1.4f, 1.2f, 0.55f), matRustSteel, g);
            AddDecorBlock("GussetR", new Vector3(span * 0.5f - 1.0f, height - 1.15f, 0f), new Vector3(1.4f, 1.2f, 0.55f), matRustSteel, g);
            AddDecorBlock("NeonBar", new Vector3(0f, height - 0.65f, 0f), new Vector3(span - 1.5f, 0.28f, 0.35f), glowMat, g);
        }

        static void BuildStreetLamp(string name, Vector3 pos, Material glowMat, Material coneMat, Transform parent)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.position = pos;
            AddDecorBlock("Plinth", new Vector3(0f, 0.35f, 0f), new Vector3(0.85f, 0.7f, 0.85f), matConcrete, g);
            AddBlock("Pole", new Vector3(0f, 4.5f, 0f), new Vector3(0.32f, 9f, 0.32f), matDarkSteel, g, 0);
            AddDecorBlock("Arm", new Vector3(0f, 8.95f, 0f), new Vector3(2.3f, 0.26f, 0.42f), matDarkSteel, g);
            AddDecorBlock("Hood", new Vector3(0f, 9.14f, 0f), new Vector3(1.9f, 0.16f, 0.68f), matRustSteel, g);
            AddDecorBlock("Bulb", new Vector3(0f, 8.74f, 0f), new Vector3(1.55f, 0.16f, 0.42f), glowMat, g);
            SpawnVolumetricCone("LightCone", pos + new Vector3(0f, 8.65f, 0f), 8.6f, 3.6f, coneMat, parent);
        }

        static void SpawnVolumetricCone(string name, Vector3 topWorldPos, float height, float bottomRadius, Material coneMat, Transform parent)
        {
            if (!sharedConeMesh || !coneMat) return;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = topWorldPos;
            go.transform.localScale = new Vector3(bottomRadius, height, bottomRadius);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = sharedConeMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = coneMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        static Mesh EnsureLightConeMesh()
        {
            string path = Generated + "LightCone.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing) return existing;

            const int segs = 18;
            const float topR = 0.11f;
            var verts = new Vector3[(segs + 1) * 2];
            var norms = new Vector3[(segs + 1) * 2];
            var uvs = new Vector2[(segs + 1) * 2];
            var tris = new int[segs * 6];
            for (int i = 0; i <= segs; i++)
            {
                float u = (float)i / segs;
                float a = u * Mathf.PI * 2f;
                float cx = Mathf.Cos(a), sz = Mathf.Sin(a);
                Vector3 n = new Vector3(cx, 0.35f, sz).normalized;
                int topIdx = i * 2;
                int botIdx = topIdx + 1;
                verts[topIdx] = new Vector3(cx * topR, 0f, sz * topR);
                verts[botIdx] = new Vector3(cx, -1f, sz);
                norms[topIdx] = n;
                norms[botIdx] = n;
                uvs[topIdx] = new Vector2(u, 1f);
                uvs[botIdx] = new Vector2(u, 0f);
                if (i < segs)
                {
                    int t = i * 6;
                    tris[t + 0] = topIdx;
                    tris[t + 1] = botIdx;
                    tris[t + 2] = topIdx + 2;
                    tris[t + 3] = topIdx + 2;
                    tris[t + 4] = botIdx;
                    tris[t + 5] = botIdx + 2;
                }
            }
            var mesh = new Mesh { name = "VolumetricLightCone" };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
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
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        static GameObject AddDecorBlock(string name, Vector3 localPos, Vector3 scale, Material mat, Transform parent)
        {
            var go = AddBlock(name, localPos, scale, mat, parent, 0);
            var mr = go.GetComponent<Renderer>();
            if (mr) mr.shadowCastingMode = ShadowCastingMode.Off;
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
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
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
            moon.color = Hex("A6C4EA");
            moon.intensity = 1.20f;
            moon.transform.rotation = Quaternion.Euler(38f, -32f, 0f);
            moon.shadows = LightShadows.Soft;
            moon.shadowBias = 0.035f;
            moon.shadowNormalBias = 0.28f;
            RenderSettings.sun = moon;

            // Align skybox moon disc & Mie scatter halo with the exact directional light angle
            Vector3 toMoon = -moon.transform.forward;
            skyMat.SetVector("_MoonDir", new Vector4(toMoon.x, toMoon.y, toMoon.z, 0f));
            RenderSettings.skybox = skyMat;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("2B3B54");
            RenderSettings.ambientEquatorColor = Hex("1F2735");
            RenderSettings.ambientGroundColor = Hex("0F131A");
            RenderSettings.reflectionIntensity = 1.18f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Hex("121B28");
            RenderSettings.fogDensity = 0.0018f;

            // Global sky reflection probe so brushed steel & rain-damp puddles reflect the moonlit sky cleanly
            var probeGo = new GameObject("World_SkyReflectionProbe");
            probeGo.transform.position = new Vector3(0f, 18f, 0f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.size = new Vector3(280f, 90f, 280f);
            probe.resolution = 256;
            probe.intensity = 1.18f;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;

            var vol = new GameObject("ColdNight_GlobalVolume").AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = volumeProfile;
        }

        static GameObject LoadModel(string name, Material mat, bool castShadows = true, bool generateLod1 = false)
        {
            string path = Root + "Art/Models/" + name + ".glb";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) throw new FileNotFoundException("Missing model: " + path);
            var inst = Object.Instantiate(prefab);
            inst.name = name;
            var lod0Renderers = new List<Renderer>();
            var lod1Renderers = new List<Renderer>();
            var lod2Renderers = new List<Renderer>();
            bool isCarProp = name.IndexOf("Car", StringComparison.OrdinalIgnoreCase) >= 0;

            var filters = inst.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                var mf = filters[i];
                var mr = mf.GetComponent<MeshRenderer>();
                if (!mr) continue;
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                lod0Renderers.Add(mr);

                int srcTris = mf.sharedMesh ? mf.sharedMesh.triangles.Length / 3 : 0;
                if (generateLod1 && srcTris > 1200)
                {
                    var lod1Mesh = BuildOrLoadSimplifiedLodMesh(mf.sharedMesh, 9, true, Generated + "LOD/" + name + "_" + i + "_LOD1.asset");
                    if (lod1Mesh != null)
                    {
                        lod1Renderers.Add(CreateLodChild(inst.transform, mf, lod1Mesh, mat, "_LOD1"));
                    }
                    if (srcTris > 6000)
                    {
                        // Ultra-light far LOD2 (~160-1,050 tris, 94-99% reduction) so ALL 16,462 props across the whole 260m map render smoothly at once!
                        var lod2Mesh = BuildOrLoadSimplifiedLodMesh(mf.sharedMesh, isCarProp ? 4 : 6, isCarProp, Generated + "LOD/" + name + "_" + i + "_LOD2.asset");
                        if (lod2Mesh != null)
                        {
                            lod2Renderers.Add(CreateLodChild(inst.transform, mf, lod2Mesh, mat, "_LOD2"));
                        }
                    }
                }
            }

            if (lod1Renderers.Count > 0)
            {
                var lg = inst.GetComponent<LODGroup>();
                if (!lg) lg = inst.AddComponent<LODGroup>();
                // Discrete opaque LOD switching: zero dither stipple, 100% Early-Z & SRP Batcher compatible!
                lg.fadeMode = LODFadeMode.None;
                lg.animateCrossFading = false;
                if (lod2Renderers.Count > 0)
                {
                    // 0.0001f (~7,600m) ensures ZERO distance culling: every single alive scrap object on the 260m map renders at all times!
                    lg.SetLODs(new[]
                    {
                        new LOD(0.13f, lod0Renderers.ToArray()),
                        new LOD(0.048f, lod1Renderers.ToArray()),
                        new LOD(0.0001f, lod2Renderers.ToArray())
                    });
                }
                else
                {
                    lg.SetLODs(new[]
                    {
                        new LOD(0.10f, lod0Renderers.ToArray()),
                        new LOD(0.0001f, lod1Renderers.ToArray())
                    });
                }
                lg.RecalculateBounds();
            }

            string outPrefab = Generated + name + ".prefab";
            var saved = PrefabUtility.SaveAsPrefabAsset(inst, outPrefab);
            Object.DestroyImmediate(inst);

            // Fail-loud self-check: guarantee every saved LOD level holds valid in-prefab MeshRenderers (never {fileID: 0}!)
            var savedLg = saved ? saved.GetComponent<LODGroup>() : null;
            if (savedLg != null)
            {
                var savedLods = savedLg.GetLODs();
                for (int l = 0; l < savedLods.Length; l++)
                {
                    var rs = savedLods[l].renderers;
                    if (rs == null || rs.Length == 0)
                        throw new InvalidDataException($"Saved prefab {name} LOD{l} has no renderers.");
                    for (int r = 0; r < rs.Length; r++)
                    {
                        if (rs[r] == null || !rs[r].transform.IsChildOf(saved.transform))
                            throw new InvalidDataException($"Saved prefab {name} LOD{l} renderer[{r}] is null or outside prefab hierarchy.");
                        var rmf = rs[r].GetComponent<MeshFilter>();
                        if (rmf == null || rmf.sharedMesh == null || rmf.sharedMesh.vertexCount <= 0)
                            throw new InvalidDataException($"Saved prefab {name} LOD{l} renderer[{r}] has missing or empty mesh.");
                    }
                }
            }
            return saved;
        }

        static MeshRenderer CreateLodChild(Transform prefabRoot, MeshFilter srcFilter, Mesh lodMesh, Material mat, string suffix)
        {
            var lodGo = new GameObject(srcFilter.gameObject.name + suffix);
            if (srcFilter.transform == prefabRoot)
            {
                // Root-level glTF MeshFilter: attach LOD child directly under prefabRoot with identity local transform so SaveAsPrefabAsset includes it!
                lodGo.transform.SetParent(prefabRoot, false);
                lodGo.transform.localPosition = Vector3.zero;
                lodGo.transform.localRotation = Quaternion.identity;
                lodGo.transform.localScale = Vector3.one;
            }
            else
            {
                lodGo.transform.SetParent(srcFilter.transform.parent, false);
                lodGo.transform.localPosition = srcFilter.transform.localPosition;
                lodGo.transform.localRotation = srcFilter.transform.localRotation;
                lodGo.transform.localScale = srcFilter.transform.localScale;
            }
            var lmf = lodGo.AddComponent<MeshFilter>();
            lmf.sharedMesh = lodMesh;
            var lmr = lodGo.AddComponent<MeshRenderer>();
            lmr.sharedMaterial = mat;
            // LOD1/LOD2 never cast shadows; runtime distance shadow culling only touches LOD0 renderers.
            lmr.shadowCastingMode = ShadowCastingMode.Off;
            return lmr;
        }

        // Palette-swatch & normal-sector preserving vertex clustering with vertex compaction:
        // cuts 10k-25k beveled props by ~80-95% for LOD1/LOD2 while preserving crisp silhouettes & palette colors!
        static Mesh BuildOrLoadSimplifiedLodMesh(Mesh src, int gridDivisions, bool useNormalSector, string assetPath)
        {
            var verts = src.vertices;
            var norms = src.normals;
            var uvs = src.uv;
            var tris = src.triangles;
            if (verts == null || tris == null || verts.Length == 0 || tris.Length < 9) return null;
            bool hasNorms = norms != null && norms.Length == verts.Length;
            bool hasUvs = uvs != null && uvs.Length == verts.Length;

            Bounds b = src.bounds;
            float maxSpan = Mathf.Max(0.01f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
            float invCell = gridDivisions / maxSpan;
            Vector3 min = b.min;

            var bucketMap = new Dictionary<long, int>(verts.Length / 4);
            var sumPos = new List<Vector3>(verts.Length / 4);
            var sumNrm = new List<Vector3>(verts.Length / 4);
            var sumUv = new List<Vector2>(verts.Length / 4);
            var counts = new List<int>(verts.Length / 4);
            var remap = new int[verts.Length];

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                Vector3 n = hasNorms ? norms[i] : Vector3.up;
                Vector2 uv = hasUvs ? uvs[i] : Vector2.zero;

                int swX = Mathf.Clamp(Mathf.FloorToInt(uv.x * 8f), 0, 7);
                int swY = Mathf.Clamp(Mathf.FloorToInt(uv.y * 8f), 0, 7);
                int swatch = (swY << 3) | swX;

                int nSector = 0;
                if (useNormalSector)
                {
                    float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                    nSector = ax >= ay && ax >= az ? (n.x >= 0f ? 0 : 1) :
                              ay >= az ? (n.y >= 0f ? 2 : 3) : (n.z >= 0f ? 4 : 5);
                }

                int gx = Mathf.Clamp(Mathf.FloorToInt((v.x - min.x) * invCell), 0, 63);
                int gy = Mathf.Clamp(Mathf.FloorToInt((v.y - min.y) * invCell), 0, 63);
                int gz = Mathf.Clamp(Mathf.FloorToInt((v.z - min.z) * invCell), 0, 63);

                long key = ((long)swatch << 21) | ((long)nSector << 18) | ((long)gx << 12) | ((long)gy << 6) | (long)gz;
                if (!bucketMap.TryGetValue(key, out int idx))
                {
                    idx = sumPos.Count;
                    bucketMap[key] = idx;
                    sumPos.Add(v);
                    sumNrm.Add(n);
                    sumUv.Add(uv);
                    counts.Add(1);
                }
                else
                {
                    sumPos[idx] += v;
                    sumNrm[idx] += n;
                    sumUv[idx] += uv;
                    counts[idx]++;
                }
                remap[i] = idx;
            }

            int vCount = sumPos.Count;
            var rawVerts = new Vector3[vCount];
            var rawNorms = new Vector3[vCount];
            var rawUvs = new Vector2[vCount];
            for (int i = 0; i < vCount; i++)
            {
                float inv = 1f / counts[i];
                rawVerts[i] = sumPos[i] * inv;
                Vector3 n = sumNrm[i];
                rawNorms[i] = n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.up;
                rawUvs[i] = sumUv[i] * inv;
            }

            float minCross = maxSpan * maxSpan * 0.00008f;
            float minCrossSq = minCross * minCross;
            var outTris = new List<int>(tris.Length / 4);
            var seenTris = new HashSet<long>();
            var compactMap = new int[vCount];
            for (int i = 0; i < vCount; i++) compactMap[i] = -1;
            var compVerts = new List<Vector3>(vCount);
            var compNorms = new List<Vector3>(vCount);
            var compUvs = new List<Vector2>(vCount);

            int Compact(int oldIdx)
            {
                int mapped = compactMap[oldIdx];
                if (mapped >= 0) return mapped;
                mapped = compVerts.Count;
                compactMap[oldIdx] = mapped;
                compVerts.Add(rawVerts[oldIdx]);
                compNorms.Add(rawNorms[oldIdx]);
                compUvs.Add(rawUvs[oldIdx]);
                return mapped;
            }

            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = remap[tris[i]];
                int bIdx = remap[tris[i + 1]];
                int c = remap[tris[i + 2]];
                if (a == bIdx || bIdx == c || c == a) continue;
                Vector3 cross = Vector3.Cross(rawVerts[bIdx] - rawVerts[a], rawVerts[c] - rawVerts[a]);
                if (cross.sqrMagnitude < minCrossSq) continue;
                int lo = Mathf.Min(a, Mathf.Min(bIdx, c));
                int hi = Mathf.Max(a, Mathf.Max(bIdx, c));
                int mid = a + bIdx + c - lo - hi;
                long triKey = ((long)lo << 40) | ((long)mid << 20) | (long)hi;
                if (!seenTris.Add(triKey)) continue;
                outTris.Add(Compact(a));
                outTris.Add(Compact(bIdx));
                outTris.Add(Compact(c));
            }

            if (outTris.Count < 36 || outTris.Count >= (int)(tris.Length * 0.72f)) return null;

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (!mesh)
            {
                mesh = new Mesh();
                AssetDatabase.CreateAsset(mesh, assetPath);
            }
            mesh.Clear();
            mesh.name = Path.GetFileNameWithoutExtension(assetPath);
            mesh.SetVertices(compVerts);
            mesh.SetNormals(compNorms);
            mesh.SetUVs(0, compUvs);
            mesh.SetTriangles(outTris, 0);
            mesh.RecalculateBounds();
            mesh.Optimize();
            EditorUtility.SetDirty(mesh);
            return mesh;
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
            main.maxParticles = 256;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.44f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.6f, 8.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.055f, 0.115f);
            main.startColor = Color.white;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1.25f;
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.16f;
            var colLife = sparks.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 0.65f), new GradientColorKey(new Color(0.55f, 0.55f, 0.55f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.95f, 0.50f), new GradientAlphaKey(0f, 1f) });
            colLife.color = grad;
            var sizeLife = sparks.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.12f));
            var pr = sparks.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.09f;
            pr.lengthScale = 1.85f;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            pr.sharedMaterial = matWeaponGlowParticle;
            return sparks;
        }

        static ParticleSystem BuildHitBurst()
        {
            var burst = new GameObject("Phase3_HitBurst").AddComponent<ParticleSystem>();
            burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = burst.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 220;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.48f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 4.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
            main.startColor = Color.white;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.15f;
            var shape = burst.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.22f;
            var colLife = burst.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 0.48f), new GradientColorKey(new Color(0.42f, 0.42f, 0.42f), 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.75f, 0.42f), new GradientAlphaKey(0f, 1f) });
            colLife.color = grad;
            var sizeLife = burst.sizeOverLifetime;
            sizeLife.enabled = true;
            var curve = new AnimationCurve(
                new Keyframe(0f, 0.45f),
                new Keyframe(0.28f, 1.15f),
                new Keyframe(1f, 0.08f));
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, curve);
            var pr = burst.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            pr.sharedMaterial = matWeaponGlowParticle;
            return burst;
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
                // Half-resolution Depth-source SSAO: cuts an entire DepthNormals scene pass & 4x pixel cost on laptop GPUs!
                var pDown = aoSettings.FindPropertyRelative("Downsample");
                if (pDown != null)
                {
                    if (pDown.propertyType == SerializedPropertyType.Boolean) pDown.boolValue = true;
                    else pDown.intValue = 1;
                }
                var pSource = aoSettings.FindPropertyRelative("Source");
                if (pSource != null) pSource.intValue = 0; // Depth
                var pBlur = aoSettings.FindPropertyRelative("BlurQuality");
                if (pBlur != null) pBlur.intValue = 1; // Medium bilateral
                var pInt = aoSettings.FindPropertyRelative("Intensity");
                if (pInt != null) pInt.floatValue = 0.65f;
                var pRad = aoSettings.FindPropertyRelative("Radius");
                if (pRad != null) pRad.floatValue = 0.42f;
                var pDir = aoSettings.FindPropertyRelative("DirectLightingStrength");
                if (pDir != null) pDir.floatValue = 0.24f;
                var pFalloff = aoSettings.FindPropertyRelative("Falloff");
                if (pFalloff != null) pFalloff.floatValue = 65f;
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
            pipeline.shadowDistance = 64f;
            pipeline.shadowCascadeCount = 2;
            pipeline.cascade2Split = 0.28f;
            pipeline.msaaSampleCount = 2;
            pipeline.supportsHDR = true;
            pipeline.maxAdditionalLightsCount = 6;
            pipeline.useSRPBatcher = true;
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            QualitySettings.antiAliasing = 2;
            QualitySettings.lodBias = 1.0f;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            EditorUtility.SetDirty(pipeline);

            var albedoTex = ConfigurePaletteMap("albedo", true);
            var metalTex = ConfigurePaletteMap("metallic_smooth", false);
            var emissiveTex = ConfigurePaletteMap("emission", true);

            // Custom IndustrialPropPBR for 16,462 scrap props: brushed steel/matte grain, rain-dew sheen, per-prop weathering, Fresnel rim & GPU instancing!
            litPaletteMat = LoadOrCreateMaterial(SharedGenerated + "ColdNightLit.mat", "ScrapBreaker/IndustrialPropPBR");
            litPaletteMat.SetTexture("_BaseMap", albedoTex);
            litPaletteMat.SetTexture("_MetallicGlossMap", metalTex);
            litPaletteMat.SetTexture("_EmissionMap", emissiveTex);
            litPaletteMat.SetColor("_EmissionColor", Color.white * 1.18f);
            litPaletteMat.SetFloat("_Smoothness", 0.74f);
            litPaletteMat.SetFloat("_WearStrength", 0.27f);
            litPaletteMat.SetFloat("_GrainScale", 6.5f);
            litPaletteMat.SetFloat("_BumpStrength", 0.22f);
            litPaletteMat.SetFloat("_RimStrength", 0.24f);
            litPaletteMat.SetColor("_RimColor", Hex("66A4D4"));
            litPaletteMat.SetFloat("_InstanceTintVar", 0.11f);
            litPaletteMat.enableInstancing = true;

            // Hero IndustrialPropPBR (zero world-position tint drift for moving tools, vehicles, drones, pickups & Titan)
            litHeroMat = LoadOrCreateMaterial(SharedGenerated + "ColdNightHeroLit.mat", "ScrapBreaker/IndustrialPropPBR");
            litHeroMat.SetTexture("_BaseMap", albedoTex);
            litHeroMat.SetTexture("_MetallicGlossMap", metalTex);
            litHeroMat.SetTexture("_EmissionMap", emissiveTex);
            litHeroMat.SetColor("_EmissionColor", Color.white * 1.28f);
            litHeroMat.SetFloat("_Smoothness", 0.82f);
            litHeroMat.SetFloat("_WearStrength", 0.15f);
            litHeroMat.SetFloat("_GrainScale", 7.2f);
            litHeroMat.SetFloat("_BumpStrength", 0.18f);
            litHeroMat.SetFloat("_RimStrength", 0.30f);
            litHeroMat.SetColor("_RimColor", Hex("7CC0EC"));
            litHeroMat.SetFloat("_InstanceTintVar", 0.0f);
            litHeroMat.enableInstancing = true;

            // World-space analytic-normal weathered industrial PBR materials (+ rain-damp asphalt puddles!)
            matAsphalt = MakeWorldPbrMat("P3_Asphalt", "1A2029", "10141B", 0.04f, 0.16f, 0.42f, 2.8f, 0.14f, 0.12f, 0.15f, 0.45f, 0.42f);
            matRoad = MakeWorldPbrMat("P3_Road", "222933", "141920", 0.06f, 0.22f, 0.38f, 2.4f, 0.18f, 0.18f, 0.30f, 0.42f, 0.50f);
            matConcrete = MakeWorldPbrMat("P3_Concrete", "363E49", "242A33", 0.02f, 0.12f, 0.18f, 3.2f, 0.22f, 0.25f, 0.48f, 0.50f, 0.0f);
            matRustSteel = MakeWorldPbrMat("P3_RustSteel", "5A3D31", "33221C", 0.62f, 0.28f, 0.34f, 3.6f, 0.28f, 0.35f, 0.42f, 0.55f, 0.0f);
            matDarkSteel = MakeWorldPbrMat("P3_DarkSteel", "29313C", "191E26", 0.74f, 0.38f, 0.32f, 3.0f, 0.24f, 0.38f, 0.45f, 0.40f, 0.0f);
            matPitRock = MakeWorldPbrMat("P3_PitRock", "191D24", "0E1117", 0.08f, 0.14f, 0.30f, 2.2f, 0.16f, 0.08f, 0.12f, 0.65f, 0.18f);
            matHazardPaint = MakeWorldPbrMat("P3_HazardPaint", "B8842E", "6E4E1B", 0.04f, 0.14f, 0.16f, 4.0f, 0.35f, 0.50f, 0.22f, 0.30f, 0.0f);

            // Grounded industrial practical emissives (restrained HDR so Bloom only halos true light fixtures)
            matGlowGreen = MakeEmissiveMat("P3_GlowGreen", "38B884", 1.28f);
            matGlowCyan = MakeEmissiveMat("P3_GlowCyan", "3CBAD4", 1.50f);
            matGlowAmber = MakeEmissiveMat("P3_GlowAmber", "E69B4C", 1.40f);
            matGlowMagenta = MakeEmissiveMat("P3_GlowMagenta", "9A58D6", 1.38f);

            // Soft additive volumetric light cone materials for street lamps, Hub arch, shipyard cranes, pit pylons & Titan towers
            matConeAmber = MakeVolumetricConeMat("P3_ConeAmber", new Color(0.95f, 0.68f, 0.34f, 0.18f));
            matConeCyan = MakeVolumetricConeMat("P3_ConeCyan", new Color(0.28f, 0.78f, 0.96f, 0.16f));
            matConeGreen = MakeVolumetricConeMat("P3_ConeGreen", new Color(0.24f, 0.82f, 0.60f, 0.15f));
            matConeMagenta = MakeVolumetricConeMat("P3_ConeMagenta", new Color(0.68f, 0.34f, 0.92f, 0.15f));

            // Dedicated HDR additive materials for all 8 weapon attack VFX (beams, slash arcs, shockwave rings & glowing sparks/orbs)
            matWeaponBeam = LoadOrCreateMaterial(SharedGenerated + "WeaponBeam.mat", "ScrapBreaker/WeaponEnergyVFX");
            matWeaponBeam.SetFloat("_CorePower", 4.2f);
            matWeaponBeam.SetFloat("_ScrollSpeed", 8.5f);
            matWeaponBeam.SetFloat("_PulseFreq", 3.5f);
            matWeaponBeam.SetFloat("_PulseAmp", 0.28f);
            matWeaponBeam.SetFloat("_CoreWhite", 0.62f);
            matWeaponBeam.SetFloat("_EdgeFade", 0.06f);

            matWeaponRing = LoadOrCreateMaterial(SharedGenerated + "WeaponRing.mat", "ScrapBreaker/WeaponEnergyVFX");
            matWeaponRing.SetFloat("_CorePower", 3.4f);
            matWeaponRing.SetFloat("_ScrollSpeed", 4.2f);
            matWeaponRing.SetFloat("_PulseFreq", 6.0f);
            matWeaponRing.SetFloat("_PulseAmp", 0.22f);
            matWeaponRing.SetFloat("_CoreWhite", 0.48f);
            matWeaponRing.SetFloat("_EdgeFade", 0.0f);

            matWeaponGlowParticle = LoadOrCreateMaterial(SharedGenerated + "WeaponGlowParticle.mat", "ScrapBreaker/WeaponGlowParticle");
            matWeaponGlowParticle.SetFloat("_CorePower", 3.8f);
            matWeaponGlowParticle.SetFloat("_CoreWhite", 0.56f);
            matWeaponGlowParticle.SetFloat("_GlowBoost", 2.35f);

            skyMat = LoadOrCreateMaterial(SharedGenerated + "NightSky.mat", "ScrapBreaker/ColdNight");

            // Filmic industrial color grading: ACES + SplitToning (cold shadows / warm highlights) + WhiteBalance + optical Bloom
            volumeProfile = LoadOrCreateData<VolumeProfile>(SharedGenerated + "ColdNightVolume.asset");
            var bloom = GetOrAddVolumeSetting<Bloom>(volumeProfile);
            bloom.threshold.Override(1.15f);
            bloom.intensity.Override(0.30f);
            bloom.scatter.Override(0.66f);
            GetOrAddVolumeSetting<Tonemapping>(volumeProfile).mode.Override(TonemappingMode.ACES);
            var grade = GetOrAddVolumeSetting<ColorAdjustments>(volumeProfile);
            grade.postExposure.Override(0.16f);
            grade.contrast.Override(16f);
            grade.saturation.Override(2f);
            var split = GetOrAddVolumeSetting<SplitToning>(volumeProfile);
            split.shadows.Override(Hex("1D2C42"));
            split.highlights.Override(Hex("FFF1DF"));
            split.balance.Override(-12f);
            var wb = GetOrAddVolumeSetting<WhiteBalance>(volumeProfile);
            wb.temperature.Override(-3f);
            wb.tint.Override(2f);
            var vignette = GetOrAddVolumeSetting<Vignette>(volumeProfile);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.50f);
            foreach (var c in volumeProfile.components) EditorUtility.SetDirty(c);
        }

        static Material MakeWorldPbrMat(
            string name, string baseHex, string altHex,
            float metallic, float smoothness, float smoothnessVar,
            float grainScale, float macroScale, float panelScale,
            float seamStrength, float bumpStrength, float puddleAmount = 0f)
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
            m.SetFloat("_PuddleAmount", puddleAmount);
            m.enableInstancing = true;
            return m;
        }

        static Material MakeVolumetricConeMat(string name, Color tint)
        {
            var m = LoadOrCreateMaterial(Generated + name + ".mat", "ScrapBreaker/VolumetricLightCone");
            m.SetColor("_Color", tint);
            m.SetFloat("_Softness", 1.85f);
            m.SetFloat("_VerticalPower", 1.65f);
            m.SetFloat("_NearFade", 3.5f);
            m.enableInstancing = true;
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
            m.enableInstancing = true;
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
