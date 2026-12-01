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
        [Header("動き（ダンジョンズ風：ぽんと出て、すっと消える）")]
        public TMPro.TextMeshPro[] pops;       // 「+1 金」などが浮かんで消える文字（いくつか使い回す）
        public TMPro.TextMeshPro titleText;    // 強化・ランクが上がったときの大きな金色の文字
        [Header("音（耳もとで鳴る）")]
        public AudioSource ui;
        public AudioClip oreClip, coinClip, levelClip, hurtClip, clickClip;
        float flashUntil, messageStart, titleStart = -10f, titleUntil;
        float[] popStart;
        int popNext;
        Vector3 msgScale = Vector3.one, topScale = Vector3.one, titleScale = Vector3.one;
        bool scalesRead;

        public void Flash() { flashUntil = Time.time + 0.18f; }

        // 掘り具合の行を一時的に上書きする（起こしている・倒れている表示が、掘る表示に消されないように）
        string overrideLine = ""; float overrideUntil;
        public void Override(string s) { overrideLine = s; overrideUntil = Time.time + 0.15f; }

        public void Message(string s, float seconds)
        {
            if (messageText != null) messageText.text = s;
            messageUntil = Time.time + seconds;
            messageStart = Time.time;
        }

        /// <summary>目の前に「+1 金」などを浮かべる（1 秒で上へ消える）。</summary>
        public void Pop(string s)
        {
            if (pops == null || pops.Length == 0) return;
            if (popStart == null) popStart = new float[pops.Length];
            int k = popNext % pops.Length; popNext++;
            pops[k].text = s; popStart[k] = Time.time;
            pops[k].gameObject.SetActive(true);
        }

        /// <summary>強化・ランクが上がったとき：大きな金色の文字がはねて出る。</summary>
        public void Celebrate(string s)
        {
            if (titleText != null) { titleText.text = s; titleStart = Time.time; titleUntil = Time.time + 2.8f; titleText.gameObject.SetActive(true); }
            Sfx(levelClip);
        }

        public void Sfx(AudioClip c) { if (ui != null && c != null) ui.PlayOneShot(c); }
        public void SfxOre() { Sfx(oreClip); }
        public void SfxCoin() { Sfx(coinClip); }
        public void SfxHurt() { Sfx(hurtClip); }
        public void SfxClick() { Sfx(clickClip); }

        static float EaseOutBack(float x)
        {
            x = Mathf.Clamp01(x);
            float c1 = 1.70158f, c3 = c1 + 1f;
            float y = x - 1f;
            return 1f + c3 * y * y * y + c1 * y * y;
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
            if (centerText != null) centerText.text = Time.time < overrideUntil ? overrideLine : progressLine;
            if (!scalesRead)
            {
                scalesRead = true;
                if (messageText != null) msgScale = messageText.transform.localScale;
                if (topText != null) topScale = topText.transform.localScale;
                if (titleText != null) titleScale = titleText.transform.localScale;
            }
            float now = Time.time;
            if (messageText != null)
            {
                if (now > messageUntil) messageText.text = "";
                // 出るとき：0.25 秒で少し大きくはねる。消える前の 0.4 秒で薄く
                messageText.transform.localScale = msgScale * (0.6f + 0.4f * EaseOutBack((now - messageStart) / 0.25f));
                float fade = Mathf.Clamp01((messageUntil - now) / 0.4f);
                messageText.color = new Color(1f, 1f, 1f, fade);
            }
            // 残り 1 分：時間の文字が脈打つ
            if (topText != null) topText.transform.localScale = topScale * (timerLine.Contains("ff4a3a") ? 1f + 0.08f * Mathf.Abs(Mathf.Sin(now * 4f)) : 1f);
            // 浮かぶ文字
            if (pops != null && popStart != null)
                for (int j = 0; j < pops.Length; j++)
                {
                    if (!pops[j].gameObject.activeSelf) continue;
                    float a = (now - popStart[j]) / 1.1f;
                    if (a >= 1f) { pops[j].gameObject.SetActive(false); continue; }
                    pops[j].transform.localPosition = new Vector3(0.18f * ((j % 3) - 1), -0.02f + a * 0.16f, 0f);
                    pops[j].color = new Color(1f, 1f, 1f, 1f - a * a);
                    pops[j].transform.localScale = Vector3.one * (0.8f + 0.3f * EaseOutBack(a * 4f));
                }
            if (titleText != null && titleText.gameObject.activeSelf)
            {
                float a = now - titleStart;
                if (now > titleUntil) titleText.gameObject.SetActive(false);
                else
                {
                    titleText.transform.localScale = titleScale * (0.3f + 0.7f * EaseOutBack(a / 0.35f)) * (1f + 0.03f * Mathf.Sin(a * 6f));
                    titleText.color = new Color(1f, 0.85f, 0.3f, Mathf.Clamp01((titleUntil - now) / 0.5f));
                }
            }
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
