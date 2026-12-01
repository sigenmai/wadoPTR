using System.Linq;
using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class EventTests
    {
        static byte[] Base(int seed, out int[] props, out int[] count, out int[] placed, out int[] centers)
        {
            var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
            props = new int[MineDeco.MAX_PROPS * MineDeco.PROP_STRIDE]; count = new int[1]; placed = new int[MineDeco.STRUCTURES]; centers = new int[MineDeco.CENTERS_LEN];
            MineGen.GenerateAll(b, seed, 1, props, count, placed, centers);
            return b;
        }

        static int CountBlock(byte[] b, byte v) { int n = 0; foreach (var x in b) if (x == v) n++; return n; }

        [Test]
        public void EachEventChangesTheMine()
        {
            for (int ev = 0; ev < RunRules.EVENT_TYPES; ev++)
            {
                var b = Base(3, out var props, out var count, out var placed, out var centers);
                var before = (byte[])b.Clone(); int propsBefore = count[0];
                var rng = new int[1]; MineGen.Seed(rng, 99);
                MineEvents.Apply(b, rng, 5, new[] { ev }, 1, MineGen.SILVER, props, count, placed, centers);
                int changed = 0; for (int i = 0; i < b.Length; i++) if (b[i] != before[i]) changed++;
                Assert.IsTrue(changed > 0 || count[0] > propsBefore, MineEvents.Name(ev) + " が何も変えていない");
                switch (ev)
                {
                    case MineEvents.GOLD_RUSH: Assert.Greater(CountBlock(b, MineGen.GOLD), CountBlock(before, MineGen.GOLD) + 20); break;
                    case MineEvents.FLOOD: Assert.Greater(CountBlock(b, MineGen.WATER), CountBlock(before, MineGen.WATER)); break;
                    case MineEvents.GOOD_PRICE: Assert.Greater(CountBlock(b, MineGen.SILVER), CountBlock(before, MineGen.SILVER)); break;
                    case MineEvents.STAR_CRATER: Assert.Greater(CountBlock(b, MineGen.STAR), 4); break;
                    case MineEvents.RAINBOW_VEIN: Assert.Greater(CountBlock(b, MineGen.RAINBOW), CountBlock(before, MineGen.RAINBOW)); break;
                    case MineEvents.NUSHI_NEST: Assert.AreEqual(1, placed[MineDeco.ST_NUSHI_DEN]); break;
                    case MineEvents.SILVER_LAKE: Assert.Greater(CountBlock(b, MineGen.SILVER), CountBlock(before, MineGen.SILVER) + 50); break;
                }
            }
        }

        [Test]
        public void NushiSleepsInItsDenDuringTheNestEvent()
        {
            var b = Base(4, out var props, out var count, out var placed, out var centers);
            var rng = new int[1]; MineGen.Seed(rng, 7);
            MineEvents.Apply(b, rng, 5, new[] { MineEvents.NUSHI_NEST }, 1, MineGen.GOLD, props, count, placed, centers);
            var plan = new int[EnemyMath.SLOTS * 4];
            EnemyMath.PlanSpawns(b, 4, 5, false, centers, plan);
            int st = MineDeco.StructureAt(centers, plan[1], plan[2], plan[3]);
            Assert.AreEqual(MineDeco.ST_NUSHI_DEN, st);
        }

        [Test]
        public void EventArtifactsOnlyDropDuringTheirEvent()
        {
            var o = new int[4]; int with = 0, without = 0;
            for (int i = 0; i < 4000; i++)
            {
                LootMath.Roll(i, 10, 20, 10, 5, -1, false, 1 << MineEvents.RAINBOW_VEIN, o); if (o[3] == ArtifactMath.RAINBOW_FEATHER) with++;
                LootMath.Roll(i, 10, 20, 10, 5, -1, false, 0, o); if (o[3] == ArtifactMath.RAINBOW_FEATHER) without++;
            }
            Assert.Greater(with, 0); Assert.AreEqual(0, without);
        }

        [Test]
        public void StarIronIsAValuable2x2Ore()
        {
            Assert.IsTrue(MineGen.IsOreBlock(MineGen.STAR));
            Assert.AreEqual(BackpackMath.ITEM_STAR_IRON, BackpackMath.OreItemKind(MineGen.STAR));
            Assert.Greater(MarketMath.BasePrice(MineGen.STAR), MarketMath.BasePrice(MineGen.RAINBOW));
            Assert.IsTrue(PickaxeMath.CanMine(PickaxeMath.TIERS - 1, MineGen.STAR));
        }
    }
}
