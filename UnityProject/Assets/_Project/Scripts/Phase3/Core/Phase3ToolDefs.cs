using System;
using ScrapBreaker.Phase2;

namespace ScrapBreaker.Phase3
{
    public enum DamageSourceKind
    {
        ToolNormal = 0,
        QuantumHandheld = 1,
        OrbitalStrike = 2,
        GadgetExplosive = 3,
        GadgetAcid = 4,
        VehicleAttachment = 5
    }

    public sealed class ToolSpec
    {
        public int index;          // 0..7
        public int level;          // 1..8
        public string name;
        public string modelName;
        public long price;
        public float baseDps;
        public float primaryDamage;
        public float primaryInterval;
        public float range;
        public float secondaryDamage;
        public float secondaryCooldown;
        public float aoeRadius;
        public bool continuous;
        public bool producesCompressed;
        public DamageType damageType;
        public string primaryDesc;
        public string secondaryDesc;
    }

    public static class Phase3Catalog
    {
        // GDD §4: 8 Distinct Demolition Tools (Lv.1 .. Lv.8)
        public static readonly ToolSpec[] Tools =
        {
            new ToolSpec
            {
                index = 0, level = 1, name = "生锈手锤/撬棍", modelName = "Tool_Hammer",
                price = 0, baseDps = 25f, primaryDamage = 20f, primaryInterval = 0.72f, range = 3.2f,
                secondaryDamage = 36f, secondaryCooldown = 1.6f, aoeRadius = 0f,
                continuous = false, producesCompressed = false, damageType = DamageType.Blunt,
                primaryDesc = "近战敲击", secondaryDesc = "蓄力撬动 1.8x"
            },
            new ToolSpec
            {
                index = 1, level = 2, name = "电动圆锯", modelName = "Tool_CircularSaw",
                price = 1200, baseDps = 110f, primaryDamage = 110f, primaryInterval = 0.1f, range = 3.5f,
                secondaryDamage = 180f, secondaryCooldown = 1.2f, aoeRadius = 0f,
                continuous = true, producesCompressed = false, damageType = DamageType.Cut,
                primaryDesc = "持续切割 (木/薄铁+30%)", secondaryDesc = "猛推切入(耗半热)"
            },
            new ToolSpec
            {
                index = 2, level = 3, name = "气动铆钉破碎锤", modelName = "Tool_PneumaticBreaker",
                price = 6500, baseDps = 340f, primaryDamage = 210f, primaryInterval = 0.58f, range = 4.2f,
                secondaryDamage = 260f, secondaryCooldown = 1.5f, aoeRadius = 3.8f,
                continuous = false, producesCompressed = false, damageType = DamageType.Blunt,
                primaryDesc = "重击 + 3.8m 震荡波", secondaryDesc = "5.5m 震地猛击"
            },
            new ToolSpec
            {
                index = 3, level = 4, name = "工业热熔焊枪", modelName = "Tool_ThermalTorch",
                price = 24000, baseDps = 920f, primaryDamage = 920f, primaryInterval = 0.1f, range = 6.5f,
                secondaryDamage = 1400f, secondaryCooldown = 3.5f, aoeRadius = 3.5f,
                continuous = true, producesCompressed = false, damageType = DamageType.Cut,
                primaryDesc = "高温焰流 (5层触发热爆)", secondaryDesc = "16m 喷射熔渣火团"
            },
            new ToolSpec
            {
                index = 4, level = 5, name = "高频声波震荡器", modelName = "Tool_SonicResonator",
                price = 78000, baseDps = 2400f, primaryDamage = 1800f, primaryInterval = 0.70f, range = 10.5f,
                secondaryDamage = 3200f, secondaryCooldown = 4.0f, aoeRadius = 6.5f,
                continuous = false, producesCompressed = false, damageType = DamageType.Blunt,
                primaryDesc = "10m 扇形共振波+标记", secondaryDesc = "共振脉冲引爆全部标记"
            },
            new ToolSpec
            {
                index = 5, level = 6, name = "重型等离子切割枪", modelName = "Tool_PlasmaCutter",
                price = 260000, baseDps = 6200f, primaryDamage = 6200f, primaryInterval = 0.1f, range = 16.5f,
                secondaryDamage = 9500f, secondaryCooldown = 5.0f, aoeRadius = 5.0f,
                continuous = true, producesCompressed = false, damageType = DamageType.Cut,
                primaryDesc = "16m 精准高能持续激光", secondaryDesc = "横扫炙热切割线"
            },
            new ToolSpec
            {
                index = 6, level = 7, name = "引力磁力拆解炮", modelName = "Tool_MagnetCannon",
                price = 820000, baseDps = 16500f, primaryDamage = 14000f, primaryInterval = 0.82f, range = 16.0f,
                secondaryDamage = 0f, secondaryCooldown = 0.25f, aoeRadius = 7.5f,
                continuous = false, producesCompressed = false, damageType = DamageType.Blunt,
                primaryDesc = "蓄力大范围引力撕裂脉冲", secondaryDesc = "18m 旋涡强力吸尘聚拢"
            },
            new ToolSpec
            {
                index = 7, level = 8, name = "量子解构射线", modelName = "Tool_QuantumRay",
                price = 2400000, baseDps = 45000f, primaryDamage = 45000f, primaryInterval = 0.1f, range = 22.0f,
                secondaryDamage = 190000f, secondaryCooldown = 25.0f, aoeRadius = 7.5f,
                continuous = true, producesCompressed = true, damageType = DamageType.Quantum,
                primaryDesc = "22m 分子解构(产出压缩块·破核心)", secondaryDesc = "25s 轨道过载轰击"
            }
        };

