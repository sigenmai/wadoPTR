using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;

namespace BlockWorld
{
    /// <summary>
    /// 鉱山の本体：乱数の種から鉱山を作り（1 フレームの予算ごとに少しずつ）、区画の形と当たり判定を付け、掘ったブロックを全員に伝える。
    /// 作り方と形は MineGen・MineMesher（性能の試作 MinePerfTest と同じ）。鉱山の原点（mineRoot）はブロックの (0,0,0) の角。
    /// 掘る：掘った人の手元ですぐ消し、ほかの人へはブロックの位置だけをネットワークのイベントで送る（同じ鉱山の種なので形は同じ）。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class MineWorld : UdonSharpBehaviour
    {
        public MeshFilter[] chunkFilters;
        public MeshCollider[] chunkColliders;
        public Transform mineRoot;
        public float frameBudgetMs = 8f;

        [Header("鉱山の小物（モデルごとに MineDeco.MaxOf 個ずつ、モデルの番号の順に並べたプール）")]
        public GameObject[] propPool;
        public int[] poolStart;            // モデル m のプールの先頭（propPool の添字）

        byte[] blocks;
        int[] rng;
        float[] u0, v0, u1, v1;
        Vector3[] sv; Vector2[] suv; Color[] scol; int[] stri;
        int[] affected;
        int[] slotOf, chunkOfSlot, buildQ; int buildN, viewR, lastCol = int.MinValue;
        System.Diagnostics.Stopwatch sw;

        public const int PH_IDLE = 0, PH_LAYERS = 1, PH_WORMS = 2, PH_ROOMS = 3, PH_GRAVEL = 4, PH_VEINS = 5, PH_MESH = 6, PH_READY = 7,
                         PH_STRUCTURES = 8, PH_ATMOSPHERE = 9, PH_PROPS = 10, PH_EVENTS = 11, PH_BIOME = 12, PH_SEASON = 13;
        byte[] baseBlocks; bool baseReady;   // 基本地形（虫の穴・空洞。いつも同じ）を一度作ったら取っておく
        int[] trng;
        [System.NonSerialized] public int season;
        int hotY = -1;                       // 高活性鉱石に変えている途中の高さ（-1 は無し）
        int[] props, propCount, placed, centers;
        bool[] dirty;                    // 作り直しを待っている区画（1 フレームに少しずつ）
        int[] pending; int pendingN;     // 作っている途中に届いた「掘った」知らせ（できあがってから当てる）
        const int MAX_PENDING = 1024;
        public int rebuildsPerFrame = 3;
        public const int POOL = 648;     // 表示する区画の枠（自分のまわり 9×9 列 × 高さ 8）
        public int Rank() { return rank; }
        [Header("崩れる柱")]
        public AudioSource collapseSound;
        public ParticleSystem dust;
        public RunController run;
        public Hud hud;
        int[] pillars = new int[MineDeco.MAX_PILLARS * 4]; int pillarN;
        int[] pillarDug = new int[MineDeco.MAX_PILLARS];
        bool[] pillarDown = new bool[MineDeco.MAX_PILLARS];
        bool replaying;          // 作っている間に届いた「掘った」を当て直している（崩れる前触れは出さない）

        void PlacePillars()
        {
            pillarN = 0;
            for (int i = 0; i < MineDeco.MAX_PILLARS; i++) { pillarDug[i] = 0; pillarDown[i] = false; pillarSent[i] = false; }
            if (biome != MineBiome.MAZE) { pillarN = MineDeco.Pillars(blocks, currentSeed, pillars); MineDeco.GiantOres(blocks, currentSeed); }   // 崩れる柱・巨大な鉱石
        }
        int rank = 1;
        [System.NonSerialized] public int phase;
        int step;
        [System.NonSerialized] public int currentSeed = -1;

        void Init()
        {
            if (blocks != null) return;
            blocks = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
            rng = new int[1]; trng = new int[1];
            int bt = MineGen.BLOCK_TYPES;
            u0 = new float[bt * 2]; v0 = new float[bt * 2]; u1 = new float[bt * 2]; v1 = new float[bt * 2];   // 後ろ半分は上と下の面
            MineMesher.BuildUvTable(u0, v0, u1, v1);
            sv = new Vector3[MineMesher.MAX_QUADS * 4]; suv = new Vector2[MineMesher.MAX_QUADS * 4];
            scol = new Color[MineMesher.MAX_QUADS * 4]; stri = new int[MineMesher.MAX_QUADS * 6];
            affected = new int[7];
            dirty = new bool[MineGen.CX * MineGen.CY * MineGen.CZ];
            pending = new int[MAX_PENDING];
            props = new int[MineDeco.MAX_PROPS * MineDeco.PROP_STRIDE]; propCount = new int[1]; placed = new int[MineDeco.STRUCTURES]; centers = new int[MineDeco.CENTERS_LEN];
            sw = new System.Diagnostics.Stopwatch();
            // 近くの区画だけ表示する（プールの枠を区画に割り当てる）
            int n = MineGen.CX * MineGen.CY * MineGen.CZ;
            slotOf = new int[n]; for (int k = 0; k < n; k++) slotOf[k] = -1;
            int pool = chunkFilters != null ? chunkFilters.Length : 0;
            chunkOfSlot = new int[pool]; for (int k = 0; k < pool; k++) chunkOfSlot[k] = -1;
            buildQ = new int[pool]; buildN = 0;
            viewR = 0; while ((2 * (viewR + 1) + 1) * (2 * (viewR + 1) + 1) * MineGen.CY <= pool) viewR++;
        }

        /// <summary>種 seed の鉱山を作り始める（もう同じ種なら何もしない）。</summary>
        public void BeginGenerate(int seed) { BeginGenerate(seed, 1); }

        public void BeginGenerate(int seed, int runRank) { BeginGenerate(seed, runRank, PlayerState.Today()); }

        /// <summary>day：出発した隊長の日付（相場の良い鉱石のイベントで使う。端末の時計がちがっても全員同じ鉱山になるように）。</summary>
        public void BeginGenerate(int seed, int runRank, int runDay)
        {
            Init();
            if (seed == currentSeed && runRank == rank && runDay == genDay && phase != PH_IDLE) return;   // 同じ鉱山を作り始めている・できている
            currentSeed = seed; rank = runRank < 1 ? 1 : runRank; genDay = runDay;
            season = MapCycle.Season(seed, rank);
            biome = MineBiome.Of(seed, rank);
            hotY = -1;
            for (int k = 0; k < MineGen.BLOCK_TYPES; k++) tint[k] = MineBiome.Tint(biome, k);
            blastN = 0;
            if (safetyFloor != null) safetyFloor.SetActive(true);
            pendingN = 0;
            for (int i = 0; i < dirty.Length; i++) dirty[i] = false;
            HideProps();
            MineGen.Seed(rng, seed);
            MineGen.Seed(trng, MapCycle.TERRAIN_SEED);
            if (baseReady && biome != MineBiome.MAZE) { System.Array.Copy(baseBlocks, blocks, blocks.Length); phase = PH_STRUCTURES; step = 0; return; }
            phase = PH_LAYERS; step = 0;
        }

        public bool IsReady() { return phase == PH_READY; }

        /// <summary>その回の鉱山の姿（MineBiome。★6 だけ）。</summary>
        [System.NonSerialized] public int biome;
        Color[] tint = new Color[MineGen.BLOCK_TYPES];

        /// <summary>壊せないブロックか（迷宮の壁）。</summary>
        public bool Unbreakable(int block) { return MineBiome.Unbreakable(biome, block); }

        // ---- 置いた小物（部品をそばに落とす GadgetController から）----
        public int PropCount() { return propCount != null ? propCount[0] : 0; }
        public int PropModel(int i) { return props[i * MineDeco.PROP_STRIDE]; }
        public Vector3 PropPosition(int i)
        {
            int b = i * MineDeco.PROP_STRIDE;
            return mineRoot.TransformPoint(new Vector3(props[b + 1] / 16f, props[b + 2] / 16f, props[b + 3] / 16f));
        }

        /// <summary>0〜1 の進み具合（HUD 用）。</summary>
        public float Progress()
        {
            if (phase == PH_READY) return 1f;
            if (phase == PH_PROPS) return 0.99f;
            if (phase == PH_EVENTS) return 0.2f;
            if (phase >= PH_STRUCTURES) return 0.12f;
            if (phase < PH_MESH) return 0.2f * phase / PH_MESH;
            return 0.2f + 0.8f * (1f - buildN / (float)(buildQ.Length > 0 ? buildQ.Length : 1));
        }

        void Update()
        {
            if (phase == PH_READY && dirty != null)
            {
                // 掘った所の区画を、1 フレームに rebuildsPerFrame 個まで作り直す（爆薬でもカクつかない）
                int done = 0;
                Stream(false);
                for (int i = 0; i < dirty.Length && done < rebuildsPerFrame; i++)
                    if (dirty[i]) { dirty[i] = false; Rebuild(i); done++; }
                while (buildN > 0 && done < rebuildsPerFrame) { Rebuild(buildQ[--buildN]); done++; }
                if (hotY >= 0) HotSlab();
                return;
            }
            if (phase == PH_IDLE) return;
            sw.Reset(); sw.Start();
            while (phase != PH_READY && sw.Elapsed.TotalMilliseconds < frameBudgetMs) Work();
            sw.Stop();
        }

        void Work()
        {
            if (phase == PH_LAYERS) { MineGen.FillLayers(blocks); MineGen.CarveEntry(blocks); phase = PH_WORMS; step = 0; return; }
            if (phase == PH_WORMS && biome == MineBiome.MAZE)
            {
                // 迷宮：1 枚ずつ壁で埋め、階ごとに迷路を掘る（洞窟・空洞・生成物は無し）
                if (step < MineGen.SY) MineBiome.FillSlab(blocks, step);
                else MineBiome.CarveFloor(blocks, step - MineGen.SY, currentSeed);
                if (++step >= MineGen.SY + MineBiome.Floors()) { MineGen.CarveEntry(blocks); propCount[0] = 0; centers[MineDeco.MAX_CENTERS * 4] = 0; for (int i = 0; i < placed.Length; i++) placed[i] = 0; phase = PH_ATMOSPHERE; step = 0; }
                return;
            }
            if (phase == PH_WORMS) { MineGen.CarveWorm(blocks, trng, step++); if (step >= MineGen.WORMS) { phase = PH_ROOMS; step = 0; } return; }
            if (phase == PH_ROOMS) { if (step < MineGen.ROOMS) MineGen.CarveRoom(blocks, trng); else MineGen.CarveGiantRoom(blocks, trng); if (++step >= MineGen.ROOMS + MineGen.GIANT_ROOMS) { if (baseBlocks == null) baseBlocks = new byte[blocks.Length]; System.Array.Copy(blocks, baseBlocks, blocks.Length); baseReady = true; phase = PH_STRUCTURES; step = 0; } return; }
            // 生成物と層の雰囲気（MineGen.GenerateAll と同じ順）
            if (phase == PH_STRUCTURES) { propCount[0] = 0; for (int i = 0; i < centers.Length; i++) centers[i] = 0; MineDeco.PlaceStructures(blocks, rng, rank, props, propCount, placed, centers); phase = PH_ATMOSPHERE; return; }
            if (phase == PH_ATMOSPHERE) { MineDeco.PlaceAtmosphere(blocks, rng, props, propCount, centers); phase = PH_GRAVEL; step = 0; return; }
            if (phase == PH_GRAVEL) { MineGen.PlaceGravel(blocks, rng); if (++step >= MineGen.GRAVEL_BLOBS) { phase = PH_VEINS; step = 0; } return; }
            if (phase == PH_VEINS) { MineGen.PlaceVein(blocks, rng); if (++step >= MineGen.VEINS * MapCycle.VeinPercent(season) / 100) { phase = PH_EVENTS; step = 0; } return; }
            if (phase == PH_EVENTS)
            {
                int[] ev = new int[4];
                int ne = RunRules.DrawEvents(currentSeed, rank, ev);
                MineEvents.Apply(blocks, rng, rank, ev, ne, MineEvents.BestOre(genDay), props, propCount, placed, centers);
                MineDeco.SupportFloors(blocks, centers);
                MineGen.CarveEntry(blocks);
                MineDeco.StairLights(blocks, props, propCount);
                MineDeco.DangerVeins(blocks, centers);   // 危ない所のそばに高い鉱脈
                if (biome == MineBiome.NONE) PlacePillars();   // ★6 は姿を作り替えたあと（柱が削られないように）
                phase = PH_SEASON; step = 0; return;
            }
            if (phase == PH_SEASON)
            {
                MineSeason.ApplySlab(blocks, season, currentSeed, step);   // 採掘シーズン：1 枚ずつ
                if (++step >= MineGen.SY) { MineGen.CarveEntry(blocks); phase = biome != MineBiome.NONE ? PH_BIOME : PH_MESH; step = 0; }
                return;
            }
            if (phase == PH_BIOME)
            {
                MineBiome.TransformSlab(blocks, biome, currentSeed, step);   // ★6：1 枚ずつ作り替える
                if (++step >= MineGen.SY) { MineGen.CarveEntry(blocks); PlacePillars(); phase = PH_MESH; step = 0; }
                return;
            }
            if (phase == PH_MESH)
            {
                if (step == 0) { Stream(true); step = 1; }
                if (buildN > 0) { Rebuild(buildQ[--buildN]); return; }
                phase = PH_PROPS; step = 0; return;
            }
            if (phase == PH_PROPS)
            {
                ShowProps();
                phase = PH_READY;
                replaying = true;
                for (int i = 0; i < pendingN; i++)   // 作っている間に届いた「掘った」と崩落（届いた順。崩落はけが・揺れ無し）
                {
                    if (pending[i] < 0) Collapse(-pending[i] - 1, false); else ApplyPacked(pending[i]);
                }
                pendingN = 0;
                replaying = false;
                for (int i = 0; i < blastN; i++) ApplyBlast(blastAt[i]);      // 作っている間に起きた爆発
                blastN = 0;
                if (safetyFloor != null) safetyFloor.SetActive(false);        // 入口の板の床ができたので、見えない床は消す（下へ掘れるように）
            }
        }

        void Rebuild(int ci)
        {
            int slot = slotOf[ci];
            if (slot < 0) return;   // 遠くて表示していない区画（近づいたら作る）
            int q = MineMesher.BuildChunk(blocks, MineMesher.ChunkX(ci), MineMesher.ChunkY(ci), MineMesher.ChunkZ(ci), u0, v0, u1, v1, sv, suv, scol, stri, tint);
            if (q < 0) q = MineMesher.MAX_QUADS;
            Mesh m = chunkFilters[slot].mesh;
            m.Clear();
            if (q > 0)
            {
                int nv = q * 4, nt = q * 6;
                Vector3[] v = new Vector3[nv]; System.Array.Copy(sv, v, nv);
                Vector2[] uv = new Vector2[nv]; System.Array.Copy(suv, uv, nv);
                Color[] c = new Color[nv]; System.Array.Copy(scol, c, nv);
                int[] t = new int[nt]; System.Array.Copy(stri, t, nt);
                m.vertices = v; m.uv = uv; m.colors = c; m.triangles = t;
                m.RecalculateNormals(); m.RecalculateBounds();
            }
            MeshCollider mc = chunkColliders[slot];
            mc.sharedMesh = null;
            if (q > 0) mc.sharedMesh = m;
        }

        /// <summary>自分のまわり（鉱山にいなければ入口）の区画をプールに割り当てる。列が変わった時だけ。</summary>
        void Stream(bool force)
        {
            if (chunkOfSlot == null || chunkOfSlot.Length == 0) return;
            int px = MineGen.ENTRY_X, pz = MineGen.ENTRY_Z;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && run != null && run.InMine())
            {
                Vector3 l = mineRoot.InverseTransformPoint(lp.GetPosition());
                px = (int)l.x; pz = (int)l.z;
            }
            int ccx = Mathf.Clamp(px / MineGen.CS, 0, MineGen.CX - 1), ccz = Mathf.Clamp(pz / MineGen.CS, 0, MineGen.CZ - 1);
            int col = ccx + ccz * MineGen.CX;
            if (!force && col == lastCol) return;
            lastCol = col;
            // 範囲の外の枠を空ける
            for (int s2 = 0; s2 < chunkOfSlot.Length; s2++)
            {
                int c = chunkOfSlot[s2];
                if (c < 0) continue;
                int dx = MineMesher.ChunkX(c) - ccx, dz = MineMesher.ChunkZ(c) - ccz;
                if (dx < -viewR || dx > viewR || dz < -viewR || dz > viewR)
                {
                    slotOf[c] = -1; chunkOfSlot[s2] = -1;
                    chunkFilters[s2].mesh.Clear(); chunkColliders[s2].sharedMesh = null;
                }
            }
            if (force) { buildN = 0; for (int s2 = 0; s2 < chunkOfSlot.Length; s2++) { int c = chunkOfSlot[s2]; if (c >= 0) buildQ[buildN++] = c; } }
            else
            {
                // まだ作っていない古い順番から、空けた区画を外す
                int w = 0;
                for (int k = 0; k < buildN; k++) if (slotOf[buildQ[k]] >= 0) buildQ[w++] = buildQ[k];
                buildN = w;
            }
            // 近い輪から順に割り当てる（作る順は buildQ の後ろから＝最後に足した遠い物が先にならないよう、遠い輪から積む）
            int free = 0;
            for (int r = viewR; r >= 0; r--)
                for (int dz = -r; dz <= r; dz++) for (int dx = -r; dx <= r; dx++)
                {
                    if (dx != -r && dx != r && dz != -r && dz != r) continue;   // 輪の上だけ
                    int x = ccx + dx, z = ccz + dz;
                    if (x < 0 || x >= MineGen.CX || z < 0 || z >= MineGen.CZ) continue;
                    for (int y = 0; y < MineGen.CY; y++)
                    {
                        int c = MineMesher.ChunkIndex(x, y, z);
                        if (slotOf[c] >= 0) continue;
                        while (free < chunkOfSlot.Length && chunkOfSlot[free] >= 0) free++;
                        if (free >= chunkOfSlot.Length) return;
                        slotOf[c] = free; chunkOfSlot[free] = c;
                        chunkFilters[free].transform.localPosition = new Vector3(x * MineGen.CS, y * MineGen.CS, z * MineGen.CS);
                        if (buildN < buildQ.Length) buildQ[buildN++] = c;
                    }
                }
        }

