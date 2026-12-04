using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// 1 回の潜り（ラン）の進行（ローカルで計算。基準の時刻と種は DepartureTrain の同期の値）。
    ///   出発（秒読みが始まった）→ 全員の手元で同じ種の鉱山を作り始める
    ///   着いた（トロッコの席にいた人）→ 鉱山の入口へ。ここから制限時間
    ///   ノルマ：出動のたびに変わる値打ち。帰りのトロッコ（ReturnCart）に鉱石を積んで、隊の合計がノルマに届くまで帰れない
    ///           （届いたら積んだ人に今日の相場で払う。届かずに時間切れなら全員が崩落に巻き込まれる）
    ///   帰りのトロッコ（ReturnCart）→ ノルマ達成後なら拠点へ生還（バックパックの中身は持ったまま）
    ///   時間切れのとき鉱山にいたら → 死亡：バックパックの中身を失って拠点へ
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class RunController : UdonSharpBehaviour
    {
        public DepartureTrain train;
        public MineWorld world;
        public PlayerState state;
        public Hud hud;
        public Transform lobbySpawn;
        public Transform returnCart;        // 帰りのトロッコ（ノルマ達成後に距離を出す）
        public AudioSource escapeSting;     // 達成の瞬間に鳴る音（鉱山が目を覚ます）
        public Transform headLamp;          // 鉱山で頭につけるランプ
        public EnemyManager enemies;
        public GadgetController gadgets;
        public BackpackView bag;
        public AudioSource caveLoop;        // 鉱山の中の環境音（風・しずく）
        public float baseWalk = 2f, baseRun = 4f;

        bool inMine;
        int arriveMs;
        float total;
        int lastDepart = -1;
        int lastPhase;

        // その回の縛り（RunRules.DrawRestrictions。出発の種とランクで全員同じ）
        int[] restr = new int[8];
        int restrCount;
        int[] evs = new int[4];
        int evCount, evMask;
        // 倒れた（仲間が起こせる）
        bool downed;
        float downedUntil, lampDimUntil;
        Light lampLight;
        float lampBase = -1f, lampRange = 14f;

        public bool IsDowned() { return downed; }
        public bool HasRestriction(int r) { return RunRules.Has(restr, restrCount, r); }
        public bool MoreEnemies() { return HasRestriction(RunRules.R_MORE_ENEMIES); }
        public bool FastNushi() { return HasRestriction(RunRules.R_FAST_NUSHI); }
        public bool QuietNushi() { return HasRestriction(RunRules.R_QUIET_NUSHI); }
        public static string RestrictionName(int r)
        {
            switch (r)
            {
                case RunRules.R_TIMER: return "時間 −20%"; case RunRules.R_LAMP_HALF: return "ランプの電池が半分"; case RunRules.R_PACK_SMALL: return "バックパックが 1 列少ない";
                case RunRules.R_NO_FOOD: return "弁当なし"; case RunRules.R_MORE_ENEMIES: return "敵が 1.5 倍"; case RunRules.R_NO_TORCH: return "松明なし";
                case RunRules.R_NO_MAP: return "地図が見えない"; case RunRules.R_NO_WHISTLE: return "帰還の笛なし"; case RunRules.R_ONE_MODULE: return "モジュールは 1 個だけ";
                case RunRules.R_NO_REVIVE: return "倒れたら復活なし"; case RunRules.R_FAST_NUSHI: return "ハンターが速い";
            }
            return "ハンターの前触れが小さい";
        }

        public string RestrictionsText()
        {
            string s = "";
            for (int i = 0; i < restrCount; i++) s += (i > 0 ? "・" : "") + RestrictionName(restr[i]);
            return s;
        }

        public void Heal(float v) { hp = Mathf.Min(SurvivalMath.MAX_HP, hp + v); }
        public void DimLamp(float seconds) { lampDimUntil = Time.time + seconds; }

        // 体力（SurvivalMath）
        [System.NonSerialized] public float hp = SurvivalMath.MAX_HP;
        float lastHurt = -100f, rockTimer;
        int[] feet = new int[3];
        int[] rngRock = new int[1];
        float outsideFor, lastJump = -1f;
        public const float MINE_JUMP = 5.2f;   // 約 1.35m（1 ブロックの段を上がれる）

        public bool InMine() { return inMine; }
        int runEpoch = int.MinValue; bool hotDone, wasGenerating; int rideTries;

        /// <summary>トロッコの秒読みが始まった（DepartureTrain から、全員の手元で）。</summary>
        public void OnTrainDepart()
        {
            if (train.departMs == lastDepart) return;
            lastDepart = train.departMs;
            if (inMine) return;   // 潜っている間に次の出発（起きないはずの保険）：自分の鉱山は作り直さない
            world.BeginRun(train.seed, train.rank, train.day, train.departMs);
            runEpoch = train.mapEpoch; hotDone = false;
            if (gadgets != null) gadgets.HidePlaced();   // 鉱石のかたまりは消さない（着いた人だけ倉庫へ送る）
            restrCount = RunRules.DrawRestrictions(train.seed, train.rank, restr);
            evCount = RunRules.DrawEvents(train.seed, train.rank, evs);
            evMask = MineEvents.Mask(evs, evCount);
        }

        /// <summary>トロッコが着いた（席にいた人の手元だけ）。</summary>
        public void OnTrainArrived()
        {
            inMine = true;
            arriveMs = Networking.GetServerTimeInMilliseconds();
            total = RunRules.TotalSeconds(HasRestriction(RunRules.R_TIMER), state.FacilityLevel(RunRules.F_ELEVATOR));
            downed = false;
            lastPhase = RunRules.PHASE_NORMAL;
            hp = SurvivalMath.MAX_HP; lastHurt = -100f;
            quota = train.RunQuota(); pendingPay = 0; quotaDone = false; quotaMs = 0; riding = false; repairing = false; runPaid = 0; escapedSeed = int.MinValue;
            if (returnCart != null)
            {
                if (!cartHomeSet) { cartHome = returnCart.position; cartHomeRot = returnCart.rotation; cartHomeSet = true; }
                returnCart.SetPositionAndRotation(cartHome, cartHomeRot);
                if (world.season == MapCycle.S_COLLAPSE) returnCart.position = world.EscapePoint();   // 崩落：脱出地点が変わる
            }
            cartCalled = false;
            VRCPlayerApi lp0 = Networking.LocalPlayer;
            MineGen.Seed(rngRock, train.seed ^ (lp0 != null ? lp0.playerId * 7919 : 1));
            state.BeginRun();
            // 拠点から持ち込んだ鉱石は倉庫へ送る（持ち込んだ鉱石でノルマを満たせないように）
            int sent = state.DepositAll() + (gadgets != null ? gadgets.ChunksToStorage() : 0);
            if (sent > 0) hud.PopOre(-1, "→ 倉庫 " + sent);
            if (lp0 != null) train.SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, "NetMinerIn", lp0.playerId);
            state.oneModule = HasRestriction(RunRules.R_ONE_MODULE);
            state.BlockLastRow(HasRestriction(RunRules.R_PACK_SMALL));
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null) lp.TeleportTo(world.EntryPosition(), world.EntryRotation());
            string ev = "";
            for (int i = 0; i < evCount; i++) ev += (i > 0 ? "・" : "") + MineEvents.Name(evs[i]);
            string rs = RestrictionsText();
            hud.Celebrate("QUOTA " + quota);
            if (world.biome != MineBiome.NONE) hud.PopIcon(hud.biomeIcons, world.biome, MineBiome.Name(world.biome));
            if (world.biome != MineBiome.NONE) hud.Message("<size=170%>" + MineBiome.Name(world.biome) + "</size>", 4f);   // ★6：鉱山の姿の名前を題字で   // 着いた：ノルマの数だけ大きく。できごと・縛りは名前だけ下に
            if (world.season == MapCycle.S_COLLAPSE) hud.Message("<color=#ffb070>崩落シーズン：脱出地点が変わった</color>", 4f);
            // シーズン・イベント・縛りは絵で（知らせの列に並べる）
            if (world.season != MapCycle.S_NORMAL) hud.PopIcon(hud.seasonIcons, world.season, MapCycle.SeasonName(world.season));
            for (int i = 0; i < evCount; i++) hud.PopIcon(hud.evIcons, evs[i], MineEvents.Name(evs[i]));
            for (int i = 0; i < restrCount; i++) hud.PopIcon(hud.rsIcons, restr[i], RestrictionName(restr[i]));
        }

        // ノルマ（その回。着いたときに決まる）
        int quota, pendingPay;
        bool quotaDone;
        // 帰りのトロッコを途中で呼ぶ（ノルマ前に笛：トロッコが呼んだ人の所へ来るが、ノルマが RunRules.CALL_QUOTA_MUL 倍）
        float rideStartAt, discardArmed;
        bool cartCalled; Vector3 cartHome; Quaternion cartHomeRot; bool cartHomeSet;

        /// <summary>笛（ノルマ前）：トロッコを自分の所へ呼んでもらう（隊長のトロッコの持ち主が決める）。笛は呼べたときに使う。</summary>
        public bool CallCart()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (!inMine || cartCalled || returnCart == null || lp == null || train == null || train.cartSeed == train.departMs) return false;
            train.SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.Owner, "NetRequestCart", lp.GetPosition(), lp.playerId, train.departMs);
            return true;
        }

        /// <summary>トロッコが呼ばれた（同期の値から。後から着いた人も同じ所・同じノルマになる）。</summary>
        void ApplyCartCall()
        {
            cartCalled = true;
            if (!cartHomeSet) { cartHome = returnCart.position; cartHomeRot = returnCart.rotation; cartHomeSet = true; }
            // 床へ下ろす（はしご・ジップラインの上で呼んでも宙に浮かない）
            int[] q = new int[3];
            world.ToBlock(train.cartPos + Vector3.up * 0.2f, q);
            int y = q[1];
            while (y > 1 && world.BlockAt(q[0], y - 1, q[2]) == MineGen.AIR) y--;
            while (y < MineGen.SY - 2 && world.BlockAt(q[0], y, q[2]) != MineGen.AIR) y++;
            returnCart.position = world.BlockCenter(q[0], y, q[2]) - Vector3.up * 0.5f;
            quota = Mathf.CeilToInt(train.RunQuota() * RunRules.CALL_QUOTA_MUL);
            hud.Alert("QUOTA " + quota); hud.Shake(0.4f);
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && lp.playerId == train.cartCaller)
            {
                state.TakeItem(BackpackMath.ITEM_WHISTLE);
                if (enemies != null) enemies.Noise(returnCart.position, EnemyMath.NOISE_BLAST);   // トロッコの音でハンターが来る
            }
        }

        float caveBase = -1f;

        // ---- 帰還の山場 ----
        public ParticleSystem cartSmoke, cartSparks;   // 壊れたトロッコ・故障したエレベーター
        int quotaMs; bool riding, repairing; float rideLeft, repairLeft, pressureT;
        int escapedSeed = int.MinValue, runPaid; bool coopPaid;

        public int Quota() { return quota; }
        public bool QuotaDone() { return quotaDone || (train != null && train.Haul() >= quota); }

        /// <summary>帰りのトロッコを Use：ノルマ前なら鉱石を積む、達成後なら帰る。</summary>
        public void UseReturnCart()
        {
            if (!inMine || downed) return;
            if (QuotaDone())
            {
                if (!riding) { StartRide(); rideStartAt = Time.time; return; }
                // 待っている間にもう一度：鉱石を全部捨てて、すぐ上がる（最後の選択）。誤って押さないよう 2 度押しで
                if (Time.time - rideStartAt < 1f) return;
                if (Time.time > discardArmed) { discardArmed = Time.time + 3f; hud.Message("もう一度で鉱石を捨てて上がる", 3f); hud.Deny(); return; }
                discardArmed = 0f;
                state.DiscardOres(); hud.Alert("DROP"); ReturnToLobby(); return;
            }
            int units = state.DeliverAll();
            if (units <= 0)
            {
                hud.Deny();
                return;
            }
            pendingPay += RunRules.Payout(state.lastDeliverPrice, world.Rank());
            train.SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, "NetHaul", train.departMs, units);
            hud.PopOre(-1, "+" + units);
        }

        void PayQuota()
        {
            if (quotaDone) return;
            quotaDone = true;
            hud.Celebrate("QUOTA CLEAR");
            // ぎゅっとして……：鉱山が目を覚ます。ハンターが気づき、坑道がうなり始める。帰りのトロッコまで走る
            VRCPlayerApi me = Networking.LocalPlayer;
            if (me != null && enemies != null) enemies.Noise(me.GetPosition(), EnemyMath.NOISE_BLAST);
            if (escapeSting != null) escapeSting.Play();
            if (caveLoop != null) { caveLoop.pitch = 0.75f; caveLoop.volume = Mathf.Min(1f, caveLoop.volume * 1.8f); }
            if (train != null && train.BetMul() > 1f) pendingPay = Mathf.RoundToInt(pendingPay * train.BetMul());   // 賭けの勝ち
            if (pendingPay > 0) { state.Pay(pendingPay); hud.PopCoin("+" + pendingPay + " G"); hud.SfxCoin(); runPaid += pendingPay; pendingPay = 0; }
            quotaMs = Networking.GetServerTimeInMilliseconds(); pressureT = EscapeMath.PRESSURE_EVERY;
            // ★2 から：浅い層でトロッコが壊れて、帰還地点が動く（全員同じ場所）
            if (returnCart != null && train != null && !cartCalled && EscapeMath.CartBreaks(train.seed ^ train.departMs, world.Rank()))
            {
                if (cartSmoke != null) { cartSmoke.transform.position = returnCart.position + Vector3.up * 0.6f; cartSmoke.Emit(40); }
                if (cartSparks != null) { cartSparks.transform.position = returnCart.position + Vector3.up * 0.6f; cartSparks.Emit(30); }
                returnCart.position = world.EscapePoint(7);
                hud.Alert("CART BROKEN"); hud.Shake(0.6f);
                hud.Message("<color=#ffb070>トロッコが壊れた：帰還地点が動いた</color>", 4f);
            }
        }

        void StartRide()
        {
            PayQuota();
            riding = true;
            rideLeft = EscapeMath.RideSeconds(state.TotalCells() > 0 ? state.UsedCells() / (float)state.TotalCells() : 0f);
            VRCPlayerApi me = Networking.LocalPlayer;
            repairing = me != null && train != null && EscapeMath.ElevatorBreaks(train.seed ^ train.departMs ^ (rideTries++ * 40503), me.playerId, state.FacilityLevel(RunRules.F_ELEVATOR));
            repairLeft = repairing ? EscapeMath.REPAIR_SECONDS : 0f;
            if (enemies != null && me != null) enemies.Noise(me.GetPosition(), EnemyMath.NOISE_BLAST);   // 動き出す音で寄ってくる
            hud.SfxClick();
        }

        void RideUpdate(VRCPlayerApi lp)
        {
            if (!riding || returnCart == null) return;
            if (Vector3.Distance(lp.GetPosition(), returnCart.position) > EscapeMath.RIDE_RADIUS) { riding = false; hud.Deny(); return; }   // 離れた：やめる
            if (repairing)
            {
                if (repairLeft >= EscapeMath.REPAIR_SECONDS - 0.01f) { hud.Alert("ELEVATOR DOWN"); hud.Shake(0.5f); }
                repairLeft -= Time.deltaTime;
                if (cartSparks != null && Random.value < 0.15f) { cartSparks.transform.position = returnCart.position + Vector3.up * 1.2f; cartSparks.Emit(3); }
                hud.Override("<color=#ffb070><size=160%>⚙ " + Mathf.CeilToInt(repairLeft) + "</size></color>");
                if (repairLeft <= 0f) { repairing = false; hud.SfxClick(); }
                return;
            }
            rideLeft -= Time.deltaTime;
            hud.Override("<color=#7dff8a><size=160%>▲ " + Mathf.CeilToInt(rideLeft) + "</size></color>\n<size=70%><color=#ff8a7a>もう一度：鉱石を捨てて上がる</color></size>");
            if (rideLeft <= 0f) { riding = false; ReturnToLobby(); }
        }

        /// <summary>途中で人が入ってきた：鉱山にいることを知らせ直す（その人の「鉱山にいる人」が空だと、潜っている間に出発できてしまう）。</summary>
        public override void OnPlayerJoined(VRCPlayerApi player)
        {
            if (inMine) SendCustomEventDelayedSeconds(nameof(ResendMinerIn), 3f);
        }

        public void ResendMinerIn()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (inMine && lp != null) train.SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, "NetMinerIn", lp.playerId);
            if (inMine) SendCustomEventDelayedSeconds(nameof(ResendMinerIn), 10f);   // 取りこぼした人にも届くように
            // 掘った記録の持ち主は潜っている人に（拠点の人は次の鉱山を作り直して記録を消すため）
            if (inMine && lp != null && world != null && !world.IsCatching() && !Networking.IsOwner(world.gameObject))
            {
                VRCPlayerApi o = Networking.GetOwner(world.gameObject);
                if (o == null || !train.IsMiner(o.playerId)) Networking.SetOwner(lp, world.gameObject);
            }
        }

        /// <summary>帰りのトロッコ・帰還の笛から。ノルマ前は帰れない。</summary>
        public void ReturnToLobby()
        {
            if (!inMine) return;
            if (!QuotaDone()) { hud.Deny(); return; }
            PayQuota();   // 仲間が達成した同じフレームに帰っても、積んだ分は払う
            inMine = false;
            int[] c = new int[MineGen.BLOCK_TYPES]; state.CountOres(c);
            int n = 0, value = 0, day = PlayerState.Today();
            for (int i = 0; i < c.Length; i++) { n += c[i]; if (c[i] > 0) value += MarketMath.Price(i, day) * c[i]; }
            int greed = Mathf.RoundToInt(value * RunRules.GreedRate(state.UsedCells(), state.TotalCells()));
            if (greed > 0) { state.Pay(greed); hud.PopCoin("+" + greed + " G"); runPaid += greed; }
            int found = state.TakeFoundMoney();   // 宝箱・祭壇で見つけたお金は持ち帰って初めて自分のもの
            if (found > 0) { state.Pay(found); hud.PopCoin("+" + found + " G"); }
            float since = quotaMs != 0 ? (Networking.GetServerTimeInMilliseconds() - quotaMs) / 1000f : 0f;
            int delay = Mathf.RoundToInt(value * EscapeMath.DelayBonus(since));   // 粘ったぶん
            if (delay > 0) { state.Pay(delay); hud.PopCoin("+" + delay + " G"); runPaid += delay; }
            riding = false; repairing = false;
            escapedSeed = train != null ? train.departMs : int.MinValue; coopPaid = false;
            Teleport(lobbySpawn);
            state.BlockLastRow(false); state.oneModule = false;
            LeftMine();
            if (caveLoop != null) { caveLoop.pitch = 1f; caveLoop.volume = caveBase; }
            string art = state.EndRun(true, world.Rank(), evMask);
            hud.Celebrate("ESCAPED");   // ……パッと解消
            if (art.Length > 0) hud.Message(art, 4f);
        }

        /// <summary>倒れた：ひとりのとき・縛り「復活なし」なら死亡。仲間がいれば起こしてもらえるまで待つ。</summary>
        public void Down(string why)
        {
            if (!inMine || downed) return;
            float rs = RunRules.ReviveSeconds(state.FacilityLevel(RunRules.F_INFIRMARY), HasRestriction(RunRules.R_NO_REVIVE));
            if (rs <= 0f || train == null || train.MinersInMine() < 2) { Die(why); return; }   // 鉱山にひとりなら起こしてくれる人はいない
            downed = true; hp = 0f;
            if (enemies != null) enemies.ReleaseGrab();
            downedUntil = Time.time + rs;
            if (enemies != null) enemies.ReportDowned();
            hud.Alert("DOWN");
        }

        /// <summary>仲間に起こしてもらった（EnemyManager.NetRevived から）。</summary>
        public void Revived()
        {
            if (!downed) return;
            downed = false; hp = 40f; lastHurt = Time.time;

        }

        void Die(string why)
        {
            if (!inMine) return;   // 同じフレームで 2 回（倒れた ＋ 崩落）呼ばれても 1 回だけ
            if (downed && enemies != null) enemies.ReportStoodUp();
            downed = false;
            inMine = false;
            state.BlockLastRow(false);
            state.LoseBackpack(); state.foundMoney = 0;   // 「モジュール 1 個だけ」の縛りの回は保険も効かない（縛りを外すのは後）
            state.oneModule = false;
            riding = false; repairing = false;
            if (train != null) train.SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, "NetMinerDied", train.departMs);
            if (caveLoop != null && caveBase >= 0f) { caveLoop.pitch = 1f; caveLoop.volume = caveBase; }
            state.EndRun(false, world.Rank(), evMask);
            LeftMine();
            Teleport(lobbySpawn);
            hud.Alert("LOST");
        }

        /// <summary>ダメージ（敵・溶岩・落石から）。知らせは 1 秒に 1 回まで。</summary>
        public void Hurt(float dmg, string why)
        {
            if (!inMine || downed || dmg <= 0f) return;
            if (hud != null) { hud.Flash(); if (Time.time - lastHurt > 0.5f) hud.SfxHurt(); }
            hp -= dmg; lastHurt = Time.time;
        }

        string HpText()
        {
            int v = Mathf.CeilToInt(Mathf.Max(0f, hp));
            string c = v > 60 ? "#7dff8a" : v > 30 ? "#ffd24a" : "#ff4a3a";
            return "<color=" + c + ">♥ " + v + "</color>";
        }

        void LeftMine()
        {
            if (enemies != null) enemies.ReleaseGrab();   // つかまれたまま拠点で動けなくならないように
            if (gadgets != null) gadgets.HideAll();   // 鉱山に転がっていたかたまりは鉱山に置いてくる（拠点へ持ち出さない）
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && train != null) train.SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, "NetMinerOut", lp.playerId);
        }

        void Teleport(Transform t)
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && t != null) lp.TeleportTo(t.position, t.rotation);
        }

        void Update()
        {
            if (inMine && !cartCalled && returnCart != null && train != null && train.departMs != 0 && train.cartSeed == train.departMs && world.IsReady()) ApplyCartCall();
            // 出発を見張る（秒読みが始まったら鉱山を作る）
            if (train != null && train.state != TrainMath.STATE_BOARDING && train.departMs != lastDepart) OnTrainDepart();

            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null) return;
            // 期を越えて洞窟にいた：鉱石の一部が高活性鉱石に（ピンクに光る）
            if (inMine && !hotDone && runEpoch != int.MinValue && world.IsReady() && MapCycle.Epoch(Networking.GetServerTimeInMilliseconds()) != runEpoch)
            {
                hotDone = true; world.BeginHot();
                if (hud != null) { hud.Alert("鉱石が活性化した！"); hud.Shake(0.4f); }
            }
            // 地図の作り直し：うごめく → 静まる
            bool gen = !inMine && world != null && train != null && train.state == TrainMath.STATE_BOARDING && train.nextSeed != 0 && !world.IsReady();
            if (gen && !wasGenerating && hud != null && world.currentSeed != -1) hud.Message("大地がうごめいている…", 4f);
            if (!gen && wasGenerating && hud != null) hud.Message("大地が静まった", 3f);
            wasGenerating = gen;
            // 拠点にいる間に、次の鉱山を先に作っておく（乗り場で ★ を変えたら作り直す。出発のときにできていればすぐ遊べる）
            if (!inMine && train != null && world != null && train.state == TrainMath.STATE_BOARDING && train.nextSeed != 0)
                world.BeginGenerate(train.nextSeed, train.rank, PlayerState.Today());
            if (headLamp != null)
            {
                headLamp.gameObject.SetActive(inMine);
                if (inMine) { VRCPlayerApi.TrackingData h = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head); headLamp.SetPositionAndRotation(h.position, h.rotation); }
            }
            if (caveLoop != null && caveLoop.isPlaying != inMine) { if (inMine) caveLoop.Play(); else caveLoop.Stop(); }
            // 鉱山にいるはずなのに鉱山の外（落ちて拠点へ戻された・リスポーンした・席を降りた所へ出た）：入口へ戻す
            if (inMine && !downed)
            {
                Vector3 lpos = world.mineRoot.InverseTransformPoint(lp.GetPosition());
                bool inside = lpos.x > -4f && lpos.z > -4f && lpos.x < MineWorld.WX + 4f && lpos.z < MineWorld.WZ + 4f && lpos.y > -8f && lpos.y < MineGen.SY + 8f;
                if (inside) outsideFor = 0f;
                else
                {
                    outsideFor += Time.deltaTime;
                    if (outsideFor > 1.0f) { outsideFor = 0f; lp.TeleportTo(world.EntryPosition(), world.EntryRotation()); }
                }
            }
            // 潜っていないのに鉱山の中（拠点から落ちて入り込んだ）：拠点へ戻す
            if (!inMine && world != null && world.mineRoot != null)
            {
                Vector3 lp2 = world.mineRoot.InverseTransformPoint(lp.GetPosition());
                if (lp2.x > -8f && lp2.z > -8f && lp2.x < MineWorld.WX + 8f && lp2.z < MineWorld.WZ + 8f && lp2.y > -20f && lp2.y < MineGen.SY + 20f) Teleport(lobbySpawn);
            }
            float speedMul = 1f;
            if (inMine && world.IsReady())
            {
                // 足元と体のブロック（溶岩・マグマ・水）
                world.ToBlock(lp.GetPosition() + Vector3.up * 0.1f, feet);
                int at = world.BlockAt(feet[0], feet[1], feet[2]);
                int under = world.BlockAt(feet[0], feet[1] - 1, feet[2]);
                float dps = SurvivalMath.FloorDps(under, at);
                if (state.HasModule(BackpackMath.MOD_COOLANT)) dps *= GadgetMath.COOLANT_MUL;   // 冷却材
                if (dps > 0f) Hurt(dps * Time.deltaTime, under == MineGen.MAGMA && at != MineGen.LAVA ? "熱い！" : "溶岩だ！ 離れろ！");
                speedMul = SurvivalMath.SpeedMul(under, at);
                int layer = LootMath.LayerOf(feet[1]);
                if (layer > state.runDeepest) state.runDeepest = layer;
                int inSt = world.StructureAt(feet[0], feet[1], feet[2]);
                if (inSt >= 0 && (state.runVisited & (1 << inSt)) == 0)
                {
                    state.runVisited |= 1 << inSt;
                    if (MineDeco.SizeOf(inSt) >= MineDeco.SIZE_LARGE) hud.Message("<size=140%>" + MineDeco.StructureName(inSt) + "</size>", 2.5f);   // 大きな場所の名前（題字のように）   // 大きな場所の名前を出す
                }
            }
            if (downed) speedMul = 0f;
            // ジャンプ：鉱山は 1 ブロック = 1m の段差があるので高く跳べるように（VRChat の初期値 3 では約 0.45m しか上がれない）
            float jump = inMine ? MINE_JUMP : 3f;
            if (jump != lastJump) { lastJump = jump; lp.SetJumpImpulse(jump); }
            if (bag != null && bag.IsOpen()) speedMul *= 0.5f;   // 開いている間は遅い
            state.ApplySpeed(baseWalk * speedMul, baseRun * speedMul);
            // ランプ：灯り食いに吸われている間・縛り「電池が半分」で暗い
            if (lampLight == null && headLamp != null) lampLight = headLamp.GetComponent<Light>();
            if (lampLight != null)
            {
                if (lampBase < 0f) { lampBase = lampLight.intensity; lampRange = lampLight.range; }
                lampLight.range = lampRange * (state.HasModule(BackpackMath.MOD_BATTERY) ? GadgetMath.BATTERY_RANGE_MUL : 1f);
                float m = HasRestriction(RunRules.R_LAMP_HALF) ? 0.6f : 1f;
                if (Time.time < lampDimUntil || (enemies != null && enemies.LampEaterNear(lp.GetPosition()))) m *= 0.3f;
                lampLight.intensity = Mathf.MoveTowards(lampLight.intensity, lampBase * m, Time.deltaTime * 2f);
            }
            if (inMine && !downed) hp = SurvivalMath.Regen(hp, Time.time - lastHurt, Time.deltaTime);
            hud.SetPack(state.money, state.UsedCells(), state.TotalCells(), state.tier);
            hud.SetWeapon(state.weaponTier);
            if (gadgets != null && inMine) gadgets.UpdateHud(hud); else hud.SetTools(-1, 0, -1, 0, -1, 0);
            // 全員が生きて帰った：協力ボーナス（最後の人が帰ったとき、帰った全員に）
            if (!inMine && !coopPaid && escapedSeed != int.MinValue && train != null && train.departMs == escapedSeed && train.RunMiners() >= 2 && train.MinersInMine() == 0)
            {
                coopPaid = true;
                if (train.Deaths() == 0)
                {
                    int co = Mathf.RoundToInt(runPaid * EscapeMath.COOP_RATE);
                    if (co > 0) { state.Pay(co); hud.PopCoin("+" + co + " G"); hud.Celebrate("ALL HOME"); }
                }
            }
            if (!inMine)
            {
                hud.SetRun(false, 1f, 0f);
                hud.lobbyTimer = world != null && world.phase != MineWorld.PH_IDLE && !world.IsReady() && train != null && train.state != TrainMath.STATE_BOARDING ? "<color=#aaaaaa>▼</color> " + (int)(world.Progress() * 100f) + "%" : "";
                return;
            }
            // ノルマ：隊の合計が届いた瞬間に、積んだ分を払う
            int got = train != null ? train.Haul() : 0;
            if (!quotaDone && got >= quota) PayQuota();
            if (caveBase < 0f && caveLoop != null) caveBase = caveLoop.volume;
            if (quotaDone && !downed)
            {
                // 帰り道は敵が寄ってくる
                pressureT -= Time.deltaTime;
                if (pressureT <= 0f) { pressureT = EscapeMath.PRESSURE_EVERY; if (enemies != null) enemies.Noise(lp.GetPosition(), EnemyMath.NOISE_RUN); }
                RideUpdate(lp);
            }
            if (quotaDone && returnCart != null)
            {
                int dist = Mathf.RoundToInt(Vector3.Distance(lp.GetPosition(), returnCart.position));
                hud.quotaLine = "<color=#7dff8a>✓</color> <color=#ffd24a>▶ " + dist + "m</color>";
            }
            else hud.quotaLine = quotaDone ? "<color=#7dff8a>✓</color>" : got + " / " + quota;
            int gp = Mathf.RoundToInt(RunRules.GreedRate(state.UsedCells(), state.TotalCells()) * 100f);
            if (gp >= 5) hud.quotaLine += "  <color=#ffb04a>+" + gp + "%</color>";
            if (quotaDone && quotaMs != 0)
            {
                int dp = Mathf.RoundToInt(EscapeMath.DelayBonus((Networking.GetServerTimeInMilliseconds() - quotaMs) / 1000f) * 100f);
                if (dp >= 1) hud.quotaLine += "  <color=#7ad8ff>⏳+" + dp + "%</color>";   // 粘りのボーナス
            }
            float remaining = total - (Networking.GetServerTimeInMilliseconds() - arriveMs) / 1000f;
            int ph = RunRules.PhaseAt(remaining);
            hud.SetRun(true, hp / SurvivalMath.MAX_HP, remaining);
            if (ph != lastPhase)
            {
                if (ph == RunRules.PHASE_SHAKE) { hud.Shake(1.2f); if (caveLoop != null) caveLoop.pitch = 0.85f; }   // 揺れと低いうなりで見せる（時計の札も橙）
                if (ph == RunRules.PHASE_ROCKS) { hud.Alert("COLLAPSE"); hud.Shake(2f); }
                lastPhase = ph;
            }
            if (ph == RunRules.PHASE_ROCKS)
            {
                rockTimer += Time.deltaTime;
                if (rockTimer >= 1f)
                {
                    rockTimer -= 1f;
                    bool shelter = gadgets != null && gadgets.SupportNear(lp.GetPosition());   // 支え木のそばは落石が当たらない
                    if (!shelter && MineGen.Range(rngRock, 100) < (int)(SurvivalMath.ROCK_CHANCE * 100f)) Hurt(SurvivalMath.ROCK_HIT, "落石！");
                }
            }
            if (inMine && !downed && hp <= 0f) Down("倒れてしまった！");
            if (downed)
            {
                hud.Override("<color=#ff6a5a><size=220%>" + Mathf.CeilToInt(downedUntil - Time.time) + "</size></color>");
                if (Time.time > downedUntil) { Die("誰にも起こしてもらえなかった…"); return; }
            }
            if (ph == RunRules.PHASE_COLLAPSED) Die(quotaDone ? "鉱山が崩れた！" : "ノルマに届かず、鉱山が崩れた！");
        }
    }
}
