using System;
using System.Collections.Generic;
using ScrapBreaker.Phase2;

namespace ScrapBreaker.Phase3
{
    public enum VehicleKind
    {
        DumpTrike = 0,
        CrawlerMech = 1,
        HoverSkiff = 2
    }

    public sealed class VehicleSpec
    {
        public VehicleKind kind;
        public int vehicleId;
        public string name;
        public string modelName;
        public long price;
        public int[] cargoCapacities;
        public long[] cargoUpgradePrices;
        public float moveSpeed;
        public float boostMultiplier;
        public float turnSpeed;
        public int ramHardnessLevel;   // Trike plow=2, Mech crush=3, Skiff=4
        public int maxDrillLevel;      // Mech mounted drill capped at Lv.6 per GDD §5
        public float vacuumRadius;     // Trike 6m / Mech 13m / Skiff 22m magnetic wake
        public bool supportsCompression;
        public bool isHover;
    }

    public static class VehicleCatalog
    {
        public static readonly int[][] LegacyCargoCapacities =
        {
            new[] { 80, 160, 280 },
            new[] { 240, 450, 750 },
            new[] { 400, 800, 1500 }
        };

        public static readonly VehicleSpec[] Specs =
        {
            new VehicleSpec
            {
                kind = VehicleKind.DumpTrike, vehicleId = 1,
                name = "工业三轮斗车", modelName = "Vehicle_DumpTrike",
                price = 1600,
                cargoCapacities = new[] { 90, 220, 460 },
                cargoUpgradePrices = new long[] { 0, 1400, 4800 },
                moveSpeed = 16.5f, boostMultiplier = 1.50f, turnSpeed = 105f,
                ramHardnessLevel = 2, maxDrillLevel = 0, vacuumRadius = 6.0f,
                supportsCompression = false, isHover = false
            },
            new VehicleSpec
            {
                kind = VehicleKind.CrawlerMech, vehicleId = 2,
                name = "履带重型工程机甲", modelName = "Vehicle_CrawlerMech",
                price = 22000,
                cargoCapacities = new[] { 260, 600, 1200 },
                cargoUpgradePrices = new long[] { 0, 9000, 28000 },
                moveSpeed = 13.0f, boostMultiplier = 1.45f, turnSpeed = 82f,
                ramHardnessLevel = 3, maxDrillLevel = 6, vacuumRadius = 13.0f,
                supportsCompression = true, isHover = false
            },
            new VehicleSpec
            {
                kind = VehicleKind.HoverSkiff, vehicleId = 3,
                name = "磁悬浮回收快艇", modelName = "Vehicle_HoverSkiff",
                price = 145000,
                cargoCapacities = new[] { 480, 1150, 2400 },
                cargoUpgradePrices = new long[] { 0, 36000, 105000 },
                moveSpeed = 28.0f, boostMultiplier = 1.60f, turnSpeed = 122f,
                ramHardnessLevel = 4, maxDrillLevel = 0, vacuumRadius = 22.0f,
                supportsCompression = false, isHover = true
            }
        };

        public static VehicleSpec Get(VehicleKind kind) { return Specs[(int)kind]; }
    }

    [Serializable]
    public sealed class VehicleState
    {
        public int vehicleId;        // 1=Trike, 2=Mech, 3=Skiff
        public VehicleKind kind;
        public bool owned;
        public int cargoTier;        // 0..2
        public Vec3 position;
        public float yawDegrees;
        public Vec3 garageSlotPos;
        public bool unloadLock;
        public bool recallLocked;    // Prevents vacuum/unload during atomic recall
        public BatchInventory cargo = new BatchInventory(90);

        public VehicleSpec Spec { get { return VehicleCatalog.Get(kind); } }

        public int EffectiveCargoCapacity(bool hasCargoBonus)
        {
            int baseCap = Spec.cargoCapacities[cargoTier];
            return hasCargoBonus ? (baseCap * 120) / 100 : baseCap;
        }

        public void ApplyCargoCapacityBonus(bool hasCargoBonus)
        {
            if (cargo == null) return;
            cargo.capacitySlots = EffectiveCargoCapacity(hasCargoBonus);
        }

        public bool Valid { get { return IsValid(false); } }

        public bool IsValid(bool hasCargoBonus)
        {
            var spec = Spec;
            if (vehicleId != spec.vehicleId) return false;
            if (cargoTier < 0 || cargoTier >= spec.cargoCapacities.Length) return false;
            if (!Vec3.IsFinite(position) || !Vec3.IsFinite(garageSlotPos)) return false;
            if (float.IsNaN(yawDegrees) || float.IsInfinity(yawDegrees)) return false;
            if (cargo == null || cargo.capacitySlots != EffectiveCargoCapacity(hasCargoBonus) || !cargo.Valid) return false;
            if (!owned && cargo.TotalRawCount > 0) return false;
            return true;
        }

        // GDD §5: Recall to dedicated garage slot preserving cargo, zeroing motion, never triggering sale!
        public void RecallToGarage()
        {
            recallLocked = true;
            position = garageSlotPos;
            yawDegrees = 0f;
            unloadLock = true; // Must drive out and back into unload platform manually
            recallLocked = false;
        }

        // GDD §5: One-shot Hub unload while driven by player at low speed; resets only after leaving zone.
        public int TryHubAutoUnload(
            Vec3 unloadPlatformCenter,
            float platformRadius,
            float leaveRadius,
            bool isPlayerDriving,
            float currentSpeed,
            Phase3Economy economy,
            int sortingPercent)
        {
            if (!owned || recallLocked || economy == null) return 0;
            float dist = Vec3.Distance(position, unloadPlatformCenter);
            if (dist > leaveRadius)
            {
                unloadLock = false;
                return 0;
            }
            if (!isPlayerDriving || unloadLock || dist > platformRadius || float.IsNaN(currentSpeed) || Math.Abs(currentSpeed) > 6.0f) return 0;
            if (cargo.TotalRawCount <= 0) return 0;

            int sold = economy.SellInventory(cargo, sortingPercent);
            if (sold > 0) unloadLock = true;
            return sold;
        }

        // Mech mounted drill effective level = min(highestOwnedToolLevel, 6) per GDD §5
        public int GetMountedDrillLevel(int highestOwnedToolLevel)
        {
            if (kind != VehicleKind.CrawlerMech || !owned) return 0;
            return Math.Min(highestOwnedToolLevel, Spec.maxDrillLevel);
        }

        // Vehicle-mounted compression (CrawlerMech only): follows unified one-pass non-reentrant protocol!
        public int CompressCargo(ref int nextBatchId)
        {
            if (!owned || !Spec.supportsCompression) return 0;
            return CompressionService.CompressInventory(cargo, ref nextBatchId);
        }
    }
}
