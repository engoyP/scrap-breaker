namespace ScrapBreaker
{
    public enum Upgrade { Bag24, Magnet, Saw, Trike, Bag48 }

    public static class UpgradeDefs
    {
        public static readonly int[] Prices = {60, 120, 420, 1200, 400};
        public static readonly string[] Labels = {"背包 · 24 格", "磁铁 · 3 米", "电动圆锯", "工业三轮 · 80 格", "背包 · 48 格"};
    }
}
