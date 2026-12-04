using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using BlockWorld.EditorTools;

namespace BlockWorld
{
    /// <summary>
    /// 実際の大きさの大縦穴を組む（メニュー：BlockWorld/Abyss/Build Abyss World）。
    /// ・区域 4 つ（二層ごと、深さ 2048 ずつ）。区域ごとに：遠景の粗い壁（その区域 + 下 512 の見下ろし分）・1 マスの坂（当たり判定つき）。
    /// ・境目に古代のエレベーター（上の乗り場・下の乗り場の対）。坂は境目で止まり、柵でふさぐ（落ちて消えた区域へ行かないように）。
    /// ・AbyssZones が自分のいる区域だけを出す。
    /// 座標：縦穴の口の中心が Unity の原点、地表が y = 0、下が負。
    /// </summary>
    public static class AbyssWorldBuilder
    {
        const string DIR = "Assets/BlockWorld/Generated/Abyss";
        public const int ZONES = 4, ZONE_DEPTH = 2048, SEED = 1;

        [MenuItem("BlockWorld/Abyss/Build Abyss World")]
        public static void Build()
        {
            BWEditorUtil.Folder(DIR);
            var mat = Mat("AbyssVC");
            var old = GameObject.Find("Abyss"); if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("Abyss");
            var world = new GameObject("World"); world.transform.SetParent(root.transform, false);
            world.transform.localPosition = new Vector3(-AbyssGen.CENTER, -AbyssGen.WORLD_H, -AbyssGen.CENTER);
            var zones = UdonSharpUndo.AddComponent<AbyssZones>(root);
            var zoneRoots = new GameObject[ZONES];
            var elevTop = new AbyssElevator[ZONES]; var elevBot = new AbyssElevator[ZONES];
            int top = AbyssGen.WORLD_H / AbyssLodCore.CELL;
            try
            {
                for (int z = 0; z < ZONES; z++)
                {
                    var zr = new GameObject("Zone" + z); zr.transform.SetParent(world.transform, false);
                    zoneRoots[z] = zr;
                    int d0 = z * ZONE_DEPTH, d1 = d0 + ZONE_DEPTH;
                    // 遠景：区域の深さ + 下を見下ろす 512 ぶん（下の区域は消えているので、その代わり）
                    int s0 = d0 / 64, s1 = Mathf.Min(AbyssGen.WORLD_H, d1 + 512) / 64;
                    for (int s = s0; s < s1; s++)
                    {
                        if (EditorUtility.DisplayCancelableProgressBar("Abyss", "zone " + z + " walls " + s, (float)(z * 40 + s - s0) / (ZONES * 40))) throw new System.OperationCanceledException();
                        var pos = new List<Vector3>(); var col = new List<Color>(); var idx = new List<int>();
                        AbyssLodCore.BuildSlab(SEED, top - 16 * (s + 1), top - 16 * s, pos, col, idx);
                        Put(zr.transform, "Wall_" + s.ToString("000"), "Z" + z + "_Wall_" + s.ToString("000"), pos, col, idx, mat, false);
                    }
                    // 坂：256 ずつ（当たり判定つき）
                    for (int d = d0; AbyssGen.RAMP && d < d1; d += 256)
                    {
                        EditorUtility.DisplayProgressBar("Abyss", "zone " + z + " ramp " + d, (float)z / ZONES);
                        var pos = new List<Vector3>(); var col = new List<Color>(); var idx = new List<int>();
                        AbyssRampCore.Build(SEED, d, Mathf.Min(d + 256, d1 - 6), pos, col, idx);   // 境目の手前で止める
                        Put(zr.transform, "Ramp_" + d, "Z" + z + "_Ramp_" + d, pos, col, idx, mat, true);
                    }
                    // エレベーター：上の乗り場（この区域の終わり）と下の乗り場（この区域の始まり）
                    if (z < ZONES - 1) elevTop[z] = Station(zr.transform, z, d1 - 10, true, mat);
                    if (z > 0) elevBot[z] = Station(zr.transform, z, d0 + 10, false, mat);
                }
            }
            catch (System.OperationCanceledException) { Debug.LogWarning("[Abyss] canceled"); }
            finally { EditorUtility.ClearProgressBar(); }
            // 対にする
            for (int z = 0; z < ZONES - 1; z++)
            {
                if (elevTop[z] == null || elevBot[z + 1] == null) continue;
                elevTop[z].partner = elevBot[z + 1]; elevTop[z].toZone = z + 1; elevTop[z].zones = zones;
                elevBot[z + 1].partner = elevTop[z]; elevBot[z + 1].toZone = z; elevBot[z + 1].zones = zones;
                UdonSharpEditorUtility.CopyProxyToUdon(elevTop[z]); UdonSharpEditorUtility.CopyProxyToUdon(elevBot[z + 1]);
            }
            zones.zoneRoots = zoneRoots;
            UdonSharpEditorUtility.CopyProxyToUdon(zones);
            // 出発点：坂の上端
            int[] p = new int[3]; AbyssGen.RampPoint(SEED, 6f, 0f, p);
            var spawn = new GameObject("AbyssSpawn"); spawn.transform.SetParent(root.transform, false);
            spawn.transform.position = world.transform.position + new Vector3(p[0] + 0.5f, p[1] + 1.2f, p[2] + 0.5f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = 0.0022f;
            RenderSettings.fogColor = new Color(0.80f, 0.85f, 0.84f);
            AssetDatabase.SaveAssets();
            Debug.Log("[Abyss] built. Spawn: " + spawn.transform.position + "（VRC_SceneDescriptor の spawns に AbyssSpawn を入れる）");
        }

        static Material Mat(string name)
        {
            string path = DIR + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(BWEditorUtil.Sh("BlockWorld/BlockLit")); m.mainTexture = Texture2D.whiteTexture; AssetDatabase.CreateAsset(m, path); }
            return m;
        }

