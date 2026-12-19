using System;
using System.Collections.Generic;
using ScrapBreaker.Phase2;

namespace ScrapBreaker.Phase3
{
    public enum WorldZone
    {
        Hub = 0,
        T1_LightYard = 1,
        T2_AutoGarage = 2,
        T3_SteelMill = 3,
        T4_Shipyard = 4,
        T5_EnergyPit = 5,
        T6_TitanPlaza = 6
    }

    // 390m x 390m single-scene 6x6 chunk grid (65m per chunk).
    // Visual culling is decoupled from logic state: hidden chunks preserve inventory, drops, hardness, and timers.
    public static class WorldChunkGrid
    {
        public const float LegacyWorldHalfSize = 130f;
        public const float LegacyWorldSize = 260f;
        public const int LegacyGridDim = 4;
        public const int LegacyTotalChunks = 16;

        public const float WorldHalfSize = 195f;
        public const float WorldSize = 390f;
        public const float ChunkSize = 65f;
        public const int GridDim = 6;
        public const int TotalChunks = 36;
        public const ulong AllChunksMask = (1UL << 36) - 1UL;

        public static int GetChunkCoords(Vec3 pos, out int cx, out int cz)
        {
            cx = (int)Math.Floor((pos.x + WorldHalfSize) / ChunkSize);
            cz = (int)Math.Floor((pos.z + WorldHalfSize) / ChunkSize);
            if (cx < 0) cx = 0; else if (cx >= GridDim) cx = GridDim - 1;
            if (cz < 0) cz = 0; else if (cz >= GridDim) cz = GridDim - 1;
            return cz * GridDim + cx;
        }

        public static int GetChunkIndex(Vec3 pos)
        {
            int cx, cz;
            return GetChunkCoords(pos, out cx, out cz);
        }

        public static int GetLegacy260ChunkCoords(Vec3 pos, out int cx, out int cz)
        {
            cx = (int)Math.Floor((pos.x + LegacyWorldHalfSize) / ChunkSize);
            cz = (int)Math.Floor((pos.z + LegacyWorldHalfSize) / ChunkSize);
            if (cx < 0) cx = 0; else if (cx >= LegacyGridDim) cx = LegacyGridDim - 1;
            if (cz < 0) cz = 0; else if (cz >= LegacyGridDim) cz = LegacyGridDim - 1;
            return cz * LegacyGridDim + cx;
        }

        public static int GetLegacy260ChunkIndex(Vec3 pos)
        {
            int cx, cz;
            return GetLegacy260ChunkCoords(pos, out cx, out cz);
        }

        // Returns 36-bit mask of active visual chunks (player chunk + all 8 neighbors = up to 9 chunks). Zero GC!
        public static ulong ComputeActiveChunkMask(Vec3 focusPos)
        {
            int cx, cz;
            GetChunkCoords(focusPos, out cx, out cz);
            ulong mask = 0UL;
            for (int dz = -1; dz <= 1; dz++)
            {
                int nz = cz + dz;
                if (nz < 0 || nz >= GridDim) continue;
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = cx + dx;
                    if (nx < 0 || nx >= GridDim) continue;
                    mask |= 1UL << (nz * GridDim + nx);
                }
            }
            return mask;
        }

        public static bool IsChunkActive(ulong activeMask, int chunkIndex)
        {
            if (chunkIndex < 0 || chunkIndex >= TotalChunks) return false;
            return (activeMask & (1UL << chunkIndex)) != 0UL;
        }

