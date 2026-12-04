using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UdonSharp;
using UdonSharpEditor;

namespace BlockWorld.EditorTools
{
    /// <summary>
    /// 敵のモデル（Models/Enemies/enemies.json、tools/blockbench/export_enemies.py が書き出す）から、
    /// 部品ごとに動かせる GameObject の入れ子を作り、種類ごとのプールにして EnemyManager につなぐ。
    /// 動き：enemies.json の clips（tools/blockbench/anims.py）から AnimationClip と AnimatorController を作り、体ごとに Animator を付ける。
    /// </summary>
    public static class EnemyBuilder
    {
        const string DIR = "Assets/BlockWorld/Models/Enemies";
        const string OUT = "Assets/BlockWorld/Generated/Enemies";
        const string MAT = "Assets/BlockWorld/Materials/Enemies";

        [System.Serializable] class EGroup { public string name; public int parent; public float[] pivot; public float[] v; public float[] n; public float[] uv; public int[] t; }
        [System.Serializable] class ECurve { public string path; public int kind; public float[] t; public float[] v; }
        [System.Serializable] class EClip { public string name; public float length; public int loop; public float hit; public float stride; public ECurve[] curves; }
        [System.Serializable] class EModel { public string name; public string title; public string texture; public string emission; public float[] glow; public EGroup[] groups; public EClip[] clips; }
        [System.Serializable] class EFile { public EModel[] enemies; }

        /// <summary>種類ごとの数（EnemyMath の種類の順）：ハンター 1・番人 2・巣グモ 8・溶岩ナメクジ 4・苔ダニ 6・灯り食い 6。</summary>
        static readonly int[] POOL = { 1, 3, 14, 6, 10, 10, 10, 6, 6, 4, 6 };

        public static void Build(EnemyManager mgr, Transform mineRoot)
        {
            string path = DIR + "/enemies.json";
            string json = BWData.ReadText(path);
            if (json == null) { Debug.LogWarning("[BlockWorld] 敵のデータがありません：" + path + "（python3 tools/blockbench/export_enemies.py " + DIR + "）"); return; }
            var file = JsonUtility.FromJson<EFile>(json);
            Directory.CreateDirectory(OUT); Directory.CreateDirectory(MAT);
            var parent = new GameObject("Enemies"); parent.transform.SetParent(mineRoot, false);
            var bodies = new List<Transform>(); var anims = new List<Animator>();
            var rends = new List<Renderer>(); var rStart = new List<int>(); var rCount = new List<int>();
            var clipLen = new float[EnemyMath.TYPES * EnemyMath.CLIPS]; var clipStride = new float[EnemyMath.TYPES * EnemyMath.CLIPS];
            var starts = new int[EnemyMath.TYPES]; var counts = new int[EnemyMath.TYPES];
            var shader = Shader.Find("BlockWorld/BlockLitCutout");
            for (int type = 0; type < EnemyMath.TYPES; type++)
            {
                string key = EnemyMath.ModelName(type);
                EModel em = null;
                foreach (var e in file.enemies) if (e.name == key) em = e;
                starts[type] = bodies.Count;
                if (em == null) { Debug.LogWarning("[BlockWorld] 敵のモデルがありません：" + key); continue; }
                var mat = Material(em, shader);
                var meshes = new Mesh[em.groups.Length];
                for (int g = 0; g < em.groups.Length; g++) meshes[g] = GroupMesh(em, g);
                var ctrl = Controller(em, type, clipLen, clipStride);
                for (int k = 0; k < POOL[type]; k++)
                {
                    var root = new GameObject(key + "_" + k);
                    root.transform.SetParent(parent.transform, false);
                    if (type == EnemyMath.BEHEMOTH) root.transform.localScale = Vector3.one * 1.45f;   // 侵食の巨獣は見上げる大きさ
                    var nodes = new Transform[em.groups.Length];
                    for (int g = 0; g < em.groups.Length; g++)
                    {
                        var gr = em.groups[g];
                        Transform par = gr.parent < 0 ? root.transform : nodes[gr.parent];
                        Vector3 pv = new Vector3(gr.pivot[0], gr.pivot[1], gr.pivot[2]);
                        Vector3 ppv = gr.parent < 0 ? Vector3.zero : new Vector3(em.groups[gr.parent].pivot[0], em.groups[gr.parent].pivot[1], em.groups[gr.parent].pivot[2]);
                        var go = new GameObject(gr.name);
                        go.transform.SetParent(par, false);
                        go.transform.localPosition = pv - ppv;
                        nodes[g] = go.transform;
                        if (meshes[g] != null)
                        {
                            go.AddComponent<MeshFilter>().sharedMesh = meshes[g];
                            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off;
                        }
                        if (meshes[g] != null) rends.Add(go.GetComponent<MeshRenderer>());
                    }
                    if (type == EnemyMath.NUSHI) Xray(mgr, root.transform, em.glow);
                    // 動き：部品の名前の道（body/arm_r/harpoon …）にクリップのキーが当たる
                    var an = nodes[0].gameObject.AddComponent<Animator>();   // 根の部品に付ける（クリップの道は根の部品から body/… と数える）
                    an.runtimeAnimatorController = ctrl; an.applyRootMotion = false;
                    an.cullingMode = AnimatorCullingMode.CullUpdateTransforms;   // 見えない間は骨を動かさない（軽く）
                    anims.Add(an);
                    rStart.Add(rends.Count - CountRenderers(meshes)); rCount.Add(CountRenderers(meshes));
                    root.SetActive(false);
                    bodies.Add(root.transform);
                }
                counts[type] = POOL[type];
            }
            mgr.bodies = bodies.ToArray(); mgr.animators = anims.ToArray();
            mgr.bodyRenderers = rends.ToArray(); mgr.rendererStart = rStart.ToArray(); mgr.rendererCount = rCount.ToArray();
            mgr.clipLength = clipLen; mgr.clipStride = clipStride;
            AssetDatabase.SaveAssets();   // コントローラーの状態・引数・クリップを書き出す（しないと空のまま残ることがある）
            mgr.poolStart = starts; mgr.poolCount = counts;
        }

