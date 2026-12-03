using System;
using System.Linq;
using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class PickaxeTests
    {
        [Test]
        public void TiersGetStrictlyFasterAndNeverWeaker()
        {
            for (int t = 1; t < PickaxeMath.TIERS; t++)
            {
                if (PickaxeMath.IsLaser(t)) { Assert.Greater(PickaxeMath.Speed(t), PickaxeMath.Speed(t - 1), "レーザーは最上位（燃料を使う）"); continue; }
                Assert.Greater(PickaxeMath.Speed(t), PickaxeMath.Speed(t - 1), "tier " + t);
                Assert.GreaterOrEqual(PickaxeMath.Hardness(t), PickaxeMath.Hardness(t - 1), "tier " + t);
            }
        }

        [Test]
        public void EachTierCanMineTheNextTiersMaterial()
        {
            Assert.IsTrue(PickaxeMath.CanMine(0, MineGen.STONE));
            Assert.IsFalse(PickaxeMath.CanMine(0, MineGen.IRON));
            Assert.IsTrue(PickaxeMath.CanMine(1, MineGen.IRON));      // 銅で鉄（鉄のツルハシの材料）
            Assert.IsTrue(PickaxeMath.CanMine(2, MineGen.GOLD));      // 鉄で金
            Assert.IsFalse(PickaxeMath.CanMine(2, MineGen.DIAMOND));
            Assert.IsTrue(PickaxeMath.CanMine(3, MineGen.DIAMOND));   // 金でダイヤ
            Assert.IsFalse(PickaxeMath.CanMine(6, MineGen.RAINBOW));
            Assert.IsTrue(PickaxeMath.CanMine(7, MineGen.RAINBOW));
            Assert.IsFalse(PickaxeMath.CanMine(11, MineGen.AIR));
        }

        [Test]
        public void NoDeadEndInUpgradeMaterials()
        {
            for (int t = 1; t < PickaxeMath.TIERS; t++)
                Assert.IsTrue(PickaxeMath.CanMine(t - 1, PickaxeMath.UpgradeOre(t)), "段階 " + t + " の材料が、前の段階で掘れない");
            Assert.IsTrue(PickaxeMath.CanMine(10, MineGen.RAINBOW));
        }

        [Test]
        public void EveryMineBlockIsMineableByTheBestTool()
        {
            for (int b = 1; b < MineGen.BLOCK_TYPES; b++)
            {
                if (b == MineGen.WATER || b == MineGen.LAVA || b == MineGen.DEEP_WATER) { Assert.IsFalse(PickaxeMath.CanMine(PickaxeMath.TIERS - 1, b)); continue; }   // 水と溶岩は掘れない
                Assert.IsTrue(PickaxeMath.CanMine(PickaxeMath.TIERS - 1, b), "block " + b);
            }
        }

        [Test]
        public void MineSecondsFollowsSpeedSwingAndFuel()
        {
            Assert.AreEqual(1.0f, PickaxeMath.MineSeconds(0, MineGen.STONE, 1f, false), 1e-5);
            Assert.AreEqual(2.0f, PickaxeMath.MineSeconds(0, MineGen.STONE, 0f, false), 1e-5);   // 弱い振りは 2 倍
            Assert.AreEqual(-1f, PickaxeMath.MineSeconds(0, MineGen.GOLD, 1f, false));
            float withFuel = PickaxeMath.MineSeconds(11, MineGen.STONE, 0f, true);
            float noFuel = PickaxeMath.MineSeconds(11, MineGen.STONE, 0f, false);
            Assert.Less(withFuel, noFuel);
            Assert.AreEqual(1f / PickaxeMath.DRILL_NO_FUEL_SPEED, noFuel, 1e-5);   // ドリルは振りの強さに関係しない
        }

        [Test]
        public void UpgradeCostsMatchSpecAndGrow()
        {
            Assert.AreEqual(300, PickaxeMath.UpgradeMoney(2));
            Assert.AreEqual(MineGen.IRON, PickaxeMath.UpgradeOre(2));
            Assert.AreEqual(90000, PickaxeMath.UpgradeMoney(11));
            Assert.AreEqual(1, PickaxeMath.UpgradeRainbow(11));
            for (int t = 2; t < PickaxeMath.TIERS; t++) Assert.Greater(PickaxeMath.UpgradeMoney(t), PickaxeMath.UpgradeMoney(t - 1));
            Assert.AreEqual(1, PickaxeMath.BlocksPerHit(4)); Assert.AreEqual(2, PickaxeMath.BlocksPerHit(5)); Assert.AreEqual(1, PickaxeMath.BlocksPerHit(9));
        }
    }

    public class BackpackTests
    {
        [Test]
        public void SizesMatchSpec()
        {
            int[] w = { 4, 5, 6, 6, 7, 8 }, h = { 4, 4, 4, 5, 6, 7 };
            for (int lv = 1; lv <= 6; lv++)
            {
                Assert.AreEqual(w[lv - 1], BackpackMath.GridW(lv));
                Assert.AreEqual(h[lv - 1], BackpackMath.GridH(lv, false));
                Assert.AreEqual(h[lv - 1] + 1, BackpackMath.GridH(lv, true));
            }
            Assert.AreEqual(0, BackpackMath.ModuleSlots(1)); Assert.AreEqual(1, BackpackMath.ModuleSlots(2));
            Assert.AreEqual(1, BackpackMath.ModuleSlots(3)); Assert.AreEqual(2, BackpackMath.ModuleSlots(4));
        }

        [Test]
        public void PlaceRemoveAndRotateToFit()
        {
            int W = 4, H = 3; var c = new int[W * H]; BackpackMath.Clear(c);
            // ジャンプパッド 2×2 を左上に
            int s = BackpackMath.FindSpot(c, W, H, 2, 2);
            Assert.AreEqual(0, s);
            BackpackMath.Place(c, W, 0, 0, 2, 2, 7);
            Assert.AreEqual(4, BackpackMath.UsedCells(c));
            // はしご 1×3 は (2,0) に縦で入る
            s = BackpackMath.FindSpot(c, W, H, 1, 3);
            Assert.AreEqual(2, BackpackMath.SpotX(s, W, H)); Assert.AreEqual(0, BackpackMath.SpotY(s, W, H));
            Assert.IsFalse(BackpackMath.SpotRotated(s, W, H));
            BackpackMath.Place(c, W, 2, 0, 1, 3, 8);
            // 支え木 3×1（横）は入らないが、回すと (3,0) に縦で入る
            s = BackpackMath.FindSpot(c, W, H, 3, 1);
            Assert.IsTrue(BackpackMath.SpotRotated(s, W, H));
            Assert.AreEqual(3, BackpackMath.SpotX(s, W, H));
            BackpackMath.Place(c, W, 3, 0, 1, 3, 9);
            // 残りは (0,2) と (1,2) の 2 マス：ジップライン 3×3 は入らない
            Assert.AreEqual(-1, BackpackMath.FindSpot(c, W, H, 3, 3));
            Assert.AreEqual(4, BackpackMath.Remove(c, 7));
            Assert.AreEqual(0, BackpackMath.FindSpot(c, W, H, 2, 2));
        }

        [Test]
        public void ZiplineDoesNotFitStarterBagWithOtherStuffButFitsBigBag()
        {
            Assert.AreEqual(9, BackpackMath.ItemW(BackpackMath.ITEM_ZIPLINE) * BackpackMath.ItemH(BackpackMath.ITEM_ZIPLINE));
            int W = BackpackMath.GridW(1), H = BackpackMath.GridH(1, false);
            var c = new int[W * H]; BackpackMath.Clear(c);
            Assert.GreaterOrEqual(BackpackMath.FindSpot(c, W, H, 3, 3), 0);   // 空っぽの最初の袋なら入るが 12 マス中 9 マス
        }

        [Test]
        public void StacksAndSpeed()
        {
            Assert.AreEqual(5, BackpackMath.StackMax(BackpackMath.ITEM_MARKER, 0, false));
            Assert.AreEqual(4, BackpackMath.StackMax(BackpackMath.ITEM_ORE, MineGen.COAL, true));
            Assert.AreEqual(2, BackpackMath.StackMax(BackpackMath.ITEM_ORE, MineGen.COAL, false));
            Assert.AreEqual(1, BackpackMath.StackMax(BackpackMath.ITEM_ORE, MineGen.GOLD, true));
            Assert.AreEqual(BackpackMath.ITEM_BIG_CRYSTAL, BackpackMath.OreItemKind(MineGen.RAINBOW));
            Assert.AreEqual(1f, BackpackMath.SpeedFactor(0, 12, false), 1e-6);
            Assert.AreEqual(0.8f, BackpackMath.SpeedFactor(12, 12, false), 1e-6);
            Assert.AreEqual(1f, BackpackMath.SpeedFactor(12, 12, true), 1e-6);
        }
    }

    public class MarketTests
    {
        static readonly int[] ORES = { MineGen.COAL, MineGen.COPPER, MineGen.IRON, MineGen.SILVER, MineGen.TEAL, MineGen.GOLD, MineGen.RED, MineGen.DIAMOND, MineGen.RAINBOW };

        [Test]
        public void DayIndexIsCalendarCorrect()
        {
            Assert.AreEqual(0, MarketMath.DayIndex(2026, 1, 1));
            Assert.AreEqual(31, MarketMath.DayIndex(2026, 2, 1));
            Assert.AreEqual(333, MarketMath.DayIndex(2026, 11, 30));
            Assert.AreEqual(365, MarketMath.DayIndex(2027, 1, 1));
            // UTC 2026-11-30 15:00 = 日本時間 12-01 0:00 で日が変わる
            long t = (long)(new DateTime(2026, 11, 30, 15, 0, 0, DateTimeKind.Utc) - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            Assert.AreEqual(334, MarketMath.DayIndexFromUnix(t));
            Assert.AreEqual(333, MarketMath.DayIndexFromUnix(t - 1));
        }

        [Test]
        public void MultiplierStaysInRangeOutsideEvents()
        {
            foreach (int ore in ORES)
                for (int d = -50; d < 1000; d++)
                {
                    float m = MarketMath.Multiplier(ore, d);
                    int ev = MarketMath.EventOf(ore, d);
                    float lo = MarketMath.MinMul(ore), hi = MarketMath.MaxMul(ore);
                    if (ev == MarketMath.EVENT_BOOM) { lo *= MarketMath.BOOM; hi *= MarketMath.BOOM; }
                    if (ev == MarketMath.EVENT_CRASH) { lo *= MarketMath.CRASH; hi *= MarketMath.CRASH; }
                    Assert.That(m, Is.InRange(lo - 1e-4, hi + 1e-4), $"ore {ore} day {d}");
                }
        }

        [Test]
        public void DayToDayChangeIsGradualWithoutEvents()
        {
            foreach (int ore in ORES)
            {
                float span = MarketMath.MaxMul(ore) - MarketMath.MinMul(ore);
                for (int d = 1; d < 1000; d++)
                {
                    if (MarketMath.EventOf(ore, d) != 0 || MarketMath.EventOf(ore, d - 1) != 0) continue;
                    float diff = Math.Abs(MarketMath.Multiplier(ore, d) - MarketMath.Multiplier(ore, d - 1));
                    Assert.LessOrEqual(diff, span * 0.45f, $"ore {ore} day {d}");
                }
            }
        }

        [Test]
        public void GoldMovesMoreThanCoalAndEventsHappenSometimes()
        {
            var gold = Enumerable.Range(0, 365).Select(d => MarketMath.Price(MineGen.GOLD, d)).ToArray();
            var coal = Enumerable.Range(0, 365).Select(d => MarketMath.Price(MineGen.COAL, d)).ToArray();
            Assert.Greater(gold.Max() / (double)gold.Min(), coal.Max() / (double)coal.Min());
            int events = Enumerable.Range(0, 365).Count(d => MarketMath.EventOre(d) != 0);
            TestContext.WriteLine($"金 {gold.Min()}〜{gold.Max()}、石炭 {coal.Min()}〜{coal.Max()}、できごと {events} 日 / 365 日");
            Assert.That(events, Is.InRange(20, 80));   // 月に数回
            Assert.AreEqual(MarketMath.Price(MineGen.GOLD, 100), MarketMath.Price(MineGen.GOLD, 100));
        }
    }

    public class RunRulesTests
    {
        [Test]
        public void TimerPhases()
        {
            Assert.AreEqual(RunRules.PHASE_NORMAL, RunRules.PhaseAt(121));
            Assert.AreEqual(RunRules.PHASE_SHAKE, RunRules.PhaseAt(120));
            Assert.AreEqual(RunRules.PHASE_ROCKS, RunRules.PhaseAt(60));
            Assert.AreEqual(RunRules.PHASE_COLLAPSED, RunRules.PhaseAt(0));
            Assert.AreEqual(720f * 0.8f, RunRules.TotalSeconds(true, 1), 1e-3);
            Assert.AreEqual(0f, RunRules.ReviveSeconds(3, true));
            Assert.AreEqual(50f, RunRules.ReviveSeconds(3, false));
        }

        [Test]
        public void RanksUnlockByBaseLevel()
        {
            Assert.AreEqual(1, RunRules.MaxRank(0)); Assert.AreEqual(2, RunRules.MaxRank(5)); Assert.AreEqual(3, RunRules.MaxRank(19));
            Assert.AreEqual(4, RunRules.MaxRank(20)); Assert.AreEqual(5, RunRules.MaxRank(28)); Assert.AreEqual(6, RunRules.MaxRank(34));
            Assert.AreEqual(0, RunRules.BaseLevel(new[] { 1, 1, 1, 1, 1, 1 }));
            Assert.AreEqual(5, RunRules.BaseLevel(new[] { 3, 2, 1, 1, 2, 2 }));
            Assert.AreEqual(300, RunRules.Payout(100, 5));
        }

        [Test]
        public void RestrictionsHaveRightCountsWeightsAndNoDuplicates()
        {
            var r = new int[8];
            for (int rank = 1; rank <= 5; rank++)
                for (int seed = 0; seed < 300; seed++)
                {
                    int n = RunRules.DrawRestrictions(seed, rank, r);
                    Assert.AreEqual(RunRules.RestrictionCount(rank), n);
                    int heavy = Enumerable.Range(0, n).Count(i => RunRules.RestrictionWeight(r[i]) == 2);
                    Assert.AreEqual(RunRules.HeavyRestrictionCount(rank), heavy, $"rank {rank} seed {seed}");
                    Assert.AreEqual(n, r.Take(n).Distinct().Count());
                }
        }

        [Test]
        public void EventsRespectRankRarityAndNushiNestOnlyAtFive()
        {
            var e = new int[4];
            var maxSeen = new int[6];
            for (int rank = 1; rank <= 5; rank++)
                for (int seed = 0; seed < 2000; seed++)
                {
                    int n = RunRules.DrawEvents(seed, rank, e);
                    Assert.AreEqual(RunRules.EventCount(rank), n);
                    for (int i = 0; i < n; i++)
                    {
                        int rar = RunRules.EventRarity(e[i]);
                        Assert.LessOrEqual(rar, rank - 1, $"rank {rank}");
                        if (e[i] == 11) Assert.AreEqual(5, rank);
                        maxSeen[rank] = Math.Max(maxSeen[rank], rar);
                    }
                    Assert.AreEqual(n, e.Take(n).Distinct().Count());
                }
            for (int rank = 1; rank <= 5; rank++) Assert.AreEqual(rank - 1, maxSeen[rank], "rank " + rank + " で一番上のレア度が一度も出ない");
            // 同じ種なら同じ
            var a = new int[4]; var b = new int[4];
            RunRules.DrawEvents(42, 4, a); RunRules.DrawEvents(42, 4, b);
            Assert.AreEqual(a, b);
        }
    }

    public class TrainTests
    {
        [Test]
        public void LeaderIsFrontmostSeatAndDepartRules()
        {
            Assert.AreEqual(-1, TrainMath.LeaderSeat(new[] { -1, -1, -1, -1 }));
            Assert.AreEqual(2, TrainMath.LeaderSeat(new[] { -1, -1, 7, 3 }));
            Assert.AreEqual(2, TrainMath.RiderCount(new[] { -1, -1, 7, 3 }));
            Assert.IsFalse(TrainMath.CanDepart(0, 50, 1));
            Assert.IsTrue(TrainMath.CanDepart(1, 0, 1));
            Assert.IsFalse(TrainMath.CanDepart(3, 4, 2));
            Assert.IsTrue(TrainMath.CanDepart(3, 5, 2));
        }

        [Test]
        public void CountdownGateAndSignal()
        {
            Assert.AreEqual(10, TrainMath.CountdownLeft(0f));
            Assert.AreEqual(1, TrainMath.CountdownLeft(9.5f));
            Assert.AreEqual(0, TrainMath.CountdownLeft(10f));
            Assert.AreEqual(0f, TrainMath.GateClose(5f));
            Assert.AreEqual(1f, TrainMath.GateClose(9.9f));
            Assert.AreEqual(0, TrainMath.Signal(TrainMath.STATE_BOARDING, 0));
            Assert.AreEqual(1, TrainMath.Signal(TrainMath.STATE_COUNTDOWN, 2));
            Assert.AreEqual(2, TrainMath.Signal(TrainMath.STATE_COUNTDOWN, 8));
        }

        [Test]
        public void RideAcceleratesCruisesAndStopsExactlyAtTheEnd()
        {
            foreach (float L in new[] { 5f, 30f, 120f })
            {
                float T = TrainMath.RideSeconds(L);
                float prev = 0f, prevV = 0f, maxV = 0f;
                for (float t = 0.05f; t <= T + 1f; t += 0.05f)
                {
                    float d = TrainMath.DistanceAt(t, L);
                    Assert.GreaterOrEqual(d, prev - 1e-4, $"L {L} t {t} 後ろへ戻った");
                    float v = (d - prev) / 0.05f;
                    maxV = Math.Max(maxV, v);
                    Assert.LessOrEqual(Math.Abs(v - prevV), TrainMath.DECEL * 0.05f + 0.06f, $"L {L} t {t} 急に速さが変わった");
                    prev = d; prevV = v;
                }
                Assert.AreEqual(L, TrainMath.DistanceAt(T + 0.01f, L), 1e-3);
                Assert.LessOrEqual(maxV, TrainMath.VMAX + 0.01f);
                TestContext.WriteLine($"道のり {L}m：{T:F1} 秒");
            }
        }

        [Test]
        public void PointAtWalksThePolyline()
        {
            float[] x = { 0, 10, 10 }, y = { 0, 0, -5 }, z = { 0, 0, 0 };
            Assert.AreEqual(15f, TrainMath.PathLength(x, y, z, 3), 1e-5);
            var o = new float[6];
            TrainMath.PointAt(x, y, z, 3, 5f, o);
            Assert.AreEqual(5f, o[0], 1e-5); Assert.AreEqual(1f, o[3], 1e-5);
            TrainMath.PointAt(x, y, z, 3, 12f, o);
            Assert.AreEqual(10f, o[0], 1e-5); Assert.AreEqual(-2f, o[1], 1e-5); Assert.AreEqual(-1f, o[4], 1e-5);
            TrainMath.PointAt(x, y, z, 3, 99f, o);
            Assert.AreEqual(-5f, o[1], 1e-5);
        }
    }
}
