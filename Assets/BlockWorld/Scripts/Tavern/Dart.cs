using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

namespace BlockWorld
{
    /// <summary>
    /// ダーツの矢（VRCPickup ＋ VRCObjectSync ＋ Rigidbody）。投げて的に当たると刺さり、点数を全員に出す。3.5 秒で台へ戻る。
    /// 床に落ちたまま 10 秒たっても台へ戻る。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Continuous)]
    public class Dart : UdonSharpBehaviour
    {
        public Collider board;
        public DartBoard boardScript;
        bool stuck;
        float returnAt = -1f;

        Rigidbody Body() { return (Rigidbody)GetComponent(typeof(Rigidbody)); }

        public override void OnPickup() { stuck = false; returnAt = -1f; }
        public override void OnDrop() { returnAt = Time.time + 10f; }

        void OnCollisionEnter(Collision collision)
        {
            if (stuck || board == null || collision == null || collision.collider != board) return;
            if (!Networking.IsOwner(gameObject)) return;          // 投げた人（持ち主）の手元で決める
            stuck = true;
            Rigidbody rb = Body(); if (rb != null) { rb.velocity = Vector3.zero; rb.isKinematic = true; }
            Vector3 d = transform.position - board.transform.position;
            d -= Vector3.Project(d, board.transform.forward);         // 的の面の上の距離
            int score = boardScript != null ? boardScript.Score(d.magnitude) : 0;
            if (boardScript != null) boardScript.SendCustomNetworkEvent(NetworkEventTarget.All, "NetScore", score, Networking.LocalPlayer.playerId);
            returnAt = Time.time + 3.5f;
        }

        void Update()
        {
            if (returnAt < 0f || Time.time < returnAt || !Networking.IsOwner(gameObject)) return;
            VRC_Pickup p = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
            if (p != null && p.IsHeld) { returnAt = -1f; return; }
            returnAt = -1f; stuck = false;
            Rigidbody rb = Body(); if (rb != null) rb.isKinematic = false;
            var sync = (VRC.SDK3.Components.VRCObjectSync)GetComponent(typeof(VRC.SDK3.Components.VRCObjectSync));
            if (sync != null) sync.Respawn();
        }
    }
}
