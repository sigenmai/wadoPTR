using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 鉱山のブロックを作る。Static only (UdonSharp-safe)：ジェネリクス・List・static フィールドを使わない。
    ///
    /// ブロックは byte[SX*SY*SZ]、添字 = x + z*SX + y*SX*SZ（y が一番外側なので、同じ高さの 1 枚が連続した範囲になる）。
    /// y = SY-1 が一番上（入口）、y = 0 が一番深い。
    ///
    /// Udon は遅いので、全部のマスを 1 つずつ調べる処理を避ける：
    ///   1. 層の石は高さの範囲ごとに Array.Copy を倍々にして一気に埋める（FillRange）
    ///   2. 洞窟は「穴を掘る虫」（Worm）と部屋（Room）で、掘る所だけを触る
    ///   3. 鉱石は鉱脈（Vein）ごとに数マスだけ置き換える
    /// どれも 1 回の呼び出しが短い仕事なので、実行側（MinePerfTest）が 1 フレームの時間の予算内で少しずつ呼べる。
    ///
    /// 乱数は全員の手元で同じになるよう、自前の xorshift（状態は int[1]）。UnityEngine.Random は使わない。
    /// </summary>
    public class MineGen : UdonSharp.UdonSharpBehaviour
    {
        // ---- 大きさ ----
        public const int SX = 128, SY = 128, SZ = 128;  // 区域（region）1 つの大きさ。世界は区域を 16×16 並べた 2048×2048（MineWorld）
        public const int CS = 16;                       // 区画の 1 辺
        public const int CX = SX / CS, CY = SY / CS, CZ = SZ / CS;   // 8 x 8 x 8 = 512 区画
        public const int AREA = (SX * SZ) / (64 * 64);  // 64×64 のときを 1 とした広さ（洞窟・部屋・鉱脈・生成物・小物の数に掛ける）
        public const int LAYER = SX * SZ;               // 高さ 1 枚分のマス数

        // ---- ブロックの番号（0 = 空気）----
        public const byte AIR = 0;
        public const byte DIRT = 1;
        public const byte STONE = 2;
        public const byte GRAVEL = 3;
        public const byte HARDSTONE = 4;   // 熱の層
        public const byte BLACKROCK = 5;   // 深淵
        public const byte COAL = 6;
        public const byte COPPER = 7;
        public const byte IRON = 8;
        public const byte SILVER = 9;
        public const byte TEAL = 10;       // 青緑の結晶
        public const byte GOLD = 11;
        public const byte RED = 12;        // 赤い結晶
        public const byte DIAMOND = 13;
        public const byte RAINBOW = 14;    // 虹色の宝石
        public const byte PLANKS = 15;     // 古い坑道の板（足場・入口の床）
        public const byte WATER = 16;      // 地底湖の水たまり（今は歩ける床として。見た目だけ水）
        public const byte LAVA = 17;       // 熱の層の溶岩（光る）
        public const byte BRICK = 18;      // 石レンガ（宝物庫・祭壇の間）
        public const byte MOSS = 19;       // 苔の石（光るキノコの森・泉）
        public const byte MAGMA = 20;      // ひびが光る岩（溶岩のまわり）
        public const byte DARK_BRICK = 21; // 暗い石レンガ（地下帝国の都・砦）
        public const byte POLISHED = 22;   // 磨いた石（古代寺院の床・柱）
        public const byte BONE = 23;       // 大きな骨（骨の谷）
        public const byte SILK = 24;       // クモの糸のかたまり（巣窟。上を歩くと遅い）
        public const byte STAR = 25;       // 星の鉄（イベント「流れ星の穴」。掘ると 2×2 の鉱石）
        // ---- 建築のブロック（地下の都・墓地の谷・大坑の足場など）----
        public const byte DARK_TILES = 26;     // 黒い石タイル（床）
        public const byte PLANKS_DARK = 27;    // 濃い板
        public const byte LOG_DARK = 28;       // 濃い丸太（上と横で絵がちがう）
        public const byte WINDOW_LIT = 29;     // 灯りのともった窓（光る）
        public const byte ROOF = 30;           // 屋根瓦
        public const byte CRACKED_BRICK = 31;  // ひびの入った暗いレンガ（廃墟）
        public const byte VEIN_STONE = 32;     // 青緑に光る筋の石（侵食・廃墟の光る粒）
        public const byte MOSSY_BRICK = 33;    // 苔むした暗いレンガ
        public const byte CARVED = 34;         // 彫った石（紋様の入った柱の帯）
        public const byte GOLD_BLOCK = 35;     // 金の飾り
        // 形のあるブロック（立方体でない。MineMesher.Box の箱で描き、となりの面を隠さない）
        public const byte SLAB_DARK = 36;      // 暗いレンガの半ブロック
        public const byte STAIRS_N = 37, STAIRS_S = 38, STAIRS_E = 39, STAIRS_W = 40;   // 暗いレンガの階段（n = -Z へ上る）
        public const byte ROOF_N = 41, ROOF_S = 42, ROOF_E = 43, ROOF_W = 44;           // 屋根の段
        public const byte SLAB_PLANKS = 45;    // 板の半ブロック（橋の床）
        public const byte POST = 46;           // 丸太の柱（細い）
        public const byte BEAM_X = 47, BEAM_Z = 48;   // 横の梁
        public const byte FENCE_X = 49, FENCE_Z = 50; // 手すり
        public const byte CHAIN = 51;          // 鎖（細い）
        public const byte LANTERN = 52;        // 吊りランタン（光る）
        // ---- 古都（深淵の古い都。冷たい青灰の石と、光る侵食）----
        public const byte DEEP_BRICK = 53, DEEP_TILES = 54, DEEP_CRACKED = 55, DEEP_CHISELED = 56;
        public const byte SCULK = 57;          // 光る侵食（床と壁に広がる青緑の光）
        public const byte SOUL_LANTERN = 58;   // 青い炎のランタン（形のあるブロック）
        public const byte DEEP_SLAB = 59;
        public const byte DEEP_STAIRS_N = 60, DEEP_STAIRS_S = 61, DEEP_STAIRS_E = 62, DEEP_STAIRS_W = 63;
        public const byte DEEP_COLUMN = 64;    // 細い柱（10×10）
        public const byte DEEP_WATER = 65;     // 深く暗い水（古都・墓地の谷。歩ける床として）
        public const byte HOT_ORE = 66;        // 高活性鉱石（期を越えて洞窟にいると鉱石が変わる。ピンクに光る。その深さの一番良い鉱石が 2 個）
        public const int BLOCK_TYPES = 67;
        public static bool IsShaped(int b) { return (b >= SLAB_DARK && b <= LANTERN) || (b >= SOUL_LANTERN && b <= DEEP_COLUMN); }

        /// <summary>掘ると鉱石になるブロック（石炭〜虹色の宝石・星の鉄）。</summary>
        public static bool IsOreBlock(int b) { return (b >= COAL && b <= RAINBOW) || b == STAR; }

        /// <summary>掘ると落ちる鉱石（高活性鉱石はその深さの一番良い鉱石）。</summary>
        public static int DropOf(int block, int y) { return block == HOT_ORE ? OreFor(DepthOf(y), 99) : block; }
        public static int DropCount(int block) { return block == HOT_ORE ? 2 : 1; }

        // ---- 層（深さ = SY-1-y）----
        public const int DEPTH_LAKE = 32, DEPTH_HEAT = 64, DEPTH_ABYSS = 96;

        // ---- 入口の部屋（一番上の中央）----
        public const int ENTRY_X = SX / 2, ENTRY_Z = SZ / 2;
        public const int ENTRY_FLOOR_Y = SY - 7;        // 床の上の空気の一番下
        public const int ENTRY_HALF = 4, ENTRY_HEIGHT = 5;

        // ---- 量（試作の目安。あとで遊んで調整）----
        public const int WORMS = 36 * AREA;     // 穴を掘る虫の数（1 本目は入口から下へ降りる本道）
        public const int WORM_STEPS = 70;
        public const int ROOMS = 5 * AREA;      // 空洞（前より大きく、数は控えめ）
        public const int GIANT_ROOMS = 1;       // 大空洞（半径 13〜20 の、見上げるほどの空間）
        public const int VEINS = 260 * AREA;

        public static int Index(int x, int y, int z) { return x + z * SX + y * LAYER; }

        public static bool Inside(int x, int y, int z)
        {
            return x >= 0 && x < SX && y >= 0 && y < SY && z >= 0 && z < SZ;
        }

        /// <summary>外枠（掘れない所）。一番深い床と一番上だけ。横は隣の区域へ続いている（世界の端は MineWorld が止める）。</summary>
        public static bool IsBorder(int x, int y, int z)
        {
            return y <= 0 || y >= SY - 1;
        }

        // ---- 区域と区域をつなぐ道（座標だけで決まる。隣の区域も同じ所に穴をあけるのでつながる）----
        static int EdgeHash(int a, int b, int c)
        {
            int h = a * 0x27D4EB2D + b * 0x165667B1 + c * 0x61C88647 + 0x3C6EF372;
            h ^= (h >> 15) & 0x0001FFFF; h *= 0x2C1B3C6D; h ^= (h >> 12) & 0x000FFFFF;
            return h & 0x7FFFFFFF;
        }

        /// <summary>区域の真ん中の広間の高さ。</summary>
        public static int HubY(int rx, int rz) { return 30 + EdgeHash(rx, rz, 7) % 70; }

        /// <summary>
        /// 区域 (rx, rz) の、隣との境目の 4 か所の口から真ん中の広間まで掘る（worldR：世界の区域の数。端の外側には掘らない）。
        /// 口の位置と高さは境目ごとに決まる（両側の区域で同じ）。
        /// </summary>
        public static void CarveConnectors(byte[] b, int rx, int rz, int worldR)
        {
            int hy = HubY(rx, rz);
            CarveSphere(b, SX / 2 + 0.5f, hy + 2f, SZ / 2 + 0.5f, 5f);
            for (int e = 0; e < 4; e++)
            {
                // e: 0 = -X, 1 = +X, 2 = -Z, 3 = +Z。境目の番号は小さい方の区域の座標で
                int nx = rx + (e == 0 ? -1 : e == 1 ? 1 : 0), nz = rz + (e == 2 ? -1 : e == 3 ? 1 : 0);
                if (nx < 0 || nz < 0 || nx >= worldR || nz >= worldR) continue;
                int ex2 = e <= 1 ? (e == 0 ? rx : rx + 1) : rx, ez2 = e >= 2 ? (e == 2 ? rz : rz + 1) : rz;
                int h = EdgeHash(ex2, ez2, e <= 1 ? 1 : 2);
                int t = 16 + h % (SX - 32), y = 24 + (h >> 8) % 80;
                float x0 = e == 0 ? 0f : e == 1 ? SX - 1f : t + 0.5f, z0 = e == 2 ? 0f : e == 3 ? SZ - 1f : t + 0.5f;
                float x1 = SX / 2 + 0.5f, z1 = SZ / 2 + 0.5f;
                int n = 90;
                for (int k = 0; k <= n; k++)
                {
                    float f = k / (float)n;
                    // 前半は口の高さのまま奥へ、後半で広間の高さへ（坂）
                    float px = x0 + (x1 - x0) * f, pz = z0 + (z1 - z0) * f;
                    float py = f < 0.5f ? y + 1.5f : y + 1.5f + (hy - y) * (f - 0.5f) * 2f;
                    CarveSphere(b, px, py, pz, 1.8f);
                }
            }
        }

        public static int DepthOf(int y) { return SY - 1 - y; }

        // ------------------------------------------------------------------
        // 乱数（xorshift32、状態は rng[0]）
        // ------------------------------------------------------------------

        public static void Seed(int[] rng, int seed)
        {
            int s = seed ^ 0x5DEECE6;
            if (s == 0) s = 0x2545F491;
            rng[0] = s;
            for (int i = 0; i < 4; i++) Next(rng);
        }

        public static int Next(int[] rng)
        {
            int x = rng[0];
            x ^= x << 13;
            x ^= (x >> 17) & 0x7FFF;   // 論理シフト（符号を引き継がない）
            x ^= x << 5;
            rng[0] = x;
            return x & 0x7FFFFFFF;
        }

        /// <summary>0 以上 max 未満。</summary>
        public static int Range(int[] rng, int max) { return max <= 0 ? 0 : Next(rng) % max; }

        /// <summary>0 以上 1 未満。</summary>
        public static float Value(int[] rng) { return (Next(rng) & 0xFFFFFF) / 16777216f; }

        // ------------------------------------------------------------------
        // 1. 層を埋める
        // ------------------------------------------------------------------

        /// <summary>b[start .. start+len) を v で埋める（Array.Copy を倍々に）。</summary>
        public static void FillRange(byte[] b, int start, int len, byte v)
        {
            if (len <= 0) return;
            b[start] = v;
            int filled = 1;
            while (filled < len)
            {
                int n = filled;
                if (n > len - filled) n = len - filled;
                System.Array.Copy(b, start, b, start + filled, n);
                filled += n;
            }
        }

        /// <summary>深さごとの地の石。</summary>
        public static byte GroundAt(int depth)
        {
            if (depth < 3) return DIRT;
            if (depth < DEPTH_HEAT) return STONE;
            if (depth < DEPTH_ABYSS) return HARDSTONE;
            return BLACKROCK;
        }

        /// <summary>鉱山全体を層の石で埋める（高さ 1 枚ずつの連続した範囲を Array.Copy で）。</summary>
        public static void FillLayers(byte[] b)
        {
            int y = 0;
            while (y < SY)
            {
                byte v = GroundAt(DepthOf(y));
                int y1 = y + 1;
                while (y1 < SY && GroundAt(DepthOf(y1)) == v) y1++;
                FillRange(b, y * LAYER, (y1 - y) * LAYER, v);
                y = y1;
            }
        }

        // ------------------------------------------------------------------
        // 2. 洞窟を掘る
        // ------------------------------------------------------------------

        /// <summary>中心 (cx,cy,cz)、半径 r の球を空気にする（外枠は残す）。掘ったマスの数を返す。</summary>
        public static int CarveSphere(byte[] b, float cx, float cy, float cz, float r)
        {
            int x0 = Mathf.FloorToInt(cx - r), x1 = Mathf.CeilToInt(cx + r);
            int y0 = Mathf.FloorToInt(cy - r), y1 = Mathf.CeilToInt(cy + r);
            int z0 = Mathf.FloorToInt(cz - r), z1 = Mathf.CeilToInt(cz + r);
            if (x0 < 0) x0 = 0; if (x1 > SX - 1) x1 = SX - 1;   // 横は区域の端まで（隣とつながる）
            if (y0 < 1) y0 = 1; if (y1 > SY - 2) y1 = SY - 2;
            if (z0 < 0) z0 = 0; if (z1 > SZ - 1) z1 = SZ - 1;
            float rr = r * r;
            int n = 0;
            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - cy;
                for (int z = z0; z <= z1; z++)
                {
                    float dz = z + 0.5f - cz;
                    float dyz = dy * dy + dz * dz;
                    if (dyz > rr) continue;
                    int row = z * SX + y * LAYER;
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x + 0.5f - cx;
                        if (dx * dx + dyz > rr) continue;
                        if (b[row + x] != AIR) { b[row + x] = AIR; n++; }
                    }
                }
            }
            return n;
        }

        /// <summary>入口の部屋：一番上の中央に床が板の部屋。</summary>
        public static void CarveEntry(byte[] b)
        {
            for (int y = ENTRY_FLOOR_Y; y < ENTRY_FLOOR_Y + ENTRY_HEIGHT; y++)
                for (int z = ENTRY_Z - ENTRY_HALF; z <= ENTRY_Z + ENTRY_HALF; z++)
                    for (int x = ENTRY_X - ENTRY_HALF; x <= ENTRY_X + ENTRY_HALF; x++)
                        b[Index(x, y, z)] = AIR;
            for (int z = ENTRY_Z - ENTRY_HALF; z <= ENTRY_Z + ENTRY_HALF; z++)
                for (int x = ENTRY_X - ENTRY_HALF; x <= ENTRY_X + ENTRY_HALF; x++)
                    b[Index(x, ENTRY_FLOOR_Y - 1, z)] = PLANKS;
            CarveStairs(b);
        }

        // 入口から下りる大階段：部屋の出口（+z）から、四角いらせんで下りる（1 辺 STAIR_LEG マス、2 マスで 1 段、幅 3、天井 4）。
        // 途中の洞窟には板の床を張って渡る。最後に作り直すので、生成物や洞窟に削られても、入口へ歩いて戻れる道が必ず残る
        public const int STAIR_LEG = 20, STAIR_LEGS = 7;
        public const int STAIR_X0 = ENTRY_X - 2, STAIR_X1 = ENTRY_X + STAIR_LEG + 2, STAIR_Z0 = ENTRY_Z + ENTRY_HALF - 1, STAIR_Z1 = ENTRY_Z + ENTRY_HALF + STAIR_LEG + 2;

        /// <summary>大階段の一番下（本道の虫が始まる所）：out3 = (x, 床の上の空気の y, z)。</summary>
        public static void StairBottom(int[] out3)
        {
            int x = ENTRY_X, z = ENTRY_Z + ENTRY_HALF + 1, y = ENTRY_FLOOR_Y - 1, s = 0;
            for (int leg = 0; leg < STAIR_LEGS; leg++)
            {
                int dx = StairDX(leg), dz = StairDZ(leg);
                for (int k = 0; k < STAIR_LEG; k++) { if (leg > 0 || k > 0) { x += dx; z += dz; } if (!(k == 0 && leg > 0)) { s++; if ((s & 1) == 0) y--; } }
            }
            out3[0] = x; out3[1] = y + 1; out3[2] = z;
        }

        public static int StairDX(int leg) { int d = leg & 3; return d == 1 ? 1 : d == 3 ? -1 : 0; }
        public static int StairDZ(int leg) { int d = leg & 3; return d == 0 ? 1 : d == 2 ? -1 : 0; }

        static void StairCell(byte[] b, int x, int fy, int z, int dx, int dz, bool landing)
        {
            for (int a = -1; a <= 1; a++) for (int c = landing ? -1 : 0; c <= (landing ? 1 : 0); c++)
            {
                int xx = x + (dz != 0 ? a : 0) + (landing ? c * (dx != 0 ? 1 : 0) : 0);
                int zz = z + (dx != 0 ? a : 0) + (landing ? c * (dz != 0 ? 1 : 0) : 0);
                if (landing) { xx = x + a; zz = z + c; }
                if (!Inside(xx, fy, zz) || IsBorder(xx, fy, zz)) continue;
                int i = Index(xx, fy, zz);
                b[i] = PLANKS;   // 踏み板（どこが階段か分かるように、いつも板）
                for (int y = fy + 1; y <= fy + 4; y++)
                {
                    if (!Inside(xx, y, zz) || IsBorder(xx, y, zz)) continue;
                    int j = Index(xx, y, zz);
                    if (landing && y == fy + 1 && b[j] == PLANKS) continue;   // 曲がり角：前の辺の 1 段上の踏み板は残す（2 段の壁にしない）
                    b[j] = AIR;
                }
                // 下が深い穴（橋になっている所）：横に低い壁、4 マスおきに下へ支えの柱
                if (!landing && (a == -1 || a == 1))
                {
                    int ox = xx + (dz != 0 ? a : 0), oz = zz + (dx != 0 ? a : 0);
                    if (Inside(ox, fy + 1, oz) && !IsBorder(ox, fy + 1, oz) && b[Index(ox, fy + 1, oz)] == AIR && DropBelow(b, ox, fy + 1, oz) >= 3)
                    { b[Index(ox, fy + 1, oz)] = DARK_BRICK; if (Inside(ox, fy, oz)) b[Index(ox, fy, oz)] = DARK_BRICK; }
                }
                if (!landing && a == 0 && ((xx + zz) & 3) == 0 && DropBelow(b, xx, fy, zz) >= 2)
                    for (int y = fy - 1; y > 1 && y > fy - 24 && b[Index(xx, y, zz)] == AIR; y--) b[Index(xx, y, zz)] = DARK_BRICK;
            }
        }

        /// <summary>(x, y, z) の下に空気が何段続くか（最大 8）。</summary>
        static int DropBelow(byte[] b, int x, int y, int z)
        {
            int n = 0;
            for (int yy = y - 1; yy > 0 && n < 8; yy--) { if (b[Index(x, yy, z)] != AIR) break; n++; }
            return n;
        }

        static void CarveStairs(byte[] b)
        {
            int x = ENTRY_X, z = ENTRY_Z + ENTRY_HALF + 1, fy = ENTRY_FLOOR_Y - 1, s = 0;
            for (int leg = 0; leg < STAIR_LEGS; leg++)
            {
                int dx = StairDX(leg), dz = StairDZ(leg);
                for (int k = 0; k < STAIR_LEG; k++)
                {
                    if (leg > 0 || k > 0) { x += dx; z += dz; }
                    bool landing = k == 0 && leg > 0;
                    StairCell(b, x, fy, z, dx, dz, landing);   // 曲がり角は 3×3 の踊り場（前の段と同じ高さ）
                    if (!landing) { s++; if ((s & 1) == 0) fy--; }
                }
            }
        }

        /// <summary>
        /// 穴を掘る虫を 1 本。i = 0 は入口から下へ降りる本道（下向きに寄せ、長め）。
        /// 向きを少しずつ曲げながら進み、通った所を球で掘る。掘ったマスの数を返す。
        /// </summary>
        public static int CarveWorm(byte[] b, int[] rng, int i)
        {
            float x, y, z, yaw, pitch;
            int steps = WORM_STEPS;
            if (i == 0)
            {
                // 大階段の一番下から、さらに下りる本道
                int[] sb = new int[3]; StairBottom(sb);
                x = sb[0] + 0.5f; y = sb[1] + 1.5f; z = sb[2] + 0.5f;
                yaw = 3.1415927f; pitch = -0.45f;
                steps = WORM_STEPS * 3;
            }
            else
            {
                x = 4 + Range(rng, SX - 8); y = 4 + Range(rng, SY - 12); z = 4 + Range(rng, SZ - 8);
                yaw = Value(rng) * 6.2831853f; pitch = (Value(rng) - 0.5f) * 0.8f;
            }
            int n = 0;
            for (int s = 0; s < steps; s++)
            {
                float r = 1.4f + Value(rng) * 1.3f;
                if (Range(rng, 40) == 0) r += 1.5f;          // ときどき膨らむ
                n += CarveSphere(b, x, y, z, r);
                yaw += (Value(rng) - 0.5f) * 0.7f;
                pitch += (Value(rng) - 0.5f) * 0.35f;
                if (i == 0) { if (pitch > -0.35f) pitch = -0.35f; if (pitch < -0.8f) pitch = -0.8f; }
                else { if (pitch > 0.6f) pitch = 0.6f; if (pitch < -0.6f) pitch = -0.6f; }
                float cp = Mathf.Cos(pitch);
                x += Mathf.Cos(yaw) * cp; z += Mathf.Sin(yaw) * cp; y += Mathf.Sin(pitch);
                // 外へ出そうになったら向きを返す
                if (x < 4 || x > SX - 5) { yaw = 3.1415927f - yaw; x = Mathf.Clamp(x, 4, SX - 5); }
                if (z < 4 || z > SZ - 5) { yaw = -yaw; z = Mathf.Clamp(z, 4, SZ - 5); }
                if (y < 4) { pitch = Mathf.Abs(pitch); y = 4; if (i == 0) break; }
                if (y > SY - 9) { pitch = -Mathf.Abs(pitch); y = SY - 9; }
            }
            return n;
        }

        /// <summary>大空洞：見上げるほど大きい空間（つぶれた大きな球を 5 つ、少しずつずらして重ねる。床は平らぎみ）。</summary>
        public static int CarveGiantRoom(byte[] b, int[] rng)
        {
            float r = 13f + Value(rng) * 7f;
            float cx = r + 6 + Range(rng, (int)(SX - 2 * r - 12)), cz = r + 6 + Range(rng, (int)(SZ - 2 * r - 12));
            float cy = 20 + Range(rng, SY - 52);
            int n = 0;
            for (int k = 0; k < 5; k++)
            {
                float a = k * 1.2566f;
                n += CarveSphere(b, cx + Mathf.Cos(a) * r * 0.55f, cy + (Value(rng) - 0.3f) * r * 0.3f, cz + Mathf.Sin(a) * r * 0.55f, r * (0.7f + Value(rng) * 0.25f));
            }
            return n;
        }

        /// <summary>大きな空洞（つぶれた球）を 1 つ。</summary>
        public static int CarveRoom(byte[] b, int[] rng)
        {
            float cx = 10 + Range(rng, SX - 20), cy = 8 + Range(rng, SY - 24), cz = 10 + Range(rng, SZ - 20);
            float r = 6f + Value(rng) * 6f;   // 半径 6〜12（前は 4〜7.5）
            int n = 0;
            // 横長に見せるため、少しずつずらした球を 3 つ重ねる
            for (int k = 0; k < 3; k++)
                n += CarveSphere(b, cx + (k - 1) * r * 0.6f, cy + (Value(rng) - 0.5f), cz + (Value(rng) - 0.5f) * r * 0.5f, r);
            return n;
        }

        // ------------------------------------------------------------------
        // 3. 鉱石
        // ------------------------------------------------------------------

        /// <summary>深さと乱数から鉱石の種類（設計書「2. 鉱山」の層の表）。</summary>
        public static byte OreFor(int depth, int roll)
        {
            // roll は 0..99
            if (depth < DEPTH_LAKE) return roll < 60 ? COAL : COPPER;
            if (depth < DEPTH_HEAT) return roll < 45 ? IRON : roll < 80 ? SILVER : TEAL;
            if (depth < DEPTH_ABYSS) return roll < 65 ? GOLD : RED;
            return roll < 80 ? DIAMOND : RAINBOW;
        }

        /// <summary>鉱脈の長さ（珍しい鉱石ほど短い）。</summary>
        public static int VeinLength(byte ore)
        {
            if (ore == COAL) return 7;
            if (ore == COPPER || ore == IRON) return 6;
            if (ore == SILVER || ore == TEAL || ore == GOLD) return 4;
            if (ore == RED || ore == DIAMOND) return 3;
            return 1;   // RAINBOW
        }

        /// <summary>地の石だけを置き換える（空気・板・ほかの鉱石は触らない）。</summary>
        public static bool IsGround(byte v) { return v == DIRT || v == STONE || v == HARDSTONE || v == BLACKROCK || v == GRAVEL; }

        /// <summary>鉱脈を 1 つ。置いた鉱石の数を返す。</summary>
        public static int PlaceVein(byte[] b, int[] rng)
        {
            int x = 1 + Range(rng, SX - 2), y = 1 + Range(rng, SY - 6), z = 1 + Range(rng, SZ - 2);
            byte ore = OreFor(DepthOf(y), Range(rng, 100));
            int len = VeinLength(ore);
            int n = 0;
            for (int k = 0; k < len; k++)
            {
                if (!IsBorder(x, y, z))
                {
                    int i = Index(x, y, z);
                    if (IsGround(b[i])) { b[i] = ore; n++; }
                }
                int d = Range(rng, 6);
                if (d == 0) x++; else if (d == 1) x--; else if (d == 2) y++; else if (d == 3) y--; else if (d == 4) z++; else z--;
            }
            return n;
        }

        /// <summary>地の石の中に砂利のかたまり（地底湖の層の雰囲気）。</summary>
        public static void PlaceGravel(byte[] b, int[] rng)
        {
            float cx = 2 + Range(rng, SX - 4), cy = SY - 1 - DEPTH_LAKE - Range(rng, DEPTH_HEAT - DEPTH_LAKE), cz = 2 + Range(rng, SZ - 4);
            float r = 1.5f + Value(rng) * 1.5f;
            int x0 = Mathf.FloorToInt(cx - r), x1 = Mathf.CeilToInt(cx + r);
            int y0 = Mathf.FloorToInt(cy - r), y1 = Mathf.CeilToInt(cy + r);
            int z0 = Mathf.FloorToInt(cz - r), z1 = Mathf.CeilToInt(cz + r);
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        if (!Inside(x, y, z) || IsBorder(x, y, z)) continue;
                        float dx = x + 0.5f - cx, dy = y + 0.5f - cy, dz = z + 0.5f - cz;
                        if (dx * dx + dy * dy + dz * dz > r * r) continue;
                        int i = Index(x, y, z);
                        if (b[i] == STONE) b[i] = GRAVEL;
                    }
        }

        // ------------------------------------------------------------------
        // まとめて（テストとエディタ用。Udon では MinePerfTest が少しずつ呼ぶ）
        // ------------------------------------------------------------------

        public const int GRAVEL_BLOBS = 40;

        public static void GenerateAll(byte[] b, int seed)
        {
            GenerateAll(b, seed, 1, new int[MineDeco.MAX_PROPS * MineDeco.PROP_STRIDE], new int[1], new int[MineDeco.STRUCTURES]);
        }

        /// <summary>鉱山を全部作る（洞窟 → 生成物 → 層の雰囲気 → 砂利 → 鉱脈 → 入口を掘り直す）。Udon では MineWorld が同じ順に少しずつ呼ぶ。</summary>
        public static void GenerateAll(byte[] b, int seed, int rank, int[] props, int[] count, int[] placed)
        {
            GenerateAll(b, seed, rank, props, count, placed, null);
        }

        public static void GenerateAll(byte[] b, int seed, int rank, int[] props, int[] count, int[] placed, int[] centers)
        {
            GenerateAll(b, seed, rank, GOLD, props, count, placed, centers);
        }

        /// <summary>bestOre：その日いちばん相場の良い鉱石（イベント「相場の良い鉱石が多い」。MineEvents.BestOre）。最初の区域（入口のある所）だけを作る。</summary>
        public static void GenerateAll(byte[] b, int seed, int rank, int bestOre, int[] props, int[] count, int[] placed, int[] centers)
        {
            GenerateRegion(b, seed, rank, bestOre, props, count, placed, centers, START_R, START_R, WORLD_R);
        }

        public const int WORLD_R = 16;                    // 世界の区域の数（16×16 = 2048×2048）
        public const int START_R = 8;                     // 入口のある区域

        /// <summary>区域ごとの乱数の種（地形は TERRAIN_SEED から、中身はその期の種から）。</summary>
        public static int RegionSeed(int seed, int rx, int rz) { int h = seed ^ (rx * 0x45D9F3B) ^ (rz * 0x119DE1F3); return h == 0 ? 1 : h; }

        /// <summary>区域 (rx, rz) を全部作る。Udon では MineWorld が同じ順に少しずつ呼ぶ。</summary>
        public static void GenerateRegion(byte[] b, int seed, int rank, int bestOre, int[] props, int[] count, int[] placed, int[] centers, int rx, int rz, int worldR)
        {
            bool start = rx == START_R && rz == START_R;
            int[] rng = new int[1];
            Seed(rng, RegionSeed(seed, rx, rz));
            int biome = MineBiome.Of(seed, rank);
            FillLayers(b);
            if (start) CarveEntry(b);
            count[0] = 0;
            if (centers == null) centers = new int[MineDeco.CENTERS_LEN];
            if (biome == MineBiome.MAZE)
            {
                for (int y = 0; y < SY; y++) MineBiome.FillSlab(b, y);
                for (int k = 0; k < MineBiome.Floors(); k++) MineBiome.CarveFloor(b, k, RegionSeed(seed, rx, rz));
                CarveConnectors(b, rx, rz, worldR);
                if (start) CarveEntry(b);
                centers[MineDeco.MAX_CENTERS * 4] = 0;
                for (int i = 0; i < placed.Length; i++) placed[i] = 0;
            }
            else
            {
                int[] trng = new int[1]; Seed(trng, RegionSeed(MapCycle.TERRAIN_SEED, rx, rz));   // 基本地形はいつも同じ
                for (int i = 0; i < WORMS; i++) CarveWorm(b, trng, i);
                for (int i = 0; i < ROOMS; i++) CarveRoom(b, trng);
                for (int i = 0; i < GIANT_ROOMS; i++) CarveGiantRoom(b, trng);
                CarveConnectors(b, rx, rz, worldR);
                if (start) CarveHubToEntry(b, rx, rz);
                MineDeco.PlaceStructures(b, rng, rank, props, count, placed, centers);
            }
            MineDeco.PlaceAtmosphere(b, rng, props, count, centers);
            for (int i = 0; i < GRAVEL_BLOBS; i++) PlaceGravel(b, rng);
            int season = MapCycle.Season(seed, rank);
            for (int i = 0; i < VEINS * MapCycle.VeinPercent(season) / 100; i++) PlaceVein(b, rng);
            int[] ev = new int[4];
            int ne = RunRules.DrawEvents(seed, rank, ev);
            MineEvents.Apply(b, rng, rank, ev, ne, bestOre, props, count, placed, centers);
            MineDeco.SupportFloors(b, centers);
            if (start) { CarveEntry(b); MineDeco.StairLights(b, props, count); }
            MineDeco.DangerVeins(b, centers);   // 危ない所のそばに高い鉱脈
            for (int y = 0; y < SY; y++) MineSeason.ApplySlab(b, season, seed, y);
            if (start) CarveEntry(b);
            if (biome != MineBiome.NONE) { for (int y = 0; y < SY; y++) MineBiome.TransformSlab(b, biome, seed, y); if (start) CarveEntry(b); }   // ★6：鉱山全体の姿
            if (biome != MineBiome.MAZE) { MineDeco.Pillars(b, RegionSeed(seed, rx, rz), new int[MineDeco.MAX_PILLARS * 4]); MineDeco.GiantOres(b, RegionSeed(seed, rx, rz)); }   // 崩れる柱・巨大な鉱石
        }

        /// <summary>入口の区域：入口の部屋の下から真ん中の広間まで坂道（どこから来ても入口へ帰れる）。</summary>
        public static void CarveHubToEntry(byte[] b, int rx, int rz)
        {
            int hy = HubY(rx, rz);
            float x0 = ENTRY_X + 0.5f, z0 = ENTRY_Z + ENTRY_HALF + 2.5f, y0 = ENTRY_FLOOR_Y + 1.5f;
            int n = 120;
            for (int k = 0; k <= n; k++)
            {
                float f = k / (float)n;
                float a = f * 6.2831853f * 1.5f;   // らせんに降りる
                CarveSphere(b, x0 + Mathf.Sin(a) * 9f * f, y0 + (hy + 1.5f - y0) * f, z0 + (1f - Mathf.Cos(a)) * 9f * f, 1.8f);
            }
            float ez = z0 + 18f;
            for (int k = 0; k <= 30; k++) CarveSphere(b, x0, hy + 1.5f, ez + (SZ / 2 + 0.5f - ez) * k / 30f, 1.8f);   // 広間まで
        }
    }
}
