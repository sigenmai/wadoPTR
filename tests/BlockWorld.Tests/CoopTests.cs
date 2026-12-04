using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class CoopTests
    {
        [Test]
        public void PillarsAndGiantOresAppear()
        {
            int pillars = 0, giants = 0;
            for (int seed = 1; seed <= 6; seed++)
            {
                var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
                var props = new int[MineDeco.MAX_PROPS * MineDeco.PROP_STRIDE]; var count = new int[1]; var placed = new int[MineDeco.STRUCTURES];
                var centers = new int[MineDeco.CENTERS_LEN];
                MineGen.GenerateAll(b, seed, 3, props, count, placed, centers);
                var b2 = new byte[b.Length];
                MineGen.GenerateAll(b2, seed, 3, props, count, placed, centers);
                CollectionAssert.AreEqual(b, b2, "同じ種なら同じ鉱山");
                for (int x = 0; x < MineGen.SX; x++) for (int z = 0; z < MineGen.SZ; z++) for (int y = 1; y < MineGen.SY - 1; y++)
                    if (b[MineGen.Index(x, y, z)] == MineGen.DIAMOND && b[MineGen.Index(x, y + 1, z)] != MineGen.AIR && b[MineGen.Index(x + 1, y, z)] != MineGen.AIR && b[MineGen.Index(x - 1, y, z)] != MineGen.AIR) giants++;
            }
            Assert.Greater(giants, 0, "巨大な鉱石の芯（ダイヤ）");
            // 柱は空の部屋に立つ：手で作った部屋で確かめる
            var room = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
            for (int i = 0; i < room.Length; i++) room[i] = MineGen.STONE;
            for (int x = 20; x < MineGen.SX - 20; x++) for (int z = 20; z < MineGen.SZ - 20; z++) for (int y = 30; y < 40; y++) room[MineGen.Index(x, y, z)] = MineGen.AIR;
            var pl = new int[MineDeco.MAX_PILLARS * 4];
            pillars = MineDeco.Pillars(room, 5, pl);
            Assert.Greater(pillars, 0);
            for (int i = 0; i < pillars; i++)
            {
                int x = pl[i * 4], z = pl[i * 4 + 1], y0 = pl[i * 4 + 2], y1 = pl[i * 4 + 3];
                Assert.AreEqual(30, y0); Assert.AreEqual(40, y1);
                for (int y = y0; y < y1; y++) Assert.AreNotEqual(MineGen.AIR, room[MineGen.Index(x + 1, y, z + 1)]);
                Assert.AreEqual(i, MineDeco.PillarAt(pl, pillars, x + 1, y0 + 3, z));
                Assert.AreEqual(-1, MineDeco.PillarAt(pl, pillars, x + 2, y0 + 3, z));
            }
        }
    }
}
