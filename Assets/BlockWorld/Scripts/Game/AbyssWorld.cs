using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// 大縦穴の近くの細かい地形：自分のまわりの区画（16³）だけをその場で作って見せる。遠くは AbyssFar（前もって焼いた粗い壁）。
    ///
    /// 重くしないための決まり：
    /// ・1 フレームに使う時間を frameBudgetMs までに（作りかけは次のフレームに続ける）。
    /// ・作るのは「壁の面の近く」の区画だけ（縦穴の中の空気・壁の奥の岩は、距離だけで分かるので作らない）。
    /// ・区画の中身は使い回しの入れ物に残す（戻ってきた時に作り直さない）。面を作るには 26 方向の隣も要るので、隣も同じ入れ物から。
    /// ・自分のいる区画が変わった時だけ、作る区画を選び直す。近い順に作る。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class AbyssWorld : UdonSharpBehaviour
    {
        public MeshFilter[] chunkFilters;
        public MeshCollider[] chunkColliders;
        public Transform root;                 // 世界のブロック座標の原点（縦穴の口の中心 = (CENTER, WORLD_H, CENTER) が Unity の原点に来るよう置く）
        public int seed = 1;
        public float frameBudgetMs = 3f;
        public int viewH = 4, viewV = 3;       // 横と縦に何区画まで（16 マス単位）
        public float bandIn = 34f, bandOut = 44f;   // 壁の面から内・外に何マスの区画まで作るか

        const int CS = 16, NC = AbyssGen.WORLD_W / CS;   // 区画の数（1 辺 512）
        const int DATA_CAP = 2048, HT = 8192;            // 中身の入れ物・表の大きさ（2 の累乗）

        // 区画の中身の入れ物
        byte[][] data; int[] dataKey; byte[] dataKind; byte[] dataVal; int dataN, clock;
        int[] dKeyT, dValT; int dDead;                   // key → 入れ物の番号+1（-1 = 消した印）
        // 面の区画（プール）
        int[] meshKey; int[] mKeyT, mValT; int mDead;
        int[] want; int wantN, wantPos;                  // 作る区画（近い順）
        // 作りかけ
        int curKey = -1, curSlot = -1, curNb; int[] nbSlot = new int[27];
        // 面を作る作業場所
        byte[] pad; float[] work, u0, v0, u1, v1; Vector3[] sv; Vector2[] suv; Color[] scol; int[] stri; Color[] tint;
        Vector3[][] bkV; Vector2[][] bkUv; Color[][] bkCol; int[][] bkT; int[] zeroT;
        int lastPx = int.MinValue, lastPy, lastPz;
        System.Diagnostics.Stopwatch sw;

        void Start() { Init(); }

        void Init()
        {
            if (data != null) return;
            data = new byte[DATA_CAP][]; dataKey = new int[DATA_CAP]; dataKind = new byte[DATA_CAP]; dataVal = new byte[DATA_CAP];
            for (int i = 0; i < DATA_CAP; i++) dataKey[i] = -1;
            dKeyT = new int[HT]; dValT = new int[HT];
            int pool = chunkFilters != null ? chunkFilters.Length : 0;
            meshKey = new int[pool]; for (int i = 0; i < pool; i++) meshKey[i] = -1;
            mKeyT = new int[HT]; mValT = new int[HT];
            want = new int[(2 * viewH + 1) * (2 * viewH + 1) * (2 * viewV + 1)];
            pad = new byte[MineMesher.PAD * MineMesher.PAD * MineMesher.PAD];
            work = new float[27 + CS * CS * 4];
            int bt = MineGen.BLOCK_TYPES;
            u0 = new float[bt * 2]; v0 = new float[bt * 2]; u1 = new float[bt * 2]; v1 = new float[bt * 2];
            MineMesher.BuildUvTable(u0, v0, u1, v1);
            tint = new Color[bt]; for (int k = 0; k < bt; k++) tint[k] = Color.white;
            sv = new Vector3[MineMesher.MAX_QUADS * 4]; suv = new Vector2[MineMesher.MAX_QUADS * 4];
            scol = new Color[MineMesher.MAX_QUADS * 4]; stri = new int[MineMesher.MAX_QUADS * 6];
            zeroT = new int[MineMesher.MAX_QUADS * 6];
            bkV = new Vector3[10][]; bkUv = new Vector2[10][]; bkCol = new Color[10][]; bkT = new int[10][];
            sw = new System.Diagnostics.Stopwatch();
        }

        // ---------------- 表（key → 番号）----------------
        static int HFind(int[] kt, int[] vt, int key)
        {
            int i = (key * 0x2C1B3C6D) & (HT - 1);
            while (vt[i] != 0)
            {
                if (vt[i] > 0 && kt[i] == key) return vt[i] - 1;
                i = (i + 1) & (HT - 1);
            }
            return -1;
        }
        static void HPut(int[] kt, int[] vt, int key, int val)
        {
            int i = (key * 0x2C1B3C6D) & (HT - 1);
            while (vt[i] > 0) i = (i + 1) & (HT - 1);
            kt[i] = key; vt[i] = val + 1;
        }
        /// <summary>消す（印を残す）。消した数を返す（0 か 1）。</summary>
        static int HDel(int[] kt, int[] vt, int key)
        {
            int i = (key * 0x2C1B3C6D) & (HT - 1);
            while (vt[i] != 0)
            {
                if (vt[i] > 0 && kt[i] == key) { vt[i] = -1; return 1; }
                i = (i + 1) & (HT - 1);
            }
            return 0;
        }

        static int Key(int cx, int cy, int cz) { return cx + cz * NC + cy * NC * NC; }

        // ---------------- 毎フレーム ----------------
        void Update()
        {
            if (data == null) return;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || root == null) return;
            Vector3 p = lp.GetPosition() - root.position;
            int px = Mathf.FloorToInt(p.x) >> 4, py = Mathf.FloorToInt(p.y) >> 4, pz = Mathf.FloorToInt(p.z) >> 4;
            sw.Reset(); sw.Start();
            if (px != lastPx || py != lastPy || pz != lastPz) { lastPx = px; lastPy = py; lastPz = pz; Choose(px, py, pz); }
            while (sw.ElapsedMilliseconds < frameBudgetMs)
            {
                if (curKey < 0 && !NextJob()) break;
                Step();
            }
        }

        /// <summary>まわりの区画から、壁の面の近くのものを近い順に選ぶ。範囲の外の面は片付ける。</summary>
        void Choose(int px, int py, int pz)
        {
            // 範囲の外を片付ける
            for (int s = 0; s < meshKey.Length; s++)
            {
                int k = meshKey[s]; if (k < 0) continue;
                int cx = k % NC, cz = (k / NC) % NC, cy = k / (NC * NC);
                if (Mathf.Abs(cx - px) > viewH + 1 || Mathf.Abs(cz - pz) > viewH + 1 || Mathf.Abs(cy - py) > viewV + 1)
                {
                    mDead += HDel(mKeyT, mValT, k); meshKey[s] = -1;
                    chunkFilters[s].sharedMesh = null; chunkColliders[s].sharedMesh = null;
                }
            }
            if (mDead > HT / 4) { Rehash(mKeyT, mValT, meshKey); mDead = 0; }
            // 近い順（殻を内から外へ）
            wantN = 0; wantPos = 0;
            int R = viewH > viewV ? viewH : viewV;
            for (int r = 0; r <= R; r++)
                for (int dy = -r; dy <= r; dy++)
                {
                    if (dy < -viewV || dy > viewV) continue;
                    for (int dz = -r; dz <= r; dz++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (dx < -viewH || dx > viewH || dz < -viewH || dz > viewH) continue;
                            int ad = Mathf.Max(Mathf.Abs(dx), Mathf.Max(Mathf.Abs(dy), Mathf.Abs(dz)));
                            if (ad != r) continue;
                            int cx = px + dx, cy = py + dy, cz = pz + dz;
                            if (cx < 1 || cz < 1 || cy < 1 || cx >= NC - 1 || cz >= NC - 1 || cy >= NC - 1) continue;
                            if (!NearWall(cx, cy, cz)) continue;
                            int k = Key(cx, cy, cz);
                            if (HFind(mKeyT, mValT, k) >= 0) continue;
                            want[wantN++] = k;
                        }
                }
        }

        static void Rehash(int[] kt, int[] vt, int[] slotKey)
        {
            for (int i = 0; i < HT; i++) vt[i] = 0;
            for (int s = 0; s < slotKey.Length; s++) if (slotKey[s] >= 0) HPut(kt, vt, slotKey[s], s);
        }

        /// <summary>区画が壁の面の近くか（距離と縦穴の半径だけで、中身を作らずに分かる）。</summary>
        bool NearWall(int cx, int cy, int cz)
        {
            float dx = cx * CS + 8 - AbyssGen.CENTER, dz = cz * CS + 8 - AbyssGen.CENTER;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            int d = AbyssGen.DepthOfY(cy * CS + 8);
            if (d < -CS) return false;
            if (d < 0) d = 0;
            float a = Mathf.Atan2(dz, dx); if (a < 0f) a += 2f * Mathf.PI;
            float r = AbyssGen.ShaftRadius(seed, d, a);
            return dist > r - bandIn - 12f && dist < r + bandOut + 12f;
        }

        bool NextJob()
        {
            while (wantPos < wantN)
            {
                int k = want[wantPos++];
                if (HFind(mKeyT, mValT, k) >= 0) continue;
                int s = FreeSlot(); if (s < 0) return false;
                curKey = k; curSlot = s; curNb = 0;
                meshKey[s] = k; HPut(mKeyT, mValT, k, s);
                return true;
            }
            return false;
        }

        int FreeSlot()
        {
            for (int s = 0; s < meshKey.Length; s++) if (meshKey[s] < 0) return s;
            return -1;
        }

        /// <summary>作りかけを 1 歩進める：隣 27 区画の中身を 1 つ用意する → 全部そろったら面を作る。</summary>
        void Step()
        {
            int cx = curKey % NC, cz = (curKey / NC) % NC, cy = curKey / (NC * NC);
            if (curNb < 27)
            {
                int nx = cx + curNb % 3 - 1, nz = cz + (curNb / 3) % 3 - 1, ny = cy + curNb / 9 - 1;
                Ensure(nx, ny, nz, cx, cy, cz);
                curNb++;
                return;
            }
            BuildMesh(cx, cy, cz);
            curKey = -1;
        }

        int Ensure(int cx, int cy, int cz, int bx, int by, int bz)
        {
            int k = Key(cx, cy, cz);
            int s = HFind(dKeyT, dValT, k);
            if (s >= 0) return s;
            // 空きか、今の作業に関係ない古いものを使う
            if (dataN < DATA_CAP) s = dataN++;
            else
            {
                for (int t = 0; t < DATA_CAP; t++)
                {
                    clock = (clock + 1) % DATA_CAP;
                    int ok = dataKey[clock];
                    int ox = ok % NC, oz = (ok / NC) % NC, oy = ok / (NC * NC);
                    if (Mathf.Abs(ox - bx) > 1 || Mathf.Abs(oy - by) > 1 || Mathf.Abs(oz - bz) > 1) break;
                }
                s = clock;
                dDead += HDel(dKeyT, dValT, dataKey[s]);
                if (dDead > HT / 4) { Rehash(dKeyT, dValT, dataKey); dDead = 0; }
            }
            if (data[s] == null) data[s] = new byte[CS * CS * CS];
            int kind = AbyssGen.GenChunk(data[s], work, seed, cx, cy, cz);
            dataKind[s] = (byte)kind; dataVal[s] = data[s][0];
            dataKey[s] = k; HPut(dKeyT, dValT, k, s);
            return s;
        }

        void BuildMesh(int cx, int cy, int cz)
        {
            int P = MineMesher.PAD;
            for (int n = 0; n < 27; n++) nbSlot[n] = HFind(dKeyT, dValT, Key(cx + n % 3 - 1, cy + n / 9 - 1, cz + (n / 3) % 3 - 1));
            bool uniform = true; int first = -1;
            // 27 区画から 18³ を集める
            for (int y = 0; y < P; y++)
            {
                int gy = cy * CS - 1 + y, ny = (gy >> 4) - cy + 1, ly = gy & 15;
                for (int z = 0; z < P; z++)
                {
                    int gz = cz * CS - 1 + z, nz = (gz >> 4) - cz + 1, lz = gz & 15;
                    for (int x = 0; x < P; x++)
                    {
                        int gx = cx * CS - 1 + x, nx = (gx >> 4) - cx + 1, lx = gx & 15;
                        int s = nbSlot[nx + nz * 3 + ny * 9];
                        byte v = s < 0 ? MineGen.BLACKROCK : (dataKind[s] == 2 ? data[s][lx + lz * CS + ly * CS * CS] : dataVal[s]);
                        pad[x + z * P + y * P * P] = v;
                        if (uniform) { if (first < 0) first = v; else if (v != first) uniform = false; }
                    }
                }
            }
            int slot = curSlot;
            chunkFilters[slot].transform.localPosition = new Vector3(cx * CS, cy * CS, cz * CS);
            int q = uniform ? 0 : MineMesher.BuildPadded(pad, u0, v0, u1, v1, sv, suv, scol, stri, tint);
            if (q < 0) q = MineMesher.MAX_QUADS;
            Mesh m = chunkFilters[slot].mesh;
            m.Clear();
            if (q > 0)
            {
                int bk = 0, cap = 64; while (cap < q && cap < MineMesher.MAX_QUADS) { cap *= 2; bk++; }
                if (cap > MineMesher.MAX_QUADS) cap = MineMesher.MAX_QUADS;
                if (bkV[bk] == null)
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
            chunkColliders[slot].sharedMesh = null;
            if (q > 0) chunkColliders[slot].sharedMesh = m;
        }
    }
}
