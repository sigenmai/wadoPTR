using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;

namespace BlockWorld
{
    /// <summary>
    /// 鉱山の敵とハンター（設計書「3. 敵」）。
    ///   出る場所：鉱山ができたら全員の手元で同じ計画（EnemyMath.PlanSpawns）を作る
    ///   動き：この物の持ち主（ふつうはマスター）だけが考え、位置・向き・状態を 4 回/秒 同期。ほかの人はなめらかに追いかけて表示
    ///   攻撃：近くにいる人の手元で当たりを判定（自分の体力だけ減らす）。叩く：持ち主へ NetHit を送り、倒れたら全員へ NetKilled
    ///   ハンター：音（掘る・走る）で気づく。前触れ（うなり・振動・壁越しの結晶の光）は各自の手元
    ///   倒れた仲間：NetDowned / NetRevived（近くで 3 秒待つと起こせる）
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class EnemyManager : UdonSharpBehaviour
    {
        public MineWorld world;
        public RunController run;
        public PlayerState state;
        public Hud hud;
        public DepartureTrain train;

        [Header("見た目のプール（種類ごとに poolStart から poolCount 個）")]
        public Transform[] bodies;
        public int[] poolStart;
        public int[] poolCount;
        [Header("動く部品（limbOwner = bodies の番号、limbKind 0 脚A・1 脚B・2 左の羽・3 右の羽・4 首）")]
        public Transform[] limbs;
        public int[] limbOwner;
        public int[] limbKind;
        public Renderer nushiXray;                              // ハンターの壁越しの結晶の光（ZTest Always）
        public AudioSource roar, hum, hitSound;
        public AudioClip dieClip;
        public AudioClip whiffClip;                             // 一撃を避けたとき（空振り。無くてもよい）

        [UdonSynced] int syncedSeed = -1;
        [UdonSynced] Vector3[] pos = new Vector3[EnemyMath.SLOTS];
        [UdonSynced] float[] yaw = new float[EnemyMath.SLOTS];
        [UdonSynced] int[] info = new int[EnemyMath.SLOTS];     // 種類 | 状態<<4 | 体力<<8（-1 の種類 = 使わない枠）

        int spawnedSeed = -1;
        int[] plan;
        int[] view;                 // 枠 → bodies の番号（-1 = 無し）
        Vector3[] shown;            // 表示している位置（ブロック単位）
        float[] shownYaw, animPhase, cd, windup;   // windup：自分の手元の、一撃までの残り秒
        float[] bodyAmp, bodyPhase; int[] bodyState;
        // 持ち主だけ
        Vector3[] home, wanderTo;
        float[] lastHeard, nextThink, nextBreak;
        int[] target;               // 追っている人の playerId（-1 = 無し）
        float syncTimer, aiTimer;
        int[] q3;
        int lastNushiState;
        float hapticTimer, noiseTimer;
        // 倒れた仲間（playerId と倒れた時刻、最大 16）
        int[] downedId; float[] downedAt; float reviveHold; int reviveWho = -1;
        VRCPlayerApi[] players = new VRCPlayerApi[90];   // VRChat の 1 つのインスタンスの上限より多め
        float[] blindUntil;         // 煙玉で見失っている間（持ち主だけ）
        int[] viewType;             // 枠に出しているモデルの種類
        float ownerCheck;
        float staggerUntil;         // ハンターがひるんでいる間（持ち主だけ）

        void Start() { Ensure(); }

        void Ensure()
        {
            if (plan != null) return;
            plan = new int[(EnemyMath.SLOTS) * 4];
            view = new int[EnemyMath.SLOTS]; shown = new Vector3[EnemyMath.SLOTS]; shownYaw = new float[EnemyMath.SLOTS];
            animPhase = new float[EnemyMath.SLOTS]; cd = new float[EnemyMath.SLOTS]; windup = new float[EnemyMath.SLOTS];
            home = new Vector3[EnemyMath.SLOTS]; wanderTo = new Vector3[EnemyMath.SLOTS];
            lastHeard = new float[EnemyMath.SLOTS]; nextThink = new float[EnemyMath.SLOTS]; nextBreak = new float[EnemyMath.SLOTS];
            target = new int[EnemyMath.SLOTS];
            blindUntil = new float[EnemyMath.SLOTS]; viewType = new int[EnemyMath.SLOTS];
            q3 = new int[3];
            int nb = bodies != null ? bodies.Length : 0;
            bodyAmp = new float[nb]; bodyPhase = new float[nb]; bodyState = new int[nb];
            downedId = new int[16]; downedAt = new float[16];
            for (int i = 0; i < 16; i++) downedId[i] = -1;
            for (int i = 0; i < EnemyMath.SLOTS; i++) { info[i] = -1; view[i] = -1; target[i] = -1; }
            if (bodies != null) for (int i = 0; i < bodies.Length; i++) if (bodies[i] != null) bodies[i].gameObject.SetActive(false);
        }

        // その回のランク（出発のときに鉱山が覚えた物。乗り場で次の ★ を選んでも変わらない）
        int Rank() { return world != null && world.Rank() > 0 ? world.Rank() : 1; }
        public static int TypeOf(int inf) { return inf < 0 ? -1 : inf & 15; }
        public static int StateOf(int inf) { return (inf >> 4) & 15; }
        public static int HpOf(int inf) { return inf >> 8; }
        static int Pack(int t, int s, int hp) { return t | (s << 4) | ((hp < 0 ? 0 : hp) << 8); }

        // ---- 出す ----
        void Spawn()
        {
            Ensure();
            spawnedSeed = world.currentSeed;
            for (int i = 0; i < EnemyMath.SLOTS; i++) { info[i] = -1; target[i] = -1; windup[i] = 0f; cd[i] = 0f; if (view[i] >= 0 && bodies[view[i]] != null) bodies[view[i]].gameObject.SetActive(false); view[i] = -1; }
            bool more = false;   // 縛り「敵が 1.5 倍」（RunController が決める）
            if (run != null) more = run.MoreEnemies();
            int n = EnemyMath.PlanSpawns(world.Blocks(), world.currentSeed, Rank(), more, world.Centers(), plan);
            int[] used = new int[EnemyMath.TYPES];
            for (int i = 0; i < n && i < EnemyMath.SLOTS; i++)
            {
                int t = plan[i * 4];
                Vector3 p = new Vector3(plan[i * 4 + 1] + 0.5f, plan[i * 4 + 2], plan[i * 4 + 3] + 0.5f);
                pos[i] = p; shown[i] = p; home[i] = p; wanderTo[i] = p; yaw[i] = 0f; shownYaw[i] = 0f;
                info[i] = Pack(t, EnemyMath.S_WANDER, EnemyMath.Hp(t));
                lastHeard[i] = -100f;
                viewType[i] = -1;
                if (poolStart != null && used[t] < poolCount[t])
                {
                    view[i] = poolStart[t] + used[t]; used[t]++; viewType[i] = t;
                    if (bodies[view[i]] != null) bodies[view[i]].gameObject.SetActive(true);
                }
            }
            if (Networking.IsOwner(gameObject)) { syncedSeed = spawnedSeed; RequestSerialization(); }
        }

        public override void OnDeserialization()
        {
            if (world == null || syncedSeed != world.currentSeed || view == null) return;
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                // 持ち主の種類と、こちらで出しているモデルがちがえば出し直す
                int ty = TypeOf(info[i]);
                if (ty >= 0 && viewType[i] != ty) Reassign(i, ty);
                if (view[i] < 0) continue;
                int st = StateOf(info[i]);
                bool alive = info[i] >= 0 && st != EnemyMath.S_DEAD;
                if (bodies[view[i]] != null && bodies[view[i]].gameObject.activeSelf != alive) bodies[view[i]].gameObject.SetActive(alive);
            }
        }