        // ---- 小物（プールから出して置く）----
        void HideProps()
        {
            if (propPool == null) return;
            for (int i = 0; i < propPool.Length; i++) if (propPool[i] != null) propPool[i].SetActive(false);
        }

        void ShowProps()
        {
            if (propPool == null || poolStart == null) return;
            int[] used = new int[MineDeco.MODELS];
            for (int i = 0; i < propCount[0]; i++)
            {
                int m = props[i * MineDeco.PROP_STRIDE];
                if (m < 0 || m >= MineDeco.MODELS || used[m] >= MineDeco.MaxOf(m)) continue;
                int k = poolStart[m] + used[m]; used[m]++;
                if (k >= propPool.Length || propPool[k] == null) continue;
                Transform t = propPool[k].transform;
                t.localPosition = new Vector3(props[i * 5 + 1] / 16f, props[i * 5 + 2] / 16f, props[i * 5 + 3] / 16f);
                t.localRotation = Quaternion.Euler(0f, 90f * props[i * 5 + 4], 0f);
                propPool[k].SetActive(true);
            }
        }

        // ---- 期を越えて洞窟にいた：鉱石の一部が高活性鉱石に（全員同じ場所。1 フレーム 2 枚ずつ）----
        public void BeginHot() { if (phase == PH_READY && hotY < 0) hotY = 0; }
        public bool Hotting() { return hotY >= 0; }

