using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

namespace BlockWorld
{
    /// <summary>
    /// 酒場のジョッキ（VRCPickup ＋ VRCObjectSync）。持って Use で飲む（ごくごく、泡が消え、少しすると注ぎ直される）。
    /// ほかの人が持っているジョッキのそばで飲むと乾杯（全員にカチンと鳴る）。置きっぱなしは 25 秒で棚の場所へ戻る。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Continuous)]
    public class BarMug : UdonSharpBehaviour
    {
        public GameObject foam;          // 泡（飲むと消える）
        public AudioSource sfx;
        public AudioClip gulpClip, clinkClip;
        public Hud hud;
        public BarMug[] others;          // ほかのジョッキ（乾杯の相手を探す）
        public const float REFILL = 8f, RETURN_AFTER = 25f, CHEERS_DIST = 0.45f;

        bool full = true;
        float refillAt, droppedAt = -1f;
        int drinks;

        VRC_Pickup Pickup() { return (VRC_Pickup)GetComponent(typeof(VRC_Pickup)); }
        public bool Held() { VRC_Pickup p = Pickup(); return p != null && p.IsHeld; }

        public override void OnPickup() { droppedAt = -1f; }
        public override void OnDrop() { droppedAt = Time.time; }

        public override void OnPickupUseDown()
        {
            if (!full) { if (hud != null) hud.Message("空っぽ。少しすると注いでもらえる", 1.5f); return; }
            full = false; refillAt = Time.time + REFILL;
            if (foam != null) foam.SetActive(false);
            if (sfx != null && gulpClip != null) sfx.PlayOneShot(gulpClip);
            drinks++;
            // 近くにほかの人が持っているジョッキ：乾杯
            bool cheers = false;
            if (others != null)
                for (int i = 0; i < others.Length; i++)
                    if (others[i] != null && others[i] != this && others[i].Held() && Vector3.Distance(others[i].transform.position, transform.position) < CHEERS_DIST) cheers = true;
            if (cheers) SendCustomNetworkEvent(NetworkEventTarget.All, nameof(Cheers));
            if (hud != null)
                hud.Message(cheers ? "<size=130%>乾杯！</size>" : drinks == 1 ? "ぷはーっ！" : drinks == 2 ? "もう一杯！" : drinks < 5 ? "うまい！" : "…世界が回ってきた", 1.6f);
        }

        public void Cheers()
        {
            if (sfx != null && clinkClip != null) sfx.PlayOneShot(clinkClip);
        }

        void Update()
        {
            if (!full && Time.time > refillAt) { full = true; if (foam != null) foam.SetActive(true); }
            if (droppedAt > 0f && Time.time - droppedAt > RETURN_AFTER && !Held() && Networking.IsOwner(gameObject))
            {
                droppedAt = -1f;
                var sync = (VRC.SDK3.Components.VRCObjectSync)GetComponent(typeof(VRC.SDK3.Components.VRCObjectSync));
                if (sync != null) sync.Respawn();
            }
        }
    }
}
