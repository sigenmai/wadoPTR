namespace BlockWorld
{
    /// <summary>
    /// 採掘シーズンの仕上げ（高さ 1 枚ずつ。場所から決まる値だけを使うので全員同じ）。
    ///   気象鉱石：鉱石の一部が一段珍しい鉱石に／浸水：低い区域の空気が水に／崩落：通路のところどころが砂利で塞がる、壁に遺物の宝箱の鉱石（金）／結晶：床から結晶の柱
    /// </summary>
    public class MineSeason : UdonSharp.UdonSharpBehaviour
    {
        public static void ApplySlab(byte[] b, int season, int seed, int y)
        {
            if (season == MapCycle.S_NORMAL || season == MapCycle.S_RICH || season == MapCycle.S_ANOMALY) return;
            if (y <= 0 || y >= MineGen.SY - 1) return;
            int flood = MapCycle.FloodLevel(MineGen.SY), depth = MineGen.DepthOf(y);
            int row = y * MineGen.LAYER;
            for (int z = 1; z < MineGen.SZ - 1; z++) for (int x = 1; x < MineGen.SX - 1; x++)
            {
                int i = row + z * MineGen.SX + x;
                byte v = b[i];
                if (season == MapCycle.S_WEATHER)
                {
                    if (MineGen.IsOreBlock(v) && v != MineGen.STAR && PropMath.Hash01(x, y, z, seed, 71) < 0.35f)
                    {
                        byte up = MineGen.OreFor(depth, 90 + (int)(PropMath.Hash01(x, y, z, seed, 72) * 10f));
                        if (up > v) b[i] = up;
                    }
                }
                else if (season == MapCycle.S_FLOOD)
                {
                    if (v == MineGen.AIR && y < flood && !NearEntry(x, z)) b[i] = MineGen.WATER;
                }
                else if (season == MapCycle.S_COLLAPSE)
                {
                    if (v == MineGen.AIR && !NearEntry(x, z) && PropMath.Hash01(x / 3, y / 3, z / 3, seed, 73) < 0.035f) b[i] = MineGen.GRAVEL;
                    else if (MineGen.IsGround(v) && PropMath.Hash01(x, y, z, seed, 74) < 0.0015f) b[i] = MineGen.GOLD;   // 埋もれた遺物
                }
                else if (season == MapCycle.S_CRYSTAL)
                {
                    if (v == MineGen.AIR && MineGen.IsGround(b[i - MineGen.LAYER]) && PropMath.Hash01(x, y, z, seed, 75) < 0.012f)
                    {
                        byte c = depth >= MineGen.DEPTH_HEAT ? MineGen.RED : MineGen.TEAL;
                        b[i] = c;
                        if (y + 1 < MineGen.SY - 1 && b[i + MineGen.LAYER] == MineGen.AIR && PropMath.Hash01(x, y, z, seed, 76) < 0.5f) b[i + MineGen.LAYER] = c;
                    }
                }
            }
        }

        static bool NearEntry(int x, int z)
        {
            int dx = x - MineGen.ENTRY_X, dz = z - MineGen.ENTRY_Z;
            return dx * dx + dz * dz < 12 * 12;
        }
    }
}
