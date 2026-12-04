using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;

namespace BlockWorld
{
    /// <summary>
    /// みんなで乗る出動トロッコ（3 両・6 席）。ルールは TrainMath。
    ///
    /// 乗り込み：席（TrainSeat の VRCStation）に座る。席の出入りは全員の手元で起きるので、だれがどの席かは各自が持つ。
    /// 出発：隊長（いちばん前の席の人）がレバー（TrainLever）を引く → 持ち主になって「出発した時刻（サーバー時刻）」と
    ///       ランク・乗り込んだ人数を送る。あとは全員が時刻だけから同じ動きを計算する（位置は送らない）。
    /// 秒読み 10 秒：鐘（始めと最後の 3 秒）、最後の 3 秒で遮断の棒が下りる、信号 赤 → 黄 → 緑。
    /// 走る：加速 → 一定 → 減速で道（pathPoints）をたどり、レールの継ぎ目で揺れる。
    /// 着いた：乗っていた人は席を降りて arrival へ（鉱山の入口）。onArrive に知らせる。少し待って乗り場へ戻す。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class DepartureTrain : UdonSharpBehaviour
    {
        [Header("動く物")]
        public Transform train;                 // トロッコ（席・レバーもこの下）
        public Transform[] pathPoints;          // 走る道（最初が乗り場）。トロッコと同じ親の下に置く
        public Transform[] gateArms;            // 遮断の棒（蝶番が原点。上がった向きから 80° 下りる）
        public GameObject[] signalLamps;        // 0 赤・1 黄・2 緑
        public Transform rankCrystal;           // 先頭のランクの結晶（ランクの色に）
        public Renderer rankCrystalRenderer;

        [Header("音（あれば）")]
        public AudioSource bell;
        public AudioSource rumble;

        [Header("席（降ろすため）")]
        public VRC.SDK3.Components.VRCStation[] stations;

        [Header("着いたら")]
        public Transform arrival;
        public UdonSharpBehaviour onArrive;
        public string onArriveEvent = "OnTrainArrived";

        [Header("表示")]
        public TMPro.TextMeshPro board;         // 乗り場の行き先の板（人数・ランク・秒読み）
        public TMPro.TextMeshPro[] rankLabels;
        public Transform[] rankLabelTfs;        // 同じ文字の位置（Udon は TextMeshPro.transform を使えない）  // ランクの結晶の上の ★1〜★6（選んでいる物・選べない物が分かる）
        public PlayerState player;              // 隊長の拠点レベルと許可証（選べる一番上のランク）
        int[] evBuf = new int[4], rBuf = new int[8];
        int infoSeed = -1, infoRank = -1; string infoText = "";
        // 今、鉱山にいる人（RunController が着いた・帰った・死んだときに知らせる）。いる間は次の出発をしない
        int[] miners = new int[90];
        public const float MAX_RUN = 1000f;   // 知らせが届かない人のための保険（一番長い潜り ＋ 余り）

        [UdonSynced] public int state;
        [UdonSynced] public int departMs;       // 秒読みを始めたサーバー時刻（ミリ秒）
        [UdonSynced] public int rank = 1;
        [UdonSynced] public int bet;            // 賭け（悪魔の釜）：0 なし・1 ノルマ ×1.5・2 ノルマ ×2。払いも同じ倍率
        [UdonSynced] public int seed;
        [UdonSynced] public int nextSeed;       // 次の鉱山の種（先に決めておき、拠点にいる間に各自が作っておく）
        [UdonSynced] public int riderMask;      // 出発のときに乗っていた席（ビット）
        [UdonSynced] public int cartSeed;       // 帰りのトロッコを呼んだ回の種（呼んでいなければ別の値）
        [UdonSynced] public Vector3 cartPos;    // 呼んだ所
        [UdonSynced] public int cartCaller;     // 呼んだ人（笛を使うのはこの人だけ）
        [UdonSynced] public int mapEpoch = int.MinValue;   // 今の地図の期（誰も潜っていない時だけ進む）
        [UdonSynced] public int salt;           // インスタンスの塩（最初の持ち主が決める）
        public MineWorld world;                 // 地図を作り終えるまで出発できない
        float hostSent;
        [UdonSynced] public int day;            // 出発のときの隊長の日付（相場の良い鉱石。全員同じ鉱山を作るため）

        int[] riders;                           // 席 i に座っている人の playerId（-1 = 空き）
        float[] px, py, pz;
        float pathLen, rideSec;
        float[] buf6;
        int lastBell = -1;
        bool arrivedLocal;
        Quaternion[] gateUp;
        Vector3 homePos; Quaternion homeRot;
        int mySeat = -1;

        public const float RETURN_AFTER = 6f;   // 着いてから乗り場へ戻るまで

        /// <summary>席の配列（途中参加で、Start より先に OnStationEntered が来ても動くように）。</summary>
        void Ensure()
        {
            if (riders != null) return;
            riders = new int[TrainMath.SEATS];
            for (int i = 0; i < riders.Length; i++) riders[i] = -1;
            buf6 = new float[6];
        }

        void Start()
        {
            Ensure();
            int n = pathPoints.Length;
            px = new float[n]; py = new float[n]; pz = new float[n];
            // 道の点もトロッコも、同じ親（拠点の根。z を −1 倍にした右手系のデータの空間）の中のローカル座標で扱う
            for (int i = 0; i < n; i++) { Vector3 p = pathPoints[i].localPosition; px[i] = p.x; py[i] = p.y; pz[i] = p.z; }
            pathLen = TrainMath.PathLength(px, py, pz, n);
            rideSec = TrainMath.RideSeconds(pathLen);
            homePos = train.localPosition; homeRot = train.localRotation;
            gateUp = new Quaternion[gateArms.Length];
            for (int i = 0; i < gateArms.Length; i++) gateUp[i] = gateArms[i].localRotation;
        }

        // ---- 席（TrainSeat から呼ばれる）----
        public void SeatEntered(int seat, int playerId)
        {
            Ensure();
            if (seat < 0 || seat >= riders.Length) return;
            riders[seat] = playerId;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && lp.playerId == playerId) mySeat = seat;
        }

