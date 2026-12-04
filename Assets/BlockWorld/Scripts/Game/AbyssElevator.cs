using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

namespace BlockWorld
{
    /// <summary>
    /// 古代のエレベーター（二層ごとの境目）。乗っている間が次の区域の読み込み。
    ///
    /// ・かごは全員が乗れる広さ（cabSize）。発車の合図から departDelay 秒待ってから動く（その間に乗る）。
    /// ・発車の時刻だけを同期する。誰が乗ったかは各自が自分で判断する（発車の瞬間に自分がかごの中にいたか）。
    /// ・着いたら、乗っていた人はかごの中の位置のまま相手の乗り場（partner）へ移る。乗らなかった人はそのまま。
    /// ・下り（このエレベーターが上の乗り場：goesDown）は自由。上りは燃料（古代の灯核）を 1 つ使う。
    ///   上りは一度下から起動した乗り場（unlocked）でないと呼べない。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class AbyssElevator : UdonSharpBehaviour
    {
        public AbyssZones zones;
        public AbyssElevator partner;      // 反対側の乗り場
        public int toZone;                 // 着く区域
        public bool goesDown = true;       // true = 下る乗り場（上の区域にある）
        public Transform cab;              // かごの中心（床の真ん中）
        public Vector3 cabSize = new Vector3(14f, 4f, 14f);
        public Transform cabVisual;        // 動いて見えるかご（乗っている間に揺らす）
        public PlayerState state;
        public int fuelItemKind = -1;      // 上りの燃料（-1 = 燃料なしで乗れる）
        public float departDelay = 8f, rideSeconds = 30f;
        public AudioSource bell, hum;

        [UdonSynced] int departMs;         // 発車の合図の時刻（0 = 止まっている）
        [UdonSynced] public bool unlocked; // 上りで呼べるか
        bool riding, done;
        Vector3 cabHome;

        void Start() { if (cabVisual != null) cabHome = cabVisual.localPosition; }

        /// <summary>かごの操作盤（Interact）。</summary>
        public override void Interact() { TryDepart(); }

        public void TryDepart()
        {
            if (departMs != 0) return;
            if (!goesDown && !unlocked) { Say("下から起動しないと動かない"); return; }
            if (!goesDown && fuelItemKind >= 0)
            {
                if (state == null || !state.TakeItem(fuelItemKind)) { Say("灯核が要る"); return; }
            }
            SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetDepart));
        }

        public void NetDepart()
        {
            if (departMs != 0) return;
            departMs = Networking.GetServerTimeInMilliseconds();
            if (partner != null && goesDown) partner.SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetUnlock));   // 下りで着いた先は上りで呼べるように
            RequestSerialization(); OnDeserialization();
        }

        public void NetUnlock() { if (!unlocked) { unlocked = true; RequestSerialization(); } }

        public override void OnDeserialization()
        {
            if (departMs != 0 && !riding && !done && bell != null) bell.Play();
        }

        public bool Inside(Vector3 p)
        {
            if (cab == null) return false;
            Vector3 l = cab.InverseTransformPoint(p);
            return Mathf.Abs(l.x) <= cabSize.x * 0.5f && l.y >= -0.5f && l.y <= cabSize.y && Mathf.Abs(l.z) <= cabSize.z * 0.5f;
        }

        void Update()
        {
            if (departMs == 0) { riding = false; done = false; return; }
            float t = (Networking.GetServerTimeInMilliseconds() - departMs) / 1000f;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (t < departDelay) return;   // 乗る時間
            if (!riding && !done)
            {
                // 発車：かごの中にいる人だけが乗る
                done = true;
                if (lp != null && Inside(lp.GetPosition()))
                {
                    riding = true;
                    if (zones != null) zones.BeginLoad(toZone);
                    if (hum != null) hum.Play();
                }
            }
            if (riding && cabVisual != null)
            {
                // 揺れ（動いて見えるのは周りの景色の代わりに、かごの小さな揺れ）
                float s = Mathf.Sin(t * 7.3f) * 0.015f + Mathf.Sin(t * 2.1f) * 0.02f;
                cabVisual.localPosition = cabHome + new Vector3(s, Mathf.Sin(t * 3.7f) * 0.01f, -s);
            }
            bool loaded = zones == null || zones.Loaded(toZone);
            if (t >= departDelay + rideSeconds && (loaded || t >= departDelay + rideSeconds + 20f))
            {
                if (riding && lp != null && partner != null && partner.cab != null)
                {
                    // かごの中の位置と向きのまま、相手の乗り場へ
                    Vector3 local = cab.InverseTransformPoint(lp.GetPosition());
                    Quaternion rel = Quaternion.Inverse(cab.rotation) * lp.GetRotation();
                    lp.TeleportTo(partner.cab.TransformPoint(local), partner.cab.rotation * rel);
                    if (zones != null) zones.Arrive(toZone);
                    if (hum != null) hum.Stop();
                    if (cabVisual != null) cabVisual.localPosition = cabHome;
                }
                riding = false;
                if (Networking.IsOwner(gameObject)) { departMs = 0; RequestSerialization(); }
            }
        }

        void Say(string msg) { Debug.Log("[Elevator] " + msg); }
    }
}
