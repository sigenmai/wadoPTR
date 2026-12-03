using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>拠点の窓口（Use）：0 売る（買い取り所）・1 預ける（倉庫）・2 ツルハシを強化（鍛冶屋）・3 バックパックを強化（工房）・4 帰りのトロッコ（鉱山の入口）。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ShopCounter : UdonSharpBehaviour
    {
        public const int SELL = 0, DEPOSIT = 1, PICKAXE = 2, BACKPACK = 3, RETURN = 4, WEAPON = 5;
        public int mode;
        public PlayerState state;
        public RunController run;
        public Hud hud;
        public BackpackView bag;          // 倉庫：チェストのように開く
        public GameObject[] displays;   // 剣の窓口：次に買える剣を飾る（段階ごと）
        float refresh;

        void Update()
        {
            if (displays == null || displays.Length == 0 || state == null) return;
            refresh -= Time.deltaTime;
            if (refresh > 0f) return;
            refresh = 1f;
            int next = mode == WEAPON ? state.weaponTier + 1 : -1;
            for (int i = 0; i < displays.Length; i++) if (displays[i] != null) displays[i].SetActive(i == next);
            if (next >= 0 && next < displays.Length && displays[next] != null) displays[next].transform.Rotate(0f, 20f, 0f);
        }

        public override void Interact()
        {
            if (mode != RETURN) { if (!state.loaded) { hud.Deny(); return; } }
            if (mode == SELL)
            {
                int g = state.SellAll();
                if (g > 0) { hud.PopCoin("+" + g + " G"); hud.SfxCoin(); } else hud.Deny();
            }
            else if (mode == DEPOSIT && bag != null) { bag.OpenStorage(); }
            else if (mode == DEPOSIT)
            {
                int n = state.DepositAll();
                if (n > 0) hud.Pop("+" + n); else hud.Deny();
            }
            else if (mode == PICKAXE)
            {
                if (state.tier >= PickaxeMath.TIERS - 1)
                {
                    if (state.TryBuyLaser()) hud.Celebrate("採掘レーザー"); else hud.Deny();
                    return;
                }
                int before = state.tier;
                state.TryUpgradePickaxe(state.FacilityLevel(RunRules.F_SHOP));
                if (state.tier > before) hud.Celebrate(PlayerState.PickaxeName(state.tier)); else hud.Deny();   // 足りない物は看板が赤で見せる
            }
            else if (mode == WEAPON)
            {
                int before = state.weaponTier;
                state.TryUpgradeWeapon(state.FacilityLevel(RunRules.F_SHOP));
                if (state.weaponTier > before) hud.Celebrate(WeaponMath.Name(state.weaponTier)); else hud.Deny();
            }
            else if (mode == BACKPACK)
            {
                int c = state.CraftArtifacts();   // 工房：かけらが 10 個たまった遺物は先に組み直す
                int before = state.packLevel;
                state.TryUpgradeBackpack();
                if (state.packLevel > before) hud.Celebrate(state.gridW + " × " + state.gridH);
                else if (c > 0) hud.CelebrateArtifact(state.lastCrafted);
                else hud.Deny();
            }
            else if (mode == RETURN) run.UseReturnCart();
        }
    }
}
