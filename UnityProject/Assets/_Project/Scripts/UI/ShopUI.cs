using UnityEngine;

namespace ScrapBreaker
{
    public static class ShopUI
    {
        static readonly GUILayoutOption[] Row = { GUILayout.Height(44) };
        static readonly GUILayoutOption[] Back = { GUILayout.Height(40) };
        static readonly string[] labels = new string[UpgradeDefs.Prices.Length];
        static int wallet = -1, upgrades = -1;
        static string header, hint;

        public static void Draw(GameBootstrap game)
        {
            var economy = game.Economy;
            if (wallet != economy.wallet || upgrades != economy.upgrades)
            {
                wallet = economy.wallet;
                upgrades = economy.upgrades;
                header = "回收站  /  设备升级                       $" + wallet;
                hint = "圆锯还需 $" + Mathf.Max(0, UpgradeDefs.Prices[(int)Upgrade.Saw] - wallet) + "   ·   购锯后开放车库与大背包";
                for (int i = 0; i < labels.Length; i++)
                    labels[i] = UpgradeDefs.Labels[i] + (economy.Owns((Upgrade)i) ? "    已购" : "    $" + UpgradeDefs.Prices[i]);
            }
            GUILayout.Label(header);
            if (!economy.Owns(Upgrade.Saw)) GUILayout.Label(hint);
            for (int i = 0; i < UpgradeDefs.Prices.Length; i++)
            {
                Upgrade item = (Upgrade)i;
                int price = UpgradeDefs.Prices[i];
                GUI.enabled = economy.Available(item) && economy.wallet >= price;
                if (GUILayout.Button(labels[i], Row)) game.Purchase(item);
            }
            GUI.enabled = true;
            if (GUILayout.Button("返回堆场    ESC", Back)) game.Panel(PlayMode.Walk);
        }
    }
}