        void HotSlab()
        {
            for (int n = 0; n < 2 && hotY >= 0; n++)
            {
                int y = hotY, row = y * MineGen.LAYER;
                for (int z = 1; z < MineGen.SZ - 1; z++) for (int x = 1; x < MineGen.SX - 1; x++)
                {
                    int i = row + z * MineGen.SX + x;
                    if (!MineGen.IsOreBlock(blocks[i]) || !MapCycle.TurnsHot(x, y, z, currentSeed)) continue;
                    blocks[i] = MineGen.HOT_ORE;
                    dirty[MineMesher.ChunkIndex(x / MineGen.CS, y / MineGen.CS, z / MineGen.CS)] = true;
                }
                hotY++; if (hotY >= MineGen.SY) hotY = -1;
            }
        }

        // ---- ブロック ----
        public int BlockAt(int x, int y, int z)
        {
            if (blocks == null || !MineGen.Inside(x, y, z)) return MineGen.STONE;
            return blocks[MineGen.Index(x, y, z)];
        }

        /// <summary>世界の位置 → ブロックの位置（x, y, z を out3 に）。</summary>
        public void ToBlock(Vector3 world, int[] out3)
        {
            Vector3 l = mineRoot.InverseTransformPoint(world);
            out3[0] = Mathf.FloorToInt(l.x); out3[1] = Mathf.FloorToInt(l.y); out3[2] = Mathf.FloorToInt(l.z);
        }