        static void Put(Transform parent, string goName, string assetName, List<Vector3> pos, List<Color> col, List<int> idx, Material mat, bool collide)
        {
            if (pos.Count == 0) return;
            var mesh = new Mesh { name = assetName };
            mesh.indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(pos); mesh.SetColors(col); mesh.SetTriangles(idx, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string path = DIR + "/" + assetName + ".asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject(goName); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off;
            if (collide) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }

        /// <summary>坂の上、深さ d に乗り場を置く。かごは全員が乗れる 14×14。坂から縦穴の中へ張り出す。下る乗り場の先の坂は柵でふさぐ。</summary>
        static AbyssElevator Station(Transform zone, int z, int d, bool goesDown, Material mat)
        {
            float turns = AbyssGen.RampTurns(d);
            float a = 2f * Mathf.PI * (turns - Mathf.Floor(turns));   // 深さ d で坂が通る角度
            int[] p = new int[3]; AbyssGen.RampPoint(SEED, d, a, p);
            Vector3 ramp = new Vector3(p[0] + 0.5f, p[1] + 1f, p[2] + 0.5f);
            Vector3 inward = new Vector3(-Mathf.Cos(a), 0f, -Mathf.Sin(a));
            var st = new GameObject((goesDown ? "ElevatorDown_" : "ElevatorUp_") + z);
            st.transform.SetParent(zone, false);
            st.transform.localPosition = ramp + inward * 10f;
            st.transform.localRotation = Quaternion.LookRotation(inward, Vector3.up);
            // かご（床・柱・屋根）と操作盤
            var cab = new GameObject("Cab"); cab.transform.SetParent(st.transform, false);
            Box(cab.transform, "Floor", new Vector3(0, -0.25f, 0), new Vector3(14, 0.5f, 14), new Color(0.45f, 0.40f, 0.33f), mat, true);
            Box(cab.transform, "Roof", new Vector3(0, 4.6f, 0), new Vector3(14, 0.4f, 14), new Color(0.35f, 0.30f, 0.26f), mat, false);
            for (int k = 0; k < 4; k++)
            {
                float sx = (k & 1) == 0 ? -6.8f : 6.8f, sz = (k & 2) == 0 ? -6.8f : 6.8f;
                Box(cab.transform, "Post" + k, new Vector3(sx, 2.2f, sz), new Vector3(0.6f, 4.4f, 0.6f), new Color(0.50f, 0.44f, 0.30f), mat, true);
            }
            // 背の柵（坂の反対側＝縦穴の中に落ちないように。坂の側は開けて乗り降り）
            Box(cab.transform, "RailFar", new Vector3(0, 0.6f, 7f), new Vector3(14, 1.2f, 0.3f), new Color(0.40f, 0.35f, 0.28f), mat, true);
            Box(cab.transform, "RailL", new Vector3(-7f, 0.6f, 0), new Vector3(0.3f, 1.2f, 14), new Color(0.40f, 0.35f, 0.28f), mat, true);
            Box(cab.transform, "RailR", new Vector3(7f, 0.6f, 0), new Vector3(0.3f, 1.2f, 14), new Color(0.40f, 0.35f, 0.28f), mat, true);
            // 坂とかごをつなぐ橋
            Box(st.transform, "Bridge", new Vector3(0, -0.25f, -8.5f), new Vector3(4, 0.5f, 3.5f), new Color(0.45f, 0.40f, 0.33f), mat, true);
            var panel = Box(cab.transform, "Panel", new Vector3(0, 1.1f, 5.8f), new Vector3(1.2f, 1.4f, 0.4f), new Color(0.70f, 0.55f, 0.20f), mat, true);
            var el = UdonSharpUndo.AddComponent<AbyssElevator>(panel);
            el.cab = cab.transform; el.cabVisual = cab.transform; el.goesDown = goesDown;
            el.cabSize = new Vector3(14f, 4.4f, 14f);
            el.fuelItemKind = -1;   // 上りの燃料は、遺物の道具ができたら入れる
            // 下る乗り場：この先の坂をふさぐ柵（境目より先の坂は作っていないが、念のため）
            if (goesDown) Box(st.transform, "Gate", new Vector3(0, 1.5f, -10f) + Quaternion.Inverse(st.transform.localRotation) * Tangent(a) * 4f, new Vector3(6, 3, 0.5f), new Color(0.3f, 0.28f, 0.25f), mat, true);
            return el;
        }

        static Vector3 Tangent(float a) { return new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)); }

        static GameObject Box(Transform parent, string name, Vector3 lp, Vector3 size, Color c, Material mat, bool collide)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name; go.transform.SetParent(parent, false);
            go.transform.localPosition = lp; go.transform.localScale = size;
            var mr = go.GetComponent<MeshRenderer>();
            var m = new Material(mat); m.color = c; mr.sharedMaterial = m;
            if (!collide) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }
    }
}
