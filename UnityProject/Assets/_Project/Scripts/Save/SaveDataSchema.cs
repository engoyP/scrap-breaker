using UnityEngine;

namespace ScrapBreaker
{
    [System.Serializable]
    public sealed class SaveDataSchema
    {
        public int version;
        public EconomyManager economy;
        public PerkDraftSystem perks;
        public PartState[] parts;
        public PileState[] piles;
        public Vector3 playerPosition, trikePosition;
        public float heading, trikeHeading, heat;
        public int tool;
        public bool overheated, unloadLock, driving, victory;

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool OnMap(Vector3 point) => System.Math.Abs(point.x) <= 40 && point.z >= -15 &&
            point.z <= 75 && point.y >= -1 && point.y < 10;

        public bool Valid(ScrapPart[] layout)
        {
            if (version != 1 || parts == null || parts.Length != layout.Length || piles == null ||
                economy == null || perks == null || perks.ranks == null || perks.ranks.Length != 6 ||
                perks.pending == null || !OnMap(playerPosition) || !OnMap(trikePosition) ||
                !Finite(heading) || !Finite(trikeHeading) || !Finite(heat) || heat < 0 || heat > 1 ||
                tool < 0 || tool > 1 || (tool == 1 && !economy.Owns(Upgrade.Saw))) return false;
            var e = economy;
            if ((e.Owns(Upgrade.Trike) || e.Owns(Upgrade.Bag48) || heat > 0 || overheated ||
                perks.Rank(Perk.Cooling) > 0) && !e.Owns(Upgrade.Saw)) return false;
            if ((overheated && heat <= .15f) || (!overheated && heat >= 1) ||
                (!e.Owns(Upgrade.Trike) && perks.Rank(Perk.Cargo) > 0)) return false;
            if (e.Owns(Upgrade.Bag48) && !e.Owns(Upgrade.Bag24)) return false;
            if (e.bag == null || e.cargo == null || !e.bag.Valid || !e.cargo.Valid || e.sold < 0 ||
                e.wallet < 0 || e.soldBase < 0 || e.upgrades < 0 || e.upgrades > 31 ||
                (!e.Owns(Upgrade.Trike) && (driving || e.cargo.count > 0)) ||
                e.bag.capacity != (e.Owns(Upgrade.Bag48) ? 48 : e.Owns(Upgrade.Bag24) ? 24 : 12)) return false;
            int spent = 0;
            for (int i = 0; i < UpgradeDefs.Prices.Length; i++)
                if (e.Owns((Upgrade)i)) spent += UpgradeDefs.Prices[i];
            if (spent != e.spent || e.bonus < 0 || e.bonus > e.soldBase * .4 ||
                (long)e.wallet + spent != (long)e.soldBase + e.bonus) return false;
            int ranks = 0;
            foreach (int rank in perks.ranks)
            {
                if (rank < 0 || rank > 3) return false;
                ranks += rank;
            }
            if (ranks != perks.chosen || perks.chosen > perks.triggered || perks.triggered > 3 ||
                e.cargo.capacity != 80 + 16 * perks.Rank(Perk.Cargo) ||
                perks.pending.Length != (perks.chosen < perks.triggered ? 3 : 0)) return false;
            long units = (long)e.sold + e.bag.count + e.cargo.count;
            long value = (long)e.soldBase + e.bag.baseValue + e.cargo.baseValue;
            foreach (var pile in piles)
            {
                if (pile == null || !OnMap(pile.position) || pile.kind < 0 || pile.kind > 2 ||
                    pile.stock == null || pile.stock.capacity > 18 || !pile.stock.Valid || pile.stock.count == 0) return false;
                units += pile.stock.count;
                value += pile.stock.baseValue;
            }
            int dead = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                var data = layout[i].data;
                if (part == null || part.id != layout[i].state.id || !Finite(part.hp) || part.hp < 0 ||
                    part.hp > data.hp || PartState.Mask(part.hp, data.hp) != part.paidMask) return false;
                int paid = PartState.Paid(part.paidMask, data.pieces);
                units -= paid;
                value -= paid * data.price;
                if (part.hp == 0) dead++;
            }
            // The shop is unavailable during a draft, so the same seed and gear must reproduce it.
            var expected = new PerkDraftSystem { seed = perks.seed, chosen = perks.chosen };
            expected.Refresh(e, dead, parts.Length);
            if (perks.triggered != expected.triggered || perks.pending.Length != expected.pending.Length) return false;
            for (int i = 0; i < perks.pending.Length; i++)
                if (perks.pending[i] != expected.pending[i]) return false;
            return units == 0 && value == 0 &&
                (!victory || (dead == parts.Length && e.bag.count + e.cargo.count + piles.Length == 0));
        }
    }
}