        static int CountRenderers(Mesh[] meshes) { int n = 0; foreach (var m in meshes) if (m != null) n++; return n; }

        /// <summary>種類ごとのクリップ（enemies.json の clips）と、状態を 1 つずつ並べた AnimatorController（切り替えは EnemyManager が CrossFade で）。</summary>
        static RuntimeAnimatorController Controller(EModel em, int type, float[] clipLen, float[] clipStride)
        {
            if (em.clips == null || em.clips.Length == 0) return null;
            // 部品の道と、休みの姿勢の位置（位置のキーは「ずれ」なので足す）
            var path = new Dictionary<string, Vector3>();
            var names = new string[em.groups.Length];
            for (int g = 0; g < em.groups.Length; g++)
            {
                var gr = em.groups[g];
                names[g] = gr.parent < 0 ? "" : (names[gr.parent].Length > 0 ? names[gr.parent] + "/" : "") + gr.name;
                Vector3 pv = new Vector3(gr.pivot[0], gr.pivot[1], gr.pivot[2]);
                Vector3 ppv = gr.parent < 0 ? Vector3.zero : new Vector3(em.groups[gr.parent].pivot[0], em.groups[gr.parent].pivot[1], em.groups[gr.parent].pivot[2]);
                path[names[g]] = pv - ppv;
            }
            // どのクリップにも、全部のクリップで動かす（道・種類）を書く。無い所は休みの姿勢の一定の値
            // （プールで使い回した体が、前の回の姿勢を「初期値」として覚えて固まらないように）
            var all = new List<string>();
            foreach (var c in em.clips) foreach (var cu in c.curves) { string key = cu.kind + "|" + cu.path; if (!all.Contains(key)) all.Add(key); }
            string cp = OUT + "/Anim_" + em.name + ".controller";
            AssetDatabase.DeleteAsset(cp);
            var ctrl = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(cp);
            ctrl.AddParameter("spd", AnimatorControllerParameterType.Float);
            var sm = ctrl.layers[0].stateMachine;
            UnityEditor.Animations.AnimatorState first = null;
            for (int ci = 0; ci < em.clips.Length; ci++)
            {
                var c = em.clips[ci];
                int idx = -1;
                for (int k = 0; k < EnemyMath.CLIPS; k++) if (EnemyMath.ClipName(k) == c.name) idx = k;
                if (idx < 0) continue;
                clipLen[type * EnemyMath.CLIPS + idx] = c.length; clipStride[type * EnemyMath.CLIPS + idx] = c.stride;
                var clip = new AnimationClip(); clip.name = em.name + "_" + c.name; clip.frameRate = 30f;
                foreach (var cu in c.curves)
                {
                    Vector3 basePos; if (!path.TryGetValue(cu.path, out basePos)) { Debug.LogWarning("[BlockWorld] 動きの節が無い：" + em.name + " " + cu.path); continue; }
                    int nk = cu.t.Length;
                    for (int ax = 0; ax < 3; ax++)
                    {
                        var keys = new Keyframe[nk];
                        for (int i = 0; i < nk; i++)
                        {
                            float v = cu.v[i * 3 + ax] + (cu.kind == 1 ? (ax == 0 ? basePos.x : ax == 1 ? basePos.y : basePos.z) : 0f);
                            keys[i] = new Keyframe(cu.t[i], v);
                        }
                        // なめらかなつなぎ（となりのキーとの差から傾き）
                        for (int i = 0; i < nk; i++)
                        {
                            int a = Mathf.Max(0, i - 1), b = Mathf.Min(nk - 1, i + 1);
                            float dt = keys[b].time - keys[a].time;
                            float tan = dt > 1e-5f ? (keys[b].value - keys[a].value) / dt : 0f;
                            keys[i].inTangent = tan; keys[i].outTangent = tan;
                        }
                        string prop = cu.kind == 0 ? "localEulerAnglesRaw." + "xyz"[ax] : "m_LocalPosition." + "xyz"[ax];
                        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(cu.path, typeof(Transform), prop), new AnimationCurve(keys));
                    }
                }
                foreach (string key in all)
                {
                    int kind = key[0] - '0'; string pth = key.Substring(2);
                    bool has = false;
                    foreach (var cu in c.curves) if (cu.kind == kind && cu.path == pth) has = true;
                    if (has) continue;
                    Vector3 rest; if (!path.TryGetValue(pth, out rest)) continue;
                    for (int ax = 0; ax < 3; ax++)
                    {
                        float v0 = kind == 1 ? (ax == 0 ? rest.x : ax == 1 ? rest.y : rest.z) : 0f;
                        string prop = kind == 0 ? "localEulerAnglesRaw." + "xyz"[ax] : "m_LocalPosition." + "xyz"[ax];
                        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(pth, typeof(Transform), prop), new AnimationCurve(new Keyframe(0f, v0), new Keyframe(c.length, v0)));
                    }
                }
                var st = AnimationUtility.GetAnimationClipSettings(clip); st.loopTime = c.loop == 1; AnimationUtility.SetAnimationClipSettings(clip, st);
                string ap = OUT + "/Anim_" + clip.name + ".anim";
                AssetDatabase.DeleteAsset(ap); AssetDatabase.CreateAsset(clip, ap);
                var state = sm.AddState(c.name, new Vector3(250f, 60f * ci, 0f));
                state.motion = clip; state.writeDefaultValues = true;
                if (idx == EnemyMath.A_WALK || idx == EnemyMath.A_RUN) { state.speedParameterActive = true; state.speedParameter = "spd"; }   // 足が滑らない速さ
                if (idx == EnemyMath.A_IDLE) first = state;
            }
            if (first != null) sm.defaultState = first;
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        static void Xray(EnemyManager mgr, Transform root, float[] glow)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "XrayCrystal"; Object.DestroyImmediate(q.GetComponent<MeshCollider>());
            q.transform.SetParent(root, false);
            q.transform.localPosition = glow != null && glow.Length == 3 ? new Vector3(glow[0], glow[1], glow[2]) : new Vector3(0f, 1.3f, -0.35f);   // 胸の核
            q.transform.localScale = new Vector3(1.6f, 1.6f, 1f);
            string mp = MAT + "/NushiXray.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null) { m = new Material(BWEditorUtil.Sh("BlockWorld/XrayGlow")); AssetDatabase.CreateAsset(m, mp); }
            var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.enabled = false;
            mgr.nushiXray = r;
        }

        static Material Material(EModel em, Shader shader)
        {
            string tex = DIR + "/" + em.texture, emi = DIR + "/" + em.emission;
            foreach (string p in new[] { tex, emi })
            {
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) continue;
                ti.textureType = TextureImporterType.Default; ti.filterMode = FilterMode.Point; ti.mipmapEnabled = false;
                ti.textureCompression = TextureImporterCompression.Uncompressed; ti.wrapMode = TextureWrapMode.Clamp;
                ti.alphaIsTransparency = p == tex; ti.sRGBTexture = true; ti.SaveAndReimport();
            }
            string mp = MAT + "/" + em.name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null) { m = new Material(shader != null ? shader : Shader.Find("Standard")); AssetDatabase.CreateAsset(m, mp); }
            m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(tex);
            m.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(emi));
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Mesh GroupMesh(EModel em, int g)
        {
            var gr = em.groups[g];
            if (gr.v == null || gr.v.Length == 0) return null;
            int nv = gr.v.Length / 3;
            var v = new List<Vector3>(nv); var n = new List<Vector3>(nv); var uv = new List<Vector2>(nv); var c = new List<Color>(nv);
            for (int i = 0; i < nv; i++)
            {
                v.Add(new Vector3(gr.v[i * 3], gr.v[i * 3 + 1], gr.v[i * 3 + 2]));
                var nn = new Vector3(gr.n[i * 3], gr.n[i * 3 + 1], gr.n[i * 3 + 2]);
                n.Add(nn);
                uv.Add(new Vector2(gr.uv[i * 2], gr.uv[i * 2 + 1]));
                // 面の明るさ（拠点の小物と同じ：上 1.14・北 1.0・南 0.94・東西 0.86・下 0.62。テクスチャに陰が無いので頂点の色で）
                float k = nn.y > 0.5f ? 1.0f : nn.y < -0.5f ? 0.55f : nn.z < -0.5f ? 0.88f : nn.z > 0.5f ? 0.82f : 0.76f;
                c.Add(new Color(k, k, k, 1f));
            }
            var m = new Mesh();
            m.name = "Enemy_" + em.name + "_" + gr.name;
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(new List<int>(gr.t), 0);
            m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, OUT + "/" + m.name + ".asset");
            return m;
        }
    }
}
