using System;
using System.Collections.Generic;

namespace ScrapBreaker.Phase2
{
    [Serializable]
    public struct Vec3
    {
        public float x, y, z;
        public Vec3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static float SqrDistance(Vec3 a, Vec3 b)
        {
            float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
            return dx * dx + dy * dy + dz * dz;
        }
        public static float Distance(Vec3 a, Vec3 b) { return (float)Math.Sqrt(SqrDistance(a, b)); }
        public static bool IsFinite(Vec3 v)
        {
            return !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
                !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
                !float.IsNaN(v.z) && !float.IsInfinity(v.z);
        }
    }

    [Serializable]
    public sealed class ScrapSubBatch
    {
        public int batchId;
        public int rawCount;
        public int unitBasePrice;
        public bool isRefined;

        public ScrapSubBatch() { }
        public ScrapSubBatch(int batchId, int rawCount, int unitBasePrice, bool isRefined)
        {
            this.batchId = batchId;
            this.rawCount = rawCount;
            this.unitBasePrice = unitBasePrice;
            this.isRefined = isRefined;
        }

        public long BaseValue { get { return (long)rawCount * unitBasePrice; } }
        public bool Valid { get { return batchId > 0 && rawCount > 0 && unitBasePrice > 0 && unitBasePrice <= 10000; } }

        public ScrapSubBatch Clone()
        {
            return new ScrapSubBatch(batchId, rawCount, unitBasePrice, isRefined);
        }
    }

    [Serializable]
    public sealed class ScrapBatch
    {
        public const int MaxCompressedRaw = 30;

        public int batchId;
        public bool isCompressed;
        public List<ScrapSubBatch> items = new List<ScrapSubBatch>();

