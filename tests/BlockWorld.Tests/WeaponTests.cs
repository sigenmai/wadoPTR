using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class WeaponTests
    {
        [Test]
        public void SwordsGetStrongerAndCostMore()
        {
            Assert.AreEqual(WeaponMath.PICKAXE_DAMAGE, WeaponMath.Damage(0));
            for (int t = 1; t < WeaponMath.TIERS; t++)
            {
                Assert.Greater(WeaponMath.Damage(t), WeaponMath.Damage(t - 1), WeaponMath.Name(t));
                Assert.Greater(WeaponMath.UpgradeMoney(t), t > 1 ? WeaponMath.UpgradeMoney(t - 1) : 0);
                Assert.IsNotEmpty(WeaponMath.Name(t));
            }
        }

        [Test]
        public void EveryNormalEnemyCanBeKilledAndBetterSwordsKillFaster()
        {
            for (int e = 0; e < EnemyMath.TYPES; e++)
            {
                if (e == EnemyMath.NUSHI) { Assert.Less(EnemyMath.Hp(e), 0, "ハンターは倒せない"); continue; }
                int hp = EnemyMath.Hp(e);
                int hitsPick = (hp + WeaponMath.PICKAXE_DAMAGE - 1) / WeaponMath.PICKAXE_DAMAGE;
                int hitsIron = (hp + WeaponMath.Damage(3) - 1) / WeaponMath.Damage(3);
                Assert.Greater(hitsPick, 0); Assert.LessOrEqual(hitsIron, hitsPick, EnemyMath.Name(e));
            }
            // 結晶の番人は剣が要る（ツルハシだと 20 回以上）
            Assert.GreaterOrEqual(EnemyMath.Hp(EnemyMath.GUARDIAN) / WeaponMath.PICKAXE_DAMAGE, 20);
        }

        [Test]
        public void OnlyGoodSwordsStaggerTheHunter()
        {
            Assert.AreEqual(0f, WeaponMath.HunterStagger(3));
            Assert.Greater(WeaponMath.HunterStagger(4), 0f);
            Assert.Greater(WeaponMath.HunterStagger(6), WeaponMath.HunterStagger(4));
        }

        [Test]
        public void UpgradeOresExistAndShopUnlocksSwords()
        {
            for (int t = 2; t < WeaponMath.TIERS; t++) Assert.IsTrue(MineGen.IsOreBlock(WeaponMath.UpgradeOre(t)));
            Assert.AreEqual(2, WeaponMath.MaxTierForShop(1));
            Assert.AreEqual(WeaponMath.TIERS - 1, WeaponMath.MaxTierForShop(RunRules.FACILITY_MAX));
        }
    }
}
