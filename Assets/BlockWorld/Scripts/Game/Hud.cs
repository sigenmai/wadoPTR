using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// 頭について来る表示（ダンジョンズ風。設計書「13. 画面（UI）」：VR でも HUD を使い、アニメーションを積極的に）。
    /// 目の前 1.2m の下寄り。いつも手前に描く（壁に近づいても埋もれない：HudSprite と TMP の Overlay の材質）。
    ///   下の真ん中：体力の玉（赤い液体が減る。少ないと脈打ち、ダメージで揺れる）
    ///   玉の左：道具のスロット（選んでいる物が大きく金の枠。次の 2 つが小さく並ぶ。数とキー）
    ///   玉の右：ツルハシ・バックパックの札（マスのゲージ）・お金の札（数が増えるとき数え上がる）
    ///   上：砂時計の札（残り 2 分で橙、1 分で赤く脈打つ）
    ///   真ん中：知らせの帯（ほどけるように開いて、薄くなって閉じる）
    ///   右：拾った物が下から積み上がる（アイコンつき、すべり込んで消える）
    ///   強化：赤い垂れ幕が落ちてきてはねる
    /// 拠点では、玉・道具・時間は隠し、バックパックとお金だけ出す。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class Hud : UdonSharpBehaviour
    {
        float hpWritten = -1f; int tSec = int.MinValue, tCol = -1, bagU = -1, bagT = -1, moneyWritten = int.MinValue;
        string tQuota, tLobby, timerStr, labelWritten;
        public Transform root;
        public float distance = 1.2f, follow = 6f;

        [Header("文字")]
        public TMPro.TextMeshPro timerText, messageText, labelText, titleText, bagText, moneyText, keyHint;
        public TMPro.TextMeshPro[] countTexts;      // 道具のスロットの数（3）
        public TMPro.TextMeshPro[] feedTexts;       // 拾った物（4）

        [Header("絵（HudBuilder が作る）")]
        public GameObject mineGroup;                // 鉱山の中だけ出す物（玉・道具・時間）
        public Transform timerPlate, orbRoot, ribbonRoot, bannerRoot;
        public MeshFilter bannerIcon;               // 遺物を見つけたときだけ旗の上に出る
        public Mesh[] artIcons;
        Vector3 iconBase, iconScale;
        public Renderer orbLiquid;                  // _Fill で液体の高さ
        public GameObject[] slotRoots;              // 道具のスロット（0 = 選んでいる物）
        public MeshFilter[] slotIcons;
        public MeshFilter pickIcon;
        public MeshFilter weaponIcon;               // ツルハシの札の右上に、今の剣
        public Transform bagFill, digFill;
        public GameObject digRoot;
        public Transform[] feedRoots;
        public MeshFilter[] feedIcons;
        public Renderer flashQuad;

        [Header("アイコン（HudBuilder が作るメッシュ）")]
        public Mesh[] evIcons, rsIcons, seasonIcons, biomeIcons, fragIcons, modIcons;   // イベント・縛り・シーズン・★6 の姿・遺物のかけら・モジュール
        public Mesh[] oreIcons;                     // ブロックの番号ごと（鉱石だけ）
        public Mesh[] itemIcons;                    // BackpackMath.ITEM_* ごと
        public Mesh[] pickIcons;                    // ツルハシ 12 段階
        public Mesh[] weaponIcons;                  // 剣 0〜6（0 は無し）
        public Mesh coinIcon, gemIcon;

        [Header("音（耳もとで鳴る）")]
        public AudioSource ui;
        public AudioClip oreClip, coinClip, levelClip, hurtClip, clickClip;

        // 互換（ほかのスクリプトが書く）
        [System.NonSerialized] public string progressLine = "";
        [System.NonSerialized] public float digProgress = -1f;

        float messageUntil, messageStart, flashUntil, titleStart = -10f, titleUntil;
        string overrideLine = ""; float overrideUntil;
        float hpShown = 1f, hpTarget = 1f, shakeUntil;
        bool inMine;
        float remaining; int urgency;
        int money, moneyShown; int used, total = 1, tier = -1;
        int selKind = -2; float selPopStart = -10f;
        float[] feedStart; int feedNext;
        Vector3 orbBase, timerBase, ribbonBase, bannerBase;
        Vector3[] feedBase;
        bool based;

        // ---- 外から ----
        public void Flash() { flashUntil = Time.time + 0.18f; shakeUntil = Time.time + 0.3f; }

        public void Override(string s) { overrideLine = s; overrideUntil = Time.time + 0.15f; }

        public void Message(string s, float seconds)
        {
            if (messageText != null) messageText.text = s;
            messageUntil = Time.time + seconds;
            messageStart = Time.time;
        }

        /// <summary>鉱山の中か・体力（0..1）・残り秒。鉱山の外ではほかを隠す。</summary>
        public void SetRun(bool mine, float hp01, float remainingSeconds)
        {
            inMine = mine; hpTarget = Mathf.Clamp01(hp01); remaining = remainingSeconds;
            urgency = remaining <= RunRules.ROCKS_AT ? 2 : remaining <= RunRules.SHAKE_AT ? 1 : 0;
        }

        /// <summary>鉱山の外で上の札に出す文（「鉱山を作っています 40%」など。空なら札を隠す）。</summary>
        [System.NonSerialized] public string lobbyTimer = "";
        [System.NonSerialized] public string quotaLine = "";   // 鉱山の中：ノルマの進み（時間の札の下）

        public void SetPack(int moneyNow, int usedCells, int totalCells, int pickTier)
        {
            money = moneyNow; used = usedCells; total = Mathf.Max(1, totalCells);
            if (pickTier != tier && pickIcons != null && pickTier >= 0 && pickTier < pickIcons.Length && pickIcon != null) pickIcon.sharedMesh = pickIcons[pickTier];
            tier = pickTier;
        }

        int weaponShown = -1;
        public void SetWeapon(int t)
        {
            if (t == weaponShown || weaponIcon == null) return;
            weaponShown = t;
            bool has = t >= 0 && weaponIcons != null && t < weaponIcons.Length && weaponIcons[t] != null;
            weaponIcon.gameObject.SetActive(has);
            if (has) weaponIcon.sharedMesh = weaponIcons[t];
        }

        /// <summary>道具のスロット：選んでいる物と、その次の 2 つ（種類と数。-1 は空）。</summary>
        public void SetTools(int k0, int c0, int k1, int c1, int k2, int c2)
        {
            if (k0 != selKind) { selKind = k0; selPopStart = Time.time; }
            Slot(0, k0, c0); Slot(1, k1, c1); Slot(2, k2, c2);
        }

        void Slot(int i, int kind, int count)
        {
            if (slotIcons == null || i >= slotIcons.Length) return;
            bool has = kind >= 0 && itemIcons != null && kind < itemIcons.Length && itemIcons[kind] != null;
            slotIcons[i].gameObject.SetActive(has);
            if (has) slotIcons[i].sharedMesh = itemIcons[kind];
            if (countTexts != null && i < countTexts.Length) countTexts[i].text = has && count > 1 ? "" + count : "";
        }

        /// <summary>拾った物を右に積む（アイコン ＋ 文）。</summary>
        public void Feed(Mesh icon, string s)
        {
            if (feedRoots == null || feedRoots.Length == 0) return;
            if (feedStart == null) feedStart = new float[feedRoots.Length];
            // 古い物を上へずらす
            for (int k = feedRoots.Length - 1; k > 0; k--)
            {
                feedStart[k] = feedStart[k - 1];
                feedTexts[k].text = feedTexts[k - 1].text;
                feedIcons[k].sharedMesh = feedIcons[k - 1].sharedMesh;
                feedRoots[k].gameObject.SetActive(feedRoots[k - 1].gameObject.activeSelf);
            }
            feedStart[0] = Time.time; feedTexts[0].text = s; feedIcons[0].sharedMesh = icon;
            feedRoots[0].gameObject.SetActive(true);
        }

        public void PopOre(int ore, string s) { Feed(oreIcons != null && ore >= 0 && ore < oreIcons.Length ? oreIcons[ore] : gemIcon, s); }
        public void PopIcon(Mesh[] set, int i, string s) { Feed(set != null && i >= 0 && i < set.Length && set[i] != null ? set[i] : gemIcon, s); }
        public void PopCoin(string s) { Feed(coinIcon, s); }
        public void Pop(string s) { Feed(gemIcon, s); }

        /// <summary>できない（届かない・置けない・いっぱい・足りない）：文字を出さずに、HUD を横に震わせて短い音。</summary>
        public void Shake(float seconds) { shakeUntil = Time.time + seconds; shakeRoot = Time.time + seconds; }
        float shakeRoot = -10f;

        public void Deny() { denyStart = Time.time; Sfx(clickClip); }
        float denyStart = -10f;

        /// <summary>危ない知らせ：赤い垂れ幕（短い英語）。</summary>
        public void Alert(string s)
        {
            Celebrate(s);
            if (titleText != null) titleText.color = new Color(1f, 0.35f, 0.28f);
            Sfx(hurtClip);
        }

        /// <summary>遺物：名前の旗と、その上で跳ねるアイコン。</summary>
        public void CelebrateArtifact(int a)
        {
            Celebrate(ArtifactMath.Name(a));
            if (bannerIcon != null && artIcons != null && a >= 0 && a < artIcons.Length)
            {
                bannerIcon.sharedMesh = artIcons[a]; bannerIcon.gameObject.SetActive(true);
            }
        }

        public void Celebrate(string s)
        {
            if (bannerIcon != null) bannerIcon.gameObject.SetActive(false);
            if (titleText != null) { titleText.text = s; titleText.color = new Color(1f, 0.85f, 0.3f); }
            titleStart = Time.time; titleUntil = Time.time + 2.8f;
            if (bannerRoot != null) bannerRoot.gameObject.SetActive(true);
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
            float c1 = 1.70158f, c3 = c1 + 1f, y = x - 1f;
            return 1f + c3 * y * y * y + c1 * y * y;
        }

        /// <summary>互換：10 マスのバー（文字）。</summary>
        public static string Bar(float f)
        {
            int n = (int)(Mathf.Clamp01(f) * 10f + 0.5f);
            string s = "";
            for (int i = 0; i < 10; i++) s += i < n ? "■" : "□";
            return s;
        }

        public static string TimerText(float r)
        {
            if (r < 0f) r = 0f;
            int s = (int)r, m = s / 60; s -= m * 60;
            return m + ":" + (s < 10 ? "0" : "") + s;
        }

        // ---- 毎フレーム ----
        public override void PostLateUpdate()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || root == null) return;
            VRCPlayerApi.TrackingData h = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            Vector3 target = h.position + h.rotation * new Vector3(0f, -0.08f, distance);
            float k = 1f - Mathf.Exp(-follow * Time.deltaTime);
            root.position = Vector3.Lerp(root.position, target, k);
            float dn = Time.time - denyStart;
            if (Time.time < shakeRoot) root.position += h.rotation * new Vector3(Mathf.Sin(Time.time * 61f) * 0.004f, Mathf.Cos(Time.time * 47f) * 0.003f, 0f);   // 地面の揺れ
            if (dn < 0.28f) root.position += h.rotation * new Vector3(Mathf.Sin(dn * 95f) * 0.012f * (1f - dn / 0.28f), 0f, 0f);   // できない：横に震える
            root.rotation = Quaternion.Slerp(root.rotation, h.rotation, k);
            float now = Time.time;
            if (!based)
            {
                based = true;
                if (keyHint != null) keyHint.text = lp.IsUserInVR() ? "左グリップ 選ぶ / 左トリガー 使う" : "Q 選ぶ / F 使う";   // 操作だけ（何ができるかは書かない）
                if (orbRoot != null) orbBase = orbRoot.localPosition;
                if (timerPlate != null) timerBase = timerPlate.localScale;
                if (ribbonRoot != null) ribbonBase = ribbonRoot.localScale;
                if (bannerRoot != null) bannerBase = bannerRoot.localPosition;
                if (bannerIcon != null) { iconBase = bannerIcon.transform.localPosition; iconScale = bannerIcon.transform.localScale; if (Time.time > titleUntil) bannerIcon.gameObject.SetActive(false); }
                if (feedRoots != null) { feedBase = new Vector3[feedRoots.Length]; for (int i = 0; i < feedRoots.Length; i++) feedBase[i] = feedRoots[i].localPosition; }
            }

            if (mineGroup != null && mineGroup.activeSelf != inMine) mineGroup.SetActive(inMine);

            // 体力の玉
            hpShown = Mathf.MoveTowards(hpShown, hpTarget, Time.deltaTime * 1.5f);
            if (orbLiquid != null && hpShown != hpWritten) { hpWritten = hpShown; orbLiquid.material.SetFloat("_Fill", hpShown); }   // 変わった時だけ
            if (orbRoot != null)
            {
                Vector3 p = orbBase;
                if (now < shakeUntil) p += new Vector3(Mathf.Sin(now * 70f) * 0.006f, Mathf.Cos(now * 53f) * 0.004f, 0f);
                orbRoot.localPosition = p;
                float pulse = hpTarget < 0.3f ? 1f + 0.06f * Mathf.Abs(Mathf.Sin(now * 5f)) : 1f;
                orbRoot.localScale = Vector3.one * pulse;
            }

            // 時間の札
            if (timerText != null)
            {
                // 文字は秒・ノルマ・色が変わった時だけ作り直す（毎フレームの文字列を作らない）
                int sec = Mathf.CeilToInt(remaining), ck = inMine ? urgency + 1 : 0;
                if (sec != tSec || ck != tCol || quotaLine != tQuota || lobbyTimer != tLobby || timerStr == null)
                {
                    tSec = sec; tQuota = quotaLine; tLobby = lobbyTimer;
                    timerStr = inMine ? TimerText(remaining) + (quotaLine.Length > 0 ? "\n<size=55%>" + quotaLine + "</size>" : "") : lobbyTimer;
                    timerText.text = timerStr;
                    if (ck != tCol) { tCol = ck; timerText.color = !inMine ? new Color(0.95f, 0.92f, 0.84f) : urgency == 2 ? new Color(1f, 0.29f, 0.23f) : urgency == 1 ? new Color(1f, 0.63f, 0.19f) : new Color(0.95f, 0.92f, 0.84f); }
                }
                string t = timerStr;
                if (timerPlate != null)
                {
                    timerPlate.gameObject.SetActive(t.Length > 0);
                    timerPlate.localScale = timerBase * (inMine && urgency == 2 ? 1f + 0.07f * Mathf.Abs(Mathf.Sin(now * 4f)) : 1f);
                }
            }

            // 道具のスロット：選び直すとはねる
            if (slotRoots != null && slotRoots.Length > 0 && slotRoots[0] != null)
                slotRoots[0].transform.localScale = Vector3.one * (0.75f + 0.25f * EaseOutBack((now - selPopStart) / 0.3f));

            // バックパックとお金
            if (bagFill != null) bagFill.localScale = new Vector3(Mathf.Clamp01((float)used / total), 1f, 1f);
            if (bagText != null && (used != bagU || total != bagT)) { bagU = used; bagT = total; bagText.text = used + "/" + total; }
            if (moneyShown != money)
            {
                int d = money - moneyShown;
                int step = Mathf.Max(1, Mathf.Abs(d) / 12);
                moneyShown += d > 0 ? Mathf.Min(step, d) : Mathf.Max(-step, d);
            }
            if (moneyText != null && moneyShown != moneyWritten) { moneyWritten = moneyShown; moneyText.text = "" + moneyShown; }

            // 掘り具合
            bool dig = digProgress >= 0f && inMine;
            if (digRoot != null && digRoot.activeSelf != dig) digRoot.SetActive(dig);
            if (digFill != null) digFill.localScale = new Vector3(Mathf.Clamp01(digProgress), 1f, 1f);
            if (labelText != null) { string lt = now < overrideUntil ? overrideLine : progressLine; if (lt != labelWritten) { labelWritten = lt; labelText.text = lt; } }

            // 知らせの帯：0.25 秒でほどけて開き、最後の 0.4 秒で閉じる
            bool msg = now < messageUntil;
            if (ribbonRoot != null)
            {
                ribbonRoot.gameObject.SetActive(msg);
                float open = EaseOutBack((now - messageStart) / 0.25f) * Mathf.Clamp01((messageUntil - now) / 0.4f);
                ribbonRoot.localScale = new Vector3(ribbonBase.x * Mathf.Max(0.05f, open), ribbonBase.y, ribbonBase.z);
            }
            if (messageText != null)
            {
                if (!msg) messageText.text = "";
                messageText.color = new Color(1f, 1f, 1f, Mathf.Clamp01((messageUntil - now) / 0.4f) * Mathf.Clamp01((now - messageStart) / 0.15f));
            }

            // 拾った物：右からすべり込み、2.6 秒で消える
            if (feedRoots != null && feedStart != null)
                for (int j = 0; j < feedRoots.Length; j++)
                {
                    if (!feedRoots[j].gameObject.activeSelf) continue;
                    float a = now - feedStart[j];
                    if (a > 2.6f) { feedRoots[j].gameObject.SetActive(false); continue; }
                    float slide = 1f - EaseOutBack(a / 0.3f);
                    feedRoots[j].localPosition = feedBase[j] + new Vector3(slide * 0.12f, 0f, 0f);
                    feedTexts[j].color = new Color(1f, 1f, 1f, Mathf.Clamp01((2.6f - a) / 0.5f));
                }

            // 強化の垂れ幕：上から落ちてはねる
            if (bannerRoot != null && bannerRoot.gameObject.activeSelf)
            {
                if (now > titleUntil) bannerRoot.gameObject.SetActive(false);
                else
                {
                    float a = now - titleStart;
                    float drop = 1f - EaseOutBack(a / 0.45f);
                    bannerRoot.localPosition = bannerBase + new Vector3(0f, drop * 0.25f, 0f);
                    bannerRoot.localScale = Vector3.one * (1f + 0.03f * Mathf.Sin(a * 6f)) * Mathf.Clamp01((titleUntil - now) / 0.4f + 0.2f);
                    if (bannerIcon != null && bannerIcon.gameObject.activeSelf)
                    {
                        // 旗のあとから飛び出して、ふわふわ浮く
                        float pop = EaseOutBack((a - 0.25f) / 0.35f) * (a > 0.25f ? 1f : 0f);
                        bannerIcon.transform.localScale = iconScale * pop;
                        bannerIcon.transform.localPosition = iconBase + new Vector3(0f, 0.008f * Mathf.Sin(a * 4f), 0f);
                        bannerIcon.transform.localRotation = Quaternion.Euler(0f, 0f, 6f * Mathf.Sin(a * 3f));
                    }
                }
            }

            if (flashQuad != null) flashQuad.enabled = now < flashUntil;
        }
    }
}
