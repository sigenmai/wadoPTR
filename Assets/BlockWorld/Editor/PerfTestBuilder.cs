using System.Collections.Generic;
using System.IO;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Components;

namespace BlockWorld.EditorTools
{
    /// <summary>
    /// メニュー「BlockWorld/性能テストのシーンを作る」：
    /// 鉱山の性能の試作用シーン（Assets/Scenes/BlockWorld_PerfTest.unity）を作り直す。
    ///   1. Assets/BlockWorld/Scripts の UdonSharp のプログラムアセットを用意してコンパイル
    ///   2. アトラス（Textures/atlas.png）をドット絵向けに読み込む（点で拡大・ミップマップなし・圧縮なし）
    ///   3. マテリアル（Shaders/BlockLit）
    ///   4. 区画 128 個（MeshFilter・MeshRenderer・MeshCollider、空のメッシュ）・入口の見えない床・看板・測り直しの箱・頭のランプ
    ///   5. 暗い洞窟の環境光と霧、VRCWorld（スポーン = 入口）
    /// 鉱山の中身は Udon（MinePerfTest）がワールドに入ってから作る。
    /// </summary>
    public static class PerfTestBuilder
    {
        public const string SCENE_PATH = "Assets/Scenes/BlockWorld_PerfTest.unity";
        const string ROOT = "BlockWorld_PerfTest";
        const string ATLAS = "Assets/BlockWorld/Textures/atlas.png";
        const string MAT_DIR = "Assets/BlockWorld/Materials";
        const string MAT_PATH = MAT_DIR + "/BlockMine.mat";
        const string MESH_DIR = "Assets/BlockWorld/Generated";

