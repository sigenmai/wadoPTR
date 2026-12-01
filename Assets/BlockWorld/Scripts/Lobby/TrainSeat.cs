using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>トロッコの席（VRCStation と同じ GameObject）。座る・降りるを DepartureTrain に伝える。Use で座る。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]   // 席（VRCStation）の着席がほかの人へ伝わるように、同期なしにはしない
    public class TrainSeat : UdonSharpBehaviour
    {
        public DepartureTrain train;
        public int seatIndex;
        public VRC.SDK3.Components.VRCStation station;

        public override void Interact()
        {
            if (train != null && train.state != TrainMath.STATE_BOARDING) return;   // 走っている間は乗れない
            if (station != null) station.UseStation(Networking.LocalPlayer);
        }

        public override void OnStationEntered(VRCPlayerApi player)
        {
            if (train != null && player != null) train.SeatEntered(seatIndex, player.playerId);
        }

        public override void OnStationExited(VRCPlayerApi player)
        {
            if (train != null && player != null) train.SeatExited(seatIndex, player.playerId);
        }
    }
}
