using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;

namespace BlockWorld
{
    /// <summary>
    /// 鉱山の敵とハンター（設計書「3. 敵」）。
    ///   出る場所：鉱山ができたら全員の手元で同じ計画（EnemyMath.PlanSpawns）を作る
    ///   動き：この物の持ち主（ふつうはマスター）だけが考え、位置・向き・状態を 4 回/秒 同期。ほかの人はなめらかに追いかけて表示
    ///   見た目の動き：Animator（EnemyBuilder が anims.py のクリップから作る）。速さで待機・歩く・走るを切り替え、溜め・のけぞり・吼える・ひるむ・倒れるは 1 回だけ流す
    ///   手ごたえ：叩かれると白く光る（_Flash）・一瞬止まる・のけぞる。攻撃の溜めの間は赤く光る（_Glow）
    ///   攻撃：近くにいる人の手元で当たりを判定（自分の体力だけ減らす）。叩く：持ち主へ NetHit を送り、倒れたら全員へ NetKilled
    ///   ハンター：音（掘る・走る）で気づく。前触れ（うなり・振動・壁越しの結晶の光）は各自の手元
    ///   倒れた仲間：NetDowned / NetRevived（近くで 3 秒待つと起こせる）
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class EnemyManager : UdonSharpBehaviour
    {
        public MineWorld world;
        public RunController run;
        public PlayerState state;
        public Hud hud;
        public DepartureTrain train;
        public GadgetController gadgets;       // 火虫が置いた松明を食べる

        [Header("見た目のプール（種類ごとに poolStart から poolCount 個）")]
        public Transform[] bodies;
        public int[] poolStart;
        public int[] poolCount;
        [Header("動き（EnemyBuilder が作る。bodies と同じ並び）")]
        public Animator[] animators;
        public float[] clipLength, clipStride;                  // [種類 * EnemyMath.CLIPS + クリップ]（anims.py の長さ・1 周で進む距離）
        [Header("光らせる部品（体ごとに rendererStart から rendererCount 個）")]
        public Renderer[] bodyRenderers;
        public int[] rendererStart, rendererCount;
        public Renderer nushiXray;                              // ハンターの壁越しの結晶の光（ZTest Always）
        public AudioSource roar, hum, hitSound;
        public AudioClip dieClip;
        public AudioClip whiffClip;                             // 一撃を避けたとき（空振り。無くてもよい）

        [UdonSynced] int syncedSeed = -1;
        [UdonSynced] Vector3[] pos = new Vector3[EnemyMath.SLOTS];
        [UdonSynced] float[] yaw = new float[EnemyMath.SLOTS];
        float[] killedAt = new float[EnemyMath.SLOTS];
        [UdonSynced] int[] info = new int[EnemyMath.SLOTS];     // 種類 | 状態<<4 | 体力<<8（-1 の種類 = 使わない枠）

        int spawnedSeed = -1;
        // 敵がいる区域（広い世界：敵はその区域の中の座標で動く）。持ち主が別の区域へ移ると、そこへ出し直す
        [UdonSynced] int syncRegion = -1;
        int spawnedRegion = -1; float awayFor;
        Vector3 origin;
        int RegionOX() { return (syncRegion < 0 ? MineGen.START_R : syncRegion % MineWorld.WR) * MineGen.SX; }
        int RegionOZ() { return (syncRegion < 0 ? MineGen.START_R : syncRegion / MineWorld.WR) * MineGen.SZ; }
        Vector3 ToLocal(Vector3 w) { return world.mineRoot.InverseTransformPoint(w) - origin; }
        Vector3 ToWorldL(Vector3 l) { return world.mineRoot.TransformPoint(l + origin); }
        byte[] EB() { return world.RegionBlocks((int)origin.x + 64, (int)origin.z + 64); }

        // 敵の足場（世界の座標で読む：区域の境目を越えて追える。まだできていない区域は岩として扱う）
        bool WFree(int x, int y, int z, int height)
        {
            int gx = x + (int)origin.x, gz = z + (int)origin.z;
            for (int k = 0; k < height; k++) if (world.BlockAt(gx, y + k, gz) != MineGen.AIR) return false;
            return true;
        }

        float WStep(float px, float py, float pz, float nx, float nz, int height)
        {
            int x = Mathf.FloorToInt(nx), z = Mathf.FloorToInt(nz), y = Mathf.FloorToInt(py + 0.01f);
            if (WFree(x, y, z, height))
            {
                if (!WFree(x, y - 1, z, 1)) return y;
                return y - 1;
            }
            if (WFree(x, y + 1, z, height)) return y + 1;
            return -999f;
        }

        bool InWorldLocal(Vector3 l)
        {
            float gx = l.x + origin.x, gz = l.z + origin.z;
            return gx >= 0 && gz >= 0 && gx <= MineWorld.WX && gz <= MineWorld.WZ && l.y >= 0 && l.y <= MineGen.SY;
        }
        int[] plan;
        int[] view;                 // 枠 → bodies の番号（-1 = 無し）
        Vector3[] shown;            // 表示している位置（ブロック単位）
        float[] shownYaw, animPhase, cd, windup;   // windup：自分の手元の、一撃までの残り秒
        // 動きの再生（全員の手元）
        int[] curClip;              // 枠ごとに今流しているクリップ（-1 = 無し）
        float[] oneShotUntil;       // 1 回だけのクリップ（攻撃・のけぞり・吼える・ひるむ）が終わる時刻
        float[] hitstopUntil;       // 叩いた手ごたえの一瞬の止まり
        float[] flashUntil;         // 叩かれて白く光る間
        float[] hideAt;             // 倒れる動きのあと消す時刻（0 = 消さない）
        int[] lastState, lastHp;    // 前に見た状態と体力（変わったら反応する）
        float[] fxFlash, fxGlow;    // 体ごとに今当てている光（変わったときだけ書く）
        MaterialPropertyBlock mpb;
        float[] stunUntil, noticeUntil;   // 持ち主：のけぞり・吼えている間は動かない
        float[] reactAt;            // 自分の手元で手ごたえを出した時刻（同期で同じ叩きにもう一度反応しない）
        bool[] moving;              // 動いているか（同期の位置が最近変わったか）
        float[] movingUntil; Vector3[] lastSeenPos;
        bool[] deadLatched;         // その回で一度倒れた（古い同期で生き返って、倒れる動きを 2 回流さない）
        int primedSeed = -1;        // その回の最初の同期を受けたか（受けたら、前の出来事を「今起きた」と思わない）
        // 持ち主だけ
        Vector3[] home, wanderTo;
        float[] lastHeard, nextThink, nextBreak;
        int[] target;               // 追っている人の playerId（-1 = 無し）
        float syncTimer, aiTimer;
        int[] q3;
        int lastNushiState;
        float hapticTimer, noiseTimer;
        // 倒れた仲間（playerId と倒れた時刻、最大 16）
        int[] downedId; float[] downedAt; float reviveHold; int reviveWho = -1;
        VRCPlayerApi[] players = new VRCPlayerApi[90];   // VRChat の 1 つのインスタンスの上限より多め
        float[] blindUntil;         // 煙玉で見失っている間（持ち主だけ）
        int[] viewType;             // 枠に出しているモデルの種類
        float ownerCheck;
        float staggerImmune;
        float staggerUntil;         // ハンターがひるんでいる間（持ち主だけ）
        bool grabbed; float grabTick;
        float[] torchEat = new float[EnemyMath.SLOTS];   // 火虫が松明のそばにいる秒（持ち主だけ）
        float[] leashUntil = new float[EnemyMath.SLOTS]; // ニセ鉱石：離れたあと、しばらくまた追わない   // 自分が天井つかみにつかまれている（自分の手元）

        void Start() { Ensure(); }

        void Ensure()
        {
            if (plan != null) return;
            plan = new int[(EnemyMath.SLOTS) * 4];
            view = new int[EnemyMath.SLOTS]; shown = new Vector3[EnemyMath.SLOTS]; shownYaw = new float[EnemyMath.SLOTS];
            animPhase = new float[EnemyMath.SLOTS]; cd = new float[EnemyMath.SLOTS]; windup = new float[EnemyMath.SLOTS];
            home = new Vector3[EnemyMath.SLOTS]; wanderTo = new Vector3[EnemyMath.SLOTS];
            lastHeard = new float[EnemyMath.SLOTS]; nextThink = new float[EnemyMath.SLOTS]; nextBreak = new float[EnemyMath.SLOTS];
            target = new int[EnemyMath.SLOTS];
            blindUntil = new float[EnemyMath.SLOTS]; viewType = new int[EnemyMath.SLOTS];
            q3 = new int[3];
            int nb = bodies != null ? bodies.Length : 0;
            curClip = new int[EnemyMath.SLOTS]; oneShotUntil = new float[EnemyMath.SLOTS]; hitstopUntil = new float[EnemyMath.SLOTS];
            flashUntil = new float[EnemyMath.SLOTS]; hideAt = new float[EnemyMath.SLOTS]; lastState = new int[EnemyMath.SLOTS]; lastHp = new int[EnemyMath.SLOTS];
            stunUntil = new float[EnemyMath.SLOTS]; noticeUntil = new float[EnemyMath.SLOTS];
            fxFlash = new float[nb]; fxGlow = new float[nb]; reactAt = new float[EnemyMath.SLOTS]; moving = new bool[EnemyMath.SLOTS];
            movingUntil = new float[EnemyMath.SLOTS]; lastSeenPos = new Vector3[EnemyMath.SLOTS]; deadLatched = new bool[EnemyMath.SLOTS];
            mpb = new MaterialPropertyBlock();
            for (int i = 0; i < EnemyMath.SLOTS; i++) curClip[i] = -1;
            downedId = new int[16]; downedAt = new float[16];
            for (int i = 0; i < 16; i++) downedId[i] = -1;
            for (int i = 0; i < EnemyMath.SLOTS; i++) { info[i] = -1; view[i] = -1; target[i] = -1; }
            if (bodies != null) for (int i = 0; i < bodies.Length; i++) if (bodies[i] != null) bodies[i].gameObject.SetActive(false);
        }

        // その回のランク（出発のときに鉱山が覚えた物。乗り場で次の ★ を選んでも変わらない）
        int Rank() { return world != null && world.Rank() > 0 ? world.Rank() : 1; }
        public static int TypeOf(int inf) { return inf < 0 ? -1 : inf & 15; }
        public static int StateOf(int inf) { return (inf >> 4) & 15; }
        public static int HpOf(int inf) { return inf >> 8; }
        static int Pack(int t, int s, int hp) { return t | (s << 4) | ((hp < 0 ? 0 : hp) << 8); }

        // ---- 出す ----
        void Spawn()
        {
            Ensure();
            byte[] rb = EB();
            if (rb == null) return;   // その区域がまだできていない（できてから出す）
            spawnedSeed = world.currentSeed; spawnedRegion = syncRegion;
            for (int i = 0; i < EnemyMath.SLOTS; i++) { info[i] = -1; target[i] = -1; windup[i] = 0f; cd[i] = 0f; nextBreak[i] = 0f; torchEat[i] = 0f; leashUntil[i] = 0f; ResetAnim(i); if (view[i] >= 0 && bodies[view[i]] != null) bodies[view[i]].gameObject.SetActive(false); view[i] = -1; }
            bool more = false;   // 縛り「敵が 1.5 倍」（RunController が決める）
            if (run != null) more = run.MoreEnemies();
            int n = EnemyMath.PlanSpawns(rb, MineGen.RegionSeed(world.currentSeed, (int)origin.x >> 7, (int)origin.z >> 7), Rank(), more, world.RegionCenters((int)origin.x + 64, (int)origin.z + 64), plan);
            int[] used = new int[EnemyMath.TYPES];
            for (int i = 0; i < n && i < EnemyMath.SLOTS; i++)
            {
                int t = plan[i * 4];
                Vector3 p = new Vector3(plan[i * 4 + 1] + 0.5f, plan[i * 4 + 2], plan[i * 4 + 3] + 0.5f);
                pos[i] = p; shown[i] = p; home[i] = p; wanderTo[i] = p; yaw[i] = 0f; shownYaw[i] = 0f;
                info[i] = Pack(t, EnemyMath.S_WANDER, EnemyMath.Hp(t));
                lastHeard[i] = -100f;
                viewType[i] = -1;
                if (poolStart != null && used[t] < poolCount[t])
                {
                    view[i] = poolStart[t] + used[t]; used[t]++; viewType[i] = t;
                    if (bodies[view[i]] != null) bodies[view[i]].gameObject.SetActive(true);
                }
            }
            if (Networking.IsOwner(gameObject)) { syncedSeed = spawnedSeed; RequestSerialization(); }
        }

        public override void OnDeserialization()
        {
            if (world == null || syncedSeed != world.currentSeed || view == null) return;
            if (primedSeed != syncedSeed)
            {
                // その回の最初の同期：もう倒れている・減っている物は「今起きた」ことにしない（倒れた敵はすぐ消える）
                primedSeed = syncedSeed;
                for (int i = 0; i < EnemyMath.SLOTS; i++) { lastState[i] = -1; lastHp[i] = -1; }
            }
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                // 持ち主の種類と、こちらで出しているモデルがちがえば出し直す
                int ty = TypeOf(info[i]);
                if (ty >= 0 && viewType[i] != ty) Reassign(i, ty);
                if (view[i] < 0) continue;
                int st = StateOf(info[i]);
                bool alive = info[i] >= 0 && st != EnemyMath.S_DEAD;
                // 倒れたときは消さない（倒れる動きのあとで Show が消す）。生きているのに消えていたら出す
                if (alive && bodies[view[i]] != null && !bodies[view[i]].gameObject.activeSelf) bodies[view[i]].gameObject.SetActive(true);
            }
        }

