using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    /// <summary>
    /// 強化の道のりの試算（ざっくりしたプレイヤーの動き）。「時間はかかるが、毎回少しずつ進み、強化で遊びが変わる」になっているか。
    /// 1 回の潜り ≒ 12 分として、何回目にどこまで来るかを測る。
    /// </summary>
    public class ProgressionTests
    {
        class Player
        {
            public int money, tier, pack = 1, run;
            public int[] fac = { 1, 1, 1, 1, 1, 1 };
            public int[] art = new int[ArtifactMath.COUNT], frag = new int[ArtifactMath.COUNT];
            public Dictionary<int, int> ore = new Dictionary<int, int>();
            public int Rank => RunRules.MaxRankWithArtifacts(RunRules.BaseLevel(fac), art);
        }

        static int DeepestLayer(int tier)
        {
            int h = PickaxeMath.Hardness(tier);
            return h >= 4 ? 3 : h - 1;
        }

        static int[] LayerOres(int layer)
        {
            switch (layer)
            {
                case 0: return new int[] { MineGen.COAL, MineGen.COPPER };
                case 1: return new int[] { MineGen.IRON, MineGen.SILVER, MineGen.TEAL };
                case 2: return new int[] { MineGen.GOLD, MineGen.RED };
            }
            return new int[] { MineGen.DIAMOND, MineGen.RAINBOW };
        }


        static void OneRun(Player p, Random rnd)
        {
            p.run++;
            int rank = p.Rank, layer = DeepestLayer(p.tier);
            bool survived = rnd.NextDouble() < 0.88 - 0.05 * (rank - 1);
            var ev = new int[4]; int ne = RunRules.DrawEvents(p.run * 31 + 7, rank, ev);
            if (survived)
            {
                int cells = BackpackMath.GridW(p.pack) * BackpackMath.GridH(p.pack, false);
                int carried = (int)(cells * 0.75 * Math.Min(1.0, PickaxeMath.Speed(p.tier) / 2.0 + 0.4));
                int sum = 0;
                int need = NeededOre(p);
                for (int i = 0; i < carried; i++)
                {
                    int o;
                    if (need != 0 && PickaxeMath.CanMine(p.tier, need) && rnd.NextDouble() < 0.6) o = need;   // 足りない鉱石を狙って掘る
                    else
                    {
                        // ふだんは、取れる中で一番深い層を半分、残りを浅い層から
                        int l = rnd.NextDouble() < 0.5 ? layer : rnd.Next(0, layer + 1);
                        var os = LayerOres(l); o = os[rnd.Next(os.Length)];
                    }
                    p.ore[o] = p.ore.GetValueOrDefault(o) + 1;
                    sum += MarketMath.Price(o, p.run % 365);
                }
                p.money += RunRules.Payout(sum, rank);
            }
            for (int a = 0; a < ArtifactMath.COUNT; a++)
            {
                if (ArtifactMath.Layer(a) > layer) continue;
                int needEv = ArtifactMath.NeedsEvent(a);
                if (needEv >= 0 && !ev.Take(ne).Contains(needEv)) continue;
                int st = ArtifactMath.NeedsStructure(a);
                if (st >= 0 && rnd.NextDouble() >= HugeOdds(st, rank)) continue;     // その特大の生成物が出た回だけ（本物の出る確率）
                if (st >= 0 && survived && rnd.NextDouble() < LootMath.SPECIAL_CHANCE) p.art[a]++;   // 出た回は、そこの最初の宝箱で SPECIAL_CHANCE の確率（LootChest）
                else if (survived && rnd.NextDouble() < ArtifactMath.DropChance(a, rank)) p.art[a]++;
                p.frag[a] += ArtifactMath.FragmentsPerRun(a, layer, rank, survived);
                while (p.frag[a] >= ArtifactMath.FRAGMENTS_PER_ARTIFACT) { p.frag[a] -= ArtifactMath.FRAGMENTS_PER_ARTIFACT; p.art[a]++; }
            }
            Spend(p);
        }

        /// <summary>特大の生成物 st がその回の鉱山に出る確率（MineDeco と同じ：特大の確率 × レア度の重み）。</summary>
        static double HugeOdds(int st, int rank)
        {
            int total = 0;
            for (int s = 0; s < MineDeco.STRUCTURES; s++) if (MineDeco.SizeOf(s) == MineDeco.SIZE_HUGE) total += RunRules.RarityWeight(MineDeco.Rarity(s), rank);
            return MineDeco.HugeChance(rank) / 100.0 * RunRules.RarityWeight(MineDeco.Rarity(st), rank) / total;
        }

        /// <summary>次の強化（ツルハシ → バックパック → 施設）で足りない鉱石。</summary>
        static int NeededOre(Player p)
        {
            int t = p.tier + 1;
            if (t < PickaxeMath.TIERS && PickaxeMath.UpgradeOre(t) != 0 && p.ore.GetValueOrDefault(PickaxeMath.UpgradeOre(t)) < PickaxeMath.UpgradeOreCount(t)) return PickaxeMath.UpgradeOre(t);
            int b = p.pack + 1;
            if (b <= BackpackMath.LEVELS && p.ore.GetValueOrDefault(BackpackMath.UpgradeOre(b)) < BackpackMath.UpgradeOreCount(b)) return BackpackMath.UpgradeOre(b);
            int lv = p.fac.Min();
            if (lv < RunRules.FACILITY_MAX && p.ore.GetValueOrDefault(RunRules.FacilityOre(lv)) < RunRules.FacilityOreCount(lv) * 2) return RunRules.FacilityOre(lv);
            return 0;
        }

        static bool Pay(Player p, int money, int oreKind, int oreCount)
        {
            if (p.money < money) return false;
            if (oreKind != 0 && p.ore.GetValueOrDefault(oreKind) < oreCount) return false;
            p.money -= money; if (oreKind != 0) p.ore[oreKind] -= oreCount; return true;
        }

        static void Spend(Player p)
        {
            bool bought = true;
            while (bought)
            {
                bought = false;
                int t = p.tier + 1;
                if (t < PickaxeMath.TIERS && t <= PickaxeMath.MaxTierForShop(p.fac[0])
                    && ArtifactMath.Has(p.art, ArtifactMath.PickaxeReqA(t), ArtifactMath.PickaxeReqACount(t), ArtifactMath.PickaxeReqB(t), ArtifactMath.PickaxeReqBCount(t))
                    && (PickaxeMath.UpgradeRainbow(t) == 0 || p.ore.GetValueOrDefault(MineGen.RAINBOW) >= 1)
                    && Pay(p, PickaxeMath.UpgradeMoney(t), PickaxeMath.UpgradeOre(t), PickaxeMath.UpgradeOreCount(t)))
                { p.tier = t; bought = true; continue; }
                int b = p.pack + 1;
                if (b <= BackpackMath.LEVELS && (ArtifactMath.BackpackReq(b) == ArtifactMath.NONE || p.art[ArtifactMath.BackpackReq(b)] > 0)
                    && Pay(p, BackpackMath.UpgradeMoney(b), BackpackMath.UpgradeOre(b), BackpackMath.UpgradeOreCount(b)))
                { p.pack = b; bought = true; continue; }
                // 施設：いちばん低いものを上げる（道具屋を優先）
                int fi = p.fac[0] <= p.fac.Min() ? 0 : Array.IndexOf(p.fac, p.fac.Min());
                // 施設はお金に余裕があるとき（強化代の 2 倍）だけ。道具とバックパックを先に
                if (p.fac[fi] < RunRules.FACILITY_MAX && p.money >= 2 * RunRules.FacilityMoney(p.fac[fi]) && Pay(p, RunRules.FacilityMoney(p.fac[fi]), RunRules.FacilityOre(p.fac[fi]), RunRules.FacilityOreCount(p.fac[fi]))) { p.fac[fi]++; bought = true; }
            }
        }

        [Test]
        public void ProgressIsLongButAlwaysMovesAndRanksAreHard()
        {
            var firsts = new Dictionary<string, List<int>>();
            void Mark(string k, int run) { if (!firsts.ContainsKey(k)) firsts[k] = new List<int>(); firsts[k].Add(run); }
            for (int trial = 0; trial < 40; trial++)
            {
                var p = new Player(); var rnd = new Random(1000 + trial);
                var seen = new HashSet<string>();
                for (int i = 0; i < 1500 && !(p.tier == 11 && p.Rank == 5); i++)
                {
                    OneRun(p, rnd);
                    void M(string k, bool c) { if (c && seen.Add(k)) Mark(k, p.run); }
                    M("鉄のツルハシ", p.tier >= 2); M("ダイヤのツルハシ", p.tier >= 4); M("強化ツルハシ", p.tier >= 5);
                    M("最初のドリル", p.tier >= 9); M("ダイヤのドリル", p.tier >= 11);
                    M("★2", p.Rank >= 2); M("★3", p.Rank >= 3); M("★4", p.Rank >= 4); M("★5", p.Rank >= 5);
                    M("バックパック 4", p.pack >= 4); M("バックパック 6", p.pack >= 6);
                }
            }
            foreach (var kv in firsts.OrderBy(k => k.Value.Average()))
                TestContext.WriteLine($"{kv.Key,-12} 中央 {Median(kv.Value),5} 回目（約 {Median(kv.Value) * 12 / 60.0,5:F1} 時間）  届いた {kv.Value.Count}/40");
            int M2(string k) => firsts.ContainsKey(k) && firsts[k].Count >= 30 ? Median(firsts[k]) : int.MaxValue;
            // 序盤はすぐ強くなる（最初の 1 時間で鉄のツルハシ）
            Assert.That(M2("鉄のツルハシ"), Is.LessThanOrEqualTo(8));
            // 強化ツルハシ（遺物が要る最初の段階）は数時間
            Assert.That(M2("強化ツルハシ"), Is.InRange(15, 80));
            // ランク上げは難しい：★3 は 10 時間前後、★5 は数十時間
            Assert.That(M2("★3"), Is.InRange(30, 160));
            Assert.That(M2("★5"), Is.InRange(150, 900));
            // 最後のダイヤのドリルは長いが、ほとんどの人が届く
            Assert.That(M2("ダイヤのドリル"), Is.InRange(150, 1200));
            // ★ の順に進む
            Assert.Less(M2("★2"), M2("★3")); Assert.Less(M2("★3"), M2("★4")); Assert.Less(M2("★4"), M2("★5"));
        }

        static int Median(List<int> v) { var s = v.OrderBy(x => x).ToList(); return s[s.Count / 2]; }

        [Test]
        public void EveryPickaxeStepIsAFeelableChange()
        {
            // 速さが 15% 以上上がるか、掘れる硬さが増えるか、新しい掘り方（強化：1×2、ドリル：押し当てて掘り続ける）
            for (int t = 1; t < PickaxeMath.TIERS; t++)
            {
                bool faster = PickaxeMath.Speed(t) >= PickaxeMath.Speed(t - 1) * 1.15f;
                bool harder = PickaxeMath.Hardness(t) > PickaxeMath.Hardness(t - 1);
                bool newVerb = PickaxeMath.IsReinforced(t) != PickaxeMath.IsReinforced(t - 1) || PickaxeMath.IsDrill(t) != PickaxeMath.IsDrill(t - 1) || PickaxeMath.IsLaser(t);
                Assert.IsTrue(faster || harder || newVerb, "tier " + t);
            }
        }

        [Test]
        public void FragmentsGuaranteeProgressEvenWithBadLuck()
        {
            // 丸ごと出なくても、その層で生還し続ければ必ず組み直せる回数
            for (int a = 0; a < ArtifactMath.COUNT; a++)
            {
                int perRun = ArtifactMath.FragmentsPerRun(a, 3, 1, true);
                Assert.Greater(perRun, 0, ArtifactMath.Name(a));
                int runs = (ArtifactMath.FRAGMENTS_PER_ARTIFACT + perRun - 1) / perRun;
                Assert.LessOrEqual(runs, 10, ArtifactMath.Name(a));
                Assert.AreEqual(0, ArtifactMath.FragmentsPerRun(a, 3, 1, false));   // 死んだ回は 0
            }
        }
    }
}
