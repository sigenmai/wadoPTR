using NUnit.Framework;
using BlockWorld;

public class RegionTests
{
    static byte[] Region(int seed, int rx, int rz)
    {
        var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
        MineGen.GenerateRegion(b, seed, 3, MineGen.GOLD, new int[MineDeco.MAX_PROPS * MineDeco.PROP_STRIDE], new int[1], new int[MineDeco.STRUCTURES], new int[MineDeco.CENTERS_LEN], rx, rz, MineGen.WORLD_R);
        return b;
    }

    [Test]
    public void NeighbourRegionsShareOpenings()
    {
        // 区域 (8,8) の +X の端と、区域 (9,8) の -X の端に、同じ高さ・同じ z の穴がある
        byte[] a = Region(77, 8, 8), b = Region(77, 9, 8);
        int both = 0;
        for (int y = 1; y < MineGen.SY - 1; y++) for (int z = 0; z < MineGen.SZ; z++)
            if (a[MineGen.Index(MineGen.SX - 1, y, z)] == MineGen.AIR && b[MineGen.Index(0, y, z)] == MineGen.AIR) both++;
        Assert.Greater(both, 5, "境目でつながる穴");
    }

    [Test]
    public void SameRegionSameSeedIsIdentical()
    {
        CollectionAssert.AreEqual(Region(5, 3, 11), Region(5, 3, 11));
    }

    [Test]
    public void WorldEdgeHasNoOpeningOutward()
    {
        byte[] a = Region(9, 0, 4);
        int open = 0;
        for (int y = 1; y < MineGen.SY - 1; y++) for (int z = 20; z < MineGen.SZ - 20; z++) if (a[MineGen.Index(0, y, z)] == MineGen.AIR) open++;
        Assert.Less(open, 400, "世界の端の外へ向かう道は掘らない（洞窟が少し触れるのは可）");
    }
}