        public int RawCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < items.Count; i++) total += items[i].rawCount;
                return total;
            }
        }

        public long BaseValue
        {
            get
            {
                long total = 0;
                for (int i = 0; i < items.Count; i++) total += items[i].BaseValue;
                return total;
            }
        }

        public long RefinedBaseValue
        {
            get
            {
                long total = 0;
                for (int i = 0; i < items.Count; i++)
                    if (items[i].isRefined) total += items[i].BaseValue;
                return total;
            }
        }

        // Uncompressed: 1 slot per raw item. Compressed: ceil(rawCount / 2) slots, indivisible.
        public int SlotCost
        {
            get
            {
                int raw = RawCount;
                if (raw <= 0) return 0;
                return isCompressed ? (raw + 1) / 2 : raw;
            }
        }

        public bool Valid
        {
            get
            {
                if (batchId <= 0 || items == null || items.Count == 0) return false;
                if (!isCompressed && items.Count != 1) return false;
                int raw = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] == null || !items[i].Valid) return false;
                    for (int j = 0; j < i; j++)
                        if (items[j].batchId == items[i].batchId) return false;
                    raw += items[i].rawCount;
                }
                if (raw <= 0) return false;
                if (isCompressed && raw > MaxCompressedRaw) return false;
                return true;
            }
        }

        public static ScrapBatch CreateLoose(int batchId, int rawCount, int unitBasePrice, bool isRefined)
        {
            if (batchId <= 0) throw new ArgumentOutOfRangeException("batchId", "batchId must be > 0.");
            if (rawCount <= 0) throw new ArgumentOutOfRangeException("rawCount", "rawCount must be > 0.");
            if (unitBasePrice <= 0 || unitBasePrice > 10000)
                throw new ArgumentOutOfRangeException("unitBasePrice", "unitBasePrice must be in [1, 10000].");
            var b = new ScrapBatch { batchId = batchId, isCompressed = false };
            b.items.Add(new ScrapSubBatch(batchId, rawCount, unitBasePrice, isRefined));
            return b;
        }

        public ScrapBatch Clone()
        {
            var copy = new ScrapBatch { batchId = batchId, isCompressed = isCompressed };
            for (int i = 0; i < items.Count; i++) copy.items.Add(items[i].Clone());
            return copy;
        }
    }

    [Serializable]
    public sealed class BatchInventory
    {
        public int capacitySlots;
        public List<ScrapBatch> batches = new List<ScrapBatch>();

        public BatchInventory() { }
        public BatchInventory(int capacitySlots) { this.capacitySlots = capacitySlots; }

        public int UsedSlots
        {
            get
            {
                int total = 0;
                for (int i = 0; i < batches.Count; i++) total += batches[i].SlotCost;
                return total;
            }
        }

        public int FreeSlots { get { return Math.Max(0, capacitySlots - UsedSlots); } }

        public int TotalRawCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < batches.Count; i++) total += batches[i].RawCount;
                return total;
            }
        }

        public long TotalBaseValue
        {
            get
            {
                long total = 0;
                for (int i = 0; i < batches.Count; i++) total += batches[i].BaseValue;
                return total;
            }
        }

        public long TotalRefinedBaseValue
        {
            get
            {
                long total = 0;
                for (int i = 0; i < batches.Count; i++) total += batches[i].RefinedBaseValue;
                return total;
            }
        }

        public bool Valid
        {
            get
            {
                if (capacitySlots <= 0 || batches == null) return false;
                int used = 0;
                for (int i = 0; i < batches.Count; i++)
                {
                    if (batches[i] == null || !batches[i].Valid) return false;
                    for (int j = 0; j < i; j++)
                        if (batches[j].batchId == batches[i].batchId) return false;
                    used += batches[i].SlotCost;
                }
                return used <= capacitySlots;
            }
        }

        public void Clear() { batches.Clear(); }
    }

    [Serializable]
    public sealed class GroundPile2
    {
        public int pileId;
        public int visualKind; // 0=MetalChunk, 1=CircuitCore, 2=RareGold, 3=CompressedOrb
        public Vec3 position;
        public BatchInventory stock = new BatchInventory(1024);

        public bool Valid
        {
            get
            {
                return pileId > 0 && visualKind >= 0 && visualKind <= 3 &&
                    Vec3.IsFinite(position) && stock != null && stock.Valid && stock.TotalRawCount > 0;
            }
        }
    }

    public static class BatchTransferService
    {
        // Single-step main-thread atomic transfer.
        // Compressed packages are indivisible: skipped if target lacks full slot/raw capacity.
        // Uncompressed batches split deterministically by FIFO order with zero value rounding error.
        public static int TryTransfer(BatchInventory source, BatchInventory target, ref int nextBatchId, int maxRawItems = int.MaxValue)
        {
            if (source == null || target == null || source == target) return 0;
            if (!source.Valid || !target.Valid || maxRawItems <= 0) return 0;

            int movedRawTotal = 0;
            int i = 0;
            while (i < source.batches.Count && target.FreeSlots > 0 && movedRawTotal < maxRawItems)
            {
                var batch = source.batches[i];
                int rawQuotaLeft = maxRawItems - movedRawTotal;

                if (batch.isCompressed)
                {
                    int slotNeed = batch.SlotCost;
                    int rawNeed = batch.RawCount;
                    if (slotNeed <= target.FreeSlots && rawNeed <= rawQuotaLeft)
                    {
                        source.batches.RemoveAt(i);
                        target.batches.Add(batch);
                        movedRawTotal += rawNeed;
                        continue;
                    }
                    // Indivisible compressed package does not fit; skip per GDD §6.
                    i++;
                    continue;
                }

                // Uncompressed homogeneous batch
                var sub = batch.items[0];
                int take = Math.Min(sub.rawCount, Math.Min(target.FreeSlots, rawQuotaLeft));
                if (take <= 0) { i++; continue; }

                if (take == sub.rawCount)
                {
                    source.batches.RemoveAt(i);
                    target.batches.Add(batch);
                }
                else
                {
                    sub.rawCount -= take;
                    int splitId = nextBatchId++;
                    target.batches.Add(ScrapBatch.CreateLoose(splitId, take, sub.unitBasePrice, sub.isRefined));
                    i++;
                }
                movedRawTotal += take;
            }
            return movedRawTotal;
        }
    }
}
