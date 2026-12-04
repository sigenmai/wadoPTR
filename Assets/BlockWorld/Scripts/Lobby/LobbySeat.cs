using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>拠点のいす・ベッド（VRCStation と同じ GameObject）。Use で座る。座ったのはほかの人にも見える。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]   // 席（VRCStation）の着席がほかの人へ伝わるように、同期なしにはしない
    public class LobbySeat : UdonSharpBehaviour
    {
        public VRC.SDK3.Components.VRCStation station;

        public override void Interact()
        {
            if (station != null && Networking.LocalPlayer != null) station.UseStation(Networking.LocalPlayer);
        }
    }
}
