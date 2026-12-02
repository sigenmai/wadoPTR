using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

namespace BlockWorld
{
    /// <summary>広場の転がせる樽（Rigidbody ＋ VRCObjectSync）。Use で蹴る（向いている方へ転がる）。遠くへ行ったり落ちたら、しばらくして元の場所へ。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Continuous)]
    public class KickBarrel : UdonSharpBehaviour
    {
        public AudioSource sfx;
        public AudioClip kickClip;
        public float kick = 5f;
        Vector3 home; float awayFor;

        void Start() { home = transform.position; }

        public override void Interact()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null) return;
            Networking.SetOwner(lp, gameObject);
            Rigidbody rb = (Rigidbody)GetComponent(typeof(Rigidbody));
            if (rb == null) return;
            Vector3 dir = transform.position - lp.GetPosition(); dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = lp.GetRotation() * Vector3.forward;
            dir = dir.normalized;
            rb.AddForce(dir * kick + Vector3.up * 1.5f, ForceMode.VelocityChange);
            rb.AddTorque(new Vector3(dir.z, 0f, -dir.x) * 4f, ForceMode.VelocityChange);
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(PlayKick));
        }

        public void PlayKick() { if (sfx != null && kickClip != null) sfx.PlayOneShot(kickClip); }

        void Update()
        {
            if (!Networking.IsOwner(gameObject)) return;
            bool away = Vector3.Distance(transform.position, home) > 25f || transform.position.y < home.y - 5f;
            awayFor = away ? awayFor + Time.deltaTime : 0f;
            if (awayFor > 8f)
            {
                awayFor = 0f;
                var sync = (VRC.SDK3.Components.VRCObjectSync)GetComponent(typeof(VRC.SDK3.Components.VRCObjectSync));
                if (sync != null) sync.Respawn();
            }
        }
    }
}
