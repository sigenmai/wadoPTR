using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 区画（16³）の形を作る。Static only (UdonSharp-safe)。
    ///
    /// 見えている面だけを作る：空気のマスの隣にあるブロックの、空気に向いた面。
    /// 鉱山はほとんどが石なので、「ブロックを 1 つずつ見て 6 方向を調べる」より
    /// 「空気のマスを見て、隣のブロックの面を出す」ほうが Udon では速い（空気は全体の 1〜2 割）。
    /// そのため区画の 1 マス外側まで（18³）の空気を調べ、隣のブロックがこの区画の中にあるときだけ面を出す。
    /// 鉱山の外は全部ブロック扱い（面を作らない）。
    ///
    /// 頂点は区画の原点からの位置（区画の GameObject を (cx,cy,cz)*16 に置く）。
    /// 面 1 枚 = 頂点 4・三角形 2。三角形の向きは cross(b-a, c-a) が外向き（Unity の表面）。
    /// </summary>
    public class MineMesher : UdonSharp.UdonSharpBehaviour
    {
        public const int ATLAS_COLS = 16;                 // tools/blocktex/gen_blocks.py の cols と同じ（16×16 = 256 枚まで）
        public const float UV_INSET = 0.0005f;            // となりのタイルがにじまないよう少し内側
        /// <summary>1 区画の面の上限（頂点 65535 = 16 bit の添字に収まる）。洞窟の形では普通は数千枚。</summary>
        public const int MAX_QUADS = 16383;

        // 方向：0 +X, 1 -X, 2 +Y, 3 -Y, 4 +Z, 5 -Z
        public static int DirX(int d) { return d == 0 ? 1 : d == 1 ? -1 : 0; }
        public static int DirY(int d) { return d == 2 ? 1 : d == 3 ? -1 : 0; }
        public static int DirZ(int d) { return d == 4 ? 1 : d == 5 ? -1 : 0; }

        /// <summary>
        /// 面の 4 隅（マスの原点からの 0/1）を 12 ビットに並べた値。上の桁から x0 y0 z0 x1 y1 z1 x2 y2 z2 x3 y3 z3。
        /// 側面は 下・上・上・下 の順（UV の v が 0,1,1,0）。cross(c1-c0, c2-c0) が外向き（テストで確認）。
        ///  +X: (1,0,0)(1,1,0)(1,1,1)(1,0,1) = 100 110 111 101
        ///  -X: (0,0,1)(0,1,1)(0,1,0)(0,0,0) = 001 011 010 000
        ///  +Y: (0,1,0)(0,1,1)(1,1,1)(1,1,0) = 010 011 111 110
        ///  -Y: (0,0,0)(1,0,0)(1,0,1)(0,0,1) = 000 100 101 001
        ///  +Z: (1,0,1)(1,1,1)(0,1,1)(0,0,1) = 101 111 011 001
        ///  -Z: (0,0,0)(0,1,0)(1,1,0)(1,0,0) = 000 010 110 100
        /// </summary>
        public static int CornerBits(int d)
        {
            if (d == 0) return 0x9BD;
            if (d == 1) return 0x2D0;
            if (d == 2) return 0x4FE;
            if (d == 3) return 0x129;
            if (d == 4) return 0xBD9;
            return 0x0B4;
        }

        /// <summary>面 d の隅 corner（0..3）の軸 axis（0=x 1=y 2=z）の 0/1。</summary>
        public static int Corner(int d, int corner, int axis)
        {
            return (CornerBits(d) >> (11 - (corner * 3 + axis))) & 1;
        }

        /// <summary>面の明るさ（上が明るく、下が暗い。ランプの光とは別の、形を読みやすくするための陰）。</summary>
        public static float Shade(int d)
        {
            if (d == 2) return 1.0f;
            if (d == 3) return 0.55f;
            if (d == 0 || d == 1) return 0.8f;
            return 0.68f;
        }

        /// <summary>ブロックの番号 → アトラスのタイル番号（行 × 8 + 列、gen_blocks.py の並び）。</summary>
        public static int TileOf(int block)
        {
            if (block == MineGen.DIRT) return 2;
            if (block == MineGen.STONE) return 3;
            if (block == MineGen.GRAVEL) return 13;
            if (block == MineGen.HARDSTONE) return 16;
            if (block == MineGen.BLACKROCK) return 17;
            if (block == MineGen.COAL) return 18;
            if (block == MineGen.COPPER) return 19;
            if (block == MineGen.IRON) return 20;
            if (block == MineGen.SILVER) return 21;
            if (block == MineGen.TEAL) return 15;
            if (block == MineGen.GOLD) return 22;
            if (block == MineGen.RED) return 23;
            if (block == MineGen.DIAMOND) return 24;
            if (block == MineGen.RAINBOW) return 25;
            if (block == MineGen.PLANKS) return 8;
            if (block == MineGen.WATER) return 10;
            if (block == MineGen.LAVA) return 44;      // lobby_tiles の lava
            if (block == MineGen.BRICK) return 26;     // stone_bricks
            if (block == MineGen.MOSS) return 55;      // moss_stone（gen_blocks の後ろに足した）
            if (block == MineGen.MAGMA) return 56;     // magma
            if (block == MineGen.DARK_BRICK) return 27; // stone_bricks_dark
            if (block == MineGen.POLISHED) return 29;  // polished_stone
            if (block == MineGen.BONE) return 57;      // bone
            if (block == MineGen.SILK) return 58;      // silk
            if (block == MineGen.STAR) return 59;      // star_iron
            if (block == MineGen.DARK_TILES) return 28;
            if (block == MineGen.PLANKS_DARK || block == MineGen.SLAB_PLANKS) return 30;
            if (block == MineGen.LOG_DARK || block == MineGen.POST || block == MineGen.BEAM_X || block == MineGen.BEAM_Z) return 31;   // log_dark_side
            if (block == MineGen.WINDOW_LIT) return 62;
            if (block == MineGen.ROOF || (block >= MineGen.ROOF_N && block <= MineGen.ROOF_W)) return 61;
            if (block == MineGen.CRACKED_BRICK) return 63;
            if (block == MineGen.VEIN_STONE) return 64;
            if (block == MineGen.MOSSY_BRICK) return 65;
            if (block == MineGen.CARVED) return 66;
            if (block == MineGen.GOLD_BLOCK) return 41;
            if (block == MineGen.SLAB_DARK || (block >= MineGen.STAIRS_N && block <= MineGen.STAIRS_W)) return 27;
            if (block == MineGen.FENCE_X || block == MineGen.FENCE_Z) return 30;
            if (block == MineGen.CHAIN) return 46;
            if (block == MineGen.LANTERN) return 47;
            if (block == MineGen.DEEP_BRICK || block == MineGen.DEEP_SLAB || (block >= MineGen.DEEP_STAIRS_N && block <= MineGen.DEEP_STAIRS_W)) return 67;
            if (block == MineGen.DEEP_TILES) return 68;
            if (block == MineGen.DEEP_CRACKED) return 69;
            if (block == MineGen.DEEP_CHISELED || block == MineGen.DEEP_COLUMN) return 70;
            if (block == MineGen.SCULK) return 71;
            if (block == MineGen.SOUL_LANTERN) return 72;
            if (block == MineGen.DEEP_WATER) return 73;
            if (block == MineGen.HOT_ORE) return 74;
            return 3;
        }

        /// <summary>上と下の面の絵（丸太の年輪・窓の上下の板）。ほかは TileOf と同じ。</summary>
        public static int TileTop(int block)
        {
            if (block == MineGen.LOG_DARK || block == MineGen.POST) return 32;   // log_dark_top
            if (block == MineGen.WINDOW_LIT) return 30;
            if (block == MineGen.LANTERN || block == MineGen.SOUL_LANTERN) return 40;   // 金属の上ぶた
            if (block == MineGen.DEEP_COLUMN || block == MineGen.DEEP_SLAB) return 68;
            return TileOf(block);
        }

        // ---- 形のあるブロック：1/16 単位の箱（x0,y0,z0,x1,y1,z1）。数と中身 ----
        public static int BoxCount(int b)
        {
            if (b >= MineGen.STAIRS_N && b <= MineGen.ROOF_W) return 2;
            if (b >= MineGen.DEEP_STAIRS_N && b <= MineGen.DEEP_STAIRS_W) return 2;
            if (b == MineGen.FENCE_X || b == MineGen.FENCE_Z) return 3;
            if (b == MineGen.LANTERN || b == MineGen.SOUL_LANTERN) return 2;
            return MineGen.IsShaped(b) ? 1 : 0;
        }

        /// <summary>ブロック b の k 番目の箱を o[0..5] に書く（1/16 単位）。o[6] は横の面の絵、o[7] は上下の面の絵。</summary>
        public static void Box(int b, int k, int[] o)
        {
            int x0 = 0, y0 = 0, z0 = 0, x1 = 16, y1 = 16, z1 = 16;
            if (b == MineGen.SLAB_DARK || b == MineGen.SLAB_PLANKS || b == MineGen.DEEP_SLAB) y1 = 8;
            else if (b == MineGen.DEEP_COLUMN) { x0 = 3; z0 = 3; x1 = 13; z1 = 13; }
            else if ((b >= MineGen.STAIRS_N && b <= MineGen.ROOF_W) || (b >= MineGen.DEEP_STAIRS_N && b <= MineGen.DEEP_STAIRS_W))
            {
                int d = b >= MineGen.DEEP_STAIRS_N ? b - MineGen.DEEP_STAIRS_N : (b - MineGen.STAIRS_N) % 4;   // 0 n・1 s・2 e・3 w（上る向き）
                if (k == 0) y1 = 8;
                else { y0 = 8; if (d == 0) z1 = 8; else if (d == 1) z0 = 8; else if (d == 2) x0 = 8; else x1 = 8; }
            }
            else if (b == MineGen.POST) { x0 = 5; z0 = 5; x1 = 11; z1 = 11; }
            else if (b == MineGen.BEAM_X) { y0 = 5; z0 = 5; y1 = 11; z1 = 11; }
            else if (b == MineGen.BEAM_Z) { x0 = 5; y0 = 5; x1 = 11; y1 = 11; }
            else if (b == MineGen.FENCE_X || b == MineGen.FENCE_Z)
            {
                if (k == 0) { x0 = 6; z0 = 6; x1 = 10; z1 = 10; }
                else
                {
                    y0 = k == 1 ? 6 : 12; y1 = y0 + 2;
                    if (b == MineGen.FENCE_X) { z0 = 7; z1 = 9; } else { x0 = 7; x1 = 9; }
                }
            }
            else if (b == MineGen.CHAIN) { x0 = 6; z0 = 6; x1 = 10; z1 = 10; }
            else if (b == MineGen.LANTERN || b == MineGen.SOUL_LANTERN)
            {
                if (k == 0) { x0 = 4; z0 = 4; x1 = 12; z1 = 12; y0 = 2; y1 = 11; }
                else { x0 = 7; z0 = 7; x1 = 9; z1 = 9; y0 = 11; y1 = 16; }   // 上の吊り金具
            }
            o[0] = x0; o[1] = y0; o[2] = z0; o[3] = x1; o[4] = y1; o[5] = z1;
            int side = TileOf(b), top = TileTop(b);
            if (b == MineGen.FENCE_X || b == MineGen.FENCE_Z) { if (k == 0) { side = 31; top = 32; } }
            if ((b == MineGen.LANTERN || b == MineGen.SOUL_LANTERN) && k == 1) { side = 46; top = 40; }
            o[6] = side; o[7] = top;
        }

        /// <summary>
        /// 前もって作る表：tileU0/V0/U1/V1[block]（UV の範囲）。毎回の計算を減らすため実行側で 1 回だけ作って渡す。
        /// </summary>
        public static void BuildUvTable(float[] u0, float[] v0, float[] u1, float[] v1)
        {
            float s = 1f / ATLAS_COLS;
            for (int bl = 0; bl < MineGen.BLOCK_TYPES; bl++)
            {
                for (int half = 0; half < 2; half++)
                {
                    int i = bl + half * MineGen.BLOCK_TYPES;   // 後ろ半分は上と下の面（配列が 2 倍の長さのときだけ）
                    if (i >= u0.Length) break;
                    int t = half == 0 ? TileOf(bl) : TileTop(bl);
                    int col = t % ATLAS_COLS, row = t / ATLAS_COLS;
                    u0[i] = col * s + UV_INSET;
                    u1[i] = (col + 1) * s - UV_INSET;
                    v1[i] = 1f - row * s - UV_INSET;        // 画像の上の行が UV の上（v が大きい）
                    v0[i] = 1f - (row + 1) * s + UV_INSET;
                }
            }
        }

        /// <summary>
        /// 区画 (cx,cy,cz) の面を作り、verts/uvs/cols/tris の先頭から書く。面の数を返す（上限を超えたら -1）。
        /// 配列は MAX_QUADS*4（頂点）と MAX_QUADS*6（添字）以上の大きさを渡す。
        /// </summary>
        public static int BuildChunk(byte[] b, int cx, int cy, int cz,
            float[] u0, float[] v0, float[] u1, float[] v1,
            Vector3[] verts, Vector2[] uvs, Color[] cols, int[] tris)
        {
            return BuildChunk(b, cx, cy, cz, u0, v0, u1, v1, verts, uvs, cols, tris, null);
        }

        /// <summary>tint：ブロックごとの色（★6 の鉱山の姿。null なら白）。</summary>
        public static int BuildChunk(byte[] b, int cx, int cy, int cz,
            float[] u0, float[] v0, float[] u1, float[] v1,
            Vector3[] verts, Vector2[] uvs, Color[] cols, int[] tris, Color[] tint)
        {
            int ox = cx * MineGen.CS, oy = cy * MineGen.CS, oz = cz * MineGen.CS;
            int ax0 = ox - 1, ax1 = ox + MineGen.CS;    // 1 マス外まで
            int ay0 = oy - 1, ay1 = oy + MineGen.CS;
            int az0 = oz - 1, az1 = oz + MineGen.CS;
            if (ax0 < 0) ax0 = 0; if (ax1 > MineGen.SX - 1) ax1 = MineGen.SX - 1;
            if (ay0 < 0) ay0 = 0; if (ay1 > MineGen.SY - 1) ay1 = MineGen.SY - 1;
            if (az0 < 0) az0 = 0; if (az1 > MineGen.SZ - 1) az1 = MineGen.SZ - 1;
            return BuildCore(b, MineGen.SX, MineGen.LAYER, ox, oy, oz, ax0, ax1, ay0, ay1, az0, az1, u0, v0, u1, v1, verts, uvs, cols, tris, tint);
        }

        public const int PAD = MineGen.CS + 2;            // 区画のまわり 1 マスを足した箱（18）
        public const int PAD_LAYER = PAD * PAD;

        /// <summary>まわり 1 マス付きの箱 pad（PAD³、区画は (1,1,1) から）から作る（広い世界：区画ごとに集めて渡す）。</summary>
        public static int BuildPadded(byte[] pad,
            float[] u0, float[] v0, float[] u1, float[] v1,
            Vector3[] verts, Vector2[] uvs, Color[] cols, int[] tris, Color[] tint)
        {
            return BuildCore(pad, PAD, PAD_LAYER, 1, 1, 1, 0, PAD - 1, 0, PAD - 1, 0, PAD - 1, u0, v0, u1, v1, verts, uvs, cols, tris, tint);
        }

        static int BuildCore(byte[] b, int SXX, int LAY, int ox, int oy, int oz, int ax0, int ax1, int ay0, int ay1, int az0, int az1,
            float[] u0, float[] v0, float[] u1, float[] v1,
            Vector3[] verts, Vector2[] uvs, Color[] cols, int[] tris, Color[] tint)
        {
            int q = 0;
            int[] box6 = new int[8];
            int ex = ox + MineGen.CS, ey = oy + MineGen.CS, ez = oz + MineGen.CS;   // 区画の外（含まない）
            for (int y = ay0; y <= ay1; y++)
            {
                for (int z = az0; z <= az1; z++)
                {
                    int row = z * SXX + y * LAY;
                    for (int x = ax0; x <= ax1; x++)
                    {
                        byte cb = b[row + x];
                        bool shaped = MineGen.IsShaped(cb);
                        if (cb != MineGen.AIR && !shaped) continue;
                        // 形のあるブロック：この区画の中なら、自分の箱を全部の面で描く
                        if (shaped && x >= ox && x < ex && y >= oy && y < ey && z >= oz && z < ez)
                        {
                            int nbx = BoxCount(cb);
                            for (int k = 0; k < nbx; k++)
                            {
                                Box(cb, k, box6);
                                for (int f2 = 0; f2 < 6; f2++)
                                {
                                    if (q >= MAX_QUADS) return -1;
                                    q = EmitBoxQuad(q, f2, x - ox, y - oy, z - oz, cb, box6, verts, uvs, cols, tris, tint);
                                }
                            }
                        }
                        // この空気のマスの 6 方向の隣（区画の中にあるものだけ）
                        for (int d = 0; d < 6; d++)
                        {
                            int nx = x + DirX(d), ny = y + DirY(d), nz = z + DirZ(d);
                            if (nx < ox || nx >= ex || ny < oy || ny >= ey || nz < oz || nz >= ez) continue;
                            byte nb = b[nx + nz * SXX + ny * LAY];
                            if (nb == MineGen.AIR || MineGen.IsShaped(nb)) continue;   // 形のあるブロックは自分で描く
                            if (q >= MAX_QUADS) return -1;
                            // 隣のブロックの、こちら（空気）を向いた面 = 方向 d の逆
                            int f = d ^ 1;
                            q = EmitQuad(q, f, nx - ox, ny - oy, nz - oz, nb, u0, v0, u1, v1, verts, uvs, cols, tris, tint);
                        }
                    }
                }
            }
            return q;
        }

        static int EmitQuad(int q, int f, int lx, int ly, int lz, byte block,
            float[] u0, float[] v0, float[] u1, float[] v1,
            Vector3[] verts, Vector2[] uvs, Color[] cols, int[] tris, Color[] tint)
        {
            int vi = q * 4;
            int bits = CornerBits(f);
            for (int c = 0; c < 4; c++)
            {
                int sh = 9 - c * 3;
                verts[vi + c] = new Vector3(lx + ((bits >> (sh + 2)) & 1), ly + ((bits >> (sh + 1)) & 1), lz + ((bits >> sh) & 1));
            }
            int ui = (f == 2 || f == 3) && u0.Length >= MineGen.BLOCK_TYPES * 2 ? block + MineGen.BLOCK_TYPES : block;   // 上と下の面は別の絵
            float a0 = u0[ui], b0 = v0[ui], a1 = u1[ui], b1 = v1[ui];
            uvs[vi] = new Vector2(a0, b0);
            uvs[vi + 1] = new Vector2(a0, b1);
            uvs[vi + 2] = new Vector2(a1, b1);
            uvs[vi + 3] = new Vector2(a1, b0);
            float s = Shade(f);
            Color col = new Color(s, s, s, 1f);
            if (tint != null && block < tint.Length) { Color k = tint[block]; col = new Color(s * k.r, s * k.g, s * k.b, 1f); }
            cols[vi] = col; cols[vi + 1] = col; cols[vi + 2] = col; cols[vi + 3] = col;
            int ti = q * 6;
            tris[ti] = vi; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 2;
            tris[ti + 3] = vi; tris[ti + 4] = vi + 2; tris[ti + 5] = vi + 3;
            return q + 1;
        }

        /// <summary>形のあるブロックの箱の 1 面。絵は箱の大きさに合わせてタイルの一部を切り取る（細い鎖は鎖の所だけ）。</summary>
        static int EmitBoxQuad(int q, int f, int lx, int ly, int lz, byte block, int[] bx,
            Vector3[] verts, Vector2[] uvs, Color[] cols, int[] tris, Color[] tint)
        {
            int vi = q * 4;
            int tile = (f == 2 || f == 3) ? bx[7] : bx[6];
            float s = 1f / ATLAS_COLS;
            int tc = tile % ATLAS_COLS, tr = tile / ATLAS_COLS;
            float tu0 = tc * s + UV_INSET, tu1 = (tc + 1) * s - UV_INSET, tv0 = 1f - (tr + 1) * s + UV_INSET, tv1 = 1f - tr * s - UV_INSET;
            // 面の u・v の向きの軸：隅 0→3 で変わる軸が u、隅 0→1 で変わる軸が v
            int ua = 0, va = 0;
            for (int a = 0; a < 3; a++)
            {
                if (Corner(f, 0, a) != Corner(f, 3, a)) ua = a;
                if (Corner(f, 0, a) != Corner(f, 1, a)) va = a;
            }
            for (int c = 0; c < 4; c++)
            {
                int cx = Corner(f, c, 0), cy = Corner(f, c, 1), cz = Corner(f, c, 2);
                float px = (cx == 1 ? bx[3] : bx[0]) / 16f, py = (cy == 1 ? bx[4] : bx[1]) / 16f, pz = (cz == 1 ? bx[5] : bx[2]) / 16f;
                verts[vi + c] = new Vector3(lx + px, ly + py, lz + pz);
                float pu = ua == 0 ? px : ua == 1 ? py : pz, pv = va == 0 ? px : va == 1 ? py : pz;
                if (Corner(f, 0, ua) == 1) pu = 1f - pu;
                if (Corner(f, 0, va) == 1) pv = 1f - pv;
                uvs[vi + c] = new Vector2(tu0 + pu * (tu1 - tu0), tv0 + pv * (tv1 - tv0));
            }
            float sh = Shade(f);
            Color col = new Color(sh, sh, sh, 1f);
            if (tint != null && block < tint.Length) { Color k = tint[block]; col = new Color(sh * k.r, sh * k.g, sh * k.b, 1f); }
            cols[vi] = col; cols[vi + 1] = col; cols[vi + 2] = col; cols[vi + 3] = col;
            int ti = q * 6;
            tris[ti] = vi; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 2;
            tris[ti + 3] = vi; tris[ti + 4] = vi + 2; tris[ti + 5] = vi + 3;
            return q + 1;
        }

        /// <summary>ブロック (x,y,z) を変えたとき作り直す区画（自分と、境目なら隣）。chunks に区画番号を書き、数を返す。</summary>
        public static int AffectedChunks(int x, int y, int z, int[] chunks)
        {
            int n = 0;
            int cx = x / MineGen.CS, cy = y / MineGen.CS, cz = z / MineGen.CS;
            chunks[n++] = ChunkIndex(cx, cy, cz);
            int lx = x % MineGen.CS, ly = y % MineGen.CS, lz = z % MineGen.CS;
            if (lx == 0 && cx > 0) chunks[n++] = ChunkIndex(cx - 1, cy, cz);
            if (lx == MineGen.CS - 1 && cx < MineGen.CX - 1) chunks[n++] = ChunkIndex(cx + 1, cy, cz);
            if (ly == 0 && cy > 0) chunks[n++] = ChunkIndex(cx, cy - 1, cz);
            if (ly == MineGen.CS - 1 && cy < MineGen.CY - 1) chunks[n++] = ChunkIndex(cx, cy + 1, cz);
            if (lz == 0 && cz > 0) chunks[n++] = ChunkIndex(cx, cy, cz - 1);
            if (lz == MineGen.CS - 1 && cz < MineGen.CZ - 1) chunks[n++] = ChunkIndex(cx, cy, cz + 1);
            return n;
        }

        public static int ChunkIndex(int cx, int cy, int cz) { return cx + cz * MineGen.CX + cy * MineGen.CX * MineGen.CZ; }
        public static int ChunkX(int i) { return i % MineGen.CX; }
        public static int ChunkZ(int i) { return (i / MineGen.CX) % MineGen.CZ; }
        public static int ChunkY(int i) { return i / (MineGen.CX * MineGen.CZ); }
    }
}
