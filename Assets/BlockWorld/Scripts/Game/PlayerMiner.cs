using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;

namespace BlockWorld
{
    /// <summary>
    /// 自分が掘る：Use を押している間、目の前（VR は右手の向き）のブロックを掘り進める。
    /// 掘る時間は PickaxeMath.MineSeconds（ツルハシの段階・ブロックの硬さ。VR は手を振る速さが強さ）。
    /// 掘り終えたら MineWorld.Dig で消し（全員へ伝わる）、鉱石ならバックパックへ。強化ツルハシは奥のもう 1 個も。
    /// 掘っているブロックには、少しずつ大きくなる枠（highlight）を出す。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PlayerMiner : UdonSharpBehaviour
    {
        public MineWorld world;
        public PlayerState state;
        public RunController run;
        public Hud hud;
        public Transform highlight;
        public EnemyManager enemies;
        public GadgetController gadgets;
        public BackpackView bag;               // 開いている間は掘らない
        public AudioSource digSource;          // 掘っているブロックの所で鳴る
        public AudioClip digClip, breakClip;
        float digTick;
        float hitCooldown;
        public float reach = 4.5f;

        bool holding;
        int tx = -1, ty = -1, tz = -1;
        float progress;
        int[] b3;
        Vector3 lastHand;
        float swing;

        void Start() { b3 = new int[3]; }

        public override void InputUse(bool value, UdonInputEventArgs args)
        {
            if (args.handType == HandType.LEFT) return;
            if (bag != null && bag.IsOpen()) { holding = false; return; }
            holding = value;
            // 押した瞬間：前に敵がいれば叩く（掘るより先）
            if (value && enemies != null && run != null && run.InMine() && !run.IsDowned() && hitCooldown <= 0f)
            {
                VRCPlayerApi lp = Networking.LocalPlayer;
                if (lp == null) return;
                bool vr = lp.IsUserInVR();
                VRCPlayerApi.TrackingData td = lp.GetTrackingData(vr ? VRCPlayerApi.TrackingDataType.RightHand : VRCPlayerApi.TrackingDataType.Head);
                Vector3 dir = td.rotation * (vr ? new Vector3(0f, -0.6f, 1f).normalized : Vector3.forward);
                int wt = state.weaponTier;
                if (enemies.TryHit(td.position, dir, wt > 0 ? 3.2f : 2.8f, WeaponMath.Damage(wt), WeaponMath.HunterStagger(wt))) { hitCooldown = 0.45f; holding = false; }
            }
        }

        void Update()
        {
            hitCooldown -= Time.deltaTime;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || world == null || run == null || !run.InMine() || !world.IsReady() || run.IsDowned() || (bag != null && bag.IsOpen()))
            {
                if (highlight != null) highlight.gameObject.SetActive(false);
                if (hud != null) { hud.progressLine = ""; hud.digProgress = -1f; }
                return;
            }
            bool vr = lp.IsUserInVR();
            VRCPlayerApi.TrackingData td = lp.GetTrackingData(vr ? VRCPlayerApi.TrackingDataType.RightHand : VRCPlayerApi.TrackingDataType.Head);
            Vector3 dir = td.rotation * (vr ? new Vector3(0f, -0.6f, 1f).normalized : Vector3.forward);
            // 振りの強さ（VR）：手の速さ。止めていると弱い
            float hs = (td.position - lastHand).magnitude / Mathf.Max(Time.deltaTime, 0.001f);
            lastHand = td.position;
            swing = Mathf.Lerp(swing, Mathf.Clamp01(hs / 2.5f), 0.2f);
            float strength = vr ? swing : 1f;

            RaycastHit hit;
            bool found = Physics.Raycast(td.position, dir, out hit, reach) && hit.collider != null;
            if (found)
            {
                world.ToBlock(hit.point - hit.normal * 0.05f, b3);
                int b = world.BlockAt(b3[0], b3[1], b3[2]);
                if (b == MineGen.AIR || MineGen.IsBorder(b3[0], b3[1], b3[2])) found = false;
            }
            if (!found)
            {
                progress = 0f; tx = -1;
                if (highlight != null) highlight.gameObject.SetActive(false);
                hud.progressLine = ""; hud.digProgress = -1f;
                return;
            }
            if (b3[0] != tx || b3[1] != ty || b3[2] != tz) { tx = b3[0]; ty = b3[1]; tz = b3[2]; progress = 0f; }
            int block = world.BlockAt(tx, ty, tz);
            bool drill = PickaxeMath.IsDrill(state.tier);
            if (drill && holding && state.fuelSeconds <= 0f && state.TakeItem(BackpackMath.ITEM_FUEL)) { state.fuelSeconds = GadgetMath.FUEL_SECONDS; hud.Message("ドリルに燃料を入れた", 1.2f); }
            bool fuel = !drill || state.fuelSeconds > 0f;
            if (drill && holding && fuel) state.fuelSeconds -= Time.deltaTime;
            float secs = PickaxeMath.MineSeconds(state.tier, block, strength, fuel);
            if (highlight != null)
            {
                highlight.gameObject.SetActive(true);
                highlight.position = world.BlockCenter(tx, ty, tz);
                float s = 1.02f + 0.06f * progress;
                highlight.localScale = new Vector3(s, s, s);
            }
            if (secs < 0f)
            {
                hud.progressLine = "<color=#ff6a5a>硬すぎる（" + PlayerState.PickaxeName(state.tier) + " では掘れない）</color>"; hud.digProgress = -1f;
                return;
            }
            if (!holding) { hud.progressLine = PlayerState.IsOre(block) ? PlayerState.OreName(block) : ""; hud.digProgress = -1f; return; }
            progress += Time.deltaTime / Mathf.Max(secs, 0.05f);
            digTick -= Time.deltaTime;
            if (digTick <= 0f && digSource != null && digClip != null)
            {
                digTick = 0.24f;
                digSource.transform.position = world.BlockCenter(tx, ty, tz);
                digSource.pitch = 0.9f + 0.2f * Mathf.Repeat(progress * 7.3f, 1f);
                digSource.PlayOneShot(digClip);
            }
            hud.progressLine = PlayerState.IsOre(block) ? PlayerState.OreName(block) : ""; hud.digProgress = progress;
            if (progress < 1f) return;
            progress = 0f;
            Mined(block, tx, ty, tz);
            // 強化ツルハシ：奥のもう 1 個も
            if (PickaxeMath.BlocksPerHit(state.tier) > 1)
            {
                Vector3 n = world.mineRoot.InverseTransformVector(-hit.normal);   // 根は z を −1 倍しているので、ブロックの向きに直す
                int ax = tx + Mathf.RoundToInt(n.x), ay = ty + Mathf.RoundToInt(n.y), az = tz + Mathf.RoundToInt(n.z);
                int b2 = world.BlockAt(ax, ay, az);
                if (b2 != MineGen.AIR && PickaxeMath.CanMine(state.tier, b2)) Mined(b2, ax, ay, az);
            }
            tx = -1;
        }

        void Mined(int block, int x, int y, int z)
        {
            if (PlayerState.IsOre(block))
            {
                if (!state.AddOre(block))
                {
                    // 入らない鉱石はその場に落ちる（あとで拾える。磁石なら吸い寄せる）
                    if (gadgets != null) gadgets.DropOre(block, world.BlockCenter(x, y, z));
                    hud.Message("バックパックがいっぱい！ 鉱石が落ちた", 2f);
                }
                else { hud.PopOre(block, "+1 " + PlayerState.OreName(block)); hud.SfxOre(); }
            }
            world.Dig(x, y, z);
            if (digSource != null && breakClip != null) { digSource.transform.position = world.BlockCenter(x, y, z); digSource.pitch = 1f; digSource.PlayOneShot(breakClip); }
            if (enemies != null) enemies.Noise(world.BlockCenter(x, y, z), EnemyMath.NOISE_DIG);   // 掘る音でハンターが気づく
        }
    }
}
