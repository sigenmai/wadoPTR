using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 工房の道具棚の品物（Use）：バックパックに入れる（ガジェットは初めてなら買う・消耗品は 1 マス分買う）。
    /// ガジェットがもうバックパックにあるときは、Use で棚に戻す（マスを空ける）。下の札に値段と状態。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GadgetShelfItem : UdonSharpBehaviour
    {
        public int kind;
        public PlayerState state;
        public Hud hud;
        public TMPro.TextMeshPro label;
        float refresh;
        int[] haveParts;

        public override void Interact()
        {
            if (state == null) return;
            if (!state.loaded) { hud.Message("記録を読み込んでいます…少し待って", 2f); return; }
            string msg = !state.Unlocked(kind) ? state.TryUnlock(kind)
                       : GadgetMath.IsGadget(kind) && state.CountItem(kind) > 0 ? state.ShelfReturn(kind) : state.ShelfTake(kind, state.FacilityLevel(RunRules.F_WORKSHOP));
            if (hud != null) hud.Message(msg, 3f);
            Refresh();
        }

        void Update()
        {
            refresh -= Time.deltaTime;
            if (refresh <= 0f) { refresh = 1f; Refresh(); }
        }

        public void Refresh()
        {
            if (label == null || state == null) return;
            string name = GadgetMath.ItemName(kind);
            string size = BackpackMath.ItemW(kind) + "×" + BackpackMath.ItemH(kind);
            if (!state.Unlocked(kind))
            {
                if (haveParts == null) haveParts = new int[BackpackMath.ITEM_KINDS];
                state.CountParts(haveParts);
                label.text = "<color=#aaaaaa>" + name + "\n<size=70%>" + GadgetMath.NeedText(kind, GadgetMath.NeedsDrill(kind) ? null : haveParts) + "</size></color>";
                return;
            }
            int have = state.CountItem(kind);
            if (GadgetMath.IsGadget(kind))
            {
                bool owned = (state.ownedGadgets & (1 << kind)) != 0;
                label.text = name + " <size=70%>" + size + "</size>\n" + (have > 0 ? "<color=#7dff8a>入れてある</color>" : owned ? "持っている" : "<color=#ffd24a>" + GadgetMath.Price(kind) + " G</color>");
            }
            else label.text = name + " <size=70%>" + size + "</size>\n<color=#ffd24a>" + GadgetMath.Price(kind) + " G</color>" + (have > 0 ? " <size=70%>(" + have + ")</size>" : "");
        }
    }
}
