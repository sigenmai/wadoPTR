using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class SurvivalLootTests
    {
        [Test]
        public void LavaHurtsMagmaHurtsLessWaterSlows()
        {
            Assert.That(SurvivalMath.FloorDps(MineGen.LAVA, MineGen.AIR), Is.GreaterThan(SurvivalMath.FloorDps(MineGen.MAGMA, MineGen.AIR)));
            Assert.That(SurvivalMath.FloorDps(MineGen.MAGMA, MineGen.AIR), Is.GreaterThan(0f));
            Assert.That(SurvivalMath.FloorDps(MineGen.STONE, MineGen.AIR), Is.EqualTo(0f));
            Assert.That(SurvivalMath.SpeedMul(MineGen.WATER, MineGen.AIR), Is.LessThan(1f));
            Assert.That(SurvivalMath.SpeedMul(MineGen.STONE, MineGen.AIR), Is.EqualTo(1f));
            // 溶岩に 3 秒立っていると倒れる（逃げる時間はある：1 秒では倒れない）
            Assert.That(SurvivalMath.MAX_HP - SurvivalMath.LAVA_DPS * 3f, Is.LessThanOrEqualTo(0f));
            Assert.That(SurvivalMath.MAX_HP - SurvivalMath.LAVA_DPS * 1f, Is.GreaterThan(0f));
        }

        [Test]
        public void RegenWaitsThenHeals()
        {
            Assert.That(SurvivalMath.Regen(50f, 1f, 1f), Is.EqualTo(50f));
            Assert.That(SurvivalMath.Regen(50f, 10f, 1f), Is.GreaterThan(50f));
            Assert.That(SurvivalMath.Regen(99.9f, 10f, 1f), Is.EqualTo(SurvivalMath.MAX_HP));
            Assert.That(SurvivalMath.Regen(0f, 10f, 1f), Is.EqualTo(0f));
        }

        [Test]
        public void LootIsDeterministicDeeperIsRicherAndArtifactsAreRare()
        {
            var a = new int[4]; var b = new int[4];
            LootMath.Roll(5, 10, 100, 12, 1, a); LootMath.Roll(5, 10, 100, 12, 1, b);
            Assert.That(a, Is.EqualTo(b));
            long shallow = 0, deep = 0; int arts = 0, n = 2000;
            for (int i = 0; i < n; i++)
            {
                LootMath.Roll(i, 20, MineGen.SY - 10, 20, 1, a); shallow += a[0];
                Assert.That(a[2], Is.GreaterThanOrEqualTo(1));
                Assert.That(a[1], Is.InRange((int)MineGen.COAL, (int)MineGen.RAINBOW));
                LootMath.Roll(i, 20, 10, 20, 1, a); deep += a[0];
                if (a[3] != ArtifactMath.NONE) { arts++; Assert.That(ArtifactMath.Layer(a[3]), Is.EqualTo(3)); }
            }
            Assert.That(deep, Is.GreaterThan(shallow * 2));
            Assert.That(arts, Is.GreaterThan(0).And.LessThan(n / 20));
        }
    }
}
