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
    /// 部品の名前で動きを決める：leg_l*・arm_r・偶数番の脚 = A、leg_r*・arm_l・奇数番の脚 = B（逆に振る）、wing_l / wing_r = 羽ばたき、head = 首。
    /// </summary>
    public static class EnemyBuilder
    {
        const string DIR = "Assets/BlockWorld/Models/Enemies";
        const string OUT = "Assets/BlockWorld/Generated/Enemies";
        const string MAT = "Assets/BlockWorld/Materials/Enemies";

        [System.Serializable] class EGroup { public string name; public int parent; public float[] pivot; public float[] v; public float[] n; public float[] uv; public int[] t; }
        [System.Serializable] class EModel { public string name; public string title; public string texture; public string emission; public float[] glow; public EGroup[] groups; }
        [System.Serializable] class EFile { public EModel[] enemies; }

        /// <summary>種類ごとの数（EnemyMath の種類の順）：ハンター 1・番人 2・巣グモ 8・溶岩ナメクジ 4・苔ダニ 6・灯り食い 6。</summary>
        static readonly int[] POOL = { 1, 3, 14, 6, 10, 10 };

        public static void Build(EnemyManager mgr, Transform mineRoot)
        {
            string path = DIR + "/enemies.json";
            string json = BWData.ReadText(path);
            if (json == null) { Debug.LogWarning("[BlockWorld] 敵のデータがありません：" + path + "（python3 tools/blockbench/export_enemies.py " + DIR + "）"); return; }
            var file = JsonUtility.FromJson<EFile>(json);
            Directory.CreateDirectory(OUT); Directory.CreateDirectory(MAT);
            var parent = new GameObject("Enemies"); parent.transform.SetParent(mineRoot, false);
            var bodies = new List<Transform>(); var limbs = new List<Transform>(); var owner = new List<int>(); var kinds = new List<int>();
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
                for (int k = 0; k < POOL[type]; k++)
                {
                    var root = new GameObject(key + "_" + k);
                    root.transform.SetParent(parent.transform, false);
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
                        string n = gr.name;
                        int kind = -1;
                        if (n.StartsWith("wing_l")) kind = 2;
                        else if (n.StartsWith("wing_r")) kind = 3;
                        else if (n == "head") kind = 4;
                        else if (n.StartsWith("leg_") || n.StartsWith("arm_"))
                        {
                            bool a = n.StartsWith("leg_l") || n == "arm_r";
                            int digit = char.IsDigit(n[n.Length - 1]) ? n[n.Length - 1] - '0' : 0;
                            if ((digit & 1) == 1) a = !a;      // 多い脚は互い違い
                            kind = a ? 0 : 1;
                        }
                        if (kind >= 0) { limbs.Add(go.transform); owner.Add(bodies.Count); kinds.Add(kind); }
                    }
                    if (type == EnemyMath.NUSHI) Xray(mgr, root.transform, em.glow);
                    root.SetActive(false);
                    bodies.Add(root.transform);
                }
                counts[type] = POOL[type];
            }
            mgr.bodies = bodies.ToArray(); mgr.limbs = limbs.ToArray(); mgr.limbOwner = owner.ToArray(); mgr.limbKind = kinds.ToArray();
            mgr.poolStart = starts; mgr.poolCount = counts;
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
            if (m == null) { m = new Material(Shader.Find("BlockWorld/XrayGlow")); AssetDatabase.CreateAsset(m, mp); }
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
