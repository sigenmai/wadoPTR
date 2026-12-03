using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 鉱山のロケーション：生成物（設計書「2. 鉱山」の生成物、小と中の 10 種）と、層ごとの雰囲気。Static only (UdonSharp-safe)。
    ///
    /// 洞窟を掘ったあと（鉱石の前）に呼ぶ。ブロックを書き換え、置く小物（専用モデル）を Props に書く：
    ///   props[i*5 + 0] = モデルの番号（MODEL_*）、1..3 = 位置 x, y, z（ブロック単位 × 16、整数）、4 = 向き 0..3
    /// 小物は Unity 側でモデルごとに数を決めて用意しておき、置き直す（MineWorld）。
    /// 大きさごとの数の上限と「枠」の予算（小 1・中 2、★1 で 30）を守って、ランダムに置く。同じ種なら全員同じ。
    /// </summary>
    public class MineDeco : UdonSharp.UdonSharpBehaviour
    {
        // ---- 小物のモデル（tools/props/models.py の名前と同じ順。Unity の用意する数も MaxOf で）----
        public const int MODEL_SUPPORT = 0, MODEL_WALL_LANTERN = 1, MODEL_LOOT_CHEST = 2, MODEL_MUSHROOM_BIG = 3, MODEL_MUSHROOM_SMALL = 4,
                         MODEL_CRYSTAL_TEAL = 5, MODEL_CRYSTAL_TEAL_BIG = 6, MODEL_CRYSTAL_RED = 7, MODEL_CRYSTAL_PURPLE = 8, MODEL_CRYSTAL_PURPLE_BIG = 9,
                         MODEL_COBWEB = 10, MODEL_EGG_SACS = 11, MODEL_STALACTITE = 12, MODEL_STALAGMITE = 13, MODEL_ALTAR = 14,
                         MODEL_VAULT_DOOR = 15, MODEL_RAIL = 16, MODEL_BEDROLL = 17, MODEL_GLOW_MOSS = 18, MODEL_CAMPFIRE = 19,
                         MODEL_CRATES = 20, MODEL_BARREL = 21, MODEL_MINECART = 22, MODEL_SACKS = 23,
                         MODEL_STATUE = 24, MODEL_BRAZIER = 25, MODEL_BANNER = 26, MODEL_THRONE = 27, MODEL_COCOON = 28,
                         MODEL_ANVIL = 29, MODEL_COFFIN = 30, MODEL_ROPE_POST = 31;
        public const int MODELS = 32;
        public const int MAX_PROPS = 600 * MineGen.AREA;
        public const int CENTERS_LEN = MAX_CENTERS * 4 + 1;   // PlaceStructures の centers の長さ（MAX_CENTERS×4 ＋ 数）
        public const int PROP_STRIDE = 5;

        public static string ModelName(int m)
        {
            switch (m)
            {
                case 0: return "mine_support"; case 1: return "wall_lantern"; case 2: return "loot_chest"; case 3: return "glow_mushroom_big";
                case 4: return "glow_mushroom_small"; case 5: return "crystal_teal"; case 6: return "crystal_teal_big"; case 7: return "crystal_red";
                case 8: return "crystal_purple"; case 9: return "crystal_purple_big"; case 10: return "cobweb"; case 11: return "egg_sacs";
                case 12: return "stalactite"; case 13: return "stalagmite"; case 14: return "altar"; case 15: return "vault_door";
                case 16: return "mine_rail"; case 17: return "bedroll"; case 18: return "glow_moss"; case 19: return "campfire_set";
                case 20: return "crate_stack"; case 21: return "barrel"; case 22: return "minecart_gold"; case 23: return "sack_pile";
                case 24: return "guardian_statue"; case 25: return "brazier"; case 26: return "empire_banner"; case 27: return "throne";
                case 28: return "cocoon"; case 29: return "anvil"; case 30: return "coffin"; case 31: return "rope_post";
            }
            return "";
        }

        /// <summary>モデルごとに用意する数の上限（Unity のプール）。</summary>
        public static int MaxOf(int m)
        {
            switch (m)
            {
                case MODEL_SUPPORT: return 120; case MODEL_WALL_LANTERN: return 130; case MODEL_RAIL: return 120;   // ランタンは大階段の分（約 40）を足して多め
                case MODEL_STALACTITE: case MODEL_STALAGMITE: return 120; case MODEL_COBWEB: return 90;
                case MODEL_MUSHROOM_SMALL: case MODEL_GLOW_MOSS: return 90;
                case MODEL_CRYSTAL_TEAL: case MODEL_CRYSTAL_RED: case MODEL_CRYSTAL_PURPLE: return 90;
                case MODEL_BRAZIER: return 48; case MODEL_COFFIN: return 36; case MODEL_COCOON: return 30; case MODEL_STATUE: return 24;
                case MODEL_BANNER: return 24; case MODEL_ROPE_POST: return 18; case MODEL_ANVIL: return 12; case MODEL_THRONE: return 6;
                case MODEL_LOOT_CHEST: return 72;
            }
            return 36;
        }

        // ---- 生成物（小 S・中 M）----
        public const int ST_CAMP = 0, ST_OLD_CART = 1, ST_ORE_PILLAR = 2, ST_VAULT = 3, ST_SHAFT = 4, ST_MUSHROOM = 5, ST_WEBS = 6, ST_GEODE = 7, ST_ALTAR = 8, ST_SPRING = 9,
                         // 特大
                         ST_EMPIRE = 10, ST_TEMPLE = 11, ST_SPIDER_NEST = 12, ST_CATHEDRAL = 13, ST_SUNKEN = 14,
                         // 大
                         ST_FORGE = 15, ST_LAVAFALL = 16, ST_BONES = 17, ST_CATACOMB = 18, ST_FORTRESS = 19, ST_CANYON = 20,
                         // イベントのときだけ（ランダムには出ない）
                         ST_NUSHI_DEN = 21;
        public const int STRUCTURES = 22;
        public const int RANDOM_STRUCTURES = 21;   // ランダムに出る生成物の数（ST_NUSHI_DEN より前）
        public const int SIZE_SMALL = 0, SIZE_MEDIUM = 1, SIZE_LARGE = 2, SIZE_HUGE = 3;

        public static int SizeOf(int st)
        {
            if (st >= ST_EMPIRE && st <= ST_SUNKEN) return SIZE_HUGE;
            if (st == ST_NUSHI_DEN) return SIZE_MEDIUM;
            if (st >= ST_FORGE) return SIZE_LARGE;
            return st == ST_CAMP || st == ST_VAULT || st == ST_SHAFT || st == ST_MUSHROOM || st == ST_GEODE || st == ST_ALTAR ? SIZE_MEDIUM : SIZE_SMALL;
        }
        public static bool IsMedium(int st) { return SizeOf(st) == SIZE_MEDIUM; }
        /// <summary>置くときの「枠」（小 1・中 2・大 4・特大 8）。</summary>
        public static int Cost(int st) { int z = SizeOf(st); return z == SIZE_HUGE ? 8 : z == SIZE_LARGE ? 4 : z == SIZE_MEDIUM ? 2 : 1; }
        public static int MaxEach(int st) { int z = SizeOf(st); return z == SIZE_HUGE ? 1 : z == SIZE_LARGE ? 1 + MineGen.AREA : z == SIZE_MEDIUM ? 3 * MineGen.AREA : 6 * MineGen.AREA; }
        public const int MAX_SMALL = 25 * MineGen.AREA, MAX_MEDIUM = 10 * MineGen.AREA, MAX_LARGE = 3 * MineGen.AREA, MAX_HUGE = 2;
        public static int Budget(int rank) { return 44 + 6 * (rank - 1); }   // 枠（小 1・中 2・大 4・特大 8）。合わせて 30 個ほど
        public const int KINDS_PER_RUN = 8;   // その回に出る種類の数（全 22 種から）
        /// <summary>特大が出る確率（%）。★1 で 25%、ランクごとに +15%。</summary>
        public static int HugeChance(int rank) { return 25 + 15 * (rank - 1); }

        /// <summary>生成物のレア度（0 コモン〜4 レジェンド）。大と特大を選ぶ重みに使う（RunRules.RarityWeight）。</summary>
        public static int Rarity(int st)
        {
            switch (st)
            {
                case ST_EMPIRE: case ST_CATHEDRAL: case ST_NUSHI_DEN: return 4;
                case ST_TEMPLE: case ST_SPIDER_NEST: case ST_FORTRESS: return 3;
                case ST_SUNKEN: case ST_FORGE: case ST_BONES: case ST_VAULT: return 2;
                case ST_LAVAFALL: case ST_CATACOMB: case ST_CANYON: case ST_MUSHROOM: case ST_GEODE: case ST_ALTAR: case ST_SPRING: return 1;
            }
            return 0;
        }

        /// <summary>横の半径（重なりの判定）と高さ（床から天井まで）。</summary>
        public static int Radius(int st)
        {
            switch (st)
            {
                case ST_EMPIRE: return 17; case ST_TEMPLE: return 16; case ST_SPIDER_NEST: return 14; case ST_CATHEDRAL: return 22; case ST_SUNKEN: return 15;
                case ST_FORGE: return 8; case ST_LAVAFALL: return 10; case ST_BONES: return 12; case ST_CATACOMB: return 12; case ST_FORTRESS: return 12; case ST_CANYON: return 14;
                case ST_SHAFT: return 9; case ST_OLD_CART: return 5; case ST_NUSHI_DEN: return 8;
            }
            return IsMedium(st) ? 5 : 3;
        }
        public static int Height(int st)
        {
            switch (st)
            {
                case ST_EMPIRE: return 25; case ST_TEMPLE: return 13; case ST_SPIDER_NEST: return 20; case ST_CATHEDRAL: return 24; case ST_SUNKEN: return 12;
                case ST_FORGE: return 8; case ST_LAVAFALL: return 16; case ST_BONES: return 11; case ST_CATACOMB: return 14; case ST_FORTRESS: return 12; case ST_CANYON: return 24;
            }
            return 6;
        }

        /// <summary>床より下へ掘り下げる深さ（大坑・墓地の谷）。</summary>
        public static int Below(int st) { return st == ST_CANYON ? 16 : st == ST_CATACOMB ? 10 : st == ST_CATHEDRAL ? 8 : 1; }

        /// <summary>出る層の範囲（深さの最小・最大の層番号 0..3）。</summary>
        public static int MinLayer(int st)
        {
            switch (st)
            {
                case ST_MUSHROOM: case ST_SPRING: case ST_WEBS: case ST_GEODE: case ST_TEMPLE: case ST_SPIDER_NEST: case ST_SUNKEN: case ST_BONES: return 1;
                case ST_ALTAR: case ST_EMPIRE: case ST_FORGE: case ST_LAVAFALL: case ST_FORTRESS: return 2;
                case ST_CATHEDRAL: case ST_NUSHI_DEN: return 3;
            }
            return 0;
        }
        public static int MaxLayer(int st)
        {
            switch (st)
            {
                case ST_CAMP: case ST_SHAFT: case ST_MUSHROOM: case ST_SPRING: case ST_SUNKEN: case ST_CATACOMB: return 1;
                case ST_WEBS: case ST_OLD_CART: case ST_TEMPLE: case ST_SPIDER_NEST: case ST_FORGE: case ST_LAVAFALL: case ST_BONES: return 2;
            }
            return 3;
        }

        public static string StructureName(int st)
        {
            switch (st)
            {
                case 0: return "坑夫の休憩所"; case 1: return "古いトロッコ"; case 2: return "鉱石の柱"; case 3: return "宝物庫"; case 4: return "廃坑の坑道";
                case 5: return "光るキノコの森"; case 6: return "クモの巣だまり"; case 7: return "結晶の晶洞"; case 8: return "祭壇の間"; case 9: return "光る苔の泉";
                case 10: return "地下帝国の都"; case 11: return "古代寺院"; case 12: return "巨大クモの巣窟"; case 13: return "深淵の古都"; case 14: return "沈んだ地底村";
                case 15: return "鍛冶場の跡"; case 16: return "溶岩の滝の大空洞"; case 17: return "巨大な骨の谷"; case 18: return "地下墓地"; case 19: return "地底の砦";
                case 20: return "吊り橋の大峡谷"; case 21: return "ハンターの寝床";
            }
            return "";
        }

        // ---- 小物の書き込み ----
        /// <summary>小物を 1 つ足す（位置はブロック単位。count[0] が今の数）。上限なら足さない。</summary>
        public static void AddProp(int[] props, int[] count, int model, float x, float y, float z, int rot)
        {
            int n = count[0];
            if (n >= MAX_PROPS) return;
            int have = 0;
            for (int i = 0; i < n; i++) if (props[i * PROP_STRIDE] == model) have++;
            if (have >= MaxOf(model)) return;
            props[n * PROP_STRIDE] = model;
            props[n * PROP_STRIDE + 1] = Mathf.RoundToInt(x * 16f); props[n * PROP_STRIDE + 2] = Mathf.RoundToInt(y * 16f); props[n * PROP_STRIDE + 3] = Mathf.RoundToInt(z * 16f);
            props[n * PROP_STRIDE + 4] = rot & 3;
            count[0] = n + 1;
        }

        // ---- ブロックの道具 ----
        public static int YForLayer(int[] rng, int layer)
        {
            int dTop = layer * 32 + 4, dBot = layer * 32 + 28;
            int depth = dTop + MineGen.Range(rng, dBot - dTop);
            int y = MineGen.SY - 1 - depth;
            if (y < 4) y = 4; if (y > MineGen.SY - 10) y = MineGen.SY - 10;
            return y;
        }

        static int LayerOfY(int y) { int d = MineGen.DepthOf(y) / 32; return d > 3 ? 3 : d; }

        public static void FillBox(byte[] b, int x0, int y0, int z0, int x1, int y1, int z1, byte v)
        {
            for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                if (MineGen.Inside(x, y, z) && !MineGen.IsBorder(x, y, z)) b[MineGen.Index(x, y, z)] = v;
        }

        // 向き rot（0:+z, 1:+x, 2:-z, 3:-x）。データの rot_xz と同じ回り方
        public static int DX(int d) { return d == 1 ? 1 : (d == 3 ? -1 : 0); }
        public static int DZ(int d) { return d == 0 ? 1 : (d == 2 ? -1 : 0); }

        /// <summary>足元の高さから 3 段が壁になっている向き（なければ -1）。壁掛けの物に使う。</summary>
        static int WallDir(byte[] b, int x, int y, int z)
        {
            for (int d = 0; d < 4; d++)
                if (Solid(b, x + DX(d), y, z + DZ(d)) && Solid(b, x + DX(d), y + 1, z + DZ(d)) && Solid(b, x + DX(d), y + 2, z + DZ(d))) return d;
            return -1;
        }

        /// <summary>入口の大階段の壁にランタン（6 マスおき、交互の壁）と、曲がり角に支え木。階段の中の、前に置いた小物は取り除く。</summary>
/// <summary>
        /// 危ない所のそばに高い鉱脈（リスクの近くにリターン）：溶岩の滝・鍛冶場の跡・クモの巣窟・ハンターの寝床・地下墓地・大峡谷のまわりの壁に、
        /// その深さの良い鉱石を混ぜる。乱数の並びを変えないように、場所から決まる値を使う（GenerateAll と MineWorld で同じになる）。
        /// </summary>
        public static int DangerVeins(byte[] b, int[] centers)
        {
            if (centers == null) return 0;
            int n = centers[MAX_CENTERS * 4], made = 0;
            for (int i = 0; i < n; i++)
            {
                int st = centers[i * 4], cx = centers[i * 4 + 1], fy = centers[i * 4 + 2], cz = centers[i * 4 + 3];
                if (st != ST_LAVAFALL && st != ST_FORGE && st != ST_SPIDER_NEST && st != ST_NUSHI_DEN && st != ST_CATACOMB && st != ST_CANYON) continue;
                int r = Radius(st) + 4;
                for (int k = 0; k < 160; k++)
                {
                    int h = ((cx * 73856093) ^ (cz * 19349663) ^ (fy * 83492791) ^ (k * -1640531535) ^ (st * 40503)) & 0x7FFFFFFF;   // Udon は uint の計算が使えない
                    h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                    int x = cx - r + h % (r * 2 + 1), z = cz - r + (h >> 8) % (r * 2 + 1), y = fy - 2 + (h >> 16) % 9;
                    if (!MineGen.Inside(x, y, z) || MineGen.IsBorder(x, y, z)) continue;
                    int bl = b[MineGen.Index(x, y, z)];
                    if (bl != MineGen.STONE && bl != MineGen.HARDSTONE && bl != MineGen.BLACKROCK && bl != MineGen.DIRT) continue;
                    if (!NextToAir(b, x, y, z)) continue;   // 見える壁だけ
                    b[MineGen.Index(x, y, z)] = (byte)RichOre(y, (h >> 24) & 0xFF);
                    made++;
                }
            }
            return made;
        }

        static bool NextToAir(byte[] b, int x, int y, int z)
        {
            return Air(b, x + 1, y, z) || Air(b, x - 1, y, z) || Air(b, x, y + 1, z) || Air(b, x, y - 1, z) || Air(b, x, y, z + 1) || Air(b, x, y, z - 1);
        }

        static bool Air(byte[] b, int x, int y, int z) { return MineGen.Inside(x, y, z) && b[MineGen.Index(x, y, z)] == MineGen.AIR; }

        /// <summary>危ない所の鉱脈：その深さで一番いい鉱石の組（浅い所は鉄と銀、中ほどは金と青緑、深い所は赤い結晶とダイヤ）。</summary>
        public static int RichOre(int y, int r)
        {
            float depth = 1f - y / (float)MineGen.SY;
            if (depth < 0.3f) return r < 128 ? MineGen.IRON : MineGen.SILVER;
            if (depth < 0.6f) return r < 140 ? MineGen.GOLD : MineGen.TEAL;
            return r < 150 ? MineGen.RED : MineGen.DIAMOND;
        }

        public const int MAX_PILLARS = 6;          // 崩れる柱（4 つずつ：x, z（2×2 の角）, 床の y, 天井の y）
        public const int PILLAR_COLLAPSE = 3;      // 柱のブロックをこれだけ掘ると天井が崩れる（その 1 つ前できしむ）
        public const int GIANT_ORES = 3;           // 巨大な鉱石のかたまり（3×3×3。仲間といっしょに叩くと速い）

        /// <summary>
        /// 崩れる柱：高い天井（5〜14）の部屋の床から天井まで、2×2 の柱を立てる。半分くらいが良い鉱石。
        /// 掘ると鉱石は多いが、PILLAR_COLLAPSE 個で天井が崩れる（MineWorld）。乱数は種から（生成の順番に左右されない）。
        /// </summary>
        public static int Pillars(byte[] b, int seed, int[] outP)
        {
            int[] rng = new int[1];
            MineGen.Seed(rng, seed * 97 + 13);
            int[] p = new int[3];
            int n = 0;
            for (int t = 0; t < 200 && n < MAX_PILLARS; t++)
            {
                if (!FindFloor(b, rng, 1 + MineGen.Range(rng, 3), p)) continue;
                int x = p[0], y = p[1], z = p[2];
                int h = 0;
                while (h < 16 && !Solid(b, x, y + h, z)) h++;
                if (h < 5 || h > 14) continue;
                bool ok = true;
                for (int dx = -2; dx <= 3 && ok; dx++)
                    for (int dz = -2; dz <= 3 && ok; dz++)
                    {
                        if (!Solid(b, x + dx, y - 1, z + dz)) ok = false;                                    // 床が平ら
                        for (int k = 0; k < 4 && ok; k++) if (Solid(b, x + dx, y + k, z + dz)) ok = false;   // まわりが空いている
                    }
                if (!ok || OnStairs(x, y, z)) continue;
                for (int i = 0; i < n; i++) { int ex = outP[i * 4] - x, ez = outP[i * 4 + 1] - z; if (ex * ex + ez * ez < 400) ok = false; }
                if (!ok) continue;
                int top = y + h;
                for (int dx = 0; dx < 2; dx++)
                    for (int dz = 0; dz < 2; dz++)
                        for (int yy = y; yy < top; yy++)
                        {
                            if (Solid(b, x + dx, yy, z + dz)) continue;
                            int r = (int)(PropMath.Hash01(seed, x + dx, yy, z + dz, 77) * 256f);
                            b[MineGen.Index(x + dx, yy, z + dz)] = r < 120 ? (byte)RichOre(yy, r * 2) : MineGen.STONE;
                        }
                outP[n * 4] = x; outP[n * 4 + 1] = z; outP[n * 4 + 2] = y; outP[n * 4 + 3] = top;
                n++;
            }
            return n;
        }

        /// <summary>崩れる柱の番号（その場所が柱の中でなければ -1）。</summary>
        public static int PillarAt(int[] pillars, int n, int x, int y, int z)
        {
            for (int i = 0; i < n; i++)
            {
                int px = pillars[i * 4], pz = pillars[i * 4 + 1];
                if (x >= px && x < px + 2 && z >= pz && z < pz + 2 && y >= pillars[i * 4 + 2] && y < pillars[i * 4 + 3]) return i;
            }
            return -1;
        }

        /// <summary>
        /// 巨大な鉱石：深い部屋の床に 3×3×3 の鉱石のかたまり（外はその深さの良い鉱石、芯はダイヤ）。
        /// 一人では時間がかかるが、仲間と同じ所を叩くと速い（PlayerMiner の togetherMul）。
        /// </summary>
        public static int GiantOres(byte[] b, int seed)
        {
            int[] rng = new int[1];
            MineGen.Seed(rng, seed * 131 + 5);
            int[] p = new int[3];
            int n = 0;
            for (int t = 0; t < 200 && n < GIANT_ORES; t++)
            {
                if (!FindFloor(b, rng, 1 + MineGen.Range(rng, 3), p)) continue;
                int x = p[0] - 1, y = p[1], z = p[2] - 1;
                bool ok = true;
                for (int dx = -1; dx <= 3 && ok; dx++)
                    for (int dz = -1; dz <= 3 && ok; dz++)
                    {
                        if (!Solid(b, x + dx, y - 1, z + dz)) ok = false;
                        for (int k = 0; k < 4 && ok; k++) if (Solid(b, x + dx, y + k, z + dz)) ok = false;
                    }
                if (!ok || OnStairs(p[0], y, p[2])) continue;
                for (int dx = 0; dx < 3; dx++)
                    for (int dz = 0; dz < 3; dz++)
                        for (int dy = 0; dy < 3; dy++)
                        {
                            bool core = dx == 1 && dz == 1 && dy == 1;
                            int r = (int)(PropMath.Hash01(seed, x + dx, y + dy, z + dz, 91) * 256f);
                            b[MineGen.Index(x + dx, y + dy, z + dz)] = core ? MineGen.DIAMOND : (byte)RichOre(y + dy, r);
                        }
                n++;
            }
            return n;
        }

        public static void StairLights(byte[] b, int[] props, int[] count)
        {
            // 階段の空間に入ってしまった小物（つらら・石筍など）を消す
            int n = count[0], w = 0;
            for (int i = 0; i < n; i++)
            {
                int o = i * PROP_STRIDE;
                int px = props[o + 1] / 16, py = props[o + 2] / 16, pz = props[o + 3] / 16;
                bool inStair = px >= MineGen.STAIR_X0 && px <= MineGen.STAIR_X1 && pz >= MineGen.STAIR_Z0 && pz <= MineGen.STAIR_Z1;
                // 階段のまわりで、浮いた（下が空気）・埋まった（その場所がブロック）小物だけ捨てる
                bool hangs = props[o] == MODEL_STALACTITE;   // つららは天井のブロックの高さに置く（天井から下がる）
                bool bad = hangs ? (!Solid(b, px, py, pz) || Solid(b, px, py - 1, pz))   // 天井が消えた・下まで埋まった
                                 : (Solid(b, px, py, pz) || !Solid(b, px, py - 1, pz));  // 埋まった・浮いた
                if (inStair && bad) continue;
                if (inStair && hangs && (OnStairs(px, py - 1, pz) || OnStairs(px, py - 2, pz) || OnStairs(px, py - 3, pz))) continue;   // 階段の上に低く下がるつらら（頭に当たる）
                if (inStair && props[o] != MODEL_WALL_LANTERN && OnStairs(px, py, pz)) continue;   // 通り道の中の小物（通り抜けてしまう）
                if (w != i) for (int k = 0; k < PROP_STRIDE; k++) props[w * PROP_STRIDE + k] = props[o + k];
                w++;
            }
            count[0] = w;
            int x = MineGen.ENTRY_X, z = MineGen.ENTRY_Z + MineGen.ENTRY_HALF + 1, fy = MineGen.ENTRY_FLOOR_Y - 1, s = 0;
            for (int leg = 0; leg < MineGen.STAIR_LEGS; leg++)
            {
                int dx = MineGen.StairDX(leg), dz = MineGen.StairDZ(leg);
                for (int k = 0; k < MineGen.STAIR_LEG; k++)
                {
                    if (leg > 0 || k > 0) { x += dx; z += dz; }
                    if (k % 6 == 3)
                    {
                        int side = ((k / 6) & 1) == 0 ? 1 : -1;
                        int sx = x + (dz != 0 ? side : 0), sz = z + (dx != 0 ? side : 0);
                        int d = WallDir(b, sx, fy + 1, sz);
                        if (d >= 0) AddProp(props, count, MODEL_WALL_LANTERN, sx + 0.5f, fy + 1, sz + 0.5f, d);
                    }
                    if (!(k == 0 && leg > 0)) { s++; if ((s & 1) == 0) fy--; }
                }
            }
        }

        /// <summary>泉・キノコの森の床（苔の円）の下が、あとで掘られて空いていたら石で埋める（床が宙に浮かないように。最大 6 段）。</summary>
        public static void SupportFloors(byte[] b, int[] centers)
        {
            if (centers == null) return;
            int n = centers[MAX_CENTERS * 4];
            for (int i = 0; i < n; i++)
            {
                int st = centers[i * 4], cx = centers[i * 4 + 1], fy = centers[i * 4 + 2], cz = centers[i * 4 + 3];
                if (st != ST_SPRING && st != ST_MUSHROOM) continue;
                int r = st == ST_MUSHROOM ? 5 : 3;
                for (int z = cz - r; z <= cz + r; z++) for (int x = cx - r; x <= cx + r; x++)
                {
                    if ((x - cx) * (x - cx) + (z - cz) * (z - cz) > r * r) continue;
                    if (!Solid(b, x, fy - 1, z)) continue;   // 床そのものが無い所はそのまま
                    int ground = -1;                          // 下のすき間が 2 段以下（人が通れない薄いすき間）のときだけ埋める。通れる坑道はふさがない
                    for (int y = fy - 2; y >= fy - 4 && y > 1; y--) if (Solid(b, x, y, z)) { ground = y; break; }
                    if (ground < 0) continue;
                    for (int y = fy - 2; y > ground; y--) if (MineGen.Inside(x, y, z) && !MineGen.IsBorder(x, y, z)) b[MineGen.Index(x, y, z)] = MineGen.STONE;
                }
            }
        }

        /// <summary>(x, y, z) が大階段の通り道（踏み板の上 1〜4 段、幅 3）の中か。</summary>
        public static bool OnStairs(int px, int py, int pz)
        {
            if (px < MineGen.STAIR_X0 || px > MineGen.STAIR_X1 || pz < MineGen.STAIR_Z0 || pz > MineGen.STAIR_Z1) return false;
            int x = MineGen.ENTRY_X, z = MineGen.ENTRY_Z + MineGen.ENTRY_HALF + 1, fy = MineGen.ENTRY_FLOOR_Y - 1, s = 0;
            for (int leg = 0; leg < MineGen.STAIR_LEGS; leg++)
            {
                int dx = MineGen.StairDX(leg), dz = MineGen.StairDZ(leg);
                for (int k = 0; k < MineGen.STAIR_LEG; k++)
                {
                    if (leg > 0 || k > 0) { x += dx; z += dz; }
                    if (px >= x - 1 && px <= x + 1 && pz >= z - 1 && pz <= z + 1 && py > fy && py <= fy + 4) return true;
                    if (!(k == 0 && leg > 0)) { s++; if ((s & 1) == 0) fy--; }
                }
            }
            return false;
        }

        public static bool Solid(byte[] b, int x, int y, int z) { return !MineGen.Inside(x, y, z) || b[MineGen.Index(x, y, z)] != MineGen.AIR; }

        /// <summary>床（下がブロックで、その上が空気）を探す。見つかれば out3 に (x, y=空気の高さ, z) と true。</summary>
        public static bool FindFloor(byte[] b, int[] rng, int layer, int[] out3)
        {
            for (int tries = 0; tries < 40; tries++)
            {
                int x = 3 + MineGen.Range(rng, MineGen.SX - 6), z = 3 + MineGen.Range(rng, MineGen.SZ - 6);
                int y = YForLayer(rng, layer);
                for (int k = 0; k < 12 && y > 2; k++, y--)
                {
                    if (!Solid(b, x, y, z) && Solid(b, x, y - 1, z) && !Solid(b, x, y + 1, z))
                    {
                        byte under = MineGen.Inside(x, y - 1, z) ? b[MineGen.Index(x, y - 1, z)] : MineGen.STONE;
                        if (under == MineGen.LAVA || under == MineGen.MAGMA || under == MineGen.WATER || under == MineGen.DEEP_WATER) break;   // 溶岩・水の上には置かない
                        out3[0] = x; out3[1] = y; out3[2] = z; return true;
                    }
                }
            }
            return false;
        }

        /// <summary>生成物の近く（横 7・縦 6 ブロック以内）か。centers は PlaceStructures が書いたもの（null なら近くなし）。</summary>
        public static bool NearStructure(int[] centers, int x, int y, int z)
        {
            if (centers == null) return false;
            int n = centers[MAX_CENTERS * 4];
            for (int i = 0; i < n; i++)
            {
                int st = centers[i * 4], r = Radius(st) + 2;
                int dx = x - centers[i * 4 + 1], dy = y - centers[i * 4 + 2], dz = z - centers[i * 4 + 3];
                if (dx * dx + dz * dz <= r * r && dy >= -6 && dy <= Height(st) + 2) return true;
            }
            return false;
        }

        static bool FloorAway(byte[] b, int[] rng, int layer, int[] p, int[] centers)
        {
            return FindFloor(b, rng, layer, p) && !NearStructure(centers, p[0], p[1], p[2]);
        }

        static bool CeilingAway(byte[] b, int[] rng, int layer, int[] p, int[] centers)
        {
            return FindCeiling(b, rng, layer, p) && !NearStructure(centers, p[0], p[1], p[2]);
        }

        /// <summary>天井（上がブロックで、その下が空気）を探す。out3 の y は天井のブロックの下の面の高さ。</summary>
        public static bool FindCeiling(byte[] b, int[] rng, int layer, int[] out3)
        {
            for (int tries = 0; tries < 40; tries++)
            {
                int x = 3 + MineGen.Range(rng, MineGen.SX - 6), z = 3 + MineGen.Range(rng, MineGen.SZ - 6);
                int y = YForLayer(rng, layer);
                for (int k = 0; k < 12 && y < MineGen.SY - 3; k++, y++)
                {
                    if (!Solid(b, x, y, z) && Solid(b, x, y + 1, z) && !Solid(b, x, y - 1, z) && !Solid(b, x, y - 2, z)) { out3[0] = x; out3[1] = y + 1; out3[2] = z; return true; }
                }
            }
            return false;
        }

        /// <summary>部屋を掘る（床の高さ fy、w×h×d、外枠は残す）と、部屋から外の洞窟へつなぐ短い道。</summary>
        static void CarveRoom(byte[] b, int[] rng, int cx, int fy, int cz, int hw, int h, int hd)
        {
            for (int y = fy; y < fy + h; y++) for (int z = cz - hd; z <= cz + hd; z++) for (int x = cx - hw; x <= cx + hw; x++)
                if (MineGen.Inside(x, y, z) && !MineGen.IsBorder(x, y, z)) b[MineGen.Index(x, y, z)] = MineGen.AIR;
            // つなぐ道：4 方向のどれかへまっすぐ 10 ブロック（途中で洞窟に当たればそこまで）
            int dir = MineGen.Range(rng, 4);
            int dx = dir == 0 ? 1 : dir == 1 ? -1 : 0, dz = dir == 2 ? 1 : dir == 3 ? -1 : 0;
            int px = cx + dx * (hw + 1), pz = cz + dz * (hd + 1);
            for (int k = 0; k < 12; k++)
            {
                MineGen.CarveSphere(b, px + 0.5f, fy + 1.2f, pz + 0.5f, 1.4f);
                px += dx; pz += dz;
            }
        }

        // ---- 生成物 ----
        public const int MAX_CENTERS = 40 * MineGen.AREA;

        /// <summary>
        /// 生成物を置く。outPlaced[st] に種類ごとの数、centers（任意）に置いた場所 (種類, x, 床の y, z) を 4 つずつ（最大 MAX_CENTERS 個、centers[0..] の後に数は count[1]）。
        /// </summary>
        public static void PlaceStructures(byte[] b, int[] rng, int rank, int[] props, int[] count, int[] outPlaced)
        {
            PlaceStructures(b, rng, rank, props, count, outPlaced, null);
        }

        public static void PlaceStructures(byte[] b, int[] rng, int rank, int[] props, int[] count, int[] outPlaced, int[] centers)
        {
            if (centers == null) centers = new int[CENTERS_LEN];
            centers[MAX_CENTERS * 4] = 0;
            int[] st3 = new int[3];   // [0] 残りの枠 [1] 中の数 [2] 小の数
            st3[0] = Budget(rank);
            int[] each = new int[STRUCTURES];
            int[] p3 = new int[3];
            for (int i = 0; i < STRUCTURES; i++) outPlaced[i] = 0;
            // その回に出る種類を選ぶ（毎回全部は入れない）：KINDS_PER_RUN 種だけ。ランクが高いほどレアが選ばれやすい
            int[] allowed = new int[STRUCTURES];
            int kinds = 0;
            for (int guard = 0; guard < 200 && kinds < KINDS_PER_RUN; guard++)
            {
                int st = guard % 4 == 0 ? ST_EMPIRE + MineGen.Range(rng, ST_SUNKEN - ST_EMPIRE + 1)   // 特大は 5 種から同じ割合で（伝説級も出る。出るかは HugeChance）
                       : PickWeighted(rng, rank, guard % 4 == 1 ? SIZE_LARGE : guard % 4 == 2 ? SIZE_MEDIUM : SIZE_SMALL);
                if (allowed[st] == 0) { allowed[st] = 1; kinds++; }
            }
            st3[0] = Budget(rank);
            // 特大 → 大 → 中と小 の順に、空いている所にだけ置く
            // 特大：広い鉱山なので 2 回まで（2 つ目は半分の確率、同じ種類は出ない）
            for (int h = 0; h < MAX_HUGE; h++)
            {
                if (MineGen.Range(rng, 100) >= HugeChance(rank) / (h + 1)) continue;
                int st = PickAllowed(rng, rank, SIZE_HUGE, allowed);
                if (st < 0) break;
                for (int t = 0; t < 14; t++) if (TryPlace(st, b, rng, rank, props, count, outPlaced, centers, each, st3, p3)) break;
            }
            int large = 2 + MineGen.Range(rng, 2) + (rank >= 3 ? 1 : 0), largePlaced = 0;   // 大は 2〜4 個
            for (int k = 0; k < large * 3 && largePlaced < large && largePlaced < MAX_LARGE; k++)
            {
                int st = PickAllowed(rng, rank, SIZE_LARGE, allowed);
                if (st < 0) break;
                for (int t = 0; t < 8; t++) if (TryPlace(st, b, rng, rank, props, count, outPlaced, centers, each, st3, p3)) { largePlaced++; break; }
            }
            for (int guard = 0; guard < 90 * MineGen.AREA && st3[0] > 0; guard++)
            {
                int st = MineGen.Range(rng, ST_SPRING + 1);
                if (allowed[st] == 0) continue;
                TryPlace(st, b, rng, rank, props, count, outPlaced, centers, each, st3, p3);
            }
        }

        /// <summary>その回に選んだ種類（allowed）の中から、大きさ size の物を重みで 1 つ（無ければ -1）。</summary>
        static int PickAllowed(int[] rng, int rank, int size, int[] allowed)
        {
            int total = 0;
            for (int st = 0; st < RANDOM_STRUCTURES; st++) if (allowed[st] != 0 && SizeOf(st) == size) total += RunRules.RarityWeight(Rarity(st), rank);
            if (total <= 0) return -1;
            int r = MineGen.Range(rng, total);
            for (int st = 0; st < RANDOM_STRUCTURES; st++)
            {
                if (allowed[st] == 0 || SizeOf(st) != size) continue;
                r -= RunRules.RarityWeight(Rarity(st), rank);
                if (r < 0) return st;
            }
            return -1;
        }

        /// <summary>大きさ size の生成物を、レア度の重み（ランクが高いほどレアが出やすい）で 1 つ選ぶ。</summary>
        static int PickWeighted(int[] rng, int rank, int size)
        {
            int total = 0;
            for (int st = 0; st < RANDOM_STRUCTURES; st++) if (SizeOf(st) == size) total += RunRules.RarityWeight(Rarity(st), rank);
            int r = MineGen.Range(rng, total);
            for (int st = 0; st < RANDOM_STRUCTURES; st++)
            {
                if (SizeOf(st) != size) continue;
                r -= RunRules.RarityWeight(Rarity(st), rank);
                if (r < 0) return st;
            }
            return ST_CAMP;
        }

        static bool TryPlace(int st, byte[] b, int[] rng, int rank, int[] props, int[] count, int[] outPlaced, int[] centers, int[] each, int[] st3, int[] p3)
        {
            int size = SizeOf(st), cost = Cost(st);
            if (cost > st3[0] || each[st] >= MaxEach(st)) return false;
            if (size == SIZE_MEDIUM && st3[1] >= MAX_MEDIUM) return false;
            if (size == SIZE_SMALL && st3[2] >= MAX_SMALL) return false;
            int layer = MinLayer(st) + MineGen.Range(rng, MaxLayer(st) - MinLayer(st) + 1);
            int r = Radius(st), h = Height(st);
            int cx = r + 2 + MineGen.Range(rng, MineGen.SX - 2 * r - 4), cz = r + 2 + MineGen.Range(rng, MineGen.SZ - 2 * r - 4);
            if (r > 9) { cx = r + 1 + MineGen.Range(rng, MineGen.SX - 2 * r - 2); cz = r + 1 + MineGen.Range(rng, MineGen.SZ - 2 * r - 2); }
            int fy = YForLayer(rng, layer);
            if (size >= SIZE_LARGE)
            {
                if (fy + h > MineGen.SY - 14) fy = MineGen.SY - 14 - h;
                if (st == ST_CANYON && fy < 18) fy = 18;
                if (fy < 4) fy = 4;
            }
            // 入口の部屋のまわりには置かない
            // 入口の部屋と、そこから下りる階段（+z）のまわりには置かない（階段の下の端をふさぐと、入口から出られない）
            if (Mathf.Abs(cx - MineGen.ENTRY_X) < r + 8 && Mathf.Abs(cz - MineGen.ENTRY_Z) < r + 8 && fy + h > MineGen.SY - 22) return false;
            if (cx + r >= MineGen.STAIR_X0 && cx - r <= MineGen.STAIR_X1 && cz + r >= MineGen.STAIR_Z0 && cz - r <= MineGen.STAIR_Z1) return false;
            if (Overlaps(centers, st, cx, fy, cz)) return false;
            p3[0] = cx; p3[1] = fy; p3[2] = cz;                 // 場所を動かす生成物は p3 に本当の場所を書く
            if (!Stamp(st, b, rng, cx, fy, cz, layer, props, count, p3)) return false;
            each[st]++; outPlaced[st]++; st3[0] -= cost;
            if (size == SIZE_MEDIUM) st3[1]++; else if (size == SIZE_SMALL) st3[2]++;
            int n = centers[MAX_CENTERS * 4];
            if (n < MAX_CENTERS)
            {
                centers[n * 4] = st; centers[n * 4 + 1] = p3[0]; centers[n * 4 + 2] = p3[1]; centers[n * 4 + 3] = p3[2];
                centers[MAX_CENTERS * 4] = n + 1;
            }
            return true;
        }

        /// <summary>イベントの生成物（ハンターの寝床など）を 1 つ置く。置けたら true。</summary>
        public static bool PlaceSpecial(int st, byte[] b, int[] rng, int rank, int[] props, int[] count, int[] outPlaced, int[] centers)
        {
            int[] each = new int[STRUCTURES]; int[] st3 = new int[3]; st3[0] = 99; int[] p3 = new int[3];
            for (int t = 0; t < 30; t++) if (TryPlace(st, b, rng, rank, props, count, outPlaced, centers, each, st3, p3)) return true;
            return false;
        }

        /// <summary>もう置いた生成物と重なるか（横は半径の和、縦は高さの範囲）。</summary>
        public static bool Overlaps(int[] centers, int st, int cx, int fy, int cz)
        {
            int n = centers[MAX_CENTERS * 4];
            for (int i = 0; i < n; i++)
            {
                int o = centers[i * 4];
                int dx = cx - centers[i * 4 + 1], dz = cz - centers[i * 4 + 3], oy = centers[i * 4 + 2];
                int rr = Radius(st) + Radius(o) + 1;
                if (Mathf.Abs(dx) >= rr || Mathf.Abs(dz) >= rr) continue;
                int lo0 = fy - Below(st), hi0 = fy + Height(st);
                int lo1 = oy - Below(o), hi1 = oy + Height(o);
                if (lo0 <= hi1 && lo1 <= hi0) return true;
            }
            return false;
        }

        /// <summary>その場所がどの生成物の中か（一番近いもの。無ければ -1）。宝箱の中身や遺物の条件に使う。</summary>
        public static int StructureAt(int[] centers, int x, int y, int z)
        {
            if (centers == null) return -1;
            int n = centers[MAX_CENTERS * 4], best = -1, bestD = 1 << 30;
            for (int i = 0; i < n; i++)
            {
                int st = centers[i * 4], r = Radius(st);
                int dx = x - centers[i * 4 + 1], dz = z - centers[i * 4 + 3], dy = y - centers[i * 4 + 2];
                if (Mathf.Abs(dx) > r || Mathf.Abs(dz) > r || dy < -2 || dy > Height(st)) continue;
                int d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = st; }
            }
            return best;
        }

        static bool Stamp(int st, byte[] b, int[] rng, int cx, int fy, int cz, int layer, int[] props, int[] count, int[] p3)
        {
            int rot = MineGen.Range(rng, 4);
            if (st == ST_CAMP)
            {
                CarveRoom(b, rng, cx, fy, cz, 4, 5, 4);
                FillBox(b, cx - 4, fy - 1, cz - 4, cx + 4, fy - 1, cz + 4, MineGen.PLANKS);
                AddProp(props, count, MODEL_CAMPFIRE, cx + 0.5f, fy, cz + 0.5f, rot);
                // 小さなテント（柱と板の切妻）と、焚き火を囲む丸太の腰掛け
                for (int z = cz + 1; z <= cz + 3; z++) { Set(b, cx - 4, fy, z, MineGen.ROOF_E); Set(b, cx - 3, fy + 1, z, MineGen.ROOF_E); Set(b, cx - 1, fy, z, MineGen.ROOF_W); Set(b, cx - 2, fy + 1, z, MineGen.ROOF_W); }
                Set(b, cx + 2, fy, cz - 1, MineGen.BEAM_Z); Set(b, cx - 1, fy, cz - 1, MineGen.BEAM_Z);
                Set(b, cx + 4, fy, cz + 4, MineGen.POST); Set(b, cx + 4, fy + 1, cz + 4, MineGen.LANTERN);
                AddProp(props, count, MODEL_BEDROLL, cx - 2.5f, fy, cz + 2.8f, 1); AddProp(props, count, MODEL_BEDROLL, cx + 3.2f, fy, cz + 2.6f, 3);
                AddProp(props, count, MODEL_CRATES, cx - 3.2f, fy, cz - 3.2f, 0); AddProp(props, count, MODEL_BARREL, cx + 3.4f, fy, cz - 3.4f, 0);
                AddProp(props, count, MODEL_SACKS, cx - 3.4f, fy, cz + 0.5f, 0);
                AddProp(props, count, MODEL_LOOT_CHEST, cx + 0.5f, fy, cz - 3.4f, 2);
                AddProp(props, count, MODEL_WALL_LANTERN, cx + 0.5f, fy, cz + 4.5f, 0); AddProp(props, count, MODEL_WALL_LANTERN, cx - 4.5f, fy, cz + 0.5f, 3);
                return true;
            }
            if (st == ST_OLD_CART || st == ST_SHAFT)
            {
                int len = st == ST_SHAFT ? 18 : 7;
                bool alongX = (rot & 1) == 1;
                for (int k = -len / 2; k <= len / 2; k++)
                {
                    int x = alongX ? cx + k : cx, z = alongX ? cz : cz + k;
                    for (int y = fy; y < fy + 3; y++) for (int s = -1; s <= 1; s++)
                    {
                        int xx = alongX ? x : x + s, zz = alongX ? z + s : z;
                        if (MineGen.Inside(xx, y, zz) && !MineGen.IsBorder(xx, y, zz)) b[MineGen.Index(xx, y, zz)] = MineGen.AIR;
                    }
                    FillBox(b, alongX ? x : x - 1, fy - 1, alongX ? z - 1 : z, alongX ? x : x + 1, fy - 1, alongX ? z + 1 : z, MineGen.PLANKS);   // 床（レールとトロッコが浮かないように）
                    if ((k + len) % 2 == 0) AddProp(props, count, MODEL_RAIL, x + 0.5f, fy, z + 0.5f, alongX ? 1 : 0);
                    if ((k + len) % 4 == 0)                                                                   // 坑木の門（柱 2 本と梁）
                    {
                        for (int s2 = -1; s2 <= 1; s2 += 2) { int xx = alongX ? x : x + s2, zz = alongX ? z + s2 : z; Set(b, xx, fy, zz, MineGen.POST); Set(b, xx, fy + 1, zz, MineGen.POST); }
                        for (int s2 = -1; s2 <= 1; s2++) { int xx = alongX ? x : x + s2, zz = alongX ? z + s2 : z; Set(b, xx, fy + 2, zz, alongX ? MineGen.BEAM_Z : MineGen.BEAM_X); }
                    }
                    if (st == ST_SHAFT && (k + len) % 6 == 0)
                        AddProp(props, count, MODEL_WALL_LANTERN, alongX ? x + 0.5f : x + 1.5f, fy, alongX ? z + 1.5f : z + 0.5f, alongX ? 0 : 3);
                }
                AddProp(props, count, MODEL_MINECART, cx + 0.5f, fy, cz + 0.5f, alongX ? 1 : 0);
                if (st == ST_SHAFT) AddProp(props, count, MODEL_CRATES, alongX ? cx + 5.5f : cx + 1.6f, fy, alongX ? cz + 1.6f : cz + 5.5f, 0);
                return true;
            }
            if (st == ST_ORE_PILLAR)
            {
                int[] p = p3;
                if (!FindFloor(b, rng, layer, p)) return false;
                byte ore = MineGen.OreFor(MineGen.DepthOf(p[1]), 50 + MineGen.Range(rng, 50));   // 層の中で珍しい方に寄せる
                for (int y = p[1]; y < p[1] + 9 && !Solid(b, p[0], y, p[2]); y++)
                    for (int dx = 0; dx <= 1; dx++) for (int dz = 0; dz <= 1; dz++)
                        if (MineGen.Inside(p[0] + dx, y, p[2] + dz) && !MineGen.IsBorder(p[0] + dx, y, p[2] + dz)) b[MineGen.Index(p[0] + dx, y, p[2] + dz)] = ore;
                return true;
            }
            if (st == ST_VAULT)
            {
                FillBox(b, cx - 4, fy - 1, cz - 4, cx + 4, fy + 5, cz + 4, MineGen.BRICK);
                CarveRoom(b, rng, cx, fy, cz, 3, 5, 3);
                FillBox(b, cx - 4, fy - 1, cz - 4, cx + 4, fy - 1, cz + 4, MineGen.BRICK);
                FillBox(b, cx - 4, fy + 5, cz - 4, cx + 4, fy + 5, cz + 4, MineGen.BRICK);
                FillBox(b, cx - 1, fy, cz - 4, cx + 1, fy + 2, cz - 4, MineGen.AIR);   // 扉の穴（-Z）
                AddProp(props, count, MODEL_VAULT_DOOR, cx + 0.5f, fy, cz - 3.5f, 0);
                FillBox(b, cx - 3, fy - 1, cz - 3, cx + 3, fy - 1, cz + 3, MineGen.DARK_TILES);
                for (int k = -3; k <= 3; k++) { Set(b, cx + k, fy + 4, cz + 3, MineGen.CARVED); Set(b, cx - 3, fy + 4, cz + k, MineGen.CARVED); Set(b, cx + 3, fy + 4, cz + k, MineGen.CARVED); }
                Set(b, cx, fy + 4, cz, MineGen.CHAIN); Set(b, cx, fy + 3, cz, MineGen.LANTERN); Set(b, cx, fy, cz + 3, MineGen.GOLD_BLOCK);
                AddProp(props, count, MODEL_LOOT_CHEST, cx - 1.5f, fy, cz + 2.4f, 2); AddProp(props, count, MODEL_LOOT_CHEST, cx + 2.5f, fy, cz + 2.4f, 2);
                FillBox(b, cx - 3, fy, cz + 3, cx - 3, fy, cz + 3, MineGen.GOLD); FillBox(b, cx + 3, fy, cz + 3, cx + 3, fy + 1, cz + 3, MineGen.GOLD);
                AddProp(props, count, MODEL_WALL_LANTERN, cx + 0.5f, fy, cz + 3.5f, 0);
                return true;
            }
            if (st == ST_MUSHROOM || st == ST_SPRING)
            {
                int r = st == ST_MUSHROOM ? 5 : 3;
                for (int y = fy; y < fy + (st == ST_MUSHROOM ? 7 : 4); y++) for (int z = cz - r; z <= cz + r; z++) for (int x = cx - r; x <= cx + r; x++)
                {
                    float d = ((x - cx) * (x - cx) + (z - cz) * (z - cz)) / (float)(r * r) + ((y - fy) / 7f) * ((y - fy) / 7f) * 0.6f;
                    if (d < 1.05f && MineGen.Inside(x, y, z) && !MineGen.IsBorder(x, y, z)) b[MineGen.Index(x, y, z)] = MineGen.AIR;
                }
                for (int z = cz - r; z <= cz + r; z++) for (int x = cx - r; x <= cx + r; x++)
                    if (MineGen.Inside(x, fy - 1, z) && !MineGen.IsBorder(x, fy - 1, z) && (x - cx) * (x - cx) + (z - cz) * (z - cz) <= r * r) b[MineGen.Index(x, fy - 1, z)] = MineGen.MOSS;
                CarveRoom(b, rng, cx, fy, cz, 1, 3, 1);
                if (st == ST_MUSHROOM)
                {
                    AddProp(props, count, MODEL_MUSHROOM_BIG, cx - 2.5f, fy, cz - 1.5f, rot); AddProp(props, count, MODEL_MUSHROOM_BIG, cx + 2.5f, fy, cz + 2.5f, rot + 1);
                    for (int k = 0; k < 5; k++) AddProp(props, count, MODEL_MUSHROOM_SMALL, cx - 4 + MineGen.Range(rng, 9) + 0.5f, fy, cz - 4 + MineGen.Range(rng, 9) + 0.5f, k);
                    AddProp(props, count, MODEL_GLOW_MOSS, cx + 0.5f, fy, cz + 0.5f, 0);
                }
                else
                {
                    FillBox(b, cx - 1, fy - 1, cz - 1, cx + 1, fy - 1, cz + 1, MineGen.WATER);
                    for (int k = -2; k <= 2; k++) { Set(b, cx + k, fy - 1, cz - 2, MineGen.MOSSY_BRICK); Set(b, cx + k, fy - 1, cz + 2, MineGen.MOSSY_BRICK); Set(b, cx - 2, fy - 1, cz + k, MineGen.MOSSY_BRICK); Set(b, cx + 2, fy - 1, cz + k, MineGen.MOSSY_BRICK); }
                    Set(b, cx + 2, fy, cz + 2, MineGen.SLAB_DARK); Set(b, cx - 2, fy, cz - 2, MineGen.POST); Set(b, cx - 2, fy + 1, cz - 2, MineGen.LANTERN);
                    AddProp(props, count, MODEL_GLOW_MOSS, cx - 1.5f, fy, cz + 2.5f, 0); AddProp(props, count, MODEL_GLOW_MOSS, cx + 2.5f, fy, cz - 1.5f, 1);
                    AddProp(props, count, MODEL_MUSHROOM_SMALL, cx + 2.5f, fy, cz + 2.5f, 2);
                }
                return true;
            }
            if (st == ST_WEBS)
            {
                MineGen.CarveSphere(b, cx + 0.5f, fy + 2f, cz + 0.5f, 3.2f);
                FillBox(b, cx - 3, fy - 1, cz - 3, cx + 3, fy - 1, cz + 3, MineGen.GRAVEL);
                for (int k = 0; k < 4; k++) AddProp(props, count, MODEL_COBWEB, cx + (k % 2 == 0 ? -2.2f : 2.2f) + 0.5f, fy, cz + (k < 2 ? -2.2f : 2.2f) + 0.5f, k);
                AddProp(props, count, MODEL_EGG_SACS, cx + 0.5f, fy, cz + 0.5f, rot);
                return true;
            }
            if (st == ST_GEODE)
            {
                byte shell = layer >= 2 ? MineGen.HARDSTONE : MineGen.STONE;
                for (int y = fy - 1; y <= fy + 8; y++) for (int z = cz - 5; z <= cz + 5; z++) for (int x = cx - 5; x <= cx + 5; x++)
                {
                    if (!MineGen.Inside(x, y, z) || MineGen.IsBorder(x, y, z)) continue;
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - fy - 3.5f) * (y - fy - 3.5f) + (z - cz) * (z - cz));
                    int i = MineGen.Index(x, y, z);
                    if (d < 3.6f) b[i] = MineGen.AIR;
                    else if (d < 4.4f) b[i] = MineGen.TEAL;
                    else if (d < 5.2f) b[i] = shell;
                }
                CarveRoom(b, rng, cx, fy + 1, cz, 1, 3, 1);
                AddProp(props, count, MODEL_CRYSTAL_TEAL_BIG, cx + 0.5f, fy + 0.5f, cz + 0.5f, rot);
                for (int k = 0; k < 4; k++) AddProp(props, count, MODEL_CRYSTAL_TEAL, cx + (k % 2 == 0 ? -2f : 2f) + 0.5f, fy + 1f, cz + (k < 2 ? -2f : 2f) + 0.5f, k);
                return true;
            }
            if (st == ST_ALTAR)
            {
                CarveRoom(b, rng, cx, fy, cz, 4, 6, 4);
                FillBox(b, cx - 4, fy - 1, cz - 4, cx + 4, fy - 1, cz + 4, MineGen.BRICK);
                for (int k = 0; k < 4; k++)
                {
                    int px = cx + (k % 2 == 0 ? -4 : 4), pz = cz + (k < 2 ? -4 : 4);
                    FillBox(b, px, fy, pz, px, fy + 5, pz, MineGen.BRICK);
                    AddProp(props, count, MODEL_CRYSTAL_PURPLE, px + (k % 2 == 0 ? 1.5f : -0.5f), fy, pz + (k < 2 ? 1.5f : -0.5f), k);
                }
                FillBox(b, cx - 4, fy - 1, cz - 4, cx + 4, fy - 1, cz + 4, MineGen.DEEP_TILES);
                for (int k = -2; k <= 2; k++) { Set(b, cx + k, fy, cz - 2, MineGen.DEEP_STAIRS_S); Set(b, cx + k, fy, cz + 2, MineGen.DEEP_STAIRS_N); Set(b, cx - 2, fy, cz + k, MineGen.DEEP_STAIRS_E); Set(b, cx + 2, fy, cz + k, MineGen.DEEP_STAIRS_W); }
                FillBox(b, cx - 1, fy, cz - 1, cx + 1, fy, cz + 1, MineGen.DEEP_CHISELED);
                for (int k = 0; k < 4; k++)
                {
                    int px = cx + (k % 2 == 0 ? -4 : 4), pz = cz + (k < 2 ? -4 : 4);
                    for (int y = fy; y <= fy + 5; y++) Set(b, px, y, pz, y == fy || y == fy + 5 ? MineGen.DEEP_CHISELED : MineGen.DEEP_COLUMN);
                    Set(b, px, fy + 4, pz + (k < 2 ? 1 : -1), MineGen.SOUL_LANTERN);
                }
                AddProp(props, count, MODEL_ALTAR, cx + 0.5f, fy + 1, cz + 0.5f, rot);
                return true;
            }
            if (SizeOf(st) >= SIZE_LARGE || st == ST_NUSHI_DEN) return StampBig(st, b, rng, cx, fy, cz, layer, props, count);
            return false;
        }

        // ---- 層ごとの雰囲気 ----
        // ---- 大・特大の生成物 ----
        public static void Air(byte[] b, int x0, int y0, int z0, int x1, int y1, int z1) { FillBox(b, x0, y0, z0, x1, y1, z1, MineGen.AIR); }

        /// <summary>中が空の箱（壁・床・天井が v）。</summary>
        static void Shell(byte[] b, int x0, int y0, int z0, int x1, int y1, int z1, byte v)
        {
            FillBox(b, x0, y0, z0, x1, y1, z1, v);
            Air(b, x0 + 1, y0 + 1, z0 + 1, x1 - 1, y1 - 1, z1 - 1);
        }

        public static void Set(byte[] b, int x, int y, int z, byte v)
        {
            if (MineGen.Inside(x, y, z) && !MineGen.IsBorder(x, y, z)) b[MineGen.Index(x, y, z)] = v;
        }

        /// <summary>丸い天井（大きな空間の上を球でえぐる）。</summary>
        static void Dome(byte[] b, int cx, int y, int cz, int hw, int hd, float r)
        {
            for (int dz = -hd; dz <= hd; dz += 6) for (int dx = -hw; dx <= hw; dx += 6)
                MineGen.CarveSphere(b, cx + dx + 0.5f, y, cz + dz + 0.5f, r);
        }

        /// <summary>壁から外へ道を掘る（dir 0:+x 1:-x 2:+z 3:-z、len ブロック）。</summary>
        public static void Tunnel(byte[] b, int x, int fy, int z, int dir, int len)
        {
            int dx = dir == 0 ? 1 : dir == 1 ? -1 : 0, dz = dir == 2 ? 1 : dir == 3 ? -1 : 0;
            for (int k = 0; k < len; k++) { MineGen.CarveSphere(b, x + 0.5f, fy + 1.2f, z + 0.5f, 1.5f); x += dx; z += dz; }
        }

        /// <summary>
        /// 都の家：石の土台、木組み（丸太の柱と梁・濃い板の壁）、灯りの窓、切妻の瓦屋根。
        /// doorDir：0 = -X 側（町の真ん中のほう）に戸口、1 = +X 側。屋根の棟は z の向き。
        /// </summary>
        static void CityHouse(byte[] b, int[] rng, int hx, int fy, int hz, int doorDir, int[] props, int[] count)
        {
            int stories = MineGen.Range(rng, 3) == 0 ? 2 : 1;                                         // ときどき 2 階建て
            int wallTop = fy + 4 * stories;
            FillBox(b, hx - 2, fy, hz - 2, hx + 2, fy, hz + 2, MineGen.DARK_BRICK);                    // 土台
            Shell(b, hx - 2, fy + 1, hz - 2, hx + 2, wallTop, hz + 2, MineGen.PLANKS_DARK);           // 板の壁
            Air(b, hx - 1, fy + 1, hz - 1, hx + 1, wallTop - 1, hz + 1);
            FillBox(b, hx - 1, fy, hz - 1, hx + 1, fy, hz + 1, MineGen.PLANKS_DARK);                  // 床
            for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2)
                FillBox(b, hx + sx * 2, fy, hz + sz * 2, hx + sx * 2, wallTop, hz + sz * 2, MineGen.LOG_DARK);   // 角の柱
            for (int st2 = 1; st2 <= stories; st2++)
            {
                int by = fy + 4 * st2;
                for (int x = hx - 2; x <= hx + 2; x++) { Set(b, x, by, hz - 2, MineGen.LOG_DARK); Set(b, x, by, hz + 2, MineGen.LOG_DARK); }   // 梁
                for (int z = hz - 2; z <= hz + 2; z++) { Set(b, hx - 2, by, z, MineGen.LOG_DARK); Set(b, hx + 2, by, z, MineGen.LOG_DARK); }
            }
            int fx = doorDir == 0 ? hx - 2 : hx + 2, bxw = doorDir == 0 ? hx + 2 : hx - 2;
            Air(b, fx, fy + 1, hz, fx, fy + 2, hz);                                                     // 戸口
            Set(b, fx, fy + 3, hz, MineGen.LOG_DARK);                                                   // まぐさ
            for (int st2 = 0; st2 < stories; st2++)
            {
                int wy = fy + 2 + st2 * 4;
                if (st2 > 0) Set(b, fx, wy, hz, MineGen.WINDOW_LIT);
                Set(b, fx, wy, hz - 1, MineGen.WINDOW_LIT); Set(b, fx, wy, hz + 1, MineGen.WINDOW_LIT);   // 正面の窓
                Set(b, hx, wy, hz - 2, MineGen.WINDOW_LIT); Set(b, hx, wy, hz + 2, MineGen.WINDOW_LIT);   // 横の窓
                Set(b, bxw, wy, hz, MineGen.WINDOW_LIT);
            }
            if (stories == 2) for (int z = hz - 1; z <= hz + 1; z++) Set(b, fx + (doorDir == 0 ? -1 : 1), fy + 4, z, MineGen.SLAB_PLANKS);   // 2 階の張り出し（ひさし）
            // 切妻屋根（x の両側から棟へ上る段。軒は x に 1 マス張り出す。妻の側は張り出さないので、となりの家と屋根が分かれる）
            for (int i2 = 0; i2 <= 2; i2++)
            {
                int y = wallTop + 1 + i2;
                for (int z = hz - 2; z <= hz + 2; z++)
                {
                    Set(b, hx - 3 + i2, y, z, MineGen.ROOF_E);    // 西側：+X へ上る
                    Set(b, hx + 3 - i2, y, z, MineGen.ROOF_W);    // 東側：-X へ上る
                    if (i2 < 2) for (int x = hx - 2 + i2; x <= hx + 2 - i2; x++) if (z == hz - 2 || z == hz + 2) Set(b, x, y, z, MineGen.PLANKS_DARK);   // 妻の壁
                }
            }
            for (int z = hz - 2; z <= hz + 2; z++) Set(b, hx, wallTop + 4, z, MineGen.SLAB_DARK);    // 棟
            if (MineGen.Range(rng, 3) == 0) { Set(b, hx + 1, wallTop + 4, hz + 1, MineGen.DARK_BRICK); Set(b, hx + 1, wallTop + 5, hz + 1, MineGen.DARK_BRICK); }   // 煙突
            AddProp(props, count, MODEL_WALL_LANTERN, fx + (doorDir == 0 ? -0.6f : 1.6f), fy + 1, hz + 1.5f, doorDir == 0 ? 3 : 1);
            AddProp(props, count, MineGen.Range(rng, 2) == 0 ? MODEL_BARREL : MODEL_CRATES, hx + 0.5f, fy + 1, hz + 1.3f, 0);
            if (MineGen.Range(rng, 100) < 50) AddProp(props, count, MODEL_LOOT_CHEST, hx + 0.5f + (doorDir == 0 ? 1f : -1f), fy + 1, hz - 0.5f, doorDir == 0 ? 1 : 3);
        }

        /// <summary>
        /// 足場の橋：a0..a1（alongX なら x 方向）、もう一方の座標 c を中心に幅 3。床は濃い板、両側に手すり。
        /// 4 マスおきに丸太の脚を底（bottom）まで下ろし、4 段ごとに梁で筋交い。
        /// </summary>
        static void TrestleBridge(byte[] b, int a0, int a1, int c, int y, bool alongX, int bottom)
        {
            for (int a = a0; a <= a1; a++)
            {
                for (int w = -1; w <= 1; w++) { int x = alongX ? a : c + w, z = alongX ? c + w : a; Set(b, x, y, z, MineGen.PLANKS_DARK); }
                if (alongX) { Set(b, a, y + 1, c - 2, MineGen.FENCE_X); Set(b, a, y + 1, c + 2, MineGen.FENCE_X); }
                else { Set(b, c - 2, y + 1, a, MineGen.FENCE_Z); Set(b, c + 2, y + 1, a, MineGen.FENCE_Z); }
                if (((a - a0) % 4) != 2) continue;
                for (int w = -1; w <= 1; w += 2)
                {
                    int x = alongX ? a : c + w, z = alongX ? c + w : a;
                    for (int yy = y - 1; yy > bottom && !Solid(b, x, yy, z); yy--) Set(b, x, yy, z, MineGen.LOG_DARK);
                }
                for (int yy = y - 3; yy > bottom + 1; yy -= 4)   // 脚と脚の間の梁
                {
                    int x = alongX ? a : c, z = alongX ? c : a;
                    if (!Solid(b, x, yy, z)) Set(b, x, yy, z, alongX ? MineGen.BEAM_Z : MineGen.BEAM_X);
                }
            }
        }

        /// <summary>水の上の板の道（幅 3、床は濃い板、両側に手すり、4 マスおきに水の底まで丸太の脚）。</summary>
        static void Boardwalk(byte[] b, int a0, int a1, int c, int fy, bool alongX)
        {
            for (int a = a0; a <= a1; a++)
            {
                for (int w = -1; w <= 1; w++) { int x = alongX ? a : c + w, z = alongX ? c + w : a; Set(b, x, fy - 1, z, MineGen.PLANKS_DARK); }
                if ((a & 3) == 0)
                    for (int w = -1; w <= 1; w += 2) { int x = alongX ? a : c + w, z = alongX ? c + w : a; for (int y = fy - 2; y >= fy - 4; y--) Set(b, x, y, z, MineGen.LOG_DARK); }
            }
        }

        /// <summary>水の上の小屋：丸太の脚（水の底まで）の上の 5×5 の小屋、瓦屋根、灯りの窓、戸口の前の手すり。</summary>
        static void StiltHut(byte[] b, int[] rng, int hx, int dy, int hz, int face, int[] props, int[] count)
        {
            int fy = dy + 2;                                                                          // 板の道より 2 段高い（脚が見える）
            for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2) FillBox(b, hx + sx * 2, dy - 4, hz + sz * 2, hx + sx * 2, fy, hz + sz * 2, MineGen.LOG_DARK);
            for (int sx = -1; sx <= 1; sx += 2) Set(b, hx + sx * 2, dy, hz, MineGen.BEAM_Z);                   // 脚の筋交い
            FillBox(b, hx - 2, fy, hz - 2, hx + 2, fy, hz + 2, MineGen.PLANKS_DARK);
            Shell(b, hx - 2, fy + 1, hz - 2, hx + 2, fy + 4, hz + 2, MineGen.PLANKS_DARK);
            for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2) FillBox(b, hx + sx * 2, fy + 1, hz + sz * 2, hx + sx * 2, fy + 4, hz + sz * 2, MineGen.LOG_DARK);
            int dx = -face * 2;                                                                       // 戸口は村の真ん中のほう
            Air(b, hx + dx, fy + 1, hz, hx + dx, fy + 2, hz);
            Set(b, hx + dx, fy + 2, hz - 1, MineGen.WINDOW_LIT); Set(b, hx, fy + 2, hz - 2, MineGen.WINDOW_LIT); Set(b, hx, fy + 2, hz + 2, MineGen.WINDOW_LIT);
            for (int i2 = 0; i2 <= 2; i2++)
                for (int z = hz - 3; z <= hz + 3; z++) { Set(b, hx - 3 + i2, fy + 5 + i2, z, MineGen.ROOF_E); Set(b, hx + 3 - i2, fy + 5 + i2, z, MineGen.ROOF_W); }
            for (int z = hz - 3; z <= hz + 3; z++) Set(b, hx, fy + 8, z, MineGen.SLAB_DARK);
            for (int i2 = 0; i2 < 2; i2++) for (int x = hx - 2 + i2; x <= hx + 2 - i2; x++) { Set(b, x, fy + 5 + i2, hz - 2, MineGen.PLANKS_DARK); Set(b, x, fy + 5 + i2, hz + 2, MineGen.PLANKS_DARK); }
            // 戸口の前の小さな縁側と、板の道へ下りる階段
            int ox = hx + dx - face;
            FillBox(b, ox, fy, hz - 1, ox, fy, hz + 1, MineGen.PLANKS_DARK);
            Set(b, ox, fy + 1, hz - 1, MineGen.POST); Set(b, ox, fy + 2, hz - 1, MineGen.LANTERN);
            for (int k = 1; k <= 2; k++)
            {
                int x = ox - face * k;
                for (int z = hz; z <= hz + 1; z++) { Set(b, x, fy - k + 1, z, face > 0 ? MineGen.STAIRS_E : MineGen.STAIRS_W); for (int y = dy; y < fy - k + 1; y++) Set(b, x, y, z, MineGen.PLANKS_DARK); }
            }
            AddProp(props, count, MineGen.Range(rng, 2) == 0 ? MODEL_BARREL : MODEL_CRATES, hx + 0.5f + face, fy + 1, hz + 1.3f, 0);
            if (MineGen.Range(rng, 100) < 60) AddProp(props, count, MODEL_LOOT_CHEST, hx + 0.5f + face * 0.8f, fy + 1, hz - 0.5f, 1);
        }

        static void AncientFacade(byte[] b, int fx, int fy, int z0, int z1, int sx)
        {
            for (int y = fy - 1; y < fy + 18; y++) for (int z = z0 - 1; z <= z1 + 1; z++) for (int d = 1; d <= 4; d++) Set(b, fx + sx * d, y, z, MineGen.DEEP_BRICK);
            for (int lvl = 0; lvl < 3; lvl++)
            {
                int y0 = fy + lvl * 6;
                for (int z = z0; z <= z1; z++)
                {
                    int ph = (z - z0) % 4;
                    for (int d = -2; d <= 0; d++) { Set(b, fx + sx * d, y0 - 1, z, MineGen.DEEP_TILES); Set(b, fx + sx * d, y0 + 5, z, MineGen.DEEP_BRICK); }
                    for (int d = -1; d <= 1; d++) for (int y = y0; y < y0 + 5; y++) Set(b, fx + sx * d, y, z, MineGen.AIR);
                    if (lvl > 0 && (z & 1) == 0) Set(b, fx - sx * 2, y0, z, MineGen.DEEP_SLAB);
                    if (ph == 0) { for (int y = y0; y < y0 + 5; y++) Set(b, fx - sx * 2, y, z, (y - y0) % 4 == 0 ? MineGen.DEEP_CHISELED : MineGen.DEEP_COLUMN); }
                    else
                    {
                        Set(b, fx - sx * 2, y0 + 4, z, ph == 2 ? MineGen.DEEP_BRICK : (ph == 1 ? MineGen.DEEP_STAIRS_N : MineGen.DEEP_STAIRS_S));
                        if (lvl > 0) for (int y = y0; y < y0 + 4; y++) Set(b, fx - sx * 2, y, z, MineGen.AIR);
                    }
                    for (int y = y0; y < y0 + 5; y++) Set(b, fx + sx * 2, y, z, (y - y0) == 4 ? MineGen.DEEP_CHISELED : MineGen.DEEP_TILES);
                    for (int d = 0; d <= 1; d++) Set(b, fx + sx * d, y0 + 4, z, ph == 0 ? MineGen.DEEP_CHISELED : MineGen.DEEP_SLAB);
                    if (ph == 2) for (int y = y0; y < y0 + 3; y++) for (int d = 2; d <= 4; d++) Set(b, fx + sx * d, y, z, MineGen.AIR);
                    if (ph == 2) Set(b, fx, y0 + 3, z, MineGen.SOUL_LANTERN);
                    if (lvl == 2 && PropMath.Hash01(fx, z, y0, sx, 81) < 0.35f) { Set(b, fx - sx * 2, y0 + 5, z, MineGen.AIR); Set(b, fx - sx * 2, y0 + 4, z, MineGen.AIR); }
                }
            }
        }

        static void HangSoul(byte[] b, int x, int y, int z, int len)
        {
            int top = y;
            while (top < y + 16 && !Solid(b, x, top + 1, z)) top++;
            for (int k = 0; k < len; k++)
            {
                int yy = top - k;
                if (Solid(b, x, yy, z)) return;
                Set(b, x, yy, z, k == len - 1 ? MineGen.SOUL_LANTERN : MineGen.CHAIN);
            }
        }


        /// <summary>四角錐の瓦屋根（底の半幅 r、y から上へ）。</summary>
        static void PyramidRoof(byte[] b, int cx, int y, int cz, int r) { PyramidRoof(b, cx, y, cz, r, false); }

        static void PyramidRoof(byte[] b, int cx, int y, int cz, int r, bool deep)
        {
            for (int i = 0; i <= r; i++)
            {
                int h = r - i, yy = y + i;
                if (h == 0) { Set(b, cx, yy, cz, deep ? MineGen.DEEP_SLAB : MineGen.SLAB_DARK); break; }
                for (int k = -h; k <= h; k++)
                {
                    Set(b, cx + k, yy, cz - h, deep ? MineGen.DEEP_STAIRS_S : MineGen.ROOF_S); Set(b, cx + k, yy, cz + h, deep ? MineGen.DEEP_STAIRS_N : MineGen.ROOF_N);
                    Set(b, cx - h, yy, cz + k, deep ? MineGen.DEEP_STAIRS_E : MineGen.ROOF_E); Set(b, cx + h, yy, cz + k, deep ? MineGen.DEEP_STAIRS_W : MineGen.ROOF_W);
                }
            }
        }

        /// <summary>都の塔：5×5 の中が空洞の塔（彫った石の帯・灯りの窓）と、とがった屋根・金の飾り。</summary>
        static void CityTower(byte[] b, int tx, int fy, int tz, int h) { CityTower(b, tx, fy, tz, h, false); }

        static void CityTower(byte[] b, int tx, int fy, int tz, int h, bool deep)
        {
            byte wall = deep ? MineGen.DEEP_BRICK : MineGen.DARK_BRICK;
            byte band = deep ? MineGen.DEEP_CHISELED : MineGen.CARVED;
            byte rim = deep ? MineGen.DEEP_SLAB : MineGen.SLAB_DARK;
            Shell(b, tx - 2, fy - 1, tz - 2, tx + 2, fy + h, tz + 2, wall);
            for (int y = fy + 4; y < fy + h; y += 5)
            {
                for (int k = -2; k <= 2; k++) { Set(b, tx + k, y, tz - 2, band); Set(b, tx + k, y, tz + 2, band); Set(b, tx - 2, y, tz + k, band); Set(b, tx + 2, y, tz + k, band); }
                Set(b, tx, y + 2, tz - 2, MineGen.WINDOW_LIT); Set(b, tx, y + 2, tz + 2, MineGen.WINDOW_LIT);
                Set(b, tx - 2, y + 2, tz, MineGen.WINDOW_LIT); Set(b, tx + 2, y + 2, tz, MineGen.WINDOW_LIT);
            }
            for (int k = -3; k <= 3; k++) { Set(b, tx + k, fy + h, tz - 3, rim); Set(b, tx + k, fy + h, tz + 3, rim); Set(b, tx - 3, fy + h, tz + k, rim); Set(b, tx + 3, fy + h, tz + k, rim); }
            PyramidRoof(b, tx, fy + h + 1, tz, 2, deep);
            Set(b, tx, fy + h + 4, tz, deep ? MineGen.SOUL_LANTERN : MineGen.GOLD_BLOCK);
        }

        /// <summary>塔と塔をつなぐアーチの橋：a0..a1（alongX なら x、でなければ z）、もう一方の座標 c、橋の床の高さ y。手すりつき。</summary>
        static void ArchBridge(byte[] b, int a0, int a1, int c, int y, bool alongX)
        {
            int mid = (a0 + a1) / 2, half = (a1 - a0) / 2;
            for (int a = a0; a <= a1; a++)
            {
                float u = (a - mid) / (float)half;
                int depth = Mathf.RoundToInt(5f * u * u);                                                 // 端ほど厚い（下が弧になる）
                for (int w = -1; w <= 1; w++)
                {
                    int x = alongX ? a : c + w, z = alongX ? c + w : a;
                    for (int d = 0; d <= depth; d++) Set(b, x, y - 1 - d, z, d == depth && depth > 0 ? MineGen.CARVED : MineGen.DARK_BRICK);
                    Set(b, x, y - 1, z, MineGen.DARK_BRICK);
                }
                if (alongX) { Set(b, a, y, c - 1, MineGen.FENCE_X); Set(b, a, y, c + 1, MineGen.FENCE_X); }
                else { Set(b, c - 1, y, a, MineGen.FENCE_Z); Set(b, c + 1, y, a, MineGen.FENCE_Z); }
            }
        }

        /// <summary>天井（y の上）から鎖を len 下ろし、先にランタン。途中に何かあれば、そこで止める。</summary>
        static void HangLantern(byte[] b, int x, int y, int z, int len)
        {
            int top = y;
            while (top < y + 12 && !Solid(b, x, top + 1, z)) top++;   // 上へ、天井（か橋の裏）まで
            for (int k = 0; k < len; k++)
            {
                int yy = top - k;
                if (Solid(b, x, yy, z)) return;
                Set(b, x, yy, z, k == len - 1 ? MineGen.LANTERN : MineGen.CHAIN);
            }
        }

        /// <summary>市場の露店：4 本の柱と板の屋根、木箱と樽。</summary>
        static void MarketStall(byte[] b, int x, int fy, int z, int[] props, int[] count)
        {
            for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2) FillBox(b, x + sx, fy, z + sz, x + sx, fy + 2, z + sz, MineGen.POST);
            FillBox(b, x - 2, fy + 3, z - 2, x + 2, fy + 3, z + 2, MineGen.SLAB_PLANKS);
            AddProp(props, count, MODEL_CRATES, x + 0.5f, fy, z + 0.5f, 0);
            AddProp(props, count, MODEL_SACKS, x - 0.5f, fy, z - 0.5f, 1);
        }

        static void House(byte[] b, int[] rng, int hx, int fy, int hz, int doorDir, byte wall, byte floor, int[] props, int[] count)
        {
            Shell(b, hx - 2, fy - 1, hz - 2, hx + 2, fy + 4, hz + 2, wall);
            FillBox(b, hx - 1, fy - 1, hz - 1, hx + 1, fy - 1, hz + 1, floor);
            int ddx = DX(doorDir), ddz = DZ(doorDir);
            Air(b, hx + ddx * 2, fy, hz + ddz * 2, hx + ddx * 2, fy + 1, hz + ddz * 2);          // 戸口
            Air(b, hx - ddz * 2, fy + 2, hz + ddx * 2, hx - ddz * 2, fy + 2, hz + ddx * 2);      // 窓
            Air(b, hx + ddz * 2, fy + 2, hz - ddx * 2, hx + ddz * 2, fy + 2, hz - ddx * 2);
            // 戸口の横の壁にランタン（外向き。壁掛けの向き = 壁のある向き）
            int side = (doorDir + 1) & 3;
            AddProp(props, count, MODEL_WALL_LANTERN, hx + 0.5f + ddx * 3f + DX(side) * 1f, fy, hz + 0.5f + ddz * 3f + DZ(side) * 1f, (doorDir + 2) & 3);   // 壁の外の面から 0.5（金具の裏が壁の面）
            int back = (doorDir + 2) & 3;
            AddProp(props, count, MineGen.Range(rng, 2) == 0 ? MODEL_BARREL : MODEL_CRATES, hx + 0.5f + DX(back) * 1f - ddz * 1f, fy, hz + 0.5f + DZ(back) * 1f + ddx * 1f, doorDir);
            if (MineGen.Range(rng, 100) < 55) AddProp(props, count, MODEL_LOOT_CHEST, hx + 0.5f + DX(back) * 0.9f, fy, hz + 0.5f + DZ(back) * 0.9f, back);
        }

        static bool StampBig(int st, byte[] b, int[] rng, int cx, int fy, int cz, int layer, int[] props, int[] count)
        {
            if (st == ST_EMPIRE)
            {
                // 地下帝国の都（参考：大空洞の中の街。石畳の大通り、木組みの家と瓦屋根、灯りの窓、四隅の塔をつなぐアーチの橋、鎖で吊るランタン）
                const int R = 16, TOP = 19;
                Air(b, cx - R, fy, cz - R, cx + R, fy + TOP, cz + R);
                Dome(b, cx, fy + TOP, cz, 12, 12, 8f);
                // 床：黒い石タイル、大通りは磨いた石に彫った石の帯
                FillBox(b, cx - R, fy - 1, cz - R, cx + R, fy - 1, cz + R, MineGen.DARK_TILES);
                FillBox(b, cx - R, fy - 1, cz - 1, cx + R, fy - 1, cz + 1, MineGen.POLISHED);
                FillBox(b, cx - 1, fy - 1, cz - R, cx + 1, fy - 1, cz + R, MineGen.POLISHED);
                for (int k = -R; k <= R; k += 4) { Set(b, cx + k, fy - 1, cz, MineGen.CARVED); Set(b, cx, fy - 1, cz + k, MineGen.CARVED); }
                // 溶岩の水路（両端）と、手すりつきの石橋
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    int lx = cx + sx * (R - 1);
                    FillBox(b, lx - 1, fy - 1, cz - R, lx, fy - 1, cz + R, MineGen.LAVA);
                    FillBox(b, lx - 1, fy - 1, cz - 1, lx, fy - 1, cz + 1, MineGen.POLISHED);
                    for (int x = lx - 1; x <= lx; x++) { Set(b, x, fy, cz - 2, MineGen.FENCE_X); Set(b, x, fy, cz + 2, MineGen.FENCE_X); }
                }
                // 家（木組み・瓦屋根・灯りの窓）を大通りの両側に 8 軒
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    CityHouse(b, rng, cx + sx * 9, fy, cz - 10, sx > 0 ? 0 : 1, props, count);
                    CityHouse(b, rng, cx + sx * 9, fy, cz - 4, sx > 0 ? 0 : 1, props, count);
                    CityHouse(b, rng, cx + sx * 9, fy, cz + 4, sx > 0 ? 0 : 1, props, count);
                    CityHouse(b, rng, cx + sx * 9, fy, cz + 10, sx > 0 ? 0 : 1, props, count);
                }
                // 宮殿：段の台・正面の大階段・灯りの窓の玉座の間・四角錐の瓦屋根と金の飾り
                FillBox(b, cx - 5, fy, cz - 5, cx + 5, fy, cz + 5, MineGen.DARK_BRICK);
                FillBox(b, cx - 4, fy + 1, cz - 4, cx + 4, fy + 1, cz + 4, MineGen.CARVED);
                for (int x = cx - 1; x <= cx + 1; x++) { Set(b, x, fy, cz - 6, MineGen.STAIRS_S); Set(b, x, fy + 1, cz - 5, MineGen.STAIRS_S); }
                Shell(b, cx - 3, fy + 2, cz - 3, cx + 3, fy + 7, cz + 3, MineGen.DARK_BRICK);
                FillBox(b, cx - 2, fy + 2, cz - 2, cx + 2, fy + 2, cz + 2, MineGen.POLISHED);
                Air(b, cx - 1, fy + 3, cz - 3, cx + 1, fy + 5, cz - 3);                                  // 大きな入口
                for (int k = -2; k <= 2; k += 4)
                {
                    Set(b, cx + k, fy + 4, cz - 3, MineGen.WINDOW_LIT); Set(b, cx + k, fy + 4, cz + 3, MineGen.WINDOW_LIT);
                    Set(b, cx - 3, fy + 4, cz + k, MineGen.WINDOW_LIT); Set(b, cx + 3, fy + 4, cz + k, MineGen.WINDOW_LIT);
                }
                for (int x = cx - 3; x <= cx + 3; x++) { Set(b, x, fy + 7, cz - 3, MineGen.CARVED); Set(b, x, fy + 7, cz + 3, MineGen.CARVED); }
                PyramidRoof(b, cx, fy + 8, cz, 4);
                Set(b, cx, fy + 12, cz, MineGen.GOLD_BLOCK);
                AddProp(props, count, MODEL_THRONE, cx + 0.5f, fy + 3, cz + 1.5f, 0);
                AddProp(props, count, MODEL_LOOT_CHEST, cx - 1.5f, fy + 3, cz + 1.4f, 0); AddProp(props, count, MODEL_LOOT_CHEST, cx + 2.5f, fy + 3, cz + 1.4f, 0);
                AddProp(props, count, MODEL_BANNER, cx - 1.5f, fy + 3, cz + 2.6f, 0); AddProp(props, count, MODEL_BANNER, cx + 2.5f, fy + 3, cz + 2.6f, 0);
                for (int sx = -1; sx <= 1; sx += 2) AddProp(props, count, MODEL_BRAZIER, cx + 0.5f + sx * 3, fy + 1, cz - 5.5f, 0);
                for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2)
                    AddProp(props, count, MODEL_STATUE, cx + 0.5f + sx * 6, fy, cz + 0.5f + sz * 6, 0);
                // 四隅の塔（中は空洞・彫った帯・灯りの窓・とがった瓦屋根）と、塔をつなぐアーチの橋
                for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2) CityTower(b, cx + sx * 14, fy, cz + sz * 14, 16);
                for (int side = -1; side <= 1; side += 2)
                {
                    ArchBridge(b, cx - 12, cx + 12, cz + side * 14, fy + 11, true);
                    ArchBridge(b, cz - 12, cz + 12, cx + side * 14, fy + 11, false);
                }
                // 鎖で吊るランタン：橋の下と、大通りの交差の上の天井から
                for (int k = -8; k <= 8; k += 8)
                {
                    HangLantern(b, cx + k, fy + 10, cz - 14, 4); HangLantern(b, cx + k, fy + 10, cz + 14, 4);
                    HangLantern(b, cx - 14, fy + 10, cz + k, 4); HangLantern(b, cx + 14, fy + 10, cz + k, 4);
                }
                for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2) HangLantern(b, cx + sx * 5, fy + TOP + 2, cz + sz * 5, 10);
                // 市場の露店（柱と布の屋根の代わりの板の屋根、木箱と樽）
                for (int k = -1; k <= 1; k += 2) MarketStall(b, cx + k * 4, fy, cz + 9, props, count);
                for (int k = 0; k < 10; k++) AddProp(props, count, MODEL_STALACTITE, cx - 12.5f + MineGen.Range(rng, 26), fy + TOP + 1, cz - 12.5f + MineGen.Range(rng, 26), k);
                Tunnel(b, cx + R + 1, fy, cz, 0, 14); Tunnel(b, cx - R - 1, fy, cz, 1, 14); Tunnel(b, cx, fy, cz + R + 1, 2, 14); Tunnel(b, cx, fy, cz - R - 1, 3, 14);
                return true;
            }
            if (st == ST_TEMPLE)
            {
                // 古代寺院：正面の大階段と彫った柱の列、真ん中の水の参道、奥の段の上の祭壇。苔とひびで古びている
                Air(b, cx - 10, fy, cz - 16, cx + 10, fy + 12, cz + 16);
                Shell(b, cx - 11, fy - 1, cz - 17, cx + 11, fy + 13, cz + 17, MineGen.DEEP_BRICK);
                for (int y = fy; y <= fy + 13; y++) for (int z = cz - 17; z <= cz + 17; z++)                 // 壁の古び
                    for (int x = cx - 11; x <= cx + 11; x += 22)
                    { float r = PropMath.Hash01(cx, x, y, z, 51); if (r < 0.18f) Set(b, x, y, z, MineGen.SCULK); else if (r < 0.3f) Set(b, x, y, z, MineGen.DEEP_CRACKED); }
                FillBox(b, cx - 10, fy - 1, cz - 16, cx + 10, fy - 1, cz + 16, MineGen.DEEP_TILES);           // 床
                for (int z = cz - 16; z <= cz + 16; z += 2) for (int x = cx - 10; x <= cx + 10; x += 2) if (PropMath.Hash01(cz, x, fy, z, 52) < 0.15f) Set(b, x, fy - 1, z, MineGen.SCULK);
                FillBox(b, cx - 1, fy - 1, cz - 13, cx + 1, fy - 1, cz + 9, MineGen.WATER);                // 水の参道
                for (int z = cz - 12; z <= cz + 8; z += 3) Set(b, cx, fy - 1, z, MineGen.DEEP_CHISELED);          // 飛び石
                // 天井の格子（梁）
                for (int z = cz - 15; z <= cz + 15; z += 4) for (int x = cx - 10; x <= cx + 10; x++) Set(b, x, fy + 12, z, MineGen.DEEP_CHISELED);
                // 柱の列（磨いた石の柱身・彫った柱頭と台座）。2 本は折れて倒れている
                int broken = MineGen.Range(rng, 6);
                int n = -1;
                for (int z = cz - 12; z <= cz + 8; z += 4)
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        n++;
                        int x = cx + sx * 5;
                        FillBox(b, x - 1, fy, z - 1, x + 1, fy, z + 1, MineGen.DEEP_CHISELED);                    // 台座
                        int top = (n == broken || n == broken + 3) ? fy + 3 + MineGen.Range(rng, 3) : fy + 11;
                        FillBox(b, x, fy + 1, z, x, top, z, MineGen.DEEP_TILES);
                        if (top == fy + 11) { FillBox(b, x - 1, fy + 11, z - 1, x + 1, fy + 11, z + 1, MineGen.DEEP_CHISELED); Set(b, x - 1, fy + 10, z, MineGen.DEEP_STAIRS_E); Set(b, x + 1, fy + 10, z, MineGen.DEEP_STAIRS_W); }
                        else { Set(b, x, top + 1, z, MineGen.DEEP_SLAB); for (int k = 1; k <= 4; k++) Set(b, x - sx * k, fy, z + 1, MineGen.DEEP_TILES); }   // 倒れた柱身
                        if (n % 2 == 0) AddProp(props, count, MODEL_BRAZIER, x + 0.5f - sx * 2, fy, z + 0.5f, 0);
                        if (z < cz + 8) HangSoul(b, x, fy + 11, z + 2, 3);
                    }
                // 奥：段の上の祭壇（彫った石の段・金の縁・両わきの結晶）
                for (int k = 0; k < 3; k++) FillBox(b, cx - 5 + k, fy + k, cz + 10 + k, cx + 5 - k, fy + k, cz + 16, k == 2 ? MineGen.DEEP_CHISELED : MineGen.DEEP_TILES);
                for (int x = cx - 5; x <= cx + 5; x++) Set(b, x, fy, cz + 9, MineGen.DEEP_STAIRS_S);
                for (int x = cx - 4; x <= cx + 4; x++) Set(b, x, fy + 1, cz + 10, MineGen.DEEP_STAIRS_S);
                for (int x = cx - 3; x <= cx + 3; x++) Set(b, x, fy + 2, cz + 11, MineGen.DEEP_STAIRS_S);
                Set(b, cx - 3, fy + 3, cz + 15, MineGen.GOLD_BLOCK); Set(b, cx + 3, fy + 3, cz + 15, MineGen.GOLD_BLOCK);
                AddProp(props, count, MODEL_ALTAR, cx + 0.5f, fy + 3, cz + 14.5f, 0);
                AddProp(props, count, MODEL_LOOT_CHEST, cx - 1.5f, fy + 3, cz + 13.4f, 0); AddProp(props, count, MODEL_LOOT_CHEST, cx + 2.5f, fy + 3, cz + 13.4f, 0);
                AddProp(props, count, MODEL_CRYSTAL_TEAL_BIG, cx - 2.5f, fy + 3, cz + 15.5f, 1); AddProp(props, count, MODEL_CRYSTAL_TEAL_BIG, cx + 3.5f, fy + 3, cz + 15.5f, 3);
                // 正面：段の玄関と大きな入口、両わきの像
                Air(b, cx - 2, fy, cz - 17, cx + 2, fy + 4, cz - 17);
                for (int x = cx - 2; x <= cx + 2; x++) { Set(b, x, fy + 5, cz - 17, MineGen.DEEP_CHISELED); Set(b, x, fy - 1, cz - 18, MineGen.DEEP_STAIRS_N); }
                AddProp(props, count, MODEL_STATUE, cx - 3.5f, fy, cz - 14.5f, 0); AddProp(props, count, MODEL_STATUE, cx + 4.5f, fy, cz - 14.5f, 0);
                Tunnel(b, cx, fy, cz - 19, 3, 12);
                Air(b, cx + 11, fy, cz - 1, cx + 11, fy + 2, cz + 1); Tunnel(b, cx + 12, fy, cz, 0, 12);
                return true;
            }
            if (st == ST_SPIDER_NEST)
            {
                int cyy = fy + 9;
                for (int y = fy; y <= fy + 19; y++) for (int z = cz - 13; z <= cz + 13; z++) for (int x = cx - 13; x <= cx + 13; x++)
                {
                    float dx = (x - cx) / 13f, dz = (z - cz) / 13f, dy = (y - cyy) / 10f;
                    if (dx * dx + dz * dz + dy * dy <= 1f) Set(b, x, y, z, MineGen.AIR);
                }
                // 壁と床を糸で覆う
                for (int y = fy - 1; y <= fy + 20; y++) for (int z = cz - 14; z <= cz + 14; z++) for (int x = cx - 14; x <= cx + 14; x++)
                {
                    if (!MineGen.Inside(x, y, z) || MineGen.IsBorder(x, y, z)) continue;
                    byte v = b[MineGen.Index(x, y, z)];
                    if (!MineGen.IsGround(v)) continue;
                    if (!Solid(b, x, y + 1, z) || !Solid(b, x + 1, y, z) || !Solid(b, x - 1, y, z) || !Solid(b, x, y, z + 1) || !Solid(b, x, y, z - 1) || !Solid(b, x, y - 1, z))
                        if (MineGen.Range(rng, 100) < (y < fy ? 70 : 45)) b[MineGen.Index(x, y, z)] = MineGen.SILK;
                }
                for (int k = 0; k < 4; k++)                                                           // 糸の柱
                {
                    int x = cx - 7 + MineGen.Range(rng, 15), z = cz - 7 + MineGen.Range(rng, 15);
                    for (int y = fy; y < fy + 20 && !Solid(b, x, y, z); y++) Set(b, x, y, z, MineGen.SILK);
                }
                int[] p = new int[3];
                for (int k = 0; k < 10; k++) AddProp(props, count, MODEL_COBWEB, cx - 9.5f + MineGen.Range(rng, 19), fy, cz - 9.5f + MineGen.Range(rng, 19), k);
                for (int k = 0; k < 6; k++) AddProp(props, count, MODEL_EGG_SACS, cx - 8.5f + MineGen.Range(rng, 17), fy, cz - 8.5f + MineGen.Range(rng, 17), k);
                for (int k = 0; k < 7; k++)
                {
                    int x = cx - 8 + MineGen.Range(rng, 17), z = cz - 8 + MineGen.Range(rng, 17), y = fy + 2;
                    while (y < fy + 20 && !Solid(b, x, y, z)) y++;
                    if (y >= fy + 20 || Solid(b, x, fy, z)) continue;
                    AddProp(props, count, MODEL_COCOON, x + 0.5f, y, z + 0.5f, k);
                    if (k < 3) AddProp(props, count, MODEL_LOOT_CHEST, x + 0.5f, FloorBelow(b, x, y - 1, z), z + 0.5f, k);
                }
                // 天井から垂れ下がる糸の幕と、部屋を横切る糸の橋
                for (int k = 0; k < 6; k++)
                {
                    int x = cx - 9 + MineGen.Range(rng, 19), z = cz - 9 + MineGen.Range(rng, 19), y = fy + 19;
                    while (y > fy + 6 && !Solid(b, x, y, z)) y--;
                    int len = 3 + MineGen.Range(rng, 6);
                    for (int t = 1; t <= len; t++) { Set(b, x, y - t, z, MineGen.SILK); if (t < len - 1) Set(b, x + 1, y - t, z, MineGen.SILK); }
                }
                for (int q = 0; q < 3; q++)
                {
                    int y = fy + 5 + q * 4, a = cz - 12 + q * 5;
                    for (int x = cx - 12; x <= cx + 12; x++) { int z = a + (x - cx) / 3; if (!Solid(b, x, y, z)) Set(b, x, y, z, MineGen.SILK); }
                }
                // 昔の坑夫の足場（糸に飲まれかけ）とランタン、包まれた荷車
                for (int y = fy; y <= fy + 6; y++) { Set(b, cx - 8, y, cz + 6, MineGen.LOG_DARK); Set(b, cx - 5, y, cz + 6, MineGen.LOG_DARK); }
                for (int x = cx - 8; x <= cx - 5; x++) { Set(b, x, fy + 6, cz + 6, MineGen.BEAM_X); Set(b, x, fy + 3, cz + 6, MineGen.SLAB_PLANKS); }
                Set(b, cx - 6, fy + 5, cz + 6, MineGen.CHAIN); Set(b, cx - 6, fy + 4, cz + 6, MineGen.LANTERN);
                Set(b, cx - 7, fy + 4, cz + 6, MineGen.SILK); Set(b, cx - 8, fy + 5, cz + 7, MineGen.SILK);
                AddProp(props, count, MODEL_MINECART, cx - 6.5f, fy, cz + 4.5f, 1);
                Set(b, cx - 6, fy + 1, cz + 4, MineGen.SILK);
                Tunnel(b, cx + 13, fy, cz, 0, 12); Tunnel(b, cx - 13, fy, cz, 1, 12); Tunnel(b, cx, fy, cz + 13, 2, 12);
                return true;
            }
            if (st == ST_CATHEDRAL)
            {
                // 深淵の古都（参考：深い所に眠る古い石の都。暗い水の上をアーチの橋脚の参道が奥の巨大な門へ続き、
                // 両側には何層もの回廊とアーチの建物、崩れた尖塔。床と壁に青緑に光る侵食が広がり、青い炎のランタンが鎖で下がる）
                const int RX = 19, RZ = 22, DN = 7, UP = 22;
                for (int y = fy - DN; y <= fy + UP; y++) for (int z = cz - RZ; z <= cz + RZ; z++) for (int x = cx - RX; x <= cx + RX; x++)
                {
                    float ny = y > fy + 12 ? (y - fy - 12) / 12f : 0f;
                    float ex = (x - cx) / (RX + 0.5f), ez = (z - cz) / (RZ + 0.5f);
                    float wob = (PropMath.Hash01(cx, x / 3, y / 3, z / 3, 71) - 0.5f) * 0.12f;
                    if (ex * ex * 0.6f + ez * ez * 0.4f + ny * ny < 1f + wob && Mathf.Abs(ex) < 1f && Mathf.Abs(ez) < 1f) Set(b, x, y, z, MineGen.AIR);
                }
                FillBox(b, cx - RX, fy - DN - 1, cz - RZ, cx + RX, fy - DN - 1, cz + RZ, MineGen.DEEP_WATER);   // 深く暗い水
                // 両側の段（町の床）と、壁ぞいの建物の正面（多層のアーチの回廊）
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    int x0 = cx + sx * 11, x1 = cx + sx * RX;   // 段は壁ぞいだけ（参道と段の間は広い水面）
                    FillBox(b, Mathf.Min(x0, x1), fy - DN, cz - RZ + 2, Mathf.Max(x0, x1), fy - 1, cz + RZ - 2, MineGen.DEEP_BRICK);
                    FillBox(b, Mathf.Min(x0, x1), fy - 1, cz - RZ + 2, Mathf.Max(x0, x1), fy - 1, cz + RZ - 2, MineGen.DEEP_TILES);
                    for (int z = cz - RZ + 2; z <= cz + RZ - 2; z++) Set(b, x0, fy, z, (z & 1) == 0 ? MineGen.DEEP_SLAB : MineGen.AIR);   // 段のふちの低い壁
                    AncientFacade(b, cx + sx * 15, fy, cz - RZ + 3, cz + RZ - 3, sx);
                }
                // 真ん中の参道（幅 5）：アーチの橋脚で水の上に架かる
                for (int z = cz - RZ + 1; z <= cz + 14; z++)
                {
                    for (int x = cx - 2; x <= cx + 2; x++) Set(b, x, fy - 1, z, (x == cx - 2 || x == cx + 2) ? MineGen.DEEP_BRICK : MineGen.DEEP_TILES);
                    int ph = (z - cz) % 6; if (ph < 0) ph += 6;
                    int depth = ph == 0 ? DN : Mathf.Max(0, 3 - Mathf.Min(ph, 6 - ph) * 1);                   // 橋脚と、その間のアーチ
                    for (int x = cx - 2; x <= cx + 2; x++) for (int d = 1; d <= depth; d++) Set(b, x, fy - 1 - d, z, d == depth && ph != 0 ? MineGen.DEEP_STAIRS_N : MineGen.DEEP_BRICK);
                    if ((z & 1) == 0) { Set(b, cx - 2, fy, z, MineGen.DEEP_SLAB); Set(b, cx + 2, fy, z, MineGen.DEEP_SLAB); }
                }
                // 参道から両側の段への橋（3 本）
                for (int k = -1; k <= 1; k++)
                {
                    int bz = cz + k * 10;
                    for (int x = cx - 8; x <= cx + 8; x++) for (int z = bz - 1; z <= bz + 1; z++) Set(b, x, fy - 1, z, MineGen.DEEP_TILES);
                    for (int x = cx - 8; x <= cx + 8; x++) { int u = x > cx ? x - cx : cx - x; if (u > 2) { int dd = (u - 2) / 2; for (int d = 1; d <= dd; d++) { Set(b, x, fy - 1 - d, bz - 1, MineGen.DEEP_BRICK); Set(b, x, fy - 1 - d, bz + 1, MineGen.DEEP_BRICK); } } }
                }
                // 奥の巨大な門（尖頭アーチ：2 本の太い柱と、段で内へ寄る弧。彫った石の帯）
                int gz = cz + 16;
                FillBox(b, cx - 9, fy - 1, gz - 2, cx + 9, fy - 1, gz + 4, MineGen.DEEP_TILES);
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    FillBox(b, cx + sx * 7 - 1, fy, gz - 1, cx + sx * 7 + 1, fy + 12, gz + 1, MineGen.DEEP_BRICK);
                    for (int y = fy + 2; y <= fy + 12; y += 5) FillBox(b, cx + sx * 7 - 1, y, gz - 1, cx + sx * 7 + 1, y, gz + 1, MineGen.DEEP_CHISELED);
                }
                for (int i2 = 0; i2 <= 6; i2++)
                {
                    int y = fy + 13 + i2, w = 7 - i2;
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        Set(b, cx - w, y, gz + dz, MineGen.DEEP_BRICK); Set(b, cx + w, y, gz + dz, MineGen.DEEP_BRICK);
                        if (w > 1) { Set(b, cx - w + 1, y, gz + dz, MineGen.DEEP_STAIRS_E); Set(b, cx + w - 1, y, gz + dz, MineGen.DEEP_STAIRS_W); }
                        if (w <= 1) Set(b, cx, y, gz + dz, MineGen.DEEP_CHISELED);
                    }
                }
                for (int y = fy; y <= fy + 12; y++) { Set(b, cx - 6, y, gz, MineGen.DEEP_CHISELED); Set(b, cx + 6, y, gz, MineGen.DEEP_CHISELED); }   // 内側の枠
                for (int x = cx - 5; x <= cx + 5; x++) Set(b, x, fy - 1, gz, MineGen.DEEP_CHISELED);
                // 門の向こうは抜けた闇：さらに奥へ空洞と深い水が続き、遠くに崩れた尖塔の影（門の形が浮かび上がる）
                Air(b, cx - 9, fy - DN, gz + 2, cx + 9, fy + 20, gz + 16);
                FillBox(b, cx - 9, fy - DN - 1, gz + 2, cx + 9, fy - DN - 1, gz + 16, MineGen.DEEP_WATER);
                // 門の手前の段と宝（門の下、参道の終わり）
                FillBox(b, cx - 4, fy, gz - 4, cx + 4, fy, gz - 2, MineGen.DEEP_TILES);
                for (int x = cx - 4; x <= cx + 4; x++) Set(b, x, fy, gz - 5, MineGen.DEEP_STAIRS_S);
                AddProp(props, count, MODEL_ALTAR, cx + 0.5f, fy + 1, gz - 2.5f, 2);
                AddProp(props, count, MODEL_LOOT_CHEST, cx - 2.5f, fy + 1, gz - 2.6f, 2); AddProp(props, count, MODEL_LOOT_CHEST, cx + 3.5f, fy + 1, gz - 2.6f, 2);
                // 崩れた尖塔（門の向こうの水の中、上が欠けた細い塔）
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    int tx = cx + sx * 5, tz = gz + 10, top = fy + 12 + MineGen.Range(rng, 6);
                    FillBox(b, tx - 1, fy - DN, tz - 1, tx + 1, top, tz + 1, MineGen.DEEP_BRICK);
                    for (int y = fy + 3; y < top; y += 4) { Set(b, tx, y, tz - 1, MineGen.AIR); Set(b, tx, y + 1, tz - 1, MineGen.AIR); }
                    Set(b, tx - 1, top + 1, tz, MineGen.DEEP_BRICK); Set(b, tx + 1, top + 2, tz - 1, MineGen.DEEP_CRACKED);
                }
                // 光る侵食：床と壁に、真ん中から広がる斑
                for (int k = 0; k < 18; k++)
                {
                    int x = cx - RX + 2 + MineGen.Range(rng, 2 * RX - 3), z = cz - RZ + 2 + MineGen.Range(rng, 2 * RZ - 3), r = 2 + MineGen.Range(rng, 3);
                    int yc = fy - 1 + MineGen.Range(rng, 3) * 6;
                    for (int y = yc - 2; y <= yc + 3; y++)
                        for (int dz = -r; dz <= r; dz++) for (int dx = -r; dx <= r; dx++)
                        {
                            if (dx * dx + dz * dz > r * r + 1) continue;
                            int xx = x + dx, zz = z + dz;
                            if (!MineGen.Inside(xx, y, zz) || !NextToAir(b, xx, y, zz)) continue;
                            byte v = b[MineGen.Index(xx, y, zz)];
                            if (v == MineGen.DEEP_BRICK || v == MineGen.DEEP_TILES || v == MineGen.DEEP_CRACKED)   // 石の都の床と壁だけ（洞窟の岩には広げない）
                                if (PropMath.Hash01(cz, xx, y, zz, 73) < 0.8f - 0.1f * (dx * dx + dz * dz)) b[MineGen.Index(xx, y, zz)] = MineGen.SCULK;
                        }
                }
                // 青い炎のランタン：参道の上の天井から鎖で、門の柱、回廊に
                for (int z = cz - RZ + 4; z <= cz + 12; z += 6) HangSoul(b, cx, fy + UP - 4, z, 6 + MineGen.Range(rng, 6));
                for (int sx = -1; sx <= 1; sx += 2) { Set(b, cx + sx * 5, fy, gz - 1, MineGen.SOUL_LANTERN); HangSoul(b, cx + sx * 10, fy + 10, cz - 10, 4); HangSoul(b, cx + sx * 10, fy + 10, cz + 6, 3); }
                for (int k = 0; k < 10; k++) AddProp(props, count, MODEL_CRYSTAL_TEAL, cx - 1.5f + MineGen.Range(rng, 4), fy, cz - RZ + 2.5f + MineGen.Range(rng, 2 * RZ - 6), k);
                for (int k = 0; k < 6; k++) AddProp(props, count, MODEL_STALACTITE, cx - 10.5f + MineGen.Range(rng, 21), fy + UP - 1, cz - 15.5f + MineGen.Range(rng, 31), k);
                Tunnel(b, cx, fy, cz - RZ - 1, 3, 12); Tunnel(b, cx + RX + 1, fy, cz - 10, 0, 12); Tunnel(b, cx - RX - 1, fy, cz + 4, 1, 12);
                return true;
            }
            if (st == ST_SUNKEN)
            {
                // 沈んだ地底村：地底湖の上に、丸太の脚で立つ小屋と、手すりの板の道。柱の上のランタン、桟橋とキノコ
                Air(b, cx - 14, fy, cz - 14, cx + 14, fy + 10, cz + 14);
                Dome(b, cx, fy + 10, cz, 12, 12, 6f);
                FillBox(b, cx - 14, fy - 3, cz - 14, cx + 14, fy - 1, cz + 14, MineGen.DEEP_WATER);
                FillBox(b, cx - 14, fy - 4, cz - 14, cx + 14, fy - 4, cz + 14, MineGen.GRAVEL);
                // 板の道（十字と、外まわりの輪）
                Boardwalk(b, cx - 14, cx + 14, cz, fy, true); Boardwalk(b, cz - 14, cz + 14, cx, fy, false);
                Boardwalk(b, cx - 8, cx + 8, cz - 8, fy, true); Boardwalk(b, cx - 8, cx + 8, cz + 8, fy, true);
                Boardwalk(b, cz - 8, cz + 8, cx - 8, fy, false); Boardwalk(b, cz - 8, cz + 8, cx + 8, fy, false);
                // 小屋（四隅。丸太の脚の上、瓦屋根、灯りの窓）
                for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2) StiltHut(b, rng, cx + sx * 11, fy, cz + sz * 11, sx, props, count);
                // 真ん中の広場（丸い板の床と、柱の上のランタン）
                FillBox(b, cx - 2, fy - 1, cz - 2, cx + 2, fy - 1, cz + 2, MineGen.PLANKS_DARK);
                for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2) { Set(b, cx + sx * 2, fy, cz + sz * 2, MineGen.POST); Set(b, cx + sx * 2, fy + 1, cz + sz * 2, MineGen.LANTERN); }
                AddProp(props, count, MODEL_WALL_LANTERN, cx + 0.5f, fy, cz + 0.5f, 0);
                // 桟橋（舟をつなぐ杭）
                for (int k = 0; k < 4; k++) Set(b, cx + 13, fy - 1 + (k % 2), cz - 4 + k * 3, MineGen.POST);
                AddProp(props, count, MODEL_MUSHROOM_BIG, cx - 12.5f, fy, cz + 3.5f, 0); AddProp(props, count, MODEL_MUSHROOM_BIG, cx + 12.5f, fy, cz - 3.5f, 1);
                for (int k = 0; k < 6; k++) AddProp(props, count, MODEL_GLOW_MOSS, cx - 6.5f + k * 2.5f, fy, cz - 0.5f + (k % 2) * 1.5f, k);
                Tunnel(b, cx + 15, fy, cz, 0, 12); Tunnel(b, cx - 15, fy, cz, 1, 12); Tunnel(b, cx, fy, cz + 15, 2, 12); Tunnel(b, cx, fy, cz - 15, 3, 12);
                return true;
            }
            if (st == ST_FORGE)
            {
                // ドワーフの鍛冶場：黒れんがの広間、太い梁の天井、大きな炉と煙突、溶岩の樋、焼き入れの水槽、道具棚、石炭の山
                Air(b, cx - 7, fy, cz - 7, cx + 7, fy + 7, cz + 7);
                FillBox(b, cx - 7, fy - 1, cz - 7, cx + 7, fy - 1, cz + 7, MineGen.DARK_TILES);
                for (int z = cz - 7; z <= cz + 7; z++) for (int x = cx - 7; x <= cx + 7; x++)
                    if (x == cx - 7 || x == cx + 7 || z == cz - 7 || z == cz + 7)
                        for (int y = fy; y <= fy + 6; y++) Set(b, x, y, z, (y == fy || y == fy + 6) ? MineGen.CARVED : (PropMath.Hash01(x, y, z, cx, 17) < 0.25f ? MineGen.CRACKED_BRICK : MineGen.DARK_BRICK));
                for (int k = -6; k <= 6; k += 3) { for (int z = cz - 6; z <= cz + 6; z++) Set(b, cx + k, fy + 6, z, MineGen.BEAM_Z); }   // 梁
                for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2) FillBox(b, cx + sx * 6, fy, cz + sz * 6, cx + sx * 6, fy + 5, cz + sz * 6, MineGen.LOG_DARK);
                // 炉：ひび割れれんがの箱、溶岩の火床、口のまわりは彫り石、上に煙突
                FillBox(b, cx - 3, fy, cz + 3, cx + 3, fy + 4, cz + 6, MineGen.CRACKED_BRICK);
                Air(b, cx - 2, fy + 1, cz + 4, cx + 2, fy + 3, cz + 5);
                FillBox(b, cx - 2, fy + 1, cz + 4, cx + 2, fy + 1, cz + 5, MineGen.LAVA);
                Air(b, cx - 1, fy + 1, cz + 3, cx + 1, fy + 3, cz + 3);
                for (int k = -2; k <= 2; k++) Set(b, cx + k, fy + 4, cz + 3, MineGen.CARVED);
                Set(b, cx - 2, fy + 3, cz + 3, MineGen.CARVED); Set(b, cx + 2, fy + 3, cz + 3, MineGen.CARVED);
                for (int k = -3; k <= 3; k++) Set(b, cx + k, fy + 5, cz + 3, MineGen.STAIRS_S);
                FillBox(b, cx - 1, fy + 5, cz + 4, cx + 1, fy + 7, cz + 6, MineGen.DARK_BRICK);
                Air(b, cx, fy + 5, cz + 5, cx, fy + 7, cz + 5);
                // 溶岩の樋（炉から床の溝を通って焼き入れ槽のほうへ）と焼き入れの水槽
                FillBox(b, cx - 6, fy - 1, cz + 1, cx - 3, fy - 1, cz + 1, MineGen.LAVA);
                FillBox(b, cx + 3, fy - 1, cz - 5, cx + 5, fy - 1, cz - 3, MineGen.WATER);
                for (int k = 2; k <= 6; k++) { Set(b, cx + k, fy, cz - 6, MineGen.SLAB_DARK); Set(b, cx + k, fy, cz - 2, MineGen.SLAB_DARK); }
                Set(b, cx + 2, fy, cz - 4, MineGen.SLAB_DARK); Set(b, cx + 6, fy, cz - 4, MineGen.SLAB_DARK);
                // 作業台（濃い板の半ブロック）と道具棚（柵）、石炭の山
                FillBox(b, cx - 6, fy, cz - 4, cx - 6, fy, cz - 1, MineGen.PLANKS_DARK);
                for (int z = cz - 4; z <= cz - 1; z++) { Set(b, cx - 6, fy + 1, z, MineGen.SLAB_PLANKS); Set(b, cx - 6, fy + 3, z, MineGen.FENCE_Z); }
                FillBox(b, cx - 5, fy, cz + 5, cx - 4, fy, cz + 6, MineGen.COAL); Set(b, cx - 5, fy + 1, cz + 6, MineGen.COAL);
                // 吊りランタン
                for (int k = -1; k <= 1; k += 2) { Set(b, cx + k * 3, fy + 5, cz - 3, MineGen.CHAIN); Set(b, cx + k * 3, fy + 4, cz - 3, MineGen.LANTERN); }
                AddProp(props, count, MODEL_ANVIL, cx - 2.5f, fy, cz + 0.5f, 1); AddProp(props, count, MODEL_ANVIL, cx + 1.5f, fy, cz - 0.5f, 3);
                AddProp(props, count, MODEL_CRATES, cx - 5.5f, fy, cz - 5.5f, 0); AddProp(props, count, MODEL_BARREL, cx - 3.5f, fy, cz - 5.8f, 0);
                AddProp(props, count, MODEL_LOOT_CHEST, cx + 5.5f, fy, cz + 4.5f, 3);
                AddProp(props, count, MODEL_BRAZIER, cx + 4.5f, fy, cz + 1.5f, 0);
                Air(b, cx - 1, fy, cz - 7, cx + 1, fy + 2, cz - 7); Air(b, cx + 7, fy, cz - 3, cx + 7, fy + 2, cz - 2);
                Tunnel(b, cx, fy, cz - 8, 3, 12); Tunnel(b, cx + 8, fy, cz - 3, 0, 10);
                return true;
            }
            if (st == ST_LAVAFALL)
            {
                // 溶岩の大滝：黒い岩の段々から落ちる溶岩、湖の上の吊り橋と見張り台
                Air(b, cx - 9, fy, cz - 9, cx + 9, fy + 15, cz + 9);
                Dome(b, cx, fy + 15, cz, 6, 6, 5f);
                FillBox(b, cx - 9, fy - 2, cz - 9, cx + 9, fy - 1, cz + 9, MineGen.LAVA);
                for (int z = cz - 9; z <= cz + 9; z++) for (int x = cx - 9; x <= cx + 9; x++)
                {
                    int ax = x > cx ? x - cx : cx - x, az = z > cz ? z - cz : cz - z; int e = ax > az ? ax : az;
                    if (e >= 8 && PropMath.Hash01(x, 0, z, cx, 23) < 0.6f) Set(b, x, fy - 1, z, MineGen.MAGMA);
                }
                // 奥の壁（+X）：黒い岩の段々。段ごとに溶岩が流れ落ちる
                for (int t = 0; t < 4; t++)
                {
                    int x0 = cx + 9 - t, yTop = fy + 3 + t * 3;
                    FillBox(b, x0, fy - 1, cz - 6, x0, yTop, cz + 6, MineGen.BLACKROCK);
                    for (int z = cz - 2; z <= cz + 2; z++) { Set(b, x0, yTop, z, MineGen.LAVA); Set(b, x0 - 1, yTop - 1, z, MineGen.AIR); }
                    FillBox(b, x0 - 1, fy, cz - 1, x0 - 1, yTop - 1, cz + 1, MineGen.LAVA);
                }
                FillBox(b, cx + 10, fy, cz - 1, cx + 10, fy + 15, cz + 1, MineGen.LAVA);
                FillBox(b, cx - 1, fy, cz + 10, cx + 1, fy + 15, cz + 10, MineGen.LAVA);
                // 吊り橋（-X から真ん中の島へ、島から -Z へ）。板の半ブロックに柵、鎖で天井から
                for (int x = cx - 9; x <= cx - 2; x++) { Set(b, x, fy, cz, MineGen.SLAB_PLANKS); Set(b, x, fy + 1, cz - 1, MineGen.FENCE_X); Set(b, x, fy + 1, cz + 1, MineGen.FENCE_X); }
                for (int z = cz - 9; z <= cz - 2; z++) { Set(b, cx, fy, z, MineGen.SLAB_PLANKS); Set(b, cx - 1, fy + 1, z, MineGen.FENCE_Z); Set(b, cx + 1, fy + 1, z, MineGen.FENCE_Z); }
                for (int k = 3; k <= 8; k += 5)
                {
                    for (int y = fy + 2; y < fy + 14 && !Solid(b, cx - k, y, cz - 1); y++) { Set(b, cx - k, y, cz - 1, MineGen.CHAIN); Set(b, cx - k, y, cz + 1, MineGen.CHAIN); }
                    for (int y = fy + 2; y < fy + 14 && !Solid(b, cx - 1, y, cz - k); y++) { Set(b, cx - 1, y, cz - k, MineGen.CHAIN); Set(b, cx + 1, y, cz - k, MineGen.CHAIN); }
                }
                // 真ん中の島：黒い岩の台に見張り台（柱・板・屋根）
                FillBox(b, cx - 1, fy - 2, cz - 1, cx + 1, fy - 1, cz + 1, MineGen.BLACKROCK);
                FillBox(b, cx - 1, fy, cz - 1, cx + 1, fy, cz + 1, MineGen.BRICK);
                for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2) FillBox(b, cx + sx, fy + 1, cz + sz, cx + sx, fy + 3, cz + sz, MineGen.POST);
                PyramidRoof(b, cx, fy + 4, cz, 1);
                Set(b, cx, fy + 3, cz, MineGen.LANTERN);
                for (int k = 0; k < 8; k++) AddProp(props, count, MODEL_CRYSTAL_RED, cx - 8.5f + MineGen.Range(rng, 2) * 17, fy, cz - 8.5f + MineGen.Range(rng, 18), k);
                AddProp(props, count, MODEL_LOOT_CHEST, cx + 0.5f, fy + 1, cz + 0.6f, 0);
                Tunnel(b, cx - 10, fy, cz, 1, 12); Tunnel(b, cx, fy, cz - 10, 3, 12);
                return true;
            }
            if (st == ST_BONES)
            {
                Air(b, cx - 6, fy, cz - 12, cx + 6, fy + 10, cz + 12);
                Dome(b, cx, fy + 10, cz, 0, 12, 5f);
                FillBox(b, cx, fy + 8, cz - 9, cx, fy + 8, cz + 7, MineGen.BONE);                      // 背骨
                for (int z = cz - 8; z <= cz + 5; z += 3)                                             // あばら骨
                    for (int t = 0; t <= 12; t++)
                    {
                        float a = t / 12f * Mathf.PI * 0.5f;
                        int ox = Mathf.RoundToInt(Mathf.Sin(a) * 5f), oy = Mathf.RoundToInt(Mathf.Cos(a) * 8f);
                        Set(b, cx + ox, fy + oy, z, MineGen.BONE); Set(b, cx - ox, fy + oy, z, MineGen.BONE);
                    }
                Shell(b, cx - 3, fy, cz + 7, cx + 3, fy + 6, cz + 12, MineGen.BONE);                   // 頭の骨
                Air(b, cx - 2, fy + 4, cz + 7, cx - 1, fy + 4, cz + 7); Air(b, cx + 1, fy + 4, cz + 7, cx + 2, fy + 4, cz + 7);
                Air(b, cx - 1, fy, cz + 7, cx + 1, fy + 1, cz + 7);
                Set(b, cx - 2, fy + 1, cz + 11, MineGen.DIAMOND); Set(b, cx + 2, fy + 1, cz + 11, MineGen.RED); Set(b, cx, fy + 3, cz + 11, MineGen.GOLD);
                AddProp(props, count, MODEL_LOOT_CHEST, cx + 0.5f, fy + 1, cz + 10.4f, 2);   // 頭の骨の床（骨のブロック）の上
                AddProp(props, count, MODEL_CRYSTAL_RED, cx - 1f, fy + 1, cz + 8.5f, 0); AddProp(props, count, MODEL_CRYSTAL_RED, cx + 2f, fy + 1, cz + 8.5f, 0);   // 目の奥の光（骨の床の上）
                for (int k = 0; k < 5; k++) AddProp(props, count, MODEL_MUSHROOM_SMALL, cx - 4.5f + MineGen.Range(rng, 10), fy, cz - 10.5f + MineGen.Range(rng, 16), k);
                AddProp(props, count, MODEL_STALAGMITE, cx - 4.5f, fy, cz - 10.5f, 0); AddProp(props, count, MODEL_STALAGMITE, cx + 3.5f, fy, cz - 11.5f, 1);
                // 牙（頭の前に弧を描いて上へ）と脚の骨
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int t = 0; t <= 8; t++) Set(b, cx + sx * (2 + t / 3), fy + 2 + t / 2, cz + 12 - t / 4 + (t > 5 ? -1 : 0), MineGen.BONE);
                for (int sx = -1; sx <= 1; sx += 2) for (int q = 0; q < 2; q++) { int z = cz - 6 + q * 8; FillBox(b, cx + sx * 5, fy, z, cx + sx * 5, fy + 1, z, MineGen.BONE); Set(b, cx + sx * 4, fy + 2, z, MineGen.BONE); }
                // 発掘の跡：足場（柱と板）、掘り出しの砂利、ランタン、ロープの柵
                for (int z = cz - 10; z <= cz - 7; z++) for (int x = cx - 5; x <= cx - 3; x++) Set(b, x, fy - 1, z, MineGen.GRAVEL);
                for (int q = 0; q < 2; q++) { int x = cx + 3 + q * 2; FillBox(b, x, fy, cz - 4, x, fy + 4, cz - 4, MineGen.POST); FillBox(b, x, fy, cz - 1, x, fy + 4, cz - 1, MineGen.POST); }
                for (int z = cz - 4; z <= cz - 1; z++) { Set(b, cx + 3, fy + 5, z, MineGen.SLAB_PLANKS); Set(b, cx + 4, fy + 5, z, MineGen.SLAB_PLANKS); Set(b, cx + 5, fy + 5, z, MineGen.SLAB_PLANKS); }
                Set(b, cx + 4, fy + 4, cz - 2, MineGen.CHAIN); Set(b, cx + 4, fy + 3, cz - 2, MineGen.LANTERN);
                for (int z = cz - 11; z <= cz - 6; z++) Set(b, cx - 2, fy, z, MineGen.FENCE_Z);
                Set(b, cx - 2, fy + 1, cz - 11, MineGen.LANTERN);
                AddProp(props, count, MODEL_CRATES, cx - 4.5f, fy, cz - 4.5f, 1); AddProp(props, count, MODEL_SACKS, cx + 4.5f, fy, cz - 6.5f, 0);
                Tunnel(b, cx, fy, cz - 12, 3, 12); Tunnel(b, cx + 6, fy, cz, 0, 12);
                return true;
            }
            if (st == ST_CATACOMB)
            {
                // 地下墓地の谷（参考：暗い苔むしたレンガの廃墟が両側にそびえる深い谷。崩れたアーチの橋から鎖が垂れ、
                // 壁ぞいの階段が暗い水へ下りる。壁のところどころに青緑に光る筋）
                const int W = 6, L = 11, DN = 9, UP = 13;
                for (int y = fy - DN; y <= fy + UP; y++) for (int z = cz - L; z <= cz + L; z++) for (int x = cx - W - 1; x <= cx + W + 1; x++)
                {
                    float wob = (PropMath.Hash01(cx, x / 2, y / 3, z / 3, 21) - 0.5f) * 2f;
                    if (Mathf.Abs(x - cx) <= W + wob) Set(b, x, y, z, MineGen.AIR);
                }
                // 両側の壁：廃墟の建物の正面（暗いレンガ・ひび・苔・光る筋）
                for (int y = fy - DN - 1; y <= fy + UP + 1; y++) for (int z = cz - L - 1; z <= cz + L + 1; z++) for (int x = cx - W - 4; x <= cx + W + 4; x++)
                {
                    if (!MineGen.Inside(x, y, z) || MineGen.IsBorder(x, y, z) || b[MineGen.Index(x, y, z)] == MineGen.AIR) continue;
                    if (!NextToAir(b, x, y, z) && !NextToAir(b, x + 1, y, z) && !NextToAir(b, x - 1, y, z)) continue;
                    float r = PropMath.Hash01(cz, x, y, z, 33);
                    b[MineGen.Index(x, y, z)] = r < 0.04f ? MineGen.SCULK : r < 0.20f ? MineGen.DEEP_CRACKED : MineGen.DEEP_BRICK;
                }
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    int wx = cx + sx * (W + 1);                                                           // 壁の面（谷の側）
                    // 付け柱（彫った石の縦の帯）と、階ごとの軒（半ブロック）
                    for (int z = cz - L + 2; z <= cz + L - 2; z += 5)
                        for (int y = fy - DN; y <= fy + UP; y++) if (!Solid(b, wx - sx, y, z)) Set(b, wx - sx, y, z, (y - fy) % 5 == 0 ? MineGen.DEEP_CHISELED : MineGen.DEEP_BRICK);
                    for (int y = fy + 4; y <= fy + UP; y += 5)
                        for (int z = cz - L; z <= cz + L; z++) if (!Solid(b, wx - sx, y, z) && PropMath.Hash01(cx, sx, y, z, 41) < 0.8f) Set(b, wx - sx, y, z, MineGen.DEEP_SLAB);
                    // 窓：細長い暗い穴（奥は空洞）。4 つに 1 つだけ灯りが残っている
                    for (int z = cz - L + 4; z <= cz + L - 4; z += 5)
                        for (int y = fy + 1; y <= fy + UP - 3; y += 5)
                        {
                            Air(b, Mathf.Min(wx, wx + sx * 2), y, z, Mathf.Max(wx, wx + sx * 2), y + 2, z);
                            if (PropMath.Hash01(cz, sx, y, z, 43) < 0.25f) Set(b, wx + sx * 2, y + 1, z, MineGen.WINDOW_LIT);
                        }
                }
                FillBox(b, cx - W, fy - DN - 1, cz - L, cx + W, fy - DN - 1, cz + L, MineGen.DEEP_WATER);  // 底の暗い水
                for (int k = 0; k < 7; k++) Set(b, cx - W + 1 + MineGen.Range(rng, 2 * W - 1), fy - DN - 1, cz - L + 1 + MineGen.Range(rng, 2 * L - 1), MineGen.SCULK);   // 飛び石
                // 崩れたアーチの橋：両側から張り出し、真ん中が落ちている。折れた端から鎖が垂れる
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int k = 2; k <= W + 1; k++)
                    {
                        int x = cx + sx * k;
                        int depth = Mathf.RoundToInt(3f * ((k - 2f) / (W - 1f)) * ((k - 2f) / (W - 1f)));
                        for (int z = cz - 1; z <= cz + 1; z++)
                        {
                            Set(b, x, fy - 1, z, k == 2 ? MineGen.DEEP_CRACKED : MineGen.DEEP_BRICK);
                            for (int d = 1; d <= depth; d++) Set(b, x, fy - 1 - d, z, MineGen.DEEP_BRICK);
                        }
                        if (k == 2) for (int d = 0; d < 5; d++) { Set(b, x, fy - 2 - d, cz - 1, MineGen.CHAIN); Set(b, x, fy - 3 - d, cz + 1, MineGen.CHAIN); }
                        if (k % 2 == 0) { Set(b, x, fy, cz - 1, MineGen.DEEP_SLAB); Set(b, x, fy, cz + 1, MineGen.DEEP_SLAB); }   // 欄干の名残
                    }
                Set(b, cx - 1, fy - 1, cz, MineGen.SCULK); Set(b, cx + 1, fy - 1, cz + 1, MineGen.SCULK);   // 落ちかけの欠片
                // 壁ぞいの階段（橋のたもとから底へ）。段は階段のブロック
                for (int k = 0; k <= DN; k++)
                {
                    int sz = cz + 2 + k, sy = fy - 1 - k;
                    if (sz > cz + L) break;
                    for (int x = cx - W; x <= cx - W + 2; x++) { Set(b, x, sy, sz, MineGen.DEEP_STAIRS_N); Set(b, x, sy - 1, sz, MineGen.DEEP_BRICK); }
                    Air(b, cx - W, sy + 1, sz, cx - W + 2, sy + 3, sz);
                }
                // 上の段の回廊（片側の壁から張り出し、手すりの代わりに折れた柱）
                FillBox(b, cx + W - 1, fy + 6, cz - L, cx + W, fy + 6, cz + L, MineGen.DEEP_BRICK);
                for (int z = cz - L + 1; z <= cz + L - 1; z += 3) Set(b, cx + W - 1, fy + 7, z, PropMath.Hash01(cx, 7, fy, z, 3) < 0.5f ? MineGen.DEEP_COLUMN : MineGen.DEEP_SLAB);
                // 天井から垂れる長い鎖と、鎖の先のランタン（数か所だけ）
                for (int k = 0; k < 6; k++)
                {
                    int x = cx - W + 2 + MineGen.Range(rng, 2 * W - 3), z = cz - L + 2 + MineGen.Range(rng, 2 * L - 3);
                    HangSoul(b, x, fy + UP - 2, z, 4 + MineGen.Range(rng, 6));
                    if (k % 2 == 0) Set(b, x, fy + UP - 1 - (4 + k), z, MineGen.AIR);   // 先のランタンを外した鎖もある
                }
                // 宝と光
                AddProp(props, count, MODEL_LOOT_CHEST, cx + W - 0.5f, fy + 7, cz + 0.5f, 1);
                AddProp(props, count, MODEL_LOOT_CHEST, cx - W + 1.5f, fy - DN, cz + L - 1.5f, 2);
                AddProp(props, count, MODEL_COFFIN, cx + 3.5f, fy, cz + 0.5f, 1); AddProp(props, count, MODEL_COFFIN, cx - 4.5f, fy, cz - 0.5f, 3);
                for (int k = 0; k < 8; k++) AddProp(props, count, MODEL_CRYSTAL_TEAL, cx - W + 1.5f + MineGen.Range(rng, 2 * W - 2), fy - DN, cz - L + 1.5f + MineGen.Range(rng, 2 * L - 2), k);
                // 壁の埋葬棚（谷の下半分。2 マスの横穴が段々に並び、奥に骨、下の段には棺）
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int y = fy - DN + 1; y <= fy - 3; y += 3)
                        for (int z = cz - L + 2; z <= cz + L - 3; z += 3)
                        {
                            int wx = cx + sx * (W + 1);
                            Air(b, Mathf.Min(wx, wx + sx), y, z, Mathf.Max(wx, wx + sx), y, z + 1);
                            Set(b, wx + sx * 2, y, z, MineGen.BONE); Set(b, wx + sx * 2, y, z + 1, MineGen.BONE);
                            Set(b, wx, y + 1, z, MineGen.DEEP_CHISELED); Set(b, wx, y + 1, z + 1, MineGen.DEEP_CHISELED);   // 横穴の上の彫った石（棚の列が見える）
                            Set(b, wx, y, z - 1, MineGen.DEEP_TILES); Set(b, wx, y, z + 2, MineGen.DEEP_TILES);
                            Set(b, wx - sx * 0, y - 1, z, MineGen.DEEP_SLAB);
                            if (y == fy - DN + 1 && ((z - cz) & 3) == 0) AddProp(props, count, MODEL_COFFIN, wx + sx * 0.5f + 0.5f, y, z + 1f, sx > 0 ? 1 : 3);
                        }
                // 2 本目の崩れた橋（上の段、片側だけ残る）
                for (int k = 1; k <= W; k++) for (int z = cz - 7; z <= cz - 6; z++) { Set(b, cx + W + 1 - k, fy + 8, z, MineGen.DEEP_BRICK); if (k == W) for (int d = 0; d < 4; d++) Set(b, cx + 1, fy + 7 - d, z, MineGen.CHAIN); }
                for (int k = 0; k < 2; k++) AddProp(props, count, MODEL_GLOW_MOSS, cx + 3.5f + k, fy, cz + 1.5f, k);
                for (int k = 0; k < 4; k++) AddProp(props, count, MODEL_WALL_LANTERN, cx - W + 0.5f, fy - 2 - k * 2, cz + 3.5f + k * 2, 3);
                Tunnel(b, cx - W - 2, fy, cz, 1, 10); Tunnel(b, cx + W + 2, fy, cz, 0, 10); Tunnel(b, cx, fy, cz - L - 1, 3, 10); Tunnel(b, cx, fy, cz + L + 1, 2, 10);
                return true;
            }
            if (st == ST_FORTRESS)
            {
                // 地底の砦：溶岩の堀に囲まれた城壁（狭間・歩廊）、四隅の塔（とがった屋根）、鎖の跳ね橋と門、灯りの窓の本丸
                Air(b, cx - 12, fy, cz - 12, cx + 12, fy + 13, cz + 12);
                Dome(b, cx, fy + 13, cz, 6, 6, 6f);
                FillBox(b, cx - 12, fy - 1, cz - 12, cx + 12, fy - 1, cz + 12, MineGen.DEEP_TILES);
                for (int k = -11; k <= 11; k++)                                                              // 堀
                {
                    FillBox(b, cx + k, fy - 2, cz - 11, cx + k, fy - 1, cz - 10, MineGen.LAVA); FillBox(b, cx + k, fy - 2, cz + 10, cx + k, fy - 1, cz + 11, MineGen.LAVA);
                    FillBox(b, cx - 11, fy - 2, cz + k, cx - 10, fy - 1, cz + k, MineGen.LAVA); FillBox(b, cx + 10, fy - 2, cz + k, cx + 11, fy - 1, cz + k, MineGen.LAVA);
                }
                // 城壁（2 マス厚）と歩廊、狭間
                for (int k = -8; k <= 8; k++)
                    for (int t = 0; t < 2; t++)
                    {
                        int o = 8 - t;
                        FillBox(b, cx + k, fy, cz - o, cx + k, fy + 4, cz - o, MineGen.DEEP_BRICK); FillBox(b, cx + k, fy, cz + o, cx + k, fy + 4, cz + o, MineGen.DEEP_BRICK);
                        FillBox(b, cx - o, fy, cz + k, cx - o, fy + 4, cz + k, MineGen.DEEP_BRICK); FillBox(b, cx + o, fy, cz + k, cx + o, fy + 4, cz + k, MineGen.DEEP_BRICK);
                    }
                for (int k = -8; k <= 8; k++)
                {
                    if ((k & 1) == 0) { Set(b, cx + k, fy + 5, cz - 8, MineGen.DEEP_BRICK); Set(b, cx + k, fy + 5, cz + 8, MineGen.DEEP_BRICK); Set(b, cx - 8, fy + 5, cz + k, MineGen.DEEP_BRICK); Set(b, cx + 8, fy + 5, cz + k, MineGen.DEEP_BRICK); }
                    Set(b, cx + k, fy + 2, cz - 8, PropMath.Hash01(cx, k, 2, 8, 61) < 0.2f ? MineGen.DEEP_CRACKED : MineGen.DEEP_BRICK);
                    Set(b, cx + k, fy + 1, cz - 9, MineGen.DEEP_CHISELED);                                         // 外の帯
                }
                for (int k = 0; k < 4; k++) for (int x = cx - 6; x <= cx - 5; x++) Set(b, x, fy + k, cz - 6 + k, MineGen.DEEP_STAIRS_S);   // 歩廊へ上る階段
                // 四隅の塔
                for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2) CityTower(b, cx + sx * 8, fy, cz + sz * 8, 9, true);
                // 門（鉄格子の代わりの鎖の幕）と、鎖で上げた跳ね橋
                Air(b, cx - 1, fy, cz - 8, cx + 1, fy + 2, cz - 7);
                for (int x = cx - 1; x <= cx + 1; x++) { Set(b, x, fy + 2, cz - 8, MineGen.CHAIN); Set(b, x, fy + 3, cz - 8, MineGen.DEEP_CHISELED); }
                FillBox(b, cx - 1, fy - 1, cz - 11, cx + 1, fy - 1, cz - 9, MineGen.PLANKS_DARK);
                for (int k = 0; k < 4; k++) { Set(b, cx - 2, fy + k, cz - 9, MineGen.CHAIN); Set(b, cx + 2, fy + k, cz - 9, MineGen.CHAIN); }
                // 本丸（灯りの窓・瓦屋根）と宝物庫
                Shell(b, cx - 4, fy - 1, cz - 1, cx + 4, fy + 6, cz + 6, MineGen.DEEP_BRICK);
                for (int x = cx - 3; x <= cx + 3; x += 2) { Set(b, x, fy + 4, cz - 1, MineGen.WINDOW_LIT); Set(b, x, fy + 4, cz + 6, MineGen.WINDOW_LIT); }
                for (int x = cx - 4; x <= cx + 4; x++) Set(b, x, fy + 6, cz - 1, MineGen.DEEP_CHISELED);
                PyramidRoof(b, cx, fy + 7, cz + 2, 4, true);
                Air(b, cx - 1, fy, cz - 1, cx + 1, fy + 2, cz - 1);
                AddProp(props, count, MODEL_VAULT_DOOR, cx + 0.5f, fy, cz - 0.5f, 0);
                AddProp(props, count, MODEL_LOOT_CHEST, cx - 1.5f, fy, cz + 4.6f, 2); AddProp(props, count, MODEL_LOOT_CHEST, cx + 2.5f, fy, cz + 4.6f, 2);
                AddProp(props, count, MODEL_BANNER, cx - 2.5f, fy + 1, cz - 8.6f, 0); AddProp(props, count, MODEL_BANNER, cx + 3.5f, fy + 1, cz - 8.6f, 0);
                AddProp(props, count, MODEL_BRAZIER, cx - 5.5f, fy, cz - 5.5f, 0); AddProp(props, count, MODEL_BRAZIER, cx + 6.5f, fy, cz - 5.5f, 0);
                AddProp(props, count, MODEL_STATUE, cx - 2.5f, fy, cz - 4.5f, 0); AddProp(props, count, MODEL_STATUE, cx + 3.5f, fy, cz - 4.5f, 0);
                Tunnel(b, cx, fy, cz - 13, 3, 12); Tunnel(b, cx + 13, fy, cz, 0, 10);
                return true;
            }
            if (st == ST_CANYON)
            {
                // 大坑の足場（参考：深い竪穴の上で、レールの木の橋が十字に交わる。下の段にも橋、吊られた足場、柱の脚）
                const int R = 13, D = 15;
                for (int y = fy - D; y <= fy + 7; y++)                                                // 段々に広がる竪穴（下ほど細い）
                {
                    float r = y < fy ? R - (fy - y) * 0.35f : R;
                    for (int z = cz - R; z <= cz + R; z++) for (int x = cx - R; x <= cx + R; x++)
                    {
                        float dx = x - cx, dz = z - cz;
                        float d = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) * 0.6f + Mathf.Sqrt(dx * dx + dz * dz) * 0.4f;   // 角の丸い四角
                        if (d <= r + PropMath.Hash01(cx, x, y / 3, z, 5) * 1.5f) Set(b, x, y, z, MineGen.AIR);
                    }
                }
                Dome(b, cx, fy + 7, cz, 6, 6, 6f);
                FillBox(b, cx - 8, fy - D - 1, cz - 8, cx + 8, fy - D - 1, cz + 8, layer >= 2 ? MineGen.LAVA : MineGen.WATER);   // 底
                for (int k = 0; k < 30; k++) Set(b, cx - 8 + MineGen.Range(rng, 17), fy - D, cz - 8 + MineGen.Range(rng, 17), MineGen.GRAVEL);   // がれき
                // 竪穴の壁の地層（3 段ごとに色のちがう石の帯。鉱石はそのまま）
                for (int y = fy - D; y <= fy + 7; y++) for (int z = cz - R - 2; z <= cz + R + 2; z++) for (int x = cx - R - 2; x <= cx + R + 2; x++)
                {
                    if (!MineGen.Inside(x, y, z) || MineGen.IsBorder(x, y, z)) continue;
                    byte v = b[MineGen.Index(x, y, z)];
                    if (!MineGen.IsGround(v) || !NextToAir(b, x, y, z)) continue;
                    int band = ((y - (fy - D)) / 3 + (int)(PropMath.Hash01(cx, x / 4, 0, z / 4, 9) * 1.5f)) % 4;
                    b[MineGen.Index(x, y, z)] = band == 0 ? MineGen.HARDSTONE : band == 1 ? MineGen.STONE : band == 2 ? MineGen.DIRT : MineGen.GRAVEL;
                }
                // 上の段：十字の橋（濃い板の床と手すり）と、下の段の 2 本の橋
                TrestleBridge(b, cx - R, cx + R, cz, fy - 1, true, fy - D);
                TrestleBridge(b, cz - R, cz + R, cx, fy - 1, false, fy - D);
                TrestleBridge(b, cx - R + 2, cx + R - 2, cz + 6, fy - 8, true, fy - D);
                TrestleBridge(b, cz - R + 2, cz + R - 2, cx - 6, fy - 8, false, fy - D);
                // 交差の真ん中は手すりを抜く
                for (int k = -1; k <= 1; k++) { Set(b, cx + k, fy, cz - 2, MineGen.AIR); Set(b, cx + k, fy, cz + 2, MineGen.AIR); Set(b, cx - 2, fy, cz + k, MineGen.AIR); Set(b, cx + 2, fy, cz + k, MineGen.AIR); }
                Air(b, cx - 1, fy, cz - 1, cx + 1, fy + 2, cz + 1);
                // 橋のたもとの柱の上にランタン、橋の下に鎖で吊ったランタン
                for (int k = -R + 2; k <= R - 2; k += 6)
                {
                    if (Mathf.Abs(k) < 3) continue;
                    Set(b, cx + k, fy, cz - 2, MineGen.POST); Set(b, cx + k, fy + 1, cz - 2, MineGen.LANTERN);
                    Set(b, cx + 2, fy, cz + k, MineGen.POST); Set(b, cx + 2, fy + 1, cz + k, MineGen.LANTERN);
                    for (int c = 0; c < 3; c++) Set(b, cx + k, fy - 2 - c, cz, c == 2 ? MineGen.LANTERN : MineGen.CHAIN);
                }
                // レール・トロッコ・灯り
                for (int k = -R + 1; k <= R - 1; k += 2)
                {
                    if (Mathf.Abs(k) > 1) { AddProp(props, count, MODEL_RAIL, cx + k + 0.5f, fy, cz + 0.5f, 1); AddProp(props, count, MODEL_RAIL, cx + 0.5f, fy, cz + k + 0.5f, 0); }
                }
                AddProp(props, count, MODEL_MINECART, cx - 6.5f, fy, cz + 0.5f, 1); AddProp(props, count, MODEL_MINECART, cx + 0.5f, fy, cz + 8.5f, 0);
                AddProp(props, count, MODEL_CRATES, cx + 7.5f, fy, cz + 1.5f, 0); AddProp(props, count, MODEL_BARREL, cx - 1.5f, fy, cz - 9.5f, 0);
                for (int k = -R + 2; k <= R - 2; k += 6)
                {
                    AddProp(props, count, MODEL_WALL_LANTERN, cx + k + 0.5f, fy, cz + 2.4f, 0);
                    AddProp(props, count, MODEL_WALL_LANTERN, cx + 2.4f, fy, cz + k + 0.5f, 1);
                    AddProp(props, count, MODEL_WALL_LANTERN, cx + k + 0.5f, fy - 7, cz + 5.5f, 0);
                }
                // 吊られた足場（3×3 の板と手すり、四隅から天井へ鎖）と、その上の宝箱
                for (int q = 0; q < 2; q++)
                {
                    int hx = cx + (q == 0 ? 8 : -9), hz = cz + (q == 0 ? -8 : 9), hy = fy - 4 - q * 5;
                    FillBox(b, hx - 1, hy, hz - 1, hx + 1, hy, hz + 1, MineGen.PLANKS_DARK);
                    for (int k = -1; k <= 1; k++) { Set(b, hx + k, hy + 1, hz - 1, MineGen.FENCE_X); Set(b, hx + k, hy + 1, hz + 1, MineGen.FENCE_X); }
                    Set(b, hx - 1, hy + 1, hz, MineGen.FENCE_Z);
                    for (int sx = -1; sx <= 1; sx += 2)
                        for (int y = hy + 2; y < fy + 9 && !Solid(b, hx + sx, y, hz + sx); y++) Set(b, hx + sx, y, hz + sx, MineGen.CHAIN);
                    Set(b, hx, hy - 1, hz, MineGen.LANTERN);
                    AddProp(props, count, MODEL_LOOT_CHEST, hx + 0.5f, hy + 1, hz + 0.5f, q);
                }
                // 壁ぞいの灯り（2 段の輪）と、段々の岩棚に光る苔（竪穴の深さが見える）
                for (int ring = 0; ring < 2; ring++)
                {
                    int ry = ring == 0 ? fy + 2 : fy - 9;
                    for (int k = 0; k < 12; k++)
                    {
                        float a = k * Mathf.PI / 6f;
                        float wx = Mathf.Cos(a), wz = Mathf.Sin(a);
                        for (float d = 6f; d < R + 4; d += 0.5f)
                        {
                            int x = cx + Mathf.RoundToInt(wx * d), z = cz + Mathf.RoundToInt(wz * d);
                            if (!Solid(b, x, ry, z)) continue;
                            int px = cx + Mathf.RoundToInt(wx * (d - 1)), pz = cz + Mathf.RoundToInt(wz * (d - 1));
                            int rot = Mathf.Abs(wx) > Mathf.Abs(wz) ? (wx > 0 ? 1 : 3) : (wz > 0 ? 2 : 0);
                            AddProp(props, count, MODEL_WALL_LANTERN, px + 0.5f, ry, pz + 0.5f, rot);
                            break;
                        }
                    }
                }
                for (int k = 0; k < 14; k++)
                {
                    float a = MineGen.Range(rng, 360) * Mathf.Deg2Rad; int y = fy - 2 - MineGen.Range(rng, D - 3);
                    for (float d = 4f; d < R + 4; d += 0.5f)
                    {
                        int x = cx + Mathf.RoundToInt(Mathf.Cos(a) * d), z = cz + Mathf.RoundToInt(Mathf.Sin(a) * d);
                        if (!Solid(b, x, y, z)) continue;
                        int px = cx + Mathf.RoundToInt(Mathf.Cos(a) * (d - 1)), pz = cz + Mathf.RoundToInt(Mathf.Sin(a) * (d - 1));
                        AddProp(props, count, layer >= 2 ? MODEL_CRYSTAL_RED : MODEL_CRYSTAL_TEAL, px + 0.5f, FloorBelow(b, px, y, pz), pz + 0.5f, k);
                        break;
                    }
                }
                // 吊りリフト（手すりの箱を鎖で滑車の梁から吊る。もう一台は下の段に）
                for (int q = 0; q < 2; q++)
                {
                    int lx = cx + (q == 0 ? -8 : 7), lz = cz + (q == 0 ? 7 : -6), ly = fy - 3 - q * 7;
                    FillBox(b, lx - 1, ly, lz - 1, lx + 1, ly, lz + 1, MineGen.PLANKS_DARK);
                    for (int k = -1; k <= 1; k++) { Set(b, lx + k, ly + 1, lz - 1, MineGen.FENCE_X); Set(b, lx + k, ly + 1, lz + 1, MineGen.FENCE_X); }
                    Set(b, lx - 1, ly + 1, lz, MineGen.FENCE_Z); Set(b, lx + 1, ly + 1, lz, MineGen.FENCE_Z);
                    for (int x = lx - 1; x <= lx + 1; x++) Set(b, x, ly + 3, lz, MineGen.BEAM_X);                  // 吊り金具の梁
                    for (int y = ly + 2; y <= ly + 2; y++) { Set(b, lx - 1, y, lz, MineGen.CHAIN); Set(b, lx + 1, y, lz, MineGen.CHAIN); }
                    int y2 = ly + 4; while (y2 < fy + 8 && !Solid(b, lx, y2, lz)) { Set(b, lx, y2, lz, MineGen.CHAIN); y2++; }
                    if (Solid(b, lx, y2, lz)) Set(b, lx, y2 - 1, lz, MineGen.LOG_DARK);                       // 滑車
                    AddProp(props, count, MODEL_CRATES, lx + 0.5f, ly + 1, lz + 0.5f, q);
                }
                for (int k = 0; k < 6; k++) AddProp(props, count, MODEL_STALACTITE, cx - 9.5f + MineGen.Range(rng, 19), fy + 6, cz - 9.5f + MineGen.Range(rng, 19), k);
                for (int k = 0; k < 4; k++) AddProp(props, count, layer >= 2 ? MODEL_CRYSTAL_RED : MODEL_GLOW_MOSS, cx - 6.5f + k * 4, fy - D, cz - 3.5f + (k % 2) * 6, k);   // 底の光
                Tunnel(b, cx - R - 1, fy, cz, 1, 12); Tunnel(b, cx + R + 1, fy, cz, 0, 12); Tunnel(b, cx, fy, cz - R - 1, 3, 12); Tunnel(b, cx, fy, cz + R + 1, 2, 12);
                Tunnel(b, cx - 8, fy - D, cz, 1, 12);                                                 // 底から別の洞窟へ（落ちても出られる）
                return true;
            }
            if (st == ST_NUSHI_DEN)
            {
                // ハンターの寝床：低い丸天井の巣。床に宝石の山（虹色・ダイヤ）と宝箱。ハンターがここで眠っている
                for (int y = fy; y <= fy + 6; y++) for (int z = cz - 7; z <= cz + 7; z++) for (int x = cx - 7; x <= cx + 7; x++)
                {
                    float dx = (x - cx) / 7.5f, dz = (z - cz) / 7.5f, dy = (y - fy) / 6.5f;
                    if (dx * dx + dz * dz + dy * dy <= 1f) Set(b, x, y, z, MineGen.AIR);
                }
                for (int k = 0; k < 16; k++)
                {
                    int x = cx - 5 + MineGen.Range(rng, 11), z = cz - 5 + MineGen.Range(rng, 11);
                    if ((x - cx) * (x - cx) + (z - cz) * (z - cz) < 4) continue;   // 真ん中はハンターの寝る所
                    Set(b, x, fy, z, MineGen.Range(rng, 3) == 0 ? MineGen.RAINBOW : MineGen.DIAMOND);
                }
                for (int k = 0; k < 10; k++) Set(b, cx - 6 + MineGen.Range(rng, 13), fy - 1, cz - 6 + MineGen.Range(rng, 13), MineGen.BONE);
                AddProp(props, count, MODEL_LOOT_CHEST, cx + 3.5f, fy, cz + 0.5f, 3); AddProp(props, count, MODEL_LOOT_CHEST, cx - 2.5f, fy, cz + 2.5f, 1);
                AddProp(props, count, MODEL_CRYSTAL_PURPLE_BIG, cx + 0.5f, fy, cz + 5.5f, 0); AddProp(props, count, MODEL_CRYSTAL_PURPLE_BIG, cx - 4.5f, fy, cz - 3.5f, 2);
                // 壁の爪痕（ひびのれんが状の溝）と、骨と砂利の寝床の輪、食い散らかした鉱石
                for (int y = fy; y <= fy + 6; y++) for (int z = cz - 8; z <= cz + 8; z++) for (int x = cx - 8; x <= cx + 8; x++)
                {
                    if (!MineGen.Inside(x, y, z) || MineGen.IsBorder(x, y, z)) continue;
                    byte v = b[MineGen.Index(x, y, z)];
                    if (!MineGen.IsGround(v) || !NextToAir(b, x, y, z)) continue;
                    if (((x + z + y * 2) & 7) < 2 && y >= fy + 1 && y <= fy + 4) b[MineGen.Index(x, y, z)] = MineGen.BLACKROCK;
                }
                for (int a = 0; a < 16; a++)
                {
                    float an = a / 16f * Mathf.PI * 2f;
                    int x = cx + Mathf.RoundToInt(Mathf.Cos(an) * 2.5f), z = cz + Mathf.RoundToInt(Mathf.Sin(an) * 2.5f);
                    Set(b, x, fy - 1, z, a % 3 == 0 ? MineGen.BONE : MineGen.GRAVEL);
                    if (a % 4 == 0) Set(b, x, fy, z, MineGen.BONE);
                }
                Set(b, cx - 5, fy, cz + 3, MineGen.GOLD); Set(b, cx + 4, fy, cz - 4, MineGen.RED);
                Tunnel(b, cx + 7, fy, cz, 0, 12); Tunnel(b, cx - 7, fy, cz, 1, 12);
                return true;
            }
            return false;
        }

        static float FloorBelow(byte[] b, int x, int y, int z)
        {
            while (y > 1 && !Solid(b, x, y - 1, z)) y--;
            return y;
        }

        public static void PlaceAtmosphere(byte[] b, int[] rng, int[] props, int[] count, int[] centers)
        {
            int[] p = new int[3];
            // 浅い坑道：鍾乳石・石筍・クモの糸・ところどころの支え
            for (int k = 0; k < 10 * MineGen.AREA; k++) if (CeilingAway(b, rng, 0, p, centers)) AddProp(props, count, MODEL_STALACTITE, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 6 * MineGen.AREA; k++) if (FloorAway(b, rng, 0, p, centers)) AddProp(props, count, MODEL_STALAGMITE, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 5 * MineGen.AREA; k++) if (FloorAway(b, rng, 0, p, centers)) AddProp(props, count, MODEL_COBWEB, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            // 浅い坑道：昔の坑夫の跡（細い道の支え・壁のランタン・置き去りの荷・青緑の結晶）
            for (int k = 0; k < 14 * MineGen.AREA; k++)
                if (FloorAway(b, rng, 0, p, centers))
                {
                    int x = p[0], y = p[1], z = p[2];
                    if (Solid(b, x, y + 1, z) || Solid(b, x, y + 2, z)) continue;
                    if (!(Solid(b, x, y + 3, z) || (!Solid(b, x, y + 3, z) && Solid(b, x, y + 4, z)))) continue;
                    if (Solid(b, x - 1, y, z) && Solid(b, x + 1, y, z) && !Solid(b, x, y, z - 1) && !Solid(b, x, y, z + 1)) AddProp(props, count, MODEL_SUPPORT, x + 0.5f, y, z + 0.5f, 0);
                    else if (Solid(b, x, y, z - 1) && Solid(b, x, y, z + 1) && !Solid(b, x - 1, y, z) && !Solid(b, x + 1, y, z)) AddProp(props, count, MODEL_SUPPORT, x + 0.5f, y, z + 0.5f, 1);
                }
            for (int k = 0; k < 10 * MineGen.AREA; k++)
                if (FloorAway(b, rng, 0, p, centers))
                {
                    int d = WallDir(b, p[0], p[1], p[2]);
                    if (d >= 0) AddProp(props, count, MODEL_WALL_LANTERN, p[0] + 0.5f, p[1], p[2] + 0.5f, d);   // マスの中心（金具の裏がちょうど壁の面）
                }
            for (int k = 0; k < 3 * MineGen.AREA; k++) if (FloorAway(b, rng, 0, p, centers) && WallDir(b, p[0], p[1], p[2]) >= 0) AddProp(props, count, MODEL_SACKS, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 3 * MineGen.AREA; k++) if (FloorAway(b, rng, 0, p, centers) && WallDir(b, p[0], p[1], p[2]) >= 0) AddProp(props, count, MODEL_CRATES, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 6 * MineGen.AREA; k++) if (FloorAway(b, rng, 0, p, centers)) AddProp(props, count, MODEL_CRYSTAL_TEAL, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            // 地底湖：水たまり・光るキノコ・苔・鍾乳石
            for (int k = 0; k < 8 * MineGen.AREA; k++)
                if (FloorAway(b, rng, 1, p, centers))
                {
                    int r = 1 + MineGen.Range(rng, 3);
                    for (int z = p[2] - r; z <= p[2] + r; z++) for (int x = p[0] - r; x <= p[0] + r; x++)
                        if ((x - p[0]) * (x - p[0]) + (z - p[2]) * (z - p[2]) <= r * r && MineGen.Inside(x, p[1] - 1, z) && !MineGen.IsBorder(x, p[1] - 1, z)
                            && MineGen.IsGround(b[MineGen.Index(x, p[1] - 1, z)]) && !Solid(b, x, p[1], z)) b[MineGen.Index(x, p[1] - 1, z)] = MineGen.WATER;
                }
            for (int k = 0; k < 10 * MineGen.AREA; k++) if (FloorAway(b, rng, 1, p, centers)) AddProp(props, count, MODEL_MUSHROOM_SMALL, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 8 * MineGen.AREA; k++) if (FloorAway(b, rng, 1, p, centers)) AddProp(props, count, MODEL_GLOW_MOSS, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 10 * MineGen.AREA; k++) if (CeilingAway(b, rng, 1, p, centers)) AddProp(props, count, MODEL_STALACTITE, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            // 熱の層：溶岩の池（まわりは光る岩）・赤い結晶
            for (int k = 0; k < 7 * MineGen.AREA; k++)
                if (FloorAway(b, rng, 2, p, centers))
                {
                    int r = 1 + MineGen.Range(rng, 3);
                    for (int z = p[2] - r - 1; z <= p[2] + r + 1; z++) for (int x = p[0] - r - 1; x <= p[0] + r + 1; x++)
                    {
                        int y = p[1] - 1;
                        if (!MineGen.Inside(x, y, z) || MineGen.IsBorder(x, y, z) || !MineGen.IsGround(b[MineGen.Index(x, y, z)]) || Solid(b, x, y + 1, z)) continue;
                        int d2 = (x - p[0]) * (x - p[0]) + (z - p[2]) * (z - p[2]);
                        b[MineGen.Index(x, y, z)] = d2 <= r * r ? MineGen.LAVA : MineGen.MAGMA;
                    }
                }
            for (int k = 0; k < 10 * MineGen.AREA; k++) if (FloorAway(b, rng, 2, p, centers)) AddProp(props, count, MODEL_CRYSTAL_RED, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            // 深淵：紫の結晶の群れ（大小）
            for (int k = 0; k < 6 * MineGen.AREA; k++) if (FloorAway(b, rng, 3, p, centers)) AddProp(props, count, MODEL_CRYSTAL_PURPLE_BIG, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 12 * MineGen.AREA; k++) if (FloorAway(b, rng, 3, p, centers)) AddProp(props, count, MODEL_CRYSTAL_PURPLE, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 8 * MineGen.AREA; k++) if (CeilingAway(b, rng, 3, p, centers)) AddProp(props, count, MODEL_STALACTITE, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
        }
    }
}
