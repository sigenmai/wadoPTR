using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UdonSharp;
using UdonSharpEditor;
using VRC.SDK3.Components;

namespace BlockWorld.EditorTools
{
    /// <summary>
    /// メニュー「BlockWorld/拠点を作る」：拠点（地下の鍛冶の都）のシーン Assets/Scenes/BlockWorld_Lobby.unity を作り直す。
    ///
    /// 配置は tools/lobby/gen_lobby.py が作った Assets/BlockWorld/Lobby/lobby_unity.json（export_unity.py で変換）。
    /// tools/lobby/mesh_lobby.py（確認画像）と同じ作り方でメッシュにする：
    ///   立方体は見えている面だけ・角の暗がり（アンビエントオクルージョン）を頂点色に、形のあるもの（手すり・階段・ランタンなど）は箱の組、鎖は交わる 2 枚の板。
    /// 16³ の区画ごとに「不透明」と「切り抜き」の 2 つのメッシュ（Assets/BlockWorld/Generated/Lobby/*.asset）。
    /// 光（溶岩・ランタン・結晶・天井の穴）は焼き込み（Baked）にする。焼き込みは Lighting ウィンドウの Generate Lighting で（数分）。
    ///
    /// 配置のデータは右手系（three.js と同じ）なので、Unity では根の z を −1 倍にして、確認画像と同じ並びに見せる。
    /// </summary>
    public static class LobbyBuilder
    {
        public const string SCENE_PATH = "Assets/Scenes/BlockWorld_Lobby.unity";
        const string DATA = "Assets/BlockWorld/Lobby/lobby_unity.json";
        const string OUT_DIR = "Assets/BlockWorld/Generated/Lobby";
        const string ATLAS = "Assets/BlockWorld/Textures/atlas.png";
        const string ATLAS_EM = "Assets/BlockWorld/Textures/atlas_emission.png";
        const string MAT_DIR = "Assets/BlockWorld/Materials";
        const string ROOT = "BlockWorld_Lobby";
        const int CS = 16;

        [Serializable] public class LBlock { public string name; public int shape; public bool cutout; public int top, side, bottom; public bool topRot; public int boxStart, boxCount; }
        [Serializable] public class LBox { public float[] min; public float[] max; public int top, side, bottom; }
        [Serializable] public class LLight { public float[] pos; public float[] color; public float range, intensity; }
        [Serializable] public class LSpot { public float[] pos; public float[] target; public float[] color; public float intensity, angle, range; }
        [Serializable] public class LPropModel { public string name, texture, emission; public float[] v, n, uv; public int[] t; }
        [Serializable] public class LPropInstance { public string model; public float[] pos; public int rot; }
        [Serializable] public class LNpc { public string kind; public int mode; public float scale, speed, phase; public float[] pts, waits, dir; }
        [Serializable] public class LTrain { public float[] pos, path, seats, lever, crystal, gate, lamps, selector, board; }
        [Serializable]
        public class LData
        {
            public LTrain train;
            public LPropModel[] propModels; public LPropInstance[] propInstances; public LNpc[] npcs;
            public int sizeX, sizeY, sizeZ, atlasCols;
            public LBlock[] blocks; public LBox[] boxes; public int[] rle; public LLight[] lights; public LSpot[] spots; public float[] spawn;
            public float skyX, skyZ;
            public int[] fxKind; public float[] fxPos;   // 煙・火の粉・炎（0・1・2）と、データの座標の位置
        }

        // 方向：0 +X, 1 -X, 2 +Y, 3 -Y, 4 +Z, 5 -Z（MineMesher と同じ）
        static readonly int[] DX = { 1, -1, 0, 0, 0, 0 }, DY = { 0, 0, 1, -1, 0, 0 }, DZ = { 0, 0, 0, 0, 1, -1 };
        static readonly float[] SHADE = { 0.86f, 0.86f, 1f, 0.62f, 0.76f, 0.76f };
        static readonly float[] AO = { 0.42f, 0.62f, 0.8f, 1f };

        class Buf
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<Color> c = new List<Color>();
            public readonly List<int> t = new List<int>();