        // Deterministic zone classification for HUD badges & layered dynamic BGM transitions
        public static WorldZone GetZoneAt(Vec3 pos)
        {
            // Hub safe zone (south-center)
            if (pos.x >= -28f && pos.x <= 28f && pos.z >= -124f && pos.z <= -72f)
                return WorldZone.Hub;
            // T6 Titan Plaza (world center)
            if (pos.x >= -38f && pos.x <= 38f && pos.z >= -26f && pos.z <= 54f)
                return WorldZone.T6_TitanPlaza;
            // T5 Energy Deep Pit (north-east sunken pit + rim staging transformers at z=50)
            if (pos.x >= 30f && pos.z >= 48f)
                return WorldZone.T5_EnergyPit;
            // T4 Heavy Shipyard (north-west)
            if (pos.x <= -30f && pos.z >= 52f)
                return WorldZone.T4_Shipyard;
            // T3 Rust Steel Mill (east)
            if (pos.x >= 38f && pos.z > -36f && pos.z < 48f)
                return WorldZone.T3_SteelMill;
            // T2 Auto Garage (west)
            if (pos.x <= -38f && pos.z > -36f && pos.z < 52f)
                return WorldZone.T2_AutoGarage;
            return WorldZone.T1_LightYard;
        }

        public static string GetZoneLabel(WorldZone z)
        {
            switch (z)
            {
                case WorldZone.Hub: return "安全枢纽 · 回收站";
                case WorldZone.T1_LightYard: return "T1 外围轻废堆场";
                case WorldZone.T2_AutoGarage: return "T2 废弃汽修车棚";
                case WorldZone.T3_SteelMill: return "T3 锈蚀多层炼钢厂";
                case WorldZone.T4_Shipyard: return "T4 废弃重工干船坞";
                case WorldZone.T5_EnergyPit: return "T5 地下能源机电深坑";
                case WorldZone.T6_TitanPlaza: return "T6 中心泰坦反应堆广场";
                default: return "未知废墟";
            }
        }
    }

    [Serializable]
    public sealed class Phase3PartState
    {
        public int id;
        public int parentObjectId;
        public int zoneId;            // 1..6
        public int requiredToolLevel; // 1..8
        public int maxHp;
        public float hp;
        public int pieces;
        public int unitPrice;
        public int pickupKind;        // 0=Metal, 1=Circuit, 2=RareGold
        public int paidMask;
        public int titanGroup = -1;   // -1=normal, 0..3=Titan 4 groups, 4=Titan Core
        public int chunkIndex;        // 0..35
        public bool isLocked;
        public bool isTitanPart;
        public bool isTitanCore;
        public bool isWood;
        public int meltStacks;        // 0..5 (Thermal Torch melt buildup)
        public bool resonantMarked;   // Sonic Resonator mark
        public string displayName;
        public Vec3 position;
        public ElementalStatusState status = new ElementalStatusState();

        public bool ImmuneToHardnessBypass { get { return isLocked || isTitanPart || isTitanCore; } }

        public int EffectiveHardness
        {
            get { return status.EffectiveHardness(requiredToolLevel, ImmuneToHardnessBypass); }
        }

        public int ApplyHit(
            int toolLevel,
            float damage,
            DamageType type,
            DamageSourceKind source,
            bool hitWeakpoint,
            bool piercingBonus = false)
        {
            if (isLocked || hp <= 0f || float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f)
                return 0;

            // GDD §3 strict rule: Lv.8 Titan Core accepts ONLY direct handheld Lv.8 Quantum Ray damage!
            if (isTitanCore)
            {
                if (source != DamageSourceKind.QuantumHandheld || toolLevel < 8)
                    return 0;
            }

            int effHardness = requiredToolLevel;
            if (!ImmuneToHardnessBypass)
            {
                bool hasBypass = status.HasAcid || piercingBonus;
                if (hasBypass) effHardness = Math.Max(1, requiredToolLevel - 1);
            }
            if (toolLevel < effHardness) return 0;

            float mult = status.ComputeMultiplier(type, hitWeakpoint);
            float finalDmg = damage * mult;
            int before = Phase2PartState.PaidPieces(paidMask, pieces);
            hp = Math.Max(0f, hp - finalDmg);
            paidMask |= Phase2PartState.ThresholdMask(hp, maxHp);
            if (hp <= 0f)
            {
                meltStacks = 0;
                resonantMarked = false;
                status.Clear();
            }
            return Phase2PartState.PaidPieces(paidMask, pieces) - before;
        }
    }

    public struct Phase3DamageCandidate
    {
        public Phase3PartState part;
        public float rawDamage;
        public bool hitWeakpoint;
        public bool isPrimary;
        public int toolLevelOverride;
        public bool piercingBonus;
    }

    public struct Phase3DamageResult
    {
        public Phase3PartState part;
        public int droppedPieces;
        public bool broke;
        public bool produceCompressed;
    }

    // 12-Part + Final Core Sleeping Titan Reactor (GDD §3: 4 Groups x 3 Parts + Quantum-Only Core).
    // Outer groups 0 & 1 require Lv.7; inner groups 2 & 3 and Core require Lv.8.
    // Group transitions commit strictly AFTER each damage batch completes (zero spill damage).
    [Serializable]
    public sealed class Titan12System
    {
        public int[] group0Ids = new int[3];
        public int[] group1Ids = new int[3];
        public int[] group2Ids = new int[3];
        public int[] group3Ids = new int[3];
        public int corePartId;
        public int currentUnlockedGroup; // 0..3 while armor active; 4 when Core unlocked
        public bool coreUnlocked;
        public bool coreDestroyed;

        [NonSerialized]
        List<Phase3PartState> boundParts;

        public void Bind(List<Phase3PartState> parts)
        {
            boundParts = parts;
            SyncLocksFromPartHp();
        }

        public int[] GetGroupIds(int groupIndex)
        {
            switch (groupIndex)
            {
                case 0: return group0Ids;
                case 1: return group1Ids;
                case 2: return group2Ids;
                case 3: return group3Ids;
                default: return null;
            }
        }

        public int RemainingInGroup(int groupIndex)
        {
            if (boundParts == null) return 0;
            var ids = GetGroupIds(groupIndex);
            if (ids == null) return 0;
            int alive = 0;
            for (int i = 0; i < ids.Length; i++)
            {
                var p = FindPart(ids[i]);
                if (p != null && p.hp > 0f) alive++;
            }
            return alive;
        }

        public int TotalRemainingArmorParts
        {
            get
            {
                return RemainingInGroup(0) + RemainingInGroup(1) + RemainingInGroup(2) + RemainingInGroup(3);
            }
        }

        public void SyncLocksFromPartHp()
        {
            if (boundParts == null) return;
            bool prevCleared = true;
            int highestOpen = 0;

            for (int g = 0; g < 4; g++)
            {
                var ids = GetGroupIds(g);
                int aliveInGroup = 0;
                bool groupOpen = prevCleared;
                if (groupOpen) highestOpen = g;

                if (ids != null)
                {
                    for (int i = 0; i < ids.Length; i++)
                    {
                        var p = FindPart(ids[i]);
                        if (p == null) continue;
                        p.isTitanPart = true;
                        p.titanGroup = g;
                        p.isLocked = !groupOpen;
                        if (p.hp > 0f) aliveInGroup++;
                    }
                }
                prevCleared = prevCleared && (aliveInGroup == 0);
            }

            coreUnlocked = prevCleared;
            currentUnlockedGroup = coreUnlocked ? 4 : highestOpen;
            var core = FindPart(corePartId);
            if (core != null)
            {
                core.isTitanCore = true;
                core.titanGroup = 4;
                core.isLocked = !coreUnlocked;
                coreDestroyed = (core.hp <= 0f);
            }
        }

        public void RefreshAfterBatch(out bool groupAdvanced, out bool coreJustUnlocked)
        {
            groupAdvanced = false;
            coreJustUnlocked = false;
            if (boundParts == null) return;
            int prevGroup = currentUnlockedGroup;
            bool wasCoreUnlocked = coreUnlocked;
            SyncLocksFromPartHp();
            if (currentUnlockedGroup > prevGroup && !coreUnlocked) groupAdvanced = true;
            if (!wasCoreUnlocked && coreUnlocked) coreJustUnlocked = true;
        }

        Phase3PartState FindPart(int id)
        {
            for (int i = 0; i < boundParts.Count; i++)
                if (boundParts[i].id == id) return boundParts[i];
            return null;
        }
    }

    public static class Phase3DamageResolver
    {
        static readonly List<Phase3DamageCandidate> scratchSorted = new List<Phase3DamageCandidate>();
        static readonly HashSet<int> scratchSeenParts = new HashSet<int>();
        static readonly Dictionary<int, float> scratchParentBudget = new Dictionary<int, float>();
        static readonly Comparison<Phase3DamageCandidate> CompareCandidates = CompareCandidateOrder;

        static int CompareCandidateOrder(Phase3DamageCandidate a, Phase3DamageCandidate b)
        {
            if (a.isPrimary != b.isPrimary) return a.isPrimary ? -1 : 1;
            int idA = a.part != null ? a.part.id : int.MaxValue;
            int idB = b.part != null ? b.part.id : int.MaxValue;
            return idA.CompareTo(idB);
        }

        public static void ResolveBatchInto(
            List<Phase3DamageCandidate> candidates,
            int toolLevel,
            DamageType type,
            DamageSourceKind source,
            float maxDamagePerParent,
            bool produceCompressed,
            Titan12System titan,
            List<Phase3DamageResult> outResults,
            out bool groupAdvanced,
            out bool coreJustUnlocked,
            bool deferTitanRefresh = false)
        {
            outResults.Clear();
            groupAdvanced = false;
            coreJustUnlocked = false;

            if (candidates == null || candidates.Count == 0)
            {
                if (!deferTitanRefresh && titan != null)
                    titan.RefreshAfterBatch(out groupAdvanced, out coreJustUnlocked);
                return;
            }

            scratchSorted.Clear();
            for (int i = 0; i < candidates.Count; i++) scratchSorted.Add(candidates[i]);
            scratchSorted.Sort(CompareCandidates);

            scratchSeenParts.Clear();
            scratchParentBudget.Clear();

            for (int i = 0; i < scratchSorted.Count; i++)
            {
                var c = scratchSorted[i];
                if (c.part == null || c.part.isLocked || c.part.hp <= 0f ||
                    float.IsNaN(c.rawDamage) || float.IsInfinity(c.rawDamage) || c.rawDamage <= 0f)
                    continue;
                if (!scratchSeenParts.Add(c.part.id)) continue;

                float budgetLeft;
                if (!scratchParentBudget.TryGetValue(c.part.parentObjectId, out budgetLeft))
                    budgetLeft = maxDamagePerParent;
                if (float.IsNaN(budgetLeft) || budgetLeft <= 0f) continue;

                float mult = c.part.status != null ? c.part.status.ComputeMultiplier(type, c.hitWeakpoint) : 1f;
                float desiredFinal = c.rawDamage * mult;
                float allowedFinal = Math.Min(desiredFinal, budgetLeft);
                float appliedRaw = mult > 0f ? allowedFinal / mult : 0f;

                int effLvl = c.toolLevelOverride > 0 ? c.toolLevelOverride : toolLevel;
                float hpBefore = c.part.hp;
                int dropped = c.part.ApplyHit(effLvl, appliedRaw, type, source, c.hitWeakpoint, c.piercingBonus);
                if (c.part.hp < hpBefore)
                {
                    scratchParentBudget[c.part.parentObjectId] = Math.Max(0f, budgetLeft - allowedFinal);
                    outResults.Add(new Phase3DamageResult
                    {
                        part = c.part,
                        droppedPieces = dropped,
                        broke = c.part.hp <= 0f,
                        produceCompressed = produceCompressed
                    });
                }
            }

            if (!deferTitanRefresh && titan != null)
                titan.RefreshAfterBatch(out groupAdvanced, out coreJustUnlocked);
        }
    }
}
