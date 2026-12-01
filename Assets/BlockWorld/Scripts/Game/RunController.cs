using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// 1 回の潜り（ラン）の進行（ローカルで計算。基準の時刻と種は DepartureTrain の同期の値）。
    ///   出発（秒読みが始まった）→ 全員の手元で同じ種の鉱山を作り始める
    ///   着いた（トロッコの席にいた人）→ 鉱山の入口へ。ここから制限時間
    ///   帰りのトロッコ（ReturnCart）→ 拠点へ生還（バックパックの中身は持ったまま）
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
        public Transform headLamp;          // 鉱山で頭につけるランプ
        public EnemyManager enemies;
        public GadgetController gadgets;
        public float baseWalk = 2f, baseRun = 4f;

        bool inMine;
        int arriveMs;
        float total;
        int lastDepart = -1;
        int lastPhase;

        // その回の縛り（RunRules.DrawRestrictions。出発の種とランクで全員同じ）
        int[] restr = new int[8];
        int restrCount;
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
        public void Heal(float v) { hp = Mathf.Min(SurvivalMath.MAX_HP, hp + v); }
        public void DimLamp(float seconds) { lampDimUntil = Time.time + seconds; if (hud != null) hud.Message("灯り食いにランプの光を吸われた！", 1.5f); }

        // 体力（SurvivalMath）
        [System.NonSerialized] public float hp = SurvivalMath.MAX_HP;
        float lastHurt = -100f, rockTimer;
        int[] feet = new int[3];
        int[] rngRock = new int[1];

        public bool InMine() { return inMine; }

        /// <summary>トロッコの秒読みが始まった（DepartureTrain から、全員の手元で）。</summary>
        public void OnTrainDepart()
        {
            if (train.departMs == lastDepart) return;
            lastDepart = train.departMs;
            world.BeginGenerate(train.seed, train.rank);
            if (gadgets != null) gadgets.HideAll();
            restrCount = RunRules.DrawRestrictions(train.seed, train.rank, restr);
        }

        /// <summary>トロッコが着いた（席にいた人の手元だけ）。</summary>
        public void OnTrainArrived()
        {
            inMine = true;
            arriveMs = Networking.GetServerTimeInMilliseconds();
            total = RunRules.TotalSeconds(HasRestriction(RunRules.R_TIMER), 1);
            downed = false;
            lastPhase = RunRules.PHASE_NORMAL;
            hp = SurvivalMath.MAX_HP; lastHurt = -100f;
            VRCPlayerApi lp0 = Networking.LocalPlayer;
            MineGen.Seed(rngRock, train.seed ^ (lp0 != null ? lp0.playerId * 7919 : 1));
            state.BeginRun();
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null) lp.TeleportTo(world.EntryPosition(), world.EntryRotation());
            hud.Message(world.IsReady() ? "掘れ！ 時間内に帰りのトロッコへ" : "鉱山を作っています…", 3f);
        }

        /// <summary>帰りのトロッコ（ReturnCart から）。</summary>
        public void ReturnToLobby()
        {
            if (!inMine) return;
            inMine = false;
            int[] c = new int[MineGen.BLOCK_TYPES]; state.CountOres(c);
            int n = 0; for (int i = 0; i < c.Length; i++) n += c[i];
            Teleport(lobbySpawn);
            string art = state.EndRun(true, train != null ? train.rank : 1, 0);
            hud.Message("生還！ 鉱石 " + n + " 個。買い取り所で売るか、倉庫に預けよう" + art, 5f);
        }

        /// <summary>倒れた：ひとりのとき・縛り「復活なし」なら死亡。仲間がいれば起こしてもらえるまで待つ。</summary>
        public void Down(string why)
        {
            if (!inMine || downed) return;
            float rs = RunRules.ReviveSeconds(1, HasRestriction(RunRules.R_NO_REVIVE));
            if (rs <= 0f || VRCPlayerApi.GetPlayerCount() < 2) { Die(why); return; }
            downed = true; hp = 0f;
            downedUntil = Time.time + rs;
            if (enemies != null) enemies.ReportDowned();
            hud.Message(why + "\n<color=#ffd24a>倒れた… 仲間がそばに来れば起き上がれる</color>", 4f);
        }

        /// <summary>仲間に起こしてもらった（EnemyManager.NetRevived から）。</summary>
        public void Revived()
        {
            if (!downed) return;
            downed = false; hp = 40f; lastHurt = Time.time;
            hud.Message("起き上がった！", 2f);
        }

        void Die(string why)
        {
            if (downed && enemies != null) enemies.ReportStoodUp();
            downed = false;
            inMine = false;
            state.LoseBackpack();
            state.EndRun(false, train != null ? train.rank : 1, 0);
            Teleport(lobbySpawn);
            hud.Message(why + "\nバックパックの中身を失った…", 4f);
        }

        /// <summary>ダメージ（敵・溶岩・落石から）。知らせは 1 秒に 1 回まで。</summary>
        public void Hurt(float dmg, string why)
        {
            if (!inMine || downed || dmg <= 0f) return;
            if (Time.time - lastHurt > 1f && hud != null) hud.Message(why, 1.2f);
            if (hud != null) hud.Flash();
            hp -= dmg; lastHurt = Time.time;
        }

        string HpText()
        {
            int v = Mathf.CeilToInt(Mathf.Max(0f, hp));
            string c = v > 60 ? "#7dff8a" : v > 30 ? "#ffd24a" : "#ff4a3a";
            return "<color=" + c + ">♥ " + v + "</color>";
        }

        void Teleport(Transform t)
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && t != null) lp.TeleportTo(t.position, t.rotation);
        }

        void Update()
        {
            // 出発を見張る（秒読みが始まったら鉱山を作る）
            if (train != null && train.state != TrainMath.STATE_BOARDING && train.departMs != lastDepart) OnTrainDepart();

            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null) return;
            if (headLamp != null)
            {
                headLamp.gameObject.SetActive(inMine);
                if (inMine) { VRCPlayerApi.TrackingData h = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head); headLamp.SetPositionAndRotation(h.position, h.rotation); }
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
                    if (MineDeco.SizeOf(inSt) >= MineDeco.SIZE_LARGE) hud.Message("<size=130%>" + MineDeco.StructureName(inSt) + "</size>", 3f);   // 大きな場所の名前を出す
                }
            }
            if (downed) speedMul = 0f;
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
            string tool = gadgets != null && inMine ? gadgets.SelectedText() : "";
            string status = (inMine ? HpText() + "   " : "") + (tool.Length > 0 ? "[" + tool + "]   " : "") + state.money + " G   バックパック " + state.UsedCells() + "/" + state.TotalCells() + "   " + PlayerState.PickaxeName(state.tier);
            hud.statusLine = status;
            if (!inMine)
            {
                hud.timerLine = world != null && world.phase != MineWorld.PH_IDLE && !world.IsReady() ? "鉱山を作っています " + (int)(world.Progress() * 100f) + "%" : "";
                return;
            }
            float remaining = total - (Networking.GetServerTimeInMilliseconds() - arriveMs) / 1000f;
            int ph = RunRules.PhaseAt(remaining);
            hud.timerLine = Hud.TimerText(remaining);
            if (ph != lastPhase)
            {
                if (ph == RunRules.PHASE_SHAKE) hud.Message("地面が揺れている…（残り 2 分）", 3f);
                if (ph == RunRules.PHASE_ROCKS) hud.Message("岩が落ちてきた！ 急いで戻れ！（残り 1 分）", 3f);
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
                hud.progressLine = "<color=#ffd24a>倒れている… あと " + Mathf.CeilToInt(downedUntil - Time.time) + " 秒</color>";
                if (Time.time > downedUntil) { Die("誰にも起こしてもらえなかった…"); return; }
            }
            if (ph == RunRules.PHASE_COLLAPSED) Die("鉱山が崩れた！");
        }
    }
}