        public Vector3 BlockCenter(int x, int y, int z) { return mineRoot.TransformPoint(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f)); }

        public Vector3 EntryPosition()
        {
            return mineRoot.TransformPoint(new Vector3(MineGen.ENTRY_X + 0.5f, MineGen.ENTRY_FLOOR_Y + 0.05f, MineGen.ENTRY_Z - 2.5f));
        }

        /// <summary>入口で鉱山の奥（ブロックの +z）を向く向き。根が z を −1 倍にしているので TransformDirection で向きを出す。</summary>
        public Quaternion EntryRotation()
        {
            Vector3 f = mineRoot.TransformVector(Vector3.forward); f.y = 0f;   // TransformDirection は z の −1 倍を無視するので Vector で
            return Quaternion.LookRotation(f.normalized, Vector3.up);
        }

        public byte[] Blocks() { return blocks; }
        public int[] Centers() { return centers; }

        /// <summary>ブロックの場所がどの生成物の中か（無ければ -1）。</summary>
        public int StructureAt(int x, int y, int z) { return phase == PH_READY ? MineDeco.StructureAt(centers, x, y, z) : -1; }

        public static int Pack(int x, int y, int z) { return x + z * MineGen.SX + y * MineGen.SX * MineGen.SZ; }

        /// <summary>掘る（自分の手元ですぐ消して、ほかの人に送る）。消す前のブロックを返す（掘れなければ 0）。</summary>
        public int Dig(int x, int y, int z)
        {
            if (!MineGen.Inside(x, y, z) || MineGen.IsBorder(x, y, z)) return 0;
            int b = blocks[MineGen.Index(x, y, z)];
            if (b == MineGen.AIR) return 0;
            ApplyDig(x, y, z);
            if (phase == PH_READY) RebuildNow(x, y, z);
            CheckCollapses();   // 自分の一振りで崩れたか（仲間が同時に掘った分も数に入っている）
            SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(NetDig), Pack(x, y, z), currentSeed);
            return b;
        }

        [NetworkCallable(30)]
        public void NetDig(int packed, int seed)
        {
            if (seed != currentSeed || blocks == null) return;   // ちがう回の鉱山の知らせは捨てる
            if (phase != PH_READY) { if (pendingN < MAX_PENDING) pending[pendingN++] = packed; return; }
            ApplyPacked(packed);
        }

        void ApplyPacked(int packed)
        {
            int y = packed / (MineGen.SX * MineGen.SZ), rem = packed % (MineGen.SX * MineGen.SZ);
            int z = rem / MineGen.SX, x = rem % MineGen.SX;
            if (MineGen.Inside(x, y, z) && !MineGen.IsBorder(x, y, z) && blocks[MineGen.Index(x, y, z)] != MineGen.AIR) ApplyDig(x, y, z);
            if (!replaying) CheckCollapses();   // 仲間と同時に掘って数がそろった柱も（崩れるのは 1 回だけ）
        }

        /// <summary>自分の手元だけで消す（爆薬：全員が同じ所を消すので知らせない）。</summary>
        int genDay;
        public GameObject safetyFloor;      // 入口の見えない床（鉱山ができるまで落ちないように。できたら消す）
        int[] blastAt = new int[16]; int blastN;

        /// <summary>爆薬（鉱山ができる前に起きたら、できてから同じように壊す）。</summary>
        public void QueueBlast(int x, int y, int z)
        {
            if (phase == PH_READY) { ApplyBlast(Pack(x, y, z)); return; }
            if (blastN < blastAt.Length) blastAt[blastN++] = Pack(x, y, z);
        }

        void ApplyBlast(int packed)
        {
            int y0 = packed / (MineGen.SX * MineGen.SZ), rem = packed % (MineGen.SX * MineGen.SZ);
            int x0 = rem % MineGen.SX, z0 = rem / MineGen.SX;
            int r = GadgetMath.BOMB_RADIUS;
            for (int dy = -r; dy <= r; dy++)
                for (int dz = -r; dz <= r; dz++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int x = x0 + dx, y = y0 + dy, z = z0 + dz;
                        int b = BlockAt(x, y, z);
                        if (b == MineGen.AIR || PickaxeMath.BlockHardness(b) <= 0 || PickaxeMath.BlockHardness(b) >= 5 || Unbreakable(b)) continue;   // 迷宮の壁は壊れない
                        DigLocal(x, y, z);
                    }
        }

        public void DigLocal(int x, int y, int z)
        {
            if (!MineGen.Inside(x, y, z) || MineGen.IsBorder(x, y, z) || blocks == null) return;
            if (phase != PH_READY) { if (pendingN < MAX_PENDING) pending[pendingN++] = Pack(x, y, z); return; }
            if (blocks[MineGen.Index(x, y, z)] != MineGen.AIR) ApplyDig(x, y, z);
        }

        void ApplyDig(int x, int y, int z)
        {
            blocks[MineGen.Index(x, y, z)] = MineGen.AIR;
            int pi = MineDeco.PillarAt(pillars, pillarN, x, y, z);
            if (pi >= 0 && !pillarDown[pi])
            {
                pillarDug[pi]++;   // 崩れるかは、掘った人が決めて全員へ知らせる（NetCollapse）。ここは前触れだけ
                if (pillarDug[pi] == MineDeco.PILLAR_COLLAPSE - 1 && phase == PH_READY && !replaying) Creak(pi);
            }
            if (phase != PH_READY) return;
            int n = MineMesher.AffectedChunks(x, y, z, affected);
            // 自分で掘った所はすぐ（手ごたえ）、まとめて来たものは次のフレームから少しずつ
            for (int k = 0; k < n; k++) dirty[affected[k]] = true;
        }

        bool[] pillarSent = new bool[MineDeco.MAX_PILLARS];

        /// <summary>掘った人（つるはし・爆薬を置いた人）が呼ぶ：数がそろった柱を全員へ崩す（1 本につき 1 回だけ知らせる）。ハンターにも聞こえる。</summary>
        public void CheckCollapses()
        {
            if (phase != PH_READY) return;
            for (int i = 0; i < pillarN; i++)
            {
                if (pillarDown[i] || pillarSent[i] || pillarDug[i] < MineDeco.PILLAR_COLLAPSE) continue;
                pillarSent[i] = true;
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetCollapse), i, currentSeed);
                if (run != null && run.enemies != null) run.enemies.Noise(PillarFoot(i), EnemyMath.NOISE_BLAST);
            }
        }

        [NetworkCallable(5)]
        public void NetCollapse(int i, int seed)
        {
            if (seed != currentSeed || i < 0 || i >= MineDeco.MAX_PILLARS) return;
            if (phase != PH_READY) { if (pendingN < MAX_PENDING) pending[pendingN++] = -(i + 1); return; }   // 掘った知らせと同じ列に（届いた順に当てる）
            Collapse(i, true);
        }

        Vector3 PillarTop(int i) { return BlockCenter(pillars[i * 4] + 1, pillars[i * 4 + 3] - 1, pillars[i * 4 + 1] + 1); }
        Vector3 PillarFoot(int i) { return BlockCenter(pillars[i * 4] + 1, pillars[i * 4 + 2], pillars[i * 4 + 1] + 1); }

        /// <summary>柱がきしむ（あと 1 つで崩れる）：天井から砂がこぼれ、低い音。</summary>
        void Creak(int i)
        {
            if (dust != null) { dust.transform.position = PillarTop(i); dust.Emit(25); }
            if (collapseSound != null) { collapseSound.transform.position = PillarTop(i); collapseSound.pitch = 1.6f; collapseSound.PlayOneShot(collapseSound.clip, 0.35f); }
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (hud != null && lp != null && Vector3.Distance(lp.GetPosition(), PillarFoot(i)) < 12f) hud.Shake(0.15f);
        }

        /// <summary>
        /// 天井が崩れる（全員の手元で同じように）：柱の残りは崩れて消え、まわりの床にがれき（砂利）が積もる。
        /// 近く（3.5m）にいた人は大けが、遠くまで揺れて、ハンターにも聞こえる。
        /// </summary>
        void Collapse(int i, bool fx)
        {
            if (i >= pillarN || pillarDown[i]) return;
            pillarDown[i] = true;
            int px = pillars[i * 4], pz = pillars[i * 4 + 1], y0 = pillars[i * 4 + 2], y1 = pillars[i * 4 + 3];
            for (int dx = 0; dx < 2; dx++) for (int dz = 0; dz < 2; dz++) for (int y = y0; y < y1; y++) SetBlock(px + dx, y, pz + dz, MineGen.AIR);
            for (int dx = -2; dx <= 3; dx++)
                for (int dz = -2; dz <= 3; dz++)
                {
                    float r = PropMath.Hash01(currentSeed, px + dx, y0, pz + dz, 55);
                    bool inner = dx >= -1 && dx <= 2 && dz >= -1 && dz <= 2;
                    if (BlockAt(px + dx, y0, pz + dz) == MineGen.AIR && (inner || r < 0.6f)) SetBlock(px + dx, y0, pz + dz, MineGen.GRAVEL);
                    if (inner && r < 0.5f && BlockAt(px + dx, y0 + 1, pz + dz) == MineGen.AIR) SetBlock(px + dx, y0 + 1, pz + dz, MineGen.GRAVEL);
                }
            Vector3 foot = PillarFoot(i);
            UnburyLocal();   // 全員同じがれき。埋まった自分だけ上へ出す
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

        /// <summary>自分ががれきに埋まっていたら、上の空いている所へ出す。</summary>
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
            if (!MineGen.Inside(x, y, z) || MineGen.IsBorder(x, y, z)) return;
            blocks[MineGen.Index(x, y, z)] = v;
            if (phase != PH_READY) return;
            int n = MineMesher.AffectedChunks(x, y, z, affected);
            for (int k = 0; k < n; k++) dirty[affected[k]] = true;
        }

        /// <summary>今すぐ作り直す（自分のツルハシで掘ったとき）。</summary>
        void RebuildNow(int x, int y, int z)
        {
            int n = MineMesher.AffectedChunks(x, y, z, affected);
            for (int k = 0; k < n; k++) { dirty[affected[k]] = false; Rebuild(affected[k]); }
        }
    }
}
