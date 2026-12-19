using System;
using System.Collections.Generic;
using ScrapBreaker.Phase2;

namespace ScrapBreaker.Phase3
{
    public enum ScrapPrefabKind : byte
    {
        WoodCrate = 0,
        TireStack = 1,
        OilDrum = 2,
        CarWreck = 3,
        Generator = 4,
        SteelGirder = 5,
        ExcavatorWreck = 6,
        TransformerBank = 7,
        TitanArmorWing = 8,
        TitanOuterPlate = 9,
        TitanCore = 10
    }

    public struct Phase3PropPlacement
    {
        public int partId;
        public int parentObjectId;
        public byte prefabKind;
        public float yawDeg;
        public float scale;
    }

    public struct PartFootprint
    {
        public float radiusXZ;
        public float height;
    }

    public sealed class Phase3WorldCatalogData
    {
        public List<Phase3PartState> template;
        public Phase3PropPlacement[] placements;
        public int[] group0Ids;
        public int[] group1Ids;
        public int[] group2Ids;
        public int[] group3Ids;
        public int corePartId;
    }

    // Pure C# 5 deterministic world catalog: reproduces 1..9839 and 9840..16462 with 100% field parity,
    // and appends 16463..~28,300 across inner micro-infill and the 390m x 390m outer scraplands.
    public static class Phase3WorldCatalog
    {
        public const int PrefixV1PartCount = 9839;
        public const int PrefixV2PartCount = 16462;
        public const int ScrapPrefabCount = 8;
        public const int TitanPrefabCount = 3;

        const float Deg2Rad = (float)Math.PI / 180f;

        static readonly PartFootprint[] BaseFootprints =
        {
            new PartFootprint { radiusXZ = 0.55f, height = 1.007f }, // 0: WoodCrate
            new PartFootprint { radiusXZ = 0.53f, height = 0.922f }, // 1: TireStack
            new PartFootprint { radiusXZ = 0.42f, height = 1.069f }, // 2: OilDrum
            new PartFootprint { radiusXZ = 1.45f, height = 1.621f }, // 3: CarWreck
            new PartFootprint { radiusXZ = 0.95f, height = 1.541f }, // 4: Generator
            new PartFootprint { radiusXZ = 1.25f, height = 1.460f }, // 5: SteelGirder
            new PartFootprint { radiusXZ = 2.15f, height = 3.316f }, // 6: ExcavatorWreck
            new PartFootprint { radiusXZ = 1.45f, height = 3.830f }, // 7: TransformerBank
            new PartFootprint { radiusXZ = 1.40f, height = 3.515f }, // 8: TitanArmorWing
            new PartFootprint { radiusXZ = 1.60f, height = 3.400f }, // 9: TitanOuterPlate
            new PartFootprint { radiusXZ = 2.20f, height = 5.200f }  // 10: TitanCore
        };

        public static PartFootprint GetBaseFootprint(byte prefabKind)
        {
            if (prefabKind >= BaseFootprints.Length) return BaseFootprints[0];
            return BaseFootprints[prefabKind];
        }

        public static PartFootprint GetFootprint(byte prefabKind, float scale)
        {
            PartFootprint b = GetBaseFootprint(prefabKind);
            float s = scale > 0.01f ? scale : 1f;
            return new PartFootprint { radiusXZ = b.radiusXZ * s, height = b.height * s };
        }

        // Static walkable floor height at (x, z), explicitly gating elevated decks on currentY >= deckY - 0.15f
        // so ground-floor props underneath elevated decks never snap upward!
        public static float GetGroundSupportY(float x, float z, float currentY)
        {
            // T3_UpperDeck: center (83, 4.25, 20), size (42, 0.5, 22) -> [62..104, 9..31], Y = 4.5f
            if (x >= 62f && x <= 104f && z >= 9f && z <= 31f && currentY >= 4.35f)
                return 4.5f;
            // T4_DrydockPlatform [-120..-36, 87..121] & T4_OuterDrydockPlatform [-182..-120, 87..155], Y = 3.0f
            if (x >= -120f && x <= -36f && z >= 87f && z <= 121f && currentY >= 2.85f)
                return 3.0f;
            if (x >= -182f && x <= -120f && z >= 87f && z <= 155f && currentY >= 2.85f)
                return 3.0f;
            // T6_PlazaBase: center (0, 1.25, 14), size (54, 2.5, 54) -> [-27..27, -13..41], Y = 2.5f
            if (x >= -27f && x <= 27f && z >= -13f && z <= 41f && currentY >= 2.35f)
                return 2.5f;
            // T5_DeepPit: [30..195, 56..195], Y = -8.0f
            if (x >= 30f && z >= 56f)
                return -8.0f;
            return 0f;
        }

        sealed class BuilderState
        {
            public readonly List<Phase3PartState> template = new List<Phase3PartState>(29000);
            public readonly List<Phase3PropPlacement> placements = new List<Phase3PropPlacement>(29000);
            public int nextId = 1;
            public int nextParentId = 1000;
        }

