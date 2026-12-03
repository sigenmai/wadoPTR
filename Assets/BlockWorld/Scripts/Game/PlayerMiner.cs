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
    /// 道具は自分で出す：デスクトップは 1 でツルハシ・2 で剣（もう一度押すとしまう）。何も持たずに Use してもツルハシが出る。
    ///   VR は右手を腰の右へ持っていって引き金でツルハシ、腰の左（剣の鞘の所）で引き金で剣。同じ所でもう一度引き金でしまう。
    /// 掘り終えたら MineWorld.Dig（全員へ）、鉱石はかたまりになって転がる。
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
        public AudioClip digClip, breakClip, whooshClip, clankClip, oreCrackClip;
        public GoldBat bat;                   // 金のコウモリ（叩けば金鉱石）
        public ParticleSystem chips, sparks;   // 叩くと飛ぶかけら・鉱石の火花（自分の手元だけ）
        public float jackpotChance = 0.04f;    // 鉱石を割ると、まれに大当たり（かたまりが 3 個多く出る）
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
        float vrCooldown, swingPath;
        const float MIN_SWING = 0.3f;
        bool swordOut;
        public const int TOOL_NONE = 0, TOOL_PICK = 1, TOOL_SWORD = 2, TOOL_LASER = 3;
        public LineRenderer laserBeam;          // レーザーの光（無くても動く）
        int drawn = TOOL_NONE;
        bool hintShown;   // 初めて鉱山に入った時、道具を出す操作だけ見せる
        public float hipReach = 0.28f;          // VR：腰のこの距離の中で引き金を引くと出す・しまう
        int shownPick = -1, shownSword = -1;
        public float togetherMul = 2.5f;        // 仲間が近くを同時に叩いていると、この倍の速さで掘れる
        Vector3 lastLeft; bool leftValid; float knockCooldown;

        void Start() { b3 = new int[3]; }

        public override void InputUse(bool value, UdonInputEventArgs args)
        {
            if (args.handType == HandType.LEFT) return;
            VRCPlayerApi lpp = Networking.LocalPlayer;
            if (lpp != null && lpp.GetPickupInHand(VRC_Pickup.PickupHand.Right) != null) { holding = false; return; }   // 鉱石のかたまりを持っている：振らない
            if (bag != null && bag.IsOpen()) { holding = false; return; }
            if (value && run != null && run.InMine())
            {
                VRCPlayerApi lp = Networking.LocalPlayer;
                if (lp != null && lp.IsUserInVR())
                {
                    int hip = HipAt(lp, lp.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position);
                    if (hip != TOOL_NONE) { Draw(hip); holding = false; return; }   // 腰で引き金：出す・しまう（振らない）
                }
                else if (drawn == TOOL_NONE) Draw(TOOL_PICK);   // デスクトップ：何も持たずに押したらツルハシを出す
            }
            holding = value && drawn != TOOL_NONE;
            if (holding && swingT < 0f) { swingT = 0f; impactDone = false; }   // 押した瞬間に振り始める
        }

        /// <summary>VR：手が腰の右（ツルハシ）か左（剣）の近くなら、その道具。どちらでもなければ TOOL_NONE。</summary>
        int HipAt(VRCPlayerApi lp, Vector3 hand)
        {
            VRCPlayerApi.TrackingData head = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            Vector3 hips = lp.GetBonePosition(HumanBodyBones.Hips);
            if (hips == Vector3.zero) hips = head.position + Vector3.down * 0.65f;   // 骨の無いアバター：頭から下
            Vector3 right = head.rotation * Vector3.right; right.y = 0f; right = right.sqrMagnitude > 1e-4f ? right.normalized : Vector3.right;
            if (Vector3.Distance(hand, hips + right * 0.2f) < hipReach) return TOOL_PICK;
            if (Vector3.Distance(hand, hips - right * 0.2f) < hipReach) return TOOL_SWORD;
            if (state.hasLaser && Vector3.Distance(hand, head.position + Vector3.down * 0.35f) < hipReach) return TOOL_LASER;   // 胸の前で引き金：レーザー
            return TOOL_NONE;
        }

        /// <summary>道具を出す（同じ物ならしまう）。剣が無ければ知らせる。</summary>
        public void Draw(int tool)
        {
            if (tool == drawn) drawn = TOOL_NONE;
            else if (tool == TOOL_SWORD && state.weaponTier <= 0) { hud.Deny(); return; }
            else if (tool == TOOL_LASER && !state.hasLaser) { hud.Deny(); return; }
            else
            {
                drawn = tool;
            }
            swingT = -1f; tipValid = false; holding = false;
            PlayWhoosh(Networking.LocalPlayer != null ? Networking.LocalPlayer.GetPosition() + Vector3.up : transform.position);
        }

        bool Drill() { return PickaxeMath.IsDrill(state.tier); }

        void ShowTool(bool on, bool sword)
        {
            if (toolRoot == null) return;
            if (toolRoot.gameObject.activeSelf != on) toolRoot.gameObject.SetActive(on);
            if (!on) return;
            int p = sword ? -1 : Mathf.Clamp(drawn == TOOL_LASER ? PickaxeMath.TIERS - 1 : state.tier, 0, pickModels != null ? pickModels.Length - 1 : 0);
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
            if (laserBeam != null) laserBeam.enabled = false;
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

            // 持つ物：自分で出した物（デスクトップは 1・2、VR は腰で引き金）
            if (!vr)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) Draw(TOOL_PICK);
                if (Input.GetKeyDown(KeyCode.Alpha2)) Draw(TOOL_SWORD);
                if (Input.GetKeyDown(KeyCode.Alpha3)) Draw(TOOL_LASER);
            }
            if (drawn == TOOL_SWORD && state.weaponTier <= 0) drawn = TOOL_NONE;
            if (!hintShown) { hintShown = true; hud.Message(vr ? "腰の右で引き金 ツルハシ / 腰の左で引き金 剣\n左手で壁をたたく 合図" : "1 ツルハシ / 2 剣 / T 合図", 4f); }
            KnockCheck(lp, vr, head);
            bool wantSword = drawn == TOOL_SWORD;
            if (wantSword != swordOut) { swordOut = wantSword; tipValid = false; }
            ShowTool(drawn != TOOL_NONE, swordOut);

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
            bool found = Physics.Raycast(td.position, dir, out hit, drawn == TOOL_LASER ? PickaxeMath.LASER_REACH : reach, MINE_MASK, QueryTriggerInteraction.Ignore) && hit.collider != null;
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
                if (world.Unbreakable(block) || PickaxeMath.MineSeconds(state.tier, block, 1f, true) < 0f)
                    hud.progressLine = "<color=#ff6a5a>✕</color>";
                else hud.progressLine = block == MineGen.HOT_ORE ? "高活性鉱石" : PlayerState.IsOre(block) ? PlayerState.OreName(block) : "";
                hud.digProgress = progress > 0f ? progress : -1f;
            }
            else
            {
                if (highlight != null) highlight.gameObject.SetActive(false);
                hud.progressLine = ""; hud.digProgress = -1f;
            }

            if (laserBeam != null && drawn != TOOL_LASER) laserBeam.enabled = false;
            if (drawn == TOOL_NONE) return;
            if (drawn == TOOL_LASER) { LaserUpdate(found, toolRoot != null ? toolRoot.position : td.position, found ? hit.point : td.position + dir * PickaxeMath.LASER_REACH); return; }
            if (Drill() && !swordOut) { DrillUpdate(found); return; }
            if (vr) VrSwing();
            else DesktopSwing(found, td.position, dir);
        }

        /// <summary>
        /// 合図：VR は左手（素手）で壁をたたく、デスクトップは T で目の前の壁。仲間に壁越しの光と「コン、コン」。
        /// </summary>
        void KnockCheck(VRCPlayerApi lp, bool vr, VRCPlayerApi.TrackingData head)
        {
            knockCooldown -= Time.deltaTime;
            if (gadgets == null) return;
            if (vr)
            {
                Vector3 hand = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position;
                Vector3 rel = hand - lp.GetPosition();   // 体に対する手の速さ（トロッコ・ジップライン・落下・瞬間移動では鳴らない）
                float speed = leftValid ? (rel - lastLeft).magnitude / Mathf.Max(Time.deltaTime, 0.001f) : 0f;
                if (speed > 12f) speed = 0f;   // 一瞬で大きく動いた（体の向きを変えた・瞬間移動）は数えない
                lastLeft = rel; leftValid = true;
                if (knockCooldown > 0f || speed < 1.8f) return;
                world.ToBlock(hand, b3);
                int b = world.BlockAt(b3[0], b3[1], b3[2]);
                if (b == MineGen.AIR || b == MineGen.WATER || b == MineGen.DEEP_WATER || b == MineGen.LAVA) return;
                knockCooldown = 1.5f;
                lp.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, 0.1f, 0.8f, 120f);
                gadgets.Knock(hand);
                return;
            }
            if (knockCooldown > 0f || !Input.GetKeyDown(KeyCode.T)) return;
            RaycastHit hit;
            Vector3 d = head.rotation * Vector3.forward;
            if (!Physics.Raycast(head.position, d, out hit, 12f, MINE_MASK, QueryTriggerInteraction.Ignore)) return;
            knockCooldown = 1.5f;
            gadgets.Knock(hit.point + hit.normal * 0.1f);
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
                if (bat != null && bat.TryHit(origin, dir, 3.2f)) return;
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
            if (speed >= 1.0f) swingPath += d.magnitude; else swingPath = 0f;   // 振りの長さ（小刻みに揺らすだけでは当たらない）
            if (vrCooldown > 0f || speed < 1.6f || swingPath < MIN_SWING || d.sqrMagnitude < 1e-6f) return;
            float power = Mathf.Clamp(speed / 3.5f, 0.5f, 1.6f);   // 速いほど強い
            Vector3 nd = d.normalized;
            int wt = swordOut ? state.weaponTier : 0;
            if (bat != null && bat.TryHit(from - nd * 0.15f, nd, d.magnitude + 0.5f)) { vrCooldown = 0.3f; swingPath = 0f; Haptic(0.7f); return; }
            if (enemies != null && enemies.TryHit(from - nd * 0.15f, nd, d.magnitude + 0.45f, WeaponMath.Damage(wt), swordOut ? WeaponMath.HunterStagger(wt) : 0f))
            {
                vrCooldown = 0.3f; swingPath = 0f; Haptic(0.5f); return;
            }
            RaycastHit hit;
            if (!Physics.Raycast(from - nd * 0.05f, nd, out hit, d.magnitude + 0.15f, MINE_MASK, QueryTriggerInteraction.Ignore) || hit.collider == null) return;
            world.ToBlock(hit.point - hit.normal * 0.05f, b3);
            int b = world.BlockAt(b3[0], b3[1], b3[2]);
            if (b == MineGen.AIR || MineGen.IsBorder(b3[0], b3[1], b3[2])) return;
            vrCooldown = 0.22f; swingPath = 0f;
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
            float secs = world.Unbreakable(block) ? -1f : PickaxeMath.MineSeconds(state.tier, block, 1f, true);   // 迷宮の壁は壊せない
            if (secs < 0f)
            {
                hud.Deny();
                Clank(world.BlockCenter(x, y, z));
                return;
            }
            if (Time.time < state.sharpUntil) power *= PropMath.SHARP_MUL;   // 金床で研いだ
            Vector3 face = FacePoint(x, y, z);
            bool together = gadgets != null && gadgets.MateNear(face);
            if (together) { power *= togetherMul; Burst(sparks, face, 10); }   // 仲間と同じ所を叩く：速く、光る
            if (gadgets != null) gadgets.ReportStrike(face);
            progress += power * swingSeconds / Mathf.Max(secs, 0.05f);
            if (digSource != null && digClip != null)
            {
                digSource.transform.position = face;
                digSource.pitch = (PlayerState.IsOre(block) ? 1.15f : 0.85f) + 0.3f * Mathf.Clamp01(progress) + Random.Range(-0.05f, 0.05f);   // 鉱石は高い音・毎回少しずらす
                digSource.PlayOneShot(digClip, 0.55f);   // 叩く音は控えめ（割れる音・大当たりを目立たせる）
            }
            Burst(chips, face, 5 + Mathf.RoundToInt(power * 3f));
            if (PlayerState.IsOre(block)) Burst(sparks, face, 4);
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
                if (b2 != MineGen.AIR && !MineGen.IsBorder(x + dx, y + dy, z + dz) && !world.Unbreakable(b2) && PickaxeMath.CanMine(state.tier, b2)) Mined(b2, x + dx, y + dy, z + dz);
            }
            tx = -1;
        }

        // ---- 採掘レーザー：押している間、遠くのブロックを焼き切る（高活性鉱石を使う）----
        float laserDeny;
        void LaserUpdate(bool found, Vector3 from, Vector3 to)
        {
            bool on = holding;
            if (laserBeam != null)
            {
                laserBeam.enabled = on;
                if (on) { laserBeam.SetPosition(0, from); laserBeam.SetPosition(1, to); laserBeam.widthMultiplier = 0.035f + 0.015f * Mathf.Sin(Time.time * 40f); }
            }
            if (!on || !found) return;
            int block = world.BlockAt(tx, ty, tz);
            float secs = world.Unbreakable(block) ? -1f : PickaxeMath.LaserSeconds(block);
            if (secs < 0f) return;
            if (state.laserCharge <= 0 && !state.UseHotOre())
            {
                if (laserBeam != null) laserBeam.enabled = false;
                if (Time.time > laserDeny) { laserDeny = Time.time + 1f; hud.Deny(); }   // 高活性鉱石が無い
                return;
            }
            progress += Time.deltaTime / Mathf.Max(secs, 0.05f);
            digTick -= Time.deltaTime;
            if (digTick <= 0f) { digTick = 0.1f; Burst(sparks, to, 2); if (digSource != null && digClip != null) { digSource.transform.position = to; digSource.pitch = 2.0f; digSource.PlayOneShot(digClip, 0.35f); } }
            if (progress < 1f) return;
            progress = 0f;
            state.laserCharge--;
            Mined(block, tx, ty, tz);
            tx = -1;
        }

        // ---- ドリル：押している間ずっと削る（燃料を使う）----
        void DrillUpdate(bool found)
        {
            if (!found || !holding) return;
            int block = world.BlockAt(tx, ty, tz);
            if (world.Unbreakable(block) || PickaxeMath.MineSeconds(state.tier, block, 1f, true) < 0f) return;   // 掘れない所では燃料を使わない
            if (state.fuelSeconds <= 0f && state.TakeItem(BackpackMath.ITEM_FUEL)) { state.fuelSeconds = GadgetMath.FUEL_SECONDS; hud.SfxClick(); }
            bool fuel = state.fuelSeconds > 0f;
            if (fuel) state.fuelSeconds -= Time.deltaTime;
            float secs = world.Unbreakable(block) ? -1f : PickaxeMath.MineSeconds(state.tier, block, 1f, fuel);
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

        /// <summary>ブロックの、自分のほうを向いた面の真ん中（かけらと音を出す所）。</summary>
        Vector3 FacePoint(int x, int y, int z)
        {
            Vector3 c = world.BlockCenter(x, y, z);
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null) return c;
            Vector3 d = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position - c;
            return d.sqrMagnitude > 0.01f ? c + d.normalized * 0.52f : c;
        }

        void Burst(ParticleSystem ps, Vector3 at, int n)
        {
            if (ps == null) return;
            ps.transform.position = at;
            ps.Emit(n);
        }

        void Mined(int block, int x, int y, int z)
        {
            Vector3 face = FacePoint(x, y, z);
            Burst(chips, face, 16);
            if (PlayerState.IsOre(block))
            {
                Burst(sparks, face, 18);
                if (digSource != null && oreCrackClip != null) digSource.PlayOneShot(oreCrackClip, 0.9f);   // 鉱石は「キン」（割れる音より上に）
                // 鉱石は物理のかたまりになって転がる（持って Use でバックパックへ。OreChunk）
                int drop = MineGen.DropOf(block, y);
                if (gadgets != null)
                {
                    for (int k = 0; k < MineGen.DropCount(block); k++) gadgets.DropOre(drop, world.BlockCenter(x, y, z));
                    if (Random.value < jackpotChance)   // 大当たり：まれに鉱脈の芯（かたまりが 3 個多く）
                    {
                        for (int k = 0; k < 3; k++) gadgets.DropOre(drop, world.BlockCenter(x, y, z));
                        Burst(sparks, face, 60); Burst(chips, face, 30);   // 大当たり：文字は出さず、火花の量と音で
                        hud.SfxCoin(); hud.Shake(0.25f);
                    }
                }
                else if (state.AddOre(drop)) { hud.PopOre(drop, "+1 " + PlayerState.OreName(drop)); hud.SfxOre(); }
            }
            world.Dig(x, y, z);
            if (digSource != null && breakClip != null) { digSource.transform.position = world.BlockCenter(x, y, z); digSource.pitch = 1f; digSource.PlayOneShot(breakClip); }
            if (enemies != null) enemies.Noise(world.BlockCenter(x, y, z), EnemyMath.NOISE_DIG);   // 掘る音でハンターが気づく
        }
    }
}
