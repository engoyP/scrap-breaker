using System;
using System.Collections.Generic;

namespace ScrapBreaker.Phase2
{
    [Serializable]
    public sealed class Phase2PartState
    {
        public int id;
        public int parentObjectId;
        public int tier;
        public int maxHp;
        public float hp;
        public int pieces;
        public int unitPrice;
        public int pickupKind;
        public int paidMask;
        public bool isLocked;
        public bool isTitanPart;
        public bool isTitanCore;
        public bool isWood;
        public Vec3 position;
        public ElementalStatusState status = new ElementalStatusState();

        public bool ImmuneToHardnessBypass { get { return isLocked || isTitanPart || isTitanCore; } }

        public int EffectiveHardness
        {
            get { return status.EffectiveHardness(tier, ImmuneToHardnessBypass); }
        }

        public static int ThresholdMask(float currentHp, int maximum)
        {
            if (currentHp <= 0f) return 15;
            if (currentHp <= maximum * 0.25f) return 7;
            if (currentHp <= maximum * 0.50f) return 3;
            return currentHp <= maximum * 0.75f ? 1 : 0;
        }

        public static int PaidPieces(int mask, int totalPieces)
        {
            if (mask == 15) return totalPieces;
            return (mask & 1) + ((mask >> 1) & 1) + ((mask >> 2) & 1);
        }

        public static bool IsPaidMaskConsistent(float currentHp, int maximum, int mask)
        {
            if (currentHp <= 0f) return mask == 15;
            if (mask == 15) return false;
            if (ThresholdMask(currentHp, maximum) == mask) return true;
            const float eps = 0.001f;
            float lo = Math.Max(0.0001f, currentHp - eps);
            float hi = Math.Min((float)maximum, currentHp + eps);
            return ThresholdMask(lo, maximum) == mask || ThresholdMask(hi, maximum) == mask;
        }

        public int ApplyRawHit(int toolLevel, float damage, DamageType type, bool hitWeakpoint, bool piercingBonus = false)
        {
            if (isLocked || hp <= 0f || float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f) return 0;
            // Acid reduces hardness by 1; piercing adds +1 effective level; take the stronger one, never stack both!
            int normalEffHardness = tier;
            if (!ImmuneToHardnessBypass)
            {
                bool hasBypass = status.HasAcid || piercingBonus;
                if (hasBypass) normalEffHardness = Math.Max(1, tier - 1);
            }
            if (toolLevel < normalEffHardness) return 0;

            float mult = status.ComputeMultiplier(type, hitWeakpoint);
            float finalDmg = damage * mult;
            int before = PaidPieces(paidMask, pieces);
            hp = Math.Max(0f, hp - finalDmg);
            paidMask |= ThresholdMask(hp, maxHp);
            return PaidPieces(paidMask, pieces) - before;
        }
    }

    public struct DamageCandidate
    {
        public Phase2PartState part;
        public float rawDamage;
        public bool hitWeakpoint;
        public bool isPrimary;
        public int toolLevelOverride; // 0 = use batch toolLevel; >0 = per-candidate fixed level (e.g. Acid caster level)
        public bool piercingBonus;    // Per-candidate piercing bonus so AOE splash never inherits single-target piercing
    }

    public struct DamageResultItem
    {
        public Phase2PartState part;
        public int droppedPieces;
        public bool broke;
    }

    // GDD §6 & §8: Deduplicates by part ID, prioritizes primary hit before splash, shares parent-object FINAL damage budget,
    // skips locked parts, does not mutate caller list, and refreshes Proto-Titan core unlock ONLY after the batch completes.
    public static class DamageBatchResolver
    {
        static readonly List<DamageCandidate> scratchSortedCandidates = new List<DamageCandidate>();
        static readonly HashSet<int> scratchSeenParts = new HashSet<int>();
        static readonly Dictionary<int, float> scratchParentBudget = new Dictionary<int, float>();

