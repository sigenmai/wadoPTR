using System.Collections.Generic;
using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class BiomeTests
    {
        static int SeedFor(int biome) { for (int s = 1; s < 1000; s++) if (MineBiome.Of(s * 7919 + 11, 6) == biome) return s * 7919 + 11; return -1; }

        static byte[] Gen(int seed)
        {
            var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
            var props = new int[MineDeco.MAX_PROPS * MineDeco.PROP_STRIDE]; var count = new int[1]; var placed = new int[MineDeco.STRUCTURES]; var centers = new int[MineDeco.CENTERS_LEN];
            MineGen.GenerateAll(b, seed, 6, 0, props, count, placed, centers);
            return b;
        }

        [Test]
        public void OnlyRankSixChangesTheWholeMine()
        {
            for (int s = 1; s < 50; s++) Assert.AreEqual(MineBiome.NONE, MineBiome.Of(s, 5));
            var seen = new HashSet<int>();
            for (int s = 1; s < 50; s++) seen.Add(MineBiome.Of(s * 31, 6));
            CollectionAssert.AreEquivalent(new[] { MineBiome.CORRUPT, MineBiome.VOLCANO, MineBiome.MAZE }, seen);
        }

        static int[] Count(byte[] b) { var c = new int[MineGen.BLOCK_TYPES]; foreach (var v in b) if (v < c.Length) c[v]++; return c; }

        [Test]
        public void CorruptAndVolcanoLookDifferent()
        {
            var cor = Count(Gen(SeedFor(MineBiome.CORRUPT)));
            var vol = Count(Gen(SeedFor(MineBiome.VOLCANO)));
            Assert.Greater(cor[MineGen.MOSS], 20000, "侵食：壁の苔");
            Assert.Greater(cor[MineGen.BLACKROCK], cor[MineGen.STONE] * 5, "侵食：黒い岩が大半");
            Assert.Greater(vol[MineGen.LAVA], 2000, "火山：溶岩のたまり");
            Assert.Greater(vol[MineGen.MAGMA], 10000, "火山：光るひび");
            Assert.Less(vol[MineGen.STONE], vol[MineGen.HARDSTONE] / 5, "火山：硬い岩が大半");
        }

        static bool Air(byte[] b, int x, int y, int z) => MineGen.Inside(x, y, z) && b[MineGen.Index(x, y, z)] == MineGen.AIR;
        static bool Stand(byte[] b, int x, int y, int z) => Air(b, x, y, z) && Air(b, x, y + 1, z) && MineGen.Inside(x, y - 1, z) && !Air(b, x, y - 1, z);

        [Test]
        public void MazeHasUnbreakableWallsAndYouCanWalkDeepAndBack()
        {
            var b = Gen(SeedFor(MineBiome.MAZE));
            var c = Count(b);
            Assert.Greater(c[MineGen.DARK_BRICK], b.Length / 3, "迷宮：壁が大半");
            Assert.IsTrue(MineBiome.Unbreakable(MineBiome.MAZE, MineGen.DARK_BRICK));
            Assert.IsFalse(MineBiome.Unbreakable(MineBiome.VOLCANO, MineGen.DARK_BRICK));
            int ores = 0; for (int o = MineGen.COAL; o <= MineGen.RAINBOW; o++) ores += c[o];
            Assert.Greater(ores, 3000, "迷宮：壁に鉱石");
            // 入口から歩いて行ける所と、そこから入口へ戻れるか（1 段は上がれる、何段でも落ちられる）
            int SX = MineGen.SX, SY = MineGen.SY, SZ = MineGen.SZ;
            var fwd = new Dictionary<int, List<int>>();
            var seen = new HashSet<int>(); var q = new Queue<int>();
            int start = MineGen.Index(MineGen.ENTRY_X, MineGen.ENTRY_FLOOR_Y, MineGen.ENTRY_Z);
            Assert.IsTrue(Stand(b, MineGen.ENTRY_X, MineGen.ENTRY_FLOOR_Y, MineGen.ENTRY_Z));
            seen.Add(start); q.Enqueue(start);
            var back = new Dictionary<int, List<int>>();
            int[] dx = { 1, -1, 0, 0 }, dz = { 0, 0, 1, -1 };
            while (q.Count > 0)
            {
                int i = q.Dequeue(); int x = i % SX, z = (i / SX) % SZ, y = i / (SX * SZ);
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + dx[k], nz = z + dz[k];
                    var nexts = new List<int>();
                    if (Stand(b, nx, y + 1, nz) && Air(b, x, y + 2, z)) nexts.Add(MineGen.Index(nx, y + 1, nz));
                    if (Air(b, nx, y, nz) && Air(b, nx, y + 1, nz)) for (int yy = y; yy > 0; yy--) { if (!Air(b, nx, yy, nz)) break; if (Stand(b, nx, yy, nz)) { nexts.Add(MineGen.Index(nx, yy, nz)); break; } }
                    foreach (int nb in nexts)
                    {
                        if (!back.TryGetValue(nb, out var l)) back[nb] = l = new List<int>();
                        l.Add(i);
                        if (seen.Add(nb)) q.Enqueue(nb);
                    }
                }
            }
            var ok = new HashSet<int>();
            for (int z = MineGen.ENTRY_Z - MineGen.ENTRY_HALF; z <= MineGen.ENTRY_Z + MineGen.ENTRY_HALF; z++)
                for (int x = MineGen.ENTRY_X - MineGen.ENTRY_HALF; x <= MineGen.ENTRY_X + MineGen.ENTRY_HALF; x++)
                { int i = MineGen.Index(x, MineGen.ENTRY_FLOOR_Y, z); if (ok.Add(i)) q.Enqueue(i); }
            while (q.Count > 0) { int i = q.Dequeue(); if (back.TryGetValue(i, out var ps)) foreach (int p in ps) if (ok.Add(p)) q.Enqueue(p); }
            int deepFwd = 0, deepBack = 0, stuck = 0;
            foreach (int i in seen)
            {
                int d = MineGen.ENTRY_FLOOR_Y - i / (SX * SZ);
                if (d > deepFwd) deepFwd = d;
                if (ok.Contains(i)) { if (d > deepBack) deepBack = d; } else stuck++;
            }
            TestContext.WriteLine("迷宮：行ける深さ " + deepFwd + "、戻れる深さ " + deepBack + "、戻れない所 " + stuck + " / " + seen.Count);
            Assert.GreaterOrEqual(deepBack, 90, "迷宮の深い階から入口へ戻れる");
            Assert.Less(stuck, seen.Count / 10, "落ちたら戻れない所が多すぎる");
        }
    }
}
