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
        public MeshFilter[] artSlots;              // 遺物 12 個の絵（持っていないものは影）
        public TMPro.TextMeshPro[] artCounts;
        public Mesh[] artIcons, artDim, fragIcons;   // かけらだけ持っている遺物はかけらの絵
        float refresh;

        public void Upgrade(int f)
        {
            if (state == null) return;
            if (!state.loaded) { hud.Deny(); return; }
            int before = state.FacilityLevel(f), rank = state.MaxRank();
            state.TryUpgradeFacility(f);
            if (state.FacilityLevel(f) <= before) { hud.Deny(); return; }
            if (state.FacilityLevel(f) > before) hud.Celebrate(state.MaxRank() > rank ? "★ " + state.MaxRank() : PlayerState.FacilityName(f) + "  Lv " + state.FacilityLevel(f));
            refresh = 0f;
        }

        void Update()
        {
            refresh -= Time.deltaTime;
            if (refresh > 0f || state == null || text == null) return;
            refresh = 1f;
            string s = "<b>施設</b>  <size=80%>Lv " + state.BaseLevel() + "   ★ " + state.MaxRank() + "</size>\n";
            for (int f = 0; f < RunRules.FACILITIES; f++)
            {
                int lv = state.FacilityLevel(f);
                s += PlayerState.FacilityName(f) + " Lv" + lv;
                if (lv >= RunRules.FACILITY_MAX) s += "  <color=#7dff8a>最大</color>\n";
                else s += "  <size=80%><color=#ffd24a>" + RunRules.FacilityMoney(lv) + " G</color> ＋ " + PlayerState.OreName(RunRules.FacilityOre(lv)) + " " + RunRules.FacilityOreCount(lv)
                          + " <color=#aaaaaa>(" + state.storage[RunRules.FacilityOre(lv)] + ")</color></size>\n";
            }
            text.text = s;
            if (artSlots == null) return;
            for (int k = 0; k < ArtifactMath.COUNT && k < artSlots.Length; k++)
            {
                int n = state.artifacts[k], fr = state.fragments[k];
                if (artSlots[k] != null) artSlots[k].sharedMesh = n > 0 ? artIcons[k] : (fr > 0 && fragIcons != null && k < fragIcons.Length && fragIcons[k] != null ? fragIcons[k] : artDim[k]);
                if (artCounts[k] == null) continue;
                string t = n > 0 ? "<b>×" + n + "</b>" : "";
                if (fr > 0) t += "\n<size=60%><color=#aaaaaa>" + fr + "/10</color></size>";
                artCounts[k].text = t;
            }
        }
    }
}