        /// <summary>枠 i のモデルを種類 ty のプールの空いている物に替える。</summary>
        void Reassign(int i, int ty)
        {
            if (view[i] >= 0 && bodies[view[i]] != null) bodies[view[i]].gameObject.SetActive(false);
            view[i] = -1; viewType[i] = ty;
            if (poolStart == null || ty < 0 || ty >= poolStart.Length) return;
            for (int k = 0; k < poolCount[ty]; k++)
            {
                int v = poolStart[ty] + k;
                bool taken = false;
                for (int j = 0; j < EnemyMath.SLOTS; j++) if (j != i && view[j] == v) taken = true;
                if (!taken) { view[i] = v; shown[i] = pos[i]; if (bodies[v] != null) bodies[v].gameObject.SetActive(StateOf(info[i]) != EnemyMath.S_DEAD); return; }
            }
        }

        void Update()
        {
            if (world == null || !world.IsReady()) return;
            Ensure();
            if (spawnedSeed != world.currentSeed) Spawn();
            bool owner = Networking.IsOwner(gameObject);
            // 持ち主が鉱山にいない（鉱山を作っていないかもしれない）なら、鉱山にいる自分が引き受ける
            ownerCheck -= Time.deltaTime;
            if (!owner && ownerCheck <= 0f && run != null && run.InMine())
            {
                ownerCheck = 3f;
                VRCPlayerApi o = Networking.GetOwner(gameObject);
                bool ownerIn = false;
                if (o != null)
                {
                    Vector3 lpos = world.mineRoot.InverseTransformPoint(o.GetPosition());
                    ownerIn = lpos.x >= 0 && lpos.z >= 0 && lpos.x <= MineGen.SX && lpos.z <= MineGen.SZ && lpos.y >= 0 && lpos.y <= MineGen.SY;
                }
                if (!ownerIn) { Networking.SetOwner(Networking.LocalPlayer, gameObject); owner = true; }
            }
            if (!owner && syncedSeed != world.currentSeed) { Show(); LocalChecks(); return; }   // 前の回の同期はまだ使わない
            if (owner)
            {
                aiTimer += Time.deltaTime;
                if (aiTimer >= 0.1f) { Think(aiTimer); aiTimer = 0f; }
                syncTimer += Time.deltaTime;
                if (syncTimer >= 0.25f) { syncTimer = 0f; syncedSeed = spawnedSeed; RequestSerialization(); }
            }
            Show();
            LocalChecks();
        }

