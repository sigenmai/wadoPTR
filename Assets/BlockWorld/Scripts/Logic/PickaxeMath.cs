namespace BlockWorld
{
    /// <summary>
    /// ツルハシ 12 段階とブロックの硬さ・掘る時間（設計書「9. ツルハシ」と「2. 鉱山」のブロックの硬さ）。
    /// Static only (UdonSharp-safe)：static フィールドの配列を持てないので、表は switch で返す。
    /// 段階の番号：0 木・1 銅・2 鉄・3 金・4 ダイヤ・5 強化銅・6 強化鉄・7 強化金・8 強化ダイヤ・9 鉄のドリル・10 金のドリル・11 ダイヤのドリル
    /// </summary>
    public class PickaxeMath : UdonSharp.UdonSharpBehaviour
    {
        public const int TIERS = 13;
        public const int FIRST_REINFORCED = 5, FIRST_DRILL = 9, LASER = 12;   // 12：採掘レーザー（ダイヤのドリルの次。遠くまで届くが掘る力は弱い。燃料は高活性鉱石）
        /// <summary>ドリルの燃料が切れたときの速さ（普通のツルハシ並み）。</summary>
        public const float DRILL_NO_FUEL_SPEED = 2.0f;

        /// <summary>
        /// 掘れる硬さの上限。次の段階の材料の鉱石を、今の段階で掘れるように並べる
        /// （銅 → 鉄が掘れる、鉄 → 金、金 → ダイヤ、強化金 → 虹色）。試算のテストで、行き止まりがないことを確かめている。
        /// </summary>
        public static int Hardness(int tier)
        {
            switch (tier)
            {
                case 0: return 1;
                case 1: return 2;
                case 2: return 3;
                case 3: case 4: case 5: case 6: return 4;
                default: return tier < 0 ? 0 : 5;
            }
        }

        /// <summary>掘る速さ（1.0 で石 1 個に約 1 秒）。</summary>
        public static float Speed(int tier)
        {
            switch (tier)
            {
                case 0: return 1.0f; case 1: return 1.3f; case 2: return 1.6f; case 3: return 2.0f;
                case 4: return 2.4f; case 5: return 2.8f; case 6: return 3.3f; case 7: return 3.9f;
                case 8: return 4.6f; case 9: return 6.0f; case 10: return 7.5f; case 11: return 9.5f; case 12: return LASER_SPEED;
            }
            return 1.0f;
        }

        // ---- 採掘レーザー ----
        public const float LASER_REACH = 16f;
        public const float LASER_SPEED = 12.0f;   // 一番速い（ダイヤのドリル 9.5 より上）
        public const int LASER_BLOCKS_PER_ORE = 40;     // 高活性鉱石 1 個で掘れる数
        public const int LASER_HOT_COUNT = 10;   // 買うのに要る高活性鉱石
        /// <summary>レーザーで掘る秒（掘れないなら -1）。硬さは一番上まで掘れる。</summary>
        public static float LaserSeconds(int block)
        {
            int h = BlockHardness(block);
            if (h <= 0 || h > 5) return -1f;
            return Toughness(block) / LASER_SPEED;
        }

        public static bool IsReinforced(int tier) { return tier >= FIRST_REINFORCED && tier < FIRST_DRILL; }
        public static bool IsDrill(int tier) { return tier >= FIRST_DRILL && tier < LASER; }
        public static bool IsLaser(int tier) { return tier == LASER; }

        /// <summary>強化ツルハシは 1 回で奥のもう 1 個も掘れる（1×2）。</summary>
        public static int BlocksPerHit(int tier) { return IsReinforced(tier) ? 2 : 1; }

        /// <summary>ブロックの硬さ（掘れるかどうか）。空気は 0、掘れない外枠は使わない。</summary>
        public static int BlockHardness(int block)
        {
            switch (block)
            {
                case MineGen.DIRT: case MineGen.STONE: case MineGen.GRAVEL: case MineGen.COAL: case MineGen.COPPER: case MineGen.PLANKS: case MineGen.MOSS: return 1;
                case MineGen.BRICK: case MineGen.DARK_BRICK: case MineGen.POLISHED: return 3;
                case MineGen.SILK: return 1;
                case MineGen.PLANKS_DARK: case MineGen.LOG_DARK: case MineGen.SLAB_PLANKS: case MineGen.POST: case MineGen.BEAM_X: case MineGen.BEAM_Z:
                case MineGen.FENCE_X: case MineGen.FENCE_Z: case MineGen.CHAIN: case MineGen.LANTERN: case MineGen.WINDOW_LIT: case MineGen.ROOF:
                case MineGen.ROOF_N: case MineGen.ROOF_S: case MineGen.ROOF_E: case MineGen.ROOF_W: return 1;
                case MineGen.DARK_TILES: case MineGen.CRACKED_BRICK: case MineGen.MOSSY_BRICK: case MineGen.CARVED: case MineGen.VEIN_STONE: case MineGen.GOLD_BLOCK:
                case MineGen.SLAB_DARK: case MineGen.STAIRS_N: case MineGen.STAIRS_S: case MineGen.STAIRS_E: case MineGen.STAIRS_W: return 3;
                case MineGen.DEEP_BRICK: case MineGen.DEEP_TILES: case MineGen.DEEP_CRACKED: case MineGen.DEEP_CHISELED: case MineGen.DEEP_SLAB: case MineGen.DEEP_COLUMN:
                case MineGen.DEEP_STAIRS_N: case MineGen.DEEP_STAIRS_S: case MineGen.DEEP_STAIRS_E: case MineGen.DEEP_STAIRS_W: return 4;
                case MineGen.SCULK: case MineGen.SOUL_LANTERN: return 1;
                case MineGen.BONE: return 2;
                case MineGen.MAGMA: return 4;
                case MineGen.IRON: case MineGen.SILVER: return 2;
                case MineGen.HARDSTONE: case MineGen.GOLD: case MineGen.TEAL: return 3;
                case MineGen.DIAMOND: case MineGen.RED: case MineGen.STAR: return 4;
                case MineGen.BLACKROCK: case MineGen.RAINBOW: return 5;
                case MineGen.HOT_ORE: return 2;
            }
            return 0;
        }

        /// <summary>掘るのにかかる手間（速さ 1.0 のときの秒）。</summary>
        public static float Toughness(int block)
        {
            switch (block)
            {
                case MineGen.DIRT: return 0.5f; case MineGen.GRAVEL: return 0.6f; case MineGen.PLANKS: return 0.7f;
                case MineGen.STONE: return 1.0f; case MineGen.COAL: return 1.1f; case MineGen.COPPER: return 1.2f;
                case MineGen.IRON: return 1.5f; case MineGen.SILVER: return 1.6f; case MineGen.HARDSTONE: return 2.0f;
                case MineGen.GOLD: return 2.2f; case MineGen.TEAL: return 2.2f; case MineGen.RED: return 2.8f;
                case MineGen.DIAMOND: return 3.0f; case MineGen.BLACKROCK: return 4.0f; case MineGen.RAINBOW: return 4.0f;
                case MineGen.HOT_ORE: return 1.6f; case MineGen.MOSS: return 0.8f; case MineGen.BRICK: return 2.4f; case MineGen.MAGMA: return 2.6f;
                case MineGen.STAR: return 3.2f; case MineGen.DARK_BRICK: return 2.8f; case MineGen.POLISHED: return 2.4f; case MineGen.BONE: return 1.4f; case MineGen.SILK: return 0.4f;
            }
            return 0f;
        }

        public static bool CanMine(int tier, int block)
        {
            int h = BlockHardness(block);
            return h > 0 && h <= Hardness(tier);
        }

        /// <summary>
        /// 掘り終わるまでの秒。掘れないなら -1。
        /// strength：VR で振った強さ（0..1。デスクトップは 1）。弱い振りは最大 2 倍の時間。hasFuel：ドリルの燃料。
        /// </summary>
        public static float MineSeconds(int tier, int block, float strength, bool hasFuel)
        {
            if (!CanMine(tier, block)) return -1f;
            float sp = Speed(tier);
            if (IsDrill(tier) && !hasFuel) sp = DRILL_NO_FUEL_SPEED;
            if (strength < 0f) strength = 0f; if (strength > 1f) strength = 1f;
            float swing = IsDrill(tier) ? 1f : 1f + (1f - strength);
            return Toughness(block) / sp * swing;
        }

        // ---- 買うのに要るもの（設計書「9.」の表。お金・材料の鉱石・数）----
        public static int UpgradeMoney(int tier)
        {
            switch (tier)
            {
                case 1: return 80; case 2: return 300; case 3: return 1500; case 4: return 2500; case 5: return 4500;
                case 6: return 9000; case 7: return 14000; case 8: return 22000; case 9: return 35000; case 10: return 55000; case 11: return 90000; case 12: return 120000;
            }
            return 0;
        }

        public static int UpgradeOre(int tier)
        {
            switch (tier)
            {
                case 1: case 5: return MineGen.COPPER;
                case 2: case 6: case 9: return MineGen.IRON;
                case 3: case 7: case 10: return MineGen.GOLD;
                case 4: case 8: case 11: case 12: return MineGen.DIAMOND;
            }
            return 0;
        }

        public static int UpgradeOreCount(int tier)
        {
            switch (tier)
            {
                case 1: return 6; case 2: return 8; case 3: return 8; case 4: return 5; case 5: return 60;
                case 6: return 50; case 7: return 30; case 8: return 20; case 9: return 120; case 10: return 60; case 11: return 40; case 12: return 30;
            }
            return 0;
        }

        /// <summary>ダイヤのドリル（11）は虹色の宝石も 1 個要る。</summary>
        public static int UpgradeRainbow(int tier) { return tier == 11 ? 1 : 0; }
        public static int UpgradeHot(int tier) { return tier == LASER ? LASER_HOT_COUNT : 0; }

        /// <summary>道具屋のレベルで買えるツルハシの上限（道具屋 Lv1 = 金まで、以後 1 レベルで 2 段階ずつ。Lv5 で全部）。</summary>
        public static int MaxTierForShop(int shopLevel)
        {
            int t = 3 + (shopLevel - 1) * 2;
            if (shopLevel >= 5) t = TIERS - 1;   // Lv5 で全部（採掘レーザーまで）
            if (t < 2) t = 2; if (t > TIERS - 1) t = TIERS - 1;
            return t;
        }
    }
}
