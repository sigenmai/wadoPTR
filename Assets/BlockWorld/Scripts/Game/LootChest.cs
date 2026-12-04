using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 鉱山の宝箱（MineWorld の小物のプールの loot_chest に付く）。Use で開ける。
    /// 中身は鉱山の種と箱の場所で決まり（LootMath）、開けるのは一人ずつ（同期しない：仲間も同じ箱からそれぞれもらえる）。
    /// 開けると蓋のかわりに少し跳ねて光り、そのあとは開いた印（暗くなる）。次の潜りでプールから出し直すと閉じた状態に戻る。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class LootChest : UdonSharpBehaviour
    {
        public MineWorld world;
        public PlayerState state;
        public Hud hud;
        public DepartureTrain train;
        public Renderer body;
        public AudioSource openSound;

        bool opened;
        float animT = -1f;
        Vector3 baseScale = Vector3.one;
        int[] roll;
        int[] pos3;

        void OnEnable()
        {
            opened = false; animT = -1f;
            transform.localScale = baseScale;
            if (body != null) body.enabled = true;
            DisableInteractive = false;
        }

        public void PoolReset()
        {
            opened = world != null && world.IsPropUsed(world.PropIdOf(gameObject));
            DisableInteractive = opened;
        }

        public override void Interact()
        {
            if (opened || world == null || state == null) return;
            world.MarkPropUsed(world.PropIdOf(gameObject));   // プールの入れ替えでまた開けられないように
            if (roll == null) { roll = new int[4]; pos3 = new int[3]; }
            world.ToBlock(transform.position + Vector3.up * 0.3f, pos3);
            int rank = world.Rank();   // その回のランク（乗り場で次の ★ を選んでも変わらない）
            int st = world.StructureAt(pos3[0], pos3[1], pos3[2]);
            bool first = st >= 0 && (state.runChestIn & (1 << st)) == 0;
            if (st >= 0) state.runChestIn |= 1 << st;
            int[] ev = new int[4];
            int ne = RunRules.DrawEvents(world.currentSeed, rank, ev);
            LootMath.Roll(world.currentSeed, pos3[0], pos3[1], pos3[2], rank, st, first, MineEvents.Mask(ev, ne), roll);
            opened = true;
            DisableInteractive = true;
            state.AddMoney(roll[0]);
            int got = 0;
            for (int i = 0; i < roll[2]; i++) if (state.AddOre(roll[1])) got++;
            if (hud != null) { hud.PopCoin("+" + roll[0] + " G"); hud.SfxCoin(); if (got > 0) hud.PopOre(roll[1], "+" + got); }
            if (roll[3] != ArtifactMath.NONE) { state.FoundArtifact(roll[3]); if (hud != null) hud.CelebrateArtifact(roll[3]); }
            if (openSound != null) openSound.Play();
            animT = 0f;
        }

        void Update()
        {
            if (animT < 0f) return;
            animT += Time.deltaTime;
            // 跳ねて（0.25 秒）、少し縮んで落ち着く
            float k = animT < 0.25f ? Mathf.Sin(animT / 0.25f * Mathf.PI) * 0.18f : -0.08f * Mathf.Clamp01((animT - 0.25f) / 0.4f);
            transform.localScale = baseScale * (1f + k);
            if (animT > 0.7f) animT = -1f;
        }
    }
}
