namespace BlockWorld
{
    /// <summary>
    /// マス目のバックパック（設計書「5. バックパックと持ち物」）。Static only (UdonSharp-safe)。
    ///
    /// マス目は int[W*H]：各マスに入っている物の番号（-1 = 空き）。物は ITEM_* の種類と、置いた位置・向き・数を呼ぶ側が持つ。
    /// 物は回して置ける（w×h ↔ h×w）。重ねられる物（目印の石 5 個・松明 4 本、圧縮袋のある軽い鉱石 2 個）は 1 マスに複数。
    /// </summary>
    public class BackpackMath : UdonSharp.UdonSharpBehaviour
    {
        public const int EMPTY = -1;
        public const int LEVELS = 6;
        public const float MAX_SLOWDOWN = 0.2f;   // 満杯で走る速さ −20%

        // ---- 持ち物の種類 ----
        public const int ITEM_ORE = 0;           // 鉱石（どの鉱石かは別に持つ）
        public const int ITEM_BIG_CRYSTAL = 1;   // 大きな結晶・虹色の宝石（2×1）
        public const int ITEM_STAR_IRON = 2;     // 星の鉄（2×2）
        public const int ITEM_MARKER = 3;        // 目印の石（5 個で 1 マス）
        public const int ITEM_HOOK = 4;          // フック 2×1
        public const int ITEM_JUMPPAD = 5;       // ジャンプパッド 2×2
        public const int ITEM_ZIPLINE = 6;       // ジップライン 3×3
        public const int ITEM_LADDER = 7;        // はしご 1×3
        public const int ITEM_TORCH = 8;         // 松明（4 本で 1 マス）
        public const int ITEM_SUPPORT = 9;       // 支え木 1×3
        public const int ITEM_BOMB = 10;         // 爆薬
        public const int ITEM_FUEL = 11;         // ドリルの燃料 1×2
        public const int ITEM_FOOD = 12;         // 弁当
        public const int ITEM_SMOKE = 13;        // 煙玉
        public const int ITEM_WHISTLE = 14;      // 帰還の笛
        public const int TOOL_KINDS = 15;       // ここまでが道具（目印〜笛）。選ぶ・棚に並べるのはこの手前まで
        // 部品（鉱山に落ちている。道具棚で道具を解放するのに使う。1×1、3 個まで重なる）
        public const int ITEM_PART_WOOD = 15;    // 木の部材
        public const int ITEM_PART_POWDER = 16;  // 火薬
        public const int ITEM_PART_SPRING = 17;  // バネ
        public const int ITEM_PART_ROPE = 18;    // ロープ
        public const int ITEM_PART_RELIC = 19;   // 古い笛（深い所の遺跡）
        public const int ITEM_KINDS = 20;
        public static bool IsPart(int k) { return k >= ITEM_PART_WOOD && k <= ITEM_PART_RELIC; }

        // ---- モジュール ----
        public const int MOD_NONE = 0, MOD_COMPRESS = 1, MOD_POUCH = 2, MOD_MAGNET = 3, MOD_DETECTOR = 4, MOD_SILENCER = 5,
                         MOD_LIGHT_FRAME = 6, MOD_INSURANCE = 7, MOD_BATTERY = 8, MOD_COOLANT = 9;

        public static int ItemW(int kind)
        {
            switch (kind)
            {
                case ITEM_BIG_CRYSTAL: case ITEM_STAR_IRON: case ITEM_HOOK: case ITEM_JUMPPAD: return 2;
                case ITEM_ZIPLINE: return 3;
            }
            return 1;
        }

        public static int ItemH(int kind)
        {
            switch (kind)
            {
                case ITEM_STAR_IRON: case ITEM_JUMPPAD: case ITEM_FUEL: return 2;
                case ITEM_ZIPLINE: case ITEM_LADDER: case ITEM_SUPPORT: return 3;
            }
            return 1;
        }

        /// <summary>1 マスに重ねられる数。compress：圧縮袋（石炭・銅・鉄は 2 個）。ore：鉱石のブロック番号。</summary>
        public static int StackMax(int kind, int ore, bool compress)
        {
            if (kind == ITEM_MARKER) return 5;
            if (kind == ITEM_TORCH) return 4;
            if (IsPart(kind)) return 3;
            if (kind == ITEM_ORE && (ore == MineGen.COAL || ore == MineGen.COPPER)) return compress ? 4 : 2;   // 安い鉱石は重なる（序盤が軽く）
            if (kind == ITEM_ORE && compress && ore == MineGen.IRON) return 2;
            return 1;
        }

