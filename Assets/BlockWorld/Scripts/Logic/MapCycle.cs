namespace BlockWorld
{
    /// <summary>
    /// 地図の時間更新：60 分ごとに「期」が変わり、その期の種で鉱石・生成物・出現地点・採掘シーズンが変わる。
    /// 洞窟の大枠（虫の穴・空洞）は TERRAIN_SEED で固定。拠点レベル（インスタンスの主）でランクが決まる。
    /// </summary>
    public class MapCycle : UdonSharp.UdonSharpBehaviour
    {
        public const int PERIOD_MS = 60 * 60 * 1000;
        public const int TERRAIN_SEED = 0x51A7E;          // 基本地形はいつも同じ

        // 採掘シーズン（期ごとに 1 つ）
        public const int S_NORMAL = 0, S_RICH = 1, S_WEATHER = 2, S_FLOOD = 3, S_COLLAPSE = 4, S_CRYSTAL = 5, S_ANOMALY = 6;
        public const int SEASONS = 7;

        /// <summary>サーバー時刻（ミリ秒、int で一周する）から期の番号。負の時刻でも続きの番号になるように。</summary>
        public static int Epoch(int serverMs)
        {
            int e = serverMs / PERIOD_MS;
            if (serverMs < 0 && serverMs % PERIOD_MS != 0) e--;
            return e;
        }

        /// <summary>期の終わりまでの残り（ミリ秒）。</summary>
        public static int MsLeft(int serverMs)
        {
            int r = serverMs % PERIOD_MS; if (r < 0) r += PERIOD_MS;
            return PERIOD_MS - r;
        }

        /// <summary>期とインスタンスの塩から種（0 と負は避ける）。</summary>
        public static int SeedOf(int epoch, int salt)
        {
            int h = epoch * 0x2C1B3C6D + salt * 0x297A2D39 + 0x1B873593;
            h ^= (h >> 15) & 0x0001FFFF; h *= 0x68E31DA4; h ^= (h >> 13) & 0x0007FFFF; h *= 0x1B56C4E9; h ^= (h >> 16) & 0x0000FFFF;
            h &= 0x7FFFFFFF;
            return h == 0 ? 1 : h;
        }

        /// <summary>その期のシーズン。★6 なら異変（MineBiome）も候補。最初の期は通常が出やすい。</summary>
        public static int Season(int seed, int rank)
        {
            int r = ((seed >> 7) & 0x00FFFFFF) % 100;
            if (rank >= 6 && r < 30) return S_ANOMALY;
            if (r < 45) return S_NORMAL;
            if (r < 57) return S_RICH;
            if (r < 68) return S_WEATHER;
            if (r < 78) return S_FLOOD;
            if (r < 89) return rank >= 2 ? S_COLLAPSE : S_RICH;
            return S_CRYSTAL;
        }

        public static string SeasonName(int s)
        {
            switch (s)
            {
                case S_RICH: return "鉱脈豊富シーズン";
                case S_WEATHER: return "気象鉱石シーズン";
                case S_FLOOD: return "浸水シーズン";
                case S_COLLAPSE: return "崩落シーズン";
                case S_CRYSTAL: return "結晶発生シーズン";
                case S_ANOMALY: return "異変シーズン";
            }
            return "通常シーズン";
        }

        public static string SeasonInfo(int s)
        {
            switch (s)
            {
                case S_RICH: return "鉱脈が多い";
                case S_WEATHER: return "珍しい鉱石が多い";
                case S_FLOOD: return "低い区域が水没している";
                case S_COLLAPSE: return "通常ルートが塞がれ脱出地点が変わる。遺物が多い";
                case S_CRYSTAL: return "結晶が大量に生えている";
                case S_ANOMALY: return "洞窟全体が異変に包まれている";
            }
            return "";
        }

        /// <summary>鉱脈の数の倍率（%）。</summary>
        public static int VeinPercent(int s) { return s == S_RICH ? 170 : s == S_CRYSTAL ? 120 : 100; }

        /// <summary>鉱石を選ぶときの珍しさの底上げ（MineGen.OreFor の roll に足す）。</summary>
        public static int RareBoost(int s) { return s == S_WEATHER ? 25 : 0; }

        /// <summary>浸水シーズンの水面（この高さより下の空気が水に）。</summary>
        public static int FloodLevel(int sy) { return sy / 4; }

        /// <summary>拠点レベル（インスタンスの主）から出るランク。</summary>
        public static int RankOf(int hostMaxRank) { return hostMaxRank < 1 ? 1 : hostMaxRank > RunRules.RANKS ? RunRules.RANKS : hostMaxRank; }

        /// <summary>期が変わってよいか：誰も潜っていない時だけ。</summary>
        public static bool CanAdvance(int curEpoch, int nowEpoch, bool anyoneInMine) { return nowEpoch != curEpoch && !anyoneInMine; }

        /// <summary>期を越えて洞窟にいたとき、鉱石が高活性鉱石に変わるか（場所から決まる、全員同じ）。</summary>
        public static bool TurnsHot(int x, int y, int z, int seed) { return PropMath.Hash01(x, y, z, seed, 61) < 0.22f; }
    }
}
