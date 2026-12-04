namespace BlockWorld
{
    /// <summary>
    /// 帰還の山場（ノルマ達成のあと）。場所と種から決まる値だけを使うので、隊の全員で同じになる。
    ///   ・ノルマ達成で帰還できる。帰りのトロッコまで歩いて行き、乗ってから上がるまで待つ（荷物が重いほど長い）
    ///   ・★2 からは、浅い層でトロッコが壊れて帰還地点が動くことがある
    ///   ・乗っている間にエレベーターが故障することがある（直るまでそばで待つ）
    ///   ・待つ間に、もう一度触ると鉱石を全部捨ててすぐ上がれる（最後の選択）
    ///   ・達成してから粘るほど帰還のボーナスが増える／全員が生きて帰ると協力ボーナス
    /// </summary>
    public class EscapeMath : UdonSharp.UdonSharpBehaviour
    {
        public const float RIDE_BASE = 4f, RIDE_FULL = 8f;     // 空で 4 秒、満杯で 12 秒
        public const float REPAIR_SECONDS = 7f;                // エレベーターの故障を直す時間
        public const float RIDE_RADIUS = 3.5f;                 // これより離れると上がるのをやめる
        public const float PRESSURE_EVERY = 18f;               // 達成後、この秒ごとに敵が音を聞きつける
        public const float DELAY_MAX = 0.4f, DELAY_FULL_SEC = 480f;   // 粘ると最大 +40%（8 分で）
        public const float COOP_RATE = 0.15f;                  // 全員帰還：その回に稼いだ分の 15%

        /// <summary>乗ってから上がるまでの秒（バックパックの埋まり具合 0..1）。</summary>
        public static float RideSeconds(float fill)
        {
            if (fill < 0f) fill = 0f; if (fill > 1f) fill = 1f;
            return RIDE_BASE + RIDE_FULL * fill;
        }

        /// <summary>粘りのボーナスの割合（達成からの秒）。</summary>
        public static float DelayBonus(float secondsSinceQuota)
        {
            if (secondsSinceQuota <= 0f) return 0f;
            float t = secondsSinceQuota / DELAY_FULL_SEC; if (t > 1f) t = 1f;
            return DELAY_MAX * t;
        }

        /// <summary>帰りのトロッコが壊れて帰還地点が動くか（★2 から。その回の種で決まる）。</summary>
        public static bool CartBreaks(int seed, int rank)
        {
            if (rank < 2) return false;
            return PropMath.Hash01(seed, rank, 7, 11, 91) < 0.3f + 0.05f * (rank - 2);
        }

        /// <summary>乗っている間にエレベーターが故障するか（人ごと・回ごと）。</summary>
        public static bool ElevatorBreaks(int seed, int playerId, int elevatorLevel)
        {
            float p = 0.3f - 0.03f * (elevatorLevel - 1); if (p < 0.08f) p = 0.08f;   // 施設のエレベーターを強化すると壊れにくい
            return PropMath.Hash01(seed, playerId, 3, 5, 92) < p;
        }
    }
}
