using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class DangerVeinTests
    {
        [Test]
        public void RichOreSitsNextToDanger()
        {
            int checkedSeeds = 0, withDanger = 0;
            double nearValue = 0, nearCells = 0, farValue = 0, farCells = 0;
            for (int seed = 1; seed <= 6; seed++)
            {
                var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
                var props = new int[MineDeco.MAX_PROPS * MineDeco.PROP_STRIDE]; var count = new int[1];
                var placed = new int[MineDeco.STRUCTURES]; var centers = new int[MineDeco.CENTERS_LEN];
                MineGen.GenerateAll(b, seed * 7919, 3, 0, props, count, placed, centers);
                checkedSeeds++;
                int n = centers[MineDeco.MAX_CENTERS * 4];
                bool any = false;
                for (int i = 0; i < n; i++)
                {
                    int st = centers[i * 4];
                    if (st != MineDeco.ST_LAVAFALL && st != MineDeco.ST_FORGE && st != MineDeco.ST_SPIDER_NEST && st != MineDeco.ST_NUSHI_DEN && st != MineDeco.ST_CATACOMB && st != MineDeco.ST_CANYON) continue;
                    any = true;
                    int cx = centers[i * 4 + 1], fy = centers[i * 4 + 2], cz = centers[i * 4 + 3], r = MineDeco.Radius(st) + 4;
                    for (int x = cx - r; x <= cx + r; x++) for (int z = cz - r; z <= cz + r; z++) for (int y = fy - 2; y <= fy + 6; y++)
                    {
                        if (!MineGen.Inside(x, y, z)) continue;
                        int bl = b[MineGen.Index(x, y, z)];
                        if (MineGen.IsOreBlock(bl)) nearValue += MarketMath.BasePrice(bl);
                        nearCells++;
                    }
                }
                if (any) withDanger++;
                for (int k = 0; k < 40000; k++)
                {
                    var rnd = new System.Random(seed * 1000 + k); int x = rnd.Next(MineGen.SX), y = rnd.Next(MineGen.SY), z = rnd.Next(MineGen.SZ);
                    int bl = b[MineGen.Index(x, y, z)];
                    if (MineGen.IsOreBlock(bl)) farValue += MarketMath.BasePrice(bl);
                    farCells++;
                }
            }
            Assert.Greater(withDanger, 0, "危ない所が 1 つも無い");
            Assert.Greater(nearValue / nearCells, 1.5 * farValue / farCells, "危ない所のそばは鉱石の値打ちが濃い");
        }
    }
}