            public void Quad(Vector3[] p, Vector3 nrm, Vector2[] u, Color[] col, bool flip)
            {
                int b = v.Count;
                for (int i = 0; i < 4; i++) { v.Add(p[i]); n.Add(nrm); uv.Add(u[i]); c.Add(col[i]); }
                if (flip) { t.Add(b); t.Add(b + 1); t.Add(b + 3); t.Add(b + 1); t.Add(b + 2); t.Add(b + 3); }
                else { t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3); }
            }
        }

        [MenuItem("BlockWorld/拠点を作る")]
        public static void Build() { BuildAt(SCENE_PATH); }

        /// <summary>拠点を scenePath のシーンに作って保存する。作った拠点の根を返す（失敗したら null）。ゲームのシーンを作るときも使う。</summary>
        public static GameObject BuildAt(string scenePath)
        {
            string json = BWData.ReadText(DATA);
            if (json == null) { EditorUtility.DisplayDialog("BlockWorld", DATA + " がありません。\n\nzip の Assets_folder の中の BlockWorld フォルダを、このプロジェクトの Assets フォルダへコピーしてから、もう一度メニュー「BlockWorld/★ ワンボタンで全部作る」。\n\n（このプロジェクト：" + Application.dataPath + "）", "OK"); return null; }
            if (!PerfTestBuilder.EnsurePrograms()) return null;   // 出動トロッコの UdonSharp（DepartureTrain など）
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return null;
            LData d = JsonUtility.FromJson<LData>(json);

            Directory.CreateDirectory("Assets/Scenes");
            var scene = File.Exists(scenePath)
                ? EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var old = GameObject.Find(ROOT);
            if (old != null) UnityEngine.Object.DestroyImmediate(old);

            byte[] a = Decode(d);
            Material opaque, cutout;
            Materials(out opaque, out cutout);

            if (Directory.Exists(OUT_DIR)) AssetDatabase.DeleteAsset(OUT_DIR);
            Directory.CreateDirectory(OUT_DIR);
            AssetDatabase.Refresh();

            var root = new GameObject(ROOT);
            root.transform.position = new Vector3(0f, 0f, d.sizeZ);
            root.transform.localScale = new Vector3(1f, 1f, -1f);   // 右手系のデータを、確認画像と同じ並びに

            int nx = (d.sizeX + CS - 1) / CS, ny = (d.sizeY + CS - 1) / CS, nz = (d.sizeZ + CS - 1) / CS;
            int built = 0;
            try
            {
                for (int cy = 0; cy < ny; cy++)
                    for (int cz = 0; cz < nz; cz++)
                        for (int cx = 0; cx < nx; cx++)
                        {
                            EditorUtility.DisplayProgressBar("BlockWorld/拠点を作る", "区画 " + cx + "," + cy + "," + cz, (float)built / (nx * ny * nz));
                            var ob = new Buf(); var cb = new Buf();
                            MeshChunk(d, a, cx, cy, cz, ob, cb);
                            Emit(root.transform, "Chunk_" + cx + "_" + cy + "_" + cz, ob, opaque, true);
                            Emit(root.transform, "Chunk_" + cx + "_" + cy + "_" + cz + "_cutout", cb, cutout, false);
                            built++;
                        }
            }
            finally { EditorUtility.ClearProgressBar(); }

            Props(d, root.transform);
            Lights(d, root.transform);
            Effects(d, root.transform);
            Environment(d);
            var spawn = new GameObject("Spawn");
            spawn.transform.position = new Vector3(d.spawn[0], d.spawn[1] + 0.05f, d.sizeZ - d.spawn[2]);
            EnsureDescriptor(spawn.transform);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scenePath);
            Debug.Log("[BlockWorld] 拠点を作りました：" + scenePath + "。光の焼き込みは Window > Rendering > Lighting の Generate Lighting で。");
            return root;
        }

        /// <summary>拠点のデータを読む（ゲームのシーンの組み立てで、置き場所を使う）。</summary>
        public static LData LoadData() { string j = BWData.ReadText(DATA); return j != null ? JsonUtility.FromJson<LData>(j) : null; }

        static byte[] Decode(LData d)
        {
            var a = new byte[d.sizeX * d.sizeY * d.sizeZ];
            int p = 0;
            for (int k = 0; k + 1 < d.rle.Length; k += 2)
            {
                byte v = (byte)d.rle[k];
                for (int i = 0; i < d.rle[k + 1]; i++) a[p++] = v;
            }
            return a;
        }

        static int Idx(LData d, int x, int y, int z) { return x + z * d.sizeX + y * d.sizeX * d.sizeZ; }

        static bool FullOpaque(LData d, byte[] a, int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0 || x >= d.sizeX || y >= d.sizeY || z >= d.sizeZ) return true;   // 外は岩
            LBlock b = d.blocks[a[Idx(d, x, y, z)]];
            return b.shape == 0 && !b.cutout;
        }

        static int Corner(int dir, int c, int axis)
        {
            int[] bits = { 0x9BD, 0x2D0, 0x4FE, 0x129, 0xBD9, 0x0B4 };   // MineMesher.CornerBits と同じ
            return (bits[dir] >> (11 - (c * 3 + axis))) & 1;
        }

        static void TileRect(LData d, int tile, out float u0, out float v0, out float u1, out float v1)
        {
            float s = 1f / d.atlasCols, e = 0.0005f;
            int col = tile % d.atlasCols, row = tile / d.atlasCols;
            u0 = col * s + e; u1 = (col + 1) * s - e;
            v0 = 1f - (row + 1) * s + e; v1 = 1f - row * s - e;
        }

        static void MeshChunk(LData d, byte[] a, int cx, int cy, int cz, Buf ob, Buf cb)
        {
            int x0 = cx * CS, y0 = cy * CS, z0 = cz * CS;
            var p = new Vector3[4]; var u = new Vector2[4]; var col = new Color[4];
            for (int y = y0; y < Mathf.Min(y0 + CS, d.sizeY); y++)
                for (int z = z0; z < Mathf.Min(z0 + CS, d.sizeZ); z++)
                    for (int x = x0; x < Mathf.Min(x0 + CS, d.sizeX); x++)
                    {
                        byte id = a[Idx(d, x, y, z)];
                        if (id == 0) continue;
                        LBlock b = d.blocks[id];
                        if (b.shape == 0)
                        {
                            for (int dir = 0; dir < 6; dir++)
                            {
                                if (FullOpaque(d, a, x + DX[dir], y + DY[dir], z + DZ[dir])) continue;
                                int tile = dir == 2 ? b.top : dir == 3 ? b.bottom : b.side;
                                float u0, v0, u1, v1; TileRect(d, tile, out u0, out v0, out u1, out v1);
                                int axis = DX[dir] != 0 ? 0 : DY[dir] != 0 ? 1 : 2;
                                int t1 = axis == 0 ? 1 : 0, t2 = axis == 2 ? 1 : 2;
                                var ao = new int[4];
                                for (int c = 0; c < 4; c++)
                                {
                                    int ccx = Corner(dir, c, 0), ccy = Corner(dir, c, 1), ccz = Corner(dir, c, 2);
                                    p[c] = new Vector3(x - x0 + ccx, y - y0 + ccy, z - z0 + ccz);
                                    int[] cc = { ccx, ccy, ccz };
                                    int bx = x + DX[dir], by = y + DY[dir], bz = z + DZ[dir];
                                    int[] e1 = new int[3], e2 = new int[3];
                                    e1[t1] = cc[t1] * 2 - 1; e2[t2] = cc[t2] * 2 - 1;
                                    bool s1 = FullOpaque(d, a, bx + e1[0], by + e1[1], bz + e1[2]);
                                    bool s2 = FullOpaque(d, a, bx + e2[0], by + e2[1], bz + e2[2]);
                                    bool cr = FullOpaque(d, a, bx + e1[0] + e2[0], by + e1[1] + e2[1], bz + e1[2] + e2[2]);
                                    ao[c] = (s1 && s2) ? 0 : 3 - ((s1 ? 1 : 0) + (s2 ? 1 : 0) + (cr ? 1 : 0));
                                    float k = SHADE[dir] * AO[ao[c]];
                                    col[c] = new Color(k, k, k, 1f);
                                }
                                u[0] = new Vector2(u0, v0); u[1] = new Vector2(u0, v1); u[2] = new Vector2(u1, v1); u[3] = new Vector2(u1, v0);
                                ob.Quad(p, new Vector3(DX[dir], DY[dir], DZ[dir]), u, col, ao[0] + ao[2] < ao[1] + ao[3]);
                            }
                        }
                        else if (b.shape == 1)
                        {
                            Buf buf = b.cutout ? cb : ob;
                            for (int k = 0; k < b.boxCount; k++)
                            {
                                LBox bx = d.boxes[b.boxStart + k];
                                for (int dir = 0; dir < 6; dir++)
                                {
                                    int tile = dir == 2 ? bx.top : dir == 3 ? bx.bottom : bx.side;
                                    float u0, v0, u1, v1; TileRect(d, tile, out u0, out v0, out u1, out v1);
                                    for (int c = 0; c < 4; c++)
                                    {
                                        float px = bx.min[0] + Corner(dir, c, 0) * (bx.max[0] - bx.min[0]);
                                        float py = bx.min[1] + Corner(dir, c, 1) * (bx.max[1] - bx.min[1]);
                                        float pz = bx.min[2] + Corner(dir, c, 2) * (bx.max[2] - bx.min[2]);
                                        p[c] = new Vector3(x - x0 + px, y - y0 + py, z - z0 + pz);
                                        float uu, vv;
                                        if (dir == 2 || dir == 3) { if (b.topRot) { uu = pz; vv = px; } else { uu = px; vv = pz; } }
                                        else if (dir == 0 || dir == 1) { uu = pz; vv = py; }
                                        else { uu = px; vv = py; }
                                        u[c] = new Vector2(u0 + uu * (u1 - u0), v0 + vv * (v1 - v0));
                                        col[c] = new Color(SHADE[dir], SHADE[dir], SHADE[dir], 1f);
                                    }
                                    buf.Quad(p, new Vector3(DX[dir], DY[dir], DZ[dir]), u, col, false);
                                }
                            }
                        }
                        else if (b.shape == 2)
                        {
                            float u0, v0, u1, v1; TileRect(d, b.side, out u0, out v0, out u1, out v1);
                            for (int k = 0; k < 2; k++)
                            {
                                float ax = k == 0 ? 0 : 1, az = 0, bxp = k == 0 ? 1 : 0, bzp = 1;
                                Vector3 A = new Vector3(x - x0 + ax, y - y0, z - z0 + az), B = new Vector3(x - x0 + bxp, y - y0, z - z0 + bzp);
                                p[0] = A; p[1] = A + Vector3.up; p[2] = B + Vector3.up; p[3] = B;
                                u[0] = new Vector2(u0, v0); u[1] = new Vector2(u0, v1); u[2] = new Vector2(u1, v1); u[3] = new Vector2(u1, v0);
                                for (int c = 0; c < 4; c++) col[c] = new Color(0.9f, 0.9f, 0.9f, 1f);
                                Vector3 nrm = new Vector3(bzp - az, 0f, -(bxp - ax)).normalized;
                                cb.Quad(p, nrm, u, col, false);   // 切り抜きの材質は両面（Cull Off）
                            }
                        }
                    }
        }

        static void Emit(Transform root, string name, Buf b, Material mat, bool collider)
        {
            if (b.v.Count == 0) return;
            var m = new Mesh();
            m.name = name;
            m.indexFormat = b.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.SetVertices(b.v); m.SetNormals(b.n); m.SetUVs(0, b.uv); m.SetColors(b.c); m.SetTriangles(b.t, 0);
            m.RecalculateBounds();
            Unwrapping.GenerateSecondaryUVSet(m);   // ライトマップ用の UV
            AssetDatabase.CreateAsset(m, OUT_DIR + "/" + name + ".asset");

            string[] parts = name.Split('_');
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(int.Parse(parts[1]) * CS, int.Parse(parts[2]) * CS, int.Parse(parts[3]) * CS);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = m;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }

        const string PROPS_DIR = "Assets/BlockWorld/Models/Props";

        /// <summary>
        /// 専用モデル（tools/props）：モデルごとにメッシュと材質（そのモデル専用のテクスチャ）を 1 つ作り、置き場所に GameObject を並べる。
        /// 向きは配置データの rot（+Y まわりに 90° × rot。根が z を −1 倍にしているので、ローカルの Euler(0, 90·rot, 0) でデータと同じ回り方）。
        /// </summary>
        static void Props(LData d, Transform root)
        {
            if (d.propModels == null || d.propInstances == null) return;
            var meshes = new Dictionary<string, Mesh>();
            var mats = new Dictionary<string, Material>();
            var shader = Shader.Find("BlockWorld/BlockLitCutout");
            foreach (var pm in d.propModels)
            {
                int nv = pm.v.Length / 3;
                var v = new List<Vector3>(nv); var n = new List<Vector3>(nv); var uv = new List<Vector2>(nv); var c = new List<Color>(nv);
                for (int i = 0; i < nv; i++)
                {
                    v.Add(new Vector3(pm.v[i * 3], pm.v[i * 3 + 1], pm.v[i * 3 + 2]));
                    var nn = new Vector3(pm.n[i * 3], pm.n[i * 3 + 1], pm.n[i * 3 + 2]);
                    n.Add(nn);
                    uv.Add(new Vector2(pm.uv[i * 2], pm.uv[i * 2 + 1]));
                    c.Add(Color.white);   // 面の明るさはテクスチャに描き込み済み（tools/props/kit.py の FACE_K）
                }
                var m = new Mesh();
                m.name = "Prop_" + pm.name;
                m.indexFormat = nv > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(new List<int>(pm.t), 0);
                m.RecalculateBounds();
                Unwrapping.GenerateSecondaryUVSet(m);
                AssetDatabase.CreateAsset(m, OUT_DIR + "/Prop_" + pm.name + ".asset");
                meshes[pm.name] = m;

                string texPath = PROPS_DIR + "/" + pm.texture, emPath = PROPS_DIR + "/" + pm.emission;
                foreach (string p in new[] { texPath, emPath })
                {
                    var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                    if (ti == null) continue;
                    ti.textureType = TextureImporterType.Default; ti.filterMode = FilterMode.Point; ti.mipmapEnabled = false;
                    ti.textureCompression = TextureImporterCompression.Uncompressed; ti.wrapMode = TextureWrapMode.Clamp;
                    ti.alphaIsTransparency = p == texPath; ti.sRGBTexture = true; ti.SaveAndReimport();
                }
                string matPath = MAT_DIR + "/Props/" + pm.name + ".mat";
                Directory.CreateDirectory(MAT_DIR + "/Props");
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null) { mat = new Material(shader != null ? shader : Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, matPath); }
                mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                mat.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(emPath));
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
                EditorUtility.SetDirty(mat);
                mats[pm.name] = mat;
            }
            var parent = new GameObject("Props");
            parent.transform.SetParent(root, false);
            int idx = 0;
            foreach (var pi in d.propInstances)
            {
                // 出動トロッコで動かす物は SetupTrain が作る
                if (d.train != null && (pi.model == "mine_train" || pi.model == "gate_arm_up" || pi.model == "signal_lamp_red")) continue;
                Mesh mesh; if (!meshes.TryGetValue(pi.model, out mesh)) continue;
                var go = new GameObject(pi.model + "_" + (idx++));
                go.transform.SetParent(parent.transform, false);
                go.transform.localPosition = new Vector3(pi.pos[0], pi.pos[1], pi.pos[2]);
                go.transform.localRotation = Quaternion.Euler(0f, 90f * pi.rot, 0f);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mats[pi.model];
                bool flat = pi.model.StartsWith("rug") || pi.model.StartsWith("banner");
                if (!flat) go.AddComponent<MeshCollider>().sharedMesh = mesh;   // 床に敷く物・吊る物は当たらない
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);
            }
            SetupTrain(d, root, meshes, mats);
        }

        /// <summary>
        /// みんなで乗る出動トロッコを組み立てる（動くので静的にしない）：トロッコ本体（3 両）・6 つの席（VRCStation ＋ TrainSeat）・
        /// 隊長のレバー・ランクの台の 5 つの結晶・遮断の棒・信号の 3 色・走る道の点・行き先の表示・DepartureTrain。
        /// 全部、拠点の根（z を −1 倍）の下のローカル座標＝配置データの座標で置く。
        /// </summary>
        static void SetupTrain(LData d, Transform root, Dictionary<string, Mesh> meshes, Dictionary<string, Material> mats)
        {
            var t = d.train; if (t == null) return;
            var holder = new GameObject("DepartureTrain");
            holder.transform.SetParent(root, false);
            var dep = UdonSharpUndo.AddComponent<DepartureTrain>(holder);

            GameObject MeshObj(string model, string name, Transform parent, Vector3 lp, Quaternion lr)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = lp; go.transform.localRotation = lr;
                Mesh m; Material mt;
                if (meshes.TryGetValue(model, out m) && mats.TryGetValue(model, out mt))
                {
                    go.AddComponent<MeshFilter>().sharedMesh = m;
                    go.AddComponent<MeshRenderer>().sharedMaterial = mt;
                }
                return go;
            }

            // トロッコ本体
            var train = MeshObj("mine_train", "Train", holder.transform, new Vector3(t.pos[0], t.pos[1], t.pos[2]), Quaternion.identity);
            dep.train = train.transform;
            // 席
            int nSeats = Mathf.Min(TrainMath.SEATS, t.seats.Length / 3);
            var stations = new VRC.SDK3.Components.VRCStation[nSeats];
            for (int i = 0; i < nSeats; i++)
            {
                var seat = new GameObject("Seat_" + i);
                seat.transform.SetParent(train.transform, false);
                seat.transform.localPosition = new Vector3(t.seats[i * 3], t.seats[i * 3 + 1], t.seats[i * 3 + 2]);
                var col = seat.AddComponent<BoxCollider>(); col.size = new Vector3(0.6f, 0.6f, 0.6f); col.center = new Vector3(0f, 0.3f, 0f);
                var st = seat.AddComponent<VRC.SDK3.Components.VRCStation>();
                st.PlayerMobility = VRC.SDKBase.VRCStation.Mobility.Immobilize;
                st.seated = true;
                st.stationEnterPlayerLocation = seat.transform;
                var exit = new GameObject("Exit_" + i);
                exit.transform.SetParent(holder.transform, false);
                exit.transform.localPosition = new Vector3(t.pos[0] + 2.0f, t.pos[1] + 0.65f, t.seats[i * 3 + 2] + t.pos[2]);   // ホームの上へ降りる
                st.stationExitPlayerLocation = exit.transform;
                stations[i] = st;
                var ts = UdonSharpUndo.AddComponent<TrainSeat>(seat);
                ts.train = dep; ts.seatIndex = i; ts.station = st;
                UdonSharpEditorUtility.CopyProxyToUdon(ts);
                var ub = UdonSharpEditorUtility.GetBackingUdonBehaviour(ts); if (ub != null) ub.interactText = "トロッコに乗る";
            }
            dep.stations = stations;
            // 隊長のレバー
            var lever = new GameObject("Lever");
            lever.transform.SetParent(train.transform, false);
            lever.transform.localPosition = new Vector3(t.lever[0], t.lever[1], t.lever[2]);
            lever.AddComponent<BoxCollider>().size = new Vector3(0.35f, 0.5f, 0.35f);
            var tl = UdonSharpUndo.AddComponent<TrainLever>(lever); tl.train = dep; tl.rankValue = 0;
            UdonSharpEditorUtility.CopyProxyToUdon(tl);
            var lub = UdonSharpEditorUtility.GetBackingUdonBehaviour(tl); if (lub != null) lub.interactText = "出発";
            dep.rankCrystal = null;
            // ランクの台の結晶（台は rot 2 で置いているので、ローカルの x は反対向き）
            var rankLabels = new TMPro.TextMeshPro[RunRules.RANKS];
            for (int r = 1; r <= RunRules.RANKS; r++)
            {
                var g = new GameObject("Rank_" + r);
                g.transform.SetParent(holder.transform, false);
                float lx = (-12 + (r - 1) * 6) / 16f;
                g.transform.localPosition = new Vector3(t.selector[0] - lx, t.selector[1] + (14 + r) / 16f, t.selector[2]);
                g.AddComponent<BoxCollider>().size = new Vector3(0.3f, 0.4f, 0.3f);
                var rl = UdonSharpUndo.AddComponent<TrainLever>(g); rl.train = dep; rl.rankValue = r;
                UdonSharpEditorUtility.CopyProxyToUdon(rl);
                var rub = UdonSharpEditorUtility.GetBackingUdonBehaviour(rl); if (rub != null) rub.interactText = "出動ランク ★" + r;
                if (r == 6)   // ★6 は台の端に、紫の大きな結晶（鉱山全体が変わる）
                {
                    var cr = MeshObj("crystal_purple_big", "Rank6Crystal", g.transform, Vector3.zero, Quaternion.identity);
                    cr.transform.localScale = Vector3.one * 0.5f; cr.transform.localPosition = new Vector3(0f, -0.35f, 0f);
                }
                // 結晶の上の「★r」（選んでいる物は金色で大きく跳ねる、まだ選べない物は灰色）
                var lg = new GameObject("RankLabel_" + r); lg.transform.SetParent(holder.transform, false);
                lg.transform.localPosition = g.transform.localPosition + new Vector3(0f, 0.42f, 0f);
                lg.transform.localScale = new Vector3(1f, 1f, -1f);   // 根の z の −1 倍を戻す（行き先の表示と同じ）
                var lt = lg.AddComponent<TMPro.TextMeshPro>();
                var lf = BWFont.Font(); if (lf != null) lt.font = lf;
                lt.fontSize = 1.1f; lt.alignment = TMPro.TextAlignmentOptions.Center; lt.fontStyle = TMPro.FontStyles.Bold;
                lt.rectTransform.sizeDelta = new Vector2(0.5f, 0.3f); lt.text = "★" + r;
                rankLabels[r - 1] = lt;
            }
            dep.rankLabels = rankLabels;
            dep.rankLabelTfs = new Transform[rankLabels.Length];
            for (int r = 0; r < rankLabels.Length; r++) dep.rankLabelTfs[r] = rankLabels[r] != null ? rankLabels[r].transform : null;
            // 賭けの台（ランクの台の手前に 3 つの金貨の山：賭けない・×1.5・×2）
            string[] betLabel = { "×1", "×1.5", "×2", "×3" };
            for (int b = 0; b < 4; b++)
            {
                var g = MeshObj(b == 0 ? "marker_blue" : b == 1 ? "marker_yellow" : b == 2 ? "marker_red" : "marker_green", "Bet_" + b, holder.transform,
                                new Vector3(t.selector[0] - (-0.9f + b * 0.6f), t.selector[1] + 0.9f, t.selector[2] - 0.9f), Quaternion.identity);
                g.transform.localScale = Vector3.one * 0.8f;
                g.AddComponent<BoxCollider>().size = new Vector3(0.5f, 0.8f, 0.5f);
                var bl = UdonSharpUndo.AddComponent<TrainLever>(g); bl.train = dep; bl.betValue = b;
                UdonSharpEditorUtility.CopyProxyToUdon(bl);
                var bub = UdonSharpEditorUtility.GetBackingUdonBehaviour(bl);
                if (bub != null) bub.interactText = betLabel[b];
            }
            // 遮断の棒（上がった向きで置き、DepartureTrain が下ろす）
            var arm = MeshObj("gate_arm", "GateArm", holder.transform, new Vector3(t.gate[0], t.gate[1], t.gate[2]), Quaternion.Euler(0f, 0f, 80f));
            dep.gateArms = new[] { arm.transform };
            // 信号（赤・黄・緑）
            string[] lampModels = { "signal_lamp_red", "signal_lamp_yellow", "signal_lamp_green" };
            var lamps = new GameObject[3];
            for (int i = 0; i < 3; i++)
                lamps[i] = MeshObj(lampModels[i], "Signal_" + i, holder.transform, new Vector3(t.lamps[i * 3], t.lamps[i * 3 + 1], t.lamps[i * 3 + 2]), Quaternion.Euler(0f, 180f, 0f));
            dep.signalLamps = lamps;
            // 走る道
            int np = t.path.Length / 3;
            var pts = new Transform[np];
            for (int i = 0; i < np; i++)
            {
                var g = new GameObject("Path_" + i);
                g.transform.SetParent(holder.transform, false);
                g.transform.localPosition = new Vector3(t.path[i * 3], t.path[i * 3 + 1], t.path[i * 3 + 2]);
                pts[i] = g.transform;
            }
            dep.pathPoints = pts;
            dep.arrival = pts[np - 1];   // 仮：坑道の奥（鉱山のシーンとつなぐまで）
            // 行き先の表示（根が z を −1 倍にしているので、表示は z を −1 倍し直して文字が裏返らないように）
            var board = new GameObject("Board");
            board.transform.SetParent(holder.transform, false);
            board.transform.localPosition = new Vector3(t.board[0], t.board[1], t.board[2]);
            board.transform.localScale = new Vector3(1f, 1f, -1f);
            var tmp = board.AddComponent<TMPro.TextMeshPro>();
            var font = BWFont.Font(); if (font != null) tmp.font = font;
            tmp.fontSize = 1.2f; tmp.alignment = TMPro.TextAlignmentOptions.Center;
            tmp.rectTransform.sizeDelta = new Vector2(3f, 1.2f);
            tmp.text = "出動トロッコ";
            dep.board = tmp;
            UdonSharpEditorUtility.CopyProxyToUdon(dep);
            EditorUtility.SetDirty(dep);
        }

        /// <summary>煙突・炉の煙、炉と金床の火の粉、たき火の炎（粒子）。拠点の根（z を −1 倍）の下に、データの座標で置く。</summary>
        static void Effects(LData d, Transform root)
        {
            if (d.fxKind == null || d.fxPos == null) return;
            var parent = new GameObject("Effects"); parent.transform.SetParent(root, false);
            var mat = AssetDatabase.GetBuiltinExtraResource<Material>("Default-ParticleSystem.mat");
            for (int i = 0; i < d.fxKind.Length && i * 3 + 2 < d.fxPos.Length; i++)
            {
                int k = d.fxKind[i];
                var go = new GameObject(k == 0 ? "Smoke" : k == 1 ? "Sparks" : "Fire");
                go.transform.SetParent(parent.transform, false);
                go.transform.localPosition = new Vector3(d.fxPos[i * 3], d.fxPos[i * 3 + 1], d.fxPos[i * 3 + 2]);
                var ps = go.AddComponent<ParticleSystem>();
                var main = ps.main; main.loop = true; main.playOnAwake = true; main.simulationSpace = ParticleSystemSimulationSpace.World;
                var em = ps.emission; var sh = ps.shape;
                sh.shapeType = ParticleSystemShapeType.Cone; sh.rotation = new Vector3(-90f, 0f, 0f);   // 上へ
                if (k == 0)        // 煙：ゆっくり立ちのぼって広がる、暗い灰色
                {
                    main.startLifetime = 7f; main.startSpeed = 0.7f; main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
                    main.startColor = new Color(0.32f, 0.3f, 0.3f, 0.35f); main.maxParticles = 60;
                    em.rateOverTime = 3f; sh.angle = 8f; sh.radius = 0.25f;
                    var sz = ps.sizeOverLifetime; sz.enabled = true; sz.sizeMultiplier = 2.5f;
                }
                else if (k == 1)   // 火の粉：はねて落ちる小さな橙
                {
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f); main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.2f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f); main.startColor = new Color(1f, 0.62f, 0.22f, 1f);
                    main.gravityModifier = 0.8f; main.maxParticles = 80;
                    em.rateOverTime = 9f; sh.angle = 35f; sh.radius = 0.6f;
                }
                else               // 炎：短く揺れる橙と黄
                {
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f); main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f); main.startColor = new Color(1f, 0.55f, 0.15f, 0.8f);
                    main.maxParticles = 60; em.rateOverTime = 28f; sh.angle = 10f; sh.radius = 0.3f;
                    var sz = ps.sizeOverLifetime; sz.enabled = true; sz.sizeMultiplier = 0.4f;
                }
                var pr = go.GetComponent<ParticleSystemRenderer>(); if (pr != null && mat != null) pr.sharedMaterial = mat;
            }
        }

        static void Lights(LData d, Transform root)
        {
            var parent = new GameObject("Lights");
            parent.transform.SetParent(root, false);
            int i = 0;
            foreach (var l in d.lights)
            {
                var go = new GameObject("Light_" + (i++));
                go.transform.SetParent(parent.transform, false);
                go.transform.localPosition = new Vector3(l.pos[0], l.pos[1], l.pos[2]);
                var li = go.AddComponent<Light>();
                li.type = LightType.Point;
                li.color = new Color(l.color[0], l.color[1], l.color[2]);
                li.range = l.range * 1.6f;
                li.intensity = l.intensity * 1.4f;
                li.shadows = LightShadows.Soft;
                li.lightmapBakeType = LightmapBakeType.Baked;
            }
            // 主役に前の斜め上から当てるスポット（キーライト）。根が z を −1 倍にしているので、向きはローカルの位置どうしで決める
            if (d.spots != null)
            {
                int k = 0;
                foreach (var sp in d.spots)
                {
                    var go = new GameObject("Key_" + (k++));
                    go.transform.SetParent(parent.transform, false);
                    var from = new Vector3(sp.pos[0], sp.pos[1], sp.pos[2]);
                    var to = new Vector3(sp.target[0], sp.target[1], sp.target[2]);
                    go.transform.localPosition = from;
                    go.transform.rotation = Quaternion.LookRotation(go.transform.parent.TransformPoint(to) - go.transform.parent.TransformPoint(from));
                    var li = go.AddComponent<Light>();
                    li.type = LightType.Spot;
                    li.spotAngle = sp.angle * 2f;
                    li.range = sp.range;
                    li.intensity = sp.intensity * 2.2f;
                    li.color = new Color(sp.color[0], sp.color[1], sp.color[2]);
                    li.shadows = LightShadows.Soft;
                    li.lightmapBakeType = LightmapBakeType.Baked;
                }
            }
            // 天井の穴から差し込む光（下向きのスポット）
            var sky = new GameObject("Skylight");
            sky.transform.SetParent(parent.transform, false);
            sky.transform.localPosition = new Vector3(d.skyX, d.sizeY + 14f, d.skyZ);
            sky.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var s = sky.AddComponent<Light>();
            s.type = LightType.Spot;
            s.spotAngle = 42f;
            s.range = 100f;
            s.intensity = 7f;
            s.color = new Color(0.86f, 0.91f, 1f);
            s.shadows = LightShadows.Soft;
            s.lightmapBakeType = LightmapBakeType.Baked;
        }

        static void Environment(LData d)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.17f, 0.18f, 0.22f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.011f;
            RenderSettings.fogColor = new Color(0.04f, 0.045f, 0.06f);
            RenderSettings.skybox = null;
            var ls = new LightingSettings();
            ls.name = "BlockWorld_Lobby_Lighting";
            ls.bakedGI = true;
            ls.realtimeGI = false;
            ls.lightmapResolution = 4f;     // ブロックは大きいので 1m に 4 テクセルで十分
            ls.lightmapMaxSize = 2048;
            ls.lightmapPadding = 2;
            ls.directionalityMode = LightmapsMode.NonDirectional;
            string path = MAT_DIR + "/BlockWorld_Lobby_Lighting.lighting";
            Directory.CreateDirectory(MAT_DIR);
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(ls, path);
            Lightmapping.lightingSettings = ls;
        }

        static void Materials(out Material opaque, out Material cutout)
        {
            foreach (string p in new[] { ATLAS, ATLAS_EM })
            {
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) continue;
                ti.textureType = TextureImporterType.Default;
                ti.filterMode = FilterMode.Point;
                ti.mipmapEnabled = false;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.alphaIsTransparency = p == ATLAS;
                ti.sRGBTexture = true;
                ti.SaveAndReimport();
            }
            Directory.CreateDirectory(MAT_DIR);
            opaque = Mat(MAT_DIR + "/BlockLobby.mat", "BlockWorld/BlockLit");
            cutout = Mat(MAT_DIR + "/BlockLobbyCutout.mat", "BlockWorld/BlockLitCutout");
        }

        static Material Mat(string path, string shaderName)
        {
            var sh = Shader.Find(shaderName);
            if (sh == null) sh = Shader.Find("Standard");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(ATLAS);
            m.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ATLAS_EM));
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;   // 溶岩などの光を焼き込みに
            EditorUtility.SetDirty(m);
            return m;
        }

        static void EnsureDescriptor(Transform spawn)
        {
            VRCSceneDescriptor desc = null;
            foreach (var x in UnityEngine.Object.FindObjectsOfType<VRCSceneDescriptor>(true)) { desc = x; break; }
            if (desc == null) desc = new GameObject("VRCWorld").AddComponent<VRCSceneDescriptor>();
            desc.spawns = new[] { spawn };
            desc.RespawnHeightY = -20f;
            EditorUtility.SetDirty(desc);
        }
    }
}
