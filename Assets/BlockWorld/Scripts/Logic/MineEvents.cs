using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// その回のイベント（RunRules.DrawEvents）を鉱山に反映する（設計書「4. イベント」）。Static only (UdonSharp-safe)。
    /// 鉱脈を置いたあと、入口を掘り直す前に呼ぶ（MineGen.GenerateAll と MineWorld の順は同じ）。
    ///   0 金が多い／1 水が多い／2 石炭の大鉱脈／3 宝箱が多い／4 青緑の結晶の洞窟／5 相場の良い鉱石が多い
    ///   6 隠し宝物庫／7 銀の地底湖／8 結晶の大空洞／9 流れ星の穴／10 虹色の鉱脈／11 ハンターの巣（★5）
    /// </summary>
    public class MineEvents : UdonSharp.UdonSharpBehaviour
    {
        public const int GOLD_RUSH = 0, FLOOD = 1, COAL_SEAM = 2, CHESTS = 3, TEAL_CAVE = 4, GOOD_PRICE = 5,
                         HIDDEN_VAULT = 6, SILVER_LAKE = 7, CRYSTAL_HALL = 8, STAR_CRATER = 9, RAINBOW_VEIN = 10, NUSHI_NEST = 11;

        public static string Name(int ev)
        {
            switch (ev)
            {
                case GOLD_RUSH: return "金が多い"; case FLOOD: return "水が多い"; case COAL_SEAM: return "石炭の大鉱脈"; case CHESTS: return "古い坑道の宝箱が多い";
                case TEAL_CAVE: return "青緑の結晶の洞窟"; case GOOD_PRICE: return "相場の良い鉱石が多い"; case HIDDEN_VAULT: return "隠し宝物庫";
                case SILVER_LAKE: return "銀の地底湖"; case CRYSTAL_HALL: return "結晶の大空洞"; case STAR_CRATER: return "流れ星の穴";
                case RAINBOW_VEIN: return "虹色の鉱脈";
            }
            return "ハンターの巣";
        }

        public static int Mask(int[] events, int n)
        {
            int m = 0;
            for (int i = 0; i < n; i++) m |= 1 << events[i];
            return m;
        }

        /// <summary>今日いちばん相場の良い鉱石（基準の値段に対する倍率が一番高いもの）。</summary>
        public static int BestOre(int day)
        {
            int best = MineGen.GOLD; float bm = 0f;
            for (int o = MineGen.COAL; o <= MineGen.RAINBOW; o++)
            {
                float m = MarketMath.Multiplier(o, day);
                if (m > bm) { bm = m; best = o; }
            }
            return best;
        }

        public static void Apply(byte[] b, int[] rng, int rank, int[] events, int n, int bestOre, int[] props, int[] count, int[] placed, int[] centers)
        {
            for (int i = 0; i < n; i++) ApplyOne(b, rng, rank, events[i], bestOre, props, count, placed, centers);
        }

        static void ApplyOne(byte[] b, int[] rng, int rank, int ev, int bestOre, int[] props, int[] count, int[] placed, int[] centers)
        {
            int[] p = new int[3];
            if (ev == GOLD_RUSH) { for (int k = 0; k < 14 * MineGen.AREA; k++) Vein(b, rng, 1 + MineGen.Range(rng, 3), MineGen.GOLD, 5); return; }
            if (ev == GOOD_PRICE) { for (int k = 0; k < 12 * MineGen.AREA; k++) Vein(b, rng, LayerFor(bestOre), (byte)bestOre, 5); return; }
            if (ev == RAINBOW_VEIN) { for (int k = 0; k < 6 * MineGen.AREA; k++) Vein(b, rng, 2 + MineGen.Range(rng, 2), MineGen.RAINBOW, 4); return; }
            if (ev == COAL_SEAM)
            {
                for (int k = 0; k < 3 * MineGen.AREA; k++)
                {
                    int x = 8 + MineGen.Range(rng, MineGen.SX - 16), z = 8 + MineGen.Range(rng, MineGen.SZ - 16), y = MineDeco.YForLayer(rng, 0);
                    Blob(b, x, y, z, 3.5f, MineGen.COAL);
                }
                return;
            }
            if (ev == FLOOD)
            {
                for (int k = 0; k < 24 * MineGen.AREA; k++)
                    if (MineDeco.FindFloor(b, rng, MineGen.Range(rng, 3), p) && !MineDeco.NearStructure(centers, p[0], p[1], p[2])) Pool(b, p[0], p[1], p[2], 2 + MineGen.Range(rng, 3), MineGen.WATER);
                return;
            }
            if (ev == CHESTS)
            {
                for (int k = 0; k < 10 * MineGen.AREA; k++)
                    if (MineDeco.FindFloor(b, rng, MineGen.Range(rng, 3), p)) MineDeco.AddProp(props, count, MineDeco.MODEL_LOOT_CHEST, p[0] + 0.5f, p[1], p[2] + 0.5f, k);
                return;
            }
            if (ev == TEAL_CAVE || ev == CRYSTAL_HALL)
            {
                int layer = ev == TEAL_CAVE ? 1 : 3;
                float r = ev == TEAL_CAVE ? 7f : 10f;
                int x = 14 + MineGen.Range(rng, MineGen.SX - 28), z = 14 + MineGen.Range(rng, MineGen.SZ - 28), y = MineDeco.YForLayer(rng, layer) + 4;
                MineGen.CarveSphere(b, x + 0.5f, y + 0.5f, z + 0.5f, r);
                // 殻に結晶
                int ri = (int)r + 1;
                for (int yy = y - ri; yy <= y + ri; yy++) for (int zz = z - ri; zz <= z + ri; zz++) for (int xx = x - ri; xx <= x + ri; xx++)
                {
                    if (!MineGen.Inside(xx, yy, zz) || MineGen.IsBorder(xx, yy, zz)) continue;
                    float d = Mathf.Sqrt((xx - x) * (xx - x) + (yy - y) * (yy - y) + (zz - z) * (zz - z));
                    int i = MineGen.Index(xx, yy, zz);
                    if (d > r && d < r + 1.2f && MineGen.IsGround(b[i]) && MineGen.Range(rng, 100) < 40)
                        b[i] = ev == TEAL_CAVE ? MineGen.TEAL : (MineGen.Range(rng, 3) == 0 ? MineGen.RED : MineGen.DIAMOND);
                }
                int model = ev == TEAL_CAVE ? MineDeco.MODEL_CRYSTAL_TEAL_BIG : MineDeco.MODEL_CRYSTAL_PURPLE_BIG;
                int small = ev == TEAL_CAVE ? MineDeco.MODEL_CRYSTAL_TEAL : MineDeco.MODEL_CRYSTAL_PURPLE;
                for (int k = 0; k < 14; k++)
                {
                    int xx = x + MineGen.Range(rng, 2 * ri) - ri, zz = z + MineGen.Range(rng, 2 * ri) - ri, yy = y;
                    while (yy > y - ri && !MineDeco.Solid(b, xx, yy - 1, zz)) yy--;
                    if (MineDeco.Solid(b, xx, yy, zz) || !MineDeco.Solid(b, xx, yy - 1, zz)) continue;
                    MineDeco.AddProp(props, count, k % 3 == 0 ? model : small, xx + 0.5f, yy, zz + 0.5f, k);
                }
                MineDeco.Tunnel(b, x + (int)r, y - (int)r + 2, z, 0, 12);
                MineDeco.Tunnel(b, x - (int)r, y - (int)r + 2, z, 1, 12);
                return;
            }
            if (ev == SILVER_LAKE)
            {
                int x = 14 + MineGen.Range(rng, MineGen.SX - 28), z = 14 + MineGen.Range(rng, MineGen.SZ - 28), fy = MineDeco.YForLayer(rng, 1);
                for (int yy = fy; yy <= fy + 7; yy++) for (int zz = z - 10; zz <= z + 10; zz++) for (int xx = x - 10; xx <= x + 10; xx++)
                {
                    float dx = (xx - x) / 10.5f, dz = (zz - z) / 10.5f, dy = (yy - fy) / 7.5f;
                    if (dx * dx + dz * dz + dy * dy <= 1f) MineDeco.Set(b, xx, yy, zz, MineGen.AIR);
                }
                for (int zz = z - 9; zz <= z + 9; zz++) for (int xx = x - 9; xx <= x + 9; xx++)
                {
                    if ((xx - x) * (xx - x) + (zz - z) * (zz - z) > 81) continue;
                    MineDeco.Set(b, xx, fy, zz, MineGen.WATER); MineDeco.Set(b, xx, fy - 1, zz, MineGen.SILVER);   // 湖の底に銀がびっしり
                }
                for (int k = 0; k < 8; k++) MineDeco.AddProp(props, count, MineDeco.MODEL_MUSHROOM_SMALL, x - 9.5f + MineGen.Range(rng, 2) * 19, fy + 1, z - 6.5f + MineGen.Range(rng, 14), k);
                MineDeco.Tunnel(b, x + 10, fy + 1, z, 0, 12); MineDeco.Tunnel(b, x - 10, fy + 1, z, 1, 12);
                return;
            }
            if (ev == STAR_CRATER)
            {
                // 空から落ちた星：上の層から熱の層まで斜めの穴、底のくぼみに星の鉄
                int x = 12 + MineGen.Range(rng, MineGen.SX - 24), z = 12 + MineGen.Range(rng, MineGen.SZ - 24);
                int top = MineGen.SY - 14, bottom = MineGen.SY - 1 - 72;
                float fx = x, fz = z, dx = (MineGen.Value(rng) - 0.5f) * 0.4f, dz = (MineGen.Value(rng) - 0.5f) * 0.4f;
                for (int y = top; y > bottom; y--) { MineGen.CarveSphere(b, fx + 0.5f, y, fz + 0.5f, 2.6f); fx += dx; fz += dz; }
                int cx = Mathf.RoundToInt(fx), cz = Mathf.RoundToInt(fz);
                MineGen.CarveSphere(b, cx + 0.5f, bottom + 2f, cz + 0.5f, 5f);
                for (int k = 0; k < 14; k++)
                {
                    int xx = cx - 4 + MineGen.Range(rng, 9), zz = cz - 4 + MineGen.Range(rng, 9);
                    int yy = bottom + 4;
                    while (yy > bottom - 6 && !MineDeco.Solid(b, xx, yy, zz)) yy--;
                    MineDeco.Set(b, xx, yy, zz, MineGen.STAR);
                }
                for (int yy = bottom - 3; yy <= bottom + 2; yy++) for (int zz = cz - 6; zz <= cz + 6; zz++) for (int xx = cx - 6; xx <= cx + 6; xx++)
                    if (MineGen.Inside(xx, yy, zz) && b[MineGen.Index(xx, yy, zz)] != MineGen.AIR && b[MineGen.Index(xx, yy, zz)] != MineGen.STAR && MineGen.Range(rng, 100) < 25)
                        MineDeco.Set(b, xx, yy, zz, MineGen.MAGMA);
                MineDeco.AddProp(props, count, MineDeco.MODEL_LOOT_CHEST, cx + 0.5f, FloorAt(b, cx, bottom + 3, cz), cz + 0.5f, 0);
                MineDeco.Tunnel(b, cx + 5, bottom, cz, 0, 14);
                return;
            }
            if (ev == HIDDEN_VAULT)
            {
                // 洞窟とつながっていない宝物庫（壁を掘って探す。探知機なら宝石が透けて見える）
                for (int t = 0; t < 30; t++)
                {
                    int x = 8 + MineGen.Range(rng, MineGen.SX - 16), z = 8 + MineGen.Range(rng, MineGen.SZ - 16), y = MineDeco.YForLayer(rng, 1 + MineGen.Range(rng, 2));
                    bool solid = true;
                    for (int k = -4; k <= 4 && solid; k += 2) for (int j = -4; j <= 4 && solid; j += 2) for (int h = -1; h <= 5 && solid; h += 2)
                        if (!MineDeco.Solid(b, x + k, y + h, z + j)) solid = false;
                    if (!solid) continue;
                    MineDeco.FillBox(b, x - 3, y - 1, z - 3, x + 3, y + 4, z + 3, MineGen.BRICK);
                    MineDeco.Air(b, x - 2, y, z - 2, x + 2, y + 3, z + 2);
                    MineDeco.Set(b, x - 2, y, z + 2, MineGen.DIAMOND); MineDeco.Set(b, x + 2, y, z + 2, MineGen.GOLD); MineDeco.Set(b, x + 2, y + 1, z + 2, MineGen.GOLD);
                    MineDeco.AddProp(props, count, MineDeco.MODEL_LOOT_CHEST, x - 0.5f, y, z + 1.4f, 2); MineDeco.AddProp(props, count, MineDeco.MODEL_LOOT_CHEST, x + 1.5f, y, z + 1.4f, 2);
                    MineDeco.AddProp(props, count, MineDeco.MODEL_LOOT_CHEST, x + 0.5f, y, z - 1.4f, 0);
                    MineDeco.AddProp(props, count, MineDeco.MODEL_WALL_LANTERN, x + 0.5f, y, z + 2.5f, 0);
                    return;
                }
                return;
            }
            if (ev == NUSHI_NEST) { MineDeco.PlaceSpecial(MineDeco.ST_NUSHI_DEN, b, rng, rank, props, count, placed, centers); return; }
        }

        static int LayerFor(int ore)
        {
            if (ore <= MineGen.COPPER) return 0;
            if (ore <= MineGen.TEAL) return 1;
            if (ore <= MineGen.RED) return 2;
            return 3;
        }

        static void Vein(byte[] b, int[] rng, int layer, byte ore, int len)
        {
            int x = 2 + MineGen.Range(rng, MineGen.SX - 4), z = 2 + MineGen.Range(rng, MineGen.SZ - 4), y = MineDeco.YForLayer(rng, layer);
            for (int k = 0; k < len; k++)
            {
                if (MineGen.Inside(x, y, z) && !MineGen.IsBorder(x, y, z) && MineGen.IsGround(b[MineGen.Index(x, y, z)])) b[MineGen.Index(x, y, z)] = ore;
                int d = MineGen.Range(rng, 6);
                if (d == 0) x++; else if (d == 1) x--; else if (d == 2) y++; else if (d == 3) y--; else if (d == 4) z++; else z--;
            }
        }

        static void Blob(byte[] b, int x, int y, int z, float r, byte v)
        {
            int ri = (int)r + 1;
            for (int yy = y - ri; yy <= y + ri; yy++) for (int zz = z - ri; zz <= z + ri; zz++) for (int xx = x - ri; xx <= x + ri; xx++)
            {
                if (!MineGen.Inside(xx, yy, zz) || MineGen.IsBorder(xx, yy, zz)) continue;
                int i = MineGen.Index(xx, yy, zz);
                if ((xx - x) * (xx - x) + (yy - y) * (yy - y) + (zz - z) * (zz - z) <= r * r && MineGen.IsGround(b[i])) b[i] = v;
            }
        }

        static void Pool(byte[] b, int x, int fy, int z, int r, byte v)
        {
            for (int zz = z - r; zz <= z + r; zz++) for (int xx = x - r; xx <= x + r; xx++)
            {
                if ((xx - x) * (xx - x) + (zz - z) * (zz - z) > r * r) continue;
                if (!MineGen.Inside(xx, fy - 1, zz) || MineGen.IsBorder(xx, fy - 1, zz)) continue;
                int i = MineGen.Index(xx, fy - 1, zz);
                if (MineGen.IsGround(b[i]) && !MineDeco.Solid(b, xx, fy, zz)) b[i] = v;
            }
        }

        static float FloorAt(byte[] b, int x, int y, int z)
        {
            while (y > 1 && !MineDeco.Solid(b, x, y - 1, z)) y--;
            return y;
        }
    }
}