        public static void ResolveBatchInto(
            List<DamageCandidate> candidates,
            int toolLevel,
            DamageType type,
            float maxDamagePerParent,
            ProtoTitanSystem protoTitan,
            List<DamageResultItem> outResults,
            out bool coreJustUnlocked,
            bool piercingBonus = false,
            bool deferTitanRefresh = false)
        {
            outResults.Clear();
            coreJustUnlocked = false;
            if (candidates == null || candidates.Count == 0)
            {
                if (!deferTitanRefresh && protoTitan != null)
                    coreJustUnlocked = protoTitan.RefreshUnlockAfterBatch();
                return;
            }

            // Copy to scratch buffer so caller's candidate list order is never mutated
            scratchSortedCandidates.Clear();
            for (int i = 0; i < candidates.Count; i++) scratchSortedCandidates.Add(candidates[i]);

            // Primary hits first (prevents splash consuming parent budget before primary), then stable part ID
            scratchSortedCandidates.Sort(delegate(DamageCandidate a, DamageCandidate b)
            {
                if (a.isPrimary != b.isPrimary) return a.isPrimary ? -1 : 1;
                int idA = a.part != null ? a.part.id : int.MaxValue;
                int idB = b.part != null ? b.part.id : int.MaxValue;
                return idA.CompareTo(idB);
            });

            scratchSeenParts.Clear();
            scratchParentBudget.Clear();

            for (int i = 0; i < scratchSortedCandidates.Count; i++)
            {
                var c = scratchSortedCandidates[i];
                if (c.part == null || c.part.isLocked || c.part.hp <= 0f ||
                    float.IsNaN(c.rawDamage) || float.IsInfinity(c.rawDamage) || c.rawDamage <= 0f)
                    continue;
                if (!scratchSeenParts.Add(c.part.id)) continue;

                float budgetLeft;
                if (!scratchParentBudget.TryGetValue(c.part.parentObjectId, out budgetLeft))
                    budgetLeft = maxDamagePerParent;
                if (float.IsNaN(budgetLeft) || budgetLeft <= 0f) continue;

                // Enforce parent budget against final post-multiplier damage (Cryo/weakpoint cannot break parent cap)
                float mult = c.part.status != null ? c.part.status.ComputeMultiplier(type, c.hitWeakpoint) : 1f;
                float desiredFinal = c.rawDamage * mult;
                float allowedFinal = Math.Min(desiredFinal, budgetLeft);
                float appliedRaw = mult > 0f ? allowedFinal / mult : 0f;

                int effToolLevel = c.toolLevelOverride > 0 ? c.toolLevelOverride : toolLevel;
                bool effPiercing = piercingBonus || c.piercingBonus;
                float hpBefore = c.part.hp;
                int dropped = c.part.ApplyRawHit(effToolLevel, appliedRaw, type, c.hitWeakpoint, effPiercing);
                if (c.part.hp < hpBefore)
                {
                    scratchParentBudget[c.part.parentObjectId] = Math.Max(0f, budgetLeft - allowedFinal);
                    outResults.Add(new DamageResultItem
                    {
                        part = c.part,
                        droppedPieces = dropped,
                        broke = c.part.hp <= 0f
                    });
                }
            }

            if (!deferTitanRefresh && protoTitan != null)
                coreJustUnlocked = protoTitan.RefreshUnlockAfterBatch();
        }

        public static List<DamageResultItem> ResolveBatch(
            List<DamageCandidate> candidates,
            int toolLevel,
            DamageType type,
            float maxDamagePerParent,
            ProtoTitanSystem protoTitan,
            bool piercingBonus = false)
        {
            var results = new List<DamageResultItem>();
            bool unlocked;
            ResolveBatchInto(candidates, toolLevel, type, maxDamagePerParent, protoTitan, results, out unlocked, piercingBonus);
            return results;
        }
    }

    [Serializable]
    public sealed class C4ChargeState
    {
        public int chargeId;
        public int targetPartId; // -1 if placed directly on world surface
        public Vec3 fallbackPosition;
        public float remainingFuse;
        public int hardnessCap; // Lv.3 per GDD §4.3

        public bool Valid
        {
            get
            {
                return chargeId > 0 && (targetPartId == -1 || targetPartId > 0) &&
                    Vec3.IsFinite(fallbackPosition) &&
                    hardnessCap >= 1 && hardnessCap <= 3 &&
                    !float.IsNaN(remainingFuse) && !float.IsInfinity(remainingFuse) &&
                    remainingFuse >= 0f && remainingFuse <= 3.05f;
            }
        }
    }

    public static class C4Service
    {
        public const float DefaultFuse = 3.0f;
        public const float PrimaryDamage = 900f;
        public const float SplashDamage = 300f;
        public const float SplashRadius = 6.0f;
        public const int MaxSplashTargets = 2;

        public static C4ChargeState Plant(int chargeId, Phase2PartState target, Vec3 worldPos)
        {
            return new C4ChargeState
            {
                chargeId = chargeId,
                targetPartId = target != null ? target.id : -1,
                fallbackPosition = target != null ? target.position : worldPos,
                remainingFuse = DefaultFuse,
                hardnessCap = 3
            };
        }

