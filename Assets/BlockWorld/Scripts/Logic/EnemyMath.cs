using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 敵とハンターの数値と、出る場所の決め方（設計書「3. 敵」）。Static only (UdonSharp-safe)。
    ///   普通の敵：鉱山全体で同時に 8 体まで。種類ごとに出る層が決まっている。
    ///   ハンター：毎回 1 体だけ。倒せない。音（掘る・走る）で気づき、走れば少しずつ離せる。見失って一定時間で追うのをやめる。
    /// 出る場所は鉱山の種で決まる（全員同じ）。動きはマスター（EnemyManager の持ち主）が決めて同期する。
    /// </summary>
    public class EnemyMath : UdonSharp.UdonSharpBehaviour
    {
        public const int NUSHI = 0, GUARDIAN = 1, SPIDER = 2, SLUG = 3, TICK = 4, LAMP = 5;
        public const int FIREFLY = 6, MIMIC = 7, GRABBER = 8;   // 火虫（光に集まる）・ニセ鉱石（鉱石のふり）・天井つかみ（落ちてつかむ）
        public const int BEHEMOTH = 9, MAW = 10;                 // ★6 侵食だけ：侵食の巨獣（遅く重い）・侵食の顎（速い）
        public const int TYPES = 11;
        public const int MAX_NORMAL = 16;   // 鉱山が広くなったので 16 体まで
        public const int SLOTS = MAX_NORMAL + 1;        // 0 番はハンター

        // 状態
        public const int S_NONE = 0, S_WANDER = 1, S_CHASE = 2, S_ATTACK = 3, S_DEAD = 4, S_NOTICE = 5, S_HIT = 6, S_STAGGER = 7;

        // アニメーションのクリップ（tools/blockbench/anims.py の CLIP_NAMES と同じ順）
        public const int A_IDLE = 0, A_WALK = 1, A_RUN = 2, A_ATTACK = 3, A_HIT = 4, A_DEATH = 5, A_NOTICE = 6, A_STAGGER = 7;
        public const int CLIPS = 8;

        public static string ClipName(int c)
        {
            switch (c) { case A_WALK: return "walk"; case A_RUN: return "run"; case A_ATTACK: return "attack"; case A_HIT: return "hit"; case A_DEATH: return "death"; case A_NOTICE: return "notice"; case A_STAGGER: return "stagger"; }
            return "idle";
        }

        /// <summary>状態と動く速さ（ブロック/秒）から、くり返すクリップ（待機・歩く・走る）。走るのは追っているときだけ。</summary>
        public static int LoopClip(int state, float speed)
        {
            if (speed < 0.25f) return A_IDLE;
            return state == S_CHASE && speed > 1.2f ? A_RUN : A_WALK;
        }

        /// <summary>足が滑らない再生の速さ：1 周で stride ブロック進むクリップを、speed で動くときの倍率（0.5〜2.5）。</summary>
        public static float PlayRate(float speed, float length, float stride)
        {
            if (stride <= 0f || length <= 0f) return 1f;
            float r = speed * length / stride;
            return r < 0.5f ? 0.5f : r > 2.5f ? 2.5f : r;
        }

        /// <summary>状態に入ったときに 1 回だけ流すクリップ（-1 = 無し）。</summary>
        public static int OneShotClip(int state)
        {
            switch (state) { case S_ATTACK: return A_ATTACK; case S_HIT: return A_HIT; case S_DEAD: return A_DEATH; case S_NOTICE: return A_NOTICE; case S_STAGGER: return A_STAGGER; }
            return -1;
        }

        /// <summary>攻撃を始める距離（持ち主が決める）。一撃は溜めのあとなので、離れれば避けられる。</summary>
        public static float AttackStartRange(int t) { return t == BEHEMOTH ? 3.0f : t == MAW ? 2.0f : t == NUSHI ? 2.8f : t == GUARDIAN ? 2.0f : t == SLUG ? 1.3f : 1.6f; }

        /// <summary>一撃が届く距離（踏み込み・飛びかかり・銛の長さの分だけ始める距離より長い）。</summary>
        public static float HitRange(int t) { return t == BEHEMOTH ? 3.8f : t == MAW ? 2.6f : t == NUSHI ? 3.6f : t == GUARDIAN ? 2.6f : t == SLUG ? 1.8f : 2.1f; }

        /// <summary>一撃が届く前の向きの広さ（向きと相手への方向の内積の下限）。ハンターの銛は広く薙ぐ。</summary>
        public static float HitArc(int t) { return t == NUSHI ? 0.2f : t == GUARDIAN ? 0.3f : 0.45f; }

        /// <summary>yaw（度）の敵の前（モデルの前は -z）。</summary>
        public static Vector3 Forward(float yawDeg)
        {
            float r = yawDeg * Mathf.Deg2Rad;
            return new Vector3(-Mathf.Sin(r), 0f, -Mathf.Cos(r));
        }

        /// <summary>一撃の瞬間に、敵（位置 e・向き yaw）の前の届く所に p がいるか（ブロック単位）。上下は 2.2 まで。</summary>
        public static bool InStrike(int t, Vector3 e, float yawDeg, Vector3 p)
        {
            if (Mathf.Abs(p.y - e.y) > (t == NUSHI ? 3.2f : 2.2f)) return false;
            Vector3 d = new Vector3(p.x - e.x, 0f, p.z - e.z);
            float dist = d.magnitude;
            if (dist > HitRange(t)) return false;
            if (dist < 0.6f) return true;   // 足元
            return Vector3.Dot(Forward(yawDeg), d / dist) >= HitArc(t);
        }

        /// <summary>近づいてから一撃までの溜め（秒。anims.py の攻撃クリップの一撃の時刻と同じ）。この間に離れれば当たらない。</summary>
        public static float WindupSeconds(int t)
        {
            switch (t) { case NUSHI: return 0.95f; case GUARDIAN: return 0.8f; case SLUG: return 0.7f; case LAMP: return 0.6f; case MIMIC: return 0.6f; case FIREFLY: return 0.6f; case GRABBER: return 0.6f; case BEHEMOTH: return 0.55f; case MAW: return 0.8f; }
            return 0.55f;
        }

        /// <summary>のけぞる時間（普通の敵が叩かれたとき。その間は動かない）。</summary>
        public const float HIT_STUN = 0.35f;
        /// <summary>ハンターが吼えて止まる時間（気づいてから追い始めるまで）。</summary>
        public const float NOTICE_SECONDS = 1.7f;

        public static string ModelName(int t)
        {
            switch (t) { case NUSHI: return "nushi"; case GUARDIAN: return "crystal_guardian"; case SPIDER: return "nest_spider"; case SLUG: return "lava_slug"; case TICK: return "moss_tick";
                case FIREFLY: return "ember_fly"; case MIMIC: return "ore_mimic"; case GRABBER: return "ceiling_grabber";
                case BEHEMOTH: return "corrupt_behemoth"; case MAW: return "corrupt_maw"; }
            return "lamp_eater";
        }

        public static string Name(int t)
        {
            switch (t) { case NUSHI: return "坑道のハンター"; case GUARDIAN: return "結晶の番人"; case SPIDER: return "巣グモ"; case SLUG: return "溶岩ナメクジ"; case TICK: return "苔ダニ";
                case FIREFLY: return "火虫"; case MIMIC: return "ニセ鉱石"; case GRABBER: return "天井つかみ";
                case BEHEMOTH: return "侵食の巨獣"; case MAW: return "侵食の顎"; }
            return "灯り食い";
        }

        /// <summary>体力（ハンターは倒せない = -1）。ツルハシは 2、剣は WeaponMath.Damage。どれも硬く、倒すのに時間がかかる。</summary>
        public static int Hp(int t)
        {
            switch (t) { case NUSHI: return -1; case GUARDIAN: return 80; case SPIDER: return 16; case SLUG: return 30; case TICK: return 22; case FIREFLY: return 4; case MIMIC: return 34; case GRABBER: return 20; case BEHEMOTH: return 120; case MAW: return 30; }
            return 6;
        }

        /// <summary>1 回の攻撃のダメージ（ハンターは一撃で倒れる）。灯り食いはダメージなし（ランプを暗くする）。
        /// 倒せるが割に合わない：2〜3 発で倒れる強さ・硬い体・落とす物は少ない。避けて掘るのが得策。</summary>
        public static float Damage(int t)
        {
            switch (t) { case NUSHI: return 999f; case GUARDIAN: return 70f; case SPIDER: return 35f; case SLUG: return 34f; case TICK: return 40f; case FIREFLY: return 10f; case MIMIC: return 45f; case GRABBER: return 7f; case BEHEMOTH: return 65f; case MAW: return 38f; }
            return 0f;
        }

        public static float AttackCooldown(int t) { return t == GUARDIAN ? 2.0f : t == SLUG ? 1.6f : 1.2f; }

        /// <summary>歩き回る速さと追う速さ（m/秒）。プレイヤーは歩き 2、走り 4。</summary>
        public static float WanderSpeed(int t) { return t == BEHEMOTH ? 0.6f : t == MIMIC || t == GRABBER ? 0f : t == SLUG ? 0.5f : t == LAMP || t == FIREFLY ? 1.4f : 0.9f; }
        public static float ChaseSpeed(int t)
        {
            switch (t) { case GUARDIAN: return 1.8f; case SPIDER: return 3.0f; case SLUG: return 0.9f; case TICK: return 2.6f; case LAMP: return 3.4f; case FIREFLY: return 3.0f; case MIMIC: return 2.6f; case GRABBER: return 9f; case BEHEMOTH: return 1.7f; case MAW: return 3.8f; }
            return 2f;
        }

        /// <summary>気づく距離（ブロック）。</summary>
        public static float SenseRange(int t) { return t == BEHEMOTH ? 9f : t == MAW ? 11f : t == MIMIC ? 2.2f : t == GRABBER ? 1.5f : t == GUARDIAN ? 6f : t == SLUG ? 5f : t == LAMP ? 10f : t == FIREFLY ? 7f : 8f; }

        /// <summary>空を飛ぶか（灯り食い）。飛ぶ物は落ちず、段差も気にしない。</summary>
        public static bool Flies(int t) { return t == LAMP || t == FIREFLY || t == GRABBER; }

        // ---- ハンター（設計書「坑道のハンター」と「4. ハンターの強さ」）----
        public static float NushiChaseSpeed(int rank, bool fast)
        {
            float v = rank >= 6 ? 4.3f : 3.2f + 0.15f * (rank - 1);    // ★1 3.2 … ★5 3.8（走り 4 より少し遅い）／★6 の上位ハンターは走りより速い（煙玉・ひるみで逃げる）
            if (fast) v += 0.5f;                    // 縛り「ハンターが速い」：満杯のバックパックだと離せない
            return v;
        }
        public static float NushiWanderSpeed() { return 1.0f; }
        /// <summary>見失ってから追うのをやめるまでの秒（★1〜2 は早く諦める、★3 からは長い）。</summary>
        public static float NushiForgetSeconds(int rank) { return rank <= 2 ? 14f : rank >= 6 ? 50f : 30f; }
        /// <summary>道をふさぐブロックを壊す間隔（★4 から速い）。</summary>
        public static float NushiBreakSeconds(int rank) { return rank >= 6 ? 0.3f : rank >= 4 ? 0.6f : 1.2f; }

        public const int NOISE_WALK = 0, NOISE_RUN = 1, NOISE_DIG = 2, NOISE_BLAST = 3;
        /// <summary>音が届く距離（ブロック）。★5 は 1.4 倍敏感。</summary>
        public static float NoiseRadius(int kind, int rank)
        {
            float r = kind == NOISE_BLAST ? 30f : kind == NOISE_DIG ? 12f : kind == NOISE_RUN ? 7f : 2.5f;
            if (rank >= 6) r *= 1.8f; else if (rank >= 5) r *= 1.4f;
            return r;
        }

        /// <summary>前触れ（うなり声・揺れ・壁越しの結晶）が分かる距離。縛り「前触れが小さい」で半分、見張り台のレベルで伸びる。</summary>
        public static float WarnRadius(bool quiet, int lookoutLevel)
        {
            float r = 24f + (lookoutLevel > 1 ? (lookoutLevel - 1) * 4f : 0f);
            return quiet ? r * 0.5f : r;
        }

        // ---- 出る場所 ----
        /// <summary>普通の敵の数（★1 で 10、ランクごとに +2。縛り「敵が 1.5 倍」）。同時に MAX_NORMAL まで。</summary>
        public static int NormalCount(int rank, bool more)
        {
            int n = (4 + rank) * 2;   // 広い鉱山：★1 で 10 体、★3 で 14 体
            if (more) n = n * 3 / 2;
            return n > MAX_NORMAL ? MAX_NORMAL : n;
        }

        public static int MinLayer(int t) { switch (t) { case SPIDER: return 1; case SLUG: return 2; case GUARDIAN: return 3; case MIMIC: return 1; case GRABBER: return 1; } return 0; }
        public static int MaxLayer(int t) { switch (t) { case LAMP: return 1; case SPIDER: return 2; case SLUG: return 2; case FIREFLY: return 2; } return 3; }

        /// <summary>倒したときに出る鉱石（0 なら無し）。</summary>
        public static int Drop(int t, int roll100)
        {
            if (t == TICK) return roll100 < 20 ? MineGen.COPPER : 0;
            if (t == SLUG) return roll100 < 30 ? MineGen.IRON : 0;
            if (t == SPIDER) return roll100 < 15 ? MineGen.SILVER : 0;
            if (t == GUARDIAN) return roll100 < 40 ? MineGen.TEAL : 0;
            if (t == MIMIC) return MineGen.GOLD;                       // ニセ鉱石は倒せば本物の金
            if (t == GRABBER) return roll100 < 30 ? MineGen.SILVER : 0;
            if (t == BEHEMOTH) return roll100 < 15 ? MineGen.TEAL : 0;
            if (t == MAW) return roll100 < 10 ? MineGen.RED : 0;
            return 0;
        }

        /// <summary>
        /// その回の敵の出る場所を決める（out に (種類, x, y, z) を 4 つずつ、数を返す。0 番は必ずハンター）。
        /// 巣グモはクモの巣窟・巣だまりの近くを優先、ハンターは入口から遠い深い所。
        /// </summary>
        public static int PlanSpawns(byte[] b, int seed, int rank, bool more, int[] centers, int[] outPlan)
        {
            int[] rng = new int[1];
            MineGen.Seed(rng, seed * 31 + 7);
            int[] p = new int[3];
            int n = 0;
            // ハンターの巣のイベント：寝床で眠っている
            int ncs = centers != null ? centers[MineDeco.MAX_CENTERS * 4] : 0;
            for (int i = 0; i < ncs; i++)
                if (centers[i * 4] == MineDeco.ST_NUSHI_DEN) { p[0] = centers[i * 4 + 1]; p[1] = centers[i * 4 + 2]; p[2] = centers[i * 4 + 3]; n = Put(outPlan, n, NUSHI, p); break; }
            // ハンター：入口から横に 20 ブロック以上、地底湖より深い所
            for (int t = 0; t < 60 && n == 0; t++)
            {
                if (!MineDeco.FindFloor(b, rng, 1 + MineGen.Range(rng, 3), p)) continue;
                int dx = p[0] - MineGen.ENTRY_X, dz = p[2] - MineGen.ENTRY_Z;
                if (dx * dx + dz * dz < 400 && t < 50) continue;
                if (!Roomy(b, p[0], p[1], p[2])) continue;
                n = Put(outPlan, n, NUSHI, p); break;
            }
            if (n == 0) { outPlan[0] = NUSHI; outPlan[1] = MineGen.ENTRY_X; outPlan[2] = 8; outPlan[3] = MineGen.ENTRY_Z; n = 1; }
            int want = NormalCount(rank, more);
            bool corrupt = MineBiome.Of(seed, rank) == MineBiome.CORRUPT;
            // 巣グモ：巣窟・巣だまりから
            int nc = centers != null ? centers[MineDeco.MAX_CENTERS * 4] : 0;
            for (int i = 0; i < nc && n - 1 < want; i++)
            {
                int st = centers[i * 4];
                if (st != MineDeco.ST_SPIDER_NEST && st != MineDeco.ST_WEBS) continue;
                p[0] = centers[i * 4 + 1]; p[1] = centers[i * 4 + 2]; p[2] = centers[i * 4 + 3];
                int k = st == MineDeco.ST_SPIDER_NEST ? 3 : 1;
                for (int j = 0; j < k && n - 1 < want; j++)
                {
                    int x = p[0] + MineGen.Range(rng, 7) - 3, z = p[2] + MineGen.Range(rng, 7) - 3;
                    int y = p[1];
                    if (!MineGen.Inside(x, y, z) || b[MineGen.Index(x, y, z)] != MineGen.AIR) continue;
                    int[] q = new int[3]; q[0] = x; q[1] = y; q[2] = z;
                    n = Put(outPlan, n, SPIDER, q);
                }
            }
            for (int t = 0; t < 120 && n - 1 < want; t++)
            {
                int type = 1 + MineGen.Range(rng, BEHEMOTH - 1);   // 侵食の 2 種は侵食の鉱山だけ
                if (corrupt && MineGen.Range(rng, 100) < 60) type = MineGen.Range(rng, 3) == 0 ? BEHEMOTH : MAW;
                if (type == GUARDIAN && MineGen.Range(rng, 3) != 0) continue;   // 番人は少なめ
                int layer = MinLayer(type) + MineGen.Range(rng, MaxLayer(type) - MinLayer(type) + 1);
                if (!MineDeco.FindFloor(b, rng, layer, p)) continue;
                int dx = p[0] - MineGen.ENTRY_X, dz = p[2] - MineGen.ENTRY_Z;
                if (dx * dx + dz * dz < 100 && p[1] > MineGen.SY - 24) continue;   // 入口のそばには出さない
                if (type == GRABBER)
                {
                    // 天井つかみ：高い天井（床から 4〜9 ブロック）の真下にはりつく
                    int c = p[1];
                    while (c < p[1] + 10 && MineGen.Inside(p[0], c, p[2]) && b[MineGen.Index(p[0], c, p[2])] == MineGen.AIR) c++;
                    if (c - p[1] < 4 || c - p[1] >= 10) continue;
                    p[1] = c - 1;
                }
                else if (Flies(type)) p[1] += 1;
                n = Put(outPlan, n, type, p);
            }
            return n;
        }

        static int Put(int[] o, int n, int type, int[] p)
        {
            // 入口の大階段の上とそのすぐ横には出さない（帰り道で待ち伏せにならないように）
            if (MineDeco.OnStairs(p[0], p[1], p[2]) || MineDeco.OnStairs(p[0] + 2, p[1], p[2]) || MineDeco.OnStairs(p[0] - 2, p[1], p[2])
                || MineDeco.OnStairs(p[0], p[1], p[2] + 2) || MineDeco.OnStairs(p[0], p[1], p[2] - 2)) return n;
            o[n * 4] = type; o[n * 4 + 1] = p[0]; o[n * 4 + 2] = p[1]; o[n * 4 + 3] = p[2];
            return n + 1;
        }

        /// <summary>背の高い敵が立てるか（頭の上に 3 ブロック空き）。</summary>
        static bool Roomy(byte[] b, int x, int y, int z)
        {
            for (int k = 0; k < 3; k++) if (!MineGen.Inside(x, y + k, z) || b[MineGen.Index(x, y + k, z)] != MineGen.AIR) return false;
            return true;
        }

        // ---- 歩き方（ブロックの上を進む）----
        /// <summary>
        /// 位置 pos（ブロック単位）から向き dir（水平・長さ 1）へ step 進めるかを見て、進んだ後の高さを返す。
        /// 1 段なら登る、足元が空なら 1 段下りる。進めなければ -999。height は体の高さ（ブロック）。
        /// </summary>
        public static float StepHeight(byte[] b, float px, float py, float pz, float nx, float nz, int height)
        {
            int x = Mathf.FloorToInt(nx), z = Mathf.FloorToInt(nz), y = Mathf.FloorToInt(py + 0.01f);
            if (Free(b, x, y, z, height))
            {
                if (!Free(b, x, y - 1, z, 1)) return y;            // 平ら
                if (!Free(b, x, y - 2, z, 1)) return y - 1;        // 1 段下り
                return y - 1;                                      // もっと下は落ちる（次の歩みでまた下りる）
            }
            if (Free(b, x, y + 1, z, height)) return y + 1;        // 1 段登る
            return -999f;
        }

        public static bool Free(byte[] b, int x, int y, int z, int height)
        {
            for (int k = 0; k < height; k++)
            {
                if (!MineGen.Inside(x, y + k, z)) return false;
                if (b[MineGen.Index(x, y + k, z)] != MineGen.AIR) return false;
            }
            return true;
        }

        public static int BodyHeight(int t) { return t == NUSHI || t == BEHEMOTH ? 3 : t == MAW ? 2 : t == GUARDIAN ? 3 : t == LAMP ? 1 : 1; }
    }
}
