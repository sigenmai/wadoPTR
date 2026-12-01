using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// 1 回の潜り（ラン）の進行（ローカルで計算。基準の時刻と種は DepartureTrain の同期の値）。
    ///   出発（秒読みが始まった）→ 全員の手元で同じ種の鉱山を作り始める
    ///   着いた（トロッコの席にいた人）→ 鉱山の入口へ。ここから制限時間
    ///   帰りのトロッコ（ReturnCart）→ 拠点へ生還（バックパックの中身は持ったまま）
    ///   時間切れのとき鉱山にいたら → 死亡：バックパックの中身を失って拠点へ
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class RunController : UdonSharpBehaviour
    {
        public DepartureTrain train;
        public MineWorld world;
        public PlayerState state;
        public Hud hud;
        public Transform lobbySpawn;
        public Transform headLamp;          // 鉱山で頭につけるランプ
        public float baseWalk = 2f, baseRun = 4f;

        bool inMine;
        int arriveMs;
        float total;
        int lastDepart = -1;
        int lastPhase;

        public bool InMine() { return inMine; }

        /// <summary>トロッコの秒読みが始まった（DepartureTrain から、全員の手元で）。</summary>
        public void OnTrainDepart()
        {
            if (train.departMs == lastDepart) return;
            lastDepart = train.departMs;
            world.BeginGenerate(train.seed, train.rank);
        }

        /// <summary>トロッコが着いた（席にいた人の手元だけ）。</summary>
        public void OnTrainArrived()
        {
            inMine = true;
            arriveMs = Networking.GetServerTimeInMilliseconds();
            total = RunRules.TotalSeconds(false, 1);
            lastPhase = RunRules.PHASE_NORMAL;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null) lp.TeleportTo(world.EntryPosition(), world.EntryRotation());
            hud.Message(world.IsReady() ? "掘れ！ 時間内に帰りのトロッコへ" : "鉱山を作っています…", 3f);
        }

        /// <summary>帰りのトロッコ（ReturnCart から）。</summary>
        public void ReturnToLobby()
        {
            if (!inMine) return;
            inMine = false;
            int[] c = new int[MineGen.BLOCK_TYPES]; state.CountOres(c);
            int n = 0; for (int i = 0; i < c.Length; i++) n += c[i];
            Teleport(lobbySpawn);
            hud.Message("生還！ 鉱石 " + n + " 個。買い取り所で売るか、倉庫に預けよう", 4f);
        }

        void Die(string why)
        {
            inMine = false;
            state.ClearBackpack();
            Teleport(lobbySpawn);
            hud.Message(why + "\nバックパックの中身を失った…", 4f);
        }

        void Teleport(Transform t)
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && t != null) lp.TeleportTo(t.position, t.rotation);
        }

        void Update()
        {
            // 出発を見張る（秒読みが始まったら鉱山を作る）
            if (train != null && train.state != TrainMath.STATE_BOARDING && train.departMs != lastDepart) OnTrainDepart();

            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null) return;
            if (headLamp != null)
            {
                headLamp.gameObject.SetActive(inMine);
                if (inMine) { VRCPlayerApi.TrackingData h = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head); headLamp.SetPositionAndRotation(h.position, h.rotation); }
            }
            state.ApplySpeed(baseWalk, baseRun);
            string status = state.money + " G   バックパック " + state.UsedCells() + "/" + state.TotalCells() + "   " + PlayerState.PickaxeName(state.tier);
            hud.statusLine = status;
            if (!inMine)
            {
                hud.timerLine = world != null && world.phase != MineWorld.PH_IDLE && !world.IsReady() ? "鉱山を作っています " + (int)(world.Progress() * 100f) + "%" : "";
                return;
            }
            float remaining = total - (Networking.GetServerTimeInMilliseconds() - arriveMs) / 1000f;
            int ph = RunRules.PhaseAt(remaining);
            hud.timerLine = Hud.TimerText(remaining);
            if (ph != lastPhase)
            {
                if (ph == RunRules.PHASE_SHAKE) hud.Message("地面が揺れている…（残り 2 分）", 3f);
                if (ph == RunRules.PHASE_ROCKS) hud.Message("岩が落ちてきた！ 急いで戻れ！（残り 1 分）", 3f);
                lastPhase = ph;
            }
            if (ph == RunRules.PHASE_COLLAPSED) Die("鉱山が崩れた！");
        }
    }
}
