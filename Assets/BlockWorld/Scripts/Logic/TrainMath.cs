namespace BlockWorld
{
    /// <summary>
    /// みんなで乗る出動トロッコ（設計書「1. ゲームの流れ」の出動）。Static only (UdonSharp-safe)。
    ///
    /// 流れ：乗り込み（BOARDING）→ 隊長がレバーを引く → 出発の秒読み（COUNTDOWN、鐘が鳴り柵が閉まる）
    ///      → 走る（RIDE：ゆっくり走り出し、坑道へ下っていく）→ 着いた（ARRIVED：鉱山へ）
    /// 走る位置は「出発した時刻からの秒」だけで決まるので、全員の手元で同じ動きになる（位置は送らない）。
    /// 道はいくつかの点を結んだ折れ線（ローカル座標）。速さは加速 → 一定 → 着く前に減速。
    /// </summary>
    public class TrainMath : UdonSharp.UdonSharpBehaviour
    {
        public const int SEATS = 6;   // 最大 6 人（3 両に 2 席ずつ）
        public const int STATE_BOARDING = 0, STATE_COUNTDOWN = 1, STATE_RIDE = 2, STATE_ARRIVED = 3;
        public const float COUNTDOWN = 10f;
        public const float ACCEL = 1.2f, VMAX = 7f, DECEL = 2.0f;

        /// <summary>隊長＝いちばん前の席に座っている人の席番号（誰もいなければ -1）。riders[i] は席 i の人の番号（-1 = 空き）。</summary>
        public static int LeaderSeat(int[] riders)
        {
            for (int i = 0; i < riders.Length; i++) if (riders[i] >= 0) return i;
            return -1;
        }

        public static int RiderCount(int[] riders)
        {
            int n = 0;
            for (int i = 0; i < riders.Length; i++) if (riders[i] >= 0) n++;
            return n;
        }

        /// <summary>出発できるか：1 人以上乗っていて、選んだランクが隊長の拠点レベルで選べる。</summary>
        public static bool CanDepart(int riderCount, int leaderBaseLevel, int rank)
        {
            return riderCount > 0 && rank >= 1 && rank <= RunRules.MaxRank(leaderBaseLevel);
        }

        /// <summary>秒読みの残り（整数の秒、鐘と表示用）。</summary>
        public static int CountdownLeft(float sinceStart)
        {
            float r = COUNTDOWN - sinceStart;
            if (r <= 0f) return 0;
            int c = (int)r;
            return c < r ? c + 1 : c;   // 切り上げ（10.0 秒なら 10）
        }

        /// <summary>柵の閉まり具合（0 開き〜1 閉じ）。秒読みの最後の 3 秒で閉まる。</summary>
        public static float GateClose(float sinceStart)
        {
            float t = (sinceStart - (COUNTDOWN - 3f)) / 1.2f;
            return t < 0f ? 0f : t > 1f ? 1f : t;
        }

        /// <summary>信号の色（0 赤：乗り込み中、1 黄：秒読み、2 緑：出発）。</summary>
        public static int Signal(int state, float sinceStart)
        {
            if (state == STATE_BOARDING) return 0;
            if (state == STATE_COUNTDOWN) return sinceStart >= COUNTDOWN - 3f ? 2 : 1;
            return 2;
        }

        /// <summary>折れ線の長さ。</summary>
        public static float PathLength(float[] px, float[] py, float[] pz, int n)
        {
            float L = 0f;
            for (int i = 1; i < n; i++)
            {
                float dx = px[i] - px[i - 1], dy = py[i] - py[i - 1], dz = pz[i] - pz[i - 1];
                L += UnityEngine.Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
            }
            return L;
        }

        /// <summary>走り出してから t 秒で進んだ道のり（加速 → 一定 → 減速して L で止まる）。</summary>
        public static float DistanceAt(float t, float L)
        {
            if (t <= 0f) return 0f;
            float ta = VMAX / ACCEL, da = 0.5f * ACCEL * ta * ta;          // 加速しきるまで
            float td = VMAX / DECEL, dd = 0.5f * DECEL * td * td;          // 止まるまで
            if (da + dd > L)
            {
                // 短い道：最高速まで行かずに減速へ
                float v = UnityEngine.Mathf.Sqrt(2f * L * ACCEL * DECEL / (ACCEL + DECEL));
                ta = v / ACCEL; da = 0.5f * ACCEL * ta * ta; td = v / DECEL;
                if (t <= ta) return 0.5f * ACCEL * t * t;
                float u = t - ta; if (u >= td) return L;
                return da + v * u - 0.5f * DECEL * u * u;
            }
            if (t <= ta) return 0.5f * ACCEL * t * t;
            float tc = (L - da - dd) / VMAX;
            if (t <= ta + tc) return da + VMAX * (t - ta);
            float w = t - ta - tc; if (w >= td) return L;
            return da + VMAX * tc + VMAX * w - 0.5f * DECEL * w * w;
        }

        /// <summary>道のり L を走り切る秒。</summary>
        public static float RideSeconds(float L)
        {
            float ta = VMAX / ACCEL, da = 0.5f * ACCEL * ta * ta, td = VMAX / DECEL, dd = 0.5f * DECEL * td * td;
            if (da + dd > L)
            {
                float v = UnityEngine.Mathf.Sqrt(2f * L * ACCEL * DECEL / (ACCEL + DECEL));
                return v / ACCEL + v / DECEL;
            }
            return ta + (L - da - dd) / VMAX + td;
        }

        /// <summary>道のり d の位置と向き（進む向き）を out6 に書く：x, y, z, dx, dy, dz（向きは長さ 1）。</summary>
        public static void PointAt(float[] px, float[] py, float[] pz, int n, float d, float[] out6)
        {
            float acc = 0f;
            for (int i = 1; i < n; i++)
            {
                float dx = px[i] - px[i - 1], dy = py[i] - py[i - 1], dz = pz[i] - pz[i - 1];
                float seg = UnityEngine.Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
                if (seg <= 0f) continue;
                if (d <= acc + seg || i == n - 1)
                {
                    float t = (d - acc) / seg; if (t < 0f) t = 0f; if (t > 1f) t = 1f;
                    out6[0] = px[i - 1] + dx * t; out6[1] = py[i - 1] + dy * t; out6[2] = pz[i - 1] + dz * t;
                    out6[3] = dx / seg; out6[4] = dy / seg; out6[5] = dz / seg;
                    return;
                }
                acc += seg;
            }
            out6[0] = px[0]; out6[1] = py[0]; out6[2] = pz[0]; out6[3] = 0f; out6[4] = 0f; out6[5] = 1f;
        }

        /// <summary>レールの継ぎ目の揺れ（上下 cm 程度）。速いほど細かく強い。</summary>
        public static float Rattle(float d, float speedFactor)
        {
            float k = UnityEngine.Mathf.Sin(d * 6.2831853f / 1.0f) * 0.012f + UnityEngine.Mathf.Sin(d * 6.2831853f / 0.37f) * 0.006f;
            return k * speedFactor;
        }
    }
}
