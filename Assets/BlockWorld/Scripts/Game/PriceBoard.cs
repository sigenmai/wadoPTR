using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>相場の掲示板：今日の売値と、昨日からの上がり下がり（▲▼）。日付が変わると自動で書き直す。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PriceBoard : UdonSharpBehaviour
    {
        public TMPro.TextMeshPro text;
        int shownDay = -1;
        float refresh;

        void Update()
        {
            refresh -= Time.deltaTime;
            if (refresh > 0f || text == null) return;
            refresh = 20f;
            int day = PlayerState.Today();
            if (day == shownDay) return;
            shownDay = day;
            string s = "<b>今日の買い取り値</b>\n<size=40%> </size>\n";
            int col = 0;
            for (int o = MineGen.COAL; o <= MineGen.RAINBOW; o++)
            {
                int p = MarketMath.Price(o, day), y = MarketMath.Price(o, day - 1);
                string arrow = p > y ? "<color=#7dff8a>▲</color>" : p < y ? "<color=#ff6a5a>▼</color>" : "<color=#aaaaaa>－</color>";
                s += PlayerState.OreName(o) + " " + p + arrow + (col % 3 == 2 ? "\n" : "   ");
                col++;
            }
            int best = MineEvents.BestOre(day);
            s += "\n<size=80%>今日のおすすめ：<color=#ffd24a>" + PlayerState.OreName(best) + "</color></size>";
            text.text = s;
        }
    }
}
