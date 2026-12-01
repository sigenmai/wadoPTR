using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// 頭について来る表示（設計書「13. 画面（UI）」：VR でも HUD を使う）。目の前 1.2m の下寄りに置き、頭の動きに少し遅れてなめらかについてくる。
    /// 上の行：残り時間（残り 2 分で橙、1 分で赤）。下の行：お金・バックパックのマス・ツルハシ。真ん中の少し下：掘り具合。知らせは数秒で消える。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class Hud : UdonSharpBehaviour
    {
        public Transform root;                 // 表示の根（頭について来る）
        public TMPro.TextMeshPro topText;      // 残り時間
        public TMPro.TextMeshPro bottomText;   // お金・マス・ツルハシ
        public TMPro.TextMeshPro centerText;   // 掘り具合
        public TMPro.TextMeshPro messageText;  // 知らせ
        public float distance = 1.2f, follow = 6f;

        float messageUntil;
        [System.NonSerialized] public string timerLine = "", statusLine = "", progressLine = "";

        public Renderer flashQuad;             // ダメージのとき一瞬赤くなる板（無くてもよい）
        float flashUntil;

        public void Flash() { flashUntil = Time.time + 0.18f; }

        public void Message(string s, float seconds)
        {
            if (messageText != null) messageText.text = s;
            messageUntil = Time.time + seconds;
        }

        public override void PostLateUpdate()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || root == null) return;
            VRCPlayerApi.TrackingData h = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            Vector3 target = h.position + h.rotation * new Vector3(0f, -0.08f, distance);
            float k = 1f - Mathf.Exp(-follow * Time.deltaTime);       // なめらかについてくる（ぴったり固定しない）
            root.position = Vector3.Lerp(root.position, target, k);
            root.rotation = Quaternion.Slerp(root.rotation, h.rotation, k);
            if (topText != null) topText.text = timerLine;
            if (bottomText != null) bottomText.text = statusLine;
            if (centerText != null) centerText.text = progressLine;
            if (messageText != null && Time.time > messageUntil) messageText.text = "";
            if (flashQuad != null) flashQuad.enabled = Time.time < flashUntil;
        }

        /// <summary>残り秒 → 「残り 8:24」（2 分で橙、1 分で赤い太字）。</summary>
        public static string TimerText(float remaining)
        {
            if (remaining < 0f) remaining = 0f;
            int s = (int)remaining, m = s / 60; s -= m * 60;
            string t = "残り " + m + ":" + (s < 10 ? "0" : "") + s;
            if (remaining <= RunRules.ROCKS_AT) return "<color=#ff4a3a><b>" + t + "</b></color>";
            if (remaining <= RunRules.SHAKE_AT) return "<color=#ffa030>" + t + "</color>";
            return t;
        }

        /// <summary>掘り具合のバー（10 マス）。</summary>
        public static string Bar(float f)
        {
            int n = (int)(Mathf.Clamp01(f) * 10f + 0.5f);
            string s = "";
            for (int i = 0; i < 10; i++) s += i < n ? "■" : "□";
            return s;
        }
    }
}
