using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class EscapeTests
    {
        [Test]
        public void HeavierBagRidesLonger()
        {
            Assert.Less(EscapeMath.RideSeconds(0f), EscapeMath.RideSeconds(1f));
            Assert.That(EscapeMath.RideSeconds(2f), Is.EqualTo(EscapeMath.RideSeconds(1f)));
        }

        [Test]
        public void DelayBonusGrowsThenCaps()
        {
            Assert.That(EscapeMath.DelayBonus(0f), Is.EqualTo(0f));
            Assert.Less(EscapeMath.DelayBonus(60f), EscapeMath.DelayBonus(240f));
            Assert.That(EscapeMath.DelayBonus(10000f), Is.EqualTo(EscapeMath.DELAY_MAX).Within(1e-5));
        }

        [Test]
        public void CartNeverBreaksAtRankOne()
        {
            for (int s = 1; s < 500; s++) Assert.IsFalse(EscapeMath.CartBreaks(s, 1));
            int n = 0; for (int s = 1; s < 2000; s++) if (EscapeMath.CartBreaks(s, 3)) n++;
            Assert.That(n, Is.InRange(400, 900));   // ★3 でだいたい 35%
        }

        [Test]
        public void ElevatorLevelMakesBreakdownsRarer()
        {
            int lo = 0, hi = 0;
            for (int s = 1; s < 3000; s++) { if (EscapeMath.ElevatorBreaks(s, 1, 1)) lo++; if (EscapeMath.ElevatorBreaks(s, 1, 8)) hi++; }
            Assert.Greater(lo, hi);
        }
    }
}
