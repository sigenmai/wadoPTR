using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;

namespace BlockWorld
{
    /// <summary>
    /// 自分が掘る・叩く：手に持ったツルハシ（または剣）を実際に振る。
    ///   VR：右手に持った道具の先が、速く振られてブロック（敵）に当たったら 1 回叩く。速いほど強い。
    ///   デスクトップ：Use を押すと目の前で道具を振り下ろす動き。振り下ろした瞬間に、狙っているブロック（敵）を 1 回叩く。押している間は振り続ける。
    ///   ドリル（段階 9〜）は振らずに、Use を押している間ずっと削る。
    /// 1 回の強さ：振り 1 回（0.45 秒）で PickaxeMath.MineSeconds の 0.45 秒ぶん進む（掘る速さは今までと同じ）。
    /// 近くに敵がいて剣を持っていれば、手の道具が剣に持ち替わる。掘り終えたら MineWorld.Dig（全員へ）、鉱石はかたまりになって転がる。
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
        public AudioClip digClip, breakClip, whooshClip, clankClip;
        public float reach = 4.5f;

        [Header("手に持つ道具（自分の手元だけ）")]
        public Transform toolRoot;             // 握る所が原点
        public GameObject[] pickModels;        // ツルハシの段階ごと
        public GameObject[] swordModels;       // 剣の段階ごと（0 は無し）
        public Vector3 pickTip = new Vector3(0f, 0.60f, 0.70f);    // 道具の根から見た、当たる所（ツルハシの先）
        public Vector3 swordTip = new Vector3(0f, 0.71f, 0f);
        public Vector3 vrGripEuler = new Vector3(50f, 0f, 0f);       // VR の右手に対する道具の向き
        public Vector3 deskOffset = new Vector3(0.36f, -0.42f, 0.40f); // デスクトップ：頭から見た手の位置
        public float swingSeconds = 0.45f;
        const int MINE_MASK = 1;               // 鉱山のブロックの当たり（Default の層）。鉱石のかたまり（Pickup の層）は通り抜ける

        float hitCooldown;
        bool holding;
        int tx = -1, ty = -1, tz = -1;
        float progress;
        int[] b3;
        float digTick;
        // 振り
        float swingT = -1f;      // デスクトップの振りの進み（0〜1、-1 は止まっている）
        bool impactDone;
        Vector3 lastTip; bool tipValid;
        float vrCooldown;
        bool swordOut;
        int shownPick = -1, shownSword = -1;

        void Start() { b3 = new int[3]; }

        public override void InputUse(bool value, UdonInputEventArgs args)
        {
            if (args.handType == HandType.LEFT) return;
            if (bag != null && bag.IsOpen()) { holding = false; return; }
            holding = value;
            if (value && swingT < 0f) { swingT = 0f; impactDone = false; }   // 押した瞬間に振り始める
        }

        bool Drill() { return PickaxeMath.IsDrill(state.tier); }

        void ShowTool(bool on, bool sword)
        {
            if (toolRoot == null) return;
            if (toolRoot.gameObject.activeSelf != on) toolRoot.gameObject.SetActive(on);
            if (!on) return;
            int p = sword ? -1 : Mathf.Clamp(state.tier, 0, pickModels != null ? pickModels.Length - 1 : 0);
            int w = sword ? Mathf.Clamp(state.weaponTier, 0, swordModels != null ? swordModels.Length - 1 : 0) : -1;
            if (p != shownPick && pickModels != null)
            {
                for (int i = 0; i < pickModels.Length; i++) if (pickModels[i] != null) pickModels[i].SetActive(i == p);
                shownPick = p;
            }
            if (w != shownSword && swordModels != null)
            {
                for (int i = 0; i < swordModels.Length; i++) if (swordModels[i] != null) swordModels[i].SetActive(i == w);
                shownSword = w;
            }
        }

        void Hide()
        {
            ShowTool(false, false);
            if (highlight != null) highlight.gameObject.SetActive(false);
            if (hud != null) { hud.progressLine = ""; hud.digProgress = -1f; }
            swingT = -1f; tipValid = false;
        }

