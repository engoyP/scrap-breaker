using System;
using System.IO;
using System.Collections.Generic;

namespace ScrapBreaker.Phase2
{
    public enum Phase2Gadget
    {
        C4 = 0,
        CryoSpray = 1,
        AcidBomb = 2,
        BlackHole = 3
    }

    public static class Phase2ShopDefs
    {
        public const int PneumaticBreakerPrice = 2400;
        public const int Drone1Price = 1500;
        public const int Drone2Price = 3000;
        public const int MaxDrones = 2;
        public const int MaxCarryPerConsumable = 2;

        // Priced per GDD §6: ~15-30% of representative tier piece yield
        public static readonly int[] GadgetPrices = { 250, 220, 240, 320 };
        public static readonly string[] GadgetLabels = { "定时 C4", "液氮脆化喷罐", "强酸腐蚀弹", "便携黑洞手雷" };
    }

    [Serializable]
    public sealed class Phase2Economy
    {
        public long wallet;
        public long startingGrant;
        public long soldRawCount;
        public long soldBaseValue;
        public long soldBonusValue;
        public long spentTotal;
        public bool ownsBreaker;
        public int ownedDrones;
        public int[] gadgetCounts = new int[4];
        public BatchInventory bag = new BatchInventory(48);
        public BatchInventory cargo = new BatchInventory(80);

        public bool BuyBreaker()
        {
            if (ownsBreaker || wallet < Phase2ShopDefs.PneumaticBreakerPrice) return false;
            wallet -= Phase2ShopDefs.PneumaticBreakerPrice;
            spentTotal += Phase2ShopDefs.PneumaticBreakerPrice;
            ownsBreaker = true;
            return true;
        }

        public bool BuyDrone(List<HaulerDroneState> drones, Vec3 hubPos, ref int nextDroneId)
        {
            if (ownedDrones >= Phase2ShopDefs.MaxDrones) return false;
            int price = ownedDrones == 0 ? Phase2ShopDefs.Drone1Price : Phase2ShopDefs.Drone2Price;
            if (wallet < price) return false;
            wallet -= price;
            spentTotal += price;
            ownedDrones++;
            if (drones != null)
            {
                drones.Add(new HaulerDroneState
                {
                    droneId = nextDroneId++,
                    phase = DronePhase.Idle,
                    position = hubPos,
                    cargo = new BatchInventory(8)
                });
            }
            return true;
        }

        public bool BuyGadget(Phase2Gadget kind)
        {
            int idx = (int)kind;
            if (idx < 0 || idx >= gadgetCounts.Length) return false;
            if (gadgetCounts[idx] >= Phase2ShopDefs.MaxCarryPerConsumable) return false;
            int price = Phase2ShopDefs.GadgetPrices[idx];
            if (wallet < price) return false;
            wallet -= price;
            spentTotal += price;
            gadgetCounts[idx]++;
            return true;
        }

        public bool ConsumeGadget(Phase2Gadget kind)
        {
            int idx = (int)kind;
            if (idx < 0 || idx >= gadgetCounts.Length || gadgetCounts[idx] <= 0) return false;
            gadgetCounts[idx]--;
            return true;
        }

        // GDD §4 & §6: Quotes settle by raw sub-batch detail; zero compression multiplier!
        // Sorting <= +15%, Refined +25% ONLY on refined sub-batches, combined cap <= 1.40x, floor per sale.
        public int SellInventory(BatchInventory stock, int sortingPercent)
        {
            if (stock == null || !stock.Valid || stock.TotalRawCount == 0) return 0;
            int sorting = Math.Min(15, Math.Max(0, sortingPercent));
            int rawMoved = stock.TotalRawCount;
            long baseVal = stock.TotalBaseValue;
            long refinedBase = stock.TotalRefinedBaseValue;
            long normalBase = baseVal - refinedBase;

            // Whole-sale floor per GDD §4/§6: normal items get up to +15%, refined items get min(40, sorting + 25)%
            int refinedPct = Math.Min(40, sorting + 25);
            long totalBonus = (normalBase * sorting + refinedBase * refinedPct) / 100L;
            long maxAllowedBonus = (baseVal * 40L) / 100L;
            if (totalBonus > maxAllowedBonus) totalBonus = maxAllowedBonus;

            soldRawCount += rawMoved;
            soldBaseValue += baseVal;
            soldBonusValue += totalBonus;
            wallet += baseVal + totalBonus;
            stock.Clear();
            return rawMoved;
        }
    }

