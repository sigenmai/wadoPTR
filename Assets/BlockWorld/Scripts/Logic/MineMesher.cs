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
        public const int ATLAS_COLS = 8;                  // tools/blocktex/gen_blocks.py の cols と同じ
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
            return 3;
        }

        /// <summary>
        /// 前もって作る表：tileU0/V0/U1/V1[block]（UV の範囲）。毎回の計算を減らすため実行側で 1 回だけ作って渡す。
        /// </summary>
        public static void BuildUvTable(float[] u0, float[] v0, float[] u1, float[] v1)
        {
            float s = 1f / ATLAS_COLS;
            for (int bl = 0; bl < MineGen.BLOCK_TYPES; bl++)
            {
                int t = TileOf(bl);
                int col = t % ATLAS_COLS, row = t / ATLAS_COLS;
                u0[bl] = col * s + UV_INSET;
                u1[bl] = (col + 1) * s - UV_INSET;
                v1[bl] = 1f - row * s - UV_INSET;        // 画像の上の行が UV の上（v が大きい）
                v0[bl] = 1f - (row + 1) * s + UV_INSET;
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
            int q = 0;
            int ax0 = ox - 1, ax1 = ox + MineGen.CS;    // 1 マス外まで
            int ay0 = oy - 1, ay1 = oy + MineGen.CS;
            int az0 = oz - 1, az1 = oz + MineGen.CS;
            if (ax0 < 0) ax0 = 0; if (ax1 > MineGen.SX - 1) ax1 = MineGen.SX - 1;
            if (ay0 < 0) ay0 = 0; if (ay1 > MineGen.SY - 1) ay1 = MineGen.SY - 1;
            if (az0 < 0) az0 = 0; if (az1 > MineGen.SZ - 1) az1 = MineGen.SZ - 1;
            int ex = ox + MineGen.CS, ey = oy + MineGen.CS, ez = oz + MineGen.CS;   // 区画の外（含まない）
            for (int y = ay0; y <= ay1; y++)
            {
                for (int z = az0; z <= az1; z++)
                {
                    int row = z * MineGen.SX + y * MineGen.LAYER;
                    for (int x = ax0; x <= ax1; x++)
                    {
                        if (b[row + x] != MineGen.AIR) continue;
                        // この空気のマスの 6 方向の隣（区画の中にあるものだけ）
                        for (int d = 0; d < 6; d++)
                        {
                            int nx = x + DirX(d), ny = y + DirY(d), nz = z + DirZ(d);
                            if (nx < ox || nx >= ex || ny < oy || ny >= ey || nz < oz || nz >= ez) continue;
                            byte nb = b[nx + nz * MineGen.SX + ny * MineGen.LAYER];
                            if (nb == MineGen.AIR) continue;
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
            float a0 = u0[block], b0 = v0[block], a1 = u1[block], b1 = v1[block];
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