        void Update()
        {
            hitCooldown -= Time.deltaTime; vrCooldown -= Time.deltaTime;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || world == null || run == null || state == null || !run.InMine() || !world.IsReady() || run.IsDowned() || (bag != null && bag.IsOpen()))
            {
                Hide(); return;
            }
            bool vr = lp.IsUserInVR();
            VRCPlayerApi.TrackingData head = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            VRCPlayerApi.TrackingData td = vr ? lp.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand) : head;
            Vector3 dir = td.rotation * (vr ? new Vector3(0f, -0.6f, 1f).normalized : Vector3.forward);

            // 持つ物：剣があって、敵が 5m 以内なら剣
            bool wantSword = state.weaponTier > 0 && enemies != null && enemies.NearestDistance(head.position) < 5f;
            if (wantSword != swordOut) { swordOut = wantSword; tipValid = false; }
            ShowTool(true, swordOut);

            // 道具を手（VR）・目の前（デスクトップ）に置く
            float swingAngle = 0f;
            if (!vr && swingT >= 0f)
            {
                // 振り上げ（0〜0.45）→ 振り下ろし（0.45〜0.6）→ 戻り
                float t = swingT;
                swingAngle = t < 0.45f ? Mathf.Lerp(0f, -55f, t / 0.45f) : t < 0.6f ? Mathf.Lerp(-55f, 75f, (t - 0.45f) / 0.15f) : Mathf.Lerp(75f, 0f, (t - 0.6f) / 0.4f);
            }
            if (toolRoot != null)
            {
                if (vr) toolRoot.SetPositionAndRotation(td.position, td.rotation * Quaternion.Euler(vrGripEuler));
                else toolRoot.SetPositionAndRotation(head.position + head.rotation * deskOffset, head.rotation * Quaternion.Euler(swingAngle + 15f, -15f, -20f));
            }

            // 狙っているブロック（枠と、デスクトップの当たる所）
            RaycastHit hit;
            bool found = Physics.Raycast(td.position, dir, out hit, reach, MINE_MASK, QueryTriggerInteraction.Ignore) && hit.collider != null;
            if (found)
            {
                world.ToBlock(hit.point - hit.normal * 0.05f, b3);
                int b = world.BlockAt(b3[0], b3[1], b3[2]);
                if (b == MineGen.AIR || MineGen.IsBorder(b3[0], b3[1], b3[2])) found = false;
            }
            if (found)
            {
                if (b3[0] != tx || b3[1] != ty || b3[2] != tz) { tx = b3[0]; ty = b3[1]; tz = b3[2]; progress = 0f; }
                int block = world.BlockAt(tx, ty, tz);
                if (highlight != null)
                {
                    highlight.gameObject.SetActive(true);
                    highlight.position = world.BlockCenter(tx, ty, tz);
                    float s = 1.02f + 0.06f * progress;
                    highlight.localScale = new Vector3(s, s, s);
                }
                if (PickaxeMath.MineSeconds(state.tier, block, 1f, true) < 0f)
                    hud.progressLine = "<color=#ff6a5a>硬すぎる（" + PlayerState.PickaxeName(state.tier) + " では掘れない）</color>";
                else hud.progressLine = PlayerState.IsOre(block) ? PlayerState.OreName(block) : "";
                hud.digProgress = progress > 0f ? progress : -1f;
            }
            else
            {
                if (highlight != null) highlight.gameObject.SetActive(false);
                hud.progressLine = ""; hud.digProgress = -1f;
            }

            if (Drill() && !swordOut) { DrillUpdate(found); return; }
            if (vr) VrSwing();
            else DesktopSwing(found, td.position, dir);
        }

        // ---- デスクトップ：振る動き。振り下ろした瞬間に 1 回叩く ----
        void DesktopSwing(bool found, Vector3 origin, Vector3 dir)
        {
            if (swingT < 0f) return;
            float before = swingT;
            swingT += Time.deltaTime / swingSeconds;
            if (!impactDone && before < 0.55f && swingT >= 0.55f)
            {
                impactDone = true;
                PlayWhoosh(origin + dir * 0.6f);
                // 敵が先
                int wt = swordOut ? state.weaponTier : 0;
                bool hitEnemy = enemies != null && enemies.TryHit(origin, dir, swordOut ? 3.2f : 2.8f, WeaponMath.Damage(wt), swordOut ? WeaponMath.HunterStagger(wt) : 0f);
                if (!hitEnemy && found && !swordOut) Strike(tx, ty, tz, 1f);
                else if (!hitEnemy && found && swordOut) Clank(world.BlockCenter(tx, ty, tz));
            }
            if (swingT >= 1f)
            {
                if (holding) { swingT = 0f; impactDone = false; }   // 押している間は振り続ける
                else swingT = -1f;
            }
        }

        // ---- VR：道具の先の動き。速く振ってブロック（敵）を通ったら 1 回叩く ----
        void VrSwing()
        {
            if (toolRoot == null) return;
            Vector3 tip = toolRoot.TransformPoint(swordOut ? swordTip : pickTip);
            if (!tipValid) { lastTip = tip; tipValid = true; return; }
            Vector3 d = tip - lastTip;
            float speed = d.magnitude / Mathf.Max(Time.deltaTime, 0.001f);
            Vector3 from = lastTip;
            lastTip = tip;
            if (vrCooldown > 0f || speed < 1.6f || d.sqrMagnitude < 1e-6f) return;
            float power = Mathf.Clamp(speed / 3.5f, 0.5f, 1.6f);   // 速いほど強い
            Vector3 nd = d.normalized;
            int wt = swordOut ? state.weaponTier : 0;
            if (enemies != null && enemies.TryHit(from - nd * 0.15f, nd, d.magnitude + 0.45f, WeaponMath.Damage(wt), swordOut ? WeaponMath.HunterStagger(wt) : 0f))
            {
                vrCooldown = 0.3f; Haptic(0.5f); return;
            }
            RaycastHit hit;
            if (!Physics.Raycast(from - nd * 0.05f, nd, out hit, d.magnitude + 0.15f, MINE_MASK, QueryTriggerInteraction.Ignore) || hit.collider == null) return;
            world.ToBlock(hit.point - hit.normal * 0.05f, b3);
            int b = world.BlockAt(b3[0], b3[1], b3[2]);
            if (b == MineGen.AIR || MineGen.IsBorder(b3[0], b3[1], b3[2])) return;
            vrCooldown = 0.22f;
            if (swordOut) { Clank(hit.point); Haptic(0.3f); return; }
            if (b3[0] != tx || b3[1] != ty || b3[2] != tz) { tx = b3[0]; ty = b3[1]; tz = b3[2]; progress = 0f; }
            Strike(tx, ty, tz, power);
            Haptic(0.25f + 0.25f * power);
        }

        void Haptic(float amp)
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null) lp.PlayHapticEventInHand(VRC_Pickup.PickupHand.Right, 0.06f, amp, 180f);
        }

        void PlayWhoosh(Vector3 at)
        {
            if (digSource == null || whooshClip == null) return;
            digSource.transform.position = at; digSource.pitch = 0.95f + Random.Range(0f, 0.15f); digSource.PlayOneShot(whooshClip, 0.5f);
        }

        void Clank(Vector3 at)
        {
            if (digSource == null) return;
            AudioClip c = clankClip != null ? clankClip : digClip;
            if (c == null) return;
            digSource.transform.position = at; digSource.pitch = 1.3f; digSource.PlayOneShot(c);
        }

        /// <summary>ブロックを 1 回叩く。power 1 で振り 1 回ぶん（swingSeconds 秒ぶん掘り進む）。</summary>
        void Strike(int x, int y, int z, float power)
        {
            int block = world.BlockAt(x, y, z);
            float secs = PickaxeMath.MineSeconds(state.tier, block, 1f, true);
            if (secs < 0f)
            {
                hud.Message("<color=#ff6a5a>硬すぎる！（" + PlayerState.PickaxeName(state.tier) + " では掘れない）</color>", 1.2f);
                Clank(world.BlockCenter(x, y, z));
                return;
            }
            if (Time.time < state.sharpUntil) power *= PropMath.SHARP_MUL;   // 金床で研いだ
            progress += power * swingSeconds / Mathf.Max(secs, 0.05f);
            if (digSource != null && digClip != null)
            {
                digSource.transform.position = world.BlockCenter(x, y, z);
                digSource.pitch = 0.85f + 0.3f * Mathf.Clamp01(progress);
                digSource.PlayOneShot(digClip);
            }
            if (progress < 1f) return;
            progress = 0f;
            BreakWithExtra(block, x, y, z);
        }

        void BreakWithExtra(int block, int x, int y, int z)
        {
            Mined(block, x, y, z);
            // 強化ツルハシ：奥のもう 1 個も（叩いた向きの奥）
            if (PickaxeMath.BlocksPerHit(state.tier) > 1)
            {
                VRCPlayerApi lp = Networking.LocalPlayer;
                Vector3 from = lp != null ? lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position : world.BlockCenter(x, y, z);
                Vector3 n = world.mineRoot.InverseTransformVector((world.BlockCenter(x, y, z) - from).normalized);   // 根は z を −1 倍しているので、ブロックの向きに直す
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                int dx = 0, dy = 0, dz = 0;
                if (ax >= ay && ax >= az) dx = n.x > 0f ? 1 : -1; else if (ay >= az) dy = n.y > 0f ? 1 : -1; else dz = n.z > 0f ? 1 : -1;
                int b2 = world.BlockAt(x + dx, y + dy, z + dz);
                if (b2 != MineGen.AIR && !MineGen.IsBorder(x + dx, y + dy, z + dz) && PickaxeMath.CanMine(state.tier, b2)) Mined(b2, x + dx, y + dy, z + dz);
            }
            tx = -1;
        }

        // ---- ドリル：押している間ずっと削る（燃料を使う）----
        void DrillUpdate(bool found)
        {
            if (!found || !holding) return;
            int block = world.BlockAt(tx, ty, tz);
            if (state.fuelSeconds <= 0f && state.TakeItem(BackpackMath.ITEM_FUEL)) { state.fuelSeconds = GadgetMath.FUEL_SECONDS; hud.Message("ドリルに燃料を入れた", 1.2f); }
            bool fuel = state.fuelSeconds > 0f;
            if (fuel) state.fuelSeconds -= Time.deltaTime;
            float secs = PickaxeMath.MineSeconds(state.tier, block, 1f, fuel);
            if (secs < 0f) return;
            progress += Time.deltaTime / Mathf.Max(secs, 0.05f);
            digTick -= Time.deltaTime;
            if (digTick <= 0f && digSource != null && digClip != null)
            {
                digTick = 0.12f;
                digSource.transform.position = world.BlockCenter(tx, ty, tz);
                digSource.pitch = 1.4f + 0.2f * Mathf.Repeat(progress * 7.3f, 1f);
                digSource.PlayOneShot(digClip, 0.6f);
            }
            if (toolRoot != null) toolRoot.position += Random.insideUnitSphere * 0.004f;   // ドリルの震え
            if (progress < 1f) return;
            progress = 0f;
            BreakWithExtra(block, tx, ty, tz);
        }

        void Mined(int block, int x, int y, int z)
        {
            if (PlayerState.IsOre(block))
            {
                // 鉱石は物理のかたまりになって転がる（持って Use でバックパックへ。OreChunk）
                if (gadgets != null) gadgets.DropOre(block, world.BlockCenter(x, y, z));
                else if (state.AddOre(block)) { hud.PopOre(block, "+1 " + PlayerState.OreName(block)); hud.SfxOre(); }
            }
            world.Dig(x, y, z);
            if (digSource != null && breakClip != null) { digSource.transform.position = world.BlockCenter(x, y, z); digSource.pitch = 1f; digSource.PlayOneShot(breakClip); }
            if (enemies != null) enemies.Noise(world.BlockCenter(x, y, z), EnemyMath.NOISE_DIG);   // 掘る音でハンターが気づく
        }
    }
}
