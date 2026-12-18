using System;
using System.Collections.Generic;

namespace ScrapBreaker.Phase2
{
    // Lv.3 Pneumatic Rivet Breaker: primary strike + 3.5m shockwave AOE; secondary Ground Slam.
    public static class PneumaticBreakerLogic
    {
        public const int ToolLevel = 3;
        public const float PrimaryDamage = 190f;
        public const float PrimaryShockDamage = 75f;
        public const float ShockRadius = 3.5f;
        public const float SlamDamage = 140f;
        public const float SlamRadius = 5.5f;

        static readonly List<DamageCandidate> scratchCandidates = new List<DamageCandidate>();

        public static void StrikeInto(
            Phase2PartState directTarget,
            Vec3 impactPoint,
            bool hitWeakpoint,
            List<Phase2PartState> allParts,
            ProtoTitanSystem protoTitan,
            List<DamageResultItem> outResults,
            out bool coreJustUnlocked,
            float powerMultiplier = 1f)
        {
            scratchCandidates.Clear();
            if (directTarget != null && !directTarget.isLocked && directTarget.hp > 0f)
            {
                scratchCandidates.Add(new DamageCandidate
                {
                    part = directTarget,
                    rawDamage = PrimaryDamage * powerMultiplier,
                    hitWeakpoint = hitWeakpoint,
                    isPrimary = true
                });
            }

            for (int i = 0; i < allParts.Count; i++)
            {
                var p = allParts[i];
                if (p == directTarget || p.hp <= 0f || p.isLocked) continue;
                float dist = Vec3.Distance(impactPoint, p.position);
                if (dist <= ShockRadius)
                {
                    float falloff = Math.Max(0.4f, 1f - (dist / ShockRadius) * 0.6f);
                    scratchCandidates.Add(new DamageCandidate
                    {
                        part = p,
                        rawDamage = PrimaryShockDamage * falloff * powerMultiplier,
                        hitWeakpoint = false,
                        isPrimary = false
                    });
                }
            }

            DamageBatchResolver.ResolveBatchInto(
                scratchCandidates, ToolLevel, DamageType.Blunt, PrimaryDamage * powerMultiplier, protoTitan, outResults, out coreJustUnlocked, false);
        }

        public static List<DamageResultItem> Strike(
            Phase2PartState directTarget,
            Vec3 impactPoint,
            bool hitWeakpoint,
            List<Phase2PartState> allParts,
            ProtoTitanSystem protoTitan,
            float powerMultiplier = 1f)
        {
            var results = new List<DamageResultItem>();
            bool unlocked;
            StrikeInto(directTarget, impactPoint, hitWeakpoint, allParts, protoTitan, results, out unlocked, powerMultiplier);
            return results;
        }

        public static void GroundSlamInto(
            Vec3 origin,
            List<Phase2PartState> allParts,
            ProtoTitanSystem protoTitan,
            List<DamageResultItem> outResults,
            out bool coreJustUnlocked,
            float powerMultiplier = 1f)
        {
            scratchCandidates.Clear();
            for (int i = 0; i < allParts.Count; i++)
            {
                var p = allParts[i];
                if (p.hp <= 0f || p.isLocked) continue;
                float dist = Vec3.Distance(origin, p.position);
                if (dist <= SlamRadius)
                {
                    float falloff = Math.Max(0.45f, 1f - (dist / SlamRadius) * 0.55f);
                    scratchCandidates.Add(new DamageCandidate
                    {
                        part = p,
                        rawDamage = SlamDamage * falloff * powerMultiplier,
                        hitWeakpoint = false,
                        isPrimary = false
                    });
                }
            }
            DamageBatchResolver.ResolveBatchInto(
                scratchCandidates, ToolLevel, DamageType.Blunt, SlamDamage * powerMultiplier, protoTitan, outResults, out coreJustUnlocked, false);
        }

        public static List<DamageResultItem> GroundSlam(
            Vec3 origin,
            List<Phase2PartState> allParts,
            ProtoTitanSystem protoTitan,
            float powerMultiplier = 1f)
        {
            var results = new List<DamageResultItem>();
            bool unlocked;
            GroundSlamInto(origin, allParts, protoTitan, results, out unlocked, powerMultiplier);
            return results;
        }
    }

    // 3-Part + Core Prototype Titan Reactor (GDD v4 §9 Stage 2).
    // All 3 outer cooling plates must be destroyed before Core unlocks; unlock commits ONLY post-batch!
    [Serializable]
    public sealed class ProtoTitanSystem
    {
        public int[] outerPartIds = new int[3];
        public int corePartId;
        public bool coreUnlocked;
        public bool coreDestroyed;

        [NonSerialized]
        List<Phase2PartState> boundParts;

        public void Bind(List<Phase2PartState> parts)
        {
            boundParts = parts;
            SyncLocksFromPartHp();
        }

        public int RemainingOuterPlates
        {
            get
            {
                if (boundParts == null) return 0;
                int left = 0;
                for (int i = 0; i < outerPartIds.Length; i++)
                {
                    var p = FindPart(outerPartIds[i]);
                    if (p != null && p.hp > 0f) left++;
                }
                return left;
            }
        }

        // Called on load/restore to reconstruct exact lock/unlock state from part HPs without triggering events.
        public void SyncLocksFromPartHp()
        {
            if (boundParts == null) return;
            int aliveOuter = 0;
            for (int i = 0; i < outerPartIds.Length; i++)
            {
                var p = FindPart(outerPartIds[i]);
                if (p != null)
                {
                    p.isLocked = false;
                    p.isTitanPart = true;
                    if (p.hp > 0f) aliveOuter++;
                }
            }
            var core = FindPart(corePartId);
            if (core != null)
            {
                core.isTitanCore = true;
                coreUnlocked = (aliveOuter == 0);
                core.isLocked = !coreUnlocked;
                coreDestroyed = (core.hp <= 0f);
            }
        }

        // Invoked strictly AFTER a damage batch finishes so destroying the last outer plate
        // never leaks AOE damage into the Core on the same tick.
        public bool RefreshUnlockAfterBatch()
        {
            if (boundParts == null) return false;
            bool wasUnlocked = coreUnlocked;
            SyncLocksFromPartHp();
            return !wasUnlocked && coreUnlocked;
        }

        Phase2PartState FindPart(int id)
        {
            for (int i = 0; i < boundParts.Count; i++)
                if (boundParts[i].id == id) return boundParts[i];
            return null;
        }
    }
}