        static float Clamp(float v, float min, float max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        static bool IsClearForScrapLegacy(float x, float z)
        {
            if (Math.Abs(x) > 125.5f || Math.Abs(z) > 125.5f) return false;
            if (x >= -30f && x <= 27f && z >= -116f && z <= -78f) return false;
            if (x >= -2.8f && x <= 2.8f && z >= -78f && z <= -27f) return false;
            if (x >= -29f && x <= 29f && z >= -15f && z <= 43f) return false;
            if (x >= 52f && x <= 78f && z >= 52f && z <= 93f) return false;
            if (x >= 42f && x <= 66f && z >= 12f && z <= 28f) return false;
            if (x >= 66f && x <= 82f && z >= -10f && z <= 12f) return false;
            if (x >= -78f && x <= -58f && z >= 71f && z <= 91f) return false;
            if (x >= -10f && x <= 10f && z >= -31f && z <= -11f) return false;
            if (x >= -10f && x <= 10f && z >= 39f && z <= 59f) return false;
            if (x >= -45f && x <= -25f && z >= 4f && z <= 24f) return false;
            if (x >= 25f && x <= 45f && z >= 4f && z <= 24f) return false;
            if (x >= 26f && x <= 33f && z >= 53f) return false;
            if (x >= 28f && z >= 52f && z <= 59f) return false;
            if ((x >= 109f && x <= 119f) && ((z >= 3f && z <= 13f) || (z >= 23f && z <= 33f))) return false;
            if (x >= 47f && x <= 117f && (Math.Abs(z + 4f) < 2.2f || Math.Abs(z - 44f) < 2.2f)) return false;
            if ((Math.Abs(x + 104f) < 3.4f || Math.Abs(x + 52f) < 3.4f) && (Math.Abs(z - 86f) < 3.4f || Math.Abs(z - 118f) < 3.4f)) return false;
            if ((Math.Abs(x - 38f) < 3.6f || Math.Abs(x - 120f) < 3.6f) && (Math.Abs(z - 64f) < 3.6f || Math.Abs(z - 122f) < 3.6f)) return false;
            return true;
        }

        public static bool IsClearForScrapExpanded(float x, float z)
        {
            if (Math.Abs(x) > 190.5f || Math.Abs(z) > 190.5f) return false;
            // Hub safe zone & garages
            if (x >= -30f && x <= 29f && z >= -124.5f && z <= -71.5f) return false;
            // Highways (Central South, West Main, East Main, North Ring)
            if (x >= -5.5f && x <= 5.5f && z >= -78f && z <= -27f) return false;
            if (x >= -191f && x <= -26f && z >= -39.5f && z <= -28.5f) return false;
            if (x >= 26f && x <= 191f && z >= -39.5f && z <= -28.5f) return false;
            if (x >= -157f && x <= 159f && z >= 46.5f && z <= 57.5f) return false;
            // Outer Ring Road (z = -146, x = +-146)
            if (z >= -151f && z <= -141f && x >= -151.5f && x <= 151.5f) return false;
            if (Math.Abs(x + 146f) <= 5f && z >= -151f && z <= 56f) return false;
            if (Math.Abs(x - 146f) <= 5f && z >= -151f && z <= 56f) return false;
            // T6 Titan Plaza deck footprint
            if (x >= -29.5f && x <= 29.5f && z >= -15.5f && z <= 43.5f) return false;
            // All 10 driveable ramps with generous lateral clearance
            if (x >= 52f && x <= 78f && z >= 52f && z <= 95f) return false;     // Pit_MainDriveRamp
            if (x >= 137f && x <= 163f && z >= 52f && z <= 95f) return false;   // Pit_EastDriveRamp
            if (x >= 42f && x <= 66f && z >= 12f && z <= 28f) return false;     // T3_RampWest
            if (x >= 66f && x <= 82f && z >= -10f && z <= 12f) return false;    // T3_RampSouth
            if (x >= -78f && x <= -58f && z >= 71f && z <= 91f) return false;   // T4_DrydockRamp
            if (x >= -158f && x <= -138f && z >= 71f && z <= 91f) return false; // T4_OuterDrydockRamp
            if (x >= -10f && x <= 10f && z >= -31f && z <= -11f) return false;  // T6_RampSouth
            if (x >= -10f && x <= 10f && z >= 39f && z <= 59f) return false;    // T6_RampNorth
            if (x >= -45f && x <= -25f && z >= 4f && z <= 24f) return false;    // T6_RampWest
            if (x >= 25f && x <= 45f && z >= 4f && z <= 24f) return false;      // T6_RampEast
            // T5 Pit retaining walls
            if (x >= 25.5f && x <= 33.5f && z >= 52f) return false;
            if (x >= 27.5f && z >= 51.5f && z <= 59.5f) return false;
            // T3 Steel Mill smokestacks, pillars & outer foundry gantry legs
            if ((x >= 109f && x <= 119f) && ((z >= 3f && z <= 13f) || (z >= 23f && z <= 33f))) return false;
            if (x >= 47f && x <= 188f && (Math.Abs(z + 4f) < 2.6f || Math.Abs(z - 44f) < 2.6f)) return false;
            // T2 Auto Garage inner & outer carport bay columns
            if (x >= -184f && x <= -48f &&
                (Math.Abs(z + 20.8f) < 1.8f || Math.Abs(z + 7.2f) < 1.8f ||
                 Math.Abs(z - 11.2f) < 1.8f || Math.Abs(z - 24.8f) < 1.8f)) return false;
            // T4 inner & outer drydock edges & crane legs
            if ((Math.Abs(x + 104f) < 3.5f || Math.Abs(x + 52f) < 3.5f) && (Math.Abs(z - 86f) < 3.5f || Math.Abs(z - 118f) < 3.5f)) return false;
            if ((Math.Abs(x + 172f) < 3.6f || Math.Abs(x + 128f) < 3.6f) && (Math.Abs(z - 92f) < 3.6f || Math.Abs(z - 148f) < 3.6f)) return false;
            if (x >= -186f && x <= -118f && (Math.Abs(z - 87f) < 2.2f || Math.Abs(z - 155f) < 2.2f)) return false;
            if (Math.Abs(x + 182f) < 2.4f && z >= 85f && z <= 157f) return false;
            // T5 inner & outer energy pylons
            if ((Math.Abs(x - 38f) < 3.8f || Math.Abs(x - 120f) < 3.8f || Math.Abs(x - 176f) < 3.8f) &&
                (Math.Abs(z - 64f) < 3.8f || Math.Abs(z - 122f) < 3.8f || Math.Abs(z - 176f) < 3.8f)) return false;
            if (Math.Abs(x - 110f) < 3.8f && Math.Abs(z - 176f) < 3.8f) return false;
            if (Math.Abs(x - 46f) < 3.8f && Math.Abs(z - 176f) < 3.8f) return false;
            return true;
        }

        static int SpawnPart(
            BuilderState b, byte prefabKind, Vec3 pos, float yaw, float scale,
            int parentObjId, int zoneId, int reqLvl, int hp, int pieces, int unitPrice, int kind,
            string label, int titanGroup, bool locked, bool isTitanPart,
            bool isTitanCore, bool isWood)
        {
            int myId = b.nextId++;
            int chunkIdx = WorldChunkGrid.GetChunkIndex(pos);
            b.template.Add(new Phase3PartState
            {
                id = myId,
                parentObjectId = parentObjId,
                zoneId = zoneId,
                requiredToolLevel = reqLvl,
                maxHp = hp,
                hp = hp,
                pieces = pieces,
                unitPrice = unitPrice,
                pickupKind = kind,
                titanGroup = titanGroup,
                chunkIndex = chunkIdx,
                isLocked = locked,
                isTitanPart = isTitanPart,
                isTitanCore = isTitanCore,
                isWood = isWood,
                displayName = label,
                position = pos
            });
            b.placements.Add(new Phase3PropPlacement
            {
                partId = myId,
                parentObjectId = parentObjId,
                prefabKind = prefabKind,
                yawDeg = yaw,
                scale = scale
            });
            return myId;
        }

        static void SpawnClusterLegacy(
            BuilderState b, Vec3 center, int count, float radius, float baseScale,
            int zoneId, int reqLvl, int hp, int pieces, int unitPrice, int kind,
            byte[] prefabs, string[] labels, bool[] woodFlags, int stackTiers)
        {
            if (!IsClearForScrapLegacy(center.x, center.z)) return;
            int clusterParent = b.nextParentId++;
            for (int k = 0; k < count; k++)
            {
                Vec3 pos = center;
                if (k > 0)
                {
                    float angle = clusterParent * 1.618f + (k - 1) * ((float)Math.PI * 2f / Math.Max(1, count - 1));
                    float r = radius * (0.74f + 0.26f * ((k + clusterParent) % 2));
                    pos.x = Clamp(center.x + (float)Math.Cos(angle) * r, -125.5f, 125.5f);
                    pos.z = Clamp(center.z + (float)Math.Sin(angle) * r, -125.5f, 125.5f);
                    if (!IsClearForScrapLegacy(pos.x, pos.z)) continue;
                }
                int pIdx = (clusterParent + k) % prefabs.Length;
                float yaw = (clusterParent * 37 + k * 63) % 360;
                float sc = baseScale * (k == 0 ? 1.12f : 0.98f + 0.12f * (k % 2));
                SpawnPart(b, prefabs[pIdx], pos, yaw, sc, clusterParent, zoneId, reqLvl,
                    hp, pieces, unitPrice, kind, labels[pIdx], -1, false, false, false, woodFlags[pIdx]);
            }
            for (int tier = 1; tier <= stackTiers; tier++)
            {
                int topIdx = (clusterParent + count + tier) % prefabs.Length;
                Vec3 stackPos = new Vec3(center.x, center.y + (tier * 1.02f) * baseScale, center.z);
                float yaw = (clusterParent * 53 + tier * 41) % 360;
                float sc = baseScale * (tier == 1 ? 0.94f : 0.82f);
                SpawnPart(b, prefabs[topIdx], stackPos, yaw, sc, clusterParent, zoneId, reqLvl,
                    hp, pieces, unitPrice, kind, "堆叠·" + labels[topIdx], -1, false, false, false, woodFlags[topIdx]);
            }
        }

        static void FillScrapFieldLegacy(
            BuilderState b,
            float xMin, float xMax, float zMin, float zMax, float y,
            float stepX, float stepZ, int perCluster, float clusterRadius, float baseScale,
            int zoneId, int reqLvl, int hp, int pieces, int unitPrice, int kind,
            byte[] prefabs, string[] labels, bool[] woodFlags, int maxStackTiers)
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
                    Vec3 c = new Vec3(Clamp(x + jx, xMin, xMax), y, Clamp(z + jz, zMin, zMax));
                    int tiers = maxStackTiers <= 0 ? 0 : (((row + col) % 3 == 0) ? maxStackTiers : 1);
                    SpawnClusterLegacy(b, c, perCluster, clusterRadius, baseScale, zoneId, reqLvl, hp, pieces, unitPrice, kind,
                        prefabs, labels, woodFlags, tiers);
                }
            }
        }

        static void SpawnClusterExpanded(
            BuilderState b, Vec3 center, int count, float radius, float baseScale,
            int zoneId, int reqLvl, int hp, int pieces, int unitPrice, int kind,
            byte[] prefabs, string[] labels, bool[] woodFlags, int stackTiers)
        {
            if (!IsClearForScrapExpanded(center.x, center.z)) return;
            if ((int)WorldChunkGrid.GetZoneAt(center) != zoneId) return;
            int clusterParent = b.nextParentId++;
            int baseSpawned = 0;
            for (int k = 0; k < count; k++)
            {
                Vec3 pos = center;
                if (k > 0)
                {
                    float angle = clusterParent * 1.618f + (k - 1) * ((float)Math.PI * 2f / Math.Max(1, count - 1));
                    float r = radius * (0.74f + 0.26f * ((k + clusterParent) % 2));
                    pos.x = Clamp(center.x + (float)Math.Cos(angle) * r, -190.5f, 190.5f);
                    pos.z = Clamp(center.z + (float)Math.Sin(angle) * r, -190.5f, 190.5f);
                    if (!IsClearForScrapExpanded(pos.x, pos.z)) continue;
                    if ((int)WorldChunkGrid.GetZoneAt(pos) != zoneId) continue;
                }
                int pIdx = (clusterParent + k) % prefabs.Length;
                float yaw = (clusterParent * 37 + k * 63) % 360;
                float sc = baseScale * (k == 0 ? 1.12f : 0.98f + 0.12f * (k % 2));
                SpawnPart(b, prefabs[pIdx], pos, yaw, sc, clusterParent, zoneId, reqLvl,
                    hp, pieces, unitPrice, kind, labels[pIdx], -1, false, false, false, woodFlags[pIdx]);
                baseSpawned++;
            }
            if (baseSpawned == 0) return;

            // Stack tiers strictly above center using compact step so vertical gap never exceeds 0.35m on intact pyramids.
            float currentTop = center.y;
            for (int tier = 1; tier <= stackTiers; tier++)
            {
                int topIdx = (clusterParent + count + tier) % prefabs.Length;
                float sc = baseScale * (tier == 1 ? 0.94f : (tier == 2 ? 0.84f : 0.74f));
                float prevH;
                if (tier == 1)
                {
                    int baseIdx = clusterParent % prefabs.Length;
                    prevH = GetFootprint(prefabs[baseIdx], baseScale * 1.12f).height;
                }
                else
                {
                    int prevTierIdx = (clusterParent + count + tier - 1) % prefabs.Length;
                    float prevSc = baseScale * (tier - 1 == 1 ? 0.94f : 0.84f);
                    prevH = GetFootprint(prefabs[prevTierIdx], prevSc).height;
                }
                // Keep vertical seating flush (no >0.35m overhang gap) while matching natural pyramid heights
                float stepY = Math.Min(prevH * 0.98f, (tier == 1 ? 1.02f : 1.00f) * baseScale);
                if (prevH > 1.05f * baseScale && prevH < 1.35f * baseScale) stepY = prevH * 0.96f;
                currentTop += stepY;
                Vec3 stackPos = new Vec3(center.x, currentTop, center.z);
                float yaw = (clusterParent * 53 + tier * 41) % 360;
                SpawnPart(b, prefabs[topIdx], stackPos, yaw, sc, clusterParent, zoneId, reqLvl,
                    hp, pieces, unitPrice, kind, "堆叠·" + labels[topIdx], -1, false, false, false, woodFlags[topIdx]);
            }
        }

        static void FillScrapFieldExpanded(
            BuilderState b,
            float xMin, float xMax, float zMin, float zMax, float y,
            float stepX, float stepZ, int perCluster, float clusterRadius, float baseScale,
            int zoneId, int reqLvl, int hp, int pieces, int unitPrice, int kind,
            byte[] prefabs, string[] labels, bool[] woodFlags, int maxStackTiers)
        {
            int row = 0;
            for (float z = zMin; z <= zMax + 0.01f; z += stepZ, row++)
            {
                int col = 0;
                for (float x = xMin; x <= xMax + 0.01f; x += stepX, col++)
                {
                    int h = row * 79 + col * 149 + zoneId * 23;
                    float jx = ((h % 9) - 4) * 0.22f;
                    float jz = (((h / 9) % 9) - 4) * 0.22f;
                    Vec3 c = new Vec3(Clamp(x + jx, xMin, xMax), y, Clamp(z + jz, zMin, zMax));
                    int tiers = maxStackTiers <= 0 ? 0 : (((row + col) % 3 == 0) ? maxStackTiers : ((row + col) % 2 == 0 ? Math.Max(1, maxStackTiers - 1) : 1));
                    SpawnClusterExpanded(b, c, perCluster, clusterRadius, baseScale, zoneId, reqLvl, hp, pieces, unitPrice, kind,
                        prefabs, labels, woodFlags, tiers);
                }
            }
        }

        public static Phase3WorldCatalogData BuildCatalog()
        {
            var b = new BuilderState();

            byte[] t1Prefabs = { (byte)ScrapPrefabKind.WoodCrate, (byte)ScrapPrefabKind.TireStack, (byte)ScrapPrefabKind.OilDrum };
            string[] t1Labels = { "工业木箱", "废弃轮胎堆", "锈蚀铁皮桶" };
            bool[] t1Wood = { true, false, false };

            // =========================================================================
            // PASS 1: EXACT 1..9839 V1.1 PREFIX REPRODUCTION
            // =========================================================================
            SpawnPart(b, (byte)ScrapPrefabKind.WoodCrate, new Vec3(-2.0f, 0f, -76.5f), 6f, 1.10f, 1001, 1, 1, 22, 3, 2, 0, "起步木箱 A", -1, false, false, false, true);
            SpawnPart(b, (byte)ScrapPrefabKind.WoodCrate, new Vec3(2.0f, 0f, -76.5f), -8f, 1.10f, 1002, 1, 1, 22, 3, 2, 0, "起步木箱 B", -1, false, false, false, true);
            SpawnPart(b, (byte)ScrapPrefabKind.OilDrum, new Vec3(-3.8f, 0f, -75.0f), 22f, 1.08f, 1003, 1, 1, 24, 3, 2, 0, "起步铁桶 A", -1, false, false, false, false);
            SpawnPart(b, (byte)ScrapPrefabKind.OilDrum, new Vec3(3.8f, 0f, -75.0f), -18f, 1.08f, 1004, 1, 1, 24, 3, 2, 0, "起步铁桶 B", -1, false, false, false, false);
            SpawnPart(b, (byte)ScrapPrefabKind.TireStack, new Vec3(-2.6f, 0f, -72.8f), 40f, 1.06f, 1005, 1, 1, 24, 3, 2, 0, "起步轮胎堆 A", -1, false, false, false, false);
            SpawnPart(b, (byte)ScrapPrefabKind.TireStack, new Vec3(2.6f, 0f, -72.8f), -35f, 1.06f, 1006, 1, 1, 24, 3, 2, 0, "起步轮胎堆 B", -1, false, false, false, false);
            SpawnPart(b, (byte)ScrapPrefabKind.WoodCrate, new Vec3(-2.0f, 1.12f, -76.5f), 28f, 0.96f, 1001, 1, 1, 20, 3, 2, 0, "堆叠·起步木箱 A", -1, false, false, false, true);
            SpawnPart(b, (byte)ScrapPrefabKind.WoodCrate, new Vec3(2.0f, 1.12f, -76.5f), -24f, 0.96f, 1002, 1, 1, 20, 3, 2, 0, "堆叠·起步木箱 B", -1, false, false, false, true);

            FillScrapFieldLegacy(b, -123f, 123f, -77f, -29f, 0f, 4.6f, 4.4f, 5, 1.55f, 1.12f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 2);
            for (float z = -76f; z <= -29f; z += 3.2f)
            {
                SpawnClusterLegacy(b, new Vec3(-4.4f, 0f, z), 3, 1.25f, 1.08f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 2);
                SpawnClusterLegacy(b, new Vec3(4.4f, 0f, z), 3, 1.25f, 1.08f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 2);
            }

            byte[] t2Prefabs = { (byte)ScrapPrefabKind.CarWreck, (byte)ScrapPrefabKind.TireStack, (byte)ScrapPrefabKind.OilDrum, (byte)ScrapPrefabKind.Generator, (byte)ScrapPrefabKind.WoodCrate };
            string[] t2Labels = { "报废轿车", "汽修轮胎堆", "机油废桶", "柴油发电机", "汽修零件箱" };
            bool[] t2Wood = { false, false, false, false, true };
            FillScrapFieldLegacy(b, -123f, -31f, -28f, 49f, 0f, 5.0f, 4.8f, 5, 1.75f, 1.12f, 2, 2, 130, 3, 8, 1, t2Prefabs, t2Labels, t2Wood, 2);

            byte[] t3Lv3Prefabs = { (byte)ScrapPrefabKind.SteelGirder, (byte)ScrapPrefabKind.OilDrum, (byte)ScrapPrefabKind.Generator };
            string[] t3Lv3Labels = { "炼钢外围钢梁", "重型废料桶组", "废弃鼓风机" };
            bool[] t3Wood = { false, false, false };
            FillScrapFieldLegacy(b, 31f, 123f, -28f, -7f, 0f, 4.6f, 4.5f, 5, 1.65f, 1.15f, 3, 3, 380, 4, 32, 1, t3Lv3Prefabs, t3Lv3Labels, t3Wood, 2);

            byte[] t3Lv4Prefabs = { (byte)ScrapPrefabKind.SteelGirder, (byte)ScrapPrefabKind.Generator, (byte)ScrapPrefabKind.SteelGirder };
            string[] t3Lv4Labels = { "重型高炉钢构", "高炉配电模块", "轧钢支撑梁" };
            FillScrapFieldLegacy(b, 42f, 123f, -1f, 42f, 0f, 5.0f, 4.8f, 5, 1.75f, 1.20f, 3, 4, 720, 5, 48, 1, t3Lv4Prefabs, t3Lv4Labels, t3Wood, 2);
            FillScrapFieldLegacy(b, 64f, 102f, 11f, 29f, 4.5f, 4.4f, 4.2f, 4, 1.50f, 1.15f, 3, 4, 760, 5, 48, 1, t3Lv4Prefabs, t3Lv4Labels, t3Wood, 2);

            byte[] t4Lv5Prefabs = { (byte)ScrapPrefabKind.ExcavatorWreck, (byte)ScrapPrefabKind.SteelGirder, (byte)ScrapPrefabKind.Generator };
            string[] t4Lv5Labels = { "报废重型挖掘机", "船坞重钢梁", "船用柴油机组" };
            FillScrapFieldLegacy(b, -123f, -33f, 52f, 84f, 0f, 5.4f, 5.0f, 5, 1.90f, 1.22f, 4, 5, 1650, 6, 115, 1, t4Lv5Prefabs, t4Lv5Labels, t3Wood, 1);

            byte[] t4Lv6Prefabs = { (byte)ScrapPrefabKind.ExcavatorWreck, (byte)ScrapPrefabKind.SteelGirder, (byte)ScrapPrefabKind.TransformerBank };
            string[] t4Lv6Labels = { "干船坞龙门残骸", "船体装甲桁架", "港口变电箱" };
            FillScrapFieldLegacy(b, -118f, -38f, 90f, 118f, 3.0f, 5.2f, 5.0f, 5, 1.85f, 1.25f, 4, 6, 2800, 7, 165, 2, t4Lv6Prefabs, t4Lv6Labels, t3Wood, 1);

            byte[] t5Lv6Prefabs = { (byte)ScrapPrefabKind.TransformerBank, (byte)ScrapPrefabKind.SteelGirder, (byte)ScrapPrefabKind.Generator };
            string[] t5Lv6Labels = { "高压变电站节点", "深坑电缆桁架", "稳压电容柜" };
            FillScrapFieldLegacy(b, 34f, 123f, 49f, 50.5f, 0f, 4.8f, 4.0f, 4, 1.60f, 1.22f, 5, 6, 4400, 10, 230, 1, t5Lv6Prefabs, t5Lv6Labels, t3Wood, 1);
            FillScrapFieldLegacy(b, 34f, 123f, 60f, 89f, -8.0f, 5.2f, 4.8f, 5, 1.85f, 1.25f, 5, 6, 4800, 10, 230, 1, t5Lv6Prefabs, t5Lv6Labels, t3Wood, 1);

            byte[] t5Lv7Prefabs = { (byte)ScrapPrefabKind.TransformerBank, (byte)ScrapPrefabKind.TitanArmorWing, (byte)ScrapPrefabKind.TransformerBank, (byte)ScrapPrefabKind.SteelGirder };
            string[] t5Lv7Labels = { "深坑超高压能源阵", "深坑机甲装甲残骸", "高能反应堆电容", "超导支撑骨架" };
            bool[] t5Wood = { false, false, false, false };
            FillScrapFieldLegacy(b, 34f, 123f, 93f, 123f, -8.0f, 5.2f, 4.8f, 5, 1.95f, 1.28f, 5, 7, 8200, 12, 410, 2, t5Lv7Prefabs, t5Lv7Labels, t5Wood, 2);

            Vec3 titanCenter = new Vec3(0f, 2.5f, 14f);
            int[] g0 = new int[3], g1 = new int[3], g2 = new int[3], g3 = new int[3];
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f;
                float rad = ang * Deg2Rad;
                Vec3 p = new Vec3(titanCenter.x + (float)Math.Sin(rad) * 14.5f, titanCenter.y, titanCenter.z + (float)Math.Cos(rad) * 14.5f);
                g0[i] = SpawnPart(b, (byte)ScrapPrefabKind.TitanArmorWing, p, ang + 180f, 1.75f, 9000, 6, 7, 180000, 25, 2000, 2, "泰坦 I 组·外环护盾翼", 0, false, true, false, false);
            }
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f + 60f;
                float rad = ang * Deg2Rad;
                Vec3 p = new Vec3(titanCenter.x + (float)Math.Sin(rad) * 10.5f, titanCenter.y, titanCenter.z + (float)Math.Cos(rad) * 10.5f);
                g1[i] = SpawnPart(b, (byte)ScrapPrefabKind.TitanOuterPlate, p, ang + 180f, 1.55f, 9000, 6, 7, 240000, 28, 2400, 2, "泰坦 II 组·冷却外甲", 1, true, true, false, false);
            }
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f;
                float rad = ang * Deg2Rad;
                Vec3 p = new Vec3(titanCenter.x + (float)Math.Sin(rad) * 7.2f, titanCenter.y + 0.4f, titanCenter.z + (float)Math.Cos(rad) * 7.2f);
                g2[i] = SpawnPart(b, (byte)ScrapPrefabKind.TitanOuterPlate, p, ang + 180f, 1.65f, 9000, 6, 8, 320000, 30, 2800, 2, "泰坦 III 组·稳压内甲", 2, true, true, false, false);
            }
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f + 60f;
                float rad = ang * Deg2Rad;
                Vec3 p = new Vec3(titanCenter.x + (float)Math.Sin(rad) * 4.6f, titanCenter.y + 1.0f, titanCenter.z + (float)Math.Cos(rad) * 4.6f);
                g3[i] = SpawnPart(b, (byte)ScrapPrefabKind.TitanArmorWing, p, ang + 180f, 1.45f, 9000, 6, 8, 380000, 32, 3200, 2, "泰坦 IV 组·核心约束翼", 3, true, true, false, false);
            }
            int coreId = SpawnPart(b, (byte)ScrapPrefabKind.TitanCore, titanCenter, 0f, 2.4f, 9000, 6, 8, 450000, 40, 4000, 2, "沉睡泰坦·终极核心", 4, true, false, true, false);

            // =========================================================================
            // PASS 2: EXACT 9840..16462 INFILL PREFIX REPRODUCTION
            // =========================================================================
            FillScrapFieldLegacy(b, -120.7f, 120.7f, -74.8f, -31.2f, 0f, 4.6f, 4.4f, 2, 1.35f, 1.32f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 3);
            FillScrapFieldLegacy(b, -122f, -33.5f, -120f, -80f, 0f, 5.2f, 5.0f, 4, 1.55f, 1.30f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 3);
            FillScrapFieldLegacy(b, 30.5f, 122f, -120f, -80f, 0f, 5.2f, 5.0f, 4, 1.55f, 1.30f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 3);
            for (float z = -75.5f; z <= -30f; z += 3.2f)
            {
                SpawnClusterLegacy(b, new Vec3(-7.0f, 0f, z), 2, 1.35f, 1.30f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 3);
                SpawnClusterLegacy(b, new Vec3(7.0f, 0f, z), 2, 1.35f, 1.30f, 1, 1, 24, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 3);
            }
            FillScrapFieldLegacy(b, -120.5f, -33.5f, -25.6f, 46.6f, 0f, 5.0f, 4.8f, 2, 1.65f, 1.32f, 2, 2, 130, 3, 8, 1, t2Prefabs, t2Labels, t2Wood, 2);
            FillScrapFieldLegacy(b, 33.3f, 120.7f, -25.8f, -9.2f, 0f, 4.6f, 4.5f, 2, 1.55f, 1.32f, 3, 3, 380, 3, 32, 1, t3Lv3Prefabs, t3Lv3Labels, t3Wood, 2);
            FillScrapFieldLegacy(b, 44.5f, 120.5f, 1.4f, 39.6f, 0f, 5.0f, 4.8f, 2, 1.65f, 1.35f, 3, 4, 720, 4, 48, 1, t3Lv4Prefabs, t3Lv4Labels, t3Wood, 2);
            FillScrapFieldLegacy(b, 66.2f, 99.8f, 13.1f, 26.9f, 4.5f, 4.4f, 4.2f, 2, 1.45f, 1.30f, 3, 4, 760, 4, 48, 1, t3Lv4Prefabs, t3Lv4Labels, t3Wood, 2);
            FillScrapFieldLegacy(b, -120.3f, -35.7f, 54.5f, 81.5f, 0f, 5.4f, 5.0f, 2, 1.75f, 1.36f, 4, 5, 1650, 4, 115, 1, t4Lv5Prefabs, t4Lv5Labels, t3Wood, 2);
            FillScrapFieldLegacy(b, -115.4f, -40.6f, 92.5f, 115.5f, 3.0f, 5.2f, 5.0f, 2, 1.75f, 1.38f, 4, 6, 2800, 5, 165, 2, t4Lv6Prefabs, t4Lv6Labels, t3Wood, 2);
            FillScrapFieldLegacy(b, 36.6f, 120.4f, 62.4f, 86.6f, -8.0f, 5.2f, 4.8f, 2, 1.75f, 1.38f, 5, 6, 4800, 6, 230, 1, t5Lv6Prefabs, t5Lv6Labels, t3Wood, 2);
            FillScrapFieldLegacy(b, 36.6f, 120.4f, 95.4f, 120.6f, -8.0f, 5.2f, 4.8f, 2, 1.85f, 1.40f, 5, 7, 8200, 8, 410, 2, t5Lv7Prefabs, t5Lv7Labels, t5Wood, 3);

            // =========================================================================
            // PASS 3: 390m x 390m EXPANSION & INNER MICRO-INFILL (IDs 16463..~28,300)
            // All new parts use ScrapPrefabKind 0..7 (LOD2 DrawMeshInstanced ready)
            // and strictly satisfy part.zoneId == (int)WorldChunkGrid.GetZoneAt(part.position).
            // =========================================================================
            byte[] t5Lv7ExpandedPrefabs = { (byte)ScrapPrefabKind.TransformerBank, (byte)ScrapPrefabKind.ExcavatorWreck, (byte)ScrapPrefabKind.TransformerBank, (byte)ScrapPrefabKind.SteelGirder };
            string[] t5Lv7ExpandedLabels = { "深坑超高压能源阵", "深坑重型机组残骸", "高能反应堆电容", "超导支撑骨架" };

            // 3A. Inner North-Central Corridor (x in [-27, 27], z in [60, 124], Y=0, zoneId=1 per GetZoneAt)
            FillScrapFieldExpanded(b, -25.5f, 25.5f, 61.5f, 123.5f, 0f, 5.2f, 5.0f, 4, 1.55f, 1.24f, 1, 1, 34, 3, 2, 0, t1Prefabs, t1Labels, t1Wood, 3);

            // 3B. T1 Outer South Perimeter Junkyard & Hub Outer Flanks (zoneId=1, Lv.1)
            FillScrapFieldExpanded(b, -187f, 187f, -187f, -126.5f, 0f, 5.8f, 5.6f, 4, 1.75f, 1.26f, 1, 1, 36, 3, 1, 0, t1Prefabs, t1Labels, t1Wood, 3);
            FillScrapFieldExpanded(b, -187f, -128f, -123f, -42f, 0f, 5.8f, 5.6f, 4, 1.75f, 1.25f, 1, 1, 36, 3, 1, 0, t1Prefabs, t1Labels, t1Wood, 3);
            FillScrapFieldExpanded(b, 128f, 187f, -123f, -42f, 0f, 5.8f, 5.6f, 4, 1.75f, 1.25f, 1, 1, 36, 3, 1, 0, t1Prefabs, t1Labels, t1Wood, 3);
            // T1 Outer North-Central Corridor extension (x in [-27, 27], z in [127, 187], zoneId=1)
            FillScrapFieldExpanded(b, -25.5f, 25.5f, 128f, 187f, 0f, 5.4f, 5.2f, 4, 1.60f, 1.26f, 1, 1, 40, 3, 1, 0, t1Prefabs, t1Labels, t1Wood, 3);

            // 3C. T2 West Outer Auto Garage Yard (x in [-187, -128], z in [-26, 45], zoneId=2, Lv.2)
            FillScrapFieldExpanded(b, -187f, -128f, -26f, 45f, 0f, 5.8f, 5.6f, 4, 1.85f, 1.25f, 2, 2, 260, 3, 6, 1, t2Prefabs, t2Labels, t2Wood, 2);

            // 3D. T3 East Outer Foundry Yard (x in [128, 187], Y=0, zoneId=3, Lv.3 south & Lv.4 north)
            FillScrapFieldExpanded(b, 128f, 187f, -26f, -8.5f, 0f, 5.6f, 5.4f, 4, 1.75f, 1.24f, 3, 3, 1150, 4, 20, 1, t3Lv3Prefabs, t3Lv3Labels, t3Wood, 2);
            FillScrapFieldExpanded(b, 128f, 187f, -0.5f, 42.5f, 0f, 5.8f, 5.6f, 4, 1.85f, 1.28f, 3, 4, 2250, 5, 30, 1, t3Lv4Prefabs, t3Lv4Labels, t3Wood, 2);

            // 3E. T4 NW Outer Shipyard Lower Ground (Y=0, zoneId=4, Lv.5) + T4_OuterDrydockPlatform (Y=+3.0m, Lv.6)
            FillScrapFieldExpanded(b, -187f, -128f, 59f, 82.5f, 0f, 6.2f, 5.8f, 4, 1.90f, 1.28f, 4, 5, 4800, 6, 68, 1, t4Lv5Prefabs, t4Lv5Labels, t3Wood, 2);
            FillScrapFieldExpanded(b, -118f, -33f, 126f, 187f, 0f, 6.4f, 6.0f, 4, 1.95f, 1.30f, 4, 5, 5100, 6, 68, 1, t4Lv5Prefabs, t4Lv5Labels, t3Wood, 2);
            FillScrapFieldExpanded(b, -187f, -128f, 159f, 187f, 0f, 6.4f, 6.0f, 4, 1.95f, 1.30f, 4, 5, 5300, 6, 68, 1, t4Lv5Prefabs, t4Lv5Labels, t3Wood, 2);
            FillScrapFieldExpanded(b, -177f, -124f, 92f, 150f, 3.0f, 6.0f, 5.8f, 4, 1.85f, 1.30f, 4, 6, 8600, 7, 96, 2, t4Lv6Prefabs, t4Lv6Labels, t3Wood, 2);

            // 3F. T5 NE Outer Sunken Energy Pit (Y=-8.0m, zoneId=5, Lv.6 east entrance & Lv.7 deep outer pit)
            FillScrapFieldExpanded(b, 128f, 187f, 60f, 89f, -8.0f, 6.2f, 5.8f, 4, 1.85f, 1.30f, 5, 6, 13800, 10, 135, 1, t5Lv6Prefabs, t5Lv6Labels, t3Wood, 2);
            FillScrapFieldExpanded(b, 128f, 187f, 96f, 187f, -8.0f, 6.4f, 6.2f, 4, 1.95f, 1.32f, 5, 7, 24800, 12, 220, 2, t5Lv7ExpandedPrefabs, t5Lv7ExpandedLabels, t5Wood, 2);
            FillScrapFieldExpanded(b, 35f, 123f, 127f, 187f, -8.0f, 6.4f, 6.2f, 4, 1.95f, 1.32f, 5, 7, 24800, 12, 220, 2, t5Lv7ExpandedPrefabs, t5Lv7ExpandedLabels, t5Wood, 2);

            return new Phase3WorldCatalogData
            {
                template = b.template,
                placements = b.placements.ToArray(),
                group0Ids = g0,
                group1Ids = g1,
                group2Ids = g2,
                group3Ids = g3,
                corePartId = coreId
            };
        }
    }
}
