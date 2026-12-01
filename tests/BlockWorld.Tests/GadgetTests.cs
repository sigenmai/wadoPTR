using System.Linq;
using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class GadgetTests
    {
        [Test]
        public void ShelfHasEveryUsableItemOnceWithNamesModelsAndPrices()
        {
            var items = Enumerable.Range(0, GadgetMath.SHELF).Select(GadgetMath.ShelfItem).ToArray();
            Assert.AreEqual(items.Length, items.Distinct().Count());
            for (int k = BackpackMath.ITEM_MARKER; k < BackpackMath.ITEM_KINDS; k++)
            {
                Assert.Contains(k, items, "棚に無い：" + k);
                Assert.IsNotEmpty(GadgetMath.ItemName(k)); Assert.IsNotEmpty(GadgetMath.ItemModel(k));
                Assert.Greater(GadgetMath.Price(k), 0);
                Assert.That(GadgetMath.WorkshopLevel(k), Is.InRange(1, RunRules.FACILITY_MAX));
            }
            // 最初から買える物がある（工房 Lv1）
            Assert.IsTrue(items.Any(k => GadgetMath.WorkshopLevel(k) == 1));
        }

        [Test]
        public void JumpPadReachesItsHeightAndZiplineIsFasterDownhill()
        {
            float v = GadgetMath.PadVelocity();
            Assert.GreaterOrEqual(v * v / (2f * 9.81f), GadgetMath.PAD_HEIGHT);
            Assert.Greater(GadgetMath.ZipSpeed(-10f, 20f), GadgetMath.ZipSpeed(0f, 20f));
            Assert.Greater(GadgetMath.ZipSpeed(0f, 20f), GadgetMath.ZipSpeed(10f, 20f));
            Assert.That(GadgetMath.ZipSpeed(-20f, 20f), Is.EqualTo(GadgetMath.ZIP_DOWN_SPEED).Within(0.01f));
            Assert.That(GadgetMath.ZipSpeed(20f, 20f), Is.EqualTo(GadgetMath.ZIP_UP_SPEED).Within(0.01f));
        }

        [Test]
        public void ModulesAllHaveNamesModelsPricesAndUnlockLevels()
        {
            for (int m = 1; m < GadgetMath.MODULES; m++)
            {
                Assert.IsNotEmpty(GadgetMath.ModuleName(m));
                Assert.AreNotEqual("module_cap", GadgetMath.ModuleModel(m));
                Assert.Greater(GadgetMath.ModulePrice(m), 0);
                Assert.That(GadgetMath.ModuleWorkshopLevel(m), Is.InRange(1, RunRules.FACILITY_MAX));
            }
            Assert.AreEqual("module_cap", GadgetMath.ModuleModel(BackpackMath.MOD_NONE));
        }

        [Test]
        public void GadgetAndModuleModelsExistInPropsJson()
        {
            string dir = System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../../Assets/BlockWorld/Models/Props/props.json");
            var json = System.IO.File.ReadAllText(dir);
            for (int k = BackpackMath.ITEM_MARKER; k < BackpackMath.ITEM_KINDS; k++) StringAssert.Contains("\"" + GadgetMath.ItemModel(k) + "\"", json);
            for (int m = 0; m < GadgetMath.MODULES; m++) StringAssert.Contains("\"" + GadgetMath.ModuleModel(m) + "\"", json);
            foreach (var n in new[] { "worn_backpack", "gadget_rack", "module_table", "ore_nugget", "marker_red", "marker_blue", "marker_green" })
                StringAssert.Contains("\"" + n + "\"", json);
        }
    }
}
