using System;
using System.Linq;
using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class DecoTests
    {
        [Test]
        public void StructuresRespectBudgetAndLimitsAndPropsStayInside()
        {
            int totalPlaced = 0;
            var perType = new int[MineDeco.STRUCTURES];
            for (int seed = 1; seed <= 30; seed++)
            {
                var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
                var props = new int[MineDeco.MAX_PROPS * MineDeco.PROP_STRIDE]; var count = new int[1]; var placed = new int[MineDeco.STRUCTURES];
                MineGen.GenerateAll(b, seed, 1, props, count, placed);
                int cost = 0, med = 0, small = 0;
                for (int st = 0; st < MineDeco.STRUCTURES; st++)
                {
                    Assert.LessOrEqual(placed[st], MineDeco.MaxEach(st), MineDeco.StructureName(st));
                    cost += placed[st] * (MineDeco.IsMedium(st) ? 2 : 1);
                    if (MineDeco.IsMedium(st)) med += placed[st]; else small += placed[st];
                    perType[st] += placed[st];
                }
                totalPlaced += placed.Sum();
                Assert.LessOrEqual(cost, MineDeco.Budget(1)); Assert.LessOrEqual(med, MineDeco.MAX_MEDIUM); Assert.LessOrEqual(small, MineDeco.MAX_SMALL);
                var perModel = new int[MineDeco.MODELS];
                for (int i = 0; i < count[0]; i++)
                {
                    int m = props[i * 5];
                    perModel[m]++;
                    float x = props[i * 5 + 1] / 16f, y = props[i * 5 + 2] / 16f, z = props[i * 5 + 3] / 16f;
                    Assert.That(x, Is.InRange(0f, MineGen.SX)); Assert.That(y, Is.InRange(0f, MineGen.SY)); Assert.That(z, Is.InRange(0f, MineGen.SZ));
                }
                for (int m = 0; m < MineDeco.MODELS; m++) Assert.LessOrEqual(perModel[m], MineDeco.MaxOf(m), MineDeco.ModelName(m));
                // 入口の部屋は空気のまま
                Assert.AreEqual(MineGen.AIR, b[MineGen.Index(MineGen.ENTRY_X, MineGen.ENTRY_FLOOR_Y + 1, MineGen.ENTRY_Z)]);
            }
            TestContext.WriteLine("30 個の鉱山で：" + string.Join("、", Enumerable.Range(0, MineDeco.STRUCTURES).Select(st => MineDeco.StructureName(st) + " " + perType[st])));
            Assert.Greater(totalPlaced / 30.0, 8.0, "1 つの鉱山に生成物が少なすぎる");
            Assert.IsTrue(perType.All(n => n > 0), "一度も出ない生成物がある");
        }

        [Test]
        public void DecoratedMineIsStillWalkableFromEntryToDeep()
        {
            for (int seed = 1; seed <= 10; seed++)
            {
                var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
                MineGen.GenerateAll(b, seed);
                var seen = new bool[b.Length]; var q = new System.Collections.Generic.Queue<int>();
                int s0 = MineGen.Index(MineGen.ENTRY_X, MineGen.ENTRY_FLOOR_Y, MineGen.ENTRY_Z); q.Enqueue(s0); seen[s0] = true; int deep = 0;
                while (q.Count > 0)
                {
                    int i = q.Dequeue(); int y = i / MineGen.LAYER, z = (i % MineGen.LAYER) / MineGen.SX, x = i % MineGen.SX;
                    deep = Math.Max(deep, MineGen.DepthOf(y));
                    for (int d = 0; d < 6; d++)
                    {
                        int nx = x + MineMesher.DirX(d), ny = y + MineMesher.DirY(d), nz = z + MineMesher.DirZ(d);
                        if (!MineGen.Inside(nx, ny, nz)) continue; int j = MineGen.Index(nx, ny, nz);
                        if (seen[j] || b[j] != MineGen.AIR) continue; seen[j] = true; q.Enqueue(j);
                    }
                }
                Assert.GreaterOrEqual(deep, MineGen.DEPTH_HEAT, "seed " + seed);
            }
        }

        [Test]
        public void ModelNamesExistInPropsJson()
        {
            var json = System.IO.File.ReadAllText(System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../../Assets/BlockWorld/Models/Props/props.json"));
            for (int m = 0; m < MineDeco.MODELS; m++) StringAssert.Contains("\"" + MineDeco.ModelName(m) + "\"", json);
        }
    }
}
