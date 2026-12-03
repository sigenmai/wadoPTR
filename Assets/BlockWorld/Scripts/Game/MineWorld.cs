using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Persistence;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;

namespace BlockWorld
{
    /// <summary>
    /// 鉱山の本体（広い世界）：2048×2048×128 の世界を 128×128 の区域に分け、区域は座標と種だけから作る（保存しない）。
    ///   ・自分のまわり 3×3 の区域だけを手元に持ち、近い所から 1 つずつ作る（1 フレームの予算ごと）
    ///   ・表示と当たり判定は自分のまわりの区画（16³）だけ。掘った所の区画だけを作り直す
    ///   ・掘った記録（その期の間）は全員が持ち、区域を作り直したら当て直す
    ///   ・小物は読み込んだ区域の中から、自分に近い順にモデルごとのプールへ割り当てる
    /// 座標は mineRoot の中のブロック単位（世界全体の座標）。区域 (rx, rz) は x = rx*128 から。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class MineWorld : UdonSharpBehaviour
    {
        public MeshFilter[] chunkFilters;
        public MeshCollider[] chunkColliders;
        public Transform mineRoot;
        public float frameBudgetMs = 8f;

        [Header("鉱山の小物（モデルごとに MineDeco.MaxOf 個ずつ、モデルの番号の順に並べたプール）")]
        public GameObject[] propPool;
        public int[] poolStart;

        [Header("崩れる柱")]
        public AudioSource collapseSound;
        public ParticleSystem dust;
        public RunController run;
        public Hud hud;
        public GameObject safetyFloor;      // 入口の見えない床（入口の区域ができるまで）
        public int rebuildsPerFrame = 3;

        public const int POOL = 648;                                   // 表示する区画の枠（自分のまわり 9×9 列 × 高さ 8）
        public const int RS = 9;                                       // 手元に持つ区域の数（3×3）
        public const int WR = MineGen.WORLD_R;
        public const int WX = WR * MineGen.SX, WZ = WR * MineGen.SZ;   // 2048 × 2048
        public const int GCX = WX / MineGen.CS, GCZ = WZ / MineGen.CS; // 区画の列 128 × 128
        public const int PH_IDLE = 0, PH_READY = 7;                    // 外から見る段階（入口の区域ができたか）

        // ---- 区域の枠 ----
        byte[][] buf;
        int[] key;                 // 区域の番号 rx + rz*WR（-1 は空き）
        bool[] ready;
        int[][] sprops; int[] spropN;
        int[][] scenters;
        int[][] spill; int[] spillN; int[][] spillDug; bool[][] spillDown; bool[][] spillSent;

        // ---- 作っている区域 ----
        int genSlot = -1, genRX, genRZ, gstep, gphase;
        byte[] blocks;
        int[] rng, trng, gprops, gcount, placed, gcenters, ev;
        int evN;
        const int G_LAYERS = 1, G_WORMS = 2, G_ROOMS = 3, G_CONNECT = 4, G_STRUCT = 5, G_ATMOS = 6, G_GRAVEL = 7, G_VEINS = 8, G_EVENTS = 9,
                  G_SEASON = 10, G_BIOME = 11, G_PILLARS = 12, G_REPLAY = 13, G_HOT = 14, G_DONE = 15;

        [System.NonSerialized] public int phase;
        [System.NonSerialized] public int currentSeed = -1;
        [System.NonSerialized] public int season;
        [System.NonSerialized] public int biome;
        int rank = 1, genDay;
        public int Rank() { return rank; }
        Color[] tint = new Color[MineGen.BLOCK_TYPES];

        // ---- 掘った記録（その期の間。区域を作り直したら当て直す）。正 = 掘った所（Pack）、負 = 崩れた柱 -(code+1) ----
        int[] digLog; int digN;
        bool hot; int hotSlot = -1, hotY;
        bool replaying;

        // ---- 途中から入った人へ、掘った記録を送る（持ち主が 256 個ずつ）----
        [UdonSynced] int pSeed, pBase, pTotal, pN, pTarget = -1, pSession;
        [UdonSynced] int[] pData = new int[256];
        int sendCursor = -1, sendEnd, sendTarget = -1, sendSession, inflightN = -1; float sendNext;
        int[] joinQ = new int[32]; int[] joinFrom = new int[32]; int joinN;
        bool catching = true; int expectNext, mySession = -1; float lastProgress = -1f;
        int[] preLog = new int[0]; int preN, preSeed = -1;

        // ---- 表示 ----
        float[] u0, v0, u1, v1;
        Vector3[] sv; Vector2[] suv; Color[] scol; int[] stri;
        byte[] pad;
        int[] slotOf, chunkOfSlot, buildQ; int buildN, viewR, lastCol = int.MinValue;
        bool[] dirtyF; int[] dirtyQ; int dirtyN;
        int[] affected = new int[7];
        int lastKey = -2, lastSlot = -1;
        System.Diagnostics.Stopwatch sw;
        Vector3[][] bkV = new Vector3[12][]; Vector2[][] bkUv = new Vector2[12][]; Color[][] bkCol = new Color[12][]; int[][] bkT = new int[12][];
        int[] zeroT;

        // ---- 小物の表示 ----
        int[] shownModel; Vector3[] shownPos; int shownN;
        int propPass = -1; float nextProps; int[] usedM; Vector3 propCenter;
        bool[][] propOn;

        // ================================================================
        void Init()
        {
            if (buf != null) return;
            buf = new byte[RS][]; key = new int[RS]; ready = new bool[RS];
            sprops = new int[RS][]; spropN = new int[RS]; scenters = new int[RS][];
            spill = new int[RS][]; spillN = new int[RS]; spillDug = new int[RS][]; spillDown = new bool[RS][]; spillSent = new bool[RS][];
            propOn = new bool[RS][];
            for (int s = 0; s < RS; s++)
            {
                buf[s] = new byte[MineGen.SX * MineGen.SY * MineGen.SZ]; key[s] = -1;
                sprops[s] = new int[MineDeco.MAX_PROPS * MineDeco.PROP_STRIDE]; scenters[s] = new int[MineDeco.CENTERS_LEN];
                spill[s] = new int[MineDeco.MAX_PILLARS * 4]; spillDug[s] = new int[MineDeco.MAX_PILLARS]; spillDown[s] = new bool[MineDeco.MAX_PILLARS]; spillSent[s] = new bool[MineDeco.MAX_PILLARS];
                propOn[s] = new bool[MineDeco.MAX_PROPS];
            }
            rng = new int[1]; trng = new int[1];
            gprops = new int[MineDeco.MAX_PROPS * MineDeco.PROP_STRIDE]; gcount = new int[1]; placed = new int[MineDeco.STRUCTURES]; gcenters = new int[MineDeco.CENTERS_LEN]; ev = new int[4];
            digLog = new int[4096]; digN = 0;
            int bt = MineGen.BLOCK_TYPES;
            u0 = new float[bt * 2]; v0 = new float[bt * 2]; u1 = new float[bt * 2]; v1 = new float[bt * 2];
            MineMesher.BuildUvTable(u0, v0, u1, v1);
            sv = new Vector3[MineMesher.MAX_QUADS * 4]; suv = new Vector2[MineMesher.MAX_QUADS * 4];
            scol = new Color[MineMesher.MAX_QUADS * 4]; stri = new int[MineMesher.MAX_QUADS * 6];
            pad = new byte[MineMesher.PAD * MineMesher.PAD * MineMesher.PAD];
            zeroT = new int[MineMesher.MAX_QUADS * 6];
            int n = GCX * MineGen.CY * GCZ;
            slotOf = new int[n];   // 0 = 割り当て無し、slot+1（埋める初期化が要らない）
            dirtyF = new bool[n]; dirtyQ = new int[8192];
            int pool = chunkFilters != null ? chunkFilters.Length : 0;
            chunkOfSlot = new int[pool]; for (int k = 0; k < pool; k++) chunkOfSlot[k] = -1;
            buildQ = new int[pool * 2]; buildN = 0;
            viewR = 0; while ((2 * (viewR + 1) + 1) * (2 * (viewR + 1) + 1) * MineGen.CY <= pool) viewR++;
            int pp = propPool != null ? propPool.Length : 0;
            shownModel = new int[pp]; shownPos = new Vector3[pp];
            usedM = new int[MineDeco.MODELS];
            sw = new System.Diagnostics.Stopwatch();
        }

        // ================================================================
        public void BeginGenerate(int seed) { BeginGenerate(seed, 1); }
        public void BeginGenerate(int seed, int runRank) { BeginGenerate(seed, runRank, PlayerState.Today()); }

        /// <summary>種 seed の世界にする（同じ種なら何もしない：掘った跡もそのまま）。</summary>
        public void BeginGenerate(int seed, int runRank, int runDay)
        {
            Init();
            int r = runRank < 1 ? 1 : runRank;
            if (seed == currentSeed && r == rank && runDay == genDay && phase != PH_IDLE) return;
            currentSeed = seed; rank = r; genDay = runDay; escOk0 = false; escOk7 = false;
            season = MapCycle.Season(seed, rank);
            biome = MineBiome.Of(seed, rank);
            for (int k = 0; k < MineGen.BLOCK_TYPES; k++) tint[k] = MineBiome.Tint(biome, k);
            evN = RunRules.DrawEvents(seed, rank, ev);
            for (int s = 0; s < RS; s++) { key[s] = -1; ready[s] = false; spropN[s] = 0; }
            ClearUsed(); if (runTag != 0 && savedSeed == runTag) LoadUsed(); lastKey = -2; genSlot = -1; digN = 0; hot = false; hotSlot = -1;
            if (preSeed == seed && preN > 0) { for (int i = 0; i < preN; i++) Log(preLog[i]); preN = 0; preSeed = -1; }   // 作る前に届いていた記録
            for (int s2 = 0; s2 < chunkOfSlot.Length; s2++)
            {
                int c = chunkOfSlot[s2];
                if (c >= 0) slotOf[c] = 0;
                chunkOfSlot[s2] = -1;
                if (chunkFilters[s2] != null) chunkFilters[s2].mesh.Clear();
                if (chunkColliders[s2] != null) chunkColliders[s2].sharedMesh = null;
            }
            buildN = 0; dirtyN = 0; lastCol = int.MinValue;
            HideProps();
            if (safetyFloor != null) safetyFloor.SetActive(true);
            phase = 1;
        }

        public bool IsReady() { return phase == PH_READY; }

        public float Progress()
        {
            if (phase == PH_READY) return 1f;
            if (genSlot >= 0 && genRX == MineGen.START_R && genRZ == MineGen.START_R) return 0.95f * gphase / G_DONE;
            return 0f;
        }

        public bool Unbreakable(int block) { return MineBiome.Unbreakable(biome, block); }

        // ================================================================
        void Update()
        {
            SendLogPage();
            CatchWatch();
            if (phase == PH_IDLE || buf == null) return;
            sw.Reset(); sw.Start();
            // 1) 区域を作る（予算の中で。自分のいる区域・入口の区域を作っている時は多めに）
            if (genSlot < 0) PickRegion();
            float budget = frameBudgetMs;
            if (genSlot >= 0)
            {
                Vector3 c = Center();
                if (genRX == Mathf.Clamp((int)c.x >> 7, 0, WR - 1) && genRZ == Mathf.Clamp((int)c.z >> 7, 0, WR - 1)) budget = frameBudgetMs * 1.75f;
            }
            // 2) 表示：掘った所の作り直しを先に 1 つ（手ごたえ）。あとは同じ時間の予算の中で
            Stream(false);
            int done = 0;
            if (dirtyN > 0) { int c = dirtyQ[--dirtyN]; dirtyF[c] = false; Rebuild(c); done++; }
            while (genSlot >= 0 && sw.ElapsedMilliseconds < budget) Work();
            while (dirtyN > 0 && done < rebuildsPerFrame && sw.ElapsedMilliseconds < budget) { int c = dirtyQ[--dirtyN]; dirtyF[c] = false; Rebuild(c); done++; }
            while (buildN > 0 && done < rebuildsPerFrame + 2 && (done == 0 || sw.ElapsedMilliseconds < budget)) { Rebuild(buildQ[--buildN]); done++; }
            if (phase != PH_READY && StartReady() && buildN == 0)
            {
                phase = PH_READY;
                if (safetyFloor != null) safetyFloor.SetActive(false);
                nextProps = 0f;
            }
            if (hot) HotStep();
            // 3) 小物（2 秒ごとに近い順で割り当て直す。1 フレーム 1 段）
            if (propPass < 0 && Time.time > nextProps) { propPass = 0; propCenter = Center(); for (int m = 0; m < usedM.Length; m++) usedM[m] = 0; for (int s = 0; s < RS; s++) { bool[] on = propOn[s]; for (int i = 0; i < on.Length; i++) on[i] = false; } }
            if (propPass >= 0) PropStep();
            sw.Stop();
        }

        bool StartReady() { int s = SlotOfKey(MineGen.START_R + MineGen.START_R * WR); return s >= 0 && ready[s]; }

        /// <summary>自分のまわりの中心（鉱山にいなければ入口）。ブロック単位。</summary>
        Vector3 Center()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && run != null && run.InMine()) return mineRoot.InverseTransformPoint(lp.GetPosition());
            return new Vector3(MineGen.START_R * MineGen.SX + MineGen.ENTRY_X, MineGen.ENTRY_FLOOR_Y, MineGen.START_R * MineGen.SZ + MineGen.ENTRY_Z);
        }

        int SlotOfKey(int k)
        {
            if (k == lastKey) return lastSlot;
            for (int s = 0; s < RS; s++) if (key[s] == k) { lastKey = k; lastSlot = s; return s; }
            return -1;
        }

        /// <summary>まだ無い近くの区域を 1 つ選んで作り始める（自分のいる区域 → まわりの 8 つ）。</summary>
        void PickRegion()
        {
            Vector3 c = Center();
            int crx = Mathf.Clamp((int)c.x / MineGen.SX, 0, WR - 1), crz = Mathf.Clamp((int)c.z / MineGen.SZ, 0, WR - 1);
            int bestK = -1, bestD = 99;
            for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
            {
                int rx = crx + dx, rz = crz + dz;
                if (rx < 0 || rz < 0 || rx >= WR || rz >= WR) continue;
                int k = rx + rz * WR;
                if (SlotOfKey(k) >= 0) continue;
                int d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; bestK = k; }
            }
            // いる区域が入口の区域でなくても、入口の区域はいつも作っておく（帰り道）
            if (bestK < 0 && SlotOfKey(MineGen.START_R + MineGen.START_R * WR) < 0) bestK = MineGen.START_R + MineGen.START_R * WR;
            if (bestK < 0) return;
            // 空いている枠、なければ一番遠い区域の枠（入口の区域は残す）
            int slot = -1, far = -1;
            for (int s = 0; s < RS; s++)
            {
                if (key[s] < 0) { slot = s; break; }
                int kx = key[s] % WR, kz = key[s] / WR;
                if (key[s] == MineGen.START_R + MineGen.START_R * WR) continue;
                int d = (kx - crx) * (kx - crx) + (kz - crz) * (kz - crz);
                if (d > 2 && d > far) { far = d; slot = s; }
            }
            if (slot < 0) return;
            if (key[slot] >= 0) UnloadSlot(slot);
            key[slot] = bestK; ready[slot] = false; lastKey = -2;
            genSlot = slot; genRX = bestK % WR; genRZ = bestK / WR;
            blocks = buf[slot];
            gphase = G_LAYERS; gstep = 0;
        }

        void UnloadSlot(int s)
        {
            // 表示していた区画を外す
            int ox = (key[s] % WR) * (MineGen.SX / MineGen.CS), oz = (key[s] / WR) * (MineGen.SZ / MineGen.CS);
            for (int cz = 0; cz < MineGen.CZ; cz++) for (int cx = 0; cx < MineGen.CX; cx++) for (int cy = 0; cy < MineGen.CY; cy++)
            {
                int c = ChunkIndex(ox + cx, cy, oz + cz);
                if (slotOf[c] > 0) { chunkFilters[slotOf[c] - 1].mesh.Clear(); chunkColliders[slotOf[c] - 1].sharedMesh = null; }
            }
            ready[s] = false; spropN[s] = 0; key[s] = -1; lastKey = -2;
            nextProps = 0f;
        }

        // ---- 区域を少しずつ作る（MineGen.GenerateRegion と同じ順）----
        void Work()
        {
            bool start = genRX == MineGen.START_R && genRZ == MineGen.START_R;
            int rs = MineGen.RegionSeed(currentSeed, genRX, genRZ);
            if (gphase == G_LAYERS)
            {
                MineGen.Seed(rng, rs); MineGen.Seed(trng, MineGen.RegionSeed(MapCycle.TERRAIN_SEED, genRX, genRZ));
                MineGen.FillLayers(blocks); if (start) MineGen.CarveEntry(blocks);
                gcount[0] = 0; for (int i = 0; i < gcenters.Length; i++) gcenters[i] = 0; for (int i = 0; i < placed.Length; i++) placed[i] = 0;
                gphase = G_WORMS; gstep = 0; return;
            }
            if (gphase == G_WORMS && biome == MineBiome.MAZE)
            {
                if (gstep < MineGen.SY) MineBiome.FillSlab(blocks, gstep); else MineBiome.CarveFloor(blocks, gstep - MineGen.SY, rs);
                if (++gstep >= MineGen.SY + MineBiome.Floors()) { MineGen.CarveConnectors(blocks, genRX, genRZ, WR); if (start) MineGen.CarveEntry(blocks); gphase = G_ATMOS; gstep = 0; }
                return;
            }
            if (gphase == G_WORMS) { MineGen.CarveWorm(blocks, trng, gstep++); if (gstep >= MineGen.WORMS) { gphase = G_ROOMS; gstep = 0; } return; }
            if (gphase == G_ROOMS) { if (gstep < MineGen.ROOMS) MineGen.CarveRoom(blocks, trng); else MineGen.CarveGiantRoom(blocks, trng); if (++gstep >= MineGen.ROOMS + MineGen.GIANT_ROOMS) { gphase = G_CONNECT; gstep = 0; } return; }
            if (gphase == G_CONNECT) { MineGen.CarveConnectors(blocks, genRX, genRZ, WR); if (start) MineGen.CarveHubToEntry(blocks, genRX, genRZ); gphase = G_STRUCT; return; }
            if (gphase == G_STRUCT) { MineDeco.PlaceStructures(blocks, rng, rank, gprops, gcount, placed, gcenters); gphase = G_ATMOS; return; }
            if (gphase == G_ATMOS) { MineDeco.PlaceAtmosphere(blocks, rng, gprops, gcount, gcenters); gphase = G_GRAVEL; gstep = 0; return; }
            if (gphase == G_GRAVEL) { MineGen.PlaceGravel(blocks, rng); if (++gstep >= MineGen.GRAVEL_BLOBS) { gphase = G_VEINS; gstep = 0; } return; }
            if (gphase == G_VEINS) { MineGen.PlaceVein(blocks, rng); if (++gstep >= MineGen.VEINS * MapCycle.VeinPercent(season) / 100) { gphase = G_EVENTS; gstep = 0; } return; }
            if (gphase == G_EVENTS)
            {
                MineEvents.Apply(blocks, rng, rank, ev, evN, MineEvents.BestOre(genDay), gprops, gcount, placed, gcenters);
                MineDeco.SupportFloors(blocks, gcenters);
                if (start) { MineGen.CarveEntry(blocks); MineDeco.StairLights(blocks, gprops, gcount); }
                MineDeco.DangerVeins(blocks, gcenters);
                gphase = G_SEASON; gstep = 0; return;
            }
            if (gphase == G_SEASON)
            {
                MineSeason.ApplySlab(blocks, season, currentSeed, gstep);
                if (++gstep >= MineGen.SY) { if (start) MineGen.CarveEntry(blocks); gphase = biome != MineBiome.NONE ? G_BIOME : G_PILLARS; gstep = 0; }
                return;
            }
            if (gphase == G_BIOME)
            {
                MineBiome.TransformSlab(blocks, biome, currentSeed, gstep);
                if (++gstep >= MineGen.SY) { if (start) MineGen.CarveEntry(blocks); gphase = G_PILLARS; gstep = 0; }
                return;
            }
            if (gphase == G_PILLARS)
            {
                int s = genSlot;
                spillN[s] = 0;
                for (int i = 0; i < MineDeco.MAX_PILLARS; i++) { spillDug[s][i] = 0; spillDown[s][i] = false; spillSent[s][i] = false; }
                if (biome != MineBiome.MAZE) { spillN[s] = MineDeco.Pillars(blocks, rs, spill[s]); MineDeco.GiantOres(blocks, rs); }
                // 小物と生成物の場所を枠へ
                spropN[s] = gcount[0] < MineDeco.MAX_PROPS ? gcount[0] : MineDeco.MAX_PROPS;
                System.Array.Copy(gprops, sprops[s], spropN[s] * MineDeco.PROP_STRIDE);
                System.Array.Copy(gcenters, scenters[s], gcenters.Length);
                gphase = G_REPLAY; gstep = 0; return;
            }
            if (gphase == G_REPLAY)
            {
                // 掘った記録のうち、この区域の分を届いた順に当て直す（崩れる前触れ・揺れは出さない）
                ready[genSlot] = true;   // BlockAt・SetBlock が使えるように
                int k0 = genRX + genRZ * WR;
                if (genRX == MineGen.START_R && genRZ == MineGen.START_R) { esc0 = FindEscape(0); escOk0 = true; esc7 = FindEscape(7); escOk7 = true; }
                replaying = true;
                for (int i = 0; i < digN; i++) ApplyEntry(digLog[i], k0, false);
                replaying = false;
                gphase = hot ? G_HOT : G_DONE; gstep = 0; return;
            }
            if (gphase == G_HOT)
            {
                HotSlab(genSlot, gstep);
                if (++gstep >= MineGen.SY) gphase = G_DONE;
                return;
            }
            if (gphase == G_DONE)
            {
                int s = genSlot;
                genSlot = -1;
                // この区域と、まわり 1 区画の表示を作り直す（隣の区域との境目の面）
                int ox = genRX * MineGen.CX, oz = genRZ * MineGen.CZ;
                for (int cz = -1; cz <= MineGen.CZ; cz++) for (int cx = -1; cx <= MineGen.CX; cx++)
                {
                    int gx = ox + cx, gz = oz + cz;
                    if (gx < 0 || gz < 0 || gx >= GCX || gz >= GCZ) continue;
                    for (int cy = 0; cy < MineGen.CY; cy++) MarkDirty(ChunkIndex(gx, cy, gz));
                }
                nextProps = 0f;
                return;
            }
        }

        // ---- 掘った記録の受け渡し（相手ごと・連番・届いた確認つき）----
        public override void OnPlayerJoined(VRCPlayerApi p)
        {
            if (p == null || p.isLocal || !Networking.IsOwner(gameObject)) return;
            Enqueue(p.playerId, 0);
        }

        void Enqueue(int id, int from)
        {
            for (int i = 0; i < joinN; i++) if (joinQ[i] == id) { joinFrom[i] = from; return; }
            if (sendTarget == id) { sendTarget = -1; sendCursor = -1; inflightN = -1; }
            if (joinN >= joinQ.Length) return;
            joinQ[joinN] = id; joinFrom[joinN] = from; joinN++;
            if (sendNext < Time.time + 1f) sendNext = Time.time + 1f;   // 入った人の準備を少し待つ
        }

        /// <summary>受け取り側：途切れた・持ち主が抜けた時に続きを頼む。</summary>
        [NetworkCallable(4)]
        public void NetRequestLog(int id, int from)
        {
            if (!Networking.IsOwner(gameObject)) return;
            VRCPlayerApi c = NetworkCalling.CallingPlayer;
            if (c == null || c.playerId != id || from < 0) return;
            Enqueue(id, from);
        }

        void SendLogPage()
        {
            if (!Networking.IsOwner(gameObject) || digLog == null || Time.time < sendNext || inflightN >= 0) return;
            if (sendTarget < 0)
            {
                if (joinN == 0) return;
                sendTarget = joinQ[0]; sendCursor = joinFrom[0];
                for (int i = 1; i < joinN; i++) { joinQ[i - 1] = joinQ[i]; joinFrom[i - 1] = joinFrom[i]; }
                joinN--;
                if (VRCPlayerApi.GetPlayerById(sendTarget) == null) { sendTarget = -1; return; }
                sendEnd = digN; sendSession++;   // この時点までを送る（以後は生の知らせで届く）
                if (sendCursor > sendEnd) sendCursor = sendEnd;
            }
            int n = sendEnd - sendCursor; if (n > pData.Length) n = pData.Length; if (n < 0) n = 0;
            if (n > 0) System.Array.Copy(digLog, sendCursor, pData, 0, n);
            pSeed = currentSeed; pBase = sendCursor; pTotal = sendEnd; pN = n; pTarget = sendTarget; pSession = sendSession;
            inflightN = n;
            RequestSerialization();
            sendNext = Time.time + 0.2f;
        }

        public override void OnPostSerialization(VRC.Udon.Common.SerializationResult r)
        {
            if (inflightN < 0) return;
            int n = inflightN; inflightN = -1;
            if (!r.success) { sendNext = Time.time + 0.5f; return; }   // 届かなかった：同じページをもう一度
            sendCursor += n;
            if (sendCursor >= sendEnd) { sendTarget = -1; sendCursor = -1; }
        }

        public override void OnOwnershipTransferred(VRCPlayerApi p)
        {
            sendTarget = -1; sendCursor = -1; inflightN = -1; joinN = 0;
            if (Networking.IsOwner(gameObject)) catching = false;   // 自分が持ち主：自分の記録が正
        }

        public bool IsCatching() { return catching && !Networking.IsOwner(gameObject); }

        void CatchWatch()
        {
            if (!catching) return;
            if (Networking.IsOwner(gameObject)) { catching = false; return; }
            if (lastProgress < 0f) { lastProgress = Time.time; return; }
            if (Time.time - lastProgress > 6f)
            {
                lastProgress = Time.time;
                VRCPlayerApi me = Networking.LocalPlayer;
                if (me != null) SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetRequestLog), me.playerId, expectNext);
            }
        }

        public override void OnDeserialization()
        {
            if (!catching || pData == null) return;
            VRCPlayerApi me = Networking.LocalPlayer;
            if (me == null || pTarget != me.playerId) return;   // ほかの人あての分
            if (pBase != expectNext) return;                     // 抜けた：続きは CatchWatch が頼み直す
            if (pSession != mySession) mySession = pSession;
            lastProgress = Time.time;
            if (pSeed == currentSeed && buf != null)
            {
                for (int i = 0; i < pN; i++) { Log(pData[i]); ApplyEntry(pData[i], -1, false); }
            }
            else PreStore(pSeed, pData, pN);
            expectNext = pBase + pN;
            if (expectNext >= pTotal) catching = false;
        }

        /// <summary>まだその種の世界を作っていない：取っておいて、作るときに当てる。</summary>
        void PreStore(int seed, int[] src, int n)
        {
            if (preSeed != seed) { preSeed = seed; preN = 0; }
            if (preN + n > preLog.Length) { int[] nl = new int[(preN + n) * 2 + 16]; System.Array.Copy(preLog, nl, preN); preLog = nl; }
            System.Array.Copy(src, 0, preLog, preN, n); preN += n;
        }
        int[] one = new int[1];

        // ================================================================
        // ブロック（世界の座標）
        // ================================================================
        public int BlockAt(int x, int y, int z)
        {
            if (y < 0 || y >= MineGen.SY || x < 0 || z < 0 || x >= WX || z >= WZ) return MineGen.BLACKROCK;
            int s = SlotOfKey((x >> 7) + (z >> 7) * WR);
            if (s < 0 || !ready[s]) return MineGen.STONE;
            return buf[s][(x & 127) + (z & 127) * MineGen.SX + y * MineGen.LAYER];
        }

        /// <summary>掘ってよい所か（世界の中・区域ができている・一番上と一番下ではない）。</summary>
        bool Diggable(int x, int y, int z)
        {
            if (y <= 0 || y >= MineGen.SY - 1 || x <= 0 || z <= 0 || x >= WX - 1 || z >= WZ - 1) return false;
            int s = SlotOfKey((x >> 7) + (z >> 7) * WR);
            return s >= 0 && ready[s];
        }

        public void ToBlock(Vector3 world, int[] out3)
        {
            Vector3 l = mineRoot.InverseTransformPoint(world);
            out3[0] = Mathf.FloorToInt(l.x); out3[1] = Mathf.FloorToInt(l.y); out3[2] = Mathf.FloorToInt(l.z);
        }

        public Vector3 BlockCenter(int x, int y, int z) { return mineRoot.TransformPoint(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f)); }

        public static int EntryGX() { return MineGen.START_R * MineGen.SX + MineGen.ENTRY_X; }
        public static int EntryGZ() { return MineGen.START_R * MineGen.SZ + MineGen.ENTRY_Z; }

        public Vector3 EntryPosition()
        {
            return mineRoot.TransformPoint(new Vector3(EntryGX() + 0.5f, MineGen.ENTRY_FLOOR_Y + 0.05f, EntryGZ() - 2.5f));
        }

        /// <summary>崩落シーズンの脱出地点：入口から離れた浅い床（種から決まる、全員同じ）。見つからなければ入口。</summary>
        public Vector3 EscapePoint() { return EscapePoint(0); }

        /// <summary>salt を変えると別の場所（トロッコが壊れて動いた先など）。</summary>
        public Vector3 EscapePoint(int salt)
        {
            if (salt == 0 && escOk0) return esc0;
            if (salt == 7 && escOk7) return esc7;
            return FindEscape(salt);
        }
        Vector3 esc0, esc7; bool escOk0, escOk7;

        /// <summary>入口の区域だけで探す（掘った跡に左右されないよう、当て直しの前に 1 回。だれの端末でも同じ場所）。</summary>
        Vector3 FindEscape(int salt)
        {
            int ex = EntryGX(), ez = EntryGZ();
            int k0 = RegionKey(ex, ez);
            for (int t = 0; t < 400; t++)
            {
                float a = PropMath.Hash01(t, 1 + salt, 2, currentSeed, 81) * 6.2832f, d = 30f + PropMath.Hash01(t, 3, 4 + salt, currentSeed, 82) * 30f;
                int x = ex + (int)(Mathf.Cos(a) * d), z = ez + (int)(Mathf.Sin(a) * d);
                if (x < 1 || z < 1 || RegionKey(x, z) != k0) continue;
                for (int y = MineGen.SY - 8; y > MineGen.SY - 48; y--)
                {
                    if (BlockAt(x, y, z) == MineGen.AIR && BlockAt(x, y + 1, z) == MineGen.AIR && BlockAt(x, y + 2, z) == MineGen.AIR && MineGen.IsGround((byte)BlockAt(x, y - 1, z)))
                        return BlockCenter(x, y, z) - Vector3.up * 0.5f;
                }
            }
            return EntryPosition();
        }

        public Quaternion EntryRotation()
        {
            Vector3 f = mineRoot.TransformVector(Vector3.forward); f.y = 0f;
            return Quaternion.LookRotation(f.normalized, Vector3.up);
        }

        // ---- 区域ごとの中身（敵は区域の中の座標で動く）----
        /// <summary>世界の (x, z) を含む区域のブロック（できていなければ null）。区域の中の座標は x - RegionOrigin(x)。</summary>
        public byte[] RegionBlocks(int x, int z) { int s = SlotOfKey(RegionKey(x, z)); return s >= 0 && ready[s] ? buf[s] : null; }
        public int[] RegionCenters(int x, int z) { int s = SlotOfKey(RegionKey(x, z)); return s >= 0 && ready[s] ? scenters[s] : null; }
        public static int RegionKey(int x, int z) { return Mathf.Clamp(x >> 7, 0, WR - 1) + Mathf.Clamp(z >> 7, 0, WR - 1) * WR; }
        public static int RegionOrigin(int x) { return (Mathf.Clamp(x, 0, WX - 1) >> 7) << 7; }

        // 入口の区域（前の 1 つの鉱山と同じ使い方。生成物・小物の部品）
        public byte[] Blocks() { return RegionBlocks(EntryGX(), EntryGZ()); }
        public int[] Centers() { return RegionCenters(EntryGX(), EntryGZ()); }

        /// <summary>ブロックの場所がどの生成物の中か（無ければ -1）。</summary>
        public int StructureAt(int x, int y, int z)
        {
            int s = SlotOfKey(RegionKey(x, z));
            if (s < 0 || !ready[s]) return -1;
            return MineDeco.StructureAt(scenters[s], x - RegionOrigin(x), y, z - RegionOrigin(z));
        }

        // ---- 入口の区域の小物（部品を落とす GadgetController）。座標は世界 ----
        public int PropCount() { int s = SlotOfKey(MineGen.START_R + MineGen.START_R * WR); return s >= 0 && ready[s] ? spropN[s] : 0; }
        public int PropModel(int i) { int s = SlotOfKey(MineGen.START_R + MineGen.START_R * WR); return s >= 0 ? sprops[s][i * MineDeco.PROP_STRIDE] : -1; }
        public Vector3 PropPosition(int i)
        {
            int s = SlotOfKey(MineGen.START_R + MineGen.START_R * WR);
            if (s < 0) return Vector3.zero;
            int b = i * MineDeco.PROP_STRIDE; int[] p = sprops[s];
            return mineRoot.TransformPoint(new Vector3(p[b + 1] / 16f + MineGen.START_R * MineGen.SX, p[b + 2] / 16f, p[b + 3] / 16f + MineGen.START_R * MineGen.SZ));
        }

        // ================================================================
        // 掘る
        // ================================================================
        public static int Pack(int x, int y, int z) { return y | (z << 7) | (x << 18); }
        static int KeyOfPacked(int p) { return ((p >> 18) >> 7) + (((p >> 7) & 2047) >> 7) * WR; }

        void Log(int v)
        {
            if (digN >= digLog.Length)
            {
                if (digLog.Length >= 1 << 20) return;
                int[] nl = new int[digLog.Length * 2]; System.Array.Copy(digLog, nl, digN); digLog = nl;
            }
            digLog[digN++] = v;
        }

        /// <summary>掘る（自分の手元ですぐ消して、ほかの人に送る）。消す前のブロックを返す（掘れなければ 0）。</summary>
        public int Dig(int x, int y, int z)
        {
            if (!Diggable(x, y, z)) return 0;
            int b = BlockAt(x, y, z);
            if (b == MineGen.AIR) return 0;
            int p = Pack(x, y, z);
            Log(p);
            ApplyDigPacked(p, true);
            RebuildNow(x, y, z);
            CheckCollapses();
            SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(NetDig), p, currentSeed);
            return b;
        }

        [NetworkCallable(30)]
        public void NetDig(int packed, int seed)
        {
            if (packed < 0) return;
            if (seed != currentSeed || buf == null) { one[0] = packed; PreStore(seed, one, 1); return; }
            int x = packed >> 18, z = (packed >> 7) & 2047, y = packed & 127;
            if (y <= 0 || y >= MineGen.SY - 1 || x <= 0 || z <= 0 || x >= WX - 1 || z >= WZ - 1) return;
            int s = SlotOfKey(RegionKey(x, z));
            if (s >= 0 && ready[s] && Unbreakable(buf[s][(x & 127) + (z & 127) * MineGen.SX + y * MineGen.LAYER])) return;
            Log(packed);
            ApplyDigPacked(packed, true);   // 崩れるかは掘った本人が決めて NetCollapse で知らせる（人数分重ならないように）
        }

        void ApplyDigPacked(int p, bool fx)
        {
            int x = p >> 18, z = (p >> 7) & 2047, y = p & 127;
            int s = SlotOfKey(RegionKey(x, z));
            if (s < 0 || !ready[s]) return;   // 読み込んでいない区域：記録だけ（読み込んだら当てる）
            int lx = x & 127, lz = z & 127;
            int i = lx + lz * MineGen.SX + y * MineGen.LAYER;
            if (buf[s][i] == MineGen.AIR) return;
            buf[s][i] = MineGen.AIR;
            int pi = MineDeco.PillarAt(spill[s], spillN[s], lx, y, lz);
            if (pi >= 0 && !spillDown[s][pi])
            {
                spillDug[s][pi]++;
                if (spillDug[s][pi] == MineDeco.PILLAR_COLLAPSE - 1 && fx && !replaying) Creak(s, pi);
            }
            MarkAround(x, y, z);
        }

        // ---- 記録 1 件を当てる。onlyKey >= 0 ならその区域の分だけ（作り直しの当て直し）----
        //   正 = 掘った所、-(code+1)：code < BLAST_BASE は崩れた柱、それ以上は爆薬の中心（BLAST_BASE + Pack）
        const int BLAST_BASE = WR * WR * MineDeco.MAX_PILLARS;
        void ApplyEntry(int v, int onlyKey, bool fx)
        {
            if (v >= 0) { if (onlyKey < 0 || KeyOfPacked(v) == onlyKey) ApplyDigPacked(v, fx); return; }
            int code = -v - 1;
            if (code >= BLAST_BASE) { ApplyBlast(code - BLAST_BASE, onlyKey); return; }
            int k = code / MineDeco.MAX_PILLARS;
            if (onlyKey >= 0 && k != onlyKey) return;
            int s = SlotOfKey(k);
            if (s >= 0 && ready[s]) Collapse(s, code % MineDeco.MAX_PILLARS, fx);
        }

        /// <summary>爆薬を記録して、今ある区域に当てる（まだ無い区域は作るときに当て直す。全員が同じ記録を持つ）。</summary>
        public void QueueBlast(int x, int y, int z)
        {
            if (buf == null) return;
            int p = Pack(x, y, z);
            Log(-(BLAST_BASE + p) - 1);
            ApplyBlast(p, -1);
        }

        void ApplyBlast(int packed, int onlyKey)
        {
            int x0 = packed >> 18, z0 = (packed >> 7) & 2047, y0 = packed & 127;
            int r = GadgetMath.BOMB_RADIUS;
            for (int dy = -r; dy <= r; dy++) for (int dz = -r; dz <= r; dz++) for (int dx = -r; dx <= r; dx++)
            {
                int x = x0 + dx, y = y0 + dy, z = z0 + dz;
                if (onlyKey >= 0 && (x < 0 || z < 0 || RegionKey(x, z) != onlyKey)) continue;
                if (!Diggable(x, y, z)) continue;
                int b = BlockAt(x, y, z);
                if (b == MineGen.AIR || PickaxeMath.BlockHardness(b) <= 0 || PickaxeMath.BlockHardness(b) >= 5 || Unbreakable(b)) continue;
                ApplyDigPacked(Pack(x, y, z), !replaying);
            }
        }

        /// <summary>自分の手元だけで消す（爆薬の 1 マス。記録は QueueBlast の 1 件にまとめてある）。</summary>
        public void DigLocal(int x, int y, int z)
        {
            if (!Diggable(x, y, z) || BlockAt(x, y, z) == MineGen.AIR) return;
            ApplyDigPacked(Pack(x, y, z), true);
        }

        /// <summary>爆薬の記録だけ残す（壊すのは呼んだ側が DigLocal で）。</summary>
        public void LogBlast(int x, int y, int z) { if (buf != null) Log(-(BLAST_BASE + Pack(x, y, z)) - 1); }

        // ---- 崩れる柱（区域ごと。知らせは code = 区域の番号 × MAX_PILLARS + 柱の番号）----
        public void CheckCollapses()
        {
            for (int s = 0; s < RS; s++)
            {
                if (!ready[s]) continue;
                for (int i = 0; i < spillN[s]; i++)
                {
                    if (spillDown[s][i] || spillSent[s][i] || spillDug[s][i] < MineDeco.PILLAR_COLLAPSE) continue;
                    spillSent[s][i] = true;
                    SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetCollapse), key[s] * MineDeco.MAX_PILLARS + i, currentSeed);
                    if (run != null && run.enemies != null) run.enemies.Noise(PillarFoot(s, i), EnemyMath.NOISE_BLAST);
                }
            }
        }

        [NetworkCallable(5)]
        public void NetCollapse(int code, int seed)
        {
            if (seed != currentSeed || code < 0 || buf == null) return;
            int s = SlotOfKey(code / MineDeco.MAX_PILLARS);
            if (s >= 0 && ready[s] && (code % MineDeco.MAX_PILLARS >= spillN[s] || spillDown[s][code % MineDeco.MAX_PILLARS])) return;   // もう崩れた
            Log(-(code + 1));
            if (s >= 0 && ready[s]) Collapse(s, code % MineDeco.MAX_PILLARS, true);
        }

        Vector3 PillarTop(int s, int i) { int[] p = spill[s]; int ox = (key[s] % WR) * MineGen.SX, oz = (key[s] / WR) * MineGen.SZ; return BlockCenter(ox + p[i * 4] + 1, p[i * 4 + 3] - 1, oz + p[i * 4 + 1] + 1); }
        Vector3 PillarFoot(int s, int i) { int[] p = spill[s]; int ox = (key[s] % WR) * MineGen.SX, oz = (key[s] / WR) * MineGen.SZ; return BlockCenter(ox + p[i * 4] + 1, p[i * 4 + 2], oz + p[i * 4 + 1] + 1); }

        void Creak(int s, int i)
        {
            if (dust != null) { dust.transform.position = PillarTop(s, i); dust.Emit(25); }
            if (collapseSound != null) { collapseSound.transform.position = PillarTop(s, i); collapseSound.pitch = 1.6f; collapseSound.PlayOneShot(collapseSound.clip, 0.35f); }
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (hud != null && lp != null && Vector3.Distance(lp.GetPosition(), PillarFoot(s, i)) < 12f) hud.Shake(0.15f);
        }

        void Collapse(int s, int i, bool fx)
        {
            if (i >= spillN[s] || spillDown[s][i]) return;
            spillDown[s][i] = true;
            int[] p = spill[s];
            int ox = (key[s] % WR) * MineGen.SX, oz = (key[s] / WR) * MineGen.SZ;
            int px = ox + p[i * 4], pz = oz + p[i * 4 + 1], y0 = p[i * 4 + 2], y1 = p[i * 4 + 3];
            for (int dx = 0; dx < 2; dx++) for (int dz = 0; dz < 2; dz++) for (int y = y0; y < y1; y++) SetBlock(px + dx, y, pz + dz, MineGen.AIR);
            for (int dx = -2; dx <= 3; dx++) for (int dz = -2; dz <= 3; dz++)
            {
                float r = PropMath.Hash01(currentSeed, px + dx, y0, pz + dz, 55);
                bool inner = dx >= -1 && dx <= 2 && dz >= -1 && dz <= 2;
                if (BlockAt(px + dx, y0, pz + dz) == MineGen.AIR && (inner || r < 0.6f)) SetBlock(px + dx, y0, pz + dz, MineGen.GRAVEL);
                if (inner && r < 0.5f && BlockAt(px + dx, y0 + 1, pz + dz) == MineGen.AIR) SetBlock(px + dx, y0 + 1, pz + dz, MineGen.GRAVEL);
            }
            Vector3 foot = PillarFoot(s, i);
            UnburyLocal();
            if (!fx) return;
            if (dust != null) { dust.transform.position = foot + Vector3.up * 2f; dust.Emit(120); }
            if (collapseSound != null) { collapseSound.transform.position = foot; collapseSound.pitch = 1f; collapseSound.PlayOneShot(collapseSound.clip, 1f); }
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null) return;
            Vector3 me = lp.GetPosition();
            float d = Vector3.Distance(new Vector3(me.x, 0f, me.z), new Vector3(foot.x, 0f, foot.z));
            if (hud != null && d < 30f) hud.Shake(Mathf.Lerp(0.9f, 0.2f, d / 30f));
            if (run != null && run.InMine() && d < 3.5f && Mathf.Abs(me.y - foot.y) < 3f) run.Hurt(55f, "COLLAPSE");
        }

        int[] occ3 = new int[3];

        void UnburyLocal()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || run == null || !run.InMine()) return;
            ToBlock(lp.GetPosition() + Vector3.up * 0.1f, occ3);
            int x = occ3[0], y = occ3[1], z = occ3[2];
            if (BlockAt(x, y, z) == MineGen.AIR && BlockAt(x, y + 1, z) == MineGen.AIR) return;
            int k = y;
            while (k < y + 6 && !(BlockAt(x, k, z) == MineGen.AIR && BlockAt(x, k + 1, z) == MineGen.AIR)) k++;
            if (k < y + 6) lp.TeleportTo(BlockCenter(x, k, z) - Vector3.up * 0.45f, lp.GetRotation());
        }

        void SetBlock(int x, int y, int z, byte v)
        {
            if (!Diggable(x, y, z)) return;
            int s = SlotOfKey(RegionKey(x, z));
            buf[s][(x & 127) + (z & 127) * MineGen.SX + y * MineGen.LAYER] = v;
            MarkAround(x, y, z);
        }

        // ---- 期を越えて洞窟にいた：鉱石の一部が高活性鉱石に（全員同じ場所）----
        public void BeginHot() { if (hot || buf == null) return; hot = true; hotSlot = 0; hotY = 0; }
        public bool Hotting() { return hot && hotSlot >= 0; }

        void HotStep()
        {
            if (hotSlot < 0) return;
            while (hotSlot < RS && (!ready[hotSlot] || hotSlot == genSlot)) { hotSlot++; hotY = 0; }
            if (hotSlot >= RS) { hotSlot = -1; return; }
            HotSlab(hotSlot, hotY); HotSlab(hotSlot, hotY + 1);
            hotY += 2;
            if (hotY >= MineGen.SY) { hotSlot++; hotY = 0; }
        }

        void HotSlab(int s, int y)
        {
            if (y <= 0 || y >= MineGen.SY - 1) return;
            byte[] b = buf[s];
            int ox = (key[s] % WR) * MineGen.SX, oz = (key[s] / WR) * MineGen.SZ;
            int row = y * MineGen.LAYER;
            for (int z = 0; z < MineGen.SZ; z++) for (int x = 0; x < MineGen.SX; x++)
            {
                int i = row + z * MineGen.SX + x;
                if (!MineGen.IsOreBlock(b[i]) || !MapCycle.TurnsHot(ox + x, y, oz + z, currentSeed)) continue;
                b[i] = MineGen.HOT_ORE;
                if (ready[s]) MarkDirty(ChunkIndex((ox + x) >> 4, y >> 4, (oz + z) >> 4));
            }
        }

        // ================================================================
        // 表示（近くの区画だけ）
        // ================================================================
        public static int ChunkIndex(int gcx, int cy, int gcz) { return gcx + gcz * GCX + cy * GCX * GCZ; }
        static int CGX(int c) { return c % GCX; }
        static int CGZ(int c) { return (c / GCX) % GCZ; }
        static int CGY(int c) { return c / (GCX * GCZ); }

        void MarkDirty(int c)
        {
            if (c < 0 || c >= slotOf.Length || slotOf[c] <= 0 || dirtyF[c] || dirtyN >= dirtyQ.Length) return;
            dirtyF[c] = true; dirtyQ[dirtyN++] = c;
        }

        void MarkAround(int x, int y, int z)
        {
            int cx = x >> 4, cy = y >> 4, cz = z >> 4, lx = x & 15, ly = y & 15, lz = z & 15;
            MarkDirty(ChunkIndex(cx, cy, cz));
            if (lx == 0 && cx > 0) MarkDirty(ChunkIndex(cx - 1, cy, cz));
            if (lx == 15 && cx < GCX - 1) MarkDirty(ChunkIndex(cx + 1, cy, cz));
            if (ly == 0 && cy > 0) MarkDirty(ChunkIndex(cx, cy - 1, cz));
            if (ly == 15 && cy < MineGen.CY - 1) MarkDirty(ChunkIndex(cx, cy + 1, cz));
            if (lz == 0 && cz > 0) MarkDirty(ChunkIndex(cx, cy, cz - 1));
            if (lz == 15 && cz < GCZ - 1) MarkDirty(ChunkIndex(cx, cy, cz + 1));
        }

        /// <summary>今すぐ作り直す（自分のツルハシで掘ったとき）。</summary>
        void RebuildNow(int x, int y, int z)
        {
            int cx = x >> 4, cy = y >> 4, cz = z >> 4;
            int c = ChunkIndex(cx, cy, cz);
            if (dirtyF[c]) { dirtyF[c] = false; }
            Rebuild(c);
        }

        void Rebuild(int c)
        {
            int slot = slotOf[c] - 1;
            if (slot < 0) return;
            int gcx = CGX(c), gcz = CGZ(c), cy = CGY(c);
            int s0 = SlotOfKey(RegionKey(gcx * 16, gcz * 16));
            Mesh m = chunkFilters[slot].mesh;
            if (s0 < 0 || !ready[s0]) { m.Clear(); chunkColliders[slot].sharedMesh = null; return; }
            // まわり 1 マス付きで集める（区域の中は直接読む）
            int ox = gcx * 16 - 1, oy = cy * 16 - 1, oz = gcz * 16 - 1, P = MineMesher.PAD;
            byte[] b0 = buf[s0];
            int rx0 = (gcx * 16) & ~127, rz0 = (gcz * 16) & ~127;
            int first = -1; bool uniform = true;
            for (int y = 0; y < P; y++)
            {
                int gy = oy + y;
                for (int z = 0; z < P; z++)
                {
                    int gz = oz + z;
                    for (int x = 0; x < P; x++)
                    {
                        int gx = ox + x;
                        byte v;
                        if (gy < 0 || gy >= MineGen.SY) v = MineGen.BLACKROCK;
                        else if (gx >= rx0 && gx < rx0 + 128 && gz >= rz0 && gz < rz0 + 128) v = b0[(gx - rx0) + (gz - rz0) * MineGen.SX + gy * MineGen.LAYER];
                        else v = (byte)BlockAt(gx, gy, gz);
                        pad[x + z * P + y * P * P] = v;
                        if (uniform) { if (first < 0) first = v; else if (v != first) uniform = false; }
                    }
                }
            }
            // 全部空気・全部同じブロック：面は出ない（面を作る処理を飛ばす）
            int q = uniform ? 0 : MineMesher.BuildPadded(pad, u0, v0, u1, v1, sv, suv, scol, stri, tint);
            if (q < 0) q = MineMesher.MAX_QUADS;
            m.Clear();
            if (q > 0)
            {
                // 大きさの段（64・128・…面）ごとの配列を使い回す（作り直すたびに配列を作らない）。余りの三角形は 0 で潰す
                int bk = 0, cap = 64; while (cap < q && cap < MineMesher.MAX_QUADS) { cap *= 2; bk++; }
                if (cap > MineMesher.MAX_QUADS) cap = MineMesher.MAX_QUADS;
                if (bkV[bk] == null || bkV[bk].Length != cap * 4)
                {
                    bkV[bk] = new Vector3[cap * 4]; bkUv[bk] = new Vector2[cap * 4]; bkCol[bk] = new Color[cap * 4]; bkT[bk] = new int[cap * 6];
                }
                int nv = q * 4, nt = q * 6;
                Vector3[] v2 = bkV[bk]; Vector2[] uv = bkUv[bk]; Color[] col = bkCol[bk]; int[] t = bkT[bk];
                System.Array.Copy(sv, v2, nv); System.Array.Copy(suv, uv, nv); System.Array.Copy(scol, col, nv); System.Array.Copy(stri, t, nt);
                if (nt < t.Length) System.Array.Copy(zeroT, 0, t, nt, t.Length - nt);
                m.vertices = v2; m.uv = uv; m.colors = col; m.triangles = t;
                m.RecalculateNormals(); m.RecalculateBounds();
            }
            MeshCollider mc = chunkColliders[slot];
            mc.sharedMesh = null;
            if (q > 0) mc.sharedMesh = m;
        }

        /// <summary>自分のまわりの区画をプールに割り当てる（列が変わった時だけ）。</summary>
        void Stream(bool force)
        {
            if (chunkOfSlot == null || chunkOfSlot.Length == 0) return;
            Vector3 c0 = Center();
            int ccx = Mathf.Clamp((int)c0.x >> 4, 0, GCX - 1), ccz = Mathf.Clamp((int)c0.z >> 4, 0, GCZ - 1);
            int col = ccx + ccz * GCX;
            if (!force && col == lastCol) return;
            lastCol = col;
            for (int s2 = 0; s2 < chunkOfSlot.Length; s2++)
            {
                int c = chunkOfSlot[s2];
                if (c < 0) continue;
                int dx = CGX(c) - ccx, dz = CGZ(c) - ccz;
                if (dx < -viewR || dx > viewR || dz < -viewR || dz > viewR)
                {
                    slotOf[c] = 0; chunkOfSlot[s2] = -1; dirtyF[c] = false;
                    chunkFilters[s2].mesh.Clear(); chunkColliders[s2].sharedMesh = null;
                }
            }
            int w = 0;
            for (int k = 0; k < buildN; k++) if (slotOf[buildQ[k]] > 0) buildQ[w++] = buildQ[k];
            buildN = w;
            int free = 0;
            for (int r = viewR; r >= 0; r--)
                for (int dz = -r; dz <= r; dz++) for (int dx = -r; dx <= r; dx++)
                {
                    if (dx != -r && dx != r && dz != -r && dz != r) continue;
                    int x = ccx + dx, z = ccz + dz;
                    if (x < 0 || x >= GCX || z < 0 || z >= GCZ) continue;
                    for (int y = 0; y < MineGen.CY; y++)
                    {
                        int c = ChunkIndex(x, y, z);
                        if (slotOf[c] > 0) continue;
                        while (free < chunkOfSlot.Length && chunkOfSlot[free] >= 0) free++;
                        if (free >= chunkOfSlot.Length) return;
                        slotOf[c] = free + 1; chunkOfSlot[free] = c;
                        chunkFilters[free].transform.localPosition = new Vector3(x * MineGen.CS, y * MineGen.CS, z * MineGen.CS);
                        if (buildN < buildQ.Length) buildQ[buildN++] = c;
                    }
                }
        }

        // ================================================================
        // 小物：読み込んだ区域の中から、自分に近い順にモデルごとのプールへ（遠い物の分が足りなくならない）
        // ================================================================
        void HideProps()
        {
            if (propPool == null) return;
            for (int i = 0; i < propPool.Length; i++) if (propPool[i] != null) propPool[i].SetActive(false);
            shownN = 0;
        }

        // ---- 使った小物（宝箱・木箱・結晶など）を覚える：プールの入れ替えで復活しないように（その回の種のあいだ）----
        int[] poolId; int[] usedIds = new int[256]; int usedN;

        public int PropIdOf(GameObject g)
        {
            if (propPool == null || poolId == null) return -1;
            for (int k = 0; k < propPool.Length; k++) if (propPool[k] == g) return poolId[k];
            return -1;
        }

        // 使った小物：回ごと（runTag）。ハッシュ表で引く（2 秒ごとの割り当てで何百回も引くため）
        int[] usedHash = new int[4096]; int usedHashN;   // 0 = 空き、id+1
        public bool IsPropUsed(int id)
        {
            if (id < 0) return false;
            int m = usedHash.Length - 1, h = (id * 40503) & m;
            while (usedHash[h] != 0) { if (usedHash[h] == id + 1) return true; h = (h + 1) & m; }
            return false;
        }
        void HashAdd(int id)
        {
            if ((usedHashN + 1) * 2 > usedHash.Length)
            {
                int[] old = usedHash; usedHash = new int[old.Length * 2]; usedHashN = 0;
                for (int i = 0; i < old.Length; i++) if (old[i] != 0) HashAdd(old[i] - 1);
            }
            int m = usedHash.Length - 1, h = (id * 40503) & m;
            while (usedHash[h] != 0) { if (usedHash[h] == id + 1) return; h = (h + 1) & m; }
            usedHash[h] = id + 1; usedHashN++;
        }
        void ClearUsed() { for (int i = 0; i < usedHash.Length; i++) usedHash[i] = 0; usedHashN = 0; usedN = 0; }

        public void MarkPropUsed(int id)
        {
            if (id < 0 || IsPropUsed(id)) return;
            MarkLoaded(id);
            // 抜けて入り直しても同じ回の宝箱は開いたまま（自分の保存に）
            savedSeed = runTag;
            if (usedN <= MAX_SAVED_USED) { PlayerData.SetInt("bw.useSeed", runTag); PlayerData.SetInt("bw.useN", usedN); PlayerData.SetInt("bw.use" + (usedN - 1), id); }
        }

        const int MAX_SAVED_USED = 2000;
        int savedSeed = -1;

        public override void OnPlayerRestored(VRCPlayerApi p)
        {
            if (p == null || !p.isLocal) return;
            int v;
            if (PlayerData.TryGetInt(p, "bw.useSeed", out v)) savedSeed = v;
            if (savedSeed == runTag && runTag != 0) LoadUsed();
        }

        void LoadUsed()
        {
            VRCPlayerApi lp = Networking.LocalPlayer; if (lp == null) return;
            int n, v;
            if (!PlayerData.TryGetInt(lp, "bw.useN", out n)) return;
            for (int i = 0; i < n && i < MAX_SAVED_USED; i++) if (PlayerData.TryGetInt(lp, "bw.use" + i, out v)) MarkLoaded(v);
        }

        void MarkLoaded(int id)
        {
            if (IsPropUsed(id)) return;
            if (usedN >= usedIds.Length) { int[] n = new int[usedIds.Length * 2]; System.Array.Copy(usedIds, n, usedN); usedIds = n; }
            usedIds[usedN++] = id;
            HashAdd(id);
        }

        // ---- 回（出発ごと）。同じ種でも、前の回に掘った・開けた世界なら作り直す ----
        [System.NonSerialized] public int runTag;
        public void BeginRun(int seed, int runRank, int runDay, int runId)
        {
            Init();
            if (runTag != runId && (digN > 0 || usedN > 0)) phase = PH_IDLE;   // 使った世界：作り直す
            if (runTag != runId) { ClearUsed(); runTag = runId; if (savedSeed == runTag) LoadUsed(); }
            BeginGenerate(seed, runRank, runDay);
        }

        float[] ring = { 10f, 20f, 34f, 56f, 90f };
        int[] propUsedTmp = new int[MineDeco.MODELS];
        /// <summary>小物ごとの仕掛け（MineProp・LootChest。ビルダーが propPool と同じ順に入れる。無い物は null）。</summary>
        public UdonSharpBehaviour[] propLogic;

        void PropStep()
        {
            if (propPool == null || poolStart == null) { propPass = -1; return; }
            if (poolId == null || poolId.Length != propPool.Length) { poolId = new int[propPool.Length]; for (int k = 0; k < poolId.Length; k++) poolId[k] = -1; }
            if (propPass < ring.Length)
            {
                float r0 = propPass == 0 ? -1f : ring[propPass - 1] * ring[propPass - 1], r1 = ring[propPass] * ring[propPass];
                for (int s = 0; s < RS; s++)
                {
                    if (!ready[s]) continue;
                    int ox = (key[s] % WR) * MineGen.SX, oz = (key[s] / WR) * MineGen.SZ;
                    int[] p = sprops[s]; bool[] on = propOn[s];
                    for (int i = 0; i < spropN[s]; i++)
                    {
                        int m = p[i * MineDeco.PROP_STRIDE];
                        if (m < 0 || m >= MineDeco.MODELS || usedM[m] >= MineDeco.MaxOf(m)) continue;
                        float dx = p[i * MineDeco.PROP_STRIDE + 1] / 16f + ox - propCenter.x, dy = p[i * MineDeco.PROP_STRIDE + 2] / 16f - propCenter.y, dz = p[i * MineDeco.PROP_STRIDE + 3] / 16f + oz - propCenter.z;
                        float d = dx * dx + dy * dy * 4f + dz * dz;
                        if (d <= r0 || d > r1) continue;
                        usedM[m]++; on[i] = true;
                    }
                }
                propPass++;
                return;
            }
            // 割り当てた物を置く
            int[] used = propUsedTmp; for (int m0 = 0; m0 < used.Length; m0++) used[m0] = 0;
            shownN = 0;
            for (int s = 0; s < RS; s++)
            {
                if (!ready[s]) continue;
                int ox = (key[s] % WR) * MineGen.SX, oz = (key[s] / WR) * MineGen.SZ;
                int[] p = sprops[s]; bool[] on = propOn[s];
                for (int i = 0; i < spropN[s]; i++)
                {
                    if (!on[i]) continue;
                    int b = i * MineDeco.PROP_STRIDE, m = p[b];
                    int k = poolStart[m] + used[m]; used[m]++;
                    if (k >= propPool.Length || propPool[k] == null) continue;
                    Vector3 lp = new Vector3(p[b + 1] / 16f + ox, p[b + 2] / 16f, p[b + 3] / 16f + oz);
                    int id = key[s] * 65536 + i;
                    bool changed = poolId[k] != id; poolId[k] = id;
                    if (changed)   // 同じ物のままなら動かさない
                    {
                        Transform t = propPool[k].transform;
                        t.localPosition = lp;
                        t.localRotation = Quaternion.Euler(0f, 90f * p[b + 4], 0f);
                    }
                    int kd = PropMath.KindOf(m);
                    bool gone = (kd == PropMath.LOOT || kd == PropMath.EAT || kd == PropMath.CRYSTAL || kd == PropMath.COCOON) && IsPropUsed(id);
                    if (gone) { propPool[k].SetActive(false); continue; }   // 壊した・食べた物は戻さない
                    bool was = propPool[k].activeSelf;
                    if (!was) propPool[k].SetActive(true);
                    if ((changed || !was) && propLogic != null && k < propLogic.Length && propLogic[k] != null) propLogic[k].SendCustomEvent("PoolReset");   // 前に使った物は使った状態で
                    if (shownN < shownModel.Length) { shownModel[shownN] = m; shownPos[shownN] = lp; shownN++; }
                }
            }
            for (int m = 0; m < MineDeco.MODELS; m++)
                for (int k = used[m]; k < MineDeco.MaxOf(m); k++)
                {
                    int j = poolStart[m] + k;
                    if (j < propPool.Length && propPool[j] != null && propPool[j].activeSelf) propPool[j].SetActive(false);
                }
            propPass = -1; nextProps = Time.time + 2f;
        }
    }
}
