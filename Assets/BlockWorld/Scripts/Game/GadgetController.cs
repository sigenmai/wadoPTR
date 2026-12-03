using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common;
using VRC.Udon.Common.Interfaces;

namespace BlockWorld
{
    /// <summary>
    /// 鉱山で道具を使う（設計書「5. 持ち込める物」）とモジュールの効き目。
    /// 選ぶ：デスクトップ Q／VR 左手のグリップ。使う：デスクトップ F／VR 左手の引き金。
    /// 置く物（目印の石・ジャンプパッド・ジップライン・はしご・松明・支え木・爆薬・煙玉）は、置いた人がネットワークのイベントで全員へ知らせ、
    /// 全員の手元で同じプールから出す。効き目（跳ねる・登る・滑る・照らす）は、それぞれの手元で自分の体だけに効かせる。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class GadgetController : UdonSharpBehaviour
    {
        public MineWorld world;
        public PlayerState state;
        public RunController run;
        public EnemyManager enemies;
        public Hud hud;

        [Header("置く物のプール（全員の手元に同じ数）")]
        public Transform[] markers;      // 4 色 × 5（色 = 番号 / 5）
        public Transform[] pads;
        public Transform[] zipPosts;     // 2 本で 1 組
        public Transform[] zipRopes;     // 組ごとの縄（長さ 1 の箱を伸ばす）
        public Transform[] ladders;
        public Transform[] torches;
        public Transform[] supports;
        public Transform[] bombs;
        public Transform[] smokes;
        public Transform hookRope;       // 自分のフックの縄（自分にだけ見える）
        public Transform[] nuggets;      // 掘って出た鉱石・落とした物のかたまり（物理で転がる。自分の手元だけ。OreChunk）
        public VRC_Pickup[] nuggetPickups;
        public Rigidbody[] nuggetBodies;
        public MeshFilter[] nuggetFilters;
        public MeshRenderer[] nuggetRenderers;
        public Mesh[] oreChunkMeshes;
        public Material[] oreChunkMats;  // 鉱石ごとの形のモデルの材質（無ければ oreChunkMat）    // 鉱石ごとの小さなブロック（ブロックのアトラス）
        public Mesh itemChunkMesh;       // 鉱石でない物（道具の袋）
        public Material oreChunkMat, itemChunkMat;
        public Mesh[] itemChunkMeshes;   // 物の種類ごとの見た目（部品・道具。無ければ itemChunkMesh）
        public Material[] itemChunkMats;
        public int partsPerRun = 14;     // 1 回の潜りで鉱山に落ちている部品の数の上限
        bool partsPending;
        public Transform[] detectorGlows;// 探知機の壁越しの光（自分の手元だけ）
        public AudioSource useSound, blastSound;
        [Header("協力：合図と、仲間と同じ所を叩く")]
        public Transform[] pings;        // 合図の光（壁越しに見える。8 秒で消える）
        public AudioSource pingSound;    // 合図の「コン、コン」（遠くまで届く）
        public AudioSource togetherSound;
        int nPing; float[] pingUntil;
        Vector3[] mateHit = new Vector3[8]; float[] mateHitAt = new float[] { -100f, -100f, -100f, -100f, -100f, -100f, -100f, -100f }; int mateN;
        float strikeSent, togetherPlayed;

        int selected = -1;               // 選んでいる道具の種類（-1 = 無し）
        int nMarker, nPad, nZip, nLadder, nTorch, nSupport, nBomb, nSmoke, nNugget;
        float[] bombTimer; Vector3[] bombPos; int[] bombOwner;
        float[] smokeTimer;
        Vector3[] zipA, zipB;
        int[] nuggetOre, nuggetKind, nuggetCount;
        float[] nuggetReady;
        public BackpackView bag;           // 開いている間は道具を使わない
        Vector3 pendingZip; bool zipStarted;
        bool hooking; Vector3 hookTo; float hookTime;
        int riding = -1; float rideT; float rideDir;
        float climbInput;
        float detectorTimer;
        int[] q3 = new int[3];

        void Start()
        {
            bombTimer = new float[Len(bombs)]; bombPos = new Vector3[Len(bombs)]; bombOwner = new int[Len(bombs)];
            smokeTimer = new float[Len(smokes)];
            zipA = new Vector3[Len(zipRopes)]; zipB = new Vector3[Len(zipRopes)];
            nuggetOre = new int[Len(nuggets)]; nuggetKind = new int[Len(nuggets)]; nuggetCount = new int[Len(nuggets)]; nuggetReady = new float[Len(nuggets)];
            for (int i = 0; i < bombTimer.Length; i++) bombTimer[i] = -1f;
            HideAll();
        }

        static int Len(Transform[] a) { return a == null ? 0 : a.Length; }
        static void Hide(Transform[] a) { if (a == null) return; for (int i = 0; i < a.Length; i++) if (a[i] != null) a[i].gameObject.SetActive(false); }

        /// <summary>新しい潜りの前に、置いた物を全部片付ける（RunController から）。</summary>
        /// <summary>鉱山に着いた：手に持っていた・転がっていた鉱石のかたまりは倉庫へ（持ち込みでノルマを満たせないように）。送った数を返す。</summary>
        public int ChunksToStorage()
        {
            int n = 0;
            if (nuggets == null || nuggetOre == null) return 0;
            for (int k = 0; k < nuggets.Length; k++)
            {
                if (nuggets[k] == null || !nuggets[k].gameObject.activeSelf) continue;
                int ore = nuggetOre[k], kind = nuggetKind[k], c = nuggetCount[k];
                nuggetOre[k] = 0; nuggetCount[k] = 0;   // 先に空にする（Drop で OnDrop → バックパックへ二重に入らないように）
                if (nuggetPickups != null && k < nuggetPickups.Length && nuggetPickups[k] != null) nuggetPickups[k].Drop();
                nuggets[k].gameObject.SetActive(false);
                if (ore != 0) { state.storage[ore] += c; n += c; }
                else for (int j = 0; j < c; j++) state.AddItem(kind);   // 道具はバックパックへ戻す
            }
            if (n > 0) state.SaveNow();
            return n;
        }

        public void HideAll()
        {
            if (nuggetPickups != null) for (int k = 0; k < nuggetPickups.Length; k++) if (nuggetPickups[k] != null && nuggetPickups[k].IsHeld) nuggetPickups[k].Drop();
            Hide(nuggets);
            HidePlaced();
        }

        /// <summary>鉱山に置いた物だけ消す（拠点で落とした・持っている鉱石のかたまりは消さない）。</summary>
        public void HidePlaced()
        {
            Hide(pings); Hide(markers); Hide(pads); Hide(zipPosts); Hide(zipRopes); Hide(ladders); Hide(torches); Hide(supports); Hide(bombs); Hide(smokes); Hide(detectorGlows);
            if (hookRope != null) hookRope.gameObject.SetActive(false);
            nMarker = nPad = nZip = nLadder = nTorch = nSupport = nBomb = nSmoke = nNugget = 0;
            partsPending = true;   // 鉱山ができたら部品を落とす
            if (bombTimer != null) for (int i = 0; i < bombTimer.Length; i++) bombTimer[i] = -1f;
            if (zipA != null) for (int i = 0; i < zipA.Length; i++) { zipA[i] = Vector3.zero; zipB[i] = Vector3.zero; }
            riding = -1; hooking = false; zipStarted = false;
        }

        // ---- 入力 ----
        public override void InputUse(bool value, UdonInputEventArgs args)
        {
            if (args.handType != HandType.LEFT || !value) return;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || !lp.IsUserInVR()) return;
            if (bag != null && bag.IsOpen()) return;
            UseSelected();
        }