        [MenuItem("BlockWorld/性能テストのシーンを作る")]
        public static void Build()
        {
            if (!EnsurePrograms()) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Directory.CreateDirectory("Assets/Scenes");
            var scene = File.Exists(SCENE_PATH)
                ? EditorSceneManager.OpenScene(SCENE_PATH, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var old = GameObject.Find(ROOT);
            if (old != null) Object.DestroyImmediate(old);

            Material mat = EnsureMaterial();
            var root = new GameObject(ROOT);
            var mine = new GameObject("Mine");
            mine.transform.SetParent(root.transform, false);

            // ---- 区画 128 個 ----
            MeshFilter[] filters; MeshCollider[] colliders;
            MakeChunks(mine.transform, mat, out filters, out colliders);

            // ---- 入口 ----
            Vector3 entry = new Vector3(MineGen.ENTRY_X + 0.5f, MineGen.ENTRY_FLOOR_Y, MineGen.ENTRY_Z + 0.5f);
            var spawn = new GameObject("Spawn");
            spawn.transform.SetParent(root.transform, false);
            spawn.transform.localPosition = entry + new Vector3(0f, 0.05f, -2f);

            var floor = new GameObject("SafetyFloor");
            floor.transform.SetParent(root.transform, false);
            floor.transform.localPosition = entry + new Vector3(0f, -0.1f, 0f);
            var box = floor.AddComponent<BoxCollider>();
            box.size = new Vector3(MineGen.ENTRY_HALF * 2 + 1, 0.2f, MineGen.ENTRY_HALF * 2 + 1);

            // ---- 測り直しの箱と看板 ----
            var button = GameObject.CreatePrimitive(PrimitiveType.Cube);
            button.name = "PerfTest (Use で測り直す)";
            button.transform.SetParent(root.transform, false);
            button.transform.localPosition = entry + new Vector3(0f, 0.6f, 3.2f);
            button.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
            var test = UdonSharpUndo.AddComponent<MinePerfTest>(button);

            var board = new GameObject("Report");
            board.transform.SetParent(root.transform, false);
            board.transform.localPosition = entry + new Vector3(0f, 2.4f, 3.9f);
            var tmp = board.AddComponent<TMPro.TextMeshPro>();
            var font = BWFont.Font();   // 日本語の TMP フォント（ホースレースと共用）
            if (font != null) tmp.font = font;
            tmp.fontSize = 1.4f;
            tmp.alignment = TMPro.TextAlignmentOptions.Center;
            tmp.rectTransform.sizeDelta = new Vector2(8.5f, 4.5f);
            tmp.text = "Play / Build & Test で測り始めます";
            board.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // 入口（-Z 側）から読める向き

            // ---- 頭のランプ ----
            var lampGo = new GameObject("HeadLamp");
            lampGo.transform.SetParent(root.transform, false);
            lampGo.transform.localPosition = entry + new Vector3(0f, 1.6f, 0f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.range = 14f;
            lamp.intensity = 1.3f;
            lamp.color = new Color(1f, 0.86f, 0.66f);
            lamp.shadows = LightShadows.None;

            // ---- つなぐ ----
            test.chunkFilters = filters;
            test.chunkColliders = colliders;
            test.mineRoot = mine.transform;
            test.report = tmp;
            test.lamp = lampGo.transform;
            test.safetyFloor = floor;
            UdonSharpEditorUtility.CopyProxyToUdon(test);
            var ub = UdonSharpEditorUtility.GetBackingUdonBehaviour(test);
            if (ub != null) { ub.interactText = "新しい鉱山で測り直す"; EditorUtility.SetDirty(ub); }
            EditorUtility.SetDirty(test);

            // ---- 暗い洞窟 ----
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.20f, 0.20f, 0.24f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.035f;
            RenderSettings.fogColor = new Color(0.02f, 0.02f, 0.03f);
            RenderSettings.skybox = null;

            EnsureDescriptor(spawn.transform);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, SCENE_PATH);
            Debug.Log("[BlockWorld] 性能テストのシーンを作りました：" + SCENE_PATH
                + "。Play（ClientSim）か VRChat SDK の Build & Test で入ると、看板とログ（[BlockWorld]）に時間が出ます。");
        }

        /// <summary>鉱山の区画 128 個（空のメッシュ・材質・当たり判定）を parent の下に作る。ゲームのシーンでも使う。</summary>
        public static void MakeChunks(Transform parent, Material mat, out MeshFilter[] filters, out MeshCollider[] colliders)
        {
            MakeChunks(parent, mat, out filters, out colliders, MineGen.CX * MineGen.CY * MineGen.CZ);
        }

        /// <summary>n 個の枠だけ作る（ゲームでは近くの区画だけ表示するので MineWorld.POOL 個）。</summary>
        public static void MakeChunks(Transform parent, Material mat, out MeshFilter[] filters, out MeshCollider[] colliders, int n)
        {
            filters = new MeshFilter[n];
            colliders = new MeshCollider[n];
            for (int i = 0; i < n; i++)
            {
                int cx = MineMesher.ChunkX(i), cy = MineMesher.ChunkY(i), cz = MineMesher.ChunkZ(i);
                var go = new GameObject("Chunk_" + cx + "_" + cy + "_" + cz);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = new Vector3(cx * MineGen.CS, cy * MineGen.CS, cz * MineGen.CS);
                var mf = go.AddComponent<MeshFilter>();
                var m = new Mesh();
                m.name = go.name;
                mf.sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = null;
                filters[i] = mf; colliders[i] = mc;
            }
        }

        static void EnsureDescriptor(Transform spawn)
        {
            VRCSceneDescriptor desc = null;
            foreach (var d in Object.FindObjectsOfType<VRCSceneDescriptor>(true)) { desc = d; break; }
            if (desc == null)
            {
                var go = new GameObject("VRCWorld");
                desc = go.AddComponent<VRCSceneDescriptor>();
            }
            desc.spawns = new[] { spawn };
            desc.RespawnHeightY = -20f;
            EditorUtility.SetDirty(desc);
        }

        public static Material EnsureMaterial()
        {
            var ti = AssetImporter.GetAtPath(ATLAS) as TextureImporter;
            if (ti != null)
            {
                ti.textureType = TextureImporterType.Default;
                ti.filterMode = FilterMode.Point;
                ti.mipmapEnabled = false;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.alphaIsTransparency = true;
                ti.sRGBTexture = true;
                ti.SaveAndReimport();
            }
            Directory.CreateDirectory(MAT_DIR);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MAT_PATH);
            var shader = Shader.Find("BlockWorld/BlockLit");
            if (shader == null) shader = Shader.Find("Standard");
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, MAT_PATH);
            }
            mat.shader = shader;
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(ATLAS);
            // 溶岩・マグマ・光る鉱石の光（atlas_emission.png）
            var em = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/BlockWorld/Textures/atlas_emission.png");
            if (em != null && mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", em);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        /// <summary>UdonSharp のプログラムアセットを用意し、最新にコンパイルする。進めてよければ true。</summary>
        /// <summary>ワンボタン（OneClickBuild）のときは知らせの窓を出さない（あとで自動で続きをする）。</summary>
        public static bool Quiet;
        public static string LastError = "";

        public static bool EnsurePrograms()
        {
            var have = new HashSet<MonoScript>();
            foreach (string g in AssetDatabase.FindAssets("t:UdonSharpProgramAsset"))
            {
                var pa = AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(AssetDatabase.GUIDToAssetPath(g));
                if (pa != null && pa.sourceCsScript != null) have.Add(pa.sourceCsScript);
            }
            int created = 0;
            foreach (string g in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/BlockWorld/Scripts" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                var ms = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                if (ms == null || have.Contains(ms)) continue;
                System.Type t = ms.GetClass();
                if (t == null || !typeof(UdonSharpBehaviour).IsAssignableFrom(t)) continue;
                var asset = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                asset.sourceCsScript = ms;
                AssetDatabase.CreateAsset(asset, path.Substring(0, path.Length - 3) + ".asset");
                created++;
            }
            if (created > 0)
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                UdonSharpProgramAsset.CompileAllCsPrograms(true);
                if (Quiet) return false;
                EditorUtility.DisplayDialog("BlockWorld",
                    "UdonSharp のプログラムアセットを " + created + " 個作り、コンパイルを始めました。\n"
                    + "右下の読み込みが止まったら、もう一度「BlockWorld/性能テストのシーンを作る」を実行してください。", "OK");
                return false;
            }
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync(new UdonSharp.Compiler.UdonSharpCompileOptions { IsEditorBuild = true });
            if (UdonSharpProgramAsset.AnyUdonSharpScriptHasError())
            {
                LastError = "UdonSharp のコンパイルエラーがあります。Console の赤い行を Claude に送ってください。";
                if (!Quiet) EditorUtility.DisplayDialog("BlockWorld", LastError, "OK");
                return false;
            }
            return true;
        }
    }
}
