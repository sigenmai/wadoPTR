using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 大縦穴の世界（横 8192×8192・深さ 8192）を 16³ の区画ごとに作る。掘れない地形（掘れるのは鉱石の塊など）。
    /// Static only (UdonSharp-safe)：ジェネリクス・List・static フィールドを使わない。
    ///
    /// 座標：x, z = 0..8191（中心 4096）、深さ d = 0..8191（0 が地表、y = WORLD_H - 1 - d）。
    /// 形：
    ///   ・中心に縦穴。半径は上 384 → 下 128（角度と深さでゆらぐ）
    ///   ・縦穴の壁に沿って下る「らせんの坂道」（傾き 1:3）。歩いて約 1 m/秒で下り、1000 マスで約 17 分
    ///   ・壁の奥（壁から WALL_BAND マス以内）に洞窟（粗い格子の値ノイズを補間）
    ///   ・8 つの層（1024 マスずつ）で石と鉱石が変わる
    /// Udon は遅いので、角度（Atan2）は区画の柱 16×16 本に 1 回ずつ、ノイズは 8 マス格子の角だけ計算して補間する。
    /// </summary>
    public class AbyssGen : UdonSharp.UdonSharpBehaviour
    {
        public const int WORLD_W = 8192, WORLD_H = 8192, CENTER = 4096, CS = 16;
        public const int CHUNKS_W = WORLD_W / CS, CHUNKS_H = WORLD_H / CS;
        public const int LAYERS = 8, LAYER_DEPTH = 1024;
        public const float R_TOP = 1400f, R_BOTTOM = 180f;   // 一番上の段・一番下の段の半径
        public const int TIERS = 24;
        /// <summary>道としての坂を作るか。作らない：降り方はプレイヤーが崖・棚・台地を見て自分で考える。</summary>
        public const bool RAMP = false;                         // 段の数（層ごとに 3 段）
        public const float RAMP_SLOPE = 3f;      // 横 3 マスで 1 マス下る
        public const int RAMP_WIDTH = 5;          // 壁から内へ張り出す幅
        public const int RAMP_THICK = 3;          // 坂の厚み
        public const int WALL_BAND = 160;         // 洞窟がある壁の奥行き（それより奥はただの岩）
        public const int SURFACE_D = 0;

        // ---- 層 ----
        public const int L_RIM = 0, L_GREEN = 1, L_FLOOD = 2, L_CRYSTAL = 3, L_ROT = 4, L_ANCIENT = 5, L_HEAT = 6, L_ABYSS = 7;
        public static int LayerOf(int depth) { int l = depth / LAYER_DEPTH; return l < 0 ? 0 : l >= LAYERS ? LAYERS - 1 : l; }
        public static int DepthOfY(int y) { return WORLD_H - 1 - y; }

        public static string LayerName(int l)
        {
            switch (l)
            {
                case L_RIM: return "縁の森"; case L_GREEN: return "緑の層"; case L_FLOOD: return "水没の層"; case L_CRYSTAL: return "結晶の層";
                case L_ROT: return "腐りの層"; case L_ANCIENT: return "古代の層"; case L_HEAT: return "灼熱の層"; case L_ABYSS: return "深淵";
            }
            return "";
        }

        /// <summary>層の地の石。</summary>
        public static byte RockOf(int l)
        {
            switch (l)
            {
                case L_RIM: return MineGen.STONE; case L_GREEN: return MineGen.MOSS; case L_FLOOD: return MineGen.STONE; case L_CRYSTAL: return MineGen.VEIN_STONE;
                case L_ROT: return MineGen.MOSSY_BRICK; case L_ANCIENT: return MineGen.DEEP_BRICK; case L_HEAT: return MineGen.HARDSTONE; case L_ABYSS: return MineGen.BLACKROCK;
            }
            return MineGen.STONE;
        }

        /// <summary>層の床（空気に面した上の面）。</summary>
        public static byte FloorOf(int l)
        {
            switch (l)
            {
                case L_RIM: return MineGen.DIRT; case L_GREEN: return MineGen.MOSS; case L_FLOOD: return MineGen.GRAVEL; case L_CRYSTAL: return MineGen.VEIN_STONE;
                case L_ROT: return MineGen.SCULK; case L_ANCIENT: return MineGen.DEEP_TILES; case L_HEAT: return MineGen.MAGMA; case L_ABYSS: return MineGen.BLACKROCK;
            }
            return MineGen.STONE;
        }

        /// <summary>層の鉱石（roll 0..99）。深いほど良い物。</summary>
        public static byte OreOf(int l, int roll)
        {
            switch (l)
            {
                case L_RIM: return roll < 60 ? MineGen.COAL : MineGen.COPPER;
                case L_GREEN: return roll < 45 ? MineGen.COPPER : MineGen.IRON;
                case L_FLOOD: return roll < 50 ? MineGen.IRON : MineGen.SILVER;
                case L_CRYSTAL: return roll < 55 ? MineGen.TEAL : MineGen.SILVER;
                case L_ROT: return roll < 55 ? MineGen.GOLD : MineGen.RED;
                case L_ANCIENT: return roll < 60 ? MineGen.RED : MineGen.DIAMOND;
                case L_HEAT: return roll < 70 ? MineGen.DIAMOND : MineGen.HOT_ORE;
                case L_ABYSS: return roll < 65 ? MineGen.RAINBOW : MineGen.STAR;
            }
            return MineGen.COAL;
        }

        /// <summary>鉱石の出やすさ（壁の面 1000 マスあたり）。</summary>
        public static int OrePerMille(int l) { return 6 + l * 2; }

        // ---- 縦穴の形 ----
        // ---- 段（台地）----
        /// <summary>深さ d の段の番号（0..TIERS-1）。層 1 つに 3 段。</summary>
        public static int TierOf(float d) { int i = Mathf.FloorToInt(d * 3f / LAYER_DEPTH); if (d >= TierTop(i + 1)) i++; return i < 0 ? 0 : i >= TIERS ? TIERS - 1 : i; }
        /// <summary>段 i の上端の深さ（この深さが、1 つ上の段の崖の下＝この段の台地の面）。</summary>
        public static int TierTop(int i) { return i * LAYER_DEPTH / 3; }
        public static float TierHeight(int i) { return TierTop(i + 1) - TierTop(i); }
        /// <summary>段 i の基本の半径（上から下へ等比で細くなる。段ごとにがくんと内へ）。</summary>
        public static float TierRadius(int i) { return R_TOP * Mathf.Pow(R_BOTTOM / R_TOP, i / (float)(TIERS - 1)); }

        /// <summary>
        /// 深さ d・角度 a（ラジアン）での縦穴の半径。段の中は少しだけ上が広い崖、段の境で内へ大きく縮む（その差が台地）。
        /// うねりは段をまたいで続く大きな形（岬・入り江が上下でそろう）＋段ごとの小さなずれ。
        /// </summary>
        public static float ShaftRadius(int seed, float d, float a)
        {
            float baseR = BaseRadius(d);
            float ring = a * 0.9549297f;   // 一周 6
            float w = NoiseRing(seed ^ 0x1F3, ring, 6, d / 1500f) - 0.5f;
            int ti = TierOf(d);
            float wt = NoiseRing(seed ^ (0x2A1 + ti * 17), a * 1.5915494f, 10, 0f) - 0.5f;   // 段ごと（一周 10）
            float w2 = NoiseRing(seed ^ 0x2C7, a * 2.5464790f * (baseR / 384f > 1f ? baseR / 384f : 1f), 16 * Mathf.Max(1, Mathf.RoundToInt(baseR / 384f)), d / 96f) - 0.5f;
            return baseR * (1f + 0.20f * w + 0.03f * wt) + 10f * (baseR / 384f) * w2;
        }

        /// <summary>深さ d の基本の半径（段の半径。段の中では上ほど 2% 広い）。</summary>
        public static float BaseRadius(float d)
        {
            if (d < 0f) d = 0f;
            int i = TierOf(d);
            float t = (d - TierTop(i)) / TierHeight(i);
            return TierRadius(i) * (1f + 0.02f * (1f - Mathf.Clamp01(t)));
        }

        /// <summary>区画の中では上下の半径を直線でつなぐ（区画が段の境をまたぐ時だけ、そのマスで直接）。GenChunk と ShapeAt で同じ値。</summary>
        public static float ChunkRadius(int seed, int y, float a)
        {
            int y0 = y - (y & (CS - 1)), yl = y & (CS - 1);
            int dTop = DepthOfY(y0 + CS - 1), dBot = DepthOfY(y0);
            if (TierOf(dTop) != TierOf(dBot)) return ShaftRadius(seed, DepthOfY(y), a);
            float rTop = ShaftRadius(seed, dTop, a), rBot = ShaftRadius(seed, dBot, a);
            return rTop + (rBot - rTop) * ((float)(CS - 1 - yl) / (CS - 1));
        }

        // ---- 壁の起伏（段と棚）----
        public const int STEP_H = 64;          // 段の高さ（この深さごとに壁が奥へ下がる）
        public const float STEP_RECESS = 24f;  // 段の上端のくぼみの最大の深さ（縦穴が太いほど深い）
        public const int SHELF_EVERY = 17, SHELF_THICK = 4;   // 張り出す岩棚の間隔と厚み
        public const float HEADROOM = 5f;      // 坂の上はこの高さまで必ず空ける（棚で通れなくならないように）

        /// <summary>
        /// 壁の起伏：正 = 縦穴の半径より内へ張り出す（岩棚）、負 = 奥へくぼむ（段の上端）。
        /// 段は深さ STEP_H ごとに、上がくぼみ下が張り出す「のこぎり」。棚は SHELF_EVERY ごとに厚さ SHELF_THICK で、張り出しの深さは高さで出たり引っ込んだりする。
        /// </summary>
        public static float Relief(int seed, int d, float a)
        {
            float k = BaseRadius(d) / R_TOP;   // 太い所ほど起伏も大きく（細い底で 1/3）
            float ring = a * 0.9549297f;   // 一周 6
            float st = d / (float)STEP_H + NoiseRing(seed ^ 0x3A1, ring, 6, d / 300f) * 0.8f;
            float rel = -(1f - (st - Mathf.Floor(st))) * STEP_RECESS * k * Mathf.Clamp01((d - TierTop(TierOf(d))) / 8f);   // 台地の面はくぼませない
            int band = d / SHELF_EVERY;
            if (d - band * SHELF_EVERY < SHELF_THICK)
            {
                float n = NoiseRing(seed ^ (0x4B2 + band * 31), a * 3.8197186f, 24, 0f);   // 一周 24
                if (n > 0.42f)
                    rel += (2f + 14f * (0.5f + 0.5f * Mathf.Sin(band * 0.9f + 1.3f)) * Mathf.Min(1f, (n - 0.42f) * 6f)) * k;
            }
            return rel;
        }

        /// <summary>
        /// 縦穴の内側から壁の際までのマスの中身（dist &lt; r の所と、くぼみ・棚）。r = その高さの縦穴の半径、rel = Relief。
        /// 返り値 255 = 壁の中（洞窟のノイズで決める）。
        /// </summary>
        public static byte ShaftCell(int d, int l, float dist, float a, float r, float rel, float turns, float pitch)
        {
            float re = r - rel;   // 実際の壁の面
            if (dist < r)
            {
                if (RAMP && dist > r - RAMP_WIDTH - 1f)
                {
                    float mm = RampOffset(d, a, turns, pitch);   // 坂の面からの深さ（負 = 上）
                    bool onRamp = dist > r - RAMP_WIDTH;
                    if (onRamp && mm > -1f && mm <= 0f) return -mm < 0.5f ? FloorOf(l) : (l < L_ANCIENT ? MineGen.SLAB_PLANKS : MineGen.SLAB_DARK);
                    if (onRamp && mm > 0f && mm < RAMP_THICK) return RockOf(l);
                    if (mm > -HEADROOM && mm <= 0f) return MineGen.AIR;   // 坂の上の頭上は空ける
                }
                return dist >= re ? RockOf(l) : MineGen.AIR;
            }
            if (dist < re)
            {
                // くぼみ：坂のすぐ上下は壁のまま（坂が壁から離れないように）
                if (!RAMP) return MineGen.AIR;
                float mm = RampOffset(d, a, turns, pitch);
                if (mm > -HEADROOM - 1f && mm < RAMP_THICK + 2f) return 255;
                return MineGen.AIR;
            }
            return 255;
        }

        /// <summary>半径 r で 1 周したときに下る深さ（傾き 1:RAMP_SLOPE）。</summary>
        public static float RampPitch(float r) { return 2f * Mathf.PI * r / RAMP_SLOPE; }

        /// <summary>深さ d の段での坂の 1 周の深さ（段の基本の半径で決める。段の中で一定）。</summary>
        public static float RampPitchAt(float d) { return RampPitch(TierRadius(TierOf(d))); }

        /// <summary>
        /// 坂の周の数。段ごとに別の坂：段 i の上端で RampPhase(i) から始まり、傾き 1:RAMP_SLOPE で下る。
        /// 段の高さより 1 周の深さの方が長いので、1 つの段では坂は 1 周しない（崖を斜めに下りて下の台地に着く → 台地を歩いて次の段の降り口へ）。
        /// 坂の面は「RampTurns(d) − 角度/2π が整数」になる所。
        /// </summary>
        public static float RampTurns(float d)
        {
            float dd = Mathf.Clamp(d, 0f, WORLD_H - 1);
            int i = TierOf(dd);
            return RampPhase(i) + (dd - TierTop(i)) / RampPitch(TierRadius(i));
        }

        /// <summary>段 i の坂の降り口の角度（周の割合 0..1）。</summary>
        public static float RampPhase(int i) { return Hash(0x5E1, i, 0, 0); }

        /// <summary>坂の面からの深さ（負 = 面より上。範囲 −pitch/2..pitch/2）。</summary>
        public static float RampOffset(int d, float a, float turns, float pitch)
        {
            float ph = turns - a / (2f * Mathf.PI);
            float f = ph - Mathf.Floor(ph);          // 0..1（周の中のどこか）
            float u = f * pitch;                     // 面からの深さ
            return u > pitch * 0.5f ? u - pitch : u;
        }

        // ---- ノイズ（整数ハッシュの値ノイズ）----
        public static float Hash(int seed, int x, int y, int z)
        {
            int h = seed ^ (x * 0x27D4EB2D) ^ (y * 0x165667B1) ^ (z * 0x1B873593);
            h ^= (h >> 15) & 0x1FFFF; h *= 0x2C1B3C6D; h ^= (h >> 12) & 0xFFFFF; h *= 0x297A2D39; h ^= (h >> 15) & 0x1FFFF;
            return (h & 0xFFFFFF) / 16777216f;
        }

        /// <summary>x の方向が period で一周する値ノイズ（x は 0..period）。</summary>
        public static float NoiseRing(int seed, float x, int period, float y)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int xa = ((x0 % period) + period) % period, xb = (xa + 1) % period;
            float a = Hash(seed, xa, y0, 0), b = Hash(seed, xb, y0, 0), c = Hash(seed, xa, y0 + 1, 0), e = Hash(seed, xb, y0 + 1, 0);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, e, fx), fy);
        }

        public static float Noise2(int seed, float x, float y)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash(seed, x0, y0, 0), b = Hash(seed, x0 + 1, y0, 0), c = Hash(seed, x0, y0 + 1, 0), e = Hash(seed, x0 + 1, y0 + 1, 0);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, e, fx), fy);
        }

        // ---- 区画を作る ----
        public const int CAVE_GRID = 8;   // 洞窟のノイズの格子

        /// <summary>
        /// 区画 (cx, cy, cz) の 16³ を out16 に書く（添字 x + z*16 + y*256、y は世界の上向き）。
        /// work は 3*3*3 + 16*16*3 以上の float の作業場所（呼ぶ側が使い回す）。全部空気なら 0、全部同じ岩なら 1、混ざれば 2 を返す。
        /// </summary>
        public static int GenChunk(byte[] out16, float[] work, int seed, int cx, int cy, int cz)
        {
            int x0 = cx * CS, y0 = cy * CS, z0 = cz * CS;
            int dTop = DepthOfY(y0 + CS - 1), dBot = DepthOfY(y0);
            if (dBot < 0) { Fill(out16, MineGen.AIR); return 0; }
            // 1) 柱ごとの距離・角度・半径（上と下）
            int colBase = 27;
            float minDist = 1e9f, maxDist = -1e9f;
            for (int z = 0; z < CS; z++)
                for (int x = 0; x < CS; x++)
                {
                    float dx = x0 + x + 0.5f - CENTER, dz = z0 + z + 0.5f - CENTER;
                    float dist = Mathf.Sqrt(dx * dx + dz * dz);
                    float a = Mathf.Atan2(dz, dx); if (a < 0f) a += 2f * Mathf.PI;
                    int k = colBase + (x + z * CS) * 4;
                    work[k] = dist; work[k + 1] = a;
                    work[k + 2] = ShaftRadius(seed, dTop, a); work[k + 3] = ShaftRadius(seed, dBot, a);
                    if (dist < minDist) minDist = dist; if (dist > maxDist) maxDist = dist;
                }
            bool crossTier = TierOf(dTop) != TierOf(dBot);
            // 全部が縦穴の内側（坂にも届かない）：空気
            float rMax = BaseRadius(dTop) * 1.3f + 12f;
            if (maxDist < R_BOTTOM * 0.7f - RAMP_WIDTH - 20f) { Fill(out16, MineGen.AIR); return 0; }
            // 全部が壁の奥（洞窟も無い）：岩
            int layerMid = LayerOf((dTop + dBot) / 2);
            if (minDist > rMax + WALL_BAND) { Fill(out16, RockOf(layerMid)); return 1; }
            // 2) 洞窟のノイズの格子の角（トンネル 2 つは 32 マス・空洞は 64 マス。区画は 1 つの格子の中に収まるので角は 8 つずつ）
            Corners(work, 0, seed ^ 0x5A17, x0 >> 5, y0 >> 5, z0 >> 5);
            Corners(work, 8, seed ^ 0x6B29, x0 >> 5, y0 >> 5, z0 >> 5);
            Corners(work, 16, seed ^ 0x7C3B, x0 >> 6, y0 >> 6, z0 >> 6);
            // 3) マスごと
            for (int y = 0; y < CS; y++)
            {
                int d = DepthOfY(y0 + y);
                int l = LayerOf(d);
                byte rock = RockOf(l);
                float ty = (float)(CS - 1 - y) / (CS - 1);   // 0 = 上の半径、1 = 下の半径
                float pitchRow = RampPitchAt(d), turnsRow = RampTurns(d);
                float fy = ((y0 + y) & 31) / 32f, gy6 = ((y0 + y) & 63) / 64f;
                for (int z = 0; z < CS; z++)
                {
                    float fz = ((z0 + z) & 31) / 32f, gz6 = ((z0 + z) & 63) / 64f;
                    for (int x = 0; x < CS; x++)
                    {
                        int k = colBase + (x + z * CS) * 4;
                        float dist = work[k], a = work[k + 1];
                        float r = crossTier ? ShaftRadius(seed, d, a) : work[k + 2] + (work[k + 3] - work[k + 2]) * ty;
                        byte v;
                        if (d < 0) v = MineGen.AIR;
                        else if (dist > r + WALL_BAND) v = rock;
                        else
                        {
                            v = ShaftCell(d, l, dist, a, r, dist > r + STEP_RECESS + 1f ? 0f : Relief(seed, d, a), turnsRow, pitchRow);
                        }
                        if (v == 255)
                        {
                            float fx = ((x0 + x) & 31) / 32f, gx6 = ((x0 + x) & 63) / 64f;
                            float n1 = Tri(work, 0, fx, fy, fz), n2 = Tri(work, 8, fx, fy, fz), n3 = Tri(work, 16, gx6, gy6, gz6);
                            v = CaveAir(n1, n2, n3, 1f - (dist - r) / WALL_BAND, d) ? MineGen.AIR : rock;
                        }
                        out16[x + z * CS + y * CS * CS] = v;
                    }
                }
            }
            // 4) 上が空気の岩は層の床に、空気に面した岩に鉱石の塊
            for (int y = 0; y < CS; y++)
            {
                int d = DepthOfY(y0 + y); if (d < 0) continue;
                int l = LayerOf(d); byte rock = RockOf(l), floor = FloorOf(l);
                for (int z = 0; z < CS; z++) for (int x = 0; x < CS; x++)
                {
                    int i = x + z * CS + y * CS * CS;
                    if (out16[i] != rock) continue;
                    bool airUp = y < CS - 1 && out16[i + CS * CS] == MineGen.AIR;
                    bool airSide = (x > 0 && out16[i - 1] == MineGen.AIR) || (x < CS - 1 && out16[i + 1] == MineGen.AIR) || (z > 0 && out16[i - CS] == MineGen.AIR) || (z < CS - 1 && out16[i + CS] == MineGen.AIR);
                    if (airUp) out16[i] = floor;
                    if (airUp || airSide)
                    {
                        float h = Hash(seed ^ 0x0E5, x0 + x, y0 + y, z0 + z);
                        if (h * 1000f < OrePerMille(l)) out16[i] = OreOf(l, (int)(Hash(seed ^ 0x0E6, x0 + x, y0 + y, z0 + z) * 100f));
                    }
                }
            }
            return 2;
        }

        /// <summary>1 マスだけ調べる（遅い。確かめ・地図用。床と鉱石の仕上げは無し：岩・空気・坂だけ）。GenChunk と同じ形になる。</summary>
        public static byte ShapeAt(int seed, int x, int y, int z)
        {
            int d = DepthOfY(y);
            if (d < 0) return MineGen.AIR;
            int l = LayerOf(d); byte rock = RockOf(l);
            float dx = x + 0.5f - CENTER, dz = z + 0.5f - CENTER;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            float a = Mathf.Atan2(dz, dx); if (a < 0f) a += 2f * Mathf.PI;
            float r = ChunkRadius(seed, y, a);
            if (dist > r + WALL_BAND) return rock;
            byte sc = ShaftCell(d, l, dist, a, r, dist > r + STEP_RECESS + 1f ? 0f : Relief(seed, d, a), RampTurns(d), RampPitchAt(d));
            if (sc != 255) return sc;
            float[] w = new float[24];
            Corners(w, 0, seed ^ 0x5A17, x >> 5, y >> 5, z >> 5);
            Corners(w, 8, seed ^ 0x6B29, x >> 5, y >> 5, z >> 5);
            Corners(w, 16, seed ^ 0x7C3B, x >> 6, y >> 6, z >> 6);
            float fx = (x & 31) / 32f, fy = (y & 31) / 32f, fz = (z & 31) / 32f;
            float n1 = Tri(w, 0, fx, fy, fz), n2 = Tri(w, 8, fx, fy, fz), n3 = Tri(w, 16, (x & 63) / 64f, (y & 63) / 64f, (z & 63) / 64f);
            return CaveAir(n1, n2, n3, 1f - (dist - r) / WALL_BAND, d) ? MineGen.AIR : rock;
        }

        static void Corners(float[] w, int o, int seed, int gx, int gy, int gz)
        {
            for (int k = 0; k < 8; k++) w[o + k] = Hash(seed, gx + (k & 1), gy + ((k >> 2) & 1), gz + ((k >> 1) & 1));
        }

        /// <summary>角 8 つ（k = x + z*2 + y*4）の補間。なめらかに（smoothstep）。</summary>
        static float Tri(float[] w, int o, float fx, float fy, float fz)
        {
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
            float a = w[o] + (w[o + 1] - w[o]) * fx, b = w[o + 2] + (w[o + 3] - w[o + 2]) * fx;
            float c = w[o + 4] + (w[o + 5] - w[o + 4]) * fx, e = w[o + 6] + (w[o + 7] - w[o + 6]) * fx;
            float lo = a + (b - a) * fz, hi = c + (e - c) * fz;
            return lo + (hi - lo) * fy;
        }

        /// <summary>
        /// 洞窟か。トンネル：2 つのノイズがどちらも真ん中（0.5）近く（2 つの面が交わる線 → 曲がりくねる管）。
        /// 空洞：大きい格子のノイズが高い所。壁に近い（near → 1）ほど開きやすく、地表すぐは開けない。
        /// </summary>
        public static bool CaveAir(float n1, float n2, float n3, float near, int d)
        {
            if (d < 24) return false;
            float w = 0.045f + 0.03f * near;
            if (Mathf.Abs(n1 - 0.5f) < w && Mathf.Abs(n2 - 0.5f) < w) return true;
            return n3 > 0.80f - 0.08f * near;
        }

        public static void Fill(byte[] b, byte v)
        {
            b[0] = v;
            int n = 1;
            while (n < b.Length) { int c = n < b.Length - n ? n : b.Length - n; System.Array.Copy(b, 0, b, n, c); n += c; }
        }

        /// <summary>らせんの坂の上の、深さ d に一番近い立てる位置（世界のブロック座標 x, y, z を out3 に）。降り口・野営地の置き場所。</summary>
        public static void RampPoint(int seed, float d, float angle, int[] out3)
        {
            float r = ShaftRadius(seed, d, angle) - RAMP_WIDTH * 0.5f;
            out3[0] = CENTER + Mathf.RoundToInt(Mathf.Cos(angle) * r);
            out3[2] = CENTER + Mathf.RoundToInt(Mathf.Sin(angle) * r);
            out3[1] = WORLD_H - 1 - Mathf.RoundToInt(d);
        }
    }
}
