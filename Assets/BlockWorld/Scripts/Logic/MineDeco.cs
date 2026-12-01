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
                         MODEL_CRATES = 20, MODEL_BARREL = 21, MODEL_MINECART = 22, MODEL_SACKS = 23;
        public const int MODELS = 24;
        public const int MAX_PROPS = 400;
        public const int CENTERS_LEN = 161;   // PlaceStructures の centers の長さ（MAX_CENTERS×4 ＋ 数）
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
            }
            return "";
        }

        /// <summary>モデルごとに用意する数の上限（Unity のプール）。</summary>
        public static int MaxOf(int m)
        {
            switch (m)
            {
                case MODEL_SUPPORT: return 40; case MODEL_WALL_LANTERN: return 30; case MODEL_RAIL: return 40;
                case MODEL_STALACTITE: case MODEL_STALAGMITE: return 40; case MODEL_COBWEB: return 30;
                case MODEL_MUSHROOM_SMALL: case MODEL_GLOW_MOSS: return 30;
                case MODEL_CRYSTAL_TEAL: case MODEL_CRYSTAL_RED: case MODEL_CRYSTAL_PURPLE: return 30;
            }
            return 12;
        }

        // ---- 生成物（小 S・中 M）----
        public const int ST_CAMP = 0, ST_OLD_CART = 1, ST_ORE_PILLAR = 2, ST_VAULT = 3, ST_SHAFT = 4, ST_MUSHROOM = 5, ST_WEBS = 6, ST_GEODE = 7, ST_ALTAR = 8, ST_SPRING = 9;
        public const int STRUCTURES = 10;
        public static bool IsMedium(int st) { return st == ST_CAMP || st == ST_VAULT || st == ST_SHAFT || st == ST_MUSHROOM || st == ST_GEODE || st == ST_ALTAR; }
        public static int MaxEach(int st) { return IsMedium(st) ? 3 : 6; }
        public const int MAX_SMALL = 25, MAX_MEDIUM = 10;
        public static int Budget(int rank) { return 30 + 5 * (rank - 1); }

        /// <summary>出る層の範囲（深さの最小・最大の層番号 0..3）。</summary>
        public static int MinLayer(int st) { switch (st) { case ST_MUSHROOM: case ST_SPRING: case ST_WEBS: case ST_GEODE: return 1; case ST_ALTAR: return 2; } return 0; }
        public static int MaxLayer(int st) { switch (st) { case ST_CAMP: case ST_SHAFT: return 1; case ST_MUSHROOM: case ST_SPRING: return 1; case ST_WEBS: return 2; case ST_OLD_CART: return 2; } return 3; }

        public static string StructureName(int st)
        {
            switch (st)
            {
                case 0: return "坑夫の休憩所"; case 1: return "古いトロッコ"; case 2: return "鉱石の柱"; case 3: return "宝物庫"; case 4: return "廃坑の坑道";
                case 5: return "光るキノコの森"; case 6: return "クモの巣だまり"; case 7: return "結晶の晶洞"; case 8: return "祭壇の間"; case 9: return "光る苔の泉";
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
        static int YForLayer(int[] rng, int layer)
        {
            int dTop = layer * 32 + 4, dBot = layer * 32 + 28;
            int depth = dTop + MineGen.Range(rng, dBot - dTop);
            int y = MineGen.SY - 1 - depth;
            if (y < 4) y = 4; if (y > MineGen.SY - 10) y = MineGen.SY - 10;
            return y;
        }

        static int LayerOfY(int y) { int d = MineGen.DepthOf(y) / 32; return d > 3 ? 3 : d; }

        static void FillBox(byte[] b, int x0, int y0, int z0, int x1, int y1, int z1, byte v)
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

        static bool Solid(byte[] b, int x, int y, int z) { return !MineGen.Inside(x, y, z) || b[MineGen.Index(x, y, z)] != MineGen.AIR; }

        /// <summary>床（下がブロックで、その上が空気）を探す。見つかれば out3 に (x, y=空気の高さ, z) と true。</summary>
        public static bool FindFloor(byte[] b, int[] rng, int layer, int[] out3)
        {
            for (int tries = 0; tries < 40; tries++)
            {
                int x = 3 + MineGen.Range(rng, MineGen.SX - 6), z = 3 + MineGen.Range(rng, MineGen.SZ - 6);
                int y = YForLayer(rng, layer);
                for (int k = 0; k < 12 && y > 2; k++, y--)
                {
                    if (!Solid(b, x, y, z) && Solid(b, x, y - 1, z) && !Solid(b, x, y + 1, z)) { out3[0] = x; out3[1] = y; out3[2] = z; return true; }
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
                int dx = x - centers[i * 4 + 1], dy = y - centers[i * 4 + 2], dz = z - centers[i * 4 + 3];
                if (dx * dx + dz * dz <= 49 && dy >= -6 && dy <= 6) return true;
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
        public const int MAX_CENTERS = 40;

        /// <summary>
        /// 生成物を置く。outPlaced[st] に種類ごとの数、centers（任意）に置いた場所 (種類, x, 床の y, z) を 4 つずつ（最大 MAX_CENTERS 個、centers[0..] の後に数は count[1]）。
        /// </summary>
        public static void PlaceStructures(byte[] b, int[] rng, int rank, int[] props, int[] count, int[] outPlaced)
        {
            PlaceStructures(b, rng, rank, props, count, outPlaced, null);
        }

        public static void PlaceStructures(byte[] b, int[] rng, int rank, int[] props, int[] count, int[] outPlaced, int[] centers)
        {
            int nCenters = 0;
            int budget = Budget(rank), small = 0, medium = 0;
            int[] each = new int[STRUCTURES];
            int[] p3 = new int[3];
            for (int i = 0; i < STRUCTURES; i++) outPlaced[i] = 0;
            for (int guard = 0; guard < 80 && budget > 0; guard++)
            {
                int st = MineGen.Range(rng, STRUCTURES);
                bool med = IsMedium(st);
                int cost = med ? 2 : 1;
                if (cost > budget || each[st] >= MaxEach(st)) continue;
                if (med && medium >= MAX_MEDIUM) continue;
                if (!med && small >= MAX_SMALL) continue;
                int layer = MinLayer(st) + MineGen.Range(rng, MaxLayer(st) - MinLayer(st) + 1);
                int cx = 10 + MineGen.Range(rng, MineGen.SX - 20), cz = 10 + MineGen.Range(rng, MineGen.SZ - 20), fy = YForLayer(rng, layer);
                // 入口の部屋のまわりには置かない
                if (Mathf.Abs(cx - MineGen.ENTRY_X) < 12 && Mathf.Abs(cz - MineGen.ENTRY_Z) < 12 && fy > MineGen.SY - 20) continue;
                p3[0] = cx; p3[1] = fy; p3[2] = cz;                 // 場所を動かす生成物は p3 に本当の場所を書く
                bool ok = Stamp(st, b, rng, cx, fy, cz, layer, props, count, p3);
                if (!ok) continue;
                each[st]++; outPlaced[st]++; budget -= cost;
                if (centers != null && nCenters < MAX_CENTERS)
                {
                    centers[nCenters * 4] = st; centers[nCenters * 4 + 1] = p3[0]; centers[nCenters * 4 + 2] = p3[1]; centers[nCenters * 4 + 3] = p3[2];
                    nCenters++; centers[MAX_CENTERS * 4] = nCenters;
                }
                if (med) medium++; else small++;
            }
        }

        static bool Stamp(int st, byte[] b, int[] rng, int cx, int fy, int cz, int layer, int[] props, int[] count, int[] p3)
        {
            int rot = MineGen.Range(rng, 4);
            if (st == ST_CAMP)
            {
                CarveRoom(b, rng, cx, fy, cz, 4, 5, 4);
                FillBox(b, cx - 4, fy - 1, cz - 4, cx + 4, fy - 1, cz + 4, MineGen.PLANKS);
                AddProp(props, count, MODEL_CAMPFIRE, cx + 0.5f, fy, cz + 0.5f, rot);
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
                    if (st == ST_SHAFT) FillBox(b, alongX ? x : x - 1, fy - 1, alongX ? z - 1 : z, alongX ? x : x + 1, fy - 1, alongX ? z + 1 : z, MineGen.PLANKS);
                    if ((k + len) % 2 == 0) AddProp(props, count, MODEL_RAIL, x + 0.5f, fy, z + 0.5f, alongX ? 1 : 0);
                    if ((k + len) % 3 == 0) AddProp(props, count, MODEL_SUPPORT, x + 0.5f, fy, z + 0.5f, alongX ? 1 : 0);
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
                AddProp(props, count, MODEL_ALTAR, cx + 0.5f, fy, cz + 0.5f, rot);
                return true;
            }
            return false;
        }

        // ---- 層ごとの雰囲気 ----
        public static void PlaceAtmosphere(byte[] b, int[] rng, int[] props, int[] count, int[] centers)
        {
            int[] p = new int[3];
            // 浅い坑道：鍾乳石・石筍・クモの糸・ところどころの支え
            for (int k = 0; k < 10; k++) if (CeilingAway(b, rng, 0, p, centers)) AddProp(props, count, MODEL_STALACTITE, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 6; k++) if (FloorAway(b, rng, 0, p, centers)) AddProp(props, count, MODEL_STALAGMITE, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 5; k++) if (FloorAway(b, rng, 0, p, centers)) AddProp(props, count, MODEL_COBWEB, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            // 浅い坑道：昔の坑夫の跡（細い道の支え・壁のランタン・置き去りの荷・青緑の結晶）
            for (int k = 0; k < 14; k++)
                if (FloorAway(b, rng, 0, p, centers))
                {
                    int x = p[0], y = p[1], z = p[2];
                    if (Solid(b, x, y + 1, z) || Solid(b, x, y + 2, z)) continue;
                    if (!(Solid(b, x, y + 3, z) || (!Solid(b, x, y + 3, z) && Solid(b, x, y + 4, z)))) continue;
                    if (Solid(b, x - 1, y, z) && Solid(b, x + 1, y, z) && !Solid(b, x, y, z - 1) && !Solid(b, x, y, z + 1)) AddProp(props, count, MODEL_SUPPORT, x + 0.5f, y, z + 0.5f, 0);
                    else if (Solid(b, x, y, z - 1) && Solid(b, x, y, z + 1) && !Solid(b, x - 1, y, z) && !Solid(b, x + 1, y, z)) AddProp(props, count, MODEL_SUPPORT, x + 0.5f, y, z + 0.5f, 1);
                }
            for (int k = 0; k < 10; k++)
                if (FloorAway(b, rng, 0, p, centers))
                {
                    int d = WallDir(b, p[0], p[1], p[2]);
                    if (d >= 0) AddProp(props, count, MODEL_WALL_LANTERN, p[0] + 0.5f + DX(d) * 0.5f, p[1], p[2] + 0.5f + DZ(d) * 0.5f, d);
                }
            for (int k = 0; k < 3; k++) if (FloorAway(b, rng, 0, p, centers) && WallDir(b, p[0], p[1], p[2]) >= 0) AddProp(props, count, MODEL_SACKS, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 3; k++) if (FloorAway(b, rng, 0, p, centers) && WallDir(b, p[0], p[1], p[2]) >= 0) AddProp(props, count, MODEL_CRATES, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 6; k++) if (FloorAway(b, rng, 0, p, centers)) AddProp(props, count, MODEL_CRYSTAL_TEAL, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            // 地底湖：水たまり・光るキノコ・苔・鍾乳石
            for (int k = 0; k < 8; k++)
                if (FloorAway(b, rng, 1, p, centers))
                {
                    int r = 1 + MineGen.Range(rng, 3);
                    for (int z = p[2] - r; z <= p[2] + r; z++) for (int x = p[0] - r; x <= p[0] + r; x++)
                        if ((x - p[0]) * (x - p[0]) + (z - p[2]) * (z - p[2]) <= r * r && MineGen.Inside(x, p[1] - 1, z) && !MineGen.IsBorder(x, p[1] - 1, z)
                            && MineGen.IsGround(b[MineGen.Index(x, p[1] - 1, z)]) && !Solid(b, x, p[1], z)) b[MineGen.Index(x, p[1] - 1, z)] = MineGen.WATER;
                }
            for (int k = 0; k < 10; k++) if (FloorAway(b, rng, 1, p, centers)) AddProp(props, count, MODEL_MUSHROOM_SMALL, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 8; k++) if (FloorAway(b, rng, 1, p, centers)) AddProp(props, count, MODEL_GLOW_MOSS, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 10; k++) if (CeilingAway(b, rng, 1, p, centers)) AddProp(props, count, MODEL_STALACTITE, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            // 熱の層：溶岩の池（まわりは光る岩）・赤い結晶
            for (int k = 0; k < 7; k++)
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
            for (int k = 0; k < 10; k++) if (FloorAway(b, rng, 2, p, centers)) AddProp(props, count, MODEL_CRYSTAL_RED, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            // 深淵：紫の結晶の群れ（大小）
            for (int k = 0; k < 6; k++) if (FloorAway(b, rng, 3, p, centers)) AddProp(props, count, MODEL_CRYSTAL_PURPLE_BIG, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 12; k++) if (FloorAway(b, rng, 3, p, centers)) AddProp(props, count, MODEL_CRYSTAL_PURPLE, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
            for (int k = 0; k < 8; k++) if (CeilingAway(b, rng, 3, p, centers)) AddProp(props, count, MODEL_STALACTITE, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
        }
    }
}
