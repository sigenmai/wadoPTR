using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// 店ごとの専用の看板（tools/ui/gen_shop.py の絵）。近くにいる間だけ 0.5 秒ごとに中身を書き直す。
    ///   買い取り所：バックパックの鉱石 × 今日の相場（上がり下がりの矢印）と合計
    ///   倉庫：預ける数と倉庫の棚（10 種）
    ///   鍛冶屋（ツルハシ・剣）：今 → 次 の絵と性能、要る物（足りる物は緑・足りない物は赤）
    ///   工房：今 → 次 のマス目（増えるマスは緑）、要る物
    ///   帰りのトロッコ：ノルマの棒と積める鉱石
    ///   道具屋の黒板：12 種の値段・持っている数・工房のレベル
    /// ボタン（ShopButton）は窓口（ShopCounter）と同じことをする。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ShopUI : UdonSharpBehaviour
    {
        public const int GADGETS = 6;
        public int mode;
        public bool dark = true;                 // 暗い板（明るい文字）か、明るい板（買い取り所の羊皮紙）か
        public ShopCounter counter;
        public PlayerState state;
        public RunController run;
        public DepartureTrain train;

        public TMPro.TextMeshPro tTotal, tStatus, tInfo, tCur, tNext, tCost, tQuota, tButton;
        // 行（買い取り所・道具屋）
        public GameObject[] rowRoots;
        public MeshFilter[] rowIcons, rowArrows;
        public TMPro.TextMeshPro[] rowA, rowB, rowC;
        // 倉庫の棚
        public MeshFilter[] shelfIcons;
        public TMPro.TextMeshPro[] shelfTexts;
        // 今 → 次
        public MeshFilter curIcon, nextIcon;
        public MeshFilter[] reqIcons;             // 要る遺物（右上）
        public TMPro.TextMeshPro[] reqTexts;
        public Mesh[] artIcons;
        public Transform curGrid, nextGrid;
        public Transform[] curCells, nextCells;
        public MeshFilter[] nextCellFilters;
        public float cellStep = 0.07f, gridSpan = 0.42f;
        // ノルマの棒
        public Transform barFill;
        public MeshFilter barFillFilter;
        // ボタン
        public MeshFilter buttonFilter;
        public Mesh buttonOn, buttonOff;
        // 絵
        public Mesh[] oreIcons, pickIcons, swordIcons, itemIcons;
        public Mesh[] itemDim;                    // まだ解放されていない道具（灰色）
        public Mesh arrowUp, arrowDown, cellMesh, cellNewMesh, barFillMesh, barDoneMesh;

        float refresh;
        int[] counts;
        int[] order;

        public void Kick() { refresh = 0f; }

        void Update()
        {
            refresh -= Time.deltaTime;
            if (refresh > 0f) return;
            refresh = 0.5f;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || state == null) return;
            if ((lp.GetPosition() - transform.position).sqrMagnitude > 12f * 12f) { refresh = 1.5f; return; }
            Redraw();
        }

        string Good() { return dark ? "#8dff9a" : "#2e7d32"; }
        string Bad() { return dark ? "#ff8a7a" : "#c62828"; }
        string Col(string s, bool ok) { return "<color=" + (ok ? Good() : Bad()) + ">" + s + "</color>"; }

        void SetButton(bool ok)
        {
            if (buttonFilter != null) buttonFilter.sharedMesh = ok ? buttonOn : buttonOff;
        }

        static Mesh At(Mesh[] a, int i) { return a != null && i >= 0 && i < a.Length ? a[i] : null; }

        public void Redraw()
        {
            if (counts == null) { counts = new int[MineGen.BLOCK_TYPES]; order = new int[MineGen.BLOCK_TYPES]; }
            for (int i = 0; i < counts.Length; i++) counts[i] = 0;   // CountOres は足していくので毎回 0 から（前は書き直すたびに増えていた）
            if (mode == ShopCounter.SELL) DrawSell();
            else if (mode == ShopCounter.DEPOSIT) DrawDeposit();
            else if (mode == ShopCounter.PICKAXE) DrawPickaxe();
            else if (mode == ShopCounter.WEAPON) DrawWeapon();
            else if (mode == ShopCounter.BACKPACK) DrawBackpack();
            else if (mode == ShopCounter.RETURN) DrawReturn();
            else if (mode == GADGETS) DrawGadgets();
        }

        // ---- 買い取り所 ----
        void DrawSell()
        {
            state.CountOres(counts);
            int day = PlayerState.Today(), total = 0, kinds = 0;
            for (int o = 0; o < MineGen.BLOCK_TYPES; o++)
            {
                if (counts[o] <= 0) continue;
                total += MarketMath.Price(o, day) * counts[o];
                order[kinds++] = o;
            }
            // 小計の大きい順（並べ替え：数が少ないので選び出し）
            for (int i = 0; i < kinds; i++)
            {
                int best = i;
                for (int j = i + 1; j < kinds; j++)
                    if (MarketMath.Price(order[j], day) * counts[order[j]] > MarketMath.Price(order[best], day) * counts[order[best]]) best = j;
                int t = order[i]; order[i] = order[best]; order[best] = t;
            }
            int rows = rowRoots != null ? rowRoots.Length : 0;
            for (int i = 0; i < rows; i++)
            {
                bool on = i < kinds;
                rowRoots[i].SetActive(on);
                if (!on) continue;
                int o = order[i], p = MarketMath.Price(o, day), tr = MarketMath.Trend(o, day);
                rowIcons[i].sharedMesh = At(oreIcons, o);
                rowA[i].text = PlayerState.OreName(o) + " ×" + counts[o];
                rowB[i].text = p + " G";
                rowC[i].text = (p * counts[o]) + " G";
                rowArrows[i].gameObject.SetActive(tr != 0);
                rowArrows[i].sharedMesh = tr > 0 ? arrowUp : arrowDown;
            }
            if (tTotal != null) tTotal.text = total + " G";
            if (tStatus != null)
            {
                int ev = MarketMath.EventOre(day);
                string s;
                if (kinds > rows) s = "+" + (kinds - rows);
                else if (ev != 0 && MarketMath.EventOf(ev, day) == MarketMath.EVENT_BOOM) s = PlayerState.OreName(ev) + " <color=#2e7d32>▲</color>";
                else if (ev != 0 && MarketMath.EventOf(ev, day) == MarketMath.EVENT_CRASH) s = PlayerState.OreName(ev) + " <color=#c62828>▼</color>";
                else s = "";
                tStatus.text = s;
            }
            SetButton(total > 0);
        }

        // ---- 倉庫 ----
        void DrawDeposit()
        {
            state.CountOres(counts);
            int n = 0;
            for (int o = 0; o < MineGen.BLOCK_TYPES; o++) n += counts[o];
            if (tInfo != null) tInfo.text = n > 0 ? "× " + n : "";
            if (shelfIcons != null)
                for (int i = 0; i < shelfIcons.Length; i++)
                {
                    int o = ShelfOre(i);
                    int have = state.storage != null ? state.storage[o] : 0;
                    if (shelfTexts[i] != null) shelfTexts[i].text = have > 0 ? "×" + have : "<color=#8a7a6a>×0</color>";
                }
            if (tStatus != null) tStatus.text = "";
            SetButton(true);
        }

        /// <summary>倉庫の棚に並べる鉱石（石炭〜虹色、星の鉄）。</summary>
        public int ShelfOre(int i) { return i < 9 ? MineGen.COAL + i : MineGen.STAR; }

        string Have(int ore, int need)
        {
            int have = state.storage[ore];
            return Col(PlayerState.OreName(ore) + " " + have + " / " + need, have >= need);
        }

        string Money(int m) { return Col(m + " G", state.money >= m); }

        /// <summary>要る遺物をボタンの右のアイコンで見せる（k 番目の枠）。</summary>
        void Req(int k, int a, int n)
        {
            if (reqIcons == null || k >= reqIcons.Length || reqIcons[k] == null) return;
            bool on = a != ArtifactMath.NONE && n > 0;
            reqIcons[k].gameObject.SetActive(on); reqTexts[k].gameObject.SetActive(on);
            if (!on) return;
            reqIcons[k].sharedMesh = At(artIcons, a);
            reqTexts[k].text = Col(state.artifacts[a] + "/" + n, state.artifacts[a] >= n);
        }

        static string F1(float v) { int k = Mathf.RoundToInt(v * 10f); return (k / 10) + "." + (k % 10); }

        // ---- ツルハシ ----
        void DrawPickaxe()
        {
            int c = state.tier, t = c + 1;
            Req(0, ArtifactMath.NONE, 0); Req(1, ArtifactMath.NONE, 0);
            curIcon.sharedMesh = At(pickIcons, c);
            tCur.text = PlayerState.PickaxeName(c) + "\n速さ ×" + F1(PickaxeMath.Speed(c)) + "\n硬さ " + PickaxeMath.Hardness(c);
            if (t >= PickaxeMath.TIERS)
            {
                if (state.hasLaser) { nextIcon.sharedMesh = null; tNext.text = "MAX"; tCost.text = ""; SetButton(false); return; }
                nextIcon.sharedMesh = At(pickIcons, c);
                tNext.text = "採掘レーザー\n届く " + (int)PickaxeMath.LASER_REACH + "m\n速さ ×" + F1(PickaxeMath.LASER_SPEED);
                int hot = state.storage[MineGen.HOT_ORE];
                tCost.text = Money(PickaxeMath.LASER_MONEY) + "   " + Have(PickaxeMath.LASER_ORE, PickaxeMath.LASER_ORE_COUNT) + "   " + Col("高活性鉱石 " + hot + "/" + PickaxeMath.LASER_HOT_COUNT, hot >= PickaxeMath.LASER_HOT_COUNT);
                SetButton(state.money >= PickaxeMath.LASER_MONEY && state.storage[PickaxeMath.LASER_ORE] >= PickaxeMath.LASER_ORE_COUNT && hot >= PickaxeMath.LASER_HOT_COUNT);
                return;
            }
            nextIcon.sharedMesh = At(pickIcons, t);
            tNext.text = PlayerState.PickaxeName(t) + "\n速さ ×" + F1(PickaxeMath.Speed(t)) + "\n硬さ " + PickaxeMath.Hardness(t);
            int lv = state.FacilityLevel(RunRules.F_SHOP);
            if (t > PickaxeMath.MaxTierForShop(lv)) { tCost.text = Col("道具屋 Lv " + (lv + 1), false); SetButton(false); return; }
            int m = PickaxeMath.UpgradeMoney(t), ore = PickaxeMath.UpgradeOre(t), oc = PickaxeMath.UpgradeOreCount(t);
            int aa = ArtifactMath.PickaxeReqA(t), ac = ArtifactMath.PickaxeReqACount(t), ab = ArtifactMath.PickaxeReqB(t), bc = ArtifactMath.PickaxeReqBCount(t);
            tCost.text = Money(m) + "   " + Have(ore, oc);
            Req(0, aa, ac); Req(1, ab, bc);
            bool ok = state.money >= m && state.storage[ore] >= oc
                      && (aa == ArtifactMath.NONE || state.artifacts[aa] >= ac) && (ab == ArtifactMath.NONE || state.artifacts[ab] >= bc);
            SetButton(ok);
        }

        // ---- 剣 ----
        string SwordText(int t)
        {
            if (t <= 0) return "—";
            string s = WeaponMath.Name(t) + "\nダメージ " + WeaponMath.Damage(t);
            if (WeaponMath.HunterStagger(t) > 0f) s += "\n<color=#ffd24a>ひるませる</color>";
            return s;
        }

        void DrawWeapon()
        {
            int c = state.weaponTier, t = c + 1;
            Req(0, ArtifactMath.NONE, 0); Req(1, ArtifactMath.NONE, 0);
            curIcon.sharedMesh = At(swordIcons, c);
            tCur.text = SwordText(c);
            if (t >= WeaponMath.TIERS)
            {
                nextIcon.sharedMesh = null; tNext.text = "MAX"; tCost.text = ""; SetButton(false); return;
            }
            nextIcon.sharedMesh = At(swordIcons, t);
            tNext.text = SwordText(t);
            if (t > WeaponMath.MaxTierForShop(state.FacilityLevel(RunRules.F_SHOP))) { tCost.text = Col("道具屋 Lv " + (t - 1), false); SetButton(false); return; }
            int m = WeaponMath.UpgradeMoney(t), ore = WeaponMath.UpgradeOre(t), oc = WeaponMath.UpgradeOreCount(t);
            tCost.text = Money(m) + (ore != 0 ? "   " + Have(ore, oc) : "");
            SetButton(state.money >= m && (ore == 0 || state.storage[ore] >= oc));
        }

        // ---- バックパック ----
        void LayoutGrid(Transform[] cells, MeshFilter[] filters, int w, int h, int oldW, int oldH)
        {
            if (cells == null) return;
            int big = w > h ? w : h;
            float step = cellStep;
            if (big * step > gridSpan) step = gridSpan / big;
            float sc = step / cellStep;
            for (int k = 0; k < cells.Length; k++)
            {
                int i = k % 8, j = k / 8;
                bool on = i < w && j < h;
                cells[k].gameObject.SetActive(on);
                if (!on) continue;
                cells[k].localPosition = new Vector3((i - (w - 1) * 0.5f) * step, ((h - 1) * 0.5f - j) * step, 0f);
                cells[k].localScale = new Vector3(sc, sc, 1f);
                if (filters != null) filters[k].sharedMesh = (i >= oldW || j >= oldH) ? cellNewMesh : cellMesh;
            }
        }

        void DrawBackpack()
        {
            bool pouch = state.HasModule(BackpackMath.MOD_POUCH);
            int w = state.gridW, h = state.gridH, b = state.packLevel + 1;
            LayoutGrid(curCells, null, w, h, w, h);
            tCur.text = w + " × " + h;
            if (b > BackpackMath.LEVELS)
            {
                nextGrid.gameObject.SetActive(false); tNext.text = "MAX"; tCost.text = ""; SetButton(false); return;
            }
            nextGrid.gameObject.SetActive(true);
            int nw = BackpackMath.GridW(b), nh = BackpackMath.GridH(b, pouch);
            LayoutGrid(nextCells, nextCellFilters, nw, nh, w, h);
            tNext.text = nw + " × " + nh;
            int m = BackpackMath.UpgradeMoney(b), ore = BackpackMath.UpgradeOre(b), oc = BackpackMath.UpgradeOreCount(b);
            int ba = ArtifactMath.BackpackReq(b);
            string s = Money(m) + "   " + Have(ore, oc);
            Req(0, ba, ba == ArtifactMath.NONE ? 0 : 1); Req(1, ArtifactMath.NONE, 0);
            bool empty = state.UsedCells() == 0;
            if (!empty) s += "\n" + Col("0 / " + state.UsedCells(), false);
            tCost.text = s;
            SetButton(empty && state.money >= m && state.storage[ore] >= oc && (ba == ArtifactMath.NONE || state.artifacts[ba] >= 1));
        }

        // ---- 帰りのトロッコ ----
        void DrawReturn()
        {
            int quota = run != null && run.InMine() ? run.Quota() : train != null ? train.CurrentQuota() : 0, haul = train != null ? train.Haul() : 0;
            bool done = run != null && run.QuotaDone();
            if (tQuota != null) tQuota.text = done ? Col("✓ " + haul + " / " + quota, true) : haul + " / " + quota;
            float f = quota > 0 ? Mathf.Clamp01(haul / (float)quota) : 1f;
            if (barFill != null) barFill.localScale = new Vector3(f < 0.001f ? 0.001f : f, 1f, 1f);
            if (barFillFilter != null) barFillFilter.sharedMesh = done ? barDoneMesh : barFillMesh;
            state.CountOres(counts);
            int n = 0, v = 0;
            for (int o = 0; o < MineGen.BLOCK_TYPES; o++) { n += counts[o]; v += MarketMath.BasePrice(o) * counts[o]; }
            if (tInfo != null)
                tInfo.text = done || n <= 0 ? "" : "+" + v;
            if (tButton != null) tButton.text = done ? "帰る" : "積む";
            SetButton(done || n > 0);
        }

        // ---- 道具屋の黒板 ----
        void DrawGadgets()
        {
            if (rowRoots == null) return;
            for (int i = 0; i < rowRoots.Length && i < GadgetMath.SHELF; i++)
            {
                int k = GadgetMath.ShelfItem(i);
                rowIcons[i].sharedMesh = state.Unlocked(k) || At(itemDim, k) == null ? At(itemIcons, k) : At(itemDim, k);
                string s = GadgetMath.ItemName(k);
                if (!state.Unlocked(k)) s = "<color=#8f9a90>" + s + " <size=80%>" + GadgetMath.NeedText(k, null) + "</size></color>";
                else
                {
                    bool owned = GadgetMath.IsGadget(k) && (state.ownedGadgets & (1 << k)) != 0;
                    s += owned ? " <color=#9ad0ff>持っている</color>" : " <color=#ffe08a>" + GadgetMath.Price(k) + "G</color>";
                    int inBag = state.CountItem(k);
                    if (inBag > 0) s += " ×" + inBag;
                }
                rowA[i].text = s;
            }
            if (tStatus != null) tStatus.text = state.money + " G";
        }
    }
}
