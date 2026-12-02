namespace BlockWorld
{
    /// <summary>
    /// 1 回の潜り（ラン）のルール（設計書「1. ゲームの流れ」「4. 出動ランク・施設・縛り」）。Static only (UdonSharp-safe)。
    /// 時間制限と崩落の段階、死亡と復活、出動ランク、イベントと縛りの抽選、施設のレベルと拠点レベル。
    /// </summary>
    public class RunRules : UdonSharp.UdonSharpBehaviour
    {
        // ---- 時間 ----
        public const float BASE_SECONDS = 720f;      // 12 分
        public const float SHAKE_AT = 120f, ROCKS_AT = 60f;
        public const int PHASE_NORMAL = 0, PHASE_SHAKE = 1, PHASE_ROCKS = 2, PHASE_COLLAPSED = 3;
        public const float REVIVE_SECONDS = 30f;

        // ---- ノルマ（出動のたびに変わる。帰りのトロッコに積んだ鉱石の値打ちで数える。達成するまで帰れない）----
        /// <summary>★ ごとの 1 人分（鉱石の基本の値段の合計）。U# は static の配列が使えないので switch。</summary>
        public static int QuotaPer(int rank)
        {
            switch (rank) { case 1: return 60; case 2: return 110; case 3: return 180; case 4: return 280; case 5: return 420; }
            return 600;
        }

        /// <summary>その回のノルマ（種・ランク・潜った人数。人数が多いほど 1 人分は少し軽い）。10 の倍数に切り上げ。</summary>
        public static int Quota(int seed, int rank, int miners)
        {
            int r = rank < 1 ? 1 : rank > RANKS ? RANKS : rank;
            int n = miners < 1 ? 1 : miners;
            float jitter = 0.8f + 0.45f * ((((seed ^ 0x2c1b3c6d) * 0x27d4eb2d) >> 8 & 0xffff) / 65535f);   // 0.8〜1.25
            float v = QuotaPer(r) * (1f + 0.75f * (n - 1)) * jitter;
            return ((int)(v + 9.999f) / 10) * 10;
        }

        /// <summary>riderMask の立っているビットの数（出発のときに乗っていた人数）。</summary>
        public static int CountBits(int mask)
        {
            int n = 0;
            for (int i = 0; i < 31; i++) if ((mask & (1 << i)) != 0) n++;
            return n;
        }

        /// <summary>残り秒から崩落の段階。</summary>
        public static int PhaseAt(float remaining)
        {
            if (remaining <= 0f) return PHASE_COLLAPSED;
            if (remaining <= ROCKS_AT) return PHASE_ROCKS;
            if (remaining <= SHAKE_AT) return PHASE_SHAKE;
            return PHASE_NORMAL;
        }

        /// <summary>制限時間（縛り「タイマー −20%」、エレベーターのレベルで少し伸びる）。</summary>
        public static float TotalSeconds(bool timerCut, int elevatorLevel)
        {
            float t = BASE_SECONDS + (elevatorLevel > 1 ? (elevatorLevel - 1) * 30f : 0f);
            if (timerCut) t *= 0.8f;
            return t;
        }

        /// <summary>仲間が起こせる時間（救護所のレベルで伸びる）。復活なしの縛りなら 0。</summary>
        public static float ReviveSeconds(int infirmaryLevel, bool noRevive)
        {
            if (noRevive) return 0f;
            return REVIVE_SECONDS + (infirmaryLevel > 1 ? (infirmaryLevel - 1) * 10f : 0f);
        }

        // ---- 出動ランク（★1〜★5）----
        public const float CALL_QUOTA_MUL = 1.25f;   // 帰りのトロッコを途中で呼ぶと、ノルマがこの倍
        public const int RANKS = 6;   // ★6：鉱山全体が変わる（侵食・火山・迷宮）
        public static int RequiredBaseLevel(int rank)
        {
            switch (rank) { case 1: return 0; case 2: return 5; case 3: return 12; case 4: return 20; case 5: return 28; case 6: return 34; }
            return 999;
        }

        public static float RewardMul(int rank)
        {
            switch (rank) { case 1: return 1.0f; case 2: return 1.3f; case 3: return 1.7f; case 4: return 2.3f; case 5: return 3.0f; case 6: return 4.0f; }
            return 1f;
        }

        public static int RestrictionCount(int rank) { return rank <= 1 ? 0 : rank - 1; }
        public static int HeavyRestrictionCount(int rank) { return rank >= 5 ? 2 : rank == 4 ? 1 : 0; }
        public static int EventCount(int rank) { return rank >= 4 ? 2 : 1; }

        /// <summary>隊長の拠点レベルで選べる一番上のランク。</summary>
        public static int MaxRank(int baseLevel)
        {
            int r = 1;
            for (int k = 2; k <= RANKS; k++) if (baseLevel >= RequiredBaseLevel(k)) r = k;
            return r;
        }

        /// <summary>隊長の拠点レベルと、持っているアーティファクト（許可証、ArtifactMath.RankReq*）で選べる一番上のランク。</summary>
        public static int MaxRankWithArtifacts(int baseLevel, int[] artifacts)
        {
            int r = 1;
            for (int k = 2; k <= RANKS; k++)
            {
                if (baseLevel < RequiredBaseLevel(k)) break;
                if (!ArtifactMath.Has(artifacts, ArtifactMath.RankReqA(k), ArtifactMath.RankReqACount(k), ArtifactMath.RankReqB(k), ArtifactMath.RankReqBCount(k))) break;
                r = k;
            }
            return r;
        }

        /// <summary>拠点レベル = 施設 6 つのレベルの合計（どの施設も Lv1 から。最初は 0 として数える）。</summary>
        public static int BaseLevel(int[] facilityLevels)
        {
            int s = 0;
            for (int i = 0; i < facilityLevels.Length; i++) s += facilityLevels[i] > 1 ? facilityLevels[i] - 1 : 0;
            return s;
        }

        // ---- イベント（レア度 0 コモン〜4 レジェンド、各 3 つまで）----
        public const int EVENT_TYPES = 12;
        public static int EventRarity(int ev)
        {
            switch (ev)
            {
                case 0: case 1: case 2: return 0;      // 金が多い・水が多い・石炭の大鉱脈
                case 3: case 4: case 5: return 1;      // 宝箱が多い・青緑の結晶の洞窟・相場の良い鉱石が多い
                case 6: case 7: return 2;              // 隠し宝物庫・銀の地底湖
                case 8: case 9: return 3;              // 結晶の大空洞・流れ星の穴
                case 10: case 11: return 4;            // 虹色の鉱脈・ハンターの巣
            }
            return 0;
        }

        // ---- 縛り（重さ 0 軽い・1 中くらい・2 重い）----
        public const int RESTRICTION_TYPES = 12;
        public const int R_TIMER = 0, R_LAMP_HALF = 1, R_PACK_SMALL = 2, R_NO_FOOD = 3,
                         R_MORE_ENEMIES = 4, R_NO_TORCH = 5, R_NO_MAP = 6, R_NO_WHISTLE = 7, R_ONE_MODULE = 8,
                         R_NO_REVIVE = 9, R_FAST_NUSHI = 10, R_QUIET_NUSHI = 11;
        public static int RestrictionWeight(int r) { return r <= R_NO_FOOD ? 0 : r <= R_ONE_MODULE ? 1 : 2; }

        static int Next(int[] rng) { return MineGen.Next(rng); }

        /// <summary>レア度ごとのイベントの数と、その中の k 番目のイベント。</summary>
        public static int EventsInRarity(int rar) { return rar <= 1 ? 3 : 2; }
        public static int EventAt(int rar, int k)
        {
            switch (rar) { case 0: return k; case 1: return 3 + k; case 2: return 6 + k; case 3: return 8 + k; }
            return 10 + k;
        }

        /// <summary>レア度 rar が選ばれる重み（下ほど出やすく、ランクが上がると上のレア度の重みが増える）。</summary>
        public static int RarityWeight(int rar, int rank)
        {
            int b;
            switch (rar) { case 0: b = 60; break; case 1: b = 25; break; case 2: b = 10; break; case 3: b = 4; break; default: b = 1; break; }
            return b * (10 + rank * 3 * rar) / 10;
        }

        /// <summary>
        /// その回のイベントを outEvents に書く（数を返す）。レア度の上限はランク − 1（★1 はコモンだけ）。
        /// ハンターの巣（11）は ★5 だけ。同じ種（seed）なら全員同じ結果。
        /// </summary>
        public static int DrawEvents(int seed, int rank, int[] outEvents)
        {
            int[] rng = new int[1]; MineGen.Seed(rng, seed * 7 + 11);
            int n = EventCount(rank), got = 0, guard = 0;
            int maxR = rank - 1; if (maxR > 4) maxR = 4; if (maxR < 0) maxR = 0;
            int total = 0;
            for (int r = 0; r <= maxR; r++) total += RarityWeight(r, rank);
            while (got < n && guard++ < 200)
            {
                int roll = Next(rng) % total, rar = 0, acc = 0;
                for (int r = 0; r <= maxR; r++) { acc += RarityWeight(r, rank); if (roll < acc) { rar = r; break; } }
                int pick = EventAt(rar, Next(rng) % EventsInRarity(rar));
                if (pick == 11 && rank < 5) continue;
                bool dup = false;
                for (int i = 0; i < got; i++) if (outEvents[i] == pick) dup = true;
                if (dup) continue;
                outEvents[got++] = pick;
            }
            return got;
        }

        /// <summary>その回の縛りを out に書く（数を返す）。重いものを先に決め、残りは軽い・中くらいから。重なりなし。</summary>
        public static int DrawRestrictions(int seed, int rank, int[] outR)
        {
            int[] rng = new int[1]; MineGen.Seed(rng, seed * 13 + 5);
            int n = RestrictionCount(rank), heavy = HeavyRestrictionCount(rank), got = 0, guard = 0;
            while (got < n && guard++ < 500)
            {
                int pick = Next(rng) % RESTRICTION_TYPES;
                if (pick == R_NO_MAP) continue;   // 地図はまだ無いので、効き目の無い縛りは引かない
                int w = RestrictionWeight(pick);
                if (got < heavy) { if (w != 2) continue; }
                else if (w == 2) continue;
                bool dup = false;
                for (int i = 0; i < got; i++) if (outR[i] == pick) dup = true;
                if (dup) continue;
                outR[got++] = pick;
            }
            return got;
        }

        public static bool Has(int[] list, int count, int value)
        {
            for (int i = 0; i < count; i++) if (list[i] == value) return true;
            return false;
        }

        // ---- 施設の強化（拠点レベルが上がる。上ほど高い）----
        public const int FACILITIES = 6, FACILITY_MAX = 8;
        public const int F_SHOP = 0, F_STORAGE = 1, F_WORKSHOP = 2, F_ELEVATOR = 3, F_INFIRMARY = 4, F_LOOKOUT = 5;

        /// <summary>施設を level から level+1 に上げるお金。</summary>
        public static int FacilityMoney(int level) { return 450 * level * level; }

        /// <summary>施設の強化に要る鉱石（上のレベルほど深い層の鉱石）。</summary>
        public static int FacilityOre(int level)
        {
            if (level <= 1) return MineGen.COPPER;
            if (level <= 3) return MineGen.SILVER;
            if (level <= 5) return MineGen.GOLD;
            return MineGen.DIAMOND;
        }
        public static int FacilityOreCount(int level) { return 4 + level * 2; }

        // ---- 持ち帰り ----
        /// <summary>生還したときの売上（売値の合計 × ランクの倍率）。</summary>
        public static int Payout(int priceSum, int rank) { return (int)(priceSum * RewardMul(rank) + 0.5f); }

        /// <summary>欲張りの割合（生還ボーナス）：バックパックの埋まり具合の 2 乗 × 30%。満杯で帰るほど得、倒れたら全部失う。</summary>
        public static float GreedRate(int used, int total) { if (total <= 0) return 0f; float f = used / (float)total; if (f > 1f) f = 1f; return 0.3f * f * f; }
    }
}
