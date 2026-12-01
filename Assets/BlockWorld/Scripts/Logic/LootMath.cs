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

        public static void Roll(int seed, int x, int y, int z, int rank, int[] out4)
        {
            int[] rng = new int[1];
            MineGen.Seed(rng, Hash(seed, x, y, z));
            int layer = LayerOf(y);
            out4[0] = (int)((30 + layer * 60 + MineGen.Range(rng, 41)) * RunRules.RewardMul(rank) + 0.5f);
            int ore = MineGen.OreFor(MineGen.DepthOf(y), 50 + MineGen.Range(rng, 50));
            out4[1] = ore;
            out4[2] = (ore >= MineGen.DIAMOND ? 1 : ore >= MineGen.GOLD ? 2 : 3) + MineGen.Range(rng, 2);
            out4[3] = ArtifactMath.NONE;
            for (int a = 0; a < ArtifactMath.COUNT; a++)
            {
                if (ArtifactMath.Layer(a) != layer || ArtifactMath.NeedsEvent(a) != -1 || ArtifactMath.NeedsStructure(a) != -1) continue;
                float c = ArtifactMath.DropChance(a, rank) * CHEST_ARTIFACT_MUL;
                if (MineGen.Range(rng, 10000) < (int)(c * 10000f)) { out4[3] = a; break; }
            }
        }
    }
}
