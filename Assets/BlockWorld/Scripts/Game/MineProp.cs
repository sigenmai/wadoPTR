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

        public void PoolReset()
        {
            used = world != null && world.IsPropUsed(world.PropIdOf(gameObject));
            DisableInteractive = used;
            if (fireLight != null) fireLight.enabled = used && PropMath.KindOf(model) == PropMath.LIGHT;
        }

        void Mark() { if (world != null) world.MarkPropUsed(world.PropIdOf(gameObject)); }

        void Consume()
        {
            Mark();
            used = true;
            DisableInteractive = true;
        }

        void Vanish() { Mark(); used = true; gameObject.SetActive(false); }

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
                if (r == 1) { for (int i = 0; i < o2[1]; i++) Drop(o2[0]); }
                else if (r == 2) { if (gadgets != null) gadgets.DropStack(o2[0], 0, 1, Spot()); }   // 出てきた物は転がるのが見える（空なら何も出ない）
                Vanish();
            }
            else if (kind == PropMath.CART)
            {
                int n = 3 + (int)(PropMath.Hash01(seed, p3[0], p3[1], p3[2], 4) * 3f);
                for (int i = 0; i < n; i++) Drop(PropMath.DepthOre(p3[1], PropMath.Hash01(seed, p3[0], p3[1], p3[2], 10 + i)));
                Play(breakClip, 0.7f);
                Consume();
            }
            else if (kind == PropMath.REST)
            {
                if (Time.time < restReady) { hud.Deny(); return; }
                restReady = Time.time + 60f;
                if (run != null) run.Heal(PropMath.RestHeal(model));
                Play(restClip, 1f);
                if (model == MineDeco.MODEL_BEDROLL) Consume();   // 寝袋は 1 回
            }
            else if (kind == PropMath.EAT)
            {
                if (run != null) run.Heal(PropMath.EatHeal(model));
                Play(restClip, 1.4f);
                Vanish();
            }
            else if (kind == PropMath.CRYSTAL)
            {
                int ore = PropMath.CrystalOre(model), n = PropMath.CrystalCount(model);
                if (ore != 0) { for (int i = 0; i < n; i++) Drop(ore); }
                else { int g = PropMath.PurpleMoney(model); state.AddMoney(g); hud.PopCoin("+" + g + " G"); hud.SfxCoin(); }
                Play(breakClip, 1.5f);
                Vanish();
            }
            else if (kind == PropMath.SHARPEN)
            {
                state.sharpUntil = Time.time + PropMath.SHARP_SECONDS;
                Play(breakClip, 1.8f);
                Consume();
            }
            else if (kind == PropMath.ALTAR)
            {
                int best = BestOre();
                if (best == 0) { hud.Deny(); return; }
                if (!state.TakeOre(best)) return;
                int g = PropMath.AltarMoney(best);
                state.AddMoney(g); hud.PopCoin("+" + g + " G");
                Play(coinClip, 0.8f);
                Consume();
            }
            else if (kind == PropMath.COFFIN)
            {
                int g = PropMath.CoffinMoney(seed, p3[0], p3[1], p3[2]);
                state.AddMoney(g); hud.PopCoin("+" + g + " G");
                if (PropMath.CoffinCurse(seed, p3[0], p3[1], p3[2]) && run != null) run.Hurt(10f, "");   // 呪い：赤く光る傷で見せる
                Play(coinClip, 0.9f);
                Consume();
            }
            else if (kind == PropMath.PRAY)
            {
                if (run != null) run.Heal(999f);
                Play(restClip, 0.8f);
                Consume();
            }
            else if (kind == PropMath.LIGHT)
            {
                if (fireLight != null) fireLight.enabled = true;
                Play(fireClip, 1f);
                Consume();
            }
            else if (kind == PropMath.COCOON)
            {
                if (PropMath.CocoonBite(seed, p3[0], p3[1], p3[2]) && run != null) run.Hurt(8f, "繭の中の何かに噛まれた！");
                int k = PropMath.Hash01(seed, p3[0], p3[1], p3[2], 8) < 0.5f ? BackpackMath.ITEM_FOOD : BackpackMath.ITEM_FUEL;
                if (gadgets != null) gadgets.DropStack(k, 0, 1, Spot());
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
