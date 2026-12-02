using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class PropTests
    {
        [Test]
        public void EveryFunctionalPropHasALabel()
        {
            int functional = 0;
            for (int m = 0; m < MineDeco.MODELS; m++)
            {
                if (PropMath.KindOf(m) == PropMath.NONE) continue;
                functional++;
                Assert.IsNotEmpty(PropMath.Label(m), "Use の案内：" + MineDeco.ModelName(m));
            }
            Assert.GreaterOrEqual(functional, 15);
        }

        [Test]
        public void LootIsMixedAndDeeperIsRicher()
        {
            int empty = 0, ore = 0, item = 0, shallowValue = 0, deepValue = 0;
            var o2 = new int[2];
            for (int i = 0; i < 2000; i++)
            {
                int r = PropMath.Loot(12345, i % 97, 100, i / 97, o2);
                if (r == 0) empty++; else if (r == 1) { ore++; Assert.IsTrue(MineGen.IsOreBlock(o2[0])); Assert.That(o2[1], Is.InRange(1, 3)); }
                else { item++; Assert.IsTrue(GadgetMath.IsGadget(o2[0]) || o2[0] == BackpackMath.ITEM_TORCH || o2[0] == BackpackMath.ITEM_FOOD || o2[0] == BackpackMath.ITEM_LADDER || o2[0] == BackpackMath.ITEM_FUEL || o2[0] == BackpackMath.ITEM_BOMB); }
                shallowValue += MarketMath.BasePrice(PropMath.DepthOre(MineGen.SY - 5, (i % 100) / 100f));
                deepValue += MarketMath.BasePrice(PropMath.DepthOre(5, (i % 100) / 100f));
            }
            Assert.Greater(empty, 200); Assert.Greater(ore, 800); Assert.Greater(item, 300);
            Assert.Greater(deepValue, shallowValue * 3, "深いほど高い鉱石");
        }

        [Test]
        public void SameSpotSameLoot()
        {
            var a = new int[2]; var b = new int[2];
            Assert.AreEqual(PropMath.Loot(7, 10, 20, 30, a), PropMath.Loot(7, 10, 20, 30, b));
            Assert.AreEqual(a[0], b[0]); Assert.AreEqual(a[1], b[1]);
        }
    }
}