        public override void InputGrab(bool value, UdonInputEventArgs args)
        {
            if (args.handType != HandType.LEFT || !value) return;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || !lp.IsUserInVR() || run == null || !run.InMine()) return;
            if (bag != null && (bag.IsOpen() || bag.ReachingBack())) return;   // 肩の後ろへ手を回したらバックパックを開く方
            Cycle();
        }

        public override void InputMoveVertical(float value, UdonInputEventArgs args) { climbInput = value; }

        /// <summary>ホットバーの次のマスへ（空のマスは飛ばす）。</summary>
        void Cycle()
        {
            state.RefreshHotbar();
            for (int k = 1; k <= 3; k++)
            {
                int i = (state.hotSel + k) % 3;
                if (state.hotbar[i] >= 0) { state.hotSel = i; selected = state.hotbar[i]; hud.SfxClick(); return; }   // スロットがはねて替わるのが見える
            }
            selected = -1;
            hud.Deny();
        }

        float hotTimer;

        void Update()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || world == null || run == null) return;
            bool inMine = run.InMine() && world.IsReady();
            UpdatePings();
            if (inMine && partsPending) SpawnParts();
            if (inMine && !lp.IsUserInVR() && (bag == null || !bag.IsOpen()))
            {
                if (Input.GetKeyDown(KeyCode.Q)) Cycle();
                if (Input.GetKeyDown(KeyCode.F)) UseSelected();
            }
            hotTimer -= Time.deltaTime;
            if (hotTimer <= 0f) { hotTimer = 0.25f; state.RefreshHotbar(); }   // 買った・拾った道具はすぐホットバーに出る
            if (!(selected == BackpackMath.ITEM_ZIPLINE && zipStarted)) selected = state.hotbar[state.hotSel];
            Vector3 me = lp.GetPosition();
            UpdateBombs();
            UpdateSmokes();
            if (!inMine) { riding = -1; hooking = false; if (hookRope != null && hookRope.gameObject.activeSelf) hookRope.gameObject.SetActive(false); return; }
            // フック
            if (hooking)
            {
                hookTime += Time.deltaTime;
                Vector3 d = hookTo - me;
                if (d.magnitude < 1.3f || hookTime > 2.5f) { hooking = false; lp.SetVelocity(Vector3.up * 2f); if (hookRope != null) hookRope.gameObject.SetActive(false); }
                else
                {
                    lp.SetVelocity(d.normalized * GadgetMath.HOOK_PULL_SPEED);
                    if (hookRope != null) Stretch(hookRope, me + Vector3.up * 1.2f, hookTo);
                }
            }
            // ジャンプパッド
            for (int i = 0; i < nPad && i < Len(pads); i++)
            {
                Vector3 p = pads[i].position, d = me - p;
                if (Mathf.Abs(d.y) < 0.5f && new Vector2(d.x, d.z).magnitude < 0.9f && lp.IsPlayerGrounded())
                {
                    Vector3 v = lp.GetVelocity(); v.y = GadgetMath.PadVelocity();
                    lp.SetVelocity(v);
                    if (useSound != null) { useSound.transform.position = p; useSound.Play(); }
                }
            }
            // はしご（前に進む入力で登る）
            for (int i = 0; i < nLadder && i < Len(ladders); i++)
            {
                Transform l = ladders[i];
                Vector3 d = me - l.position;
                if (new Vector2(d.x, d.z).magnitude < 0.9f && d.y > -0.3f && d.y < GadgetMath.LADDER_STEPS * 0.375f + 0.6f && climbInput > 0.3f)
                    lp.SetVelocity(new Vector3(0f, GadgetMath.LADDER_CLIMB, 0f) + l.forward * 0.6f);   // はしごの +Z は壁の方：壁へ寄せながら登る
            }
            // ジップライン
            if (riding >= 0) Ride(lp, me);
            // 磁石・探知機
            PickUp(me, state.HasModule(BackpackMath.MOD_MAGNET));
            detectorTimer -= Time.deltaTime;
            if (detectorTimer <= 0f) { detectorTimer = 1.5f; Detector(me, state.HasModule(BackpackMath.MOD_DETECTOR)); }
        }

        // ---- 使う ----
        RaycastHit aimHit;   // Aim の結果（U# は自分のメソッドで out を使えない）

        bool Aim(float range)
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            bool vr = lp.IsUserInVR();
            VRCPlayerApi.TrackingData td = lp.GetTrackingData(vr ? VRCPlayerApi.TrackingDataType.LeftHand : VRCPlayerApi.TrackingDataType.Head);
            Vector3 dir = td.rotation * (vr ? new Vector3(0f, -0.4f, 1f).normalized : Vector3.forward);
            return Physics.Raycast(td.position, dir, out aimHit, range);
        }

        public void UseSelected()
        {
            if (run == null || !run.InMine() || run.IsDowned()) return;
            VRCPlayerApi lp = Networking.LocalPlayer;
            Vector3 me = lp.GetPosition();
            // ジップラインにつかまる（道具を選んでいなくても、縄のそばなら）
            if (riding >= 0) { riding = -1; return; }
            int near = NearestZip(me);
            if (near >= 0 && selected != BackpackMath.ITEM_ZIPLINE) { StartRide(near, me); return; }
            if (selected < 0) { Cycle(); if (selected < 0) return; }
            int k = selected;
            if (k == BackpackMath.ITEM_FOOD && run.HasRestriction(RunRules.R_NO_FOOD)) { hud.Deny(); return; }
            if (k == BackpackMath.ITEM_TORCH && run.HasRestriction(RunRules.R_NO_TORCH)) { hud.Deny(); return; }
            if (k == BackpackMath.ITEM_FOOD) { if (state.TakeItem(k)) { run.Heal(GadgetMath.FOOD_HEAL); hud.SfxOre(); } return; }
            if (k == BackpackMath.ITEM_WHISTLE)
            {
                if (run.HasRestriction(RunRules.R_NO_WHISTLE)) { hud.Deny(); return; }
                if (!run.QuotaDone()) { if (!run.CallCart()) hud.Deny(); return; }   // ノルマ前：トロッコを呼ぶ（ノルマが上がる）
                if (run.world != null && run.world.season == MapCycle.S_COLLAPSE) { hud.Deny(); return; }   // 崩落：脱出地点まで歩く
                if (state.TakeItem(k)) run.ReturnToLobby();
                return;
            }
            if (k == BackpackMath.ITEM_FUEL) { hud.Deny(); return; }
            if (k == BackpackMath.ITEM_HOOK)
            {
                if (!Aim(GadgetMath.HOOK_RANGE)) { hud.Deny(); return; }
                hooking = true; hookTo = aimHit.point + aimHit.normal * 0.6f; hookTime = 0f;
                if (hookRope != null) hookRope.gameObject.SetActive(true);
                return;   // 何度でも使える
            }
            if (k == BackpackMath.ITEM_SMOKE)
            {
                Vector3 at = Aim(8f) ? aimHit.point : me + lp.GetRotation() * Vector3.forward * 6f;
                if (state.TakeItem(k)) SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetSmoke), at);
                return;
            }
            if (!Aim(6f)) { hud.Deny(); return; }
            Vector3 pt = aimHit.point; Vector3 n = aimHit.normal;
            bool floor = n.y > 0.7f, wall = Mathf.Abs(n.y) < 0.3f;
            if (k == BackpackMath.ITEM_MARKER) { if (state.TakeItem(k)) SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetMarker), pt + n * 0.02f, nMarker); return; }
            if (k == BackpackMath.ITEM_TORCH) { if (state.TakeItem(k)) SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetTorch), pt + n * 0.05f); return; }
            if (k == BackpackMath.ITEM_BOMB) { if (state.TakeItem(k)) SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetBomb), pt + n * 0.05f, lp.playerId, world.currentSeed); return; }
            if (k == BackpackMath.ITEM_JUMPPAD)
            {
                if (!floor) { hud.Deny(); return; }
                if (state.TakeItem(k)) SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetPad), pt);
                return;
            }
            if (k == BackpackMath.ITEM_SUPPORT)
            {
                if (!floor) { hud.Deny(); return; }
                if (state.TakeItem(k)) SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetSupport), pt);
                return;
            }
            if (k == BackpackMath.ITEM_LADDER)
            {
                if (!wall) { hud.Deny(); return; }
                float yaw = Mathf.Atan2(-n.x, -n.z) * Mathf.Rad2Deg;   // はしごの「壁 = +Z」を壁の方へ
                Vector3 foot = pt + n * 0.1f; foot.y = Mathf.Floor(foot.y - world.mineRoot.position.y + 0.001f) + world.mineRoot.position.y;
                if (state.TakeItem(k)) SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetLadder), foot, yaw);
                return;
            }
            if (k == BackpackMath.ITEM_ZIPLINE)
            {
                if (!floor) { hud.Deny(); return; }
                if (!zipStarted) { pendingZip = pt; zipStarted = true; hud.SfxClick(); return; }
                float len = Vector3.Distance(pendingZip, pt);
                if (len > GadgetMath.ZIP_MAX) { hud.Deny(); return; }
                if (len < 3f) { hud.Deny(); return; }
                if (Physics.Linecast(pendingZip + Vector3.up * 1.9f, pt + Vector3.up * 1.9f)) { hud.Deny(); return; }
                if (state.TakeItem(k)) { SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetZip), pendingZip, pt); zipStarted = false; }
                return;
            }
        }

        // ---- 置く（全員）----
        // ---- 協力 ----
        /// <summary>壁を叩いた合図（全員に、その場所の光と音）。</summary>
        public void Knock(Vector3 at) { SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetKnock), at); }

        [NetworkCallable(4)]
        public void NetKnock(Vector3 at)
        {
            if (pings == null || pings.Length == 0) return;
            if (pingUntil == null) pingUntil = new float[pings.Length];
            int k = nPing % pings.Length; nPing++;
            Transform t = Next(pings, k); if (t == null) return; t.position = at; pingUntil[k] = Time.time + 8f;
            if (pingSound != null) { pingSound.transform.position = at; pingSound.Play(); }
        }

        /// <summary>自分が叩いた所を仲間へ知らせる（0.3 秒に 1 回まで）。</summary>
        public void ReportStrike(Vector3 at)
        {
            if (Time.time - strikeSent < 0.3f) return;
            strikeSent = Time.time;
            int pid = Networking.LocalPlayer != null ? Networking.LocalPlayer.playerId : 0;
            SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(NetStrike), at, pid);
        }

        [NetworkCallable(20)]
        public void NetStrike(Vector3 at, int playerId)
        {
            int k = mateN % mateHit.Length; mateN++;
            mateHit[k] = at; mateHitAt[k] = Time.time;
        }

        /// <summary>仲間がこの 1.2 秒に、同じブロックを叩いていたか（いっしょに掘ると速い）。音は 0.5 秒に 1 回。</summary>
        public bool MateNear(Vector3 at)
        {
            for (int k = 0; k < mateHit.Length; k++)
                if (Time.time - mateHitAt[k] < 1.2f && Vector3.Distance(mateHit[k], at) < 1.3f)   // 同じブロック（の面）を叩いたときだけ
                {
                    if (togetherSound != null && Time.time - togetherPlayed > 0.5f) { togetherPlayed = Time.time; togetherSound.transform.position = at; togetherSound.pitch = 1f + 0.08f * (mateN % 4); togetherSound.Play(); }
                    return true;
                }
            return false;
        }

        void UpdatePings()
        {
            if (pings == null || pingUntil == null) return;
            for (int k = 0; k < pings.Length; k++)
            {
                if (pings[k] == null || !pings[k].gameObject.activeSelf) continue;
                float left = pingUntil[k] - Time.time;
                if (left <= 0f) { pings[k].gameObject.SetActive(false); continue; }
                float pop = Mathf.Clamp01((8f - left) / 0.25f);
                pings[k].localScale = Vector3.one * (pop * (1f + 0.15f * Mathf.Sin(Time.time * 8f)) * Mathf.Clamp01(left / 0.6f + 0.3f));
            }
        }

        Transform Next(Transform[] pool, int n)
        {
            if (pool == null || pool.Length == 0) return null;
            Transform t = pool[n % pool.Length];
            if (t == null) return null;
            t.gameObject.SetActive(true);
            return t;
        }

        [NetworkCallable(10)]
        public void NetMarker(Vector3 at, int index)
        {
            // 色は置いた順に 赤・青・緑・黄（プールは色ごとに 5 個）
            if (markers == null || markers.Length == 0) return;
            int per = markers.Length / 4;
            int color = index % 4, k = (index / 4) % Mathf.Max(1, per);
            Transform t = markers[color * per + k];
            t.gameObject.SetActive(true); t.position = at; t.rotation = Quaternion.identity;
            nMarker++;
        }

        [NetworkCallable(5)]
        public void NetPad(Vector3 at) { Transform t = Next(pads, nPad); if (t == null) return; t.position = at; t.rotation = Quaternion.identity; nPad = Mathf.Min(nPad + 1, pads.Length); Click(at); }

        [NetworkCallable(5)]
        public void NetSupport(Vector3 at) { Transform t = Next(supports, nSupport); if (t == null) return; t.position = at; t.rotation = Quaternion.identity; nSupport = Mathf.Min(nSupport + 1, supports.Length); Click(at); }

        /// <summary>火虫が松明を食べた（全員の手元で消す）。</summary>
        [NetworkCallable(10)]
        public void NetTorchOut(int k, Vector3 at) { if (torches == null) return; for (int j = 0; j < torches.Length; j++) if (torches[j] != null && torches[j].gameObject.activeSelf && Vector3.Distance(torches[j].position, at) < 0.6f) torches[j].gameObject.SetActive(false); }   // 番号ではなく場所で（人によって番号がちがう）

        [NetworkCallable(10)]
        public void NetTorch(Vector3 at) { Transform t = Next(torches, nTorch); if (t == null) return; t.position = at; t.rotation = Quaternion.identity; nTorch++; }

        [NetworkCallable(5)]
        public void NetLadder(Vector3 foot, float yaw) { Transform t = Next(ladders, nLadder); if (t == null) return; t.position = foot; t.rotation = Quaternion.Euler(0f, yaw, 0f); nLadder = Mathf.Min(nLadder + 1, ladders.Length); Click(foot); }

        [NetworkCallable(5)]
        public void NetZip(Vector3 a, Vector3 b)
        {
            if (zipRopes == null || zipRopes.Length == 0) return;
            int k = nZip % zipRopes.Length;
            zipA[k] = a + Vector3.up * 1.85f; zipB[k] = b + Vector3.up * 1.85f;
            Transform pa = zipPosts[k * 2], pb = zipPosts[k * 2 + 1];
            pa.gameObject.SetActive(true); pb.gameObject.SetActive(true);
            pa.position = a; pb.position = b;
            Vector3 d = b - a; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) { pa.rotation = Quaternion.LookRotation(d); pb.rotation = Quaternion.LookRotation(-d); }
            zipRopes[k].gameObject.SetActive(true);
            Stretch(zipRopes[k], zipA[k], zipB[k]);
            nZip++;
            Click(a);
        }

        [NetworkCallable(5)]
        public void NetBomb(Vector3 at, int owner, int seed)
        {
            if (bombs == null || bombs.Length == 0) return;
            if (world == null || seed != world.currentSeed) return;   // ちがう鉱山（拠点で先に作っている次の鉱山）には穴をあけない
            int k = nBomb % bombs.Length;
            Transform t = bombs[k]; t.gameObject.SetActive(true); t.position = at;
            bombTimer[k] = GadgetMath.BOMB_FUSE; bombPos[k] = at; bombOwner[k] = owner;
            nBomb++;
        }

        [NetworkCallable(5)]
        public void NetSmoke(Vector3 at)
        {
            if (smokes == null || smokes.Length == 0) return;
            int k = nSmoke % smokes.Length;
            Transform t = smokes[k]; t.gameObject.SetActive(true); t.position = at; t.localScale = Vector3.one * 0.5f;
            smokeTimer[k] = GadgetMath.SMOKE_SECONDS;
            nSmoke++;
            if (enemies != null && Networking.IsOwner(enemies.gameObject)) enemies.Smoke(at, GadgetMath.SMOKE_RADIUS);
        }

        void UpdateBombs()
        {
            if (bombTimer == null) return;
            for (int k = 0; k < bombTimer.Length; k++)
            {
                if (bombTimer[k] < 0f) continue;
                bombTimer[k] -= Time.deltaTime;
                if (bombs[k] != null) bombs[k].localScale = Vector3.one * (1f + Mathf.Max(0f, 0.6f - bombTimer[k]) * 0.6f);
                if (bombTimer[k] > 0f) continue;
                bombTimer[k] = -1f;
                if (bombs[k] != null) bombs[k].gameObject.SetActive(false);
                Explode(bombPos[k], bombOwner[k]);
            }
        }

        void Explode(Vector3 at, int owner)
        {
            if (blastSound != null) { blastSound.transform.position = at; blastSound.Play(); }
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || world == null) return;
            if (!world.IsReady())
            {
                // まだ鉱山を作っている端末：できてから同じ所を壊す（ほかの人の鉱山と形がずれないように）
                world.ToBlock(at, q3);
                world.QueueBlast(q3[0], q3[1], q3[2]);
                return;
            }
            // 近くの人は自分でダメージ
            if (run != null && run.InMine() && Vector3.Distance(lp.GetPosition(), at) < 3.2f) run.Hurt(35f, "爆発に巻き込まれた！");
            // 全員が自分の手元で同じ所を壊す（知らせは NetBomb の 1 回だけ）。鉱石は置いた人のバックパックへ
            bool mine = lp.playerId == owner;
            world.ToBlock(at, q3);
            world.LogBlast(q3[0], q3[1], q3[2]);
            for (int dy = -GadgetMath.BOMB_RADIUS; dy <= GadgetMath.BOMB_RADIUS; dy++)
                for (int dz = -GadgetMath.BOMB_RADIUS; dz <= GadgetMath.BOMB_RADIUS; dz++)
                    for (int dx = -GadgetMath.BOMB_RADIUS; dx <= GadgetMath.BOMB_RADIUS; dx++)
                    {
                        int x = q3[0] + dx, y = q3[1] + dy, z = q3[2] + dz;
                        int b = world.BlockAt(x, y, z);
                        if (b == MineGen.AIR || PickaxeMath.BlockHardness(b) <= 0 || PickaxeMath.BlockHardness(b) >= 5 || world.Unbreakable(b)) continue;
                        if (mine && PlayerState.IsOre(b)) for (int k = 0; k < MineGen.DropCount(b); k++) DropOre(MineGen.DropOf(b, y), world.BlockCenter(x, y, z));   // かたまりになって飛び散る
                        world.DigLocal(x, y, z);
                    }
            if (mine && enemies != null) { enemies.Blast(at, 3.5f); enemies.Noise(at, EnemyMath.NOISE_BLAST); }
            if (mine) world.CheckCollapses();   // 爆薬で崩れる柱
        }

        void UpdateSmokes()
        {
            if (smokeTimer == null) return;
            for (int k = 0; k < smokeTimer.Length; k++)
            {
                if (smokeTimer[k] <= 0f) continue;
                smokeTimer[k] -= Time.deltaTime;
                float age = GadgetMath.SMOKE_SECONDS - smokeTimer[k];
                smokes[k].localScale = Vector3.one * Mathf.Min(GadgetMath.SMOKE_RADIUS, 0.5f + age * 4f);
                if (smokeTimer[k] <= 0f) smokes[k].gameObject.SetActive(false);
            }
        }

        // ---- ジップライン ----
        int NearestZip(Vector3 me)
        {
            if (zipA == null) return -1;
            Vector3 head = me + Vector3.up * 1.6f;
            for (int k = 0; k < zipA.Length; k++)
            {
                if (zipA[k] == zipB[k]) continue;
                if (DistToSegment(head, zipA[k], zipB[k]) < 1.2f) return k;
            }
            return -1;
        }

        static float DistToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
            return Vector3.Distance(p, a + ab * t);
        }

        void StartRide(int k, Vector3 me)
        {
            Vector3 ab = zipB[k] - zipA[k];
            rideT = Mathf.Clamp01(Vector3.Dot(me + Vector3.up * 1.6f - zipA[k], ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
            // 低い方へ（同じ高さなら遠い方へ）滑る
            rideDir = zipB[k].y < zipA[k].y || (Mathf.Abs(zipB[k].y - zipA[k].y) < 0.5f && rideT < 0.5f) ? 1f : -1f;
            riding = k;
        }

        void Ride(VRCPlayerApi lp, Vector3 me)
        {
            Vector3 a = zipA[riding], b = zipB[riding];
            float len = Vector3.Distance(a, b);
            Vector3 from = rideDir > 0 ? a : b, to = rideDir > 0 ? b : a;
            float speed = GadgetMath.ZipSpeed(to.y - from.y, len);
            rideT += rideDir * speed * Time.deltaTime / Mathf.Max(len, 0.1f);
            if (rideT <= 0.02f || rideT >= 0.98f) { riding = -1; return; }
            Vector3 hang = Vector3.Lerp(a, b, rideT) - Vector3.up * 1.75f;
            Vector3 vel = (hang - me) / Mathf.Max(Time.deltaTime, 0.01f);
            if (vel.magnitude > 20f) vel = vel.normalized * 20f;
            lp.SetVelocity(vel);
        }

        static void Stretch(Transform t, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            t.position = (a + b) * 0.5f;
            if (d.sqrMagnitude > 0.0001f) t.rotation = Quaternion.LookRotation(d);
            t.localScale = new Vector3(0.05f, 0.05f, d.magnitude);
        }

        void Click(Vector3 at) { if (useSound != null) { useSound.transform.position = at; useSound.Play(); } }

        // ---- 支え木（RunController の落石から）----
        public bool SupportNear(Vector3 me)
        {
            for (int i = 0; i < nSupport && i < Len(supports); i++) if (Vector3.Distance(supports[i].position, me) < GadgetMath.SUPPORT_RADIUS) return true;
            return false;
        }

        // ---- 落ちた物（バックパックがいっぱいの鉱石・開いて捨てた物。自分の手元だけ）----
        /// <summary>掘った鉱石のかたまり：ブロックの中に出すと壁にめりこむので、自分のほうへ 0.55m 寄せて出す。</summary>
        public void DropOre(int ore, Vector3 at)
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null)
            {
                Vector3 d = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position - at;
                if (d.sqrMagnitude > 0.01f) at += d.normalized * 0.55f;
            }
            DropStack(BackpackMath.OreItemKind(ore), ore, 1, at);
        }

        bool Held(int k) { return nuggetPickups != null && k < nuggetPickups.Length && nuggetPickups[k] != null && nuggetPickups[k].IsHeld; }

        /// <summary>かたまりを出す（種類・鉱石・数）。少し跳ねて転がる。持って Use でバックパックへ。</summary>
        public void DropStack(int kind, int ore, int count, Vector3 at)
        {
            int n = Len(nuggets);
            if (n == 0 || count <= 0) return;
            // 空いている所 → 無ければ一番古い（持っている物・落ちている部品は飛ばす。部品は拾いに来るまで残す）
            int k = -1;
            for (int i = 0; i < n; i++) if (!nuggets[i].gameObject.activeSelf) { k = i; break; }
            if (k < 0)
            {
                // 空きが無い：同じ物のかたまりに足す（新しい物を消さない）
                for (int i = 0; i < n; i++)
                    if (!Held(i) && nuggets[i].gameObject.activeSelf && nuggetKind[i] == kind && nuggetOre[i] == ore) { nuggetCount[i] += count; nuggets[i].position = at; return; }
                for (int i = 0; i < n; i++) { int c = (nNugget + i) % n; if (!Held(c) && !BackpackMath.IsPart(nuggetKind[c])) { k = c; break; } }
            }
            if (k >= 0 && nuggets[k].gameObject.activeSelf && nuggetCount[k] > 0) StoreChunk(k);
            if (k >= 0 && nuggets[k].gameObject.activeSelf && nuggetCount[k] > 0)
            {
                // バックパックに入りきらなかった古い分は、同じ物の別のかたまりに足して残す
                for (int i = 0; i < n; i++)
                    if (i != k && !Held(i) && nuggets[i].gameObject.activeSelf && nuggetKind[i] == nuggetKind[k] && nuggetOre[i] == nuggetOre[k]) { nuggetCount[i] += nuggetCount[k]; break; }
            }   // 置きかえる古いかたまりは、消す前にバックパックへ
            if (k < 0)
                for (int i = 0; i < n; i++) { int c = (nNugget + i) % n; if (!Held(c)) { k = c; break; } }
            if (k < 0) return;
            nNugget = k + 1;
            nuggetKind[k] = kind; nuggetOre[k] = ore; nuggetCount[k] = count; nuggetReady[k] = Time.time + 0.6f;
            bool isOre = ore != 0 && oreChunkMeshes != null && ore < oreChunkMeshes.Length && oreChunkMeshes[ore] != null;
            Mesh im = itemChunkMesh; Material imat = itemChunkMat;
            if (!isOre && itemChunkMeshes != null && kind >= 0 && kind < itemChunkMeshes.Length && itemChunkMeshes[kind] != null) { im = itemChunkMeshes[kind]; imat = itemChunkMats[kind]; }
            if (nuggetFilters != null && k < nuggetFilters.Length && nuggetFilters[k] != null) nuggetFilters[k].sharedMesh = isOre ? oreChunkMeshes[ore] : im;
            if (nuggetRenderers != null && k < nuggetRenderers.Length && nuggetRenderers[k] != null) nuggetRenderers[k].sharedMaterial = isOre ? (oreChunkMats != null && ore < oreChunkMats.Length && oreChunkMats[ore] != null ? oreChunkMats[ore] : oreChunkMat) : imat;
            nuggets[k].localScale = Vector3.one * (isOre || BackpackMath.IsPart(kind) ? 1f : 0.45f);   // 道具のモデルは大きいので小さく
            nuggets[k].position = at;
            nuggets[k].rotation = Quaternion.Euler(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f);
            nuggets[k].gameObject.SetActive(true);
            if (nuggetBodies != null && k < nuggetBodies.Length && nuggetBodies[k] != null)
            {
                Rigidbody rb = nuggetBodies[k];
                rb.velocity = new Vector3(Random.Range(-1.2f, 1.2f), 2.6f, Random.Range(-1.2f, 1.2f));
                rb.angularVelocity = new Vector3(Random.Range(-6f, 6f), Random.Range(-6f, 6f), Random.Range(-6f, 6f));
            }
        }

        /// <summary>
        /// 部品を鉱山に落とす（自分の手元だけ。仲間もそれぞれ拾える）：木箱・樽・トロッコ・たき火・祭壇などの小物の上に、
        /// 鉱山の種と場所で決まる割合で 1 個（GadgetMath.PartNear・PartChance）。拾って道具棚で道具を解放する。
        /// </summary>
        void SpawnParts()
        {
            partsPending = false;
            if (world == null || !world.IsReady()) return;
            int n = world.PropCount(), placed = 0, seed = world.currentSeed;
            for (int i = 0; i < n && placed < partsPerRun; i++)
            {
                int m = world.PropModel(i);
                Vector3 at = world.PropPosition(i);
                float r = PropMath.Hash01(seed, Mathf.RoundToInt(at.x * 4f), Mathf.RoundToInt(at.y * 4f), Mathf.RoundToInt(at.z * 4f), 21);
                int part = GadgetMath.PartNear(m, PropMath.Hash01(seed, i, 0, 0, 22));
                if (part < 0 || r >= GadgetMath.PartChance(m)) continue;
                DropStack(part, 0, 1, at + Vector3.up * 1.1f);
                placed++;
            }
        }

        /// <summary>かたまりをバックパックへ入れる（OreChunk の Use・板の上で離した・磁石）。入れた数を返す。</summary>
        public int StoreChunk(int k)
        {
            if (k < 0 || k >= Len(nuggets) || !nuggets[k].gameObject.activeSelf || state == null) return 0;
            int before = nuggetCount[k];
            int left = state.PutBack(nuggetKind[k], nuggetOre[k], before);
            if (left == before)
            {
                hud.Deny();
                nuggetReady[k] = Time.time + 2f;
                return 0;
            }
            int got = before - left;
            if (nuggetOre[k] != 0) { hud.PopOre(nuggetOre[k], "+" + got + " " + PlayerState.OreName(nuggetOre[k])); hud.SfxOre(); }
            else hud.Feed(hud.itemIcons[nuggetKind[k]], "+" + got + " " + GadgetMath.ItemName(nuggetKind[k]));
            nuggetCount[k] = left;
            if (left == 0)
            {
                if (Held(k)) nuggetPickups[k].Drop();
                nuggets[k].gameObject.SetActive(false);
            }
            return got;
        }

        /// <summary>手を離した：バックパックを開いていて、板のそば（0.45m）なら入れる。</summary>
        public void ChunkDropped(int k)
        {
            if (bag == null || !bag.IsOpen() || bag.root == null || k < 0 || k >= Len(nuggets)) return;
            if (Vector3.Distance(nuggets[k].position, bag.root.position) < 0.45f) StoreChunk(k);
        }

        /// <summary>磁石のモジュール：4m 以内のかたまりを吸い寄せ、そばに来たらバックパックへ。無ければ自分の手で入れる。</summary>
        void PickUp(Vector3 me, bool magnet)
        {
            if (!magnet) return;
            for (int k = 0; k < Len(nuggets); k++)
            {
                if (!nuggets[k].gameObject.activeSelf || Time.time < nuggetReady[k] || Held(k)) continue;
                Vector3 d = me + Vector3.up * 0.8f - nuggets[k].position;
                float dist = d.magnitude;
                if (dist > GadgetMath.MAGNET_RANGE) continue;
                if (dist < 1.0f) { StoreChunk(k); continue; }
                if (nuggetBodies != null && k < nuggetBodies.Length && nuggetBodies[k] != null) nuggetBodies[k].velocity = d.normalized * 4f;
                else nuggets[k].position += d.normalized * Time.deltaTime * 4f;
            }
        }

        // ---- 探知機：近くの珍しい鉱石が壁越しに光る ----
        void Detector(Vector3 me, bool on)
        {
            int n = Len(detectorGlows);
            if (n == 0) return;
            int used = 0;
            if (on && world.IsReady())
            {
                world.ToBlock(me, q3);
                int r = (int)GadgetMath.DETECTOR_RANGE;
                for (int dy = -r / 2; dy <= r / 2 && used < n; dy++)
                    for (int dz = -r; dz <= r && used < n; dz++)
                        for (int dx = -r; dx <= r && used < n; dx++)
                        {
                            int b = world.BlockAt(q3[0] + dx, q3[1] + dy, q3[2] + dz);
                            if (b != MineGen.GOLD && b != MineGen.RED && b != MineGen.DIAMOND && b != MineGen.RAINBOW && b != MineGen.TEAL) continue;
                            detectorGlows[used].gameObject.SetActive(true);
                            detectorGlows[used].position = world.BlockCenter(q3[0] + dx, q3[1] + dy, q3[2] + dz);
                            used++;
                        }
            }
            for (int i = used; i < n; i++) detectorGlows[i].gameObject.SetActive(false);
        }

        /// <summary>HUD の道具のスロット：選んでいる物と、Q／グリップで次に来る 2 つ。</summary>
        public void UpdateHud(Hud h)
        {
            int k0 = selected, k1 = state.hotbar[(state.hotSel + 1) % 3], k2 = state.hotbar[(state.hotSel + 2) % 3];
            h.SetTools(k0, state.CountItem(k0), k1, k1 >= 0 ? state.CountItem(k1) : 0, k2, k2 >= 0 ? state.CountItem(k2) : 0);
        }

        /// <summary>HUD に出す今の道具。</summary>
        public string SelectedText()
        {
            if (selected < 0) return "";
            if (selected == BackpackMath.ITEM_ZIPLINE && zipStarted) return "ジップライン：2 本目の杭";
            return GadgetMath.ItemName(selected) + "×" + state.CountItem(selected);
        }
    }
}