        /// <summary>枠 i のモデルを種類 ty のプールの空いている物に替える。</summary>
        void Reassign(int i, int ty)
        {
            if (view[i] >= 0 && bodies[view[i]] != null) bodies[view[i]].gameObject.SetActive(false);
            view[i] = -1; viewType[i] = ty; ResetAnim(i);
            if (poolStart == null || ty < 0 || ty >= poolStart.Length) return;
            for (int k = 0; k < poolCount[ty]; k++)
            {
                int v = poolStart[ty] + k;
                bool taken = false;
                for (int j = 0; j < EnemyMath.SLOTS; j++) if (j != i && view[j] == v) taken = true;
                if (!taken) { view[i] = v; shown[i] = pos[i]; if (bodies[v] != null) bodies[v].gameObject.SetActive(StateOf(info[i]) != EnemyMath.S_DEAD); return; }
            }
        }

        /// <summary>つかまれているのを放す（鉱山を出た・鉱山が作り直されている間も、動けないままにしない）。</summary>
        public void ReleaseGrab()
        {
            if (!grabbed) return;
            grabbed = false;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null) lp.Immobilize(false);
        }

        void Update()
        {
            if (world == null || !world.IsReady() || run == null || !run.InMine()) ReleaseGrab();
            if (world == null || !world.IsReady()) return;
            Ensure();
            origin = new Vector3(RegionOX(), 0f, RegionOZ());
            if (spawnedSeed != world.currentSeed || spawnedRegion != syncRegion) Spawn();
            bool owner = Networking.IsOwner(gameObject);
            // 敵のいた区域が持ち主の手元から消えて 8 秒たったら、持ち主のいる区域へ出し直す（追ってくる敵は境目を越えて付いてくる）
            if (owner && run != null && run.InMine() && Networking.LocalPlayer != null)
            {
                Vector3 me = world.mineRoot.InverseTransformPoint(Networking.LocalPlayer.GetPosition());
                int k = MineWorld.RegionKey((int)me.x, (int)me.z);
                int cur = syncRegion < 0 ? MineGen.START_R + MineGen.START_R * MineWorld.WR : syncRegion;
                if (k != cur && EB() == null && world.RegionBlocks((int)me.x, (int)me.z) != null) { awayFor += Time.deltaTime; if (awayFor > 8f) { awayFor = 0f; syncRegion = k; origin = new Vector3(RegionOX(), 0f, RegionOZ()); Spawn(); RequestSerialization(); } }
                else awayFor = 0f;
            }
            // 持ち主が鉱山にいない（鉱山を作っていないかもしれない）なら、鉱山にいる自分が引き受ける
            ownerCheck -= Time.deltaTime;
            if (!owner && ownerCheck <= 0f && run != null && run.InMine())
            {
                ownerCheck = 3f;
                VRCPlayerApi o = Networking.GetOwner(gameObject);
                bool ownerIn = false;
                if (o != null)
                {
                    Vector3 lpos = world.mineRoot.InverseTransformPoint(o.GetPosition());
                    ownerIn = lpos.x >= 0 && lpos.z >= 0 && lpos.x <= MineWorld.WX && lpos.z <= MineWorld.WZ && lpos.y >= 0 && lpos.y <= MineGen.SY;
                }
                if (!ownerIn) { Networking.SetOwner(Networking.LocalPlayer, gameObject); owner = true; }
            }
            if (!owner && syncedSeed != world.currentSeed) { Show(); LocalChecks(); return; }   // 前の回の同期はまだ使わない
            if (owner)
            {
                aiTimer += Time.deltaTime;
                if (aiTimer >= 0.1f) { Think(aiTimer); aiTimer = 0f; }
                syncTimer += Time.deltaTime;
                if (syncTimer >= 0.25f) { syncTimer = 0f; syncedSeed = spawnedSeed; RequestSerialization(); }
            }
            Show();
            LocalChecks();
        }

        // ---- 見た目（全員）----
        void ResetAnim(int i)
        {
            if (curClip == null) return;
            curClip[i] = -1; oneShotUntil[i] = 0f; hitstopUntil[i] = 0f; flashUntil[i] = 0f; hideAt[i] = 0f;
            lastState[i] = -1; lastHp[i] = -1; reactAt[i] = -10f; moving[i] = false; movingUntil[i] = 0f; deadLatched[i] = false; lastSeenPos[i] = pos[i]; if (stunUntil != null) { stunUntil[i] = 0f; noticeUntil[i] = 0f; }
        }

        Animator AnimOf(int i) { int v = view[i]; return v >= 0 && animators != null && v < animators.Length ? animators[v] : null; }

        float ClipLen(int t, int c) { int k = t * EnemyMath.CLIPS + c; return clipLength != null && k < clipLength.Length ? clipLength[k] : 0f; }

        /// <summary>1 回だけのクリップを頭から流す（のけぞりはすぐ、ほかは 0.1 秒で溶かす）。そのクリップが無い種類は何もしない。</summary>
        void PlayOneShot(int i, int c)
        {
            Animator an = AnimOf(i);
            int t = TypeOf(info[i]);
            float len = ClipLen(t, c);
            if (an == null || len <= 0f || !an.gameObject.activeInHierarchy) return;
            if (c == EnemyMath.A_HIT) an.Play(EnemyMath.ClipName(c), 0, 0f);
            else an.CrossFadeInFixedTime(EnemyMath.ClipName(c), 0.1f);
            curClip[i] = c; oneShotUntil[i] = Time.time + len;
        }

        /// <summary>叩かれたときの手ごたえ：白く光る・一瞬止まる・のけぞる。</summary>
        void HitReact(int i, bool stop)
        {
            if (!stop && Time.time - reactAt[i] < 1.0f) return;   // 自分で叩いた分は、もう手元で反応している
            if (stop) reactAt[i] = Time.time;
            flashUntil[i] = Time.time + 0.14f;
            if (stop) hitstopUntil[i] = Time.time + 0.07f;
            int t = TypeOf(info[i]);
            if (curClip[i] != EnemyMath.A_ATTACK || Time.time >= oneShotUntil[i]) PlayOneShot(i, EnemyMath.A_HIT);   // 攻撃の途中はのけぞらない（大物の重さ）
        }

        void Show()
        {
            float k = 1f - Mathf.Exp(-8f * Time.deltaTime);
            float now = Time.time;
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                int v = view[i];
                if (v < 0 || info[i] < 0 || bodies[v] == null) continue;
                int t = TypeOf(info[i]), st = StateOf(info[i]), hp = HpOf(info[i]);
                if (st == EnemyMath.S_DEAD) deadLatched[i] = true;
                else if (deadLatched[i]) st = EnemyMath.S_DEAD;   // 古い同期で生き返らない
                Transform tr = bodies[v];
                // 状態が変わった：倒れた・吼えた（ハンターが気づいた）
                if (st != lastState[i])
                {
                    if (st == EnemyMath.S_DEAD && lastState[i] >= 0)
                    {
                        Animator ad = AnimOf(i); if (ad != null) ad.speed = 1f;   // 一瞬の止まりの最中でも倒れる動きは流す
                        float dl = ClipLen(t, EnemyMath.A_DEATH);
                        PlayOneShot(i, EnemyMath.A_DEATH); oneShotUntil[i] = now + 999f;
                        hideAt[i] = now + (dl > 0f ? dl + 0.8f : 0.2f);
                        windup[i] = 0f;
                    }
                    else if (st == EnemyMath.S_DEAD) hideAt[i] = now;   // 途中から見た（もう倒れている）
                    if ((t == EnemyMath.NUSHI || t == EnemyMath.MIMIC) && st == EnemyMath.S_CHASE && lastState[i] == EnemyMath.S_WANDER) PlayOneShot(i, EnemyMath.A_NOTICE);
                    if (t == EnemyMath.GRABBER && st == EnemyMath.S_ATTACK) PlayOneShot(i, EnemyMath.A_ATTACK);
                    lastState[i] = st;
                }
                if (st == EnemyMath.S_DEAD)
                {
                    ApplyFx(v, Mathf.Clamp01((flashUntil[i] - now) / 0.14f), 0f);   // 溜めの赤は消す（白は最後の一撃の分だけ）
                    if (hideAt[i] > 0f && now >= hideAt[i] && tr.gameObject.activeSelf) { ApplyFx(v, 0f, 0f); tr.gameObject.SetActive(false); }
                    continue;
                }
                // 体力が減った（だれかが叩いた）：手ごたえ
                if (lastHp[i] >= 0 && hp < lastHp[i] && t != EnemyMath.NUSHI) HitReact(i, false);
                lastHp[i] = hp;
                shown[i] = Vector3.Lerp(shown[i], pos[i], k);
                shownYaw[i] = Mathf.LerpAngle(shownYaw[i], yaw[i], k);
                tr.localPosition = shown[i];
                tr.localRotation = Quaternion.Euler(0f, shownYaw[i], 0f);
                // 速さ：同期の位置との差で「動いているか」を決め（入る 0.15・出る 0.05 ブロック）、動いている間は状態の決まった速さ
                Vector3 dp = pos[i] - lastSeenPos[i]; dp.y = 0f;
                if (dp.sqrMagnitude > 0.0004f) { movingUntil[i] = now + 0.45f; lastSeenPos[i] = pos[i]; }   // 同期の位置が変わった＝動いている
                moving[i] = now < movingUntil[i];
                float speed = !moving[i] ? 0f
                    : t == EnemyMath.NUSHI ? (st == EnemyMath.S_CHASE ? EnemyMath.NushiChaseSpeed(Rank(), run != null && run.FastNushi()) : EnemyMath.NushiWanderSpeed())
                    : (st == EnemyMath.S_CHASE ? EnemyMath.ChaseSpeed(t) : EnemyMath.WanderSpeed(t));
                // 動きの切り替え（1 回だけのクリップの間はそのまま）
                Animator an = AnimOf(i);
                if (an != null && tr.gameObject.activeInHierarchy)
                {
                    an.speed = now < hitstopUntil[i] ? 0f : 1f;
                    if (now >= oneShotUntil[i])
                    {
                        int c = EnemyMath.LoopClip(st, speed);
                        if (c != curClip[i] && ClipLen(t, c) > 0f) { an.CrossFadeInFixedTime(EnemyMath.ClipName(c), 0.2f); curClip[i] = c; }
                        if (c == EnemyMath.A_WALK || c == EnemyMath.A_RUN)
                        {
                            int kk = t * EnemyMath.CLIPS + c;
                            an.SetFloat("spd", EnemyMath.PlayRate(speed, ClipLen(t, c), clipStride != null && kk < clipStride.Length ? clipStride[kk] : 0f));
                        }
                    }
                }
                // 光：叩かれた白（0.14 秒で消える）と、攻撃の溜めの赤（だんだん強く）
                float fl = Mathf.Clamp01((flashUntil[i] - now) / 0.14f);
                float gl = windup[i] > 0f ? Mathf.Clamp01(1f - windup[i] / Mathf.Max(0.1f, EnemyMath.WindupSeconds(t))) * (0.75f + 0.25f * Mathf.Sin(now * 30f)) : 0f;
                if (t == EnemyMath.NUSHI && Rank() >= 6) gl = Mathf.Max(gl, 0.45f + 0.25f * Mathf.Sin(now * 3f));   // ★6 の上位ハンター：いつも赤く脈打つ
                ApplyFx(v, fl, gl);
            }
        }

        void ApplyFx(int v, float fl, float gl)
        {
            if (bodyRenderers == null || rendererStart == null || v >= rendererStart.Length) return;
            if (Mathf.Abs(fl - fxFlash[v]) < 0.02f && Mathf.Abs(gl - fxGlow[v]) < 0.02f) return;
            fxFlash[v] = fl; fxGlow[v] = gl;
            mpb.SetFloat("_Flash", fl); mpb.SetFloat("_Glow", gl);
            int a = rendererStart[v], n = rendererCount[v];
            for (int r = a; r < a + n && r < bodyRenderers.Length; r++) if (bodyRenderers[r] != null) bodyRenderers[r].SetPropertyBlock(mpb);
        }

        // ---- 自分の手元：当たり・前触れ・起こす ----
        void LocalChecks()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || run == null) return;
            bool inMine = run.InMine();
            Vector3 me = lp.GetPosition();
            float nushiDist = 9999f;
            bool held = false;
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0 || view[i] < 0) continue;
                int t = TypeOf(info[i]), st = StateOf(info[i]);
                if (st == EnemyMath.S_DEAD) { windup[i] = 0f; continue; }   // 溜めの途中で倒れたら取り消す
                Vector3 w = ToWorldL(shown[i]);
                float d = Vector3.Distance(new Vector3(w.x, 0f, w.z), new Vector3(me.x, 0f, me.z));
                float dy = Mathf.Abs(w.y - me.y);
                if (t == EnemyMath.GRABBER) { if (st == EnemyMath.S_ATTACK && d < 1.3f && dy < 2.5f) held = true; continue; }   // 一撃ではなく、つかむ
                if (t == EnemyMath.NUSHI) nushiDist = Vector3.Distance(w, me);
                cd[i] -= Time.deltaTime;
                // 溜め：近づかれたら一撃まで少し間がある（その間に離れれば当たらない＝避けられる）
                if (windup[i] > 0f)
                {
                    windup[i] -= Time.deltaTime;
                    if (windup[i] > 0f) continue;
                    windup[i] = 0f;
                    cd[i] = EnemyMath.AttackCooldown(t);
                    if (!inMine || run.IsDowned()) continue;
                    Vector3 ml = ToLocal(me);
                    if (!EnemyMath.InStrike(t, shown[i], shownYaw[i], ml)) { if (hitSound != null && whiffClip != null) hitSound.PlayOneShot(whiffClip, 0.5f); continue; }
                    if (t == EnemyMath.NUSHI) run.Down("ハンターに捕まった！");
                    else if (t == EnemyMath.LAMP) run.DimLamp(4f);
                    else run.Hurt(EnemyMath.Damage(t), EnemyMath.Name(t) + "に襲われた！");
                    continue;
                }
                if (!inMine || run.IsDowned() || st != EnemyMath.S_CHASE || cd[i] > 0f) continue;
                if (t == EnemyMath.NUSHI && (Time.time < staggerUntil || (curClip[i] == EnemyMath.A_NOTICE && Time.time < oneShotUntil[i]))) continue;   // ひるみ・吼えている間は構えない
                if (d < EnemyMath.AttackStartRange(t) && dy < 2.2f)
                {
                    windup[i] = EnemyMath.WindupSeconds(t);
                    PlayOneShot(i, EnemyMath.A_ATTACK);   // 溜め → 一撃（クリップの一撃の時刻 = 溜めの秒）
                    // 構え：敵の溜めの動き（アニメーション）と音で見せる
                }
            }
            // 天井つかみにつかまれている：動けず、少しずつ削られる（叩けば放す）
            bool nowHeld = held && inMine && !run.IsDowned();
            if (nowHeld != grabbed)
            {
                grabbed = nowHeld; lp.Immobilize(grabbed);
                if (grabbed) { hud.Shake(0.5f); grabTick = 0.6f; }
            }
            if (grabbed)
            {
                grabTick -= Time.deltaTime;
                if (grabTick <= 0f) { grabTick = 1f; run.Hurt(EnemyMath.Damage(EnemyMath.GRABBER), EnemyMath.Name(EnemyMath.GRABBER)); hud.Shake(0.2f); }
            }
            // ハンターの前触れ
            float warn = EnemyMath.WarnRadius(run.QuietNushi(), state != null ? state.FacilityLevel(RunRules.F_LOOKOUT) : 1);
            bool near = inMine && nushiDist < warn;
            if (nushiXray != null) nushiXray.enabled = near;
            if (hum != null)
            {
                if (near && !hum.isPlaying) hum.Play();
                if (!near && hum.isPlaying) hum.Stop();
                if (near) hum.volume = Mathf.Clamp01(1f - nushiDist / warn) * 0.9f;
            }
            if (near)
            {
                hapticTimer -= Time.deltaTime;
                if (hapticTimer <= 0f)
                {
                    float a = Mathf.Clamp01(1f - nushiDist / warn);
                    hapticTimer = 2.2f - a * 1.6f;
                    lp.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, 0.15f, 0.2f + a * 0.6f, 40f);
                    lp.PlayHapticEventInHand(VRC_Pickup.PickupHand.Right, 0.15f, 0.2f + a * 0.6f, 40f);
                }
            }
            int ns = info[0] >= 0 ? StateOf(info[0]) : 0;
            if (ns != lastNushiState)
            {
                if (ns == EnemyMath.S_CHASE && inMine && nushiDist < 48f)
                {
                    if (roar != null) roar.Play();
                    hud.Alert("HUNTED"); hud.Shake(0.6f);
                }
                // 追うのをやめた：うなりが遠のく音で分かる
                lastNushiState = ns;
            }
            // 走る音（持ち主へ）
            noiseTimer -= Time.deltaTime;
            if (inMine && noiseTimer <= 0f && lp.GetVelocity().magnitude > 3.1f) { noiseTimer = 0.8f; Noise(me, EnemyMath.NOISE_RUN); }
            // 倒れた仲間を起こす（そばで 3 秒）
            ReviveCheck(lp, me, inMine);
        }

        // ---- 叩く ----
        /// <summary>ツルハシを振ったとき：前にいる敵に当たれば true（持ち主へ伝える）。</summary>
        /// <summary>生きている一番近い敵までの距離（m、いなければ 999）。手に持つ物を剣にするかどうか。</summary>
        public float NearestDistance(Vector3 p)
        {
            if (info == null || world == null || !world.IsReady() || shown == null) return 999f;
            float best = 999f;
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0 || view[i] < 0 || StateOf(info[i]) == EnemyMath.S_DEAD) continue;
                float d = Vector3.Distance(ToWorldL(shown[i]), p);
                if (d < best) best = d;
            }
            return best;
        }

        public bool TryHit(Vector3 origin, Vector3 dir, float reach) { return TryHit(origin, dir, reach, WeaponMath.PICKAXE_DAMAGE, 0f); }

        /// <summary>damage：武器の強さ（WeaponMath.Damage）。stagger：ハンターをひるませる秒（金の剣から）。</summary>
        public bool TryHit(Vector3 origin, Vector3 dir, float reach, int damage, float stagger)
        {
            if (info == null || world == null || !world.IsReady()) return false;
            int best = -1; float bestT = reach;
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0 || view[i] < 0 || StateOf(info[i]) == EnemyMath.S_DEAD) continue;
                int t = TypeOf(info[i]);
                Vector3 c = ToWorldL(shown[i] + Vector3.up * (EnemyMath.BodyHeight(t) * 0.5f));
                Vector3 oc = c - origin;
                float along = Vector3.Dot(oc, dir);
                if (along < 0f || along > bestT) continue;
                float perp = (oc - dir * along).magnitude;
                if (perp < (EnemyMath.BodyHeight(t) >= 3 ? 1.0f : 0.7f)) { best = i; bestT = along; }
            }
            if (best < 0) return false;
            if (hitSound != null) { hitSound.transform.position = origin + dir * bestT; hitSound.Play(); }
            HitReact(best, true);   // 叩いた人の手元はすぐ（白く光る・一瞬止まる・のけぞる）
            if (TypeOf(info[best]) == EnemyMath.NUSHI)
            {
                if (stagger > 0f)
                {
                    hud.Shake(0.3f);
                    SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetStagger), stagger);   // 全員でひるむ動きを見る（持ち主は止める）
                }
                else hud.Deny();
                return true;
            }
            int pid = Networking.LocalPlayer != null ? Networking.LocalPlayer.playerId : 0;
            if (Networking.IsOwner(gameObject)) NetHit(best, pid, damage);
            else SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetHit), best, pid, damage);
            return true;
        }

        [NetworkCallable(5)]
        public void NetStagger(float seconds)
        {
            Ensure();
            seconds = Mathf.Clamp(seconds, 0f, WeaponMath.HunterStagger(6));   // 一番強い剣のひるみまで
            if (Time.time < staggerImmune) return;   // ひるみのあとはしばらく効かない（何人で叩いても止め続けられない）
            staggerImmune = Time.time + seconds + 6f;
            if (staggerUntil < Time.time + seconds) staggerUntil = Time.time + seconds;
            cd[0] = Mathf.Max(cd[0], seconds);
            if (info != null && info[0] >= 0 && TypeOf(info[0]) == EnemyMath.NUSHI) { PlayOneShot(0, EnemyMath.A_STAGGER); windup[0] = 0f; }   // ひるむと一撃も取り消す
        }

        [NetworkCallable(20)]
        public void NetHit(int slot, int playerId, int damage)
        {
            Ensure();
            if (slot < 0 || slot >= EnemyMath.SLOTS || info[slot] < 0) return;
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (caller != null && caller.playerId != playerId) return;   // 叩いた本人の分だけ
            damage = Mathf.Min(damage, 80);                                // 一番強い剣 × 強化の余裕まで
            int t = TypeOf(info[slot]), st = StateOf(info[slot]), hp = HpOf(info[slot]);
            if (t == EnemyMath.NUSHI || st == EnemyMath.S_DEAD) return;
            hp -= Mathf.Max(1, damage);
            // 叩かれたら叩いた人を追う。少しのけぞって止まり、押し返される
            target[slot] = playerId; lastHeard[slot] = Time.time;
            stunUntil[slot] = Time.time + EnemyMath.HIT_STUN;
            VRCPlayerApi hitter = VRCPlayerApi.GetPlayerById(playerId);
            if (hitter != null && world != null && world.IsReady())
            {
                Vector3 away = pos[slot] - ToLocal(hitter.GetPosition()); away.y = 0f;
                if (away.sqrMagnitude > 0.01f) Move(slot, t, EB(), pos[slot], away.normalized, 0.4f, 0.1f, Rank());
            }
            if (t == EnemyMath.GRABBER && hp > 0)
            {
                // 叩かれると放して天井へ戻る（仲間を助けられる）
                target[slot] = -1; info[slot] = Pack(t, EnemyMath.S_WANDER, hp); stunUntil[slot] = Time.time + 4f;
                RequestSerialization(); return;
            }
            if (hp <= 0)
            {
                info[slot] = Pack(t, EnemyMath.S_DEAD, 0);
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetKilled), slot, playerId);
            }
            else info[slot] = Pack(t, EnemyMath.S_CHASE, hp);
            // 少し押し返す
            RequestSerialization();
        }

        [NetworkCallable(20)]
        public void NetKilled(int slot, int playerId)
        {
            if (slot < 0 || slot >= EnemyMath.SLOTS) return;
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (caller != null && !caller.isLocal && caller.playerId != Networking.GetOwner(gameObject).playerId) return;   // 決めるのは敵の持ち主だけ
            if (info[slot] < 0 || (killedAt[slot] > 0f && Time.time < killedAt[slot] + 3f)) return;   // 同じ敵の 2 回目は出さない
            killedAt[slot] = Time.time;
            info[slot] = Pack(TypeOf(info[slot]), EnemyMath.S_DEAD, 0);   // 倒れる動きは Show が流して、そのあと消す
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || lp.playerId != playerId) return;
            int t = TypeOf(info[slot]);
            int ore = EnemyMath.Drop(t, (int)(Random.value * 100f));
            if (hitSound != null && dieClip != null) hitSound.PlayOneShot(dieClip);
            if (ore != 0 && state.AddOre(ore)) hud.PopOre(ore, "+1");
        }

        // ---- 煙玉・爆薬（持ち主の手元で）----
        /// <summary>煙玉：中の敵とハンターが見失う（持ち主だけが呼ぶ）。</summary>
        public void Smoke(Vector3 worldPos, float radius)
        {
            if (info == null || world == null) return;
            Vector3 p = ToLocal(worldPos);
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0 || StateOf(info[i]) == EnemyMath.S_DEAD) continue;
                if (Vector3.Distance(pos[i], p) > radius + 4f) continue;
                target[i] = -1; lastHeard[i] = -100f; blindUntil[i] = Time.time + GadgetMath.SMOKE_SECONDS;
                info[i] = Pack(TypeOf(info[i]), EnemyMath.S_WANDER, HpOf(info[i]));
            }
            RequestSerialization();
        }

        /// <summary>爆薬：近くの敵に 3 回分のダメージ（置いた人が呼ぶ）。</summary>
        public void Blast(Vector3 worldPos, float radius)
        {
            if (info == null || world == null) return;
            int pid = Networking.LocalPlayer != null ? Networking.LocalPlayer.playerId : 0;
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0 || StateOf(info[i]) == EnemyMath.S_DEAD || TypeOf(info[i]) == EnemyMath.NUSHI) continue;
                if (Vector3.Distance(ToWorldL(shown[i]), worldPos) > radius) continue;
                if (Networking.IsOwner(gameObject)) NetHit(i, pid, 20);
                else SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetHit), i, pid, 20);
            }
        }

        // ---- 音（ハンターが気づく）----
        public void Noise(Vector3 worldPos, int kind)
        {
            if (state != null && kind != EnemyMath.NOISE_BLAST && state.HasModule(BackpackMath.MOD_SILENCER)) kind += 10;   // 防音材：音が半分の距離
            if (world == null || !world.IsReady()) return;
            Vector3 nl = ToLocal(worldPos);
            int packed = MineWorld.Pack(Mathf.Clamp((int)(nl.x + origin.x), 0, MineWorld.WX - 1), Mathf.Clamp((int)nl.y, 0, MineGen.SY - 1), Mathf.Clamp((int)(nl.z + origin.z), 0, MineWorld.WZ - 1));
            int pid = Networking.LocalPlayer != null ? Networking.LocalPlayer.playerId : 0;
            if (Networking.IsOwner(gameObject)) NetNoise(packed, kind, pid);
            else SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetNoise), packed, kind, pid);
        }

        [NetworkCallable(10)]
        public void NetNoise(int packed, int kind, int playerId)
        {
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (caller != null && caller.playerId != playerId) return;
            if (run != null && train != null && !train.IsMiner(playerId)) return;   // 拠点の人は獲物にならない
            if (info == null || info[0] < 0) return;
            Vector3 p = new Vector3((packed >> 18) - origin.x + 0.5f, packed & 127, ((packed >> 7) & 2047) - origin.z + 0.5f);   // 世界の座標 → 敵の区域の座標
            float r = EnemyMath.NoiseRadius(kind % 10, Rank()) * (kind >= 10 ? GadgetMath.SILENCER_MUL : 1f);
            if (Vector3.Distance(p, pos[0]) > r || (blindUntil != null && Time.time < blindUntil[0])) return;
            int t = TypeOf(info[0]);
            if (StateOf(info[0]) != EnemyMath.S_CHASE) { info[0] = Pack(t, EnemyMath.S_CHASE, 0); noticeUntil[0] = Time.time + EnemyMath.NOTICE_SECONDS; RequestSerialization(); }   // 吼えてから追う
            target[0] = playerId; lastHeard[0] = Time.time; wanderTo[0] = p;
        }

        // ---- 考える（持ち主だけ）----
        void Think(float dt)
        {
            byte[] b = EB();   // 足場は WFree（世界の座標）で読む。b は渡すだけ
            int rank = Rank();
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0) continue;
                int t = TypeOf(info[i]), st = StateOf(info[i]), hp = HpOf(info[i]);
                if (st == EnemyMath.S_DEAD) continue;
                Vector3 p = pos[i];
                // 追う相手の位置（ブロック単位）
                Vector3 goal = wanderTo[i];
                bool chasing = false;
                VRCPlayerApi tp = target[i] >= 0 ? VRCPlayerApi.GetPlayerById(target[i]) : null;
                if (t == EnemyMath.NUSHI && Time.time < staggerUntil) { info[i] = Pack(t, st, 0); continue; }   // ひるんで動けない
                if (t == EnemyMath.GRABBER) { ThinkGrabber(i, p, st, hp, dt); continue; }   // のけぞりの時計は「また狙うまで」に使う（止まらず天井へ戻る）
                if (Time.time < stunUntil[i] || Time.time < noticeUntil[i]) continue;                         // のけぞり・吼えている間は動かない
                if (Time.time < blindUntil[i]) { tp = null; target[i] = -1; st = EnemyMath.S_WANDER; }
                else if (t == EnemyMath.NUSHI)
                {
                    float forget = EnemyMath.NushiForgetSeconds(rank);
                    if (st == EnemyMath.S_CHASE && (tp == null || Time.time - lastHeard[i] > forget)) { st = EnemyMath.S_WANDER; target[i] = -1; tp = null; }
                    if (st == EnemyMath.S_CHASE && tp != null && IsDowned(tp.playerId)) { st = EnemyMath.S_WANDER; target[i] = -1; tp = null; }   // 倒れた人は狙わない（起こしに来た仲間まで倒さない）
                    if (st == EnemyMath.S_CHASE && tp != null)
                    {
                        Vector3 lpPos = ToLocal(tp.GetPosition());
                        // 近くに見えている間（8 ブロック）は見失わない
                        if (Vector3.Distance(lpPos, p) < 8f) lastHeard[i] = Time.time;
                        goal = lpPos; chasing = true;
                    }
                }
                else
                {
                    // 一番近い人（気づく距離の中）
                    float best = EnemyMath.SenseRange(t); tp = null;
                    VRCPlayerApi[] ps = VRCPlayerApi.GetPlayers(players);
                    int np = VRCPlayerApi.GetPlayerCount();
                    for (int k = 0; k < np && k < ps.Length; k++)
                    {
                        if (ps[k] == null) continue;
                        Vector3 lpos = ToLocal(ps[k].GetPosition());
                        if (!InWorldLocal(lpos)) continue;
                        float d = Vector3.Distance(lpos, p);
                        if (d < best) { best = d; tp = ps[k]; goal = lpos; }
                    }
                    if (tp == null && target[i] >= 0 && Time.time - lastHeard[i] < 6f)
                    {
                        VRCPlayerApi tp2 = VRCPlayerApi.GetPlayerById(target[i]);
                        if (tp2 != null) { tp = tp2; goal = ToLocal(tp2.GetPosition()); }
                    }
                    chasing = tp != null;
                    if (t == EnemyMath.MIMIC)
                    {
                        // ニセ鉱石：その場から 10 ブロックより遠くへは追わない（戻ってまた鉱石のふり）
                        if (chasing && Time.time < leashUntil[i]) { chasing = false; tp = null; target[i] = -1; }
                        if (chasing && Vector3.Distance(goal, home[i]) > 10f) { chasing = false; tp = null; target[i] = -1; leashUntil[i] = Time.time + 5f; }
                        if (chasing && st == EnemyMath.S_WANDER) noticeUntil[i] = Time.time + 1.0f;   // ふたを開けて威嚇してから
                        if (!chasing) goal = home[i];
                    }
                    if (t == EnemyMath.FIREFLY && !chasing && TorchGoal(i, p, dt)) goal = wanderTo[i];
                    st = chasing ? EnemyMath.S_CHASE : EnemyMath.S_WANDER;
                }
                if (!chasing && t != EnemyMath.MIMIC && !(t == EnemyMath.FIREFLY && torchAt >= 0))
                {
                    nextThink[i] -= dt;
                    if (nextThink[i] <= 0f || (new Vector2(goal.x - p.x, goal.z - p.z)).magnitude < 0.5f)
                    {
                        nextThink[i] = 3f + Random.value * 4f;
                        wanderTo[i] = home[i] + new Vector3(Random.Range(-6f, 6f), 0f, Random.Range(-6f, 6f));
                        goal = wanderTo[i];
                    }
                }
                float speed = t == EnemyMath.NUSHI ? (chasing ? EnemyMath.NushiChaseSpeed(rank, run != null && run.FastNushi()) : EnemyMath.NushiWanderSpeed())
                                                   : (chasing ? EnemyMath.ChaseSpeed(t) : EnemyMath.WanderSpeed(t));
                if (t == EnemyMath.MIMIC && !chasing) speed = 1.5f;   // 元の場所へ戻る
                Vector3 to = goal - p; to.y = 0f;
                float dist = to.magnitude;
                if (dist > 0.3f)
                {
                    Vector3 dir = to / dist;
                    yaw[i] = Mathf.Atan2(-dir.x, -dir.z) * Mathf.Rad2Deg;
                    float stepLen = Mathf.Min(dist, speed * dt);
                    if (chasing && dist < EnemyMath.AttackStartRange(t) * 0.7f) stepLen = 0f;
                    Move(i, t, b, p, dir, stepLen, dt, rank);
                }
                else if (!EnemyMath.Flies(t)) Fall(i, b);
                if (EnemyMath.Flies(t) && chasing) pos[i] = new Vector3(pos[i].x, Mathf.MoveTowards(pos[i].y, goal.y + 1.4f, speed * dt), pos[i].z);
                if (t == EnemyMath.FIREFLY && !chasing && torchAt >= 0) pos[i] = new Vector3(pos[i].x, Mathf.MoveTowards(pos[i].y, goal.y, speed * dt), pos[i].z);
                info[i] = Pack(t, st, t == EnemyMath.NUSHI ? 0 : hp);
            }
        }

        int torchAt = -1;   // TorchGoal が見つけた松明の番号（-1 = 無し）

        /// <summary>火虫：近く（14 ブロック）に灯った松明があれば、そこへ向かう。そばに 5 秒いたら食べてしまう（全員の手元で消す）。</summary>
        bool TorchGoal(int i, Vector3 p, float dt)
        {
            torchAt = -1;
            if (gadgets == null || gadgets.torches == null) return false;
            float best = 14f;
            for (int k = 0; k < gadgets.torches.Length; k++)
            {
                Transform tr = gadgets.torches[k];
                if (tr == null || !tr.gameObject.activeSelf) continue;
                Vector3 tl = ToLocal(tr.position);
                float d = Vector3.Distance(tl, p);
                if (d < best) { best = d; torchAt = k; wanderTo[i] = tl + Vector3.up * 0.8f; }
            }
            if (torchAt < 0) { torchEat[i] = 0f; return false; }
            if (best < 1.6f)
            {
                torchEat[i] += dt;
                if (torchEat[i] > 5f) { torchEat[i] = 0f; gadgets.SendCustomNetworkEvent(NetworkEventTarget.All, "NetTorchOut", torchAt, gadgets.torches[torchAt].position); }
            }
            else torchEat[i] = 0f;
            return true;
        }

        /// <summary>
        /// 天井つかみ（持ち主）：天井で待つ（S_WANDER）→ 真下を通った人へ落ちる（S_CHASE）→ つかむ（S_ATTACK、6 秒）→ 天井へ戻る。
        /// 叩かれると放す（NetHit）。
        /// </summary>
        void ThinkGrabber(int i, Vector3 p, int st, int hp, float dt)
        {
            VRCPlayerApi tp = target[i] >= 0 ? VRCPlayerApi.GetPlayerById(target[i]) : null;
            if (st != EnemyMath.S_WANDER && (tp == null || IsDowned(tp.playerId) || !InMineBounds(tp.GetPosition()))) { st = EnemyMath.S_WANDER; target[i] = -1; tp = null; }   // 鉱山を出た人は追わない
            if (st == EnemyMath.S_WANDER)
            {
                pos[i] = Vector3.MoveTowards(p, home[i], 2f * dt);   // 天井へ這い戻る
                if (Vector3.Distance(pos[i], home[i]) < 0.2f && Time.time >= stunUntil[i])
                {
                    VRCPlayerApi[] ps = VRCPlayerApi.GetPlayers(players);
                    int np = VRCPlayerApi.GetPlayerCount();
                    for (int k = 0; k < np && k < ps.Length; k++)
                    {
                        if (ps[k] == null || IsDowned(ps[k].playerId) || !InMineBounds(ps[k].GetPosition())) continue;
                        Vector3 l = ToLocal(ps[k].GetPosition());
                        float hd = new Vector2(l.x - p.x, l.z - p.z).magnitude;
                        if (hd < EnemyMath.SenseRange(EnemyMath.GRABBER) && l.y < p.y && p.y - l.y < 10f && OpenBelow(p, l.y))
                        { target[i] = ps[k].playerId; st = EnemyMath.S_CHASE; nextBreak[i] = Time.time + 3f; break; }   // 真下が空いている人だけ
                    }
                }
            }
            else
            {
                Vector3 goal = ToLocal(tp.GetPosition()) + Vector3.up * 1.0f;
                if (st == EnemyMath.S_CHASE)
                {
                    Vector3 step = Mathf.Abs(p.y - goal.y) > 0.3f ? new Vector3(p.x, goal.y, p.z) : goal;   // まっすぐ下へ落ちてから寄る（斜めに壁へ当たらない）
                    Vector3 np = Vector3.MoveTowards(p, step, EnemyMath.ChaseSpeed(EnemyMath.GRABBER) * dt);
                    // 岩の中へは入らない・3 秒で届かなければあきらめて天井へ戻る
                    if (!WFree(Mathf.FloorToInt(np.x), Mathf.FloorToInt(np.y), Mathf.FloorToInt(np.z), 1) || Time.time > nextBreak[i])
                    { st = EnemyMath.S_WANDER; target[i] = -1; stunUntil[i] = Time.time + 4f; }
                    else
                    {
                        pos[i] = np;
                        if (Vector3.Distance(pos[i], goal) < 0.4f) { st = EnemyMath.S_ATTACK; nextBreak[i] = Time.time + 6f; }
                    }
                }
                else
                {
                    pos[i] = goal;
                    if (Time.time > nextBreak[i]) { st = EnemyMath.S_WANDER; target[i] = -1; stunUntil[i] = Time.time + 4f; }
                }
            }
            info[i] = Pack(EnemyMath.GRABBER, st, hp);
        }

        bool InMineBounds(Vector3 worldPos)
        {
            return InWorldLocal(ToLocal(worldPos));
        }

        /// <summary>天井つかみ p の真下が、高さ toY まで空いているか（別の坑道の人はつかまない）。</summary>
        bool OpenBelow(Vector3 p, float toY)
        {
            int x = Mathf.FloorToInt(p.x) + (int)origin.x, z = Mathf.FloorToInt(p.z) + (int)origin.z;
            for (int y = Mathf.FloorToInt(p.y) - 1; y > Mathf.FloorToInt(toY); y--) if (world.BlockAt(x, y, z) != MineGen.AIR) return false;
            return true;
        }

        void Move(int i, int t, byte[] b, Vector3 p, Vector3 dir, float stepLen, float dt, int rank)
        {
            if (stepLen <= 0f) return;
            int h = EnemyMath.BodyHeight(t);
            Vector3 np = p + dir * stepLen;
            if (EnemyMath.Flies(t))
            {
                if (WFree(Mathf.FloorToInt(np.x), Mathf.FloorToInt(np.y), Mathf.FloorToInt(np.z), 1)) pos[i] = np;
                return;
            }
            float ny = WStep(p.x, p.y, p.z, np.x, np.z, h);
            if (ny > -900f) { pos[i] = new Vector3(np.x, ny, np.z); return; }
            // ふさがれた：ハンターは壊して進む、ほかは横へよける
            if (t == EnemyMath.NUSHI && StateOf(info[i]) == EnemyMath.S_CHASE)
            {
                nextBreak[i] -= dt;
                if (nextBreak[i] <= 0f)
                {
                    nextBreak[i] = EnemyMath.NushiBreakSeconds(rank);
                    int x = Mathf.FloorToInt(np.x) + (int)origin.x, y = Mathf.FloorToInt(p.y + 0.01f), z = Mathf.FloorToInt(np.z) + (int)origin.z;
                    for (int k = 0; k < h; k++) if (world.BlockAt(x, y + k, z) != MineGen.AIR && !MineGen.IsBorder(x, y + k, z) && !world.Unbreakable(world.BlockAt(x, y + k, z))) world.Dig(x, y + k, z);   // 迷宮の壁・段は壊さない
                }
                return;
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 side = Quaternion.Euler(0f, 70f * s, 0f) * dir;
                Vector3 sp = p + side * stepLen;
                float sy = WStep(p.x, p.y, p.z, sp.x, sp.z, h);
                if (sy > -900f) { pos[i] = new Vector3(sp.x, sy, sp.z); return; }
            }
            nextThink[i] = 0f;   // 行き止まり：別の所へ
        }

        void Fall(int i, byte[] b)
        {
            Vector3 p = pos[i];
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y + 0.01f), z = Mathf.FloorToInt(p.z);
            if (y > 1 && WFree(x, y - 1, z, 1)) pos[i] = new Vector3(p.x, y - 1, p.z);
        }

        bool IsDowned(int playerId)
        {
            for (int k = 0; k < 16; k++) if (downedId[k] == playerId) return true;
            return false;
        }

        // ---- 倒れた仲間 ----
        public void ReportDowned()
        {
            int pid = Networking.LocalPlayer != null ? Networking.LocalPlayer.playerId : -1;
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetDowned), pid);
        }

        public void ReportStoodUp()
        {
            int pid = Networking.LocalPlayer != null ? Networking.LocalPlayer.playerId : -1;
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetRevived), pid);
        }

        [NetworkCallable(5)]
        public void NetDowned(int playerId)
        {
            Ensure();
            for (int i = 0; i < 16; i++) if (downedId[i] == playerId) return;
            for (int i = 0; i < 16; i++) if (downedId[i] < 0) { downedId[i] = playerId; downedAt[i] = Time.time; break; }
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && lp.playerId != playerId && run != null && run.InMine())
            {
                VRCPlayerApi who = VRCPlayerApi.GetPlayerById(playerId);
                hud.Alert(who != null ? who.displayName : "DOWN");
            }
        }

        [NetworkCallable(5)]
        public void NetRevived(int playerId)
        {
            Ensure();
            for (int i = 0; i < 16; i++) if (downedId[i] == playerId) downedId[i] = -1;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && lp.playerId == playerId && run != null) run.Revived();
        }

        void ReviveCheck(VRCPlayerApi lp, Vector3 me, bool inMine)
        {
            int near = -1;
            if (inMine && !run.IsDowned())
                for (int i = 0; i < 16; i++)
                {
                    if (downedId[i] < 0 || downedId[i] == lp.playerId) continue;
                    VRCPlayerApi who = VRCPlayerApi.GetPlayerById(downedId[i]);
                    if (who == null) { downedId[i] = -1; continue; }
                    if (Vector3.Distance(who.GetPosition(), me) < 1.8f) { near = downedId[i]; break; }
                }
            if (near < 0) { reviveHold = 0f; reviveWho = -1; return; }
            if (near != reviveWho) { reviveWho = near; reviveHold = 0f; }
            reviveHold += Time.deltaTime;
            hud.Override("起こしている… " + Hud.Bar(reviveHold / 3f));
            if (reviveHold >= 3f)
            {
                reviveHold = 0f; reviveWho = -1;
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetRevived), near);
            }
        }

        /// <summary>灯り食いが近くにいるか（ランプを暗くする）。</summary>
        public bool LampEaterNear(Vector3 me)
        {
            if (info == null) return false;
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0 || TypeOf(info[i]) != EnemyMath.LAMP || StateOf(info[i]) == EnemyMath.S_DEAD) continue;
                if (Vector3.Distance(ToWorldL(shown[i]), me) < 4f) return true;
            }
            return false;
        }
    }
}
