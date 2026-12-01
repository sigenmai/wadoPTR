using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 施設の強化の掲示板：6 つの施設のレベルと次の強化に要る物。行を Use すると強化（FacilityButton）。
    /// 下に拠点レベル・選べる一番上のランク・持っている遺物とかけら。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class FacilityBoard : UdonSharpBehaviour
    {
        public PlayerState state;
        public Hud hud;
        public TMPro.TextMeshPro text;
        public TMPro.TextMeshPro artifactText;
        float refresh;

        public void Upgrade(int f)
        {
            if (state == null) return;
            if (!state.loaded) { hud.Message("記録を読み込んでいます…少し待って", 2f); return; }
            int before = state.FacilityLevel(f), rank = state.MaxRank();
            hud.Message(state.TryUpgradeFacility(f), 4f);
            if (state.FacilityLevel(f) > before) hud.Celebrate(state.MaxRank() > rank ? "★" + state.MaxRank() + " 解放！" : PlayerState.FacilityName(f) + " Lv" + state.FacilityLevel(f));
            refresh = 0f;
        }

        void Update()
        {
            refresh -= Time.deltaTime;
            if (refresh > 0f || state == null || text == null) return;
            refresh = 1f;
            string s = "<b>施設の強化</b>  <size=80%>拠点レベル " + state.BaseLevel() + "  →  出動 ★" + state.MaxRank() + " まで</size>\n";
            for (int f = 0; f < RunRules.FACILITIES; f++)
            {
                int lv = state.FacilityLevel(f);
                s += PlayerState.FacilityName(f) + " Lv" + lv;
                if (lv >= RunRules.FACILITY_MAX) s += "  <color=#7dff8a>最大</color>\n";
                else s += "  <size=80%><color=#ffd24a>" + RunRules.FacilityMoney(lv) + " G</color> ＋ " + PlayerState.OreName(RunRules.FacilityOre(lv)) + " " + RunRules.FacilityOreCount(lv)
                          + "（倉庫 " + state.storage[RunRules.FacilityOre(lv)] + "）</size>\n";
            }
            text.text = s;
            if (artifactText == null) return;
            string a = "<b>遺物</b> <size=80%>（かけら 10 個で工房が組み直す）</size>\n<size=80%>";
            int shown = 0;
            for (int k = 0; k < ArtifactMath.COUNT; k++)
            {
                if (state.artifacts[k] == 0 && state.fragments[k] == 0) continue;
                a += ArtifactMath.Name(k) + " ×" + state.artifacts[k] + " <color=#aaaaaa>(" + state.fragments[k] + "/10)</color>" + (shown % 2 == 1 ? "\n" : "   ");
                shown++;
            }
            if (shown == 0) a += "まだない。深く潜って生きて帰ると、かけらがもらえる";
            artifactText.text = a + "</size>";
        }
    }
}
