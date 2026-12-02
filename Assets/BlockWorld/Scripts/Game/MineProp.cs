using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// 鉱山の小物の働き（PropMath）。MineWorld の小物のプールの物に付く。Use で使う。自分の手元だけ（同期しない：仲間もそれぞれ使える）。
    /// 使い切った物は消える（木箱・キノコ・結晶など）。次の潜りでプールから出し直すと OnEnable で元に戻る。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MineProp : UdonSharpBehaviour
    {
        public int model;
        public MineWorld world;
        public PlayerState state;
        public RunController run;
        public GadgetController gadgets;
        public Hud hud;
        public AudioSource sfx;               // 全部の小物で 1 つ（使った所へ動かして鳴らす）
        public AudioClip breakClip, restClip, coinClip, fireClip;
        public Light fireLight;               // かがり火の火（最初は消えている）

        bool used;
        float restReady;
        int[] p3, o2;

        void OnEnable()
        {
            used = false; restReady = 0f;
            DisableInteractive = false;
            if (fireLight != null) fireLight.enabled = false;
        }

        void Play(AudioClip c, float pitch)
        {
            if (sfx == null || c == null) return;
            sfx.transform.position = transform.position; sfx.pitch = pitch; sfx.PlayOneShot(c);
        }

        void Consume()
        {
            used = true;
            DisableInteractive = true;
        }

        void Vanish() { used = true; gameObject.SetActive(false); }

        Vector3 Spot() { return transform.position + Vector3.up * 0.6f; }

        public override void Interact()
        {
            if (used || world == null || state == null || hud == null) return;
            if (run != null && (!run.InMine() || run.IsDowned())) return;
            if (p3 == null) { p3 = new int[3]; o2 = new int[2]; }
            world.ToBlock(transform.position + Vector3.up * 0.3f, p3);
            int seed = world.currentSeed;
            int kind = PropMath.KindOf(model);
            if (kind == PropMath.LOOT)
            {
                int r = PropMath.Loot(seed, p3[0], p3[1], p3[2], o2);
                Play(breakClip, 0.9f);
                if (r == 0) hud.Message("空っぽだった", 1.5f);
                else if (r == 1) { for (int i = 0; i < o2[1]; i++) Drop(o2[0]); hud.Message(PlayerState.OreName(o2[0]) + " ×" + o2[1] + " が出てきた", 2f); }
                else { if (gadgets != null) gadgets.DropStack(o2[0], 0, 1, Spot()); hud.Message(GadgetMath.ItemName(o2[0]) + " が出てきた", 2f); }
                Vanish();
            }
            else if (kind == PropMath.CART)
            {
                int n = 3 + (int)(PropMath.Hash01(seed, p3[0], p3[1], p3[2], 4) * 3f);
                for (int i = 0; i < n; i++) Drop(PropMath.DepthOre(p3[1], PropMath.Hash01(seed, p3[0], p3[1], p3[2], 10 + i)));
                hud.Message("トロッコに残っていた鉱石がこぼれた", 2f);
                Play(breakClip, 0.7f);
                Consume();
            }
            else if (kind == PropMath.REST)
            {
                if (Time.time < restReady) { hud.Message("まだ休めない（少し待つ）", 1.2f); return; }
                restReady = Time.time + 60f;
                if (run != null) run.Heal(PropMath.RestHeal(model));
                hud.Message("ひと休みした（体力 +" + (int)PropMath.RestHeal(model) + "）", 2f);
                Play(restClip, 1f);
                if (model == MineDeco.MODEL_BEDROLL) Consume();   // 寝袋は 1 回
            }
            else if (kind == PropMath.EAT)
            {
                if (run != null) run.Heal(PropMath.EatHeal(model));
                hud.Message("光るキノコを食べた（体力 +" + (int)PropMath.EatHeal(model) + "）", 2f);
                Play(restClip, 1.4f);
                Vanish();
            }
            else if (kind == PropMath.CRYSTAL)
            {
                int ore = PropMath.CrystalOre(model), n = PropMath.CrystalCount(model);
                if (ore != 0) { for (int i = 0; i < n; i++) Drop(ore); hud.Message(PlayerState.OreName(ore) + " ×" + n + " を欠き取った", 2f); }
                else { int g = PropMath.PurpleMoney(model); state.AddMoney(g); hud.PopCoin("+" + g + " G"); hud.Message("紫の結晶を欠き取った（+" + g + " G）", 2f); }
                Play(breakClip, 1.5f);
                Vanish();
            }
            else if (kind == PropMath.SHARPEN)
            {
                state.sharpUntil = Time.time + PropMath.SHARP_SECONDS;
                hud.Message("ツルハシを研いだ！ しばらく速く掘れる", 2.5f);
                Play(breakClip, 1.8f);
                Consume();
            }
            else if (kind == PropMath.ALTAR)
            {
                int best = BestOre();
                if (best == 0) { hud.Message("捧げる鉱石がない（バックパックに鉱石を入れて来る）", 2f); return; }
                if (!state.TakeOre(best)) return;
                int g = PropMath.AltarMoney(best);
                state.AddMoney(g); hud.PopCoin("+" + g + " G");
                hud.Message(PlayerState.OreName(best) + " を捧げた。祭壇が光り、" + g + " G に変わった", 3f);
                Play(coinClip, 0.8f);
                Consume();
            }
            else if (kind == PropMath.COFFIN)
            {
                int g = PropMath.CoffinMoney(seed, p3[0], p3[1], p3[2]);
                state.AddMoney(g); hud.PopCoin("+" + g + " G");
                if (PropMath.CoffinCurse(seed, p3[0], p3[1], p3[2]) && run != null) { run.Hurt(10f, "棺の呪い！"); hud.Message("棺の中の金貨（+" + g + " G）……呪われた！", 2.5f); }
                else hud.Message("棺の中に金貨があった（+" + g + " G）", 2f);
                Play(coinClip, 0.9f);
                Consume();
            }
            else if (kind == PropMath.PRAY)
            {
                if (run != null) run.Heal(999f);
                hud.Message("守護者の像に祈った。体力が全部戻った", 2.5f);
                Play(restClip, 0.8f);
                Consume();
            }
            else if (kind == PropMath.LIGHT)
            {
                if (fireLight != null) fireLight.enabled = true;
                hud.Message("かがり火がついた", 1.5f);
                Play(fireClip, 1f);
                Consume();
            }
            else if (kind == PropMath.COCOON)
            {
                if (PropMath.CocoonBite(seed, p3[0], p3[1], p3[2]) && run != null) run.Hurt(8f, "繭の中の何かに噛まれた！");
                int k = PropMath.Hash01(seed, p3[0], p3[1], p3[2], 8) < 0.5f ? BackpackMath.ITEM_FOOD : BackpackMath.ITEM_FUEL;
                if (gadgets != null) gadgets.DropStack(k, 0, 1, Spot());
                hud.Message("繭の中に坑夫の荷物：" + GadgetMath.ItemName(k), 2f);
                Play(breakClip, 1.2f);
                Vanish();
            }
        }

        void Drop(int ore)
        {
            if (gadgets != null) gadgets.DropStack(BackpackMath.OreItemKind(ore), ore, 1, Spot());
            else state.AddOre(ore);
        }

        /// <summary>バックパックの鉱石で一番高い物（無ければ 0）。</summary>
        int BestOre()
        {
            int[] c = new int[MineGen.BLOCK_TYPES];
            state.CountOres(c);
            int best = 0;
            for (int o = 0; o < MineGen.BLOCK_TYPES; o++) if (c[o] > 0 && (best == 0 || MarketMath.BasePrice(o) > MarketMath.BasePrice(best))) best = o;
            return best;
        }
    }
}