    // Complete Phase 2 atomic snapshot schema with full conservation invariant validation.
    [Serializable]
    public sealed class Phase2SaveSnapshot
    {
        public int schemaVersion = 2;
        public int layoutVersion = 1;
        public int runSeed;
        public int nextBatchId = 100;
        public int nextPileId = 100;
        public int nextChargeId = 100;
        public int nextDroneId = 1;
        public Phase2Economy economy = new Phase2Economy();
        public List<Phase2PartState> parts = new List<Phase2PartState>();
        public List<GroundPile2> groundPiles = new List<GroundPile2>();
        public List<C4ChargeState> activeC4s = new List<C4ChargeState>();
        public List<HaulerDroneState> drones = new List<HaulerDroneState>();
        public ProtoTitanSystem protoTitan = new ProtoTitanSystem();
        public Vec3 playerPos;
        public Vec3 trikePos;
        public bool unloadLock;
        public bool victory;

        // Validates structural integrity, zero double-compression, timer ranges, global ID uniqueness,
        // template immutability, next* monotonic counters, and 100% raw item + base value conservation
        // across Sold + Bag + Cargo + Ground + Drones == Paid Parts.
        public bool Validate(List<Phase2PartState> authoredTemplate)
        {
            if (schemaVersion != 2 || layoutVersion < 1 || runSeed < 0) return false;
            if (nextBatchId <= 0 || nextPileId <= 0 || nextChargeId <= 0 || nextDroneId <= 0) return false;
            if (economy == null || parts == null || authoredTemplate == null || protoTitan == null) return false;
            if (parts.Count != authoredTemplate.Count) return false;
            if (economy.bag == null || economy.cargo == null ||
                economy.bag.capacitySlots != 48 || economy.cargo.capacitySlots != 80 ||
                !economy.bag.Valid || !economy.cargo.Valid)
                return false;
            if (economy.wallet < 0 || economy.spentTotal < 0 ||
                economy.startingGrant < 0 || economy.startingGrant > 10000 ||
                economy.soldRawCount < 0 || economy.soldBaseValue < 0 || economy.soldBonusValue < 0)
                return false;
            if (economy.soldBonusValue > (economy.soldBaseValue * 40L) / 100L) return false;
            if (economy.wallet + economy.spentTotal != economy.startingGrant + economy.soldBaseValue + economy.soldBonusValue) return false;
            if (!Vec3.IsFinite(playerPos) || !Vec3.IsFinite(trikePos) ||
                Math.Abs(playerPos.x) > 55.5f || playerPos.z < -22.5f || playerPos.z > 98.5f ||
                playerPos.y < -2.5f || playerPos.y > 25f)
                return false;
            if (economy.ownedDrones < 0 || economy.ownedDrones > Phase2ShopDefs.MaxDrones) return false;
            if (drones == null || drones.Count != economy.ownedDrones) return false;

            if (economy.gadgetCounts == null || economy.gadgetCounts.Length != 4) return false;
            for (int i = 0; i < 4; i++)
                if (economy.gadgetCounts[i] < 0 || economy.gadgetCounts[i] > Phase2ShopDefs.MaxCarryPerConsumable) return false;

            var seenBatchIds = new HashSet<int>();
            int maxBatchId = 0;
            if (!TrackInventoryBatchIds(economy.bag, seenBatchIds, ref maxBatchId)) return false;
            if (!TrackInventoryBatchIds(economy.cargo, seenBatchIds, ref maxBatchId)) return false;

            long accountedRaw = economy.soldRawCount + economy.bag.TotalRawCount + economy.cargo.TotalRawCount;
            long accountedVal = economy.soldBaseValue + economy.bag.TotalBaseValue + economy.cargo.TotalBaseValue;

            if (groundPiles == null) return false;
            var seenPileIds = new HashSet<int>();
            int maxPileId = 0;
            for (int i = 0; i < groundPiles.Count; i++)
            {
                var p = groundPiles[i];
                if (p == null || !p.Valid || !seenPileIds.Add(p.pileId)) return false;
                if (p.pileId > maxPileId) maxPileId = p.pileId;
                if (!TrackInventoryBatchIds(p.stock, seenBatchIds, ref maxBatchId)) return false;
                accountedRaw += p.stock.TotalRawCount;
                accountedVal += p.stock.TotalBaseValue;
            }

            var seenDroneIds = new HashSet<int>();
            int maxDroneId = 0;
            for (int i = 0; i < drones.Count; i++)
            {
                var d = drones[i];
                if (d == null || !d.Valid || !seenDroneIds.Add(d.droneId)) return false;
                if (d.droneId > maxDroneId) maxDroneId = d.droneId;
                if (!TrackInventoryBatchIds(d.cargo, seenBatchIds, ref maxBatchId)) return false;
                accountedRaw += d.cargo.TotalRawCount;
                accountedVal += d.cargo.TotalBaseValue;
            }

            if (nextBatchId <= maxBatchId || nextPileId <= maxPileId || nextDroneId <= maxDroneId) return false;

            var seenPartIds = new HashSet<int>();
            long paidRaw = 0;
            long paidVal = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                var t = authoredTemplate[i];
                if (p == null || t == null) return false;
                if (!seenPartIds.Add(p.id)) return false;
                if (p.id != t.id || p.parentObjectId != t.parentObjectId || p.tier != t.tier ||
                    p.maxHp != t.maxHp || p.pieces != t.pieces || p.unitPrice != t.unitPrice ||
                    p.pickupKind != t.pickupKind || p.isTitanPart != t.isTitanPart ||
                    p.isTitanCore != t.isTitanCore || p.isWood != t.isWood)
                    return false;
                if (!Vec3.IsFinite(p.position) || Vec3.Distance(p.position, t.position) > 0.01f) return false;
                if (float.IsNaN(p.hp) || float.IsInfinity(p.hp) || p.hp < 0f || p.hp > p.maxHp) return false;
                if (!Phase2PartState.IsPaidMaskConsistent(p.hp, p.maxHp, p.paidMask)) return false;
                if (p.status == null || !p.status.Valid) return false;
                if (!p.isTitanCore && p.isLocked != t.isLocked) return false;

                int paid = Phase2PartState.PaidPieces(p.paidMask, p.pieces);
                paidRaw += paid;
                paidVal += (long)paid * p.unitPrice;
            }

