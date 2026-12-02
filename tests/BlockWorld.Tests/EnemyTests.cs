using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class EnemyTests
    {
        [Test]
        public void SpawnPlanHasOneNushiFirstAndEnemiesStandInAir()
        {
            int seenGrabber = 0, seenMimic = 0;
            for (int seed = 1; seed <= 12; seed++)
            {
                int rank = 1 + seed % 5;
                var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
                var props = new int[MineDeco.MAX_PROPS * MineDeco.PROP_STRIDE]; var count = new int[1]; var placed = new int[MineDeco.STRUCTURES];
                var centers = new int[MineDeco.CENTERS_LEN];
                MineGen.GenerateAll(b, seed, rank, props, count, placed, centers);
                var plan = new int[EnemyMath.SLOTS * 4];
                int n = EnemyMath.PlanSpawns(b, seed, rank, false, centers, plan);
                Assert.That(n, Is.InRange(2, EnemyMath.SLOTS));
                Assert.AreEqual(EnemyMath.NUSHI, plan[0]);
                int nushi = 0;
                for (int i = 0; i < n; i++)
                {
                    int t = plan[i * 4], x = plan[i * 4 + 1], y = plan[i * 4 + 2], z = plan[i * 4 + 3];
                    if (t == EnemyMath.NUSHI) nushi++;
                    Assert.IsTrue(MineGen.Inside(x, y, z));
                    Assert.AreEqual(MineGen.AIR, b[MineGen.Index(x, y, z)], EnemyMath.Name(t) + " が壁の中");
                }
                Assert.AreEqual(1, nushi);
                for (int i = 0; i < n; i++)
                {
                    if (plan[i * 4] != EnemyMath.GRABBER) continue;
                    int x = plan[i * 4 + 1], y = plan[i * 4 + 2], z = plan[i * 4 + 3];
                    seenGrabber++;
                    Assert.AreNotEqual(MineGen.AIR, b[MineGen.Index(x, y + 1, z)], "天井つかみは天井の真下");
                    Assert.AreEqual(MineGen.AIR, b[MineGen.Index(x, y - 3, z)], "天井つかみの下は 3 ブロック以上空いている");
                }
                for (int i = 0; i < n; i++) if (plan[i * 4] == EnemyMath.MIMIC) seenMimic++;
                Assert.LessOrEqual(n - 1, EnemyMath.MAX_NORMAL);
                // 同じ種なら同じ
                var plan2 = new int[EnemyMath.SLOTS * 4];
                Assert.AreEqual(n, EnemyMath.PlanSpawns(b, seed, rank, false, centers, plan2));
                Assert.AreEqual(plan, plan2);
                // ハンターは入口から離れている
                int dx = plan[1] - MineGen.ENTRY_X, dz = plan[3] - MineGen.ENTRY_Z;
                Assert.Greater(dx * dx + dz * dz + (MineGen.ENTRY_FLOOR_Y - plan[2]) * (MineGen.ENTRY_FLOOR_Y - plan[2]), 300);
            }
            Assert.Greater(seenGrabber, 0); Assert.Greater(seenMimic, 0);
        }

        [Test]
        public void NushiIsSlowerThanRunningButFasterThanWalking()
        {
            const float walk = 2f, run = 4f, fullBag = 0.8f;
            for (int rank = 1; rank <= 5; rank++)
            {
                float v = EnemyMath.NushiChaseSpeed(rank, false);
                Assert.Greater(v, walk);
                Assert.Less(v, run, "★" + rank + " で走っても離せない");
                Assert.Greater(EnemyMath.NushiChaseSpeed(rank, true), run * fullBag, "縛り「ハンターが速い」なら満杯のバックパックでは離せない");
            }
            Assert.Greater(EnemyMath.NushiForgetSeconds(3), EnemyMath.NushiForgetSeconds(1));
            Assert.Less(EnemyMath.NushiBreakSeconds(4), EnemyMath.NushiBreakSeconds(3));
            Assert.Greater(EnemyMath.NoiseRadius(EnemyMath.NOISE_DIG, 1), EnemyMath.NoiseRadius(EnemyMath.NOISE_RUN, 1));
            Assert.Greater(EnemyMath.NoiseRadius(EnemyMath.NOISE_RUN, 1), EnemyMath.NoiseRadius(EnemyMath.NOISE_WALK, 1));
            Assert.Greater(EnemyMath.NoiseRadius(EnemyMath.NOISE_DIG, 5), EnemyMath.NoiseRadius(EnemyMath.NOISE_DIG, 4));
            Assert.Less(EnemyMath.WarnRadius(true, 1), EnemyMath.WarnRadius(false, 1));
        }

        [Test]
        public void StepHeightClimbsOneBlockAndStopsAtWalls()
        {
            var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
            for (int i = 0; i < b.Length; i++) b[i] = MineGen.AIR;
            void Put(int x, int y, int z) { b[MineGen.Index(x, y, z)] = MineGen.STONE; }
            for (int x = 0; x < 10; x++) for (int z = 0; z < 10; z++) Put(x, 9, z);   // 床（上の面は y=10）
            Assert.AreEqual(10f, EnemyMath.StepHeight(b, 2.5f, 10f, 2.5f, 3.5f, 2.5f, 1));      // 平ら
            Put(3, 10, 2);
            Assert.AreEqual(11f, EnemyMath.StepHeight(b, 2.5f, 10f, 2.5f, 3.5f, 2.5f, 1));      // 1 段登る
            Put(3, 11, 2); Put(3, 12, 2);
            Assert.AreEqual(-999f, EnemyMath.StepHeight(b, 2.5f, 10f, 2.5f, 3.5f, 2.5f, 1));    // 壁
            Assert.AreEqual(9f, EnemyMath.StepHeight(b, 9.5f, 10f, 2.5f, 10.5f, 2.5f, 1));      // 床の外へ：下りる
        }

        [Test]
        public void EnemiesCanBeKilledExceptNushiAndDropFromTheirLayer()
        {
            for (int t = 0; t < EnemyMath.TYPES; t++)
            {
                if (t == EnemyMath.NUSHI) { Assert.Less(EnemyMath.Hp(t), 0); continue; }
                Assert.Greater(EnemyMath.Hp(t), 0);
                Assert.LessOrEqual(EnemyMath.MinLayer(t), EnemyMath.MaxLayer(t));
            }
            Assert.AreEqual(MineGen.TEAL, EnemyMath.Drop(EnemyMath.GUARDIAN, 10));
            Assert.AreEqual(0, EnemyMath.Drop(EnemyMath.LAMP, 0));
        }

        [Test]
        public void FightingIsNotWorthIt()
        {
            // 攻撃力が高い：普通の敵は 3 発で倒れる（番人は 2 発）
            for (int t = 1; t < EnemyMath.TYPES; t++)
            {
                if (t == EnemyMath.LAMP || t == EnemyMath.FIREFLY || t == EnemyMath.GRABBER) continue;   // 群れの虫・つかんで削る物は一撃が弱い
                Assert.GreaterOrEqual(EnemyMath.Damage(t) * 3f, SurvivalMath.MAX_HP, EnemyMath.Name(t));
            }
            Assert.GreaterOrEqual(EnemyMath.Damage(EnemyMath.GUARDIAN) * 2f, SurvivalMath.MAX_HP);
            // 硬い：最初の剣（木）で 4 回以上叩かないと倒れない
            for (int t = 1; t < EnemyMath.TYPES; t++) if (t != EnemyMath.LAMP && t != EnemyMath.FIREFLY) Assert.GreaterOrEqual(EnemyMath.Hp(t), WeaponMath.Damage(1) * 4, EnemyMath.Name(t));
            // 落とす物は、倒す手間に見合わない（平均の値打ちが 1 体 30 以下）
            for (int t = 1; t < EnemyMath.TYPES; t++)
            {
                if (t == EnemyMath.MIMIC) continue;   // ニセ鉱石は「鉱石のつもりで近づいた罠」：勝てば本物の金（ここだけは割に合う）
                int sum = 0;
                for (int r = 0; r < 100; r++) { int o = EnemyMath.Drop(t, r); if (o != 0) sum += MarketMath.BasePrice(o); }
                Assert.LessOrEqual(sum / 100f, 30f, EnemyMath.Name(t));
            }
        }
    }
}
