using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// みんなで乗る出動トロッコ（2 両・4 席）。ルールは TrainMath。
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

        [UdonSynced] public int state;
        [UdonSynced] public int departMs;       // 秒読みを始めたサーバー時刻（ミリ秒）
        [UdonSynced] public int rank = 1;
        [UdonSynced] public int seed;
        [UdonSynced] public int riderMask;      // 出発のときに乗っていた席（ビット）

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

        void Start()
        {
            riders = new int[TrainMath.SEATS];
            for (int i = 0; i < riders.Length; i++) riders[i] = -1;
            buf6 = new float[6];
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
            if (seat < 0 || seat >= riders.Length) return;
            riders[seat] = playerId;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && lp.playerId == playerId) mySeat = seat;
        }

        public void SeatExited(int seat, int playerId)
        {
            if (seat < 0 || seat >= riders.Length) return;
            if (riders[seat] == playerId) riders[seat] = -1;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && lp.playerId == playerId && mySeat == seat) mySeat = -1;
        }

        public bool IsLocalLeader()
        {
            int s = TrainMath.LeaderSeat(riders);
            VRCPlayerApi lp = Networking.LocalPlayer;
            return s >= 0 && lp != null && riders[s] == lp.playerId;
        }

        /// <summary>ランクの台（★の結晶）を触ったとき。乗り込み中ならだれでも選べ、出発のときに隊長の拠点レベルで確かめる。</summary>
        public void SelectRank(int r)
        {
            if (state != TrainMath.STATE_BOARDING || r < 1 || r > RunRules.RANKS) return;
            Networking.SetOwner(Networking.LocalPlayer, gameObject);
            rank = r;
            RequestSerialization();
        }

        /// <summary>レバー（TrainLever から）。隊長だけが引ける。</summary>
        public void PullLever()
        {
            if (state != TrainMath.STATE_BOARDING || !IsLocalLeader()) return;
            int baseLevel = 0;   // TODO 保存（PlayerData）から拠点レベルを読む。今は ★1 だけ
            if (!TrainMath.CanDepart(TrainMath.RiderCount(riders), baseLevel, rank)) rank = 1;
            Networking.SetOwner(Networking.LocalPlayer, gameObject);
            state = TrainMath.STATE_COUNTDOWN;
            departMs = Networking.GetServerTimeInMilliseconds();
            seed = departMs ^ 0x5bd1e995;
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
            float since = state == TrainMath.STATE_BOARDING ? 0f : Since();
            int st = state;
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

        void UpdateBoard(int st, float since)
        {
            if (board == null) return;
            int n = TrainMath.RiderCount(riders);
            string stars = "";
            for (int i = 0; i < rank; i++) stars += "★";
            if (st == TrainMath.STATE_BOARDING) board.text = "出動トロッコ  " + stars + "\n乗っている人 " + n + " / " + TrainMath.SEATS + "\n隊長がレバーを引くと出発";
            else if (st == TrainMath.STATE_COUNTDOWN) board.text = "出発まで " + TrainMath.CountdownLeft(since) + "\n" + stars;
            else board.text = "出動中 " + stars;
        }
    }
}
