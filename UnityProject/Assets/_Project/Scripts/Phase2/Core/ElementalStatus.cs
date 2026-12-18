using System;

namespace ScrapBreaker.Phase2
{
    public enum DamageType
    {
        Blunt,
        Cut,
        Explosive,
        AcidTick,
        Quantum
    }

    [Serializable]
    public sealed class ElementalStatusState
    {
        public const float CryoDuration = 8f;
        public const float AcidDuration = 6f;
        public const float AcidTickInterval = 1f;
        public const float CryoBluntExplosiveBonus = 0.40f;
        public const float WeakpointBonus = 0.60f;
        public const float MaxCombinedMultiplier = 2.0f;
        public const int MaxCasterLevel = 8;
        public const float AcidBaseDamagePerLevel = 15f;
        public const float TimerEpsilon = 0.0001f;

        public float cryoRemaining;
        public float acidRemaining;
        public float acidNextTickDelay;
        public int acidCasterLevel;

        public bool HasCryo { get { return cryoRemaining > TimerEpsilon; } }
        public bool HasAcid { get { return acidRemaining > TimerEpsilon; } }

        // Acid tick damage scales deterministically with the fixed caster level (Lv.3 = 45/tick).
        public static float ComputeAcidTickDamage(int casterLevel)
        {
            int clamped = Math.Max(1, Math.Min(MaxCasterLevel, casterLevel));
            return AcidBaseDamagePerLevel * clamped;
        }

        public void Clear()
        {
            cryoRemaining = 0f;
            acidRemaining = 0f;
            acidNextTickDelay = 0f;
            acidCasterLevel = 0;
        }

        // Same-type refreshes duration only; Cryo and Acid coexist independently per GDD §6.
        public void ApplyCryo(float duration = CryoDuration)
        {
            if (float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0f) return;
            float clamped = Math.Min(CryoDuration, duration);
            cryoRemaining = Math.Max(cryoRemaining, clamped);
        }

        public void ApplyAcid(int casterLevel, float duration = AcidDuration)
        {
            if (casterLevel < 1 || casterLevel > MaxCasterLevel) return;
            if (float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0f) return;
            float clamped = Math.Min(AcidDuration, duration);
            bool wasActive = acidRemaining > TimerEpsilon;
            acidRemaining = Math.Max(acidRemaining, clamped);
            if (!wasActive)
            {
                // Fixed caster level recorded on initial application per GDD §6
                acidCasterLevel = casterLevel;
                acidNextTickDelay = AcidTickInterval;
            }
        }

        // Acid reduces normal target hardness by at most 1 level; locked / Titan targets stay immune.
        public int EffectiveHardness(int baseHardness, bool immuneToBypass)
        {
            if (!immuneToBypass && acidRemaining > 0f) return Math.Max(1, baseHardness - 1);
            return baseHardness;
        }

        // Applied ONLY after hardness check passes; combined Weakpoint + Status multiplier capped at 2.0x.
        public float ComputeMultiplier(DamageType type, bool hitWeakpoint)
        {
            float bonus = 0f;
            if (hitWeakpoint) bonus += WeakpointBonus;
            if (cryoRemaining > 0f && (type == DamageType.Blunt || type == DamageType.Explosive))
                bonus += CryoBluntExplosiveBonus;
            return Math.Min(MaxCombinedMultiplier, 1f + bonus);
        }

        // Advances timers deterministically while preserving relative acidNextTickDelay across save/load.
        public int Tick(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f) return 0;
            if (cryoRemaining > 0f)
            {
                cryoRemaining = Math.Max(0f, cryoRemaining - dt);
                if (cryoRemaining <= TimerEpsilon) cryoRemaining = 0f;
            }

            int ticks = 0;
            if (acidRemaining > 0f)
            {
                float activeDt = Math.Min(dt, acidRemaining);
                acidRemaining = Math.Max(0f, acidRemaining - dt);
                acidNextTickDelay -= activeDt;
                while (acidNextTickDelay <= 0.00001f)
                {
                    ticks++;
                    acidNextTickDelay += AcidTickInterval;
                }
                if (acidRemaining <= TimerEpsilon)
                {
                    acidRemaining = 0f;
                    acidNextTickDelay = 0f;
                    acidCasterLevel = 0;
                }
            }
            return ticks;
        }

        public bool Valid
        {
            get
            {
                if (float.IsNaN(cryoRemaining) || float.IsInfinity(cryoRemaining) || cryoRemaining < 0f || cryoRemaining > CryoDuration + 0.01f)
                    return false;
                if (float.IsNaN(acidRemaining) || float.IsInfinity(acidRemaining) || acidRemaining < 0f || acidRemaining > AcidDuration + 0.01f)
                    return false;
                if (float.IsNaN(acidNextTickDelay) || float.IsInfinity(acidNextTickDelay) || acidNextTickDelay < 0f || acidNextTickDelay > AcidTickInterval + 0.01f)
                    return false;
                if (acidRemaining > TimerEpsilon)
                {
                    if (acidCasterLevel < 1 || acidCasterLevel > MaxCasterLevel) return false;
                    if (acidNextTickDelay <= TimerEpsilon) return false;
                }
                else
                {
                    if (acidCasterLevel != 0 || acidNextTickDelay > TimerEpsilon) return false;
                }
                return true;
            }
        }
    }
}
