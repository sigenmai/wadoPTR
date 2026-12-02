namespace BlockWorld
{
    /// <summary>
    /// 鉱山に落ちている物・置いてある物の働き（MineProp）。どれも自分の手元だけ（仲間もそれぞれ使える）。次の潜りで元に戻る。
    ///   木箱・樽・袋：壊すと鉱石や道具が出る（空のときもある）
    ///   古いトロッコ：積んだままの鉱石がこぼれる
    ///   たき火・寝袋・王座：休んで体力が戻る
    ///   キノコ：食べて体力が戻る
    ///   結晶：欠いて鉱石（青緑・赤）に、紫は売れる
    ///   金床：ツルハシを研ぐ（しばらく速く掘れる）
    ///   祭壇：鉱石を 1 個捧げると、その 3 倍のお金
    ///   棺：お金が入っている（ときどき呪いで傷つく）
    ///   守護者の像：祈ると体力が全部戻る（1 回の潜りで 1 回）
    ///   かがり火：火をつけると辺りが明るい
    ///   繭：閉じこめられた坑夫の荷物（道具）、ときどき噛まれる
    /// </summary>
    public static class PropMath
    {
        public const int NONE = 0, LOOT = 1, CART = 2, REST = 3, EAT = 4, CRYSTAL = 5, SHARPEN = 6, ALTAR = 7, COFFIN = 8, PRAY = 9, LIGHT = 10, COCOON = 11;
        public const float SHARP_SECONDS = 90f, SHARP_MUL = 1.35f;

        public static int KindOf(int model)
        {
            switch (model)
            {
                case MineDeco.MODEL_CRATES: case MineDeco.MODEL_BARREL: case MineDeco.MODEL_SACKS: return LOOT;
                case MineDeco.MODEL_MINECART: return CART;
                case MineDeco.MODEL_CAMPFIRE: case MineDeco.MODEL_BEDROLL: case MineDeco.MODEL_THRONE: return REST;
                case MineDeco.MODEL_MUSHROOM_BIG: case MineDeco.MODEL_MUSHROOM_SMALL: return EAT;
                case MineDeco.MODEL_CRYSTAL_TEAL: case MineDeco.MODEL_CRYSTAL_TEAL_BIG: case MineDeco.MODEL_CRYSTAL_RED:
                case MineDeco.MODEL_CRYSTAL_PURPLE: case MineDeco.MODEL_CRYSTAL_PURPLE_BIG: return CRYSTAL;
                case MineDeco.MODEL_ANVIL: return SHARPEN;
                case MineDeco.MODEL_ALTAR: return ALTAR;
                case MineDeco.MODEL_COFFIN: return COFFIN;
                case MineDeco.MODEL_STATUE: return PRAY;
                case MineDeco.MODEL_BRAZIER: return LIGHT;
                case MineDeco.MODEL_COCOON: return COCOON;
            }
            return NONE;
        }

        /// <summary>Use の案内の文字。</summary>
        public static string Label(int model)
        {
            switch (model)
            {
                case MineDeco.MODEL_CRATES: return "木箱を壊す";
                case MineDeco.MODEL_BARREL: return "樽を割る";
                case MineDeco.MODEL_SACKS: return "袋を探る";
                case MineDeco.MODEL_MINECART: return "トロッコの中を探る";
                case MineDeco.MODEL_CAMPFIRE: return "たき火で休む";
                case MineDeco.MODEL_BEDROLL: return "寝袋で休む";
                case MineDeco.MODEL_THRONE: return "王座に座って休む";
                case MineDeco.MODEL_MUSHROOM_BIG: case MineDeco.MODEL_MUSHROOM_SMALL: return "光るキノコを食べる";
                case MineDeco.MODEL_CRYSTAL_PURPLE: case MineDeco.MODEL_CRYSTAL_PURPLE_BIG: return "紫の結晶を欠く（売れる）";
                case MineDeco.MODEL_CRYSTAL_TEAL: case MineDeco.MODEL_CRYSTAL_TEAL_BIG: case MineDeco.MODEL_CRYSTAL_RED: return "結晶を欠く";
                case MineDeco.MODEL_ANVIL: return "金床でツルハシを研ぐ";
                case MineDeco.MODEL_ALTAR: return "祭壇に鉱石を捧げる";
                case MineDeco.MODEL_COFFIN: return "棺を開ける";
                case MineDeco.MODEL_STATUE: return "守護者の像に祈る";
                case MineDeco.MODEL_BRAZIER: return "かがり火に火をつける";
                case MineDeco.MODEL_COCOON: return "繭を切り開く";
            }
            return "";
        }

        /// <summary>場所と種で決まる 0〜1。</summary>
        public static float Hash01(int seed, int x, int y, int z, int salt)
        {
            uint h = (uint)(seed * 73856093) ^ (uint)(x * 19349663) ^ (uint)(y * 83492791) ^ (uint)(z * 2654435761u) ^ (uint)(salt * 40503);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xFFFFFF) / 16777216f;
        }

        /// <summary>深さ（ブロックの y、上ほど大きい）で出やすい鉱石。</summary>
        public static int DepthOre(int y, float r)
        {
            float depth = 1f - y / (float)MineGen.SY;   // 0 浅い 〜 1 深い
            if (depth < 0.3f) return r < 0.5f ? MineGen.COAL : r < 0.85f ? MineGen.COPPER : MineGen.IRON;
            if (depth < 0.6f) return r < 0.35f ? MineGen.IRON : r < 0.7f ? MineGen.SILVER : r < 0.9f ? MineGen.GOLD : MineGen.TEAL;
            return r < 0.3f ? MineGen.GOLD : r < 0.6f ? MineGen.TEAL : r < 0.85f ? MineGen.RED : MineGen.DIAMOND;
        }

        /// <summary>木箱・樽・袋の中身。返り：0 空・1 鉱石・2 道具。out2 = [鉱石か道具の種類, 数]。</summary>
        public static int Loot(int seed, int x, int y, int z, int[] out2)
        {
            float r = Hash01(seed, x, y, z, 1), q = Hash01(seed, x, y, z, 2);
            if (r < 0.2f) { out2[0] = 0; out2[1] = 0; return 0; }
            if (r < 0.75f) { out2[0] = DepthOre(y, q); out2[1] = 1 + (int)(Hash01(seed, x, y, z, 3) * 3f); return 1; }
            int k = q < 0.35f ? BackpackMath.ITEM_TORCH : q < 0.6f ? BackpackMath.ITEM_FOOD : q < 0.8f ? BackpackMath.ITEM_LADDER : q < 0.92f ? BackpackMath.ITEM_FUEL : BackpackMath.ITEM_BOMB;
            out2[0] = k; out2[1] = 1; return 2;
        }

        public static float RestHeal(int model) { return model == MineDeco.MODEL_THRONE ? 50f : model == MineDeco.MODEL_CAMPFIRE ? 35f : 20f; }
        public static float EatHeal(int model) { return model == MineDeco.MODEL_MUSHROOM_BIG ? 25f : 12f; }

        /// <summary>結晶：欠いて出る鉱石（紫は 0 ＝お金）と数。</summary>
        public static int CrystalOre(int model) { return model == MineDeco.MODEL_CRYSTAL_RED ? MineGen.RED : model == MineDeco.MODEL_CRYSTAL_TEAL || model == MineDeco.MODEL_CRYSTAL_TEAL_BIG ? MineGen.TEAL : 0; }
        public static int CrystalCount(int model) { return model == MineDeco.MODEL_CRYSTAL_TEAL_BIG || model == MineDeco.MODEL_CRYSTAL_PURPLE_BIG ? 3 : 1; }
        public static int PurpleMoney(int model) { return model == MineDeco.MODEL_CRYSTAL_PURPLE_BIG ? 120 : 40; }
        public static int AltarMoney(int ore) { return MarketMath.BasePrice(ore) * 3; }
        public static int CoffinMoney(int seed, int x, int y, int z) { return 20 + (int)(Hash01(seed, x, y, z, 5) * 80f); }
        public static bool CoffinCurse(int seed, int x, int y, int z) { return Hash01(seed, x, y, z, 6) < 0.3f; }
        public static bool CocoonBite(int seed, int x, int y, int z) { return Hash01(seed, x, y, z, 7) < 0.25f; }
    }
}