        // GDD §6: Backpack tiers 12 -> 24 -> 48 -> 90 -> 160 -> 300 -> 500 (scaled to ultra-dense 3,200-part economy)
        public static readonly int[] BagCapacities = { 12, 24, 48, 90, 160, 300, 500 };
        public static readonly long[] BagPrices = { 0, 180, 950, 3600, 12000, 42000, 125000 };

        // GDD §6: Magnet radii 0 -> 3 -> 6 -> 10 -> 14m (walking pickup base 2.2m + magnet)
        public static readonly float[] MagnetRadii = { 2.4f, 4.2f, 6.5f, 10.0f, 14.0f };
        public static readonly long[] MagnetPrices = { 0, 320, 1500, 5800, 22000 };

        // GDD §6: Precision sorting 0 -> 5 -> 10 -> 15% (strictly <= 15%)
        public static readonly int[] SortingPercents = { 0, 5, 10, 15 };
        public static readonly long[] SortingPrices = { 0, 900, 7500, 55000 };

        // GDD §6: Up to 4 Hauler Drones
        public static readonly long[] DronePrices = { 3800, 8500, 24000, 68000 };
        public const int MaxDrones = 4;

        // GDD §4: Damage gadgets use a fixed source level independent of the equipped handheld tool.
        public const int AcidGadgetSourceLevel = 3;

        // GDD §4: Act progression guidance & recommended harvest zone
        public static string GetRecommendedZoneHint(int highestToolLevel)
        {
            if (highestToolLevel <= 1) return "当前推荐: T1 轻废堆场(南) → 攒 $1,200 购电动圆锯";
            if (highestToolLevel == 2) return "当前推荐: T2 汽修车棚(西) → 购三轮车 $3,200 / 气动锤 $6,500";
            if (highestToolLevel == 3) return "当前推荐: T3 炼钢厂房(东·外围) → 购热熔焊枪 $24,000";
            if (highestToolLevel == 4) return "当前推荐: T3 炼钢二层(东) → 购工程机甲 $45,000 / 声波器 $78,000";
            if (highestToolLevel == 5) return "当前推荐: T4 重工船坞(西北) → 购等离子枪 $260,000";
            if (highestToolLevel == 6) return "当前推荐: T4 船坞深处 & T5 浅坑 → 购悬浮快艇 $320,000 / 磁力炮 $820,000";
            if (highestToolLevel == 7) return "当前推荐: T5 地下能源深坑(东北) & T6 泰坦外环 → 购量子射线 $2,400,000";
            return "终极目标: 中心 T6 泰坦广场 — 击破 4 组护盾并用量子射线解构终极核心！";
        }

        public static long GetNextMilestoneToolPrice(int highestToolLevel)
        {
            if (highestToolLevel >= 8) return 0;
            return Tools[highestToolLevel].price;
        }
    }
}
