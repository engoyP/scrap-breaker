using System;
using System.Collections.Generic;

namespace ScrapBreaker
{
    public enum Perk { Power, Reach, Sorting, Cooling, Speed, Cargo }
    [Serializable]
    public sealed class PerkDraftSystem
    {
        public int seed, triggered, chosen;
        public int[] ranks = new int[6];
        public int[] pending = Array.Empty<int>();
        public int SortingPercent => Math.Min(15, Rank(Perk.Sorting) * 5);
        public int Rank(Perk perk) => ranks[(int)perk];

        public void Refresh(EconomyManager economy, int cleared, int total)
        {
            if (economy.sold == 0) return;
            triggered = 1 + (cleared * 3 >= total ? 1 : 0) + (cleared * 3 >= total * 2 ? 1 : 0);
            if (chosen >= triggered || pending.Length != 0) return;
            var options = new List<int> {0, 1, 2, 4};
            if (economy.Owns(Upgrade.Saw)) options.Add(3);
            if (economy.Owns(Upgrade.Trike)) options.Add(5);
            pending = new int[3];
            for (int i = 0; i < pending.Length; i++)
            {
                int k = RunSeed.Index(seed, chosen, i, options.Count);
                pending[i] = options[k];
                options.RemoveAt(k);
            }
        }

        public void Choose(int index, EconomyManager economy)
        {
            if (index < 0 || index >= pending.Length) return;
            ranks[pending[index]]++;
            chosen++;
            pending = Array.Empty<int>();
            economy.cargo.capacity = 80 + 16 * Rank(Perk.Cargo);
        }
    }
}
