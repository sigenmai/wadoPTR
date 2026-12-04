using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;

namespace BlockWorld
{
    /// <summary>
    /// バックパックを開く（設計書「5.」：鉱山の中でも開いて並べ替え・捨てる）。HUD ではなく、目の前に下ろした物として出す。
    ///   開く・閉じる：VR は左手を肩の後ろへ回してグリップ、デスクトップは Tab（離れすぎても閉じる）
    ///   選ぶ・置く：VR は右手の光線＋引き金、デスクトップは見ている所＋クリック
    ///   回す：VR は右手のグリップ、デスクトップは R
    ///   捨てる：持ったまま板の外で置く（鉱山の中だけ。足もとに落ち、あとで拾える）
    ///   開いている間は歩きが遅い（ハンターから逃げながらの整理は危ない）
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class BackpackView : UdonSharpBehaviour
    {
        public PlayerState state;
        public RunController run;
        public GadgetController gadgets;
        public Hud hud;

        [Header("見た目（HudBuilder が作る）")]
        public Transform root;              // 開いたバックパック（目の前に置く）
        public Transform board;             // マス目の板（マスの原点 = 左上）
        public Transform[] cellQuads;       // マス（最大 64）
        public Renderer[] cellRenderers;
        public Transform[] tiles;           // 物（最大 64）
        public MeshFilter[] tileIcons;
        public Transform[] tileBacks;       // 物の下地（占めているマス全体）
        public TMPro.TextMeshPro[] tileCounts;
        public Transform cursor;            // 置こうとしている所（緑 = 置ける・赤 = 置けない）
        public Renderer cursorRenderer;
        public Transform held;              // 持っている物（光線の先について来る）
        public MeshFilter heldIcon;
        public Transform laser;             // VR の右手の光線
        public TMPro.TextMeshPro titleText, helpText;
        public GameObject[] modR, modL;     // 横のモジュールの見た目（番号ごと、0 = ふた）
        public AudioSource sfx;
        public AudioClip pickClip, placeClip, dropClip, openClip;
        public float cell = 0.07f;          // 1 マスの大きさ（m）
        [Header("倉庫（チェストのように開く）")]
        public Transform storageRoot;       // 板の右に出す倉庫の棚
        public Transform[] storageSlots;    // 10 種の鉱石
        public MeshFilter[] storageIcons;
        public TMPro.TextMeshPro[] storageCounts;
        public TMPro.TextMeshPro storageTitle;
        public Transform depositButton;     // 「鉱石を全部預ける」
        public float storageCell = 0.1f;
        [Header("ホットバー（板の下の 3 マス ＝ HUD の道具）")]
        public Transform hotRoot;
        public Transform[] hotSlots;
        public MeshFilter[] hotIcons;
        public TMPro.TextMeshPro[] hotCounts;
        public Transform hotSelFrame;
        public float hotStep = 0.085f;
        int hoverHot = -1;
        [Header("自分の姿（板の左。鏡に映る自分を小さなカメラで）")]
        public Camera selfCam;
        public Transform selfCamTf;           // カメラの位置（Udon は Camera.transform を使えないので別に持つ）
        public Transform helpTf;              // 下の文字の位置（同じ理由で TextMeshPro.transform の代わり）
        public Transform selfView;
        bool storageMode;
        int hoverStorage = -1;              // 0〜9 棚・10 全部預ける
        public Vector3 iconBase = Vector3.one, backBase = Vector3.one;   // 1 マスのときのアイコンと下地の大きさ

        bool open;
        int heldId = -1; bool heldRot;
        int hoverX = -1, hoverY = -1; bool onBoard;
        float refresh;
        int[] r4 = new int[4];
        int[] out3 = new int[3];
        Color ok = new Color(0.45f, 1f, 0.5f, 0.55f), bad = new Color(1f, 0.3f, 0.25f, 0.55f), blockedCol = new Color(0.4f, 0.1f, 0.1f, 1f), freeCol = Color.white;

        public bool IsOpen() { return open; }

        /// <summary>VR で左手が肩の後ろにあるか（グリップで開く合図）。</summary>
        public bool ReachingBack()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || !lp.IsUserInVR()) return false;
            VRCPlayerApi.TrackingData head = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            VRCPlayerApi.TrackingData hand = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand);
            Vector3 d = hand.position - head.position;
            Vector3 f = head.rotation * Vector3.forward; f.y = 0f; f = f.normalized;
            return Vector3.Dot(d, f) < -0.02f && d.y > -0.45f;
        }

        public override void InputGrab(bool value, UdonInputEventArgs args)
        {
            if (!value) return;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || !lp.IsUserInVR()) return;
            if (args.handType == HandType.LEFT && (open || ReachingBack())) { Toggle(); return; }
            if (args.handType == HandType.RIGHT && open) Rotate();
        }

        public override void InputUse(bool value, UdonInputEventArgs args)
        {
            if (!value || !open) return;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null) return;
            if (lp.IsUserInVR() && args.handType != HandType.RIGHT) return;
            Click();
        }

        /// <summary>倉庫の窓口で開く：バックパックと倉庫の棚を並べて出す（マイクラのチェストのように）。</summary>
        public void OpenStorage()
        {
            if (state == null) return;
            if (!open) Toggle();
            storageMode = true;
            if (storageRoot != null) storageRoot.gameObject.SetActive(true);
            refresh = 0f;
        }

        public bool StorageOpen() { return open && storageMode; }

        /// <summary>倉庫の棚の i 番目の鉱石（ShopUI.ShelfOre と同じ並び）。</summary>
        int SlotOre(int i) { return i < 9 ? MineGen.COAL + i : MineGen.STAR; }

        public void Toggle()
        {
            if (state == null) return;
            open = !open;
            heldId = -1;
            if (!open) { storageMode = false; if (storageRoot != null) storageRoot.gameObject.SetActive(false); }
            root.gameObject.SetActive(open);
            if (selfCam != null) selfCam.enabled = open;
            if (open)
            {
                // 胸の前 0.55m、少し下に、こちらへ傾けて置く
                VRCPlayerApi lp = Networking.LocalPlayer;
                VRCPlayerApi.TrackingData h = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                Vector3 f = h.rotation * Vector3.forward; f.y = 0f; f = f.normalized;
                root.position = h.position + f * 0.55f + Vector3.down * 0.35f;
                root.rotation = Quaternion.LookRotation(f, Vector3.up) * Quaternion.Euler(35f, 0f, 0f);
                if (sfx != null && openClip != null) sfx.PlayOneShot(openClip);
                refresh = 0f;
            }
            if (laser != null) laser.gameObject.SetActive(false);
        }

        void Rotate()
        {
            if (heldId < 0) return;
            heldRot = !heldRot;
            if (sfx != null && pickClip != null) sfx.PlayOneShot(pickClip);
        }

        void Click()
        {
            if (hoverHot >= 0)
            {
                // ホットバー：持っている道具を置く・何も持っていなければそのマスを選ぶ
                if (heldId >= 0) { if (!state.SetHotbar(hoverHot, state.ItemKindOf(heldId))) { hud.Deny(); return; } heldId = -1; }
                else state.hotSel = hoverHot;
                if (sfx != null && placeClip != null) sfx.PlayOneShot(placeClip);
                refresh = 0f; return;
            }
            if (storageMode && StorageClick()) return;
            if (heldId < 0)
            {
                if (!onBoard) return;
                int id = state.cells[hoverY * state.gridW + hoverX];
                if (id < 0) return;
                heldId = id;
                state.ItemRect(id, r4);
                heldRot = r4[2] != BackpackMath.ItemW(state.ItemKindOf(id)) || r4[3] != BackpackMath.ItemH(state.ItemKindOf(id));
                if (sfx != null && pickClip != null) sfx.PlayOneShot(pickClip);
                return;
            }
            if (onBoard)
            {
                int w = HeldW(), h = HeldH();
                int x = hoverX - (w - 1) / 2, y = hoverY - (h - 1) / 2;
                if (state.MoveItem(heldId, x, y, heldRot))
                {
                    heldId = -1;
                    if (sfx != null && placeClip != null) sfx.PlayOneShot(placeClip);
                    refresh = 0f;
                }
                return;
            }
            // 板の外：捨てる
            if (run == null || !run.InMine()) { hud.Deny(); return; }
            if (state.TakeOut(heldId, out3))
            {
                VRCPlayerApi lp = Networking.LocalPlayer;
                Vector3 at = lp.GetPosition() + lp.GetRotation() * new Vector3(0f, 0.3f, 0.7f);
                if (gadgets != null) gadgets.DropStack(out3[0], out3[1], out3[2], at);
                if (sfx != null && dropClip != null) sfx.PlayOneShot(dropClip);
            }
            heldId = -1; refresh = 0f;
        }

        /// <summary>倉庫を開いているときのクリック。扱ったら true。
        ///   バックパックの鉱石をクリック：そのかたまりを倉庫へ（持っている鉱石を棚に置いても同じ）
        ///   棚をクリック：その鉱石を 1 かたまり（重ねられる数まで）バックパックへ
        ///   「全部預ける」：鉱石を全部倉庫へ</summary>
        bool StorageClick()
        {
            if (hoverStorage == 10)
            {
                int n = state.DepositAll();
                if (hud != null && n <= 0) hud.Deny();
                if (n > 0 && sfx != null && placeClip != null) sfx.PlayOneShot(placeClip);
                heldId = -1; refresh = 0f; return true;
            }
            if (hoverStorage >= 0)
            {
                if (run != null && run.InMine()) { if (hud != null) hud.Deny(); refresh = 0f; return true; }   // 鉱山の中では倉庫に触れない
                if (heldId >= 0)
                {
                    if (state.StoreItem(heldId)) { heldId = -1; if (sfx != null && placeClip != null) sfx.PlayOneShot(placeClip); }
                    else if (hud != null) hud.Deny();
                    refresh = 0f; return true;
                }
                int ore = SlotOre(hoverStorage);
                int got = state.Withdraw(ore);
                if (hud != null && got <= 0) hud.Deny();
                if (got > 0 && sfx != null && pickClip != null) sfx.PlayOneShot(pickClip);
                refresh = 0f; return true;
            }
            if (heldId < 0 && onBoard)
            {
                int id = state.cells[hoverY * state.gridW + hoverX];
                if (id >= 0 && state.StoreItem(id)) { if (sfx != null && placeClip != null) sfx.PlayOneShot(placeClip); refresh = 0f; return true; }
            }
            return false;
        }

        // 持っている物の幅と高さ（回していれば入れ替え）
        int HeldW() { int k = state.ItemKindOf(heldId); return heldRot ? BackpackMath.ItemH(k) : BackpackMath.ItemW(k); }
        int HeldH() { int k = state.ItemKindOf(heldId); return heldRot ? BackpackMath.ItemW(k) : BackpackMath.ItemH(k); }

        void Update()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || state == null || root == null) return;
            bool vr = lp.IsUserInVR();
            if (!vr && Input.GetKeyDown(KeyCode.Tab)) Toggle();
            if (!open) return;
            if (!vr && Input.GetKeyDown(KeyCode.R)) Rotate();
            if (Vector3.Distance(lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position, root.position) > 2.2f) { Toggle(); return; }   // 離れたら閉じる（頭からの距離。背の高いアバターでも開ける）

            // 光線（VR は右手、デスクトップは頭）と板の面の交わり
            VRCPlayerApi.TrackingData td = lp.GetTrackingData(vr ? VRCPlayerApi.TrackingDataType.RightHand : VRCPlayerApi.TrackingDataType.Head);
            Vector3 dir = td.rotation * (vr ? new Vector3(0f, -0.6f, 1f).normalized : Vector3.forward);
            Vector3 n = board.forward, o = board.position;
            float den = Vector3.Dot(dir, n);
            onBoard = false; hoverX = -1; hoverY = -1;
            Vector3 hit = td.position + dir * 1.5f;
            if (Mathf.Abs(den) > 1e-4f)
            {
                float t = Vector3.Dot(o - td.position, n) / den;
                if (t > 0f && t < 3f)
                {
                    hit = td.position + dir * t;
                    Vector3 l = board.InverseTransformPoint(hit);
                    int cx = Mathf.FloorToInt(l.x / cell), cy = Mathf.FloorToInt(-l.y / cell);
                    if (cx >= 0 && cy >= 0 && cx < state.gridW && cy < state.gridH) { onBoard = true; hoverX = cx; hoverY = cy; }
                    hoverHot = -1;
                    hoverStorage = -1;
                    if (storageMode && storageRoot != null)
                    {
                        Vector3 sl = storageRoot.InverseTransformPoint(hit);
                        int sx = Mathf.FloorToInt(sl.x / storageCell), sy = Mathf.FloorToInt(-sl.y / storageCell);
                        if (sx >= 0 && sx < 5 && sy >= 0 && sy < 2) hoverStorage = sy * 5 + sx;
                        else if (depositButton != null && Mathf.Abs(sl.x - depositButton.localPosition.x) < 0.16f && Mathf.Abs(sl.y - depositButton.localPosition.y) < 0.04f) hoverStorage = 10;
                    }
                    if (hotRoot != null && !onBoard && hoverStorage < 0)   // ホットバー（マス目・倉庫の棚の上では反応しない）
                    {
                        Vector3 hl = hotRoot.InverseTransformPoint(hit);
                        int hi = Mathf.RoundToInt(hl.x / hotStep) + 1;
                        if (hi >= 0 && hi < 3 && Mathf.Abs(hl.x - (hi - 1) * hotStep) < hotStep * 0.5f && Mathf.Abs(hl.y) < hotStep * 0.5f) hoverHot = hi;
                    }
                }
            }
            if (laser != null)
            {
                laser.gameObject.SetActive(vr);
                if (vr)
                {
                    Vector3 d = hit - td.position;
                    laser.position = td.position + d * 0.5f;
                    laser.rotation = Quaternion.LookRotation(d);
                    laser.localScale = new Vector3(0.004f, 0.004f, d.magnitude);
                }
            }

            refresh -= Time.deltaTime;
            if (refresh <= 0f) { refresh = 0.1f; Layout(); }
            SelfCamera(lp);

            // 置こうとしている所
            if (cursor != null)
            {
                int w = heldId >= 0 ? HeldW() : 1, h = heldId >= 0 ? HeldH() : 1;
                cursor.gameObject.SetActive(onBoard);
                if (onBoard)
                {
                    int x = heldId >= 0 ? hoverX - (w - 1) / 2 : hoverX, y = heldId >= 0 ? hoverY - (h - 1) / 2 : hoverY;
                    cursor.localPosition = new Vector3((x + w * 0.5f) * cell, -(y + h * 0.5f) * cell, -0.004f);
                    cursor.localScale = new Vector3(w, h, 1f);
                    if (cursorRenderer != null) cursorRenderer.material.color = heldId < 0 || state.CanMoveTo(heldId, x, y, w, h) ? ok : bad;
                }
            }
            if (held != null)
            {
                held.gameObject.SetActive(heldId >= 0);
                if (heldId >= 0)
                {
                    held.position = hit - board.forward * 0.03f;
                    held.rotation = board.rotation * Quaternion.Euler(0f, 0f, heldRot ? 90f : 0f);
                }
            }
            // 指している物の名前（倉庫の棚は題の行に出す）
            string hoverName = "";
            int hid = onBoard ? state.cells[hoverY * state.gridW + hoverX] : -1;
            if (heldId >= 0) hid = heldId;
            if (hoverHot >= 0 && heldId < 0 && state.hotbar[hoverHot] >= 0) { int hk = state.hotbar[hoverHot]; hid = -1; hoverName = GadgetMath.ItemName(hk); }
            if (hid >= 0 && state.ItemKindOf(hid) >= 0)
            {
                int ore = state.ItemOreOf(hid);
                hoverName = ore != 0 ? PlayerState.OreName(ore) : GadgetMath.ItemName(state.ItemKindOf(hid));
                int c = state.ItemCountOf(hid);
                if (c > 1) hoverName += " ×" + c;
            }
            if (helpText != null)   // 指している物の名前と、操作
                helpText.text = (hoverName.Length > 0 ? "<size=150%><b>" + hoverName + "</b></size>\n" : "") + (heldId >= 0
                    ? (vr ? "引き金 置く　右グリップ 回す" : "クリック 置く　R 回す")
                    : (vr ? "引き金 つかむ　肩の後ろでグリップ 閉じる" : "クリック つかむ　Tab 閉じる"));
        }

        /// <summary>自分の姿：目の前 1.6m から自分を写す（鏡と同じ層だけ）。開いている間だけ。</summary>
        void SelfCamera(VRCPlayerApi lp)
        {
            if (selfCamTf == null || lp == null) return;
            Vector3 p = lp.GetPosition();
            Quaternion rot = lp.GetRotation();
            Vector3 f = rot * Vector3.forward;
            selfCamTf.position = p + f * 1.7f + Vector3.up * 1.0f;
            selfCamTf.rotation = Quaternion.LookRotation(-f + Vector3.down * 0.08f, Vector3.up);
        }

        /// <summary>マスと物を並べ直す。</summary>
        void Layout()
        {
            int W = state.gridW, H = state.gridH;
            // ホットバー：板のすぐ下
            if (hotRoot != null)
            {
                hotRoot.localPosition = new Vector3(0f, -H * cell * 0.5f - 0.065f, 0f);
                state.RefreshHotbar();
                for (int i = 0; i < 3 && hotIcons != null && i < hotIcons.Length; i++)
                {
                    int k = state.hotbar[i];
                    hotIcons[i].gameObject.SetActive(k >= 0);
                    if (k >= 0 && hud.itemIcons != null && k < hud.itemIcons.Length) hotIcons[i].sharedMesh = hud.itemIcons[k];
                    int c = k >= 0 ? state.CountItem(k) : 0;
                    hotCounts[i].text = c > 1 ? "" + c : "";
                }
                if (hotSelFrame != null) hotSelFrame.localPosition = new Vector3((state.hotSel - 1) * hotStep, 0f, -0.003f);
                if (helpTf != null) helpTf.localPosition = new Vector3(0f, -H * cell * 0.5f - 0.135f, -0.004f);
            }
            for (int i = 0; i < cellQuads.Length; i++)
            {
                bool on = i < W * H;
                cellQuads[i].gameObject.SetActive(on);
                if (!on) continue;
                cellQuads[i].localPosition = new Vector3(((i % W) + 0.5f) * cell, -((i / W) + 0.5f) * cell, 0.002f);
                if (cellRenderers != null && i < cellRenderers.Length) cellRenderers[i].material.color = state.cells[i] == -2 ? blockedCol : freeCol;
            }
            int used = 0;
            for (int id = 0; id < state.MaxItems() && used < tiles.Length; id++)
            {
                int k = state.ItemKindOf(id);
                if (k < 0 || !state.ItemRect(id, r4)) continue;
                Transform t = tiles[used];
                t.gameObject.SetActive(true);
                t.localPosition = new Vector3((r4[0] + r4[2] * 0.5f) * cell, -(r4[1] + r4[3] * 0.5f) * cell, -0.001f);
                float s = Mathf.Min(r4[2], r4[3]);
                tileIcons[used].transform.localScale = iconBase * s;
                if (tileBacks != null && used < tileBacks.Length) tileBacks[used].localScale = new Vector3(backBase.x * r4[2], backBase.y * r4[3], 1f);
                int ore = state.ItemOreOf(id);
                Mesh m = (k == BackpackMath.ITEM_BIG_CRYSTAL || k == BackpackMath.ITEM_STAR_IRON) && hud.itemIcons != null && hud.itemIcons[k] != null ? hud.itemIcons[k] : ore != 0 && hud.oreIcons != null ? hud.oreIcons[ore] : hud.itemIcons != null && k < hud.itemIcons.Length ? hud.itemIcons[k] : null;
                tileIcons[used].sharedMesh = m;
                int c = state.ItemCountOf(id);
                tileCounts[used].text = c > 1 ? "" + c : "";
                // 持っている物は薄く
                tileIcons[used].gameObject.SetActive(id != heldId);
                if (id == heldId && heldIcon != null) heldIcon.sharedMesh = m;
                used++;
            }
            for (int i = used; i < tiles.Length; i++) tiles[i].gameObject.SetActive(false);
            board.localPosition = new Vector3(-W * cell * 0.5f, H * cell * 0.5f, 0f);
            if (storageMode && storageRoot != null)
            {
                storageRoot.localPosition = new Vector3(W * cell * 0.5f + 0.1f, H * cell * 0.5f - 0.02f, 0f);
                for (int i = 0; i < 10 && storageIcons != null && i < storageIcons.Length; i++)
                {
                    int o = SlotOre(i), have = state.storage != null ? state.storage[o] : 0;
                    storageIcons[i].sharedMesh = hud != null && hud.oreIcons != null && o < hud.oreIcons.Length ? hud.oreIcons[o] : null;
                    storageCounts[i].text = have > 0 ? "" + have : "<color=#8a7a6a>0</color>";
                    storageSlots[i].localScale = storageSlots[0].localScale.x * Vector3.one;
                }
                if (storageTitle != null) storageTitle.text = hoverStorage >= 0 && hoverStorage < 10 ? PlayerState.OreName(SlotOre(hoverStorage)) : (state.storage[MineGen.HOT_ORE] > 0 ? "<color=#ff6ad8>高活性鉱石 " + state.storage[MineGen.HOT_ORE] + "</color>" : "");
            }
            if (titleText != null)
            {
                int pct = Mathf.RoundToInt((1f - BackpackMath.SpeedFactor(state.UsedCells(), state.TotalCells(), state.HasModule(BackpackMath.MOD_LIGHT_FRAME))) * 100f);
                int slots = BackpackMath.ModuleSlots(state.packLevel);
                string mods = "";
                if (slots >= 1 && state.modR > 0) mods += GadgetMath.ModuleName(state.modR);
                if (slots >= 2 && state.modL > 0) mods += (mods.Length > 0 ? "・" : "") + GadgetMath.ModuleName(state.modL);
                titleText.text = state.UsedCells() + " / " + state.TotalCells() + (pct > 0 ? "   <size=80%><color=#ffb04a>−" + pct + "%</color></size>" : "")
                               + (mods.Length > 0 ? "\n<size=70%><color=#9ad8ff>モジュール：" + mods + "</color></size>" : "");
            }
        }
    }
}
