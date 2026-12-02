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
            if (mode != RETURN) { if (!state.loaded) { hud.Message("記録を読み込んでいます…少し待って", 2f); return; } }
            if (mode == SELL)
            {
                int g = state.SellAll();
                hud.Message(g > 0 ? "売上 +" + g + " G（今日の相場）" : "売る鉱石がありません", 3f);
                if (g > 0) { hud.PopCoin("+" + g + " G"); hud.SfxCoin(); }
            }
            else if (mode == DEPOSIT && bag != null) { bag.OpenStorage(); }
            else if (mode == DEPOSIT)
            {
                int n = state.DepositAll();
                hud.Message(n > 0 ? "倉庫に " + n + " 個預けました（強化の材料）" : "預ける鉱石がありません", 3f);
            }
            else if (mode == PICKAXE)
            {
                int before = state.tier;
                hud.Message(state.TryUpgradePickaxe(state.FacilityLevel(RunRules.F_SHOP)), 4f);
                if (state.tier > before) hud.Celebrate(PlayerState.PickaxeName(state.tier));
            }
            else if (mode == WEAPON)
            {
                int before = state.weaponTier;
                hud.Message(state.TryUpgradeWeapon(state.FacilityLevel(RunRules.F_SHOP)), 4f);
                if (state.weaponTier > before) hud.Celebrate(WeaponMath.Name(state.weaponTier));
            }
            else if (mode == BACKPACK)
            {
                int c = state.CraftArtifacts();   // 工房：かけらが 10 個たまった遺物は先に組み直す
                int before = state.packLevel;
                hud.Message((c > 0 ? "遺物のかけらから " + c + " 個組み直しました\n" : "") + state.TryUpgradeBackpack(), 4f);
                if (state.packLevel > before) hud.Celebrate("バックパック " + state.gridW + "×" + state.gridH);
                else if (c > 0) hud.Celebrate("遺物を組み直した！");
            }
            else if (mode == RETURN) run.UseReturnCart();
        }
    }
}
