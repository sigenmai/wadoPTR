using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Persistence;

namespace BlockWorld
{
    /// <summary>
    /// 自分（ローカルのプレイヤー）の持ち物と成長：お金・ツルハシの段階・バックパックの段階とマス目・倉庫の鉱石。
    /// お金・段階・倉庫は VRChat の Persistence（PlayerData）に保存し、ワールドを出ても残る（キーは "bw." で始まる）。
    /// バックパックの中身は 1 回の潜りの間だけ（死ぬと失う。生還したら持ったまま拠点へ）。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PlayerState : UdonSharpBehaviour
    {
        public Hud hud;

        [System.NonSerialized] public int money;
        [System.NonSerialized] public int tier;            // ツルハシ 0〜11
        [System.NonSerialized] public int laserCharge;      // 高活性鉱石から入れた、あと掘れる数
        [System.NonSerialized] public int weaponTier;      // 剣 0（なし）〜6
        [System.NonSerialized] public int packLevel = 1;    // バックパック 1〜6
        [System.NonSerialized] public int[] storage;        // 倉庫の鉱石（ブロックの番号ごとの数）
        [System.NonSerialized] public bool loaded;

        // アーティファクト（遺物）：持っている数・かけら（保存）と、この潜りで見つけた物（生還したら持ち帰る。死ぬと失う）
        [System.NonSerialized] public int[] artifacts;
        [System.NonSerialized] public int[] fragments;
        [System.NonSerialized] public int[] runFound;
        [System.NonSerialized] public int runDeepest;     // この潜りで行った一番深い層（0〜3）
        [System.NonSerialized] public int runVisited;     // この潜りで入った生成物（ビット）
        [System.NonSerialized] public int runChestIn;     // この潜りで宝箱を開けた生成物（ビット）

        // バックパック：マス目と、入っている物（鉱石）
        [System.NonSerialized] public int[] cells;
        [System.NonSerialized] public int gridW, gridH;
        int[] itemKind;    // 物の番号 → 種類（BackpackMath.ITEM_*、-1 = 空き）
        int[] itemOre;     // 鉱石ならそのブロックの番号
        int[] itemCount;   // 重ねた数
        const int MAX_ITEMS = 64;

        // 道具とモジュール（保存）：持っているガジェット（ビット）・持っているモジュール（ビット）・付けているモジュール（右・左）
        [System.NonSerialized] public int ownedGadgets, ownedMods, modR, modL;
        [System.NonSerialized] public float fuelSeconds;     // ドリルの燃料の残り（潜りの間だけ）
        [System.NonSerialized] public int[] facility;        // 施設のレベル（RunRules.F_*、1 から）

        const string K_MONEY = "bw.money", K_TIER = "bw.tier", K_PACK = "bw.pack", K_STORE = "bw.store.", K_ART = "bw.art.", K_FRAG = "bw.frag.",
                     K_GAD = "bw.gad", K_MODS = "bw.mods", K_MODR = "bw.modR", K_MODL = "bw.modL", K_FAC = "bw.fac.", K_WEAPON = "bw.weapon", K_UNL = "bw.unlock", K_PERMIT = "bw.permit";

        void Start() { Ensure(); }

        /// <summary>配列を用意する（Start と OnPlayerRestored のどちらが先でもよいように）。</summary>
        void Ensure()
        {
            if (storage != null) return;
            storage = new int[MineGen.BLOCK_TYPES];
            itemKind = new int[MAX_ITEMS]; itemOre = new int[MAX_ITEMS]; itemCount = new int[MAX_ITEMS];
            artifacts = new int[ArtifactMath.COUNT]; fragments = new int[ArtifactMath.COUNT]; runFound = new int[ArtifactMath.COUNT];
            facility = new int[RunRules.FACILITIES];
            for (int f = 0; f < RunRules.FACILITIES; f++) facility[f] = 1;
            ResizeBackpack();
        }

        public override void OnPlayerRestored(VRCPlayerApi player)
        {
            if (player == null || !player.isLocal) return;
            Ensure();
            int v;
            if (PlayerData.TryGetInt(player, K_MONEY, out v)) money = v;
            if (PlayerData.TryGetInt(player, K_TIER, out v)) tier = Mathf.Clamp(v, 0, PickaxeMath.TIERS - 1);
            if (PlayerData.TryGetInt(player, K_PACK, out v)) packLevel = Mathf.Clamp(v, 1, BackpackMath.LEVELS);
            for (int o = 0; o < MineGen.BLOCK_TYPES; o++)
                if (PlayerData.TryGetInt(player, K_STORE + o, out v)) storage[o] = v;
            for (int a = 0; a < ArtifactMath.COUNT; a++)
            {
                if (PlayerData.TryGetInt(player, K_ART + a, out v)) artifacts[a] = v;
                if (PlayerData.TryGetInt(player, K_FRAG + a, out v)) fragments[a] = v;
            }
            for (int f = 0; f < RunRules.FACILITIES; f++)
                if (PlayerData.TryGetInt(player, K_FAC + f, out v)) facility[f] = Mathf.Clamp(v, 1, RunRules.FACILITY_MAX);
            if (PlayerData.TryGetInt(player, K_WEAPON, out v)) weaponTier = Mathf.Clamp(v, 0, WeaponMath.TIERS - 1);
            if (PlayerData.TryGetInt(player, K_PERMIT, out v)) permitRank = Mathf.Clamp(v, 0, RunRules.RANKS);
            if (PlayerData.TryGetInt(player, K_GAD, out v)) ownedGadgets = v;
            if (PlayerData.TryGetInt(player, K_UNL, out v)) unlockedGadgets = v;
            if (PlayerData.TryGetInt(player, K_MODS, out v)) ownedMods = v;
            if (PlayerData.TryGetInt(player, K_MODR, out v)) modR = v;
            if (PlayerData.TryGetInt(player, K_MODL, out v)) modL = v;
            loaded = true;
            ResizeBackpack();
        }

        // 書いた値を覚えておき、変わったキーだけ書く（PlayerData はサーバーへ同期されるため）
        int[] wrote; bool[] wroteSet;
        void W(int slot, string key, int v)
        {
            if (wrote == null) { wrote = new int[512]; wroteSet = new bool[512]; }
            if (wroteSet[slot] && wrote[slot] == v) return;
            wroteSet[slot] = true; wrote[slot] = v;
            PlayerData.SetInt(key, v);
        }

        /// <summary>番号つきのキー（文字は書くときだけ作る）。</summary>
        void WI(int slot, string prefix, int i, int v)
        {
            if (wrote == null) { wrote = new int[512]; wroteSet = new bool[512]; }
            if (wroteSet[slot] && wrote[slot] == v) return;
            wroteSet[slot] = true; wrote[slot] = v;
            PlayerData.SetInt(prefix + i, v);
        }

        void Save()
        {
            if (!loaded) return;   // 保存の読み込み前に書くと、前回までの記録を消してしまう
            W(0, K_MONEY, money); W(1, K_TIER, tier); W(2, K_PACK, packLevel);
            W(3, K_WEAPON, weaponTier); W(4, K_UNL, unlockedGadgets); W(5, K_GAD, ownedGadgets); W(6, K_MODS, ownedMods); W(7, K_MODR, modR); W(8, K_MODL, modL); W(9, K_PERMIT, permitRank);
            int k = 16;
            for (int o = 0; o < MineGen.BLOCK_TYPES; o++) { if (IsOre(o)) WI(k, K_STORE, o, storage[o]); k++; }
            for (int a = 0; a < ArtifactMath.COUNT; a++) { WI(k, K_ART, a, artifacts[a]); k++; WI(k, K_FRAG, a, fragments[a]); k++; }
            for (int f = 0; f < RunRules.FACILITIES; f++) { WI(k, K_FAC, f, facility[f]); k++; }
        }

        public void SaveNow() { Save(); }

        // ---- バックパック ----
        [System.NonSerialized] public bool oneModule;   // 縛り「モジュールが 1 個しか使えない」（右だけ働く）
        public bool HasModule(int m) { return m != BackpackMath.MOD_NONE && (modR == m || (!oneModule && BackpackMath.ModuleSlots(packLevel) >= 2 && modL == m)); }

        /// <summary>縛り「バックパックが 1 列少ない」：一番下の列の空きマスをふさぐ（on=false で戻す）。</summary>
        public void BlockLastRow(bool on)
        {
            Ensure();
            rowBlocked = on;
            if (on && gridH > 1)
            {
                // 一番下の列にある物は、上の列の空きへ動かす（前は空きマスだけをふさいだので、物を出すと列が使えた）
                for (int id = 0; id < MAX_ITEMS; id++)
                {
                    if (itemKind[id] < 0 || !InLastRow(id)) continue;
                    int k = itemKind[id], w = BackpackMath.ItemW(k), h = BackpackMath.ItemH(k);
                    BackpackMath.Remove(cells, id);
                    int hh = gridH - 1;
                    int spot = BackpackMath.FindSpot(cells, gridW, hh, w, h);
                    if (spot < 0) { hh = gridH; spot = BackpackMath.FindSpot(cells, gridW, hh, w, h); }   // 上に入らない：元の所（下の列）に戻す
                    if (spot < 0) continue;
                    bool rot = BackpackMath.SpotRotated(spot, gridW, hh);
                    int sx = BackpackMath.SpotX(spot, gridW, hh), sy = BackpackMath.SpotY(spot, gridW, hh);
                    BackpackMath.Place(cells, gridW, sx, sy, rot ? h : w, rot ? w : h, id);
                }
            }
            for (int x = 0; x < gridW; x++)
            {
                int i = (gridH - 1) * gridW + x;
                if (on && cells[i] == BackpackMath.EMPTY) cells[i] = -2;
                if (!on && cells[i] == -2) cells[i] = BackpackMath.EMPTY;
            }
        }

        [System.NonSerialized] public bool rowBlocked;

        bool InLastRow(int id)
        {
            for (int x = 0; x < gridW; x++) if (cells[(gridH - 1) * gridW + x] == id) return true;
            return false;
        }

        /// <summary>物を出したあと：縛りの間は、空いた一番下の列をまたふさぐ。</summary>
        void Reblock()
        {
            if (!rowBlocked || cells == null) return;
            for (int x = 0; x < gridW; x++) { int i = (gridH - 1) * gridW + x; if (cells[i] == BackpackMath.EMPTY) cells[i] = -2; }
        }

        void ResizeBackpack()
        {
            gridW = BackpackMath.GridW(packLevel); gridH = BackpackMath.GridH(packLevel, HasModule(BackpackMath.MOD_POUCH));
            cells = new int[gridW * gridH];
            BackpackMath.Clear(cells);
            for (int i = 0; i < MAX_ITEMS; i++) { itemKind[i] = -1; itemOre[i] = 0; itemCount[i] = 0; }
        }

        public int UsedCells() { Ensure(); return BackpackMath.UsedCells(cells); }
        public int TotalCells() { Ensure(); return gridW * gridH; }

        static bool IsOreKind(int k) { return k == BackpackMath.ITEM_ORE || k == BackpackMath.ITEM_BIG_CRYSTAL || k == BackpackMath.ITEM_STAR_IRON; }

        /// <summary>物を 1 つ入れる（重ねられる所があれば重ね、なければ空きのマスへ。回しても探す）。入れば true。</summary>
        bool Put(int kind, int ore)
        {
            int stack = BackpackMath.StackMax(kind, ore, HasModule(BackpackMath.MOD_COMPRESS));
            for (int i = 0; i < MAX_ITEMS; i++)
                if (itemKind[i] == kind && itemOre[i] == ore && itemCount[i] < stack) { itemCount[i]++; return true; }
            int id = -1;
            for (int i = 0; i < MAX_ITEMS; i++) if (itemKind[i] < 0) { id = i; break; }
            if (id < 0) return false;
            int w = BackpackMath.ItemW(kind), h = BackpackMath.ItemH(kind);
            int spot = BackpackMath.FindSpot(cells, gridW, gridH, w, h);
            if (spot < 0) return false;
            bool rot = BackpackMath.SpotRotated(spot, gridW, gridH);
            BackpackMath.Place(cells, gridW, BackpackMath.SpotX(spot, gridW, gridH), BackpackMath.SpotY(spot, gridW, gridH), rot ? h : w, rot ? w : h, id);
            itemKind[id] = kind; itemOre[id] = ore; itemCount[id] = 1;
            return true;
        }

        /// <summary>鉱石を 1 個入れる。入れば true。</summary>
        public bool AddOre(int ore) { Ensure(); return Put(BackpackMath.OreItemKind(ore), ore); }

        /// <summary>道具を 1 つ入れる。入れば true。</summary>
        public bool AddItem(int kind) { Ensure(); return Put(kind, 0); }

        // ---- ホットバー（バックパックの下の 3 マス ＝ HUD の道具のスロット）----
        [System.NonSerialized] public int[] hotbar = new int[] { -1, -1, -1 };   // 道具の種類（-1 = 空）
        [System.NonSerialized] public int hotSel;                               // 選んでいるマス

        /// <summary>なくなった道具はマスを空け、空いたマスにはまだ並んでいない道具を入れる（買ったらすぐ出る）。</summary>
        public void RefreshHotbar()
        {
            for (int i = 0; i < 3; i++) if (hotbar[i] >= 0 && CountItem(hotbar[i]) <= 0) hotbar[i] = -1;
            for (int k = BackpackMath.ITEM_MARKER; k < BackpackMath.TOOL_KINDS; k++)
            {
                if (hotbar[0] == k || hotbar[1] == k || hotbar[2] == k || CountItem(k) <= 0) continue;
                for (int i = 0; i < 3; i++) if (hotbar[i] < 0) { hotbar[i] = k; break; }
            }
            if (hotbar[hotSel] < 0) for (int i = 0; i < 3; i++) if (hotbar[i] >= 0) { hotSel = i; break; }
        }

        /// <summary>マス slot に道具 kind を置く（ほかのマスにあれば入れ替え）。道具でなければ false。</summary>
        public bool SetHotbar(int slot, int kind)
        {
            if (slot < 0 || slot > 2 || kind < BackpackMath.ITEM_MARKER || kind >= BackpackMath.TOOL_KINDS) return false;
            for (int i = 0; i < 3; i++) if (hotbar[i] == kind) hotbar[i] = hotbar[slot];
            hotbar[slot] = kind; hotSel = slot;
            return true;
        }

        /// <summary>道具の数（重ねた分も）。</summary>
        public int CountItem(int kind)
        {
            Ensure();
            int n = 0;
            for (int i = 0; i < MAX_ITEMS; i++) if (itemKind[i] == kind) n += itemCount[i];
            return n;
        }

        /// <summary>道具を 1 つ使う（減らす。無くなればマスを空ける）。使えたら true。</summary>
        /// <summary>倉庫：バックパックの物 id（鉱石）を丸ごと倉庫へ。鉱石でなければ false。</summary>
        public bool StoreItem(int id)
        {
            Ensure();
            if (id < 0 || id >= MAX_ITEMS || itemKind[id] < 0 || !IsOreKind(itemKind[id])) return false;
            storage[itemOre[id]] += itemCount[id];
            BackpackMath.Remove(cells, id);
            itemKind[id] = -1; itemOre[id] = 0; itemCount[id] = 0;
            Reblock();
            Save();
            return true;
        }

        /// <summary>倉庫：鉱石を 1 かたまり（重ねられる数まで）バックパックへ。出した数を返す。</summary>
        public int Withdraw(int ore)
        {
            Ensure();
            int kind = BackpackMath.OreItemKind(ore);
            int n = Mathf.Min(storage[ore], BackpackMath.StackMax(kind, ore, HasModule(BackpackMath.MOD_COMPRESS)));
            if (n <= 0) return 0;
            int left = PutBack(kind, ore, n);
            storage[ore] -= n - left;
            if (n - left > 0) Save();
            return n - left;
        }

        /// <summary>鉱石を 1 個取り出す（祭壇に捧げる）。</summary>
        public bool TakeOre(int ore)
        {
            Ensure();
            for (int i = 0; i < MAX_ITEMS; i++)
            {
                if (itemKind[i] < 0 || !IsOreKind(itemKind[i]) || itemOre[i] != ore) continue;
                itemCount[i]--;
                if (itemCount[i] <= 0) { BackpackMath.Remove(cells, i); itemKind[i] = -1; itemOre[i] = 0; itemCount[i] = 0; Reblock(); }
                return true;
            }
            return false;
        }

        /// <summary>金床で研いだツルハシ：この時刻まで速く掘れる（PropMath.SHARP_MUL）。</summary>
        [System.NonSerialized] public float sharpUntil;

        public bool TakeItem(int kind)
        {
            Ensure();
            for (int i = 0; i < MAX_ITEMS; i++)
            {
                if (itemKind[i] != kind) continue;
                itemCount[i]--;
                if (itemCount[i] <= 0) { BackpackMath.Remove(cells, i); itemKind[i] = -1; itemOre[i] = 0; itemCount[i] = 0; Reblock(); }
                return true;
            }
            return false;
        }

        /// <summary>バックパックの鉱石の数（種類ごと）を counts に足す。</summary>
        public void CountOres(int[] counts)
        {
            for (int i = 0; i < MAX_ITEMS; i++) if (itemKind[i] >= 0 && IsOreKind(itemKind[i])) counts[itemOre[i]] += itemCount[i];
        }

        /// <summary>鉱石だけを取り出す（売る・預ける）。道具は残す。</summary>
        void RemoveOres() { RemoveOres(false); }

        /// <summary>帰還の最後の選択：鉱石を全部捨てる（高活性鉱石は残す）。</summary>
        public void DiscardOres() { RemoveOres(true); }

        /// <summary>鉱石を全部出す。keepHot：高活性鉱石は残す（売れない・ノルマに数えない。倉庫へだけ）。</summary>
        void RemoveOres(bool keepHot)
        {
            for (int i = 0; i < MAX_ITEMS; i++)
                if (itemKind[i] >= 0 && IsOreKind(itemKind[i]) && !(keepHot && itemOre[i] == MineGen.HOT_ORE)) { BackpackMath.Remove(cells, i); itemKind[i] = -1; itemOre[i] = 0; itemCount[i] = 0; }
            Reblock();
        }

        // ---- バックパックを開いたとき（BackpackView）----
        public int ItemKindOf(int id) { return id >= 0 && id < MAX_ITEMS ? itemKind[id] : -1; }
        public int ItemOreOf(int id) { return id >= 0 && id < MAX_ITEMS ? itemOre[id] : 0; }
        public int ItemCountOf(int id) { return id >= 0 && id < MAX_ITEMS ? itemCount[id] : 0; }
        public int MaxItems() { return MAX_ITEMS; }

        /// <summary>物 id が入っているマスの四角（out4 = x, y, 幅, 高さ）。無ければ false。</summary>
        public bool ItemRect(int id, int[] out4)
        {
            int x0 = 999, y0 = 999, x1 = -1, y1 = -1;
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] != id) continue;
                int x = i % gridW, y = i / gridW;
                if (x < x0) x0 = x; if (y < y0) y0 = y; if (x > x1) x1 = x; if (y > y1) y1 = y;
            }
            if (x1 < 0) return false;
            out4[0] = x0; out4[1] = y0; out4[2] = x1 - x0 + 1; out4[3] = y1 - y0 + 1;
            return true;
        }

        /// <summary>物 id を (x, y) へ動かせるか（w×h。自分のいたマスは空きとみなす）。</summary>
        public bool CanMoveTo(int id, int x, int y, int w, int h)
        {
            if (x < 0 || y < 0 || x + w > gridW || y + h > gridH) return false;
            for (int yy = y; yy < y + h; yy++)
                for (int xx = x; xx < x + w; xx++)
                {
                    int c = cells[yy * gridW + xx];
                    if (c != BackpackMath.EMPTY && c != id) return false;
                }
            return true;
        }

        /// <summary>物 id を (x, y) へ動かす。rotated なら幅と高さを入れ替える。動かせたら true。</summary>
        public bool MoveItem(int id, int x, int y, bool rotated)
        {
            int k = ItemKindOf(id);
            if (k < 0) return false;
            int w = BackpackMath.ItemW(k), h = BackpackMath.ItemH(k);
            if (rotated) { int t = w; w = h; h = t; }
            if (!CanMoveTo(id, x, y, w, h)) return false;
            BackpackMath.Remove(cells, id);
            BackpackMath.Place(cells, gridW, x, y, w, h, id);
            Reblock();
            return true;
        }

        /// <summary>物 id を取り出す（捨てる）。out3 = 種類, 鉱石, 数。</summary>
        public bool TakeOut(int id, int[] out3)
        {
            int k = ItemKindOf(id);
            if (k < 0) return false;
            out3[0] = k; out3[1] = itemOre[id]; out3[2] = itemCount[id];
            BackpackMath.Remove(cells, id);
            itemKind[id] = -1; itemOre[id] = 0; itemCount[id] = 0;
            Reblock();
            return true;
        }

        /// <summary>落ちていた物を戻す（種類・鉱石・数）。全部入れば true（入らなかった分は残り数を返す）。</summary>
        public int PutBack(int kind, int ore, int count)
        {
            int left = count;
            while (left > 0 && Put(kind, ore)) left--;
            return left;
        }

        /// <summary>マス目の中身の説明（HUD 用。種類ごとの数）。</summary>
        public string ToolsText()
        {
            string s = "";
            for (int k = BackpackMath.ITEM_MARKER; k < BackpackMath.ITEM_KINDS; k++)
            {
                int n = CountItem(k);
                if (n > 0) s += (s.Length > 0 ? "  " : "") + GadgetMath.ItemName(k) + "×" + n;
            }
            return s;
        }

        // ---- 潜り（ラン）の始まりと終わり ----
        public void BeginRun()
        {
            Ensure();
            for (int a = 0; a < ArtifactMath.COUNT; a++) runFound[a] = 0;
            runDeepest = 0; runVisited = 0; runChestIn = 0;
        }

        public void FoundArtifact(int a) { if (a >= 0 && a < ArtifactMath.COUNT) runFound[a]++; }

        /// <summary>鉱山で見つけたお金（宝箱・祭壇など）。生きて帰った時に払う（倒れたら失う）。</summary>
        public void AddMoney(int g) { if (g > 0) foundMoney += g; }
        [System.NonSerialized] public int foundMoney;
        public int TakeFoundMoney() { int g = foundMoney; foundMoney = 0; return g; }

        /// <summary>
        /// 潜りの終わり：生還なら見つけた遺物を持ち帰り、行った層までの遺物のかけらをもらう（死んだら両方 0）。
        /// eventsMask はその回のイベント（ビット）。条件つきの遺物はそのイベントがあった回だけ。知らせの文を返す。
        /// </summary>
        public string EndRun(bool survived, int rank, int eventsMask)
        {
            Ensure();
            string msg = "";
            for (int a = 0; a < ArtifactMath.COUNT; a++)
            {
                if (survived && runFound[a] > 0) { artifacts[a] += runFound[a]; msg += "\n遺物：" + ArtifactMath.Name(a) + "！"; }
                int ev = ArtifactMath.NeedsEvent(a);
                int need = ArtifactMath.NeedsStructure(a);
                if (need != -1 && (runVisited & (1 << need)) == 0) continue;            // 生成物の遺物のかけらは、そこへ行った回だけ
                if (ev != -1 && (eventsMask & (1 << ev)) == 0) continue;
                int f = ArtifactMath.FragmentsPerRun(a, runDeepest, rank, survived);
                fragments[a] += f;
                runFound[a] = 0;
            }
            for (int a = 0; a < ArtifactMath.COUNT; a++) runFound[a] = 0;
            Save();
            return msg;
        }

        /// <summary>工房：かけらが 10 個たまった遺物を組み直す。組み直した数を返す。</summary>
        [System.NonSerialized] public int lastCrafted = -1;
        public int CraftArtifacts()
        {
            int n = 0;
            for (int a = 0; a < ArtifactMath.COUNT; a++)
            {
                int c = ArtifactMath.Craftable(fragments[a]);
                if (c > 0) { artifacts[a] += c; fragments[a] -= c * ArtifactMath.FRAGMENTS_PER_ARTIFACT; n += c; lastCrafted = a; }
            }
            if (n > 0) Save();
            return n;
        }

        /// <summary>遺物 a を count 個、b を bCount 個持っているか（無い物は「要らない」）。</summary>
        bool HasArt(int a, int aCount, int b, int bCount) { return ArtifactMath.Has(artifacts, a, aCount, b, bCount); }

        void UseArt(int a, int aCount, int b, int bCount)
        {
            if (a != ArtifactMath.NONE) artifacts[a] -= aCount;
            if (b != ArtifactMath.NONE) artifacts[b] -= bCount;
        }

        string NeedArtText(int a, int aCount, int b, int bCount)
        {
            string s = "";
            if (a != ArtifactMath.NONE) s += ArtifactMath.Name(a) + " ×" + aCount + "（" + artifacts[a] + "）";
            if (b != ArtifactMath.NONE) s += (s.Length > 0 ? "・" : "") + ArtifactMath.Name(b) + " ×" + bCount + "（" + artifacts[b] + "）";
            return s + " が要ります";
        }

        public void ClearBackpack()
        {
            BackpackMath.Clear(cells);
            for (int i = 0; i < MAX_ITEMS; i++) { itemKind[i] = -1; itemOre[i] = 0; itemCount[i] = 0; }
        }

        /// <summary>
        /// 死んだとき：バックパックの中身を失う。保険の小箱を付けていれば、一番高い 1 マス分（鉱石）だけ残す。
        /// ガジェットは失っても「持っている」ことは変わらない（拠点の棚でまた入れられる）。
        /// </summary>
        public void LoseBackpack()
        {
            Ensure();
            int keep = -1;
            if (HasModule(BackpackMath.MOD_INSURANCE))
            {
                int day = Today(), best = 0;
                for (int i = 0; i < MAX_ITEMS; i++)
                {
                    if (itemKind[i] != BackpackMath.ITEM_ORE) continue;
                    int v = MarketMath.Price(itemOre[i], day) * itemCount[i];
                    if (v > best) { best = v; keep = i; }
                }
            }
            int ko = keep >= 0 ? itemOre[keep] : 0, kc = keep >= 0 ? itemCount[keep] : 0;
            // 倉庫の施設：レベルの数だけ、高い鉱石の山を倉庫へ回収する（保険の 1 山とは別）
            int lv = FacilityLevel(RunRules.F_STORAGE);
            if (lv > 0)
            {
                int day2 = Today();
                for (int n = 0; n < lv; n++)
                {
                    int bi = -1, bv = 0;
                    for (int i = 0; i < MAX_ITEMS; i++)
                    {
                        if (i == keep || itemKind[i] != BackpackMath.ITEM_ORE || itemCount[i] <= 0) continue;
                        int v = MarketMath.Price(itemOre[i], day2) * itemCount[i];
                        if (v > bv) { bv = v; bi = i; }
                    }
                    if (bi < 0) break;
                    storage[itemOre[bi]] += itemCount[bi]; itemCount[bi] = 0;
                }
            }
            ClearBackpack();
            for (int k = 0; k < kc; k++) AddOre(ko);
        }

        /// <summary>重さで走る速さを変える（満杯で −20%）。</summary>
        public void ApplySpeed(float baseWalk, float baseRun)
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null) return;
            float f = BackpackMath.SpeedFactor(UsedCells(), TotalCells(), HasModule(BackpackMath.MOD_LIGHT_FRAME));
            lp.SetWalkSpeed(baseWalk * f); lp.SetRunSpeed(baseRun * f);
        }

        // ---- 拠点の窓口 ----
        public static int Today()
        {
            // サーバーの時刻（自分の PC の時計をずらしても相場の日は変わらない）
            System.TimeSpan t = Networking.GetNetworkDateTime() - new System.DateTime(1970, 1, 1, 0, 0, 0, System.DateTimeKind.Utc);
            return MarketMath.DayIndexFromUnix((long)t.TotalSeconds);
        }

        /// <summary>買い取り所：バックパックの鉱石を全部、今日の相場で売る。売上を返す。</summary>
        public int SellAll()
        {
            int day = Today(), sum = 0;
            for (int i = 0; i < MAX_ITEMS; i++)
                if (itemKind[i] >= 0 && IsOreKind(itemKind[i])) sum += MarketMath.Price(itemOre[i], day) * itemCount[i];
            money += sum;
            RemoveOres(true);
            Save();
            return sum;
        }

        /// <summary>直前の DeliverAll で積んだ鉱石の、今日の相場での値段の合計（ノルマを達成したら払う）。</summary>
        [System.NonSerialized] public int lastDeliverPrice;

        /// <summary>帰りのトロッコに鉱石を全部積む（ノルマ）。基本の値段の合計を返す（ノルマに数える値）。</summary>
        public int DeliverAll()
        {
            int day = Today(), units = 0, price = 0;
            for (int i = 0; i < MAX_ITEMS; i++)
                if (itemKind[i] >= 0 && IsOreKind(itemKind[i]))
                {
                    units += MarketMath.BasePrice(itemOre[i]) * itemCount[i];
                    price += MarketMath.Price(itemOre[i], day) * itemCount[i];
                }
            lastDeliverPrice = price;
            if (units > 0) { RemoveOres(true); Save(); }
            return units;
        }

        /// <summary>ノルマを達成したときの払い（積んだ分）。</summary>
        public void Pay(int g) { if (g <= 0) return; money += g; Save(); }

        /// <summary>倉庫：バックパックの鉱石を全部預ける（強化の材料になる）。預けた数を返す。</summary>
        public int DepositAll()
        {
            int n = 0;
            for (int i = 0; i < MAX_ITEMS; i++)
                if (itemKind[i] >= 0 && IsOreKind(itemKind[i])) { storage[itemOre[i]] += itemCount[i]; n += itemCount[i]; }
            RemoveOres();
            Save();
            return n;
        }

        /// <summary>鍛冶屋：次のツルハシに上げる（お金 ＋ 倉庫の鉱石。遺物の要る段階は、遺物を集められるようになるまで止める）。</summary>
        /// <summary>レーザーの燃料：高活性鉱石を 1 個使う（バックパック → 倉庫の順）。</summary>
        /// <summary>レーザーの燃料があるか（充填・バックパック・倉庫）。</summary>
        public bool HasHotOre()
        {
            Ensure();
            if (laserCharge > 0 || storage[MineGen.HOT_ORE] > 0) return true;
            for (int i = 0; i < MAX_ITEMS; i++) if (itemKind[i] >= 0 && IsOreKind(itemKind[i]) && itemOre[i] == MineGen.HOT_ORE && itemCount[i] > 0) return true;
            return false;
        }

        public bool UseHotOre()
        {
            if (TakeOre(MineGen.HOT_ORE)) { laserCharge += PickaxeMath.LASER_BLOCKS_PER_ORE; return true; }
            if (storage[MineGen.HOT_ORE] > 0) { storage[MineGen.HOT_ORE]--; laserCharge += PickaxeMath.LASER_BLOCKS_PER_ORE; Save(); return true; }
            return false;
        }

        public string TryUpgradePickaxe(int shopLevel)
        {
            int t = tier + 1;
            if (t >= PickaxeMath.TIERS) return "もう一番上のツルハシです";
            if (t > PickaxeMath.MaxTierForShop(shopLevel)) return "道具屋のレベルが足りません";
            int aa = ArtifactMath.PickaxeReqA(t), ac = ArtifactMath.PickaxeReqACount(t), ab = ArtifactMath.PickaxeReqB(t), bc = ArtifactMath.PickaxeReqBCount(t);
            if (!HasArt(aa, ac, ab, bc)) return NeedArtText(aa, ac, ab, bc);
            int m = PickaxeMath.UpgradeMoney(t), ore = PickaxeMath.UpgradeOre(t), oc = PickaxeMath.UpgradeOreCount(t);
            if (money < m) return "お金が足りません（" + m + "）";
            if (storage[ore] < oc) return "倉庫の " + OreName(ore) + " が足りません（" + storage[ore] + " / " + oc + "）";
            int hot = PickaxeMath.UpgradeHot(t);
            if (storage[MineGen.HOT_ORE] < hot) return "倉庫の 高活性鉱石 が足りません（" + storage[MineGen.HOT_ORE] + " / " + hot + "）";
            storage[MineGen.HOT_ORE] -= hot;
            money -= m; storage[ore] -= oc; tier = t; UseArt(aa, ac, ab, bc);
            Save();
            return "ツルハシを強化しました：" + PickaxeName(t);
        }

        /// <summary>鍛冶屋：次の剣に上げる（お金 ＋ 倉庫の鉱石）。</summary>
        public string TryUpgradeWeapon(int shopLevel)
        {
            int t = weaponTier + 1;
            if (t >= WeaponMath.TIERS) return "もう一番上の剣です";
            if (t > WeaponMath.MaxTierForShop(shopLevel)) return "道具屋のレベルが足りません（次の剣は道具屋 Lv" + (t - 1) + "）";
            int m = WeaponMath.UpgradeMoney(t), ore = WeaponMath.UpgradeOre(t), oc = WeaponMath.UpgradeOreCount(t);
            if (money < m) return WeaponMath.Name(t) + "：" + m + " G（お金が足りません）";
            if (ore != 0 && storage[ore] < oc) return WeaponMath.Name(t) + "：倉庫の " + OreName(ore) + " が足りません（" + storage[ore] + " / " + oc + "）";
            money -= m; if (ore != 0) storage[ore] -= oc; weaponTier = t;
            Save();
            return "剣を強化しました：" + WeaponMath.Name(t) + "（ダメージ " + WeaponMath.Damage(t) + "）";
        }

        /// <summary>工房：バックパックを次の段階へ（中身を空にしてから）。</summary>
        public string TryUpgradeBackpack()
        {
            int b = packLevel + 1;
            if (b > BackpackMath.LEVELS) return "もう一番大きいバックパックです";
            if (UsedCells() > 0) return "先にバックパックを空にしてください（道具は棚へ戻す）";
            int ba = ArtifactMath.BackpackReq(b), bn = ba == ArtifactMath.NONE ? 0 : 1;
            if (!HasArt(ba, bn, ArtifactMath.NONE, 0)) return NeedArtText(ba, bn, ArtifactMath.NONE, 0);
            int m = BackpackMath.UpgradeMoney(b), ore = BackpackMath.UpgradeOre(b), oc = BackpackMath.UpgradeOreCount(b);
            if (money < m) return "お金が足りません（" + m + "）";
            if (storage[ore] < oc) return "倉庫の " + OreName(ore) + " が足りません（" + storage[ore] + " / " + oc + "）";
            money -= m; storage[ore] -= oc; packLevel = b; UseArt(ba, bn, ArtifactMath.NONE, 0);
            ResizeBackpack();
            Save();
            return "バックパックが広くなりました：" + gridW + "×" + gridH;
        }

        // ---- 施設と拠点レベル ----
        public int FacilityLevel(int f) { Ensure(); return facility[f]; }
        public int BaseLevel() { Ensure(); return RunRules.BaseLevel(facility); }
        /// <summary>自分が隊長のときに選べる一番上のランク（拠点レベル ＋ 許可証の遺物）。</summary>
        /// <summary>行けるランク。一度そろえた許可証は記録として残る（強化で遺物を使っても下がらない）。</summary>
        public int MaxRank()
        {
            Ensure();
            int r = RunRules.MaxRankWithArtifacts(BaseLevel(), artifacts);
            if (r > permitRank && loaded) { permitRank = r; Save(); }
            return r > permitRank ? r : permitRank;
        }
        int permitRank;

        public static string FacilityName(int f)
        {
            switch (f)
            {
                case RunRules.F_SHOP: return "道具屋"; case RunRules.F_STORAGE: return "倉庫"; case RunRules.F_WORKSHOP: return "工房";
                case RunRules.F_ELEVATOR: return "坑道のトロッコ"; case RunRules.F_INFIRMARY: return "救護所";
            }
            return "見張り台";
        }

        /// <summary>施設を 1 つ上げる（お金 ＋ 倉庫の鉱石）。</summary>
        public string TryUpgradeFacility(int f)
        {
            Ensure();
            int lv = facility[f];
            if (lv >= RunRules.FACILITY_MAX) return FacilityName(f) + "はもう最大です";
            int m = RunRules.FacilityMoney(lv), ore = RunRules.FacilityOre(lv), oc = RunRules.FacilityOreCount(lv);
            if (money < m) return FacilityName(f) + " Lv" + (lv + 1) + "：" + m + " G（お金が足りません）";
            if (storage[ore] < oc) return FacilityName(f) + " Lv" + (lv + 1) + "：倉庫の " + OreName(ore) + " が足りません（" + storage[ore] + " / " + oc + "）";
            int before = MaxRank();
            money -= m; storage[ore] -= oc; facility[f] = lv + 1;
            Save();
            string msg = FacilityName(f) + "が Lv" + (lv + 1) + " になった！（拠点レベル " + BaseLevel() + "）";
            if (MaxRank() > before) msg += "\n<color=#ffd24a>★" + MaxRank() + " の出動が選べるようになった！</color>";
            return msg;
        }

        // ---- 道具棚・モジュール ----
        /// <summary>道具棚：その道具をバックパックに入れる（ガジェットは持っていなければ買う、消耗品は 1 マス分買う）。知らせの文を返す。</summary>
        /// <summary>解放した道具（ビット）。部品か条件で解放する（GadgetMath.PartNeed・NeedsDrill）。</summary>
        [System.NonSerialized] public int unlockedGadgets;

        public bool Unlocked(int k)
        {
            if (GadgetMath.FreeFromStart(k)) return true;
            if (GadgetMath.NeedsDrill(k)) return PickaxeMath.IsDrill(tier);
            return (unlockedGadgets & (1 << k)) != 0;
        }

        /// <summary>バックパックの部品の数（種類ごと、ITEM_KINDS の長さ）。</summary>
        public void CountParts(int[] have)
        {
            for (int p = 0; p < have.Length; p++) have[p] = BackpackMath.IsPart(p) ? CountItem(p) : 0;
        }

        /// <summary>道具棚：バックパックの部品で道具を解放する。</summary>
        public string TryUnlock(int k)
        {
            Ensure();
            if (Unlocked(k)) return GadgetMath.ItemName(k) + "はもう使える";
            if (GadgetMath.NeedsDrill(k)) return GadgetMath.ItemName(k) + "：ドリル（ツルハシの段階 9〜）を持つと使える";
            for (int p = BackpackMath.ITEM_PART_WOOD; p <= BackpackMath.ITEM_PART_RELIC; p++)
                if (CountItem(p) < GadgetMath.PartNeed(k, p))
                {
                    int[] have = new int[BackpackMath.ITEM_KINDS]; CountParts(have);
                    return GadgetMath.ItemName(k) + "の部品が足りない：" + GadgetMath.NeedText(k, have) + "（鉱山に落ちている）";
                }
            for (int p = BackpackMath.ITEM_PART_WOOD; p <= BackpackMath.ITEM_PART_RELIC; p++)
                for (int n = GadgetMath.PartNeed(k, p); n > 0; n--) TakeItem(p);
            unlockedGadgets |= 1 << k;
            Save();
            return GadgetMath.ItemName(k) + "を解放した！ これから棚で買える";
        }

        public string ShelfTake(int kind, int workshopLevel)
        {
            Ensure();
            if (!Unlocked(kind)) return TryUnlock(kind);
            string name = GadgetMath.ItemName(kind);
            if (GadgetMath.IsGadget(kind))
            {
                if (CountItem(kind) > 0) return name + "はもうバックパックに入っています";
                bool owned = (ownedGadgets & (1 << kind)) != 0;
                if (!owned)
                {
                    int price = GadgetMath.Price(kind);
                    if (money < price) return name + "：" + price + " G（お金が足りません）";
                    if (!AddItem(kind)) return "バックパックに入りません（" + BackpackMath.ItemW(kind) + "×" + BackpackMath.ItemH(kind) + " マス要る）";
                    money -= price; ownedGadgets |= 1 << kind; Save();
                    return name + "を買って入れた（-" + price + " G、ずっと使える）";
                }
                if (!AddItem(kind)) return "バックパックに入りません（" + BackpackMath.ItemW(kind) + "×" + BackpackMath.ItemH(kind) + " マス要る）";
                return name + "を入れた";
            }
            int stack = BackpackMath.StackMax(kind, 0, false), cost = GadgetMath.Price(kind);
            if (money < cost) return name + "：" + cost + " G（お金が足りません）";
            int put = 0;
            for (int k = 0; k < stack; k++) if (AddItem(kind)) put++; else break;
            if (put == 0) return "バックパックに入りません";
            money -= cost; Save();
            return name + " ×" + put + " を買って入れた（-" + cost + " G）";
        }

        /// <summary>道具棚に戻す（ガジェットはマスを空ける。消耗品は戻すとお金は戻らない）。</summary>
        public string ShelfReturn(int kind)
        {
            int n = 0;
            while (TakeItem(kind)) n++;
            return n > 0 ? GadgetMath.ItemName(kind) + "を棚に戻した" : "";
        }

        /// <summary>モジュールを買う（工房）。</summary>
        public string BuyModule(int m, int workshopLevel)
        {
            if ((ownedMods & (1 << m)) != 0) return GadgetMath.ModuleName(m) + "は持っています";
            if (workshopLevel < GadgetMath.ModuleWorkshopLevel(m)) return "工房のレベル " + GadgetMath.ModuleWorkshopLevel(m) + " で買える";
            int price = GadgetMath.ModulePrice(m);
            if (money < price) return GadgetMath.ModuleName(m) + "：" + price + " G（お金が足りません）";
            money -= price; ownedMods |= 1 << m; Save();
            return GadgetMath.ModuleName(m) + "を買った。バックパックの横の差し込み口に押し当てて付けよう";
        }

        /// <summary>差し込み口（0 右・1 左）にモジュールを付ける。ポーチの付け外しはバックパックが空のときだけ（マス目が変わるため）。</summary>
        public string Equip(int slot, int m)
        {
            Ensure();
            if (slot >= BackpackMath.ModuleSlots(packLevel)) return slot == 0 ? "差し込み口はバックパック 2 段階目で開く" : "左の差し込み口はバックパック 4 段階目で開く";
            if (m != BackpackMath.MOD_NONE && (ownedMods & (1 << m)) == 0) return "まだ持っていないモジュール";
            int old = slot == 0 ? modR : modL;
            bool hadPouch = modR == BackpackMath.MOD_POUCH || modL == BackpackMath.MOD_POUCH;
            int nr = modR, nl = modL;
            if (m != BackpackMath.MOD_NONE && (slot == 0 ? nl : nr) == m) { if (slot == 0) nl = 0; else nr = 0; }
            if (slot == 0) nr = m; else nl = m;
            bool pouchChange = hadPouch != (nr == BackpackMath.MOD_POUCH || nl == BackpackMath.MOD_POUCH);   // 左右の付け替えだけなら大きさは変わらない
            if (pouchChange && UsedCells() > 0) return "外付けポーチの付け外しは、バックパックを空にしてから";
            if (m != BackpackMath.MOD_NONE && (slot == 0 ? modL : modR) == m) { if (slot == 0) modL = 0; else modR = 0; }   // 反対側から付け替え
            if (slot == 0) modR = m; else modL = m;
            if (pouchChange) ResizeBackpack();
            Save();
            return m == BackpackMath.MOD_NONE ? "モジュールを外した" : GadgetMath.ModuleName(m) + "を付けた";
        }

        public static string OreName(int ore)
        {
            switch (ore)
            {
                case MineGen.COAL: return "石炭"; case MineGen.COPPER: return "銅"; case MineGen.IRON: return "鉄"; case MineGen.SILVER: return "銀";
                case MineGen.TEAL: return "青緑の結晶"; case MineGen.GOLD: return "金"; case MineGen.RED: return "赤い結晶"; case MineGen.DIAMOND: return "ダイヤ";
                case MineGen.RAINBOW: return "虹色の宝石"; case MineGen.STAR: return "星の鉄"; case MineGen.HOT_ORE: return "高活性鉱石";
            }
            return "";
        }

        public static string PickaxeName(int t)
        {
            switch (t)
            {
                case 0: return "木のツルハシ"; case 1: return "銅のツルハシ"; case 2: return "鉄のツルハシ"; case 3: return "金のツルハシ";
                case 4: return "ダイヤのツルハシ"; case 5: return "強化銅のツルハシ"; case 6: return "強化鉄のツルハシ"; case 7: return "強化金のツルハシ";
                case 8: return "強化ダイヤのツルハシ"; case 9: return "鉄のドリル"; case 10: return "金のドリル"; case 11: return "ダイヤのドリル"; case 12: return "採掘レーザー";
            }
            return "";
        }

        public static bool IsOre(int b) { return MineGen.IsOreBlock(b) || b == MineGen.HOT_ORE; }
    }
}