            if (activeC4s == null) return false;
            var seenChargeIds = new HashSet<int>();
            int maxChargeId = 0;
            for (int i = 0; i < activeC4s.Count; i++)
            {
                var c = activeC4s[i];
                if (c == null || !c.Valid || !seenChargeIds.Add(c.chargeId)) return false;
                if (c.chargeId > maxChargeId) maxChargeId = c.chargeId;
                if (c.targetPartId > 0 && !seenPartIds.Contains(c.targetPartId)) return false;
            }
            if (nextChargeId <= maxChargeId) return false;

            if (accountedRaw != paidRaw || accountedVal != paidVal) return false;

            // Verify Proto-Titan structure, core lock consistency, and victory flag
            if (protoTitan.outerPartIds == null || protoTitan.outerPartIds.Length != 3) return false;
            var seenOuter = new HashSet<int>();
            int aliveOuter = 0;
            for (int i = 0; i < protoTitan.outerPartIds.Length; i++)
            {
                int oid = protoTitan.outerPartIds[i];
                if (!seenOuter.Add(oid)) return false;
                Phase2PartState outer = null;
                for (int j = 0; j < parts.Count; j++)
                    if (parts[j].id == oid) { outer = parts[j]; break; }
                if (outer == null || !outer.isTitanPart) return false;
                if (outer.hp > 0f) aliveOuter++;
            }

