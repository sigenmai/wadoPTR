using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// ★6 の鉱山：その回の鉱山全体が別の姿に変わる（今までのイベントは一部だけだったが、これは全体）。種で 3 つから 1 つ。
    ///   侵食された洞窟：岩が黒紫に、壁にうごめく紫の苔、天井から糸。鉱石の一部が結晶（青緑・赤）に変わっている
    ///   火山地帯：赤黒い硬い岩、床に溶岩のたまり、壁に光るマグマのひび、水はマグマに
    ///   迷宮：壊せない暗い石レンガの迷路が 12 階。階の間は細いらせん階段の塔と、落ちる穴でつながる。鉱石は壁に埋まっている
    /// どれも乱数の並びを変えないように、場所から決まる値（PropMath.Hash01）を使う。MineGen.GenerateAll と MineWorld の段階で同じ鉱山になる。
    /// </summary>
    public class MineBiome : UdonSharp.UdonSharpBehaviour
    {
        public const int NONE = 0, CORRUPT = 1, VOLCANO = 2, MAZE = 3;

        public static int Of(int seed, int rank)
        {
            if (MapCycle.Season(seed, rank) != MapCycle.S_ANOMALY) return NONE;   // 異変シーズン（★6）のときだけ
            return 1 + ((seed >> 4) & 0x0FFFFFFF) % 3;   // Udon は uint の % が使えない
        }

        public static string Name(int biome)
        {
            switch (biome) { case CORRUPT: return "侵食された洞窟"; case VOLCANO: return "火山地帯"; case MAZE: return "迷宮"; }
            return "";
        }

        /// <summary>壊せないブロック（迷宮の壁）。</summary>
        public static bool Unbreakable(int biome, int block) { return biome == MAZE && (block == MineGen.DARK_BRICK || block == MineGen.PLANKS); }   // 迷宮：壁と、上の階へ上がる段（壊すと上がれなくなる）

        static bool Rock(int v) { return v == MineGen.STONE || v == MineGen.DIRT || v == MineGen.HARDSTONE || v == MineGen.BLACKROCK || v == MineGen.GRAVEL; }

        static bool Air(byte[] b, int x, int y, int z) { return MineGen.Inside(x, y, z) && b[MineGen.Index(x, y, z)] == MineGen.AIR; }

        /// <summary>入口の部屋と大階段のまわり（作り替えない所）。</summary>
        static bool Protected(int x, int y, int z)
        {
            if (y > MineGen.ENTRY_FLOOR_Y - 10 && Mathf.Abs(x - MineGen.ENTRY_X) < MineGen.ENTRY_HALF + 6 && Mathf.Abs(z - MineGen.ENTRY_Z) < MineGen.ENTRY_HALF + 6) return true;
            return x >= MineGen.STAIR_X0 - 2 && x <= MineGen.STAIR_X1 + 2 && z >= MineGen.STAIR_Z0 - 2 && z <= MineGen.STAIR_Z1 + 2;
        }

        // ------------------------------------------------------------------
        // 侵食・火山：できあがった洞窟を 1 枚（y）ずつ作り替える
        // ------------------------------------------------------------------
        public static void TransformSlab(byte[] b, int biome, int seed, int y)
        {
            if (biome == NONE || y <= 0 || y >= MineGen.SY - 1) return;
            for (int z = 1; z < MineGen.SZ - 1; z++)
                for (int x = 1; x < MineGen.SX - 1; x++)
                {
                    int i = MineGen.Index(x, y, z);
                    int v = b[i];
                    if (v == MineGen.AIR) continue;
                    if (biome == MAZE) { MazeOre(b, i, v, seed, x, y, z); continue; }
                    if (Protected(x, y, z)) continue;
                    bool open = Air(b, x, y + 1, z) || Air(b, x, y - 1, z) || Air(b, x + 1, y, z) || Air(b, x - 1, y, z) || Air(b, x, y, z + 1) || Air(b, x, y, z - 1);
                    float r = PropMath.Hash01(seed, x, y, z, 61);
                    if (biome == CORRUPT)
                    {
                        if (Rock(v)) b[i] = (byte)(open && r < 0.22f ? MineGen.MOSS : r < 0.75f ? MineGen.BLACKROCK : MineGen.HARDSTONE);   // 黒紫の岩・うごめく苔
                        else if (v == MineGen.WATER) b[i] = MineGen.SILK;                                                                     // 水たまりは糸の膜に
                        else if ((v == MineGen.COAL || v == MineGen.COPPER || v == MineGen.IRON) && r < 0.35f) b[i] = r < 0.2f ? MineGen.TEAL : MineGen.RED;   // 侵食された鉱石は結晶に
                        if (open && v != MineGen.MOSS && Air(b, x, y - 1, z) && r > 0.965f && y > 2) b[MineGen.Index(x, y - 1, z)] = MineGen.SILK;   // 天井から垂れる糸
                    }
                    else if (biome == VOLCANO)
                    {
                        if (Rock(v))
                        {
                            bool floor = Air(b, x, y + 1, z) && !Air(b, x, y - 1, z);
                            if (floor && r < 0.045f && y < MineGen.ENTRY_FLOOR_Y - 14) b[i] = MineGen.LAVA;          // 床の溶岩のたまり
                            else if (open && r < 0.09f) b[i] = MineGen.MAGMA;                                       // 光るひび
                            else b[i] = (byte)(r < 0.8f ? MineGen.HARDSTONE : MineGen.BLACKROCK);
                        }
                        else if (v == MineGen.WATER) b[i] = MineGen.MAGMA;
                        else if (v == MineGen.MOSS || v == MineGen.SILK) b[i] = MineGen.GRAVEL;                       // 苔・糸は灰に
                    }
                }
        }

        /// <summary>迷宮の壁（通路に面した所）に鉱石を埋める（鉱石は壊せる。その奥はまた壁）。</summary>
        static void MazeOre(byte[] b, int i, int v, int seed, int x, int y, int z)
        {
            if (v != MineGen.DARK_BRICK) return;
            if (!(Air(b, x + 1, y, z) || Air(b, x - 1, y, z) || Air(b, x, y, z + 1) || Air(b, x, y, z - 1))) return;
            float r = PropMath.Hash01(seed, x, y, z, 62);
            if (r >= 0.045f) return;
            int depth = MineGen.DepthOf(y);
            b[i] = MineGen.OreFor(depth, (int)(PropMath.Hash01(seed, x, y, z, 63) * 100f));
        }

        // ------------------------------------------------------------------
        // 迷宮：全体を壊せない壁で埋め（1 枚ずつ）、階ごとに迷路を掘る
        // ------------------------------------------------------------------
        public const int CELL = 4;                 // 迷路の 1 マス（通路 3 ＋ 壁 1）
        public const int FLOOR_GAP = 9;            // 階の間（通路の高さ 4 ＋ 床と天井 5）
        public const int FIRST_FLOOR = 4;
        public static int Floors() { return (MineGen.ENTRY_FLOOR_Y - 16 - FIRST_FLOOR) / FLOOR_GAP; }
        public static int FloorY(int k) { return FIRST_FLOOR + k * FLOOR_GAP; }
        public static int GridW() { return (MineGen.SX - 8) / CELL; }
        public static int GridD() { return (MineGen.SZ - 8) / CELL; }
        static int CellX(int i) { return 4 + i * CELL; }
        static int CellZ(int j) { return 4 + j * CELL; }

        public static void FillSlab(byte[] b, int y)
        {
            if (y <= 0 || y >= MineGen.SY - 1) return;
            for (int z = 1; z < MineGen.SZ - 1; z++)
                for (int x = 1; x < MineGen.SX - 1; x++) b[MineGen.Index(x, y, z)] = MineGen.DARK_BRICK;
        }

        static void Box(byte[] b, int x0, int y0, int z0, int x1, int y1, int z1, byte v)
        {
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        if (MineGen.Inside(x, y, z) && !MineGen.IsBorder(x, y, z)) b[MineGen.Index(x, y, z)] = v;
        }

        /// <summary>k 階の迷路を掘る（穴掘り法：行き止まりの多い迷路に、少しだけ輪を足す）。上の階へのらせん階段の塔と、下へ落ちる穴も。</summary>
        public static void CarveFloor(byte[] b, int k, int seed)
        {
            int gw = GridW(), gd = GridD(), fy = FloorY(k);
            int n = gw * gd;
            bool[] seen = new bool[n];
            int[] stack = new int[n];
            int top = 0;
            int start = (int)(PropMath.Hash01(seed, k, 0, 0, 70) * n) % n;
            stack[top++] = start; seen[start] = true;
            CarveCell(b, start % gw, start / gw, fy);
            int guard = 0;
            while (top > 0 && guard++ < n * 8)
            {
                int c = stack[top - 1], ci = c % gw, cj = c / gw;
                // まだ行っていない隣（4 方向）をひとつ選ぶ
                int pick = -1, cnt = 0;
                for (int d = 0; d < 4; d++)
                {
                    int ni = ci + (d == 0 ? 1 : d == 1 ? -1 : 0), nj = cj + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (ni < 0 || nj < 0 || ni >= gw || nj >= gd || seen[ni + nj * gw]) continue;
                    cnt++;
                    if (PropMath.Hash01(seed, c, k, cnt, 71) < 1f / cnt) pick = d;
                }
                if (pick < 0) { top--; continue; }
                int pi = ci + (pick == 0 ? 1 : pick == 1 ? -1 : 0), pj = cj + (pick == 2 ? 1 : pick == 3 ? -1 : 0);
                CarveLink(b, ci, cj, pi, pj, fy);
                CarveCell(b, pi, pj, fy);
                seen[pi + pj * gw] = true;
                stack[top++] = pi + pj * gw;
            }
            // 輪を少し（行き止まりばかりにしない）
            for (int t = 0; t < n / 10; t++)
            {
                int c = (int)(PropMath.Hash01(seed, t, k, 1, 72) * n) % n, ci = c % gw, cj = c / gw;
                if (PropMath.Hash01(seed, t, k, 2, 73) < 0.5f) { if (ci + 1 < gw) CarveLink(b, ci, cj, ci + 1, cj, fy); }
                else if (cj + 1 < gd) CarveLink(b, ci, cj, ci, cj + 1, fy);
            }
            // 上の階へのらせん階段の塔（3 つ）と、下の階へ落ちる穴（4 つ）
            if (k + 1 < Floors())
                for (int t = 0; t < 3; t++)
                {
                    int ci = 1 + (int)(PropMath.Hash01(seed, k, t, 3, 74) * (gw - 2)), cj = 1 + (int)(PropMath.Hash01(seed, k, t, 4, 75) * (gd - 2));
                    Tower(b, CellX(ci), CellZ(cj), fy, FloorY(k + 1));
                }
            if (k > 0)
                for (int t = 0; t < 4; t++)
                {
                    int ci = (int)(PropMath.Hash01(seed, k, t, 5, 76) * gw) % gw, cj = (int)(PropMath.Hash01(seed, k, t, 6, 77) * gd) % gd;
                    int x0 = CellX(ci), z0 = CellZ(cj);
                    Box(b, x0, FloorY(k - 1) + 4, z0, x0 + 2, fy - 1, z0 + 2, MineGen.AIR);   // 床に穴（下の階の通路へ）
                }
        }

        static void CarveCell(byte[] b, int i, int j, int fy)
        {
            int x0 = CellX(i), z0 = CellZ(j);
            Box(b, x0, fy, z0, x0 + 2, fy + 3, z0 + 2, MineGen.AIR);
        }

        static void CarveLink(byte[] b, int i0, int j0, int i1, int j1, int fy)
        {
            int xa = CellX(Mathf.Min(i0, i1)), za = CellZ(Mathf.Min(j0, j1));
            if (i0 != i1) Box(b, xa + 3, fy, za, xa + 3, fy + 3, za + 2, MineGen.AIR);   // 東西の壁に穴
            else Box(b, xa, fy, za + 3, xa + 2, fy + 3, za + 3, MineGen.AIR);           // 南北の壁に穴
        }

        /// <summary>らせん階段の塔：3×3 の縦穴の真ん中に柱、まわりの 8 マスに 1 段ずつ板の段（ジャンプで 1 段ずつ上がる）。</summary>
        static void Tower(byte[] b, int x0, int z0, int yLow, int yHigh)
        {
            Box(b, x0, yLow, z0, x0 + 2, yHigh + 3, z0 + 2, MineGen.AIR);
            Box(b, x0 + 1, yLow, z0 + 1, x0 + 1, yHigh - 1, z0 + 1, MineGen.DARK_BRICK);   // 柱
            int[] px = { 0, 1, 2, 2, 2, 1, 0, 0 }, pz = { 0, 0, 0, 1, 2, 2, 2, 1 };
            int d = yHigh - yLow;
            for (int s = 0; s < d; s++)
            {
                int c = s % 8;
                int idx = MineGen.Index(x0 + px[c], yLow + s, z0 + pz[c]);
                b[idx] = MineGen.PLANKS;
            }
        }

        // ------------------------------------------------------------------
        // 見た目：ブロックごとの色（頂点の色に掛ける）
        // ------------------------------------------------------------------
        public static Color Tint(int biome, int block)
        {
            if (biome == CORRUPT)
            {
                if (Rock(block)) return new Color(0.62f, 0.46f, 0.82f);
                if (block == MineGen.MOSS) return new Color(1f, 0.45f, 1f);
                if (block == MineGen.SILK) return new Color(0.85f, 0.7f, 1f);
            }
            else if (biome == VOLCANO)
            {
                if (Rock(block)) return new Color(0.82f, 0.5f, 0.42f);
                if (block == MineGen.GRAVEL) return new Color(0.55f, 0.5f, 0.5f);
            }
            else if (biome == MAZE)
            {
                if (block == MineGen.DARK_BRICK) return new Color(0.7f, 0.78f, 0.95f);
                if (Rock(block)) return new Color(0.6f, 0.66f, 0.8f);
            }
            return Color.white;
        }
    }
}