        static readonly List<DamageCandidate> scratchC4Candidates = new List<DamageCandidate>();
        static readonly List<KeyValuePair<float, Phase2PartState>> scratchC4Neighbors = new List<KeyValuePair<float, Phase2PartState>>();
        static readonly List<DamageResultItem> scratchDetResults = new List<DamageResultItem>();

        // Zero-GC-on-idle tick: writes into caller-supplied result buffer.
        // Same-frame multi-C4 detonations defer Proto-Titan core unlock until all expired C4s resolve,
        // preventing a second C4 on the same tick from spilling splash onto a freshly unlocked core.
        public static void TickChargesInto(
            List<C4ChargeState> activeCharges,
            float dt,
            List<Phase2PartState> allParts,
            ProtoTitanSystem protoTitan,
            List<DamageResultItem> outResults,
            out bool coreJustUnlocked)
        {
            outResults.Clear();
            coreJustUnlocked = false;
            if (activeCharges == null || activeCharges.Count == 0 ||
                float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            bool anyDetonated = false;
            for (int i = activeCharges.Count - 1; i >= 0; i--)
            {
                var c4 = activeCharges[i];
                c4.remainingFuse -= dt;
                if (c4.remainingFuse > 0f) continue;

                activeCharges.RemoveAt(i);
                anyDetonated = true;
                bool ignoredUnlock;
                DetonateInto(c4, allParts, protoTitan, scratchDetResults, out ignoredUnlock, true);
                for (int r = 0; r < scratchDetResults.Count; r++) outResults.Add(scratchDetResults[r]);
            }

            if (anyDetonated && protoTitan != null)
                coreJustUnlocked = protoTitan.RefreshUnlockAfterBatch();
        }

        public static List<DamageResultItem> TickCharges(
            List<C4ChargeState> activeCharges,
            float dt,
            List<Phase2PartState> allParts,
            ProtoTitanSystem protoTitan)
        {
            var allResults = new List<DamageResultItem>();
            bool unlocked;
            TickChargesInto(activeCharges, dt, allParts, protoTitan, allResults, out unlocked);
            return allResults;
        }

        public static void DetonateInto(
            C4ChargeState c4,
            List<Phase2PartState> allParts,
            ProtoTitanSystem protoTitan,
            List<DamageResultItem> outResults,
            out bool coreJustUnlocked,
            bool deferTitanRefresh = false)
        {
            scratchC4Candidates.Clear();
            scratchC4Neighbors.Clear();
            Phase2PartState primary = null;
            Vec3 center = c4.fallbackPosition;

            if (c4.targetPartId > 0)
            {
                for (int i = 0; i < allParts.Count; i++)
                {
                    if (allParts[i].id == c4.targetPartId && allParts[i].hp > 0f && !allParts[i].isLocked)
                    {
                        primary = allParts[i];
                        center = primary.position;
                        scratchC4Candidates.Add(new DamageCandidate { part = primary, rawDamage = PrimaryDamage, hitWeakpoint = false, isPrimary = true });
                        break;
                    }
                }
            }

            for (int i = 0; i < allParts.Count; i++)
            {
                var p = allParts[i];
                if (p == primary || p.hp <= 0f || p.isLocked) continue;
                float dist = Vec3.Distance(center, p.position);
                if (dist <= SplashRadius) scratchC4Neighbors.Add(new KeyValuePair<float, Phase2PartState>(dist, p));
            }
            scratchC4Neighbors.Sort(delegate(KeyValuePair<float, Phase2PartState> a, KeyValuePair<float, Phase2PartState> b)
            {
                int cmp = a.Key.CompareTo(b.Key);
                return cmp != 0 ? cmp : a.Value.id.CompareTo(b.Value.id);
            });

            int splashCount = Math.Min(MaxSplashTargets, scratchC4Neighbors.Count);
            for (int i = 0; i < splashCount; i++)
            {
                float dist = scratchC4Neighbors[i].Key;
                float falloff = Math.Max(0.35f, 1f - (dist / SplashRadius) * 0.65f);
                scratchC4Candidates.Add(new DamageCandidate
                {
                    part = scratchC4Neighbors[i].Value,
                    rawDamage = SplashDamage * falloff,
                    hitWeakpoint = false,
                    isPrimary = false
                });
            }

            DamageBatchResolver.ResolveBatchInto(
                scratchC4Candidates, c4.hardnessCap, DamageType.Explosive, PrimaryDamage, protoTitan, outResults, out coreJustUnlocked, false, deferTitanRefresh);
        }
    }
}
