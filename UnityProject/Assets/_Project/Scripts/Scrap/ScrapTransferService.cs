using System;

namespace ScrapBreaker
{
    public static class ScrapTransferService
    {
        // Phase 1 scrap has a single resale rate. Split the remainder deterministically.
        public static int TryTransferScrap(InventorySystem source, InventorySystem target)
        {
            if (source == target || !source.Valid || !target.Valid) return 0;
            int moved = Math.Min(source.count, target.capacity - target.count);
            if (moved <= 0) return 0;
            int value = (int)((long)source.baseValue * moved / source.count);
            source.count -= moved;
            source.baseValue -= value;
            target.count += moved;
            target.baseValue += value;
            return moved;
        }
    }
}