            Phase2PartState core = null;
            for (int j = 0; j < parts.Count; j++)
                if (parts[j].id == protoTitan.corePartId) { core = parts[j]; break; }
            if (core == null || !core.isTitanCore) return false;

            bool shouldBeUnlocked = (aliveOuter == 0);
            if (protoTitan.coreUnlocked != shouldBeUnlocked) return false;
            if (core.isLocked == shouldBeUnlocked) return false;
            if (!shouldBeUnlocked && core.hp < core.maxHp) return false;
            bool shouldBeDestroyed = (core.hp <= 0f);
            if (protoTitan.coreDestroyed != shouldBeDestroyed) return false;
            if (victory != shouldBeDestroyed) return false;

            return true;
        }

        static bool TrackInventoryBatchIds(BatchInventory inv, HashSet<int> seen, ref int maxId)
        {
            for (int i = 0; i < inv.batches.Count; i++)
            {
                var b = inv.batches[i];
                if (!seen.Add(b.batchId)) return false;
                if (b.batchId > maxId) maxId = b.batchId;
                if (b.isCompressed)
                {
                    for (int k = 0; k < b.items.Count; k++)
                    {
                        int sid = b.items[k].batchId;
                        if (!seen.Add(sid)) return false;
                        if (sid > maxId) maxId = sid;
                    }
                }
            }
            return true;
        }
    }

    // Pure-C# atomic file storage helper (testable without UnityEngine).
    // Uses temp-file flush + atomic File.Replace; preserves known-good .bak on first commit after recovery.
    public sealed class Phase2AtomicSaveStorage
    {
        public readonly string SavePath;
        public readonly string BackupPath;
        public readonly string TempPath;
        public bool RecoveredFromBackup { get; private set; }

        public Phase2AtomicSaveStorage(string directory, string fileName = "phase2_proto.json")
        {
            if (string.IsNullOrEmpty(directory)) throw new ArgumentException("Save directory required.", "directory");
            Directory.CreateDirectory(directory);
            SavePath = Path.Combine(directory, fileName);
            BackupPath = SavePath + ".bak";
            TempPath = SavePath + ".tmp";
        }

        public void WriteAtomic(string payload)
        {
            if (payload == null) throw new ArgumentNullException("payload");
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
            try
            {
                using (var stream = new FileStream(TempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                using (var writer = new StreamWriter(stream))
                {
                    writer.Write(payload);
                    writer.Flush();
                    stream.Flush(true);
                }

                if (RecoveredFromBackup)
                {
                    // Atomically replace corrupt primary WITHOUT overwriting known-good .bak (null destinationBackupFileName).
                    if (File.Exists(SavePath))
                        File.Replace(TempPath, SavePath, null, true);
                    else
                        File.Move(TempPath, SavePath);
                    RecoveredFromBackup = false;
                }
                else if (File.Exists(SavePath))
                {
                    File.Replace(TempPath, SavePath, BackupPath, true);
                }
                else
                {
                    File.Move(TempPath, SavePath);
                }
            }
            catch
            {
                try { if (File.Exists(TempPath)) File.Delete(TempPath); } catch { }
                throw;
            }
        }

        public T LoadWithBackup<T>(Func<string, T> deserializeAndValidate, Action<string, Exception> onReadError = null) where T : class
        {
            T primary = TryRead(SavePath, deserializeAndValidate, onReadError);
            if (primary != null) { RecoveredFromBackup = false; return primary; }

            T backup = TryRead(BackupPath, deserializeAndValidate, onReadError);
            if (backup != null) { RecoveredFromBackup = true; return backup; }

            if (File.Exists(SavePath) || File.Exists(BackupPath))
                throw new InvalidDataException("Phase 2 save and backup are both corrupted. Files preserved.");
            return null;
        }

        static T TryRead<T>(string path, Func<string, T> deserializeAndValidate, Action<string, Exception> onReadError) where T : class
        {
            if (!File.Exists(path)) return null;
            try
            {
                string raw = File.ReadAllText(path);
                return deserializeAndValidate(raw);
            }
            catch (Exception ex)
            {
                if (onReadError != null) onReadError(path, ex);
                return null;
            }
        }
    }
}
