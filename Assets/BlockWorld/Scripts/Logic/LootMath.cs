namespace BlockWorld
{
    /// <summary>
    /// 宝箱の中身。鉱山の種と宝箱の場所で決まる（全員同じ箱なら同じ中身。開けるのは一人ずつ）。Static only (UdonSharp-safe)。
    ///   out4[0] お金（深いほど・ランクが高いほど多い）
    ///   out4[1] 鉱石の種類（その層の珍しい方に寄せる）、out4[2] 個数
    ///   out4[3] アーティファクト（その層のもの。普通の確率の 3 倍。出なければ ArtifactMath.NONE）
    /// </summary>
    public class LootMath : UdonSharp.UdonSharpBehaviour
    {
        public const float CHEST_ARTIFACT_MUL = 3f;
        /// <summary>古代寺院・地下帝国の都で、最初に開けた宝箱からその場所の遺物（王冠・印章）が出る確率。</summary>
        public const float SPECIAL_CHANCE = 0.35f;

        /// <summary>生成物 st の宝箱だけから出る遺物（無ければ NONE）。</summary>
        public static int SpecialArtifact(int st)
        {
            for (int a = 0; a < ArtifactMath.COUNT; a++) if (ArtifactMath.NeedsStructure(a) == st) return a;
            if (st == MineDeco.ST_NUSHI_DEN) return ArtifactMath.NUSHI_TEAR;
            return ArtifactMath.NONE;
        }

        /// <summary>お金の倍率：特大の生成物の宝箱は 2 倍、大は 1.5 倍。</summary>
        public static float StructureMoneyMul(int st)
        {
            if (st < 0) return 1f;
            int z = MineDeco.SizeOf(st);
            return z == MineDeco.SIZE_HUGE ? 2f : z == MineDeco.SIZE_LARGE ? 1.5f : 1f;
        }

        public static int Hash(int seed, int x, int y, int z)
        {
            int h = seed ^ (x * 73856093) ^ (y * 19349663) ^ (z * 83492791);
            if (h == 0) h = 1;
            return h;
        }

        public static int LayerOf(int y)
        {
            int l = MineGen.DepthOf(y) / 32;
            return l < 0 ? 0 : l > 3 ? 3 : l;
        }

        public static void Roll(int seed, int x, int y, int z, int rank, int[] out4) { Roll(seed, x, y, z, rank, -1, false, 0, out4); }

        /// <summary>
        /// structure：箱のある生成物（MineDeco.StructureAt、無ければ -1）。firstInStructure：その生成物で最初に開けた箱か。
        /// eventsMask：その回のイベント（ビット）。イベントの遺物（星の鉄の欠片・虹の羽根・ハンターの涙）は、そのイベントの回の箱からも出る。
        /// </summary>
        public static void Roll(int seed, int x, int y, int z, int rank, int structure, bool firstInStructure, int eventsMask, int[] out4)
        {
            int[] rng = new int[1];
            MineGen.Seed(rng, Hash(seed, x, y, z));
            int layer = LayerOf(y);
            out4[0] = (int)((30 + layer * 60 + MineGen.Range(rng, 41)) * RunRules.RewardMul(rank) * StructureMoneyMul(structure) + 0.5f);
            int ore = MineGen.OreFor(MineGen.DepthOf(y), 50 + MineGen.Range(rng, 50));
            out4[1] = ore;
            out4[2] = (ore >= MineGen.DIAMOND ? 1 : ore >= MineGen.GOLD ? 2 : 3) + MineGen.Range(rng, 2);
            out4[3] = ArtifactMath.NONE;
            for (int a = 0; a < ArtifactMath.COUNT; a++)
            {
                int ne = ArtifactMath.NeedsEvent(a);
                if (ArtifactMath.Layer(a) != layer || ArtifactMath.NeedsStructure(a) != -1) continue;
                if (ne != -1 && (eventsMask & (1 << ne)) == 0) continue;
                float c = ArtifactMath.DropChance(a, rank) * CHEST_ARTIFACT_MUL;
                if (MineGen.Range(rng, 10000) < (int)(c * 10000f)) { out4[3] = a; break; }
            }
            int sp = SpecialArtifact(structure);
            if (sp != ArtifactMath.NONE && firstInStructure && MineGen.Range(rng, 1000) < (int)(SPECIAL_CHANCE * 1000f)) out4[3] = sp;
        }
    }
}
