using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class QuotaTests
    {
        [Test]
        public void QuotaChangesEachDepartureAndGrowsWithRankAndTeam()
        {
            var seen = new System.Collections.Generic.HashSet<int>();
            for (int s = 0; s < 50; s++)
            {
                int q = RunRules.Quota(s * 7919 + 13, 2, 3);
                Assert.AreEqual(0, q % 10);
                seen.Add(q);
            }
            Assert.Greater(seen.Count, 5, "出動のたびに変わる");
            for (int s = 0; s < 30; s++)
            {
                for (int r = 1; r < RunRules.RANKS; r++) Assert.Less(RunRules.Quota(s, r, 2), RunRules.Quota(s, r + 1, 2));
                for (int n = 1; n < 6; n++) Assert.Less(RunRules.Quota(s, 3, n), RunRules.Quota(s, 3, n + 1));
                // 人数が増えると 1 人分は軽くなる
                Assert.Less(RunRules.Quota(s, 3, 6) / 6f, RunRules.Quota(s, 3, 1));
            }
            Assert.AreEqual(RunRules.Quota(42, 3, 4), RunRules.Quota(42, 3, 4));
        }

        [Test]
        public void CountBitsCountsRiders()
        {
            Assert.AreEqual(0, RunRules.CountBits(0));
            Assert.AreEqual(6, RunRules.CountBits(0b111111));
            Assert.AreEqual(2, RunRules.CountBits(0b100100));
        }

        [Test]
        public void TrainSeatsSix() { Assert.AreEqual(6, TrainMath.SEATS); }

        [Test]
        public void GreedRewardsAFullBagMost()
        {
            Assert.AreEqual(0f, RunRules.GreedRate(0, 20));
            Assert.Less(RunRules.GreedRate(10, 20), RunRules.GreedRate(20, 20));
            Assert.That(RunRules.GreedRate(20, 20), Is.EqualTo(0.3f).Within(1e-5));
            Assert.That(RunRules.GreedRate(30, 20), Is.EqualTo(0.3f).Within(1e-5));
        }
    }
}
