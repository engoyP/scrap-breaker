using System;

namespace ScrapBreaker
{
    [Serializable]
    public sealed class EconomyManager
    {
        public int wallet, sold, soldBase, bonus, spent, upgrades;
        public InventorySystem bag = new InventorySystem(12);
        public InventorySystem cargo = new InventorySystem(80);

        public bool Owns(Upgrade item) => (upgrades & (1 << (int)item)) != 0;

        public bool Available(Upgrade item)
        {
            if (Owns(item)) return false;
            if (item == Upgrade.Bag48 && !Owns(Upgrade.Bag24)) return false;
            if (item == Upgrade.Trike || item == Upgrade.Bag48) return Owns(Upgrade.Saw);
            return true;
        }

        public bool Buy(Upgrade item)
        {
            if (!Available(item)) return false;
            int price = UpgradeDefs.Prices[(int)item];
            if (wallet < price) return false;
            // Reserve against guaranteed proceeds, allowing the very first $60 expansion.
            if (item != Upgrade.Saw && !Owns(Upgrade.Saw) && spent + price > 660 - 420) return false;
            wallet -= price;
            spent += price;
            upgrades |= 1 << (int)item;
            if (item == Upgrade.Bag24) bag.capacity = 24;
            if (item == Upgrade.Bag48) bag.capacity = 48;
            return true;
        }

        public int Sell(InventorySystem stock, int sortingPercent, int refinedPercent = 0)
        {
            if ((stock != bag && stock != cargo) || !stock.Valid || stock.count == 0) return 0;
            int units = stock.count;
            int sorting = Math.Min(15, Math.Max(0, sortingPercent));
            int refined = Math.Min(25, Math.Max(0, refinedPercent));
            int premium = stock.baseValue * Math.Min(40, sorting + refined) / 100;
            sold += units;
            soldBase += stock.baseValue;
            bonus += premium;
            wallet += stock.baseValue + premium;
            stock.Clear();
            return units;
        }
    }
}
