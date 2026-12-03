namespace BlockWorld
{
    /// <summary>
    /// 日によって変わる相場（設計書「8. 売値」）。Static only (UdonSharp-safe)。
    ///
    /// 日付（日本時間の 0 時で切り替え）から決まるので、全員・全インスタンスで同じ相場になり、同期はいらない。
    /// 倍率は「日」をなめらかにつないだゆらぎ（前の日から少しずつ動く）＋ たまに相場のできごと（暴騰・暴落）。
    /// 日の番号 day = 2026-01-01 からの日数（DayIndex）。
    /// </summary>
    public class MarketMath : UdonSharp.UdonSharpBehaviour
    {
        public const int EVENT_NONE = 0, EVENT_BOOM = 1, EVENT_CRASH = 2;
        public const float BOOM = 2.5f, CRASH = 0.4f;
        /// <summary>1 日に 1 種類、できごとが起きる確率（月に数回）。</summary>
        public const float EVENT_CHANCE = 0.12f;

        public static int BasePrice(int ore)
        {
            switch (ore)
            {
                case MineGen.COAL: return 5; case MineGen.COPPER: return 10; case MineGen.IRON: return 20; case MineGen.SILVER: return 30;
                case MineGen.TEAL: return 45; case MineGen.GOLD: return 80; case MineGen.RED: return 120; case MineGen.DIAMOND: return 250;
                case MineGen.RAINBOW: return 400; case MineGen.STAR: return 600;
            }
            return 0;
        }

        /// <summary>倍率の下限と上限（金は大きく動く目玉、石炭・銅はほぼ一定）。</summary>
        public static float MinMul(int ore)
        {
            switch (ore)
            {
                case MineGen.COAL: case MineGen.COPPER: return 0.9f;
                case MineGen.IRON: case MineGen.SILVER: return 0.8f;
                case MineGen.GOLD: return 0.5f;
                case MineGen.TEAL: case MineGen.RED: return 0.7f;
                case MineGen.DIAMOND: return 0.75f;
                case MineGen.RAINBOW: case MineGen.STAR: return 0.9f;
            }
            return 1f;
        }

        public static float MaxMul(int ore)
        {
            switch (ore)
            {
                case MineGen.COAL: case MineGen.COPPER: return 1.1f;
                case MineGen.IRON: case MineGen.SILVER: return 1.25f;
                case MineGen.GOLD: return 2.0f;
                case MineGen.TEAL: case MineGen.RED: return 1.4f;
                case MineGen.DIAMOND: return 1.5f;
                case MineGen.RAINBOW: case MineGen.STAR: return 1.2f;
            }
            return 1f;
        }

        /// <summary>2026-01-01 からの日数（年・月・日は日本時間）。</summary>
        public static int DayIndex(int year, int month, int day)
        {
            // 民法の日数計算（1970 年からの日数の差）
            return DaysFromCivil(year, month, day) - DaysFromCivil(2026, 1, 1);
        }

        public static int DaysFromCivil(int y, int m, int d)
        {
            y -= m <= 2 ? 1 : 0;
            int era = (y >= 0 ? y : y - 399) / 400;
            int yoe = y - era * 400;
            int mp = (m + 9) % 12;
            int doy = (153 * mp + 2) / 5 + d - 1;
            int doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
            return era * 146097 + doe - 719468;
        }

        /// <summary>UTC の Unix 秒から、日本時間の日の番号。</summary>
        public static int DayIndexFromUnix(long unixSeconds)
        {
            long jst = unixSeconds + 9 * 3600;
            long days = jst >= 0 ? jst / 86400 : (jst - 86399) / 86400;
            return (int)days - DaysFromCivil(2026, 1, 1);
        }

        static float Hash01(int a, int b)
        {
            int h = a * 374761393 + b * 668265263;
            h = (h ^ ((h >> 13) & 0x7FFFF)) * 1274126177;
            h ^= (h >> 16) & 0xFFFF;
            return (h & 0xFFFFFF) / 16777216f;
        }

        /// <summary>なめらかなゆらぎ（0..1）。period 日ごとの節を、なめらかにつなぐ。</summary>
        static float Smooth(int ore, int day, int period, int salt)
        {
            int k = day >= 0 ? day / period : (day - period + 1) / period;
            float t = (day - k * period) / (float)period;
            t = t * t * (3f - 2f * t);
            float a = Hash01(ore * 31 + salt, k), b = Hash01(ore * 31 + salt, k + 1);
            return a + (b - a) * t;
        }

        /// <summary>その日のできごと（EVENT_*）。1 日に 1 種類の鉱石だけ。</summary>
        public static int EventOf(int ore, int day)
        {
            if (Hash01(9001, day) >= EVENT_CHANCE) return EVENT_NONE;
            int target = EventOre(day);
            if (ore != target) return EVENT_NONE;
            return Hash01(9002, day) < 0.55f ? EVENT_BOOM : EVENT_CRASH;
        }

        /// <summary>その日にできごとが起きる鉱石（起きない日は 0）。掲示板の「明日の予報」用。</summary>
        public static int EventOre(int day)
        {
            if (Hash01(9001, day) >= EVENT_CHANCE) return 0;
            int r = (int)(Hash01(9003, day) * 6f);
            switch (r) { case 0: return MineGen.GOLD; case 1: return MineGen.SILVER; case 2: return MineGen.IRON; case 3: return MineGen.TEAL; case 4: return MineGen.DIAMOND; }
            return MineGen.RED;
        }

        /// <summary>その日の倍率（できごとを含む）。</summary>
        public static float Multiplier(int ore, int day)
        {
            float lo = MinMul(ore), hi = MaxMul(ore);
            float v = Smooth(ore, day, 7, 1) * 0.7f + Smooth(ore, day, 3, 2) * 0.3f;   // 1 週間の波 ＋ 3 日の小さな波
            float m = lo + (hi - lo) * v;
            int ev = EventOf(ore, day);
            if (ev == EVENT_BOOM) m *= BOOM;
            else if (ev == EVENT_CRASH) m *= CRASH;
            return m;
        }

        /// <summary>その日の売値（1 個、整数）。</summary>
        public static int Price(int ore, int day)
        {
            if (BasePrice(ore) <= 0) return 0;   // 売り物でない（高活性鉱石はレーザーの燃料）
            int p = (int)(BasePrice(ore) * Multiplier(ore, day) + 0.5f);
            return p < 1 ? 1 : p;
        }

        /// <summary>前の日との差（+ 上がり、- 下がり、0 同じ）。掲示板の矢印。</summary>
        public static int Trend(int ore, int day)
        {
            int a = Price(ore, day - 1), b = Price(ore, day);
            return b > a ? 1 : b < a ? -1 : 0;
        }
    }
}
