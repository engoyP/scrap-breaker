using UnityEngine;

namespace ScrapBreaker
{
    public static class PerkDraftUI
    {
        static readonly GUILayoutOption[] Row = { GUILayout.Height(72) };
        static readonly string[] labels = new string[3];
        static readonly PerkData[] displayed = new PerkData[3];

        public static void Draw(GameBootstrap game)
        {
            GUILayout.Label("工业蓝图    /    选择一项升级");
            var choices = game.Perks.pending;
            for (int i = 0; i < choices.Length; i++)
            {
                var card = game.cards[choices[i]];
                if (displayed[i] != card)
                {
                    displayed[i] = card;
                    labels[i] = card.title + "      " + card.description;
                }
                if (GUILayout.Button(labels[i], Row))
                {
                    game.Pick(i);
                    GUIUtility.ExitGUI();
                }
            }
        }
    }
}
