using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;

namespace BlockWorld
{
    /// <summary>
    /// 性能の試作：Udon で鉱山（64×128×64、128 区画）を作り、形（メッシュ）と当たり判定を付けるまでの時間を測る。
    /// 設計書（docs/superpowers/specs/2026-12-01-vrc-mine-design.md）の「11. 一番の心配」を確かめるためのもの。
    ///
    /// 流れ（1 フレームに frameBudgetMs だけ仕事をして、残りは次のフレームへ）：
    ///   層を埋める → 洞窟を掘る → 部屋 → 砂利 → 鉱石 → 区画の形（入口に近い順）→ 掘ったときの作り直しを editSamples 回
    /// それぞれの「仕事の時間」（Stopwatch）と、始めてから終わるまでの「実際の時間」をログと看板に出す。
    /// 終わったら、デスクトップはクリック、VR は右手の引き金で目の前のブロックを掘れる（作り直しの時間を看板に出す）。
    /// この箱を Interact すると、新しい乱数の種で測り直す。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MinePerfTest : UdonSharpBehaviour
    {
        [Header("区画（MineMesher.ChunkIndex の順に 128 個）")]
        public MeshFilter[] chunkFilters;
        public MeshCollider[] chunkColliders;
        public Transform mineRoot;

        [Header("表示・その他")]
        public TMPro.TextMeshPro report;
        public Transform lamp;
        public GameObject safetyFloor;   // 入口の床ができるまで落ちないための見えない床

        [Header("設定")]
        public int seed = 20261201;
        public float frameBudgetMs = 6f;
        public int editSamples = 30;
        public float elevatorSeconds = 30f;

        // ---- 作業用 ----
        byte[] blocks;
        int[] rng;
        float[] u0, v0, u1, v1;
        Vector3[] sv; Vector2[] suv; Color[] scol; int[] stri;
        int[] order;              // 区画を作る順（入口に近い順）
        int[] affected;

        const int PH_IDLE = 0, PH_LAYERS = 1, PH_WORMS = 2, PH_ROOMS = 3, PH_GRAVEL = 4, PH_VEINS = 5,
                  PH_MESH = 6, PH_EDIT = 7, PH_DONE = 8;
        int phase;
        int step;

        System.Diagnostics.Stopwatch sw;
        float wallStart, wallEntryReady, wallEnd;
        double msLayers, msWorms, msRooms, msGravel, msVeins;
        double msBuild, msApply, msCollider, chunkMax;
        int chunkMaxIndex, quadsTotal, quadsMax, overflow;
        double editTotal, editMax; int editCount; double lastDig;
        int frames;

        void Start()
        {
            Begin();
        }

        public override void Interact()
        {
            if (phase != PH_DONE) return;
            seed++;
            Begin();
        }

        public void Begin()
        {
            if (blocks == null)
            {
                blocks = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
                rng = new int[1];
                int bt = MineGen.BLOCK_TYPES;
                u0 = new float[bt]; v0 = new float[bt]; u1 = new float[bt]; v1 = new float[bt];
                MineMesher.BuildUvTable(u0, v0, u1, v1);
                sv = new Vector3[MineMesher.MAX_QUADS * 4];
                suv = new Vector2[MineMesher.MAX_QUADS * 4];
                scol = new Color[MineMesher.MAX_QUADS * 4];
                stri = new int[MineMesher.MAX_QUADS * 6];
                affected = new int[7];
                order = BuildOrder();
                sw = new System.Diagnostics.Stopwatch();
            }
            MineGen.Seed(rng, seed);
            msLayers = msWorms = msRooms = msGravel = msVeins = 0;
            msBuild = msApply = msCollider = chunkMax = 0;
            chunkMaxIndex = -1; quadsTotal = 0; quadsMax = 0; overflow = 0;
            editTotal = editMax = 0; editCount = 0; lastDig = -1;
            frames = 0;
            wallStart = Time.realtimeSinceStartup; wallEntryReady = -1; wallEnd = -1;
            if (safetyFloor != null) safetyFloor.SetActive(true);
            phase = PH_LAYERS; step = 0;
            Log("始め：seed " + seed + "、1 フレームの予算 " + frameBudgetMs + " ms");
        }

        /// <summary>入口の区画からの近さ順（入口に立てる床を先に作る）。</summary>
        int[] BuildOrder()
        {
            int n = MineGen.CX * MineGen.CY * MineGen.CZ;
            int[] o = new int[n];
            float[] dist = new float[n];
            float ex = MineGen.ENTRY_X / (float)MineGen.CS - 0.5f, ey = MineGen.ENTRY_FLOOR_Y / (float)MineGen.CS - 0.5f, ez = MineGen.ENTRY_Z / (float)MineGen.CS - 0.5f;
            for (int i = 0; i < n; i++)
            {
                o[i] = i;
                float dx = MineMesher.ChunkX(i) - ex, dy = MineMesher.ChunkY(i) - ey, dz = MineMesher.ChunkZ(i) - ez;
                dist[i] = dx * dx + dy * dy + dz * dz;
            }
            // 選択ソート（128 個なので十分）
            for (int i = 0; i < n - 1; i++)
            {
                int best = i;
                for (int j = i + 1; j < n; j++) if (dist[o[j]] < dist[o[best]]) best = j;
                int t = o[i]; o[i] = o[best]; o[best] = t;
            }
            return o;
        }

        void Update()
        {
            if (phase == PH_IDLE || phase == PH_DONE) return;
            frames++;
            sw.Reset(); sw.Start();
            while (phase != PH_DONE && sw.Elapsed.TotalMilliseconds < frameBudgetMs)
            {
                if (!Work()) break;   // false = このフレームはここまで（1 フレームに 1 回だけの仕事）
            }
            sw.Stop();
            if (phase == PH_DONE) Finish();
            else if (frames % 10 == 0) ShowProgress();
        }

        /// <summary>仕事を 1 つ。続けてよければ true。</summary>
        bool Work()
        {
            double t0 = sw.Elapsed.TotalMilliseconds;
            if (phase == PH_LAYERS)
            {
                MineGen.FillLayers(blocks);
                MineGen.CarveEntry(blocks);
                msLayers += sw.Elapsed.TotalMilliseconds - t0;
                phase = PH_WORMS; step = 0;
                return true;
            }
            if (phase == PH_WORMS)
            {
                MineGen.CarveWorm(blocks, rng, step++);
                msWorms += sw.Elapsed.TotalMilliseconds - t0;
                if (step >= MineGen.WORMS) { phase = PH_ROOMS; step = 0; }
                return true;
            }
            if (phase == PH_ROOMS)
            {
                MineGen.CarveRoom(blocks, rng); step++;
                msRooms += sw.Elapsed.TotalMilliseconds - t0;
                if (step >= MineGen.ROOMS) { phase = PH_GRAVEL; step = 0; }
                return true;
            }
            if (phase == PH_GRAVEL)
            {
                MineGen.PlaceGravel(blocks, rng); step++;
                msGravel += sw.Elapsed.TotalMilliseconds - t0;
                if (step >= MineGen.GRAVEL_BLOBS) { phase = PH_VEINS; step = 0; }
                return true;
            }
            if (phase == PH_VEINS)
            {
                MineGen.PlaceVein(blocks, rng); step++;
                msVeins += sw.Elapsed.TotalMilliseconds - t0;
                if (step >= MineGen.VEINS) { phase = PH_MESH; step = 0; }
                return true;
            }
            if (phase == PH_MESH)
            {
                int ci = order[step++];
                double one = RebuildChunk(ci);
                if (one > chunkMax) { chunkMax = one; chunkMaxIndex = ci; }
                if (step == 8 && wallEntryReady < 0)
                {
                    // 入口のまわり 8 区画ができたら、見えない床を外す（入口の板の床に立てる）
                    wallEntryReady = Time.realtimeSinceStartup;
                    if (safetyFloor != null) safetyFloor.SetActive(false);
                }
                if (step >= order.Length) { phase = editSamples > 0 ? PH_EDIT : PH_DONE; step = 0; }
                return true;
            }
            if (phase == PH_EDIT)
            {
                // ランダムな「空気に面したブロック」を 1 つ掘って、作り直しの時間を測る（1 フレームに 1 回）
                double ms = DigRandom();
                if (ms >= 0)
                {
                    editTotal += ms; editCount++;
                    if (ms > editMax) editMax = ms;
                }
                step++;
                if (step >= editSamples * 20 || editCount >= editSamples) phase = PH_DONE;
                return false;
            }
            return false;
        }

        /// <summary>区画を作り直す。かかった時間（ms）を返す。</summary>
        double RebuildChunk(int ci)
        {
            double t0 = sw.Elapsed.TotalMilliseconds;
            int q = MineMesher.BuildChunk(blocks, MineMesher.ChunkX(ci), MineMesher.ChunkY(ci), MineMesher.ChunkZ(ci),
                u0, v0, u1, v1, sv, suv, scol, stri);
            double t1 = sw.Elapsed.TotalMilliseconds;
            if (q < 0) { overflow++; q = MineMesher.MAX_QUADS; }
            if (phase == PH_MESH) { quadsTotal += q; if (q > quadsMax) quadsMax = q; }

            Mesh m = chunkFilters[ci].mesh;
            m.Clear();
            if (q > 0)
            {
                int nv = q * 4, nt = q * 6;
                Vector3[] v = new Vector3[nv]; System.Array.Copy(sv, v, nv);
                Vector2[] uv = new Vector2[nv]; System.Array.Copy(suv, uv, nv);
                Color[] c = new Color[nv]; System.Array.Copy(scol, c, nv);
                int[] t = new int[nt]; System.Array.Copy(stri, t, nt);
                m.vertices = v; m.uv = uv; m.colors = c; m.triangles = t;
                m.RecalculateNormals();
                m.RecalculateBounds();
            }
            double t2 = sw.Elapsed.TotalMilliseconds;
            MeshCollider mc = chunkColliders[ci];
            mc.sharedMesh = null;
            if (q > 0) mc.sharedMesh = m;
            double t3 = sw.Elapsed.TotalMilliseconds;
            if (phase == PH_MESH) { msBuild += t1 - t0; msApply += t2 - t1; msCollider += t3 - t2; }   // 掘ったときの分は数えない
            return t3 - t0;
        }

        double DigRandom()
        {
            int x = 1 + MineGen.Range(rng, MineGen.SX - 2), y = 1 + MineGen.Range(rng, MineGen.SY - 2), z = 1 + MineGen.Range(rng, MineGen.SZ - 2);
            int i = MineGen.Index(x, y, z);
            if (blocks[i] != MineGen.AIR) return -1;
            // 空気のマスから、隣の掘れるブロックを探す
            for (int d = 0; d < 6; d++)
            {
                int nx = x + MineMesher.DirX(d), ny = y + MineMesher.DirY(d), nz = z + MineMesher.DirZ(d);
                if (MineGen.IsBorder(nx, ny, nz)) continue;
                if (blocks[MineGen.Index(nx, ny, nz)] == MineGen.AIR) continue;
                return Dig(nx, ny, nz);
            }
            return -1;
        }

        /// <summary>ブロックを空気にして、関係する区画を作り直す。かかった時間（ms）。</summary>
        public double Dig(int x, int y, int z)
        {
            double t0 = sw.Elapsed.TotalMilliseconds;
            blocks[MineGen.Index(x, y, z)] = MineGen.AIR;
            int n = MineMesher.AffectedChunks(x, y, z, affected);
            for (int k = 0; k < n; k++) RebuildChunk(affected[k]);
            return sw.Elapsed.TotalMilliseconds - t0;
        }

        // ------------------------------------------------------------------
        // 手で掘る（終わったあと）
        // ------------------------------------------------------------------

        public override void InputUse(bool value, UdonInputEventArgs args)
        {
            if (!value || phase != PH_DONE) return;
            VRCPlayerApi p = Networking.LocalPlayer;
            if (p == null) return;
            bool vr = p.IsUserInVR();
            VRCPlayerApi.TrackingData td = p.GetTrackingData(vr ? VRCPlayerApi.TrackingDataType.RightHand : VRCPlayerApi.TrackingDataType.Head);
            Vector3 dir = td.rotation * Vector3.forward;
            RaycastHit hit;
            if (!Physics.Raycast(td.position, dir, out hit, 5f)) return;
            Vector3 local = mineRoot.InverseTransformPoint(hit.point - hit.normal * 0.05f);
            int x = Mathf.FloorToInt(local.x), y = Mathf.FloorToInt(local.y), z = Mathf.FloorToInt(local.z);
            if (!MineGen.Inside(x, y, z) || MineGen.IsBorder(x, y, z)) return;
            if (blocks[MineGen.Index(x, y, z)] == MineGen.AIR) return;
            sw.Reset(); sw.Start();
            lastDig = Dig(x, y, z);
            sw.Stop();
            Finish();
        }

        public override void PostLateUpdate()
        {
            if (lamp == null) return;
            VRCPlayerApi p = Networking.LocalPlayer;
            if (p == null) return;
            VRCPlayerApi.TrackingData td = p.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            lamp.SetPositionAndRotation(td.position, td.rotation);
        }

        // ------------------------------------------------------------------
        // 表示
        // ------------------------------------------------------------------

        void ShowProgress()
        {
            if (report == null) return;
            report.text = "測っています… " + PhaseName() + "（" + step + "）\n経過 " + F1(Time.realtimeSinceStartup - wallStart) + " 秒";
        }

        string PhaseName()
        {
            if (phase == PH_LAYERS) return "層";
            if (phase == PH_WORMS) return "洞窟";
            if (phase == PH_ROOMS) return "部屋";
            if (phase == PH_GRAVEL) return "砂利";
            if (phase == PH_VEINS) return "鉱石";
            if (phase == PH_MESH) return "区画の形";
            if (phase == PH_EDIT) return "掘ったときの作り直し";
            return "";
        }

        void Finish()
        {
            if (wallEnd < 0) wallEnd = Time.realtimeSinceStartup;
            double gen = msLayers + msWorms + msRooms + msGravel + msVeins;
            double mesh = msBuild + msApply + msCollider;
            int chunks = order.Length;
            float wallReady = wallEntryReady < 0 ? -1 : wallEntryReady - wallStart;
            float wallAll = wallEnd - wallStart;
            string s = "<b>鉱山の性能テスト</b>  seed " + seed + "\n"
                + "鉱山を作る（仕事の時間）：" + F1(gen) + " ms\n"
                + "  層 " + F1(msLayers) + " / 洞窟 " + F1(msWorms) + " / 部屋 " + F1(msRooms) + " / 砂利 " + F1(msGravel) + " / 鉱石 " + F1(msVeins) + "\n"
                + "区画の形 " + chunks + " 個：形 " + F1(msBuild) + " / メッシュ " + F1(msApply) + " / 当たり判定 " + F1(msCollider) + " ms\n"
                + "  1 区画の平均 " + F2((msBuild + msApply + msCollider) / chunks) + " ms、最大 " + F2(chunkMax) + " ms（区画 " + chunkMaxIndex + "）\n"
                + "  面 " + quadsTotal + "（1 区画の最大 " + quadsMax + "）" + (overflow > 0 ? "  <color=#ff6060>上限超え " + overflow + "</color>" : "") + "\n"
                + "入口に立てるまで：" + F1(wallReady) + " 秒\n"
                + "全部できるまで（実際の時間）：" + F1(wallAll) + " 秒（" + frames + " フレーム）\n"
                + "掘ったときの作り直し：平均 " + F2(editCount > 0 ? editTotal / editCount : 0) + " ms、最大 " + F2(editMax) + " ms（" + editCount + " 回）\n"
                + (lastDig >= 0 ? "最後に手で掘った：" + F2(lastDig) + " ms\n" : "")
                + "判定：エレベーター " + F1(elevatorSeconds) + " 秒に" + (wallAll <= elevatorSeconds ? "<color=#60ff60>収まる</color>" : "<color=#ff6060>収まらない</color>") + "\n"
                + "<size=70%>この箱を Use で新しい鉱山。クリック（VR は右手の引き金）で目の前を掘る</size>";
            if (report != null) report.text = s;
            if (lastDig < 0)
            {
                Log("結果 seed " + seed + "：作る " + F1(gen) + " ms（層 " + F1(msLayers) + "、洞窟 " + F1(msWorms) + "、部屋 " + F1(msRooms)
                    + "、砂利 " + F1(msGravel) + "、鉱石 " + F1(msVeins) + "）、区画の形 " + F1(mesh) + " ms（形 " + F1(msBuild) + "、メッシュ " + F1(msApply)
                    + "、当たり判定 " + F1(msCollider) + "、1 区画最大 " + F2(chunkMax) + "）、面 " + quadsTotal + "（最大 " + quadsMax + "、上限超え " + overflow
                    + "）、入口に立てるまで " + F1(wallReady) + " 秒、全部 " + F1(wallAll) + " 秒 / " + frames + " フレーム、作り直し 平均 "
                    + F2(editCount > 0 ? editTotal / editCount : 0) + " ms 最大 " + F2(editMax) + " ms");
            }
            else Log("手で掘った：" + F2(lastDig) + " ms");
        }

        string F1(double v) { return (Mathf.Round((float)v * 10f) / 10f).ToString(); }
        string F2(double v) { return (Mathf.Round((float)v * 100f) / 100f).ToString(); }

        void Log(string s) { Debug.Log("[BlockWorld] " + s); }
    }
}
