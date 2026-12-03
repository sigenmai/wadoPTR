using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using BlockWorld.EditorTools;

namespace BlockWorld
{
    /// <summary>
    /// 縦穴の遠景（粗い壁）を前もって焼く。メニュー：BlockWorld/Abyss/Bake Far Walls。
    /// 深さ 64 ごとに 1 つのメッシュ（全部で 128）を Assets/BlockWorld/Generated/AbyssLod/ に保存し、シーンに AbyssFar を置く。
    /// 世界の座標：縦穴の中心が (CENTER, *, CENTER)、地表が y = WORLD_H。シーンでは root の位置でずらす。
    /// </summary>
    public static class AbyssLodBake
    {
        const string DIR = "Assets/BlockWorld/Generated/AbyssLod";
        public const int SEED = 1;

        [MenuItem("BlockWorld/Abyss/Bake Far Walls")]
        public static void Bake()
        {
            BWEditorUtil.Folder(DIR);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(DIR + "/AbyssFar.mat");
            if (mat == null)
            {
                mat = new Material(BWEditorUtil.Sh("BlockWorld/BlockLit"));
                mat.mainTexture = Texture2D.whiteTexture;
                AssetDatabase.CreateAsset(mat, DIR + "/AbyssFar.mat");
            }
            var old = GameObject.Find("AbyssFar");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("AbyssFar");
            root.transform.position = new Vector3(-AbyssGen.CENTER, -AbyssGen.WORLD_H, -AbyssGen.CENTER);   // 縦穴の口の中心を原点に
            int top = AbyssGen.WORLD_H / AbyssLodCore.CELL, slabs = top / 16;
            var pos = new List<Vector3>(); var col = new List<Color>(); var idx = new List<int>();
            long total = 0;
            try
            {
                for (int k = 0; k < slabs; k++)
                {
                    if (EditorUtility.DisplayCancelableProgressBar("Abyss far walls", "slab " + k + " / " + slabs, (float)k / slabs)) break;
                    AbyssLodCore.BuildSlab(SEED, top - 16 * (k + 1), top - 16 * k, pos, col, idx);
                    var mesh = new Mesh { name = "AbyssFar_" + k.ToString("000") };
                    mesh.indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                    mesh.SetVertices(pos); mesh.SetColors(col); mesh.SetTriangles(idx, 0);
                    mesh.RecalculateNormals(); mesh.RecalculateBounds();
                    string path = DIR + "/" + mesh.name + ".asset";
                    AssetDatabase.DeleteAsset(path);
                    AssetDatabase.CreateAsset(mesh, path);
                    var go = new GameObject(mesh.name);
                    go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                    total += pos.Count / 4;
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.SaveAssets();
            Debug.Log("[AbyssFar] baked " + total + " quads");
        }
    }
}

namespace BlockWorld
{
    /// <summary>試し：今のシーンに大縦穴（遠景 + 近くの細かい地形）を置く。メニュー：BlockWorld/Abyss/Place In Scene。</summary>
    public static class AbyssScenePlace
    {
        public const int POOL = 320;

        [UnityEditor.MenuItem("BlockWorld/Abyss/Place In Scene")]
        public static void Place()
        {
            if (UnityEngine.GameObject.Find("AbyssFar") == null) AbyssLodBake.Bake();
            var old = UnityEngine.GameObject.Find("AbyssNear");
            if (old != null) UnityEngine.Object.DestroyImmediate(old);
            var near = new UnityEngine.GameObject("AbyssNear");
            near.transform.position = new UnityEngine.Vector3(-AbyssGen.CENTER, -AbyssGen.WORLD_H, -AbyssGen.CENTER);
            UnityEngine.MeshFilter[] f; UnityEngine.MeshCollider[] c;
            BlockWorld.EditorTools.PerfTestBuilder.MakeChunks(near.transform, BlockWorld.EditorTools.PerfTestBuilder.EnsureMaterial(), out f, out c, POOL);
            var w = UdonSharpEditor.UdonSharpUndo.AddComponent<AbyssWorld>(near);
            w.chunkFilters = f; w.chunkColliders = c; w.root = near.transform; w.seed = AbyssLodBake.SEED;
            UdonSharpEditor.UdonSharpEditorUtility.CopyProxyToUdon(w);
            // 出発点：らせんの坂の上端（深さ 4）
            int[] p = new int[3];
            AbyssGen.RampPoint(AbyssLodBake.SEED, 4f, 0f, p);
            var spawn = new UnityEngine.GameObject("AbyssSpawn");
            spawn.transform.position = near.transform.position + new UnityEngine.Vector3(p[0] + 0.5f, p[1] + 1.2f, p[2] + 0.5f);
            UnityEngine.Debug.Log("[Abyss] placed. spawn at " + spawn.transform.position + " (VRC_SceneDescriptor の spawns に入れる)");
        }
    }
}
