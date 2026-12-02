using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// 町の人。mode 0：決まった道を歩いて回る（寄る所で少し止まる）／1：いすに座って飲む／2：立ち話。
    /// 位置はサーバーの時刻から決める（同期なしで、みんな同じ所に見える）。脚を振って歩き、止まると体を少し揺らす。
    /// 道の点は拠点のデータの座標（lobbyRoot.TransformPoint で世界へ。根は z が −1 倍）。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class TownNpc : UdonSharpBehaviour
    {
        public Transform lobbyRoot;
        public Transform body, legL, legR;
        public int mode;
        public float speed = 1.1f, phase;
        public Vector3[] pts;
        public float[] waits;
        public Vector3 faceDir;            // 座る・立ち話の向き（データの座標）
        float[] cum; float total;
        Vector3 bodyBase;

        void Start()
        {
            if (body != null) bodyBase = body.localPosition;
            if (mode != 0 || pts == null || pts.Length < 2) { Place(); return; }
            cum = new float[pts.Length * 2 + 1];
            float t = 0f;
            for (int i = 0; i < pts.Length; i++)
            {
                cum[i * 2] = t; t += waits != null && i < waits.Length ? waits[i] : 0f;          // 止まる
                cum[i * 2 + 1] = t; t += Vector3.Distance(pts[i], pts[(i + 1) % pts.Length]) / Mathf.Max(speed, 0.1f);   // 歩く
            }
            cum[pts.Length * 2] = t; total = t;
        }

        void Place()
        {
            if (pts == null || pts.Length == 0 || lobbyRoot == null) return;
            transform.position = lobbyRoot.TransformPoint(pts[0]);
            Vector3 f = lobbyRoot.TransformVector(faceDir); f.y = 0f;
            if (f.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(-f.normalized);   // 模型の前は -Z
        }

        void Update()
        {
            float now = (float)(Networking.GetServerTimeInMilliseconds() % 3600000) / 1000f + phase;
            if (mode != 0 || cum == null)
            {
                // 座る・立ち話：体を少し揺らす（話す・飲む）
                if (body != null) body.localPosition = bodyBase + Vector3.up * (0.015f * Mathf.Sin(now * (mode == 1 ? 1.3f : 2.4f)));
                if (body != null && mode == 2) body.localRotation = Quaternion.Euler(0f, 8f * Mathf.Sin(now * 0.7f), 0f);
                return;
            }
            float t = Mathf.Repeat(now, total);
            int n = pts.Length; int seg = 0;
            while (seg < n * 2 - 1 && t >= cum[seg + 1]) seg++;
            int i = seg / 2;
            bool walking = seg % 2 == 1;
            Vector3 a = pts[i], b = pts[(i + 1) % n];
            Vector3 p = a;
            if (walking) p = Vector3.Lerp(a, b, Mathf.Clamp01((t - cum[seg]) / Mathf.Max(cum[seg + 1] - cum[seg], 0.001f)));
            transform.position = lobbyRoot.TransformPoint(p);
            Vector3 d = lobbyRoot.TransformVector(walking ? b - a : (b - a)); d.y = 0f;
            if (d.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(-d.normalized), Time.deltaTime * 6f);
            float swing = walking ? Mathf.Sin(now * speed * 6f) * 32f : 0f;
            if (legL != null) legL.localRotation = Quaternion.Euler(swing, 0f, 0f);
            if (legR != null) legR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            if (body != null) body.localPosition = bodyBase + Vector3.up * (walking ? 0.03f * Mathf.Abs(Mathf.Sin(now * speed * 6f)) : 0.01f * Mathf.Sin(now * 1.5f));
        }
    }
}