        public void SeatExited(int seat, int playerId)
        {
            Ensure();
            if (seat < 0 || seat >= riders.Length) return;
            if (riders[seat] == playerId) riders[seat] = -1;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && lp.playerId == playerId && mySeat == seat) mySeat = -1;
        }

        public bool IsLocalLeader()
        {
            Ensure();
            int s = TrainMath.LeaderSeat(riders);
            VRCPlayerApi lp = Networking.LocalPlayer;
            return s >= 0 && lp != null && riders[s] == lp.playerId;
        }

        /// <summary>ランクの台（★の結晶）を触ったとき。乗り込み中ならだれでも選べ、出発のときに隊長の拠点レベルで確かめる。</summary>
        public void SelectRank(int r)
        {
            return;   // ランクはインスタンスの主の拠点レベルで決まる（選べない）
            // 持ち主だけが変える（ほかの人が持ち主を取ると、同時に引いたレバーの出発を取り消してしまう）
        }

        /// <summary>賭けの台を触ったとき（乗り込み中ならだれでも）。</summary>
        public void SelectBet(int b)
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (me != null && !me.isMaster) return;
            if (state != TrainMath.STATE_BOARDING || b < 0 || b > 3) return;
            if (Networking.IsOwner(gameObject)) NetSelectBet(b);
            else SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner, nameof(NetSelectBet), b);
        }

        /// <summary>今の回のノルマ（トロッコを呼んだ回は上がった分）。</summary>
        public int CurrentQuota() { int q = RunQuota(); return cartSeed == departMs && departMs != 0 ? Mathf.CeilToInt(q * RunRules.CALL_QUOTA_MUL) : q; }

        /// <summary>帰りのトロッコを呼ぶ（持ち主が決める：1 回の潜りに 1 回・ノルマ前だけ。2 人が同時に呼んでも先の 1 人だけ）。</summary>
        [NetworkCallable(5)]
        public void NetRequestCart(Vector3 at, int playerId, int runId)
        {
            VRCPlayerApi c = NetworkCalling.CallingPlayer;
            if (c == null || c.playerId != playerId || !IsMiner(playerId)) return;   // 呼んだ本人・潜っている人だけ
            if (!Networking.IsOwner(gameObject) || runId != departMs || cartSeed == departMs || Haul() >= RunQuota()) return;
            if (Vector3.Distance(c.GetPosition(), at) > 4f) at = c.GetPosition();   // 呼んだ人の足もと
            cartSeed = departMs; cartPos = at; cartCaller = playerId;
            RequestSerialization();
        }

        [NetworkCallable(10)]
        public void NetSelectBet(int b)
        {
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (caller != null && !caller.isMaster) return;   // 賭けはインスタンスの主が決める（ほかの人が勝手に全員を巻き込めない）
            if (!Networking.IsOwner(gameObject) || state != TrainMath.STATE_BOARDING || b < 0 || b > 3) return;
            bet = b == 3 && rank < 4 ? 2 : b;   // ×3 は ★4 から
            RequestSerialization();
        }

        /// <summary>今の回の賭けの倍率（ノルマと払い）。</summary>
        public float BetMul() { return runBet == 3 ? 3f : 1f + 0.5f * runBet; }
        public static string BetText(int b) { return b == 0 ? "" : b == 1 ? "賭け ×1.5" : b == 2 ? "賭け ×2" : "賭け ×3"; }

        [NetworkCallable(5)]
        public void NetHostRank(int r)
        {
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (caller != null && !caller.isMaster) return;   // インスタンスの主からだけ
            if (!Networking.IsOwner(gameObject) || state != TrainMath.STATE_BOARDING || r < 1 || r > RunRules.RANKS) return;
            rank = r;
            if (bet == 3 && rank < 4) bet = 2;
            RequestSerialization();
        }

        void NetSelectRank(int r)
        {
            if (!Networking.IsOwner(gameObject) || state != TrainMath.STATE_BOARDING || r < 1 || r > RunRules.RANKS) return;
            rank = r;
            if (bet == 3 && rank < 4) bet = 2;   // ×3 は ★4 から
            RequestSerialization();
        }

        /// <summary>退室した人：座っていた席と「鉱山にいる人」から外す（座ったまま出ると席が空かず、出発できなくなる）。</summary>
        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            if (player == null) return;
            int id = player.playerId;
            if (riders != null) for (int i = 0; i < riders.Length; i++) if (riders[i] == id) riders[i] = -1;
            bool wasMiner = false;
            for (int i = 0; i < miners.Length; i++) if (miners[i] == id) { miners[i] = 0; wasMiner = true; }
            // 潜っている途中で抜けた人：ノルマの人数から外す（残った人が全員分を背負わないように）
            if (wasMiner && Haul() < RunQuota()) { if (leftRun != departMs) { leftRun = departMs; leftN = 0; } leftN++; }
        }

        /// <summary>レバー（TrainLever から）。隊長だけが引ける。</summary>
        public int MinersInMine()
        {
            int n = 0;
            for (int i = 0; i < miners.Length; i++) if (miners[i] > 0 && VRCPlayerApi.GetPlayerById(miners[i]) != null) n++;
            return n;
        }

        [NetworkCallable(10)]
        public void NetMinerIn(int playerId)
        {
            VRCPlayerApi c = NetworkCalling.CallingPlayer;
            if (c != null && c.playerId != playerId) return;   // 自分の分だけ
            for (int i = 0; i < miners.Length; i++) if (miners[i] == playerId) return;
            for (int i = 0; i < miners.Length; i++) if (miners[i] <= 0) { miners[i] = playerId; return; }
        }

        // ---- ノルマ：帰りのトロッコに積んだ値打ちの合計（その回の種ごと。全員の手元で同じように足す）----
        //   回の番号は出発の時刻（departMs）。同じ 1 時間に何度潜っても前の回の分は残らない
        int haulSeed = int.MinValue, haul;

        [NetworkCallable(10)]
        public void NetHaul(int runId, int value)
        {
            VRCPlayerApi c = NetworkCalling.CallingPlayer;
            if (c != null && !IsMiner(c.playerId)) return;                                    // 潜っている人からだけ
            if (runId != departMs || value <= 0 || value > MaxHaulPerLoad()) return;          // 1 回に積める量を越える値は捨てる
            if (haulSeed != departMs) { haulSeed = departMs; haul = 0; }
            haul += value;
        }

        /// <summary>1 回の積み込みで届きうる上限（バックパック最大 × 最高値 × 倍率の余裕）。</summary>
        int MaxHaulPerLoad() { return Mathf.Max(5000, Mathf.CeilToInt(RunQuota() * 1.5f)); }

        public bool IsMiner(int id) { for (int i = 0; i < miners.Length; i++) if (miners[i] == id) return true; return RiderOfRun(id); }
        bool RiderOfRun(int id)
        {
            if (riders == null) return false;
            for (int i = 0; i < riders.Length; i++) if (riders[i] == id && (runMask & (1 << i)) != 0) return true;
            return false;
        }

        /// <summary>今の回の番号（出発の時刻）。</summary>
        public int RunId() { return departMs; }

        /// <summary>今の回に積んだ値打ちの合計。</summary>
        public int Haul() { return haulSeed == departMs ? haul : 0; }

        int runMask, runRank = 1, runBet;
        bool seatsLocked;   // 出発のときに乗っていた席（riderMask は乗り場へ戻ると 0 になるので覚えておく）

        /// <summary>今の回のノルマ（出発のときに乗っていた人数で決まる。全員同じ）。</summary>
        public int RunQuota() { return Mathf.RoundToInt(RunRules.Quota(seed, runRank, QuotaPeople()) * BetMul() / 10f) * 10; }
        int leftRun = int.MinValue, leftN;
        int QuotaPeople() { int n = RunRules.CountBits(runMask) - (leftRun == departMs ? leftN : 0); return n < 1 ? 1 : n; }

        // 倒れて失った人の数（その回の種ごと。全員帰還の協力ボーナスに使う）
        int deathSeed = int.MinValue, deaths;
        [NetworkCallable(10)]
        public void NetMinerDied(int runId)
        {
            VRCPlayerApi c = NetworkCalling.CallingPlayer;
            if (c != null && !IsMiner(c.playerId)) return;
            if (runId != departMs) return;
            if (deathSeed != departMs) { deathSeed = departMs; deaths = 0; }
            deaths++;
        }
        public int Deaths() { return deathSeed == departMs ? deaths : 0; }
        public int RunMiners() { return RunRules.CountBits(runMask); }

        [NetworkCallable(10)]
        public void NetMinerOut(int playerId)
        {
            VRCPlayerApi c = NetworkCalling.CallingPlayer;
            if (c != null && c.playerId != playerId) return;
            for (int i = 0; i < miners.Length; i++) if (miners[i] == playerId) miners[i] = 0;
        }

        public void PullLever()
        {
            if (state != TrainMath.STATE_BOARDING || !IsLocalLeader()) return;
            // 前の隊が鉱山にいる間は出ない（同じ鉱山を作り直すと、中の人が岩に埋まる）
            if (MinersInMine() > 0 && departMs != 0 && Since() < TrainMath.COUNTDOWN + rideSec + MAX_RUN)
            {
                if (player != null && player.hud != null) player.hud.Deny();
                return;
            }
            // 大地がうごめいている間（地図を作っている間）は出ない
            if (world != null && (!world.IsReady() || world.currentSeed != nextSeed))
            {
                if (player != null && player.hud != null) { player.hud.Deny(); player.hud.Message("大地がうごめいている…", 2f); }
                return;
            }
            if (TrainMath.RiderCount(riders) <= 0) return;
            Networking.SetOwner(Networking.LocalPlayer, gameObject);
            state = TrainMath.STATE_COUNTDOWN;
            departMs = Networking.GetServerTimeInMilliseconds();
            seed = nextSeed != 0 ? nextSeed : departMs ^ 0x5bd1e995;   // 先に作り始めた鉱山をそのまま使う
            day = PlayerState.Today();
            int mask = 0;
            for (int i = 0; i < riders.Length; i++) if (riders[i] >= 0) mask |= 1 << i;
            riderMask = mask;
            RequestSerialization();
        }

        float Since()
        {
            int now = Networking.GetServerTimeInMilliseconds();
            return (now - departMs) / 1000f;   // サーバー時刻は約 24 日で一周するが、差なら問題ない
        }

        void Update()
        {
            // 持ち主：乗り場にいる間、次の種が無い（または今の回で使った）なら新しく決める
            // 持ち主：60 分ごとに地図の期を進める（誰も潜っていない時だけ）。ランクはインスタンスの主の拠点レベル
            if (Networking.IsOwner(gameObject))
            {
                bool changed = false;
                if (salt == 0) { salt = (Networking.GetServerTimeInMilliseconds() ^ 0x2545F491) | 1; changed = true; }
                int now = MapCycle.Epoch(Networking.GetServerTimeInMilliseconds());
                if (state == TrainMath.STATE_BOARDING && (mapEpoch == int.MinValue || MapCycle.CanAdvance(mapEpoch, now, MinersInMine() > 0)))
                {
                    mapEpoch = now; changed = true;
                }
                if (state == TrainMath.STATE_BOARDING && mapEpoch != int.MinValue && nextSeed != MapCycle.SeedOf(mapEpoch, salt)) { nextSeed = MapCycle.SeedOf(mapEpoch, salt); changed = true; }
                if (changed) RequestSerialization();
            }
            if (Networking.IsMaster && player != null && state == TrainMath.STATE_BOARDING && Time.time > hostSent)
            {
                int hr = MapCycle.RankOf(player.MaxRank());
                if (hr != rank)
                {
                    hostSent = Time.time + 2f;
                    if (Networking.IsOwner(gameObject)) NetHostRank(hr);
                    else SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner, nameof(NetHostRank), hr);
                }
            }
            float since = state == TrainMath.STATE_BOARDING ? 0f : Since();
            int st = state;
            if (riderMask != 0 && st != TrainMath.STATE_BOARDING) { runMask = riderMask; runRank = rank; runBet = bet; }   // 乗り場で次の ★ を選んでも変わらない
            // 秒読みと走っている間は席を降りられない（降りた人までノルマの人数に数えてしまう）
            bool locked = st == TrainMath.STATE_COUNTDOWN || st == TrainMath.STATE_RIDE;
            if (locked != seatsLocked && stations != null)
            {
                seatsLocked = locked;
                for (int i = 0; i < stations.Length; i++) if (stations[i] != null) stations[i].disableStationExit = locked;
            }
            // 時刻から今の段階を決める（持ち主の送り直しを待たずに全員が同じに進む）
            if (st == TrainMath.STATE_COUNTDOWN && since >= TrainMath.COUNTDOWN) st = TrainMath.STATE_RIDE;
            if (st == TrainMath.STATE_RIDE && since >= TrainMath.COUNTDOWN + rideSec) st = TrainMath.STATE_ARRIVED;

            // 信号・遮断の棒・鐘
            int sig = TrainMath.Signal(st, since);
            for (int i = 0; i < signalLamps.Length; i++) if (signalLamps[i] != null) signalLamps[i].SetActive(i == sig);
            float close = st == TrainMath.STATE_BOARDING ? 0f : TrainMath.GateClose(since);
            for (int i = 0; i < gateArms.Length; i++) gateArms[i].localRotation = gateUp[i] * Quaternion.Euler(0f, 0f, -80f * close);
            if (st == TrainMath.STATE_COUNTDOWN)
            {
                int left = TrainMath.CountdownLeft(since);
                if (left != lastBell && (left == 10 || left <= 3))
                {
                    lastBell = left;
                    if (bell != null) bell.Play();
                }
            }
            else lastBell = -1;

            // 走る
            if (st == TrainMath.STATE_RIDE || st == TrainMath.STATE_ARRIVED)
            {
                float t = since - TrainMath.COUNTDOWN;
                float d = TrainMath.DistanceAt(t, pathLen);
                TrainMath.PointAt(px, py, pz, px.Length, d, buf6);
                float v = (TrainMath.DistanceAt(t + 0.05f, pathLen) - d) / 0.05f;
                Vector3 pos = new Vector3(buf6[0], buf6[1] + TrainMath.Rattle(d, v / TrainMath.VMAX), buf6[2]);
                Vector3 dir = new Vector3(buf6[3], buf6[4], buf6[5]);
                train.localPosition = pos;
                train.localRotation = Quaternion.LookRotation(-dir, Vector3.up);   // モデルの前（-Z）を進む向きへ
                if (rumble != null)
                {
                    if (!rumble.isPlaying && v > 0.2f) rumble.Play();
                    rumble.volume = Mathf.Clamp01(v / TrainMath.VMAX);
                }
            }
            else
            {
                train.localPosition = homePos; train.localRotation = homeRot;
                if (rumble != null && rumble.isPlaying) rumble.Stop();
            }

            // 着いた：乗っていた人は鉱山の入口へ
            if (st == TrainMath.STATE_ARRIVED && !arrivedLocal)
            {
                arrivedLocal = true;
                if (mySeat >= 0 && (riderMask & (1 << mySeat)) != 0) ArriveLocal();
            }
            if (st == TrainMath.STATE_BOARDING) arrivedLocal = false;

            // 持ち主は、着いて少ししたら乗り場へ戻す
            if (st == TrainMath.STATE_ARRIVED && Networking.IsOwner(gameObject) && since >= TrainMath.COUNTDOWN + rideSec + RETURN_AFTER)
            {
                state = TrainMath.STATE_BOARDING; riderMask = 0;
                RequestSerialization();
            }

            UpdateBoard(st, since);
        }

        void ArriveLocal()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null) return;
            // 席に座ったままでは瞬間移動できないので、先に降ろしてから数フレーム後に送る
            if (stations != null && mySeat >= 0 && mySeat < stations.Length && stations[mySeat] != null) stations[mySeat].ExitStation(lp);
            if (onArrive != null) onArrive.SendCustomEventDelayedFrames(onArriveEvent, 3);
            else if (arrival != null) SendCustomEventDelayedFrames(nameof(TeleportToArrival), 3);
            mySeat = -1;
        }

        public void TeleportToArrival()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && arrival != null) lp.TeleportTo(arrival.position, arrival.rotation);
        }

        void UpdateRankLabels()
        {
            if (rankLabels == null) return;
            int maxRank = player != null ? player.MaxRank() : 1;
            float now = Time.time;
            for (int r = 1; r <= rankLabels.Length; r++)
            {
                TMPro.TextMeshPro t = rankLabels[r - 1];
                if (t == null) continue;
                bool sel = r == rank, locked = r > maxRank;
                t.color = sel ? new Color(1f, 0.82f, 0.25f) : locked ? new Color(0.42f, 0.42f, 0.45f) : new Color(0.95f, 0.95f, 0.95f);
                float s = sel ? 1.35f + 0.08f * Mathf.Sin(now * 4f) : locked ? 0.8f : 1f;
                if (rankLabelTfs != null && r - 1 < rankLabelTfs.Length && rankLabelTfs[r - 1] != null) rankLabelTfs[r - 1].localScale = new Vector3(s, s, -s);
                t.text = sel ? "▼\n★" + r : "★" + r;
            }
        }

        void UpdateBoard(int st, float since)
        {
            UpdateRankLabels();
            if (board == null) return;
            int n = TrainMath.RiderCount(riders);
            string stars = "";
            for (int i = 0; i < rank; i++) stars += "★";
            if (st == TrainMath.STATE_BOARDING)
            {
                int busy = MinersInMine();
                if (busy > 0) { board.text = stars + "\n<color=#ff8a7a>IN MINE  " + busy + "</color>\n" + Haul() + " / " + CurrentQuota(); return; }
                string seats = ""; for (int i = 0; i < TrainMath.SEATS; i++) seats += i < n ? "●" : "○";   // 乗っている人を点で
                string bio = nextSeed != 0 ? "\n<size=70%><color=#d070ff>" + MapCycle.SeasonName(MapCycle.Season(nextSeed, rank)) + (MineBiome.Of(nextSeed, rank) != MineBiome.NONE ? "・" + MineBiome.Name(MineBiome.Of(nextSeed, rank)) : "") + "</color>"
                    + (world != null && !world.IsReady() ? "\n<color=#ff9a6a>大地がうごめいている…</color>" : "") + "</size>" : "";
                board.text = stars + bio + (bet > 0 ? "  <color=#ffb04a>×" + (bet == 1 ? "1.5" : bet == 2 ? "2" : "3") + "</color>" : "") + "\n" + seats;
                return;
            }
            // 出発したら、その回のイベントと縛り（種とランクで全員同じ）
            if (seed != infoSeed || rank != infoRank)
            {
                infoSeed = seed; infoRank = rank;
                int ne = RunRules.DrawEvents(seed, rank, evBuf), nr = RunRules.DrawRestrictions(seed, rank, rBuf);
                string ev = "", rs = "";
                for (int i = 0; i < ne; i++) ev += (i > 0 ? "・" : "") + MineEvents.Name(evBuf[i]);
                for (int i = 0; i < nr; i++) rs += (i > 0 ? "・" : "") + RunController.RestrictionName(rBuf[i]);
                infoText = "\n<size=75%><color=#ffd24a>" + ev + "</color>" + (rs.Length > 0 ? "\n<color=#ff8a7a>" + rs + "</color>" : "") + "</size>";
            }
            string info = infoText + "\n<size=75%><color=#7dd8ff>QUOTA " + RunQuota() + "</color></size>";
            if (st == TrainMath.STATE_COUNTDOWN) board.text = "<size=160%>" + TrainMath.CountdownLeft(since) + "</size>  " + stars + info;
            else board.text = stars + info;
        }
    }
}
