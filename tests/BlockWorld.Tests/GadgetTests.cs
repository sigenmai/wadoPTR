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
            for (int k = BackpackMath.ITEM_MARKER; k < BackpackMath.TOOL_KINDS; k++)
            {
                Assert.Contains(k, items, "棚に無い：" + k);
                Assert.IsNotEmpty(GadgetMath.ItemName(k)); Assert.IsNotEmpty(GadgetMath.ItemModel(k));
                Assert.Greater(GadgetMath.Price(k), 0);
            }
            // 最初から買える物と、部品で解放する物の両方がある
            Assert.IsTrue(items.Any(GadgetMath.FreeFromStart));
            Assert.IsTrue(items.Any(k => !GadgetMath.FreeFromStart(k)));
            Assert.IsFalse(items.Any(BackpackMath.IsPart), "部品は棚に並べない");
        }

        [Test]
        public void EveryLockedToolCanBeUnlockedWithPartsFoundNearMineProps()
        {
            var found = new System.Collections.Generic.HashSet<int>();
            for (int m = 0; m < MineDeco.MODELS; m++)
                for (int i = 0; i < 10; i++) { int p = GadgetMath.PartNear(m, i / 10f); if (p >= 0) { found.Add(p); Assert.Greater(GadgetMath.PartChance(m), 0f); } }
            for (int k = BackpackMath.ITEM_MARKER; k < BackpackMath.TOOL_KINDS; k++)
            {
                if (GadgetMath.FreeFromStart(k) || GadgetMath.NeedsDrill(k)) continue;
                for (int p = BackpackMath.ITEM_PART_WOOD; p <= BackpackMath.ITEM_PART_RELIC; p++)
                    if (GadgetMath.PartNeed(k, p) > 0) Assert.IsTrue(found.Contains(p), GadgetMath.ItemName(p) + " がどこにも落ちていない");
                StringAssert.Contains("×", GadgetMath.NeedText(k, null));
            }
            for (int p = BackpackMath.ITEM_PART_WOOD; p <= BackpackMath.ITEM_PART_RELIC; p++)
            {
                Assert.IsTrue(BackpackMath.IsPart(p)); Assert.IsNotEmpty(GadgetMath.ItemName(p)); Assert.IsNotEmpty(GadgetMath.ItemModel(p));
                Assert.AreEqual(1, BackpackMath.ItemW(p)); Assert.AreEqual(1, BackpackMath.ItemH(p)); Assert.AreEqual(3, BackpackMath.StackMax(p, 0, false));
            }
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
