using System;
using System.Collections.Generic;

namespace ScrapBreaker.Phase2
{
    // GDD §6: One-pass non-reentrant compression protocol.
    // Encapsulates ONLY uncompressed batches into indivisible packages of <= 30 raw items,
    // slot cost = ceil(rawCount / 2), zero price multiplier, preserving exact raw sub-batches.
    public static class CompressionService
    {
        public static int CompressInventory(BatchInventory inv, ref int nextBatchId)
        {
            if (inv == null || !inv.Valid) return 0;

            var keptCompressed = new List<ScrapBatch>();
            var looseSubs = new List<ScrapSubBatch>();

            for (int i = 0; i < inv.batches.Count; i++)
            {
                var b = inv.batches[i];
                if (b.isCompressed) keptCompressed.Add(b);
                else
                {
                    for (int k = 0; k < b.items.Count; k++) looseSubs.Add(b.items[k].Clone());
                }
            }

            if (looseSubs.Count == 0) return 0; // Strictly non-reentrant: nothing uncompressed to pack

            var created = PackSubBatches(looseSubs, ref nextBatchId);
            inv.batches.Clear();
            for (int i = 0; i < keptCompressed.Count; i++) inv.batches.Add(keptCompressed[i]);
            for (int i = 0; i < created.Count; i++) inv.batches.Add(created[i]);
            return created.Count;
        }

        // Black Hole Grenade: pulls loose uncompressed scrap within radius into compressed orb pile(s) at center.
        // Leaves already-compressed packages untouched (non-reentrant). Conserves 100% raw items and value.
        public static int CollapseLoosePiles(
            List<GroundPile2> piles,
            Vec3 center,
            float radius,
            ref int nextBatchId,
            ref int nextPileId)
        {
            if (piles == null || !Vec3.IsFinite(center) ||
                float.IsNaN(radius) || float.IsInfinity(radius) || radius <= 0f)
                return 0;
            float sqrR = radius * radius;
            var looseSubs = new List<ScrapSubBatch>();

            for (int i = piles.Count - 1; i >= 0; i--)
            {
                var pile = piles[i];
                if (pile == null || !pile.Valid) continue;
                if (Vec3.SqrDistance(pile.position, center) > sqrR) continue;

                for (int bIdx = pile.stock.batches.Count - 1; bIdx >= 0; bIdx--)
                {
                    var b = pile.stock.batches[bIdx];
                    if (b.isCompressed) continue; // Non-reentrant: never re-compress an orb
                    for (int s = 0; s < b.items.Count; s++) looseSubs.Add(b.items[s].Clone());
                    pile.stock.batches.RemoveAt(bIdx);
                }
                if (pile.stock.TotalRawCount == 0) piles.RemoveAt(i);
            }

            if (looseSubs.Count == 0) return 0;

            var packages = PackSubBatches(looseSubs, ref nextBatchId);
            for (int i = 0; i < packages.Count; i++)
            {
                Vec3 orbPos = center;
                if (packages.Count > 1)
                {
                    double ang = (Math.PI * 2.0 * i) / packages.Count;
                    orbPos = new Vec3(
                        center.x + (float)Math.Cos(ang) * 0.55f,
                        center.y,
                        center.z + (float)Math.Sin(ang) * 0.55f);
                }
                var orbPile = new GroundPile2
                {
                    pileId = nextPileId++,
                    visualKind = 3, // Pickup_CompressedOrb
                    position = orbPos,
                    stock = new BatchInventory(ScrapBatch.MaxCompressedRaw)
                };
                orbPile.stock.batches.Add(packages[i]);
                piles.Add(orbPile);
            }
            return packages.Count;
        }

        static List<ScrapBatch> PackSubBatches(List<ScrapSubBatch> looseSubs, ref int nextBatchId)
        {
            var result = new List<ScrapBatch>();
            ScrapBatch current = null;
            int currentRaw = 0;

            for (int i = 0; i < looseSubs.Count; i++)
            {
                var sub = looseSubs[i];
                int remaining = sub.rawCount;
                while (remaining > 0)
                {
                    if (current == null || currentRaw >= ScrapBatch.MaxCompressedRaw)
                    {
                        current = new ScrapBatch { batchId = nextBatchId++, isCompressed = true };
                        result.Add(current);
                        currentRaw = 0;
                    }
                    int take = Math.Min(remaining, ScrapBatch.MaxCompressedRaw - currentRaw);
                    // Strictly monotonic IDs for packed sub-batches prevent any cross-batch ID collision
                    current.items.Add(new ScrapSubBatch(
                        nextBatchId++,
                        take,
                        sub.unitBasePrice,
                        sub.isRefined));
                    currentRaw += take;
                    remaining -= take;
                }
            }
            return result;
        }
    }
}
