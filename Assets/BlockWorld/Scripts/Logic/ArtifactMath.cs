namespace BlockWorld
{
    /// <summary>
    /// アーティファクト（遺物）：低い確率で出る、上の強化に要る物（設計書「4.5 アーティファクトと強化の道のり」）。Static only (UdonSharp-safe)。
    ///
    /// 時間はかかるが、毎回少しずつ前へ進む作り：
    ///   - 丸ごと出る（低い確率。宝箱・遺物の塊・特別な場所）… 運が良いと一気に進む楽しさ
    ///   - かけら（その層まで潜って生還すると毎回もらえる。10 個で 1 個に工房で組み直す）… 運が悪くても必ず進む
    /// どの強化に何が要るかは Req* で返す（1 つの強化に 2 種類まで）。
    /// </summary>
    public class ArtifactMath : UdonSharp.UdonSharpBehaviour
    {
        public const int COUNT = 12;
        public const int FRAGMENTS_PER_ARTIFACT = 10;
        public const int NONE = -1;

        public const int OLD_LAMP = 0;        // 古い坑夫のランプ（浅い坑道）
        public const int MOSSY_GEAR = 1;      // 苔むした歯車（浅い坑道）
        public const int TEAL_COMPASS = 2;    // 青緑の羅針盤（地底湖）
        public const int LAKE_PEARL = 3;      // 地底湖の真珠（地底湖）
        public const int LAVA_HEART = 4;      // 溶岩の心臓（熱の層）
        public const int EMBER_HAMMER = 5;    // 熱の層の金槌（熱の層）
        public const int ABYSS_EYE = 6;       // 深淵の目（深淵）
        public const int STAR_SHARD = 7;      // 星の鉄の欠片（イベント「流れ星の穴」）
        public const int GEAR_CROWN = 8;      // 古代の歯車の王冠（古代寺院）
        public const int EMPIRE_SEAL = 9;     // 地底帝国の印章（地下帝国の都）
        public const int RAINBOW_FEATHER = 10;// 虹の羽根（虹色の鉱脈）
        public const int NUSHI_TEAR = 11;     // ハンターの涙（ハンターの巣・★5 だけ）

        public static string Name(int a)
        {
            switch (a)
            {
                case 0: return "古い坑夫のランプ"; case 1: return "苔むした歯車"; case 2: return "青緑の羅針盤"; case 3: return "地底湖の真珠";
                case 4: return "溶岩の心臓"; case 5: return "熱の層の金槌"; case 6: return "深淵の目"; case 7: return "星の鉄の欠片";
                case 8: return "古代の歯車の王冠"; case 9: return "地底帝国の印章"; case 10: return "虹の羽根"; case 11: return "ハンターの涙";
            }
            return "";
        }

        /// <summary>見つかる層（0 浅い坑道・1 地底湖・2 熱の層・3 深淵）。特別な場所の物は、その場所がある層。</summary>
        public static int Layer(int a)
        {
            switch (a)
            {
                case OLD_LAMP: case MOSSY_GEAR: return 0;
                case TEAL_COMPASS: case LAKE_PEARL: case GEAR_CROWN: return 1;
                case LAVA_HEART: case EMBER_HAMMER: case STAR_SHARD: return 2;
            }
            return 3;
        }

        /// <summary>レア度（0 コモン〜4 レジェンド）。光り方と、出る確率の目安。</summary>
        public static int Rarity(int a)
        {
            switch (a)
            {
                case OLD_LAMP: case MOSSY_GEAR: return 1;
                case TEAL_COMPASS: case LAKE_PEARL: return 2;
                case LAVA_HEART: case EMBER_HAMMER: case STAR_SHARD: return 3;
            }
            return 4;
        }

        /// <summary>そのアーティファクトが出るのに要るもの：-1 = いつでも、それ以外は RunRules のイベントの番号（その回に起きているときだけ）。</summary>
        public static int NeedsEvent(int a)
        {
            switch (a)
            {
                case STAR_SHARD: return 9;      // 流れ星の穴
                case RAINBOW_FEATHER: return 10;// 虹色の鉱脈
                case NUSHI_TEAR: return 11;     // ハンターの巣
            }
            return -1;
        }

        /// <summary>出る生成物（-1 = どこでも。それ以外は MineDeco の生成物の番号：古代寺院・地下帝国の都）。その生成物の宝箱から出て、かけらもそこへ行った回だけ。</summary>
        public static int NeedsStructure(int a)
        {
            if (a == GEAR_CROWN) return MineDeco.ST_TEMPLE;
            if (a == EMPIRE_SEAL) return MineDeco.ST_EMPIRE;
            return -1;
        }

        /// <summary>
        /// 1 回の潜りで丸ごと出る確率（その層まで潜った・条件のイベント／生成物がある場合）。ランクが高いほど少し上がる。
        /// 目安：レア度 1 で 6%、2 で 3%、3 で 1.5%、4 で 0.6%。
        /// </summary>
        public static float DropChance(int a, int rank)
        {
            float b;
            switch (Rarity(a)) { case 1: b = 0.06f; break; case 2: b = 0.03f; break; case 3: b = 0.015f; break; default: b = 0.006f; break; }
            return b * (1f + 0.25f * (rank - 1));
        }

        /// <summary>
        /// 生還したときのかけら（その層まで潜っていれば毎回。条件つきの物は条件が満たされた回だけ）。
        /// レア度が高いほど少なく、ランクが高いほど多い。死んだ回は 0。
        /// </summary>
        public static int FragmentsPerRun(int a, int deepestLayer, int rank, bool survived)
        {
            if (!survived || deepestLayer < Layer(a)) return 0;
            int baseF;
            switch (Rarity(a)) { case 1: baseF = 3; break; case 2: baseF = 2; break; default: baseF = 1; break; }
            return baseF + (rank >= 4 ? 1 : 0);
        }

        // ---- 何に要るか（1 つの強化に 2 種類まで：A と B）----

        /// <summary>ツルハシの段階 tier に要るアーティファクト A（NONE なら要らない）。</summary>
        public static int PickaxeReqA(int tier)
        {
            switch (tier)
            {
                case 5: return MOSSY_GEAR; case 6: return TEAL_COMPASS; case 7: return LAVA_HEART; case 8: return ABYSS_EYE;
                case 9: return OLD_LAMP; case 10: return STAR_SHARD; case 11: return NUSHI_TEAR;
            }
            return NONE;
        }
        public static int PickaxeReqACount(int tier) { return tier == 9 || tier == 10 ? 2 : PickaxeReqA(tier) == NONE ? 0 : 1; }
        public static int PickaxeReqB(int tier) { return tier == 9 ? EMBER_HAMMER : tier == 11 ? RAINBOW_FEATHER : NONE; }
        public static int PickaxeReqBCount(int tier) { return PickaxeReqB(tier) == NONE ? 0 : 1; }

        /// <summary>バックパックの段階に要るアーティファクト。</summary>
        public static int BackpackReq(int level) { return level == 5 ? LAKE_PEARL : level == 6 ? EMPIRE_SEAL : NONE; }

        /// <summary>
        /// 出動ランクの許可証（拠点レベルに加えて、ランクを上げるのに要る。ランク上げは難しくしてよい）。
        /// ★2 は要らない。★3 地底湖の真珠×3、★4 溶岩の心臓×3 ＋ 古代の歯車の王冠、★5 深淵の目×3 ＋ 地底帝国の印章×2（ハンターの涙は ★5 の中で手に入る）。
        /// </summary>
        public static int RankReqA(int rank)
        {
            switch (rank) { case 3: return LAKE_PEARL; case 4: return LAVA_HEART; case 5: return ABYSS_EYE; case 6: return ABYSS_EYE; }
            return NONE;
        }
        public static int RankReqACount(int rank) { return RankReqA(rank) == NONE ? 0 : rank == 6 ? 5 : 3; }
        public static int RankReqB(int rank) { return rank == 4 ? GEAR_CROWN : rank >= 5 ? EMPIRE_SEAL : NONE; }
        public static int RankReqBCount(int rank) { return RankReqB(rank) == NONE ? 0 : rank == 6 ? 4 : rank == 5 ? 2 : 1; }

        /// <summary>持っている数 have[a] で、A と B の要るものがそろっているか。</summary>
        public static bool Has(int[] have, int a, int aCount, int b, int bCount)
        {
            if (a != NONE && have[a] < aCount) return false;
            if (b != NONE && have[b] < bCount) return false;
            return true;
        }

        /// <summary>かけら frag[a] から組み直せる数（工房）。</summary>
        public static int Craftable(int fragments) { return fragments / FRAGMENTS_PER_ARTIFACT; }
    }
}
