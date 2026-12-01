using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;

namespace BlockWorld
{
    /// <summary>
    /// みんなの背中のバックパック（全員同じ見た目）と、横に付けたモジュール（付けている物がそのまま見える）。
    /// 付けている物は NetLook で全員へ知らせる（付け替えたとき・人が入ってきたとき）。背中の位置は胸の骨から毎フレーム。
    /// 自分のバックパックは視界をふさがないように出さない。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class BackpackWear : UdonSharpBehaviour
    {
        public PlayerState state;
        public Transform[] packs;          // 人数分（最大 16）
        public GameObject[] modsR, modsL;   // packs[i] のモジュールの見た目：i * 10 + モジュールの番号（0 = ふた）
        int[] owner;

        void Start()
        {
            owner = new int[packs.Length];
            for (int i = 0; i < owner.Length; i++) { owner[i] = -1; packs[i].gameObject.SetActive(false); }
        }

        public override void OnPlayerJoined(VRCPlayerApi player)
        {
            // 入ってきた人に自分の見た目を知らせる（少し待ってから）
            SendCustomEventDelayedSeconds(nameof(Broadcast), player.isLocal ? 4f : 2f);
        }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            if (owner == null || player == null) return;
            for (int i = 0; i < owner.Length; i++) if (owner[i] == player.playerId) { owner[i] = -1; packs[i].gameObject.SetActive(false); }
        }

        public void Broadcast()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || state == null) return;
            int slots = BackpackMath.ModuleSlots(state.packLevel);
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetLook), lp.playerId, slots >= 1 ? state.modR : 0, slots >= 2 ? state.modL : 0);
        }

        [NetworkCallable(5)]
        public void NetLook(int playerId, int r, int l)
        {
            if (owner == null) return;
            VRCPlayerApi lp = Networking.LocalPlayer;
            int k = -1;
            for (int i = 0; i < owner.Length; i++) if (owner[i] == playerId) k = i;
            if (k < 0) for (int i = 0; i < owner.Length; i++) if (owner[i] < 0) { k = i; break; }
            if (k < 0) return;
            owner[k] = playerId;
            packs[k].gameObject.SetActive(lp == null || lp.playerId != playerId);
            for (int m = 0; m < 10; m++)
            {
                if (modsR != null && k * 10 + m < modsR.Length && modsR[k * 10 + m] != null) modsR[k * 10 + m].SetActive(m == r);
                if (modsL != null && k * 10 + m < modsL.Length && modsL[k * 10 + m] != null) modsL[k * 10 + m].SetActive(m == l);
            }
        }

        public override void PostLateUpdate()
        {
            if (owner == null) return;
            for (int i = 0; i < owner.Length; i++)
            {
                if (owner[i] < 0 || !packs[i].gameObject.activeSelf) continue;
                VRCPlayerApi p = VRCPlayerApi.GetPlayerById(owner[i]);
                if (p == null) { owner[i] = -1; packs[i].gameObject.SetActive(false); continue; }
                Vector3 chest = p.GetBonePosition(HumanBodyBones.Chest);
                Quaternion rot = p.GetBoneRotation(HumanBodyBones.Chest);
                if (chest == Vector3.zero) { chest = p.GetPosition() + Vector3.up * 1.25f; rot = p.GetRotation(); }
                else rot = Quaternion.Euler(0f, rot.eulerAngles.y, 0f);
                // モデルの +Z が背中側。体の前（+Z）の反対へ
                packs[i].SetPositionAndRotation(chest + rot * new Vector3(0f, 0f, -0.14f), rot * Quaternion.Euler(0f, 180f, 0f));
            }
        }
    }
}
