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
        public Renderer[] models;          // まだ解放されていない間は暗い灰色
        MaterialPropertyBlock mpb; int shownLocked = -1;
        float refresh;
        int[] haveParts;

        public override void Interact()
        {
            if (state == null) return;
            if (!state.loaded) { hud.Deny(); return; }
            bool wasLocked = !state.Unlocked(kind);
            int before = state.CountItem(kind), money = state.money;
            if (wasLocked) state.TryUnlock(kind);
            else if (GadgetMath.IsGadget(kind) && before > 0) state.ShelfReturn(kind);
            else state.ShelfTake(kind, state.FacilityLevel(RunRules.F_WORKSHOP));
            if (hud != null)
            {
                if (wasLocked && state.Unlocked(kind)) hud.Celebrate(GadgetMath.ItemName(kind));   // 解放：品物の名前だけ大きく
                else if (state.CountItem(kind) != before) { hud.SfxClick(); if (state.money < money) hud.PopCoin("-" + (money - state.money) + " G"); }
                else hud.Deny();   // 足りない・入らない（札が灰色・赤で見せる）
            }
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
            int lk = state.Unlocked(kind) ? 0 : 1;
            if (lk != shownLocked && models != null)
            {
                shownLocked = lk;
                if (mpb == null) mpb = new MaterialPropertyBlock();
                for (int i = 0; i < models.Length; i++)
                {
                    if (models[i] == null) continue;
                    if (lk == 1) { mpb.SetColor("_Color", new Color(0.3f, 0.3f, 0.32f, 1f)); models[i].SetPropertyBlock(mpb); }
                    else { mpb.Clear(); models[i].SetPropertyBlock(mpb); }
                }
            }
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
