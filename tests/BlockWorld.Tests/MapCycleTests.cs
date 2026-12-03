using NUnit.Framework;
using BlockWorld;

public class MapCycleTests
{
    [Test]
    public void EpochAdvancesHourly()
    {
        Assert.AreEqual(0, MapCycle.Epoch(0));
        Assert.AreEqual(0, MapCycle.Epoch(MapCycle.PERIOD_MS - 1));
        Assert.AreEqual(1, MapCycle.Epoch(MapCycle.PERIOD_MS));
        Assert.AreEqual(-1, MapCycle.Epoch(-1));
        Assert.AreEqual(MapCycle.PERIOD_MS, MapCycle.MsLeft(0));
    }

    [Test]
    public void SeedsDifferAndArePositive()
    {
        int a = MapCycle.SeedOf(10, 77), b = MapCycle.SeedOf(11, 77);
        Assert.AreNotEqual(a, b);
        for (int e = -50; e < 50; e++) Assert.Greater(MapCycle.SeedOf(e, 12345), 0);
    }

    [Test]
    public void AdvanceWaitsForEmptyMine()
    {
        Assert.IsFalse(MapCycle.CanAdvance(3, 4, true));
        Assert.IsTrue(MapCycle.CanAdvance(3, 4, false));
        Assert.IsFalse(MapCycle.CanAdvance(4, 4, false));
    }

    [Test]
    public void AllSeasonsAppearAndAnomalyOnlyAtTop()
    {
        bool[] seen = new bool[MapCycle.SEASONS];
        for (int e = 0; e < 2000; e++)
        {
            int s5 = MapCycle.Season(MapCycle.SeedOf(e, 9), 5);
            Assert.AreNotEqual(MapCycle.S_ANOMALY, s5);
            seen[MapCycle.Season(MapCycle.SeedOf(e, 9), 6)] = true;
        }
        for (int s = 0; s < MapCycle.SEASONS; s++) Assert.IsTrue(seen[s], "season " + s);
    }

    [Test]
    public void BaseTerrainIsFixedAcrossSeeds()
    {
        // 鉱石・生成物は種で変わるが、虫の穴・空洞は同じ：両方とも空気の所がかなり重なる
        byte[] a = new byte[MineGen.SX * MineGen.SY * MineGen.SZ], b = new byte[a.Length];
        MineGen.GenerateAll(a, 101); MineGen.GenerateAll(b, 202);
        int both = 0, either = 0;
        for (int i = 0; i < a.Length; i++) { bool x = a[i] == MineGen.AIR, y = b[i] == MineGen.AIR; if (x && y) both++; if (x || y) either++; }
        Assert.Greater(both / (double)either, 0.6);
    }
}
