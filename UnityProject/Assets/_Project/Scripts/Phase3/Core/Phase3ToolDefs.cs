using System;
using System.Collections.Generic;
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
                price = 0, baseDps = 30f, primaryDamage = 22f, primaryInterval = 0.70f, range = 3.4f,
                secondaryDamage = 42f, secondaryCooldown = 1.6f, aoeRadius = 0f,
                continuous = false, producesCompressed = false, damageType = DamageType.Blunt,
                primaryDesc = "近战敲击", secondaryDesc = "蓄力撬动 1.9x"
            },
            new ToolSpec
            {
                index = 1, level = 2, name = "电动圆锯", modelName = "Tool_CircularSaw",
                price = 900, baseDps = 135f, primaryDamage = 135f, primaryInterval = 0.1f, range = 3.8f,
                secondaryDamage = 230f, secondaryCooldown = 1.2f, aoeRadius = 0f,
                continuous = true, producesCompressed = false, damageType = DamageType.Cut,
                primaryDesc = "持续切割 (木/薄铁+30%)", secondaryDesc = "猛推切入(耗半热)"
            },
            new ToolSpec
            {
                index = 2, level = 3, name = "气动铆钉破碎锤", modelName = "Tool_PneumaticBreaker",
                price = 4800, baseDps = 420f, primaryDamage = 250f, primaryInterval = 0.58f, range = 4.8f,
                secondaryDamage = 400f, secondaryCooldown = 1.5f, aoeRadius = 4.8f,
                continuous = false, producesCompressed = false, damageType = DamageType.Blunt,
                primaryDesc = "重击 + 4.8m 震荡波", secondaryDesc = "6.5m 震地猛击"
            },
            new ToolSpec
            {
                index = 3, level = 4, name = "工业热熔焊枪", modelName = "Tool_ThermalTorch",
                price = 19500, baseDps = 1180f, primaryDamage = 1180f, primaryInterval = 0.1f, range = 8.0f,
                secondaryDamage = 2100f, secondaryCooldown = 3.5f, aoeRadius = 4.5f,
                continuous = true, producesCompressed = false, damageType = DamageType.Cut,
                primaryDesc = "高温焰流 (5层触发热爆)", secondaryDesc = "18m 喷射熔渣火团"
            },
            new ToolSpec
            {
                index = 4, level = 5, name = "高频声波震荡器", modelName = "Tool_SonicResonator",
                price = 68000, baseDps = 3200f, primaryDamage = 2300f, primaryInterval = 0.70f, range = 13.0f,
                secondaryDamage = 4800f, secondaryCooldown = 4.0f, aoeRadius = 8.2f,
                continuous = false, producesCompressed = false, damageType = DamageType.Blunt,
                primaryDesc = "13m 扇形共振波+标记", secondaryDesc = "共振脉冲引爆全部标记"
            },
            new ToolSpec
            {
                index = 5, level = 6, name = "重型等离子切割枪", modelName = "Tool_PlasmaCutter",
                price = 235000, baseDps = 8800f, primaryDamage = 8800f, primaryInterval = 0.1f, range = 19.5f,
                secondaryDamage = 15000f, secondaryCooldown = 5.0f, aoeRadius = 6.8f,
                continuous = true, producesCompressed = false, damageType = DamageType.Cut,
                primaryDesc = "19.5m 精准高能持续激光", secondaryDesc = "横扫炙热切割线"
            },
            new ToolSpec
            {
                index = 6, level = 7, name = "引力磁力拆解炮", modelName = "Tool_MagnetCannon",
                price = 760000, baseDps = 24000f, primaryDamage = 20000f, primaryInterval = 0.82f, range = 22.0f,
                secondaryDamage = 0f, secondaryCooldown = 0.25f, aoeRadius = 10.0f,
                continuous = false, producesCompressed = false, damageType = DamageType.Blunt,
                primaryDesc = "蓄力大范围引力撕裂脉冲", secondaryDesc = "22m 旋涡强力吸尘聚拢"
            },
            new ToolSpec
            {
                index = 7, level = 8, name = "量子解构射线", modelName = "Tool_QuantumRay",
                price = 2250000, baseDps = 75000f, primaryDamage = 75000f, primaryInterval = 0.1f, range = 28.0f,
                secondaryDamage = 300000f, secondaryCooldown = 25.0f, aoeRadius = 11.0f,
                continuous = true, producesCompressed = true, damageType = DamageType.Quantum,
                primaryDesc = "28m 分子解构(产出压缩块·破核心)", secondaryDesc = "25s 轨道过载轰击"
            }
        };

        // GDD §6: Progressive backpack tiers (+16, +28, +48, +80, +128, +208)
        public static readonly int[] BagCapacities = { 12, 28, 56, 104, 184, 312, 520 };
        public static readonly long[] BagPrices = { 0, 120, 480, 1600, 4800, 14000, 38000 };

        // GDD §6: Progressive magnet radii (+2.0, +3.5, +5.5, +8.5m)
        public static readonly float[] MagnetRadii = { 2.5f, 4.5f, 8.0f, 13.5f, 22.0f };
        public static readonly long[] MagnetPrices = { 0, 180, 680, 2200, 6500 };

        // GDD §6: Progressive precision sorting (+3%, +5%, +7%, strictly <= 15%)
        public static readonly int[] SortingPercents = { 0, 3, 8, 15 };
        public static readonly long[] SortingPrices = { 0, 450, 2400, 9500 };

        // GDD §6: Up to 4 Hauler Drones (24-slot fast sweepers)
        public static readonly long[] DronePrices = { 900, 2600, 7200, 18000 };
        public const int MaxDrones = 4;
        public const int Phase3DroneCargoCapacity = 24;
        public const int MaxCarryPerConsumable = 5;

        // Read-only legacy baseline capacities for tamper-safe save migration (UpgradeLegacyCapacities)
        public static readonly int[] LegacyBagCapacities = { 12, 24, 48, 90, 160, 300, 500 };
        public const int LegacyDroneCargoCapacity = 8;

        // GDD §4: Damage gadgets use a fixed source level independent of the equipped handheld tool.
        public const int AcidGadgetSourceLevel = 3;

        // GDD §4: Act progression guidance & recommended harvest zone
        public static string GetRecommendedZoneHint(int highestToolLevel)
        {
            if (highestToolLevel <= 1) return "当前推荐: T1 轻废堆场(南) → 攒 $900 购电动圆锯";
            if (highestToolLevel == 2) return "当前推荐: T2 汽修车棚(西) → 购三轮车 $1,600 / 气动锤 $4,800";
            if (highestToolLevel == 3) return "当前推荐: T3 炼钢厂房(东·外围) → 购热熔焊枪 $19,500";
            if (highestToolLevel == 4) return "当前推荐: T3 炼钢二层(东) → 购工程机甲 $22,000 / 声波器 $68,000";
            if (highestToolLevel == 5) return "当前推荐: T4 重工船坞(西北) → 购等离子枪 $235,000";
            if (highestToolLevel == 6) return "当前推荐: T4 船坞深处 & T5 浅坑 → 购悬浮快艇 $145,000 / 磁力炮 $760,000";
            if (highestToolLevel == 7) return "当前推荐: T5 地下能源深坑(东北) & T6 泰坦外环 → 购量子射线 $2,250,000";
            return "终极目标: 中心 T6 泰坦广场 — 击破 4 组护盾并用量子射线解构终极核心！";
        }

        public static long GetNextMilestoneToolPrice(int highestToolLevel)
        {
            if (highestToolLevel >= 8) return 0;
            return Tools[highestToolLevel].price;
        }
    }

    // Pure-C# 5 playthrough duration estimator (Act 1..7 tier gates + Act 8 Titan takedown)
    // grounded in actual catalog HP/value/distances, tool DPS/AoE, bag/vehicle/drone hauling, and 390m traversal.
    public static class Phase3PlaythroughPacing
    {
        public static float EstimateHours(List<Phase3PartState> parts)
        {
            return EstimateMinutes(parts) / 60f;
        }

        public static float EstimateMinutes(List<Phase3PartState> parts)
        {
            var actMinutes = new float[8];
            return EstimateMinutes(parts, actMinutes);
        }

        public static float EstimateMinutes(List<Phase3PartState> parts, float[] actMinutesOut)
        {
            if (parts == null || parts.Count == 0) return 0f;

            var tierHp = new double[9];
            var tierRev = new double[9];
            var tierPcs = new double[9];
            var tierDistSum = new double[9];
            var tierCnt = new int[9];
            double titanPlatesHp = 0d;
            double titanCoreHp = 0d;

            const float hubX = 0f;
            const float hubZ = -96f;

            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                if (p == null) continue;
                if (p.isTitanPart) { titanPlatesHp += p.maxHp; continue; }
                if (p.isTitanCore) { titanCoreHp += p.maxHp; continue; }
                if (p.isLocked) continue;

                int lvl = p.requiredToolLevel;
                if (lvl < 1 || lvl > 8) continue;

                tierHp[lvl] += p.maxHp;
                tierRev[lvl] += (double)p.pieces * p.unitPrice;
                tierPcs[lvl] += p.pieces;
                tierCnt[lvl]++;

                float dx = p.position.x - hubX;
                float dz = p.position.z - hubZ;
                tierDistSum[lvl] += Math.Sqrt(dx * dx + dz * dz);
            }

            // Representative shop upgrades, sale bonus, organic cluster buffer, and fleet progression per Act
            long[] extraSpend =
            {
                0L,
                Phase3Catalog.BagPrices[1] + Phase3Catalog.MagnetPrices[1] + 2L * Phase2ShopDefs.GadgetPrices[0],
                VehicleCatalog.Specs[0].price + Phase3Catalog.DronePrices[0] + Phase3Catalog.BagPrices[2] +
                    Phase3Catalog.MagnetPrices[2] + Phase3Catalog.SortingPrices[1] + 4L * Phase2ShopDefs.GadgetPrices[1],
                Phase3Catalog.BagPrices[3] + VehicleCatalog.Specs[0].cargoUpgradePrices[1] + Phase3Catalog.DronePrices[1] +
                    Phase3Catalog.SortingPrices[2] + 6L * Phase2ShopDefs.GadgetPrices[0],
                VehicleCatalog.Specs[1].price + VehicleCatalog.Specs[1].cargoUpgradePrices[1] + Phase3Catalog.BagPrices[4] +
                    Phase3Catalog.MagnetPrices[3] + Phase3Catalog.DronePrices[2] + 10L * Phase2ShopDefs.GadgetPrices[2],
                Phase3Catalog.BagPrices[5] + VehicleCatalog.Specs[1].cargoUpgradePrices[2] + Phase3Catalog.MagnetPrices[4] +
                    Phase3Catalog.SortingPrices[3] + Phase3Catalog.DronePrices[3] + 12L * Phase2ShopDefs.GadgetPrices[3],
                VehicleCatalog.Specs[2].price + VehicleCatalog.Specs[2].cargoUpgradePrices[1] + Phase3Catalog.BagPrices[6] +
                    16L * Phase2ShopDefs.GadgetPrices[0],
                VehicleCatalog.Specs[2].cargoUpgradePrices[2] + 20L * Phase2ShopDefs.GadgetPrices[3]
            };

            double[] saleBonusFactor = { 1d, 1.02d, 1.05d, 1.09d, 1.13d, 1.17d, 1.20d, 1.22d };
            double[] zoneClearBuffer = { 1d, 1.20d, 1.25d, 1.30d, 1.35d, 1.40d, 1.45d, 1.50d };
            int[] bagTierAtAct = { 0, 1, 2, 3, 4, 5, 6, 6 };
            int[] vehicleAtAct = { -1, -1, 0, 0, 1, 1, 2, 2 };
            int[] vehicleTierAtAct = { 0, 0, 0, 1, 1, 2, 1, 2 };
            double[] droneHaulShare = { 0d, 0d, 0.08d, 0.14d, 0.20d, 0.26d, 0.28d, 0.30d };
            double[] maxEarlyDistCap = { 75d, 75d, 125d, 260d, 260d, 280d, 290d, 300d };

            double totalMin = 0d;
            for (int act = 1; act <= 7; act++)
            {
                double grossSpend = Phase3Catalog.Tools[act].price + extraSpend[act];
                double reqBaseRev = (grossSpend * zoneClearBuffer[act]) / saleBonusFactor[act];

                double hpPerDollar = 0d;
                double pcsPerDollar = 0d;
                double avgDist = 0d;
                double weightSum = 0d;

                if (tierRev[act] > 0d && tierCnt[act] > 0)
                {
                    hpPerDollar += 0.75d * (tierHp[act] / tierRev[act]);
                    pcsPerDollar += 0.75d * (tierPcs[act] / tierRev[act]);
                    avgDist += 0.75d * (tierDistSum[act] / tierCnt[act]);
                    weightSum += 0.75d;
                }
                if (act > 1 && tierRev[act - 1] > 0d && tierCnt[act - 1] > 0)
                {
                    hpPerDollar += 0.25d * (tierHp[act - 1] / tierRev[act - 1]);
                    pcsPerDollar += 0.25d * (tierPcs[act - 1] / tierRev[act - 1]);
                    avgDist += 0.25d * (tierDistSum[act - 1] / tierCnt[act - 1]);
                    weightSum += 0.25d;
                }

                if (weightSum > 0d)
                {
                    hpPerDollar /= weightSum;
                    pcsPerDollar /= weightSum;
                    avgDist /= weightSum;
                }
                if (avgDist > maxEarlyDistCap[act]) avgDist = maxEarlyDistCap[act];

                double hpNeed = reqBaseRev * hpPerDollar;
                double pcsNeed = reqBaseRev * pcsPerDollar;

                var tool = Phase3Catalog.Tools[act - 1];
                double uptime = 0.42d + 0.015d * (act - 1);
                double effDps = tool.baseDps * (1d + 0.07d * tool.aoeRadius) * (1d + 0.05d * (act - 1)) * uptime;
                double combatMin = effDps > 0d ? (hpNeed / effDps) / 60d : 0d;

                int carryCap = Phase3Catalog.BagCapacities[bagTierAtAct[act]];
                float travelSpeed = 6.5f;
                int vIdx = vehicleAtAct[act];
                if (vIdx >= 0)
                {
                    var vSpec = VehicleCatalog.Specs[vIdx];
                    int vCap = vSpec.cargoCapacities[vehicleTierAtAct[act]];
                    if (vSpec.supportsCompression) vCap = (vCap * 125) / 100;
                    carryCap += vCap;
                    travelSpeed = vSpec.moveSpeed * 1.12f;
                }

                double manualPieces = pcsNeed * (1d - droneHaulShare[act]);
                double trips = carryCap > 0 ? Math.Ceiling(manualPieces / carryCap) : 0d;
                double tripSeconds = (2d * avgDist / travelSpeed) + 30d + 6d * (act - 1);
                double haulMin = (trips * tripSeconds) / 60d;
                double exploreAndShopMin = 6.0d + 2.0d * (act - 1);

                double actMin = combatMin + haulMin + exploreAndShopMin;
                totalMin += actMin;
                if (actMinutesOut != null && actMinutesOut.Length >= 8)
                    actMinutesOut[act - 1] = (float)actMin;
            }

            // Act 8: T6 Titan Plaza (4 sequential shield lock groups + Core takedown with Lv.8 Quantum Ray + orbital pacing)
            var lv8 = Phase3Catalog.Tools[7];
            double titanEffDps = lv8.baseDps * 0.55d;
            double act8CombatMin = titanEffDps > 0d ? ((titanPlatesHp + titanCoreHp) / titanEffDps) / 60d : 0d;
            double act8Min = act8CombatMin + 15.0d;
            totalMin += act8Min;
            if (actMinutesOut != null && actMinutesOut.Length >= 8)
                actMinutesOut[7] = (float)act8Min;

            return (float)totalMin;
        }
    }
}