        /// <summary>鉱石の大きさの種類（虹色の宝石と赤い結晶は 2×1 の大きな結晶）。</summary>
        public static int OreItemKind(int ore)
        {
            if (ore == MineGen.STAR) return ITEM_STAR_IRON;
            if (ore == MineGen.RAINBOW || ore == MineGen.RED) return ITEM_BIG_CRYSTAL;
            return ITEM_ORE;
        }

        // ---- バックパックの段階（見た目は同じ、中のマス目だけ広がる）----
        public static int GridW(int level)
        {
            switch (level) { case 1: return 4; case 2: return 5; case 3: return 6; case 4: return 6; case 5: return 7; case 6: return 8; }
            return 4;
        }

        public static int GridH(int level, bool pouch)
        {
            int h;
            switch (level) { case 1: h = 4; break; case 2: h = 4; break; case 3: h = 4; break; case 4: h = 5; break; case 5: h = 6; break; case 6: h = 7; break; default: h = 3; break; }
            return pouch ? h + 1 : h;   // 外付けポーチ：1 列増える
        }

        /// <summary>差し込み口の数（右は段階 2、左は段階 4 で開く）。</summary>
        public static int ModuleSlots(int level) { return level >= 4 ? 2 : level >= 2 ? 1 : 0; }

        public static int UpgradeMoney(int level)
        {
            switch (level) { case 2: return 300; case 3: return 1200; case 4: return 4000; case 5: return 12000; case 6: return 30000; }
            return 0;
        }

        public static int UpgradeOre(int level)
        {
            switch (level) { case 2: return MineGen.COPPER; case 3: return MineGen.IRON; case 4: return MineGen.SILVER; case 5: return MineGen.GOLD; case 6: return MineGen.DIAMOND; }
            return 0;
        }

        public static int UpgradeOreCount(int level)
        {
            switch (level) { case 2: return 15; case 3: return 15; case 4: return 20; case 5: return 15; case 6: return 10; }
            return 0;
        }

        // ---- マス目の操作 ----
        public static void Clear(int[] cells)
        {
            for (int i = 0; i < cells.Length; i++) cells[i] = EMPTY;
        }

        /// <summary>(x, y) に w×h を置けるか（はみ出さず、全部空き）。</summary>
        public static bool CanPlace(int[] cells, int W, int H, int x, int y, int w, int h)
        {
            if (x < 0 || y < 0 || x + w > W || y + h > H) return false;
            for (int yy = y; yy < y + h; yy++)
                for (int xx = x; xx < x + w; xx++)
                    if (cells[xx + yy * W] != EMPTY) return false;
            return true;
        }

        public static void Place(int[] cells, int W, int x, int y, int w, int h, int id)
        {
            for (int yy = y; yy < y + h; yy++)
                for (int xx = x; xx < x + w; xx++)
                    cells[xx + yy * W] = id;
        }

        /// <summary>物 id を取り出す（その物のマスを空ける）。空けたマスの数を返す。</summary>
        public static int Remove(int[] cells, int id)
        {
            int n = 0;
            for (int i = 0; i < cells.Length; i++)
                if (cells[i] == id) { cells[i] = EMPTY; n++; }
            return n;
        }

        /// <summary>
        /// 空いている場所を探す（左上から順に、まず向きそのまま、置けなければ回して）。
        /// 見つかれば x + y*W + (回したら W*H) を返す。無ければ -1。
        /// </summary>
        public static int FindSpot(int[] cells, int W, int H, int w, int h)
        {
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (CanPlace(cells, W, H, x, y, w, h)) return x + y * W;
            if (w != h)
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                        if (CanPlace(cells, W, H, x, y, h, w)) return x + y * W + W * H;
            return -1;
        }

        public static int SpotX(int spot, int W, int H) { return (spot % (W * H)) % W; }
        public static int SpotY(int spot, int W, int H) { return (spot % (W * H)) / W; }
        public static bool SpotRotated(int spot, int W, int H) { return spot >= W * H; }

        public static int UsedCells(int[] cells)
        {
            int n = 0;
            for (int i = 0; i < cells.Length; i++) if (cells[i] >= 0) n++;   // ふさいだマス（-2、縛り）は数えない
            return n;
        }

        /// <summary>走る速さの倍率（中身が多いほど遅い。満杯で 0.8。軽量フレームなら 1）。</summary>
        public static float SpeedFactor(int used, int total, bool lightFrame)
        {
            if (lightFrame || total <= 0) return 1f;
            float f = (float)used / total;
            if (f > 1f) f = 1f;
            return 1f - MAX_SLOWDOWN * f;
        }
    }
}
