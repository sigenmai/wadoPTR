using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// 金のコウモリ（ズルを許す：メタルスライムのような「出たら得」）。自分の手元だけ。
    /// 鉱山でまれに目の前の空いた所に出て、ジグザグに逃げる。14 秒で逃げ切る。ツルハシか剣で叩くと金鉱石を 6 個ばらまく。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GoldBat : UdonSharpBehaviour
    {
        public RunController run;
        public MineWorld world;
        public GadgetController gadgets;
        public Hud hud;
        public Transform model;
        public AudioSource squeak;
        public float checkEvery = 40f, chance = 0.15f, life = 14f, speed = 3.6f;
        float nextCheck, until, phase;
        bool alive;
        Vector3 dir;

        void Start() { if (model != null) model.gameObject.SetActive(false); nextCheck = Time.time + checkEvery; }

        void Hide() { alive = false; if (model != null) model.gameObject.SetActive(false); }

        void Update()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || model == null) return;
            if (run == null || !run.InMine() || world == null || !world.IsReady()) { if (alive) Hide(); nextCheck = Time.time + checkEvery; return; }
            if (!alive)
            {
                if (Time.time < nextCheck) return;
                nextCheck = Time.time + checkEvery;
                if (Random.value < chance) Spawn(lp);
                return;
            }
            if (Time.time > until) { Hide(); if (hud != null) hud.Message("金のコウモリは逃げていった…", 1.5f); return; }
            Vector3 me = lp.GetPosition() + Vector3.up;
            Vector3 away = model.position - me; away.y = 0f;
            if (away.sqrMagnitude > 1e-4f) dir = Vector3.Lerp(dir, away.normalized, Time.deltaTime * 1.5f).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            Vector3 v = dir * speed + side * Mathf.Sin(Time.time * 5f + phase) * 2.2f + Vector3.up * Mathf.Sin(Time.time * 3.1f + phase) * 0.8f;
            RaycastHit hit;
            if (Physics.Raycast(model.position, v.normalized, out hit, 1.2f, 1, QueryTriggerInteraction.Ignore))
                dir = Quaternion.Euler(0f, 100f, 0f) * dir;   // 壁：曲がる
            else model.position += v * Time.deltaTime;
            model.rotation = Quaternion.LookRotation(-dir) * Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 22f) * 25f);   // 羽ばたき（体ごと揺らす）
        }

        void Spawn(VRCPlayerApi lp)
        {
            Vector3 head = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
            for (int k = 0; k < 6; k++)
            {
                Vector3 d = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                RaycastHit hit;
                float free = Physics.Raycast(head, d, out hit, 10f, 1, QueryTriggerInteraction.Ignore) ? hit.distance : 10f;
                if (free < 4f) continue;
                model.position = head + d * Mathf.Min(free - 1f, 7f);
                dir = d; phase = Random.Range(0f, 6f);
                model.gameObject.SetActive(true);
                alive = true; until = Time.time + life;
                if (squeak != null) { squeak.transform.position = model.position; squeak.pitch = 2.2f; squeak.Play(); }
                if (hud != null) hud.Message("<color=#ffd24a>金のコウモリだ！ 叩けば金鉱石！</color>", 2.5f);
                return;
            }
        }

        /// <summary>道具で叩いた（光線 origin→dir の reach 以内、0.7m の太さ）。当たれば true。</summary>
        public bool TryHit(Vector3 origin, Vector3 d, float reach)
        {
            if (!alive || model == null) return false;
            Vector3 oc = model.position - origin;
            float along = Vector3.Dot(oc, d);
            if (along < 0f || along > reach || (oc - d * along).magnitude > 0.7f) return false;
            for (int i = 0; i < 6; i++) if (gadgets != null) gadgets.DropStack(BackpackMath.OreItemKind(MineGen.GOLD), MineGen.GOLD, 1, model.position);
            if (hud != null) hud.Celebrate("金のコウモリ！ 金鉱石 ×6");
            if (squeak != null) { squeak.transform.position = model.position; squeak.pitch = 1.6f; squeak.Play(); }
            Hide();
            return true;
        }
    }
}
