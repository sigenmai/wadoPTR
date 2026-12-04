using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>ダーツの的：刺さった点数を板の上に出す（全員）。その日（インスタンス）の最高点も覚える。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class DartBoard : UdonSharpBehaviour
    {
        public TMPro.TextMeshPro label;
        public AudioSource sfx;
        public AudioClip thunkClip;
        public float radius = 0.5f;      // 的の半径（m）
        int best = 0; string bestName = "";
        float showUntil;
        string lastLine = "";

        /// <summary>中心からの距離（m）→ 点数（真ん中 50・内側 25・輪 15・外 10・ふち 5、外れ 0）。</summary>
        public int Score(float dist)
        {
            float r = dist / Mathf.Max(0.01f, radius);
            if (r < 0.1f) return 50;
            if (r < 0.2f) return 25;
            if (r > 1.0f) return 0;
            if (r > 0.55f && r < 0.62f) return 15;
            if (r > 0.88f) return 5;
            return 10;
        }

        [VRC.SDK3.UdonNetworkCalling.NetworkCallable(10)]
        public void NetScore(int score, int playerId)
        {
            VRCPlayerApi p = VRCPlayerApi.GetPlayerById(playerId);
            string who = p != null ? p.displayName : "だれか";
            if (sfx != null && thunkClip != null) sfx.PlayOneShot(thunkClip);
            if (score > best) { best = score; bestName = who; }
            lastLine = who + "  <color=#ffd24a>" + (score >= 50 ? "ど真ん中！ " : "") + score + "</color>";
            showUntil = Time.time + 6f;
            Show();
        }

        void Show()
        {
            if (label == null) return;
            label.text = (Time.time < showUntil ? lastLine + "\n" : "ダーツ\n") + "<size=70%>最高 " + best + (bestName.Length > 0 ? "（" + bestName + "）" : "") + "</size>";
        }

        float tick;
        void Update() { tick -= Time.deltaTime; if (tick <= 0f) { tick = 0.5f; Show(); } }
    }
}