        // ---- 見た目（全員）----
        void Show()
        {
            float k = 1f - Mathf.Exp(-8f * Time.deltaTime);
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                int v = view[i];
                if (v < 0 || info[i] < 0 || bodies[v] == null) continue;
                int t = TypeOf(info[i]), st = StateOf(info[i]);
                Vector3 before = shown[i];
                shown[i] = Vector3.Lerp(shown[i], pos[i], k);
                shownYaw[i] = Mathf.LerpAngle(shownYaw[i], yaw[i], k);
                Transform tr = bodies[v];
                tr.localPosition = shown[i];
                tr.localRotation = Quaternion.Euler(0f, shownYaw[i], 0f);
                float speed = (shown[i] - before).magnitude / Mathf.Max(Time.deltaTime, 0.001f);
                animPhase[i] += Time.deltaTime * (2f + speed * 3f);
                bodyAmp[v] = Mathf.Clamp01(speed * 0.8f) * (st == EnemyMath.S_CHASE ? 40f : 25f);
                bodyPhase[v] = animPhase[i]; bodyState[v] = st;
                if (EnemyMath.Flies(t)) tr.localPosition = shown[i] + new Vector3(0f, Mathf.Sin(animPhase[i] * 1.7f) * 0.15f, 0f);
                else tr.localPosition = shown[i] + new Vector3(0f, Mathf.Abs(Mathf.Sin(animPhase[i] * 2f)) * bodyAmp[v] * 0.002f, 0f);   // 歩くと少し上下
            }
            if (limbs == null) return;
            for (int j = 0; j < limbs.Length; j++)
            {
                Transform l = limbs[j];
                if (l == null) continue;
                int v = limbOwner[j];
                if (v < 0 || v >= bodies.Length || !bodies[v].gameObject.activeSelf) continue;
                float ph = bodyPhase[v], amp = bodyAmp[v];
                int kind = limbKind[j];
                if (kind == 0) l.localRotation = Quaternion.Euler(Mathf.Sin(ph * 2f) * amp, 0f, 0f);
                else if (kind == 1) l.localRotation = Quaternion.Euler(-Mathf.Sin(ph * 2f) * amp, 0f, 0f);
                else if (kind == 2) l.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(ph * 9f) * 35f);
                else if (kind == 3) l.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Sin(ph * 9f) * 35f);
                else l.localRotation = Quaternion.Euler(bodyState[v] == EnemyMath.S_CHASE ? -8f : Mathf.Sin(ph * 0.5f) * 6f, Mathf.Sin(ph * 0.3f) * (bodyState[v] == EnemyMath.S_WANDER ? 20f : 0f), 0f);
            }
        }

        // ---- 自分の手元：当たり・前触れ・起こす ----
        void LocalChecks()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || run == null) return;
            bool inMine = run.InMine();
            Vector3 me = lp.GetPosition();
            float nushiDist = 9999f;
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0 || view[i] < 0) continue;
                int t = TypeOf(info[i]), st = StateOf(info[i]);
                if (st == EnemyMath.S_DEAD) { windup[i] = 0f; continue; }   // 溜めの途中で倒れたら取り消す
                Vector3 w = world.mineRoot.TransformPoint(shown[i]);
                float d = Vector3.Distance(new Vector3(w.x, 0f, w.z), new Vector3(me.x, 0f, me.z));
                float dy = Mathf.Abs(w.y - me.y);
                if (t == EnemyMath.NUSHI) nushiDist = Vector3.Distance(w, me);
                cd[i] -= Time.deltaTime;
                // 溜め：近づかれたら一撃まで少し間がある（その間に離れれば当たらない＝避けられる）
                if (windup[i] > 0f)
                {
                    windup[i] -= Time.deltaTime;
                    if (windup[i] > 0f) continue;
                    windup[i] = 0f;
                    cd[i] = EnemyMath.AttackCooldown(t);
                    if (!inMine || run.IsDowned()) continue;
                    Vector3 ml = world.mineRoot.InverseTransformPoint(me);
                    if (!EnemyMath.InStrike(t, shown[i], shownYaw[i], ml)) { if (hitSound != null && whiffClip != null) hitSound.PlayOneShot(whiffClip, 0.5f); continue; }
                    if (t == EnemyMath.NUSHI) run.Down("ハンターに捕まった！");
                    else if (t == EnemyMath.LAMP) run.DimLamp(4f);
                    else run.Hurt(EnemyMath.Damage(t), EnemyMath.Name(t) + "に襲われた！");
                    continue;
                }
                if (!inMine || run.IsDowned() || st != EnemyMath.S_CHASE || cd[i] > 0f) continue;
                if (d < EnemyMath.AttackStartRange(t) && dy < 2.2f)
                {
                    windup[i] = EnemyMath.WindupSeconds(t);
                    if (t != EnemyMath.LAMP && hud != null) hud.Message("<color=#ff6a4a>" + EnemyMath.Name(t) + "が構えた！ 離れろ！</color>", 0.8f);
                }
            }
            // ハンターの前触れ
            float warn = EnemyMath.WarnRadius(run.QuietNushi(), state != null ? state.FacilityLevel(RunRules.F_LOOKOUT) : 1);
            bool near = inMine && nushiDist < warn;
            if (nushiXray != null) nushiXray.enabled = near;
            if (hum != null)
            {
                if (near && !hum.isPlaying) hum.Play();
                if (!near && hum.isPlaying) hum.Stop();
                if (near) hum.volume = Mathf.Clamp01(1f - nushiDist / warn) * 0.9f;
            }
            if (near)
            {
                hapticTimer -= Time.deltaTime;
                if (hapticTimer <= 0f)
                {
                    float a = Mathf.Clamp01(1f - nushiDist / warn);
                    hapticTimer = 2.2f - a * 1.6f;
                    lp.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, 0.15f, 0.2f + a * 0.6f, 40f);
                    lp.PlayHapticEventInHand(VRC_Pickup.PickupHand.Right, 0.15f, 0.2f + a * 0.6f, 40f);
                }
            }
            int ns = info[0] >= 0 ? StateOf(info[0]) : 0;
            if (ns != lastNushiState)
            {
                if (ns == EnemyMath.S_CHASE && inMine && nushiDist < 48f)
                {
                    if (roar != null) roar.Play();
                    hud.Message("<color=#d070ff><size=130%>ハンターに気づかれた！</size></color>\n走って逃げろ（しゃがんで静かにしても見失う）", 3.5f);
                }
                if (ns == EnemyMath.S_WANDER && lastNushiState == EnemyMath.S_CHASE && inMine && nushiDist < 48f) hud.Message("ハンターが追うのをやめた…", 2f);
                lastNushiState = ns;
            }
            // 走る音（持ち主へ）
            noiseTimer -= Time.deltaTime;
            if (inMine && noiseTimer <= 0f && lp.GetVelocity().magnitude > 3.1f) { noiseTimer = 0.8f; Noise(me, EnemyMath.NOISE_RUN); }
            // 倒れた仲間を起こす（そばで 3 秒）
            ReviveCheck(lp, me, inMine);
        }

        // ---- 叩く ----
        /// <summary>ツルハシを振ったとき：前にいる敵に当たれば true（持ち主へ伝える）。</summary>
        public bool TryHit(Vector3 origin, Vector3 dir, float reach) { return TryHit(origin, dir, reach, WeaponMath.PICKAXE_DAMAGE, 0f); }

        /// <summary>damage：武器の強さ（WeaponMath.Damage）。stagger：ハンターをひるませる秒（金の剣から）。</summary>
        public bool TryHit(Vector3 origin, Vector3 dir, float reach, int damage, float stagger)
        {
            if (info == null || world == null || !world.IsReady()) return false;
            int best = -1; float bestT = reach;
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0 || view[i] < 0 || StateOf(info[i]) == EnemyMath.S_DEAD) continue;
                int t = TypeOf(info[i]);
                Vector3 c = world.mineRoot.TransformPoint(shown[i] + Vector3.up * (EnemyMath.BodyHeight(t) * 0.5f));
                Vector3 oc = c - origin;
                float along = Vector3.Dot(oc, dir);
                if (along < 0f || along > bestT) continue;
                float perp = (oc - dir * along).magnitude;
                if (perp < (EnemyMath.BodyHeight(t) >= 3 ? 1.0f : 0.7f)) { best = i; bestT = along; }
            }
            if (best < 0) return false;
            if (hitSound != null) { hitSound.transform.position = origin + dir * bestT; hitSound.Play(); }
            if (TypeOf(info[best]) == EnemyMath.NUSHI)
            {
                if (stagger > 0f)
                {
                    hud.Message("ハンターがひるんだ！ 今のうちに逃げろ！", 1.5f);
                    if (Networking.IsOwner(gameObject)) NetStagger(stagger); else SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetStagger), stagger);
                }
                else hud.Message("ハンターには効かない！ 逃げろ！", 1.5f);
                return true;
            }
            int pid = Networking.LocalPlayer != null ? Networking.LocalPlayer.playerId : 0;
            if (Networking.IsOwner(gameObject)) NetHit(best, pid, damage);
            else SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetHit), best, pid, damage);
            return true;
        }

        [NetworkCallable(5)]
        public void NetStagger(float seconds)
        {
            if (staggerUntil < Time.time + seconds) staggerUntil = Time.time + seconds;
        }

        [NetworkCallable(20)]
        public void NetHit(int slot, int playerId, int damage)
        {
            if (slot < 0 || slot >= EnemyMath.SLOTS || info[slot] < 0) return;
            int t = TypeOf(info[slot]), st = StateOf(info[slot]), hp = HpOf(info[slot]);
            if (t == EnemyMath.NUSHI || st == EnemyMath.S_DEAD) return;
            hp -= Mathf.Max(1, damage);
            // 叩かれたら叩いた人を追う
            target[slot] = playerId; lastHeard[slot] = Time.time;
            if (hp <= 0)
            {
                info[slot] = Pack(t, EnemyMath.S_DEAD, 0);
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetKilled), slot, playerId);
            }
            else info[slot] = Pack(t, EnemyMath.S_CHASE, hp);
            // 少し押し返す
            RequestSerialization();
        }

        [NetworkCallable(20)]
        public void NetKilled(int slot, int playerId)
        {
            if (slot < 0 || slot >= EnemyMath.SLOTS) return;
            if (info[slot] >= 0) info[slot] = Pack(TypeOf(info[slot]), EnemyMath.S_DEAD, 0);
            if (view[slot] >= 0 && bodies[view[slot]] != null) bodies[view[slot]].gameObject.SetActive(false);
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || lp.playerId != playerId) return;
            int t = TypeOf(info[slot]);
            int ore = EnemyMath.Drop(t, (int)(Random.value * 100f));
            if (hitSound != null && dieClip != null) hitSound.PlayOneShot(dieClip);
            string msg = EnemyMath.Name(t) + "を倒した！";
            if (ore != 0 && state.AddOre(ore)) msg += "  +1 " + PlayerState.OreName(ore);
            hud.Message(msg, 2f);
        }

        // ---- 煙玉・爆薬（持ち主の手元で）----
        /// <summary>煙玉：中の敵とハンターが見失う（持ち主だけが呼ぶ）。</summary>
        public void Smoke(Vector3 worldPos, float radius)
        {
            if (info == null || world == null) return;
            Vector3 p = world.mineRoot.InverseTransformPoint(worldPos);
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0 || StateOf(info[i]) == EnemyMath.S_DEAD) continue;
                if (Vector3.Distance(pos[i], p) > radius + 4f) continue;
                target[i] = -1; lastHeard[i] = -100f; blindUntil[i] = Time.time + GadgetMath.SMOKE_SECONDS;
                info[i] = Pack(TypeOf(info[i]), EnemyMath.S_WANDER, HpOf(info[i]));
            }
            RequestSerialization();
        }

        /// <summary>爆薬：近くの敵に 3 回分のダメージ（置いた人が呼ぶ）。</summary>
        public void Blast(Vector3 worldPos, float radius)
        {
            if (info == null || world == null) return;
            int pid = Networking.LocalPlayer != null ? Networking.LocalPlayer.playerId : 0;
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0 || StateOf(info[i]) == EnemyMath.S_DEAD || TypeOf(info[i]) == EnemyMath.NUSHI) continue;
                if (Vector3.Distance(world.mineRoot.TransformPoint(shown[i]), worldPos) > radius) continue;
                if (Networking.IsOwner(gameObject)) NetHit(i, pid, 20);
                else SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetHit), i, pid, 20);
            }
        }

        // ---- 音（ハンターが気づく）----
        public void Noise(Vector3 worldPos, int kind)
        {
            if (state != null && kind != EnemyMath.NOISE_BLAST && state.HasModule(BackpackMath.MOD_SILENCER)) kind += 10;   // 防音材：音が半分の距離
            if (world == null || !world.IsReady()) return;
            world.ToBlock(worldPos, q3);
            int packed = MineWorld.Pack(Mathf.Clamp(q3[0], 0, MineGen.SX - 1), Mathf.Clamp(q3[1], 0, MineGen.SY - 1), Mathf.Clamp(q3[2], 0, MineGen.SZ - 1));
            int pid = Networking.LocalPlayer != null ? Networking.LocalPlayer.playerId : 0;
            if (Networking.IsOwner(gameObject)) NetNoise(packed, kind, pid);
            else SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetNoise), packed, kind, pid);
        }

        [NetworkCallable(10)]
        public void NetNoise(int packed, int kind, int playerId)
        {
            if (info == null || info[0] < 0) return;
            int y = packed / (MineGen.SX * MineGen.SZ), rem = packed % (MineGen.SX * MineGen.SZ);
            Vector3 p = new Vector3(rem % MineGen.SX + 0.5f, y, rem / MineGen.SX + 0.5f);
            float r = EnemyMath.NoiseRadius(kind % 10, Rank()) * (kind >= 10 ? GadgetMath.SILENCER_MUL : 1f);
            if (Vector3.Distance(p, pos[0]) > r || (blindUntil != null && Time.time < blindUntil[0])) return;
            int t = TypeOf(info[0]);
            if (StateOf(info[0]) != EnemyMath.S_CHASE) info[0] = Pack(t, EnemyMath.S_CHASE, 0);
            target[0] = playerId; lastHeard[0] = Time.time; wanderTo[0] = p;
        }

        // ---- 考える（持ち主だけ）----
        void Think(float dt)
        {
            byte[] b = world.Blocks();
            int rank = Rank();
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0) continue;
                int t = TypeOf(info[i]), st = StateOf(info[i]), hp = HpOf(info[i]);
                if (st == EnemyMath.S_DEAD) continue;
                Vector3 p = pos[i];
                // 追う相手の位置（ブロック単位）
                Vector3 goal = wanderTo[i];
                bool chasing = false;
                VRCPlayerApi tp = target[i] >= 0 ? VRCPlayerApi.GetPlayerById(target[i]) : null;
                if (t == EnemyMath.NUSHI && Time.time < staggerUntil) { info[i] = Pack(t, st, 0); continue; }   // ひるんで動けない
                if (Time.time < blindUntil[i]) { tp = null; target[i] = -1; st = EnemyMath.S_WANDER; }
                else if (t == EnemyMath.NUSHI)
                {
                    float forget = EnemyMath.NushiForgetSeconds(rank);
                    if (st == EnemyMath.S_CHASE && (tp == null || Time.time - lastHeard[i] > forget)) { st = EnemyMath.S_WANDER; target[i] = -1; tp = null; }
                    if (st == EnemyMath.S_CHASE && tp != null && IsDowned(tp.playerId)) { st = EnemyMath.S_WANDER; target[i] = -1; tp = null; }   // 倒れた人は狙わない（起こしに来た仲間まで倒さない）
                    if (st == EnemyMath.S_CHASE && tp != null)
                    {
                        Vector3 lpPos = world.mineRoot.InverseTransformPoint(tp.GetPosition());
                        // 近くに見えている間（8 ブロック）は見失わない
                        if (Vector3.Distance(lpPos, p) < 8f) lastHeard[i] = Time.time;
                        goal = lpPos; chasing = true;
                    }
                }
                else
                {
                    // 一番近い人（気づく距離の中）
                    float best = EnemyMath.SenseRange(t); tp = null;
                    VRCPlayerApi[] ps = VRCPlayerApi.GetPlayers(players);
                    int np = VRCPlayerApi.GetPlayerCount();
                    for (int k = 0; k < np && k < ps.Length; k++)
                    {
                        if (ps[k] == null) continue;
                        Vector3 lpos = world.mineRoot.InverseTransformPoint(ps[k].GetPosition());
                        if (lpos.x < 0 || lpos.z < 0 || lpos.x > MineGen.SX || lpos.z > MineGen.SZ || lpos.y < 0 || lpos.y > MineGen.SY) continue;
                        float d = Vector3.Distance(lpos, p);
                        if (d < best) { best = d; tp = ps[k]; goal = lpos; }
                    }
                    if (tp == null && target[i] >= 0 && Time.time - lastHeard[i] < 6f)
                    {
                        VRCPlayerApi tp2 = VRCPlayerApi.GetPlayerById(target[i]);
                        if (tp2 != null) { tp = tp2; goal = world.mineRoot.InverseTransformPoint(tp2.GetPosition()); }
                    }
                    chasing = tp != null;
                    st = chasing ? EnemyMath.S_CHASE : EnemyMath.S_WANDER;
                }
                if (!chasing)
                {
                    nextThink[i] -= dt;
                    if (nextThink[i] <= 0f || (new Vector2(goal.x - p.x, goal.z - p.z)).magnitude < 0.5f)
                    {
                        nextThink[i] = 3f + Random.value * 4f;
                        wanderTo[i] = home[i] + new Vector3(Random.Range(-6f, 6f), 0f, Random.Range(-6f, 6f));
                        goal = wanderTo[i];
                    }
                }
                float speed = t == EnemyMath.NUSHI ? (chasing ? EnemyMath.NushiChaseSpeed(rank, run != null && run.FastNushi()) : EnemyMath.NushiWanderSpeed())
                                                   : (chasing ? EnemyMath.ChaseSpeed(t) : EnemyMath.WanderSpeed(t));
                Vector3 to = goal - p; to.y = 0f;
                float dist = to.magnitude;
                if (dist > 0.3f)
                {
                    Vector3 dir = to / dist;
                    yaw[i] = Mathf.Atan2(-dir.x, -dir.z) * Mathf.Rad2Deg;
                    float stepLen = Mathf.Min(dist, speed * dt);
                    if (chasing && dist < EnemyMath.AttackStartRange(t) * 0.7f) stepLen = 0f;
                    Move(i, t, b, p, dir, stepLen, dt, rank);
                }
                else if (!EnemyMath.Flies(t)) Fall(i, b);
                if (EnemyMath.Flies(t) && chasing) pos[i] = new Vector3(pos[i].x, Mathf.MoveTowards(pos[i].y, goal.y + 1.4f, speed * dt), pos[i].z);
                info[i] = Pack(t, st, t == EnemyMath.NUSHI ? 0 : hp);
            }
        }

        void Move(int i, int t, byte[] b, Vector3 p, Vector3 dir, float stepLen, float dt, int rank)
        {
            if (stepLen <= 0f) return;
            int h = EnemyMath.BodyHeight(t);
            Vector3 np = p + dir * stepLen;
            if (EnemyMath.Flies(t))
            {
                if (EnemyMath.Free(b, Mathf.FloorToInt(np.x), Mathf.FloorToInt(np.y), Mathf.FloorToInt(np.z), 1)) pos[i] = np;
                return;
            }
            float ny = EnemyMath.StepHeight(b, p.x, p.y, p.z, np.x, np.z, h);
            if (ny > -900f) { pos[i] = new Vector3(np.x, ny, np.z); return; }
            // ふさがれた：ハンターは壊して進む、ほかは横へよける
            if (t == EnemyMath.NUSHI && StateOf(info[i]) == EnemyMath.S_CHASE)
            {
                nextBreak[i] -= dt;
                if (nextBreak[i] <= 0f)
                {
                    nextBreak[i] = EnemyMath.NushiBreakSeconds(rank);
                    int x = Mathf.FloorToInt(np.x), y = Mathf.FloorToInt(p.y + 0.01f), z = Mathf.FloorToInt(np.z);
                    for (int k = 0; k < h; k++) if (world.BlockAt(x, y + k, z) != MineGen.AIR && !MineGen.IsBorder(x, y + k, z)) world.Dig(x, y + k, z);
                }
                return;
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 side = Quaternion.Euler(0f, 70f * s, 0f) * dir;
                Vector3 sp = p + side * stepLen;
                float sy = EnemyMath.StepHeight(b, p.x, p.y, p.z, sp.x, sp.z, h);
                if (sy > -900f) { pos[i] = new Vector3(sp.x, sy, sp.z); return; }
            }
            nextThink[i] = 0f;   // 行き止まり：別の所へ
        }

        void Fall(int i, byte[] b)
        {
            Vector3 p = pos[i];
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y + 0.01f), z = Mathf.FloorToInt(p.z);
            if (y > 1 && EnemyMath.Free(b, x, y - 1, z, 1)) pos[i] = new Vector3(p.x, y - 1, p.z);
        }

        bool IsDowned(int playerId)
        {
            for (int k = 0; k < 16; k++) if (downedId[k] == playerId) return true;
            return false;
        }

        // ---- 倒れた仲間 ----
        public void ReportDowned()
        {
            int pid = Networking.LocalPlayer != null ? Networking.LocalPlayer.playerId : -1;
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetDowned), pid);
        }

        public void ReportStoodUp()
        {
            int pid = Networking.LocalPlayer != null ? Networking.LocalPlayer.playerId : -1;
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetRevived), pid);
        }

        [NetworkCallable(5)]
        public void NetDowned(int playerId)
        {
            Ensure();
            for (int i = 0; i < 16; i++) if (downedId[i] == playerId) return;
            for (int i = 0; i < 16; i++) if (downedId[i] < 0) { downedId[i] = playerId; downedAt[i] = Time.time; break; }
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && lp.playerId != playerId && run != null && run.InMine())
            {
                VRCPlayerApi who = VRCPlayerApi.GetPlayerById(playerId);
                hud.Message((who != null ? who.displayName : "仲間") + " が倒れた！ そばで 3 秒待つと起こせる", 3f);
            }
        }

        [NetworkCallable(5)]
        public void NetRevived(int playerId)
        {
            Ensure();
            for (int i = 0; i < 16; i++) if (downedId[i] == playerId) downedId[i] = -1;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && lp.playerId == playerId && run != null) run.Revived();
        }

        void ReviveCheck(VRCPlayerApi lp, Vector3 me, bool inMine)
        {
            int near = -1;
            if (inMine && !run.IsDowned())
                for (int i = 0; i < 16; i++)
                {
                    if (downedId[i] < 0 || downedId[i] == lp.playerId) continue;
                    VRCPlayerApi who = VRCPlayerApi.GetPlayerById(downedId[i]);
                    if (who == null) { downedId[i] = -1; continue; }
                    if (Vector3.Distance(who.GetPosition(), me) < 1.8f) { near = downedId[i]; break; }
                }
            if (near < 0) { reviveHold = 0f; reviveWho = -1; return; }
            if (near != reviveWho) { reviveWho = near; reviveHold = 0f; }
            reviveHold += Time.deltaTime;
            hud.Override("起こしている… " + Hud.Bar(reviveHold / 3f));
            if (reviveHold >= 3f)
            {
                reviveHold = 0f; reviveWho = -1;
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetRevived), near);
            }
        }

        /// <summary>灯り食いが近くにいるか（ランプを暗くする）。</summary>
        public bool LampEaterNear(Vector3 me)
        {
            if (info == null) return false;
            for (int i = 0; i < EnemyMath.SLOTS; i++)
            {
                if (info[i] < 0 || TypeOf(info[i]) != EnemyMath.LAMP || StateOf(info[i]) == EnemyMath.S_DEAD) continue;
                if (Vector3.Distance(world.mineRoot.TransformPoint(shown[i]), me) < 4f) return true;
            }
            return false;
        }
    }
}
