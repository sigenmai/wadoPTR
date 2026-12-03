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
    /// 道具とモジュールの仕組みをシーンに作る：
    ///   鉱山で置く物のプール（GadgetController）／工房の道具棚（GadgetShelfItem）／モジュールの棚（つかめる ModuleItem）と取り付け台（ModuleBench）／
    ///   みんなの背中のバックパック（BackpackWear）。
    /// 拠点の根は z を −1 倍にしているので、つかむ物・文字は拠点の外（ゲームの根）に、世界の位置で置く。
    /// </summary>
    public static class WorkshopBuilder
    {
        // 拠点のデータの座標（tools/lobby の拠点。工房の壁ぞい、作業台の両どなり）
        public static readonly Vector3 RACK = new Vector3(7.0f, 4f, 12.75f);   // 幅 3.1m：南の壁（z = 11）と仕切り（z = 14.4）の間に収まる所   // 拠点は 1 階建て（床 y = 4）
        static readonly Vector3 MOD_RACK = new Vector3(7.0f, 4f, 33.0f);
        static readonly Vector3 TABLE = new Vector3(9.8f, 4f, 33.0f);

        public static GameObject Prop(Transform parent, string model, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/BlockWorld/Generated/Lobby/Prop_" + model + ".asset");
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/BlockWorld/Materials/Props/" + model + ".mat");
            if (mesh == null || mat == null) { Debug.LogWarning("[BlockWorld] モデルがありません：" + model); return go; }
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static Material Mat(string path, string shader, Color c)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(BWEditorUtil.Sh(shader)); AssetDatabase.CreateAsset(m, path); }
            m.color = c; if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Transform Primitive(Transform parent, PrimitiveType t, string name, Material m)
        {
            var go = GameObject.CreatePrimitive(t);
            go.name = name;
            var col = go.GetComponent<Collider>(); if (col != null) Object.DestroyImmediate(col);
            go.transform.SetParent(parent, false);
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
            return go.transform;
        }

        static Transform[] Pool(Transform parent, string model, int n, System.Action<GameObject> extra)
        {
            var a = new Transform[n];
            for (int i = 0; i < n; i++)
            {
                var go = Prop(parent, model, model + "_" + i);
                if (extra != null) extra(go);
                go.SetActive(false);
                a[i] = go.transform;
            }
            return a;
        }

        // ---- 鉱山で置く物 ----
        public static GadgetController BuildGadgets(Transform game, MineWorld world, PlayerState state, RunController run, EnemyManager enemies, Hud hud)
        {
            System.IO.Directory.CreateDirectory("Assets/BlockWorld/Materials/Gadgets");
            var root = new GameObject("Gadgets"); root.transform.SetParent(game, false);
            var gc = UdonSharpUndo.AddComponent<GadgetController>(root);
            gc.world = world; gc.state = state; gc.run = run; gc.enemies = enemies; gc.hud = hud;
            var pools = new GameObject("Placed").transform; pools.SetParent(root.transform, false);
            // 目印の石（4 色 × 5）：仲間には壁越しにも見える光
            string[] cols = { "red", "blue", "green", "yellow" };
            Color[] cc = { new Color(1f, 0.35f, 0.3f), new Color(0.3f, 0.65f, 1f), new Color(0.45f, 1f, 0.55f), new Color(1f, 0.85f, 0.3f) };
            var markers = new List<Transform>();
            for (int c = 0; c < 4; c++)
            {
                var xm = Mat("Assets/BlockWorld/Materials/Gadgets/MarkerXray_" + cols[c] + ".mat", "BlockWorld/XrayGlow", cc[c]);
                int ci = c;
                markers.AddRange(Pool(pools, "marker_" + cols[c], 5, go =>
                {
                    var q = Primitive(go.transform, PrimitiveType.Quad, "Xray", xm);
                    q.localPosition = new Vector3(0f, 0.5f, 0f); q.localScale = new Vector3(0.9f, 0.9f, 1f);
                }));
            }
            gc.markers = markers.ToArray();
            // 合図の光（6 個。壁越しに見える水色の光）
            var pm = Mat("Assets/BlockWorld/Materials/Gadgets/PingXray.mat", "BlockWorld/XrayGlow", new Color(0.45f, 1f, 1f));
            gc.pings = new Transform[6];
            for (int i = 0; i < 6; i++)
            {
                var pg = new GameObject("Ping_" + i); pg.transform.SetParent(pools, false);
                var q = Primitive(pg.transform, PrimitiveType.Quad, "Xray", pm); q.localScale = new Vector3(0.8f, 0.8f, 1f);
                pg.SetActive(false); gc.pings[i] = pg.transform;
            }
            gc.pads = Pool(pools, "jump_pad", 4, null);
            gc.zipPosts = Pool(pools, "zip_post", 8, null);
            var rope = Mat("Assets/BlockWorld/Materials/Gadgets/Rope.mat", "Standard", new Color(0.69f, 0.54f, 0.31f));
            gc.zipRopes = new Transform[4];
            for (int i = 0; i < 4; i++) { gc.zipRopes[i] = Primitive(pools, PrimitiveType.Cube, "ZipRope_" + i, rope); gc.zipRopes[i].gameObject.SetActive(false); }
            gc.ladders = Pool(pools, "ladder", 4, null);
            gc.torches = Pool(pools, "torch_stick", 10, go =>
            {
                var l = new GameObject("Light"); l.transform.SetParent(go.transform, false); l.transform.localPosition = new Vector3(0f, 0.9f, 0f);
                var li = l.AddComponent<Light>(); li.type = LightType.Point; li.range = GadgetMath.TORCH_RANGE; li.intensity = 1.3f; li.color = new Color(1f, 0.7f, 0.4f); li.shadows = LightShadows.None;
            });
            gc.supports = Pool(pools, "support_timber", 4, null);
            gc.bombs = Pool(pools, "bomb", 4, null);
            var smoke = Mat("Assets/BlockWorld/Materials/Gadgets/Smoke.mat", "Sprites/Default", new Color(0.6f, 0.6f, 0.65f, 0.55f));
            gc.smokes = new Transform[4];
            for (int i = 0; i < 4; i++) { gc.smokes[i] = Primitive(pools, PrimitiveType.Sphere, "Smoke_" + i, smoke); gc.smokes[i].gameObject.SetActive(false); }
            gc.hookRope = Primitive(root.transform, PrimitiveType.Cube, "HookRope", rope); gc.hookRope.gameObject.SetActive(false);
            Chunks(gc, pools);
            var det = Mat("Assets/BlockWorld/Materials/Gadgets/DetectorXray.mat", "BlockWorld/XrayGlow", new Color(0.3f, 0.95f, 0.85f));
            gc.detectorGlows = new Transform[8];
            for (int i = 0; i < 8; i++) { gc.detectorGlows[i] = Primitive(pools, PrimitiveType.Quad, "Detector_" + i, det); gc.detectorGlows[i].localScale = new Vector3(0.8f, 0.8f, 1f); gc.detectorGlows[i].gameObject.SetActive(false); }
            UdonSharpEditorUtility.CopyProxyToUdon(gc); EditorUtility.SetDirty(gc);
            return gc;
        }

        /// <summary>
        /// 掘って出た鉱石のかたまり（32 個のプール、自分の手元だけ）：鉱石のブロックを小さくした箱（ブロックのアトラス）に
        /// Rigidbody・箱の当たり・VRCPickup・OreChunk。持って Use でバックパックへ。鉱石でない物（開いて捨てた道具）は袋の形。
        /// </summary>
        static void Chunks(GadgetController gc, Transform pools)
        {
            const int N = 40; const float S = 0.26f;
            Directory.CreateDirectory("Assets/BlockWorld/Generated/Gadgets");
            gc.oreChunkMat = PerfTestBuilder.EnsureMaterial();
            gc.itemChunkMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/BlockWorld/Generated/Lobby/Prop_ore_nugget.asset");
            gc.itemChunkMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/BlockWorld/Materials/Props/ore_nugget.mat");
            gc.itemChunkMeshes = new Mesh[BackpackMath.ITEM_KINDS]; gc.itemChunkMats = new Material[BackpackMath.ITEM_KINDS];
            for (int k = BackpackMath.ITEM_MARKER; k < BackpackMath.ITEM_KINDS; k++)
            {
                string mdl = GadgetMath.ItemModel(k);
                gc.itemChunkMeshes[k] = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/BlockWorld/Generated/Lobby/Prop_" + mdl + ".asset");
                gc.itemChunkMats[k] = AssetDatabase.LoadAssetAtPath<Material>("Assets/BlockWorld/Materials/Props/" + mdl + ".mat");
                if (gc.itemChunkMeshes[k] == null || gc.itemChunkMats[k] == null) { gc.itemChunkMeshes[k] = null; gc.itemChunkMats[k] = null; }
            }
            gc.oreChunkMeshes = new Mesh[MineGen.BLOCK_TYPES]; gc.oreChunkMats = new Material[MineGen.BLOCK_TYPES];
            for (int o = 0; o < MineGen.BLOCK_TYPES; o++)
            {
                if (!MineGen.IsOreBlock(o) && o != MineGen.HOT_ORE) continue;
                // 鉱石ごとの結晶の形のモデル（無ければブロックの箱）
                var pm = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/BlockWorld/Generated/Lobby/Prop_ore_item_" + o + ".asset");
                var pmat = AssetDatabase.LoadAssetAtPath<Material>("Assets/BlockWorld/Materials/Props/ore_item_" + o + ".mat");
                if (pm != null && pmat != null) { gc.oreChunkMeshes[o] = pm; gc.oreChunkMats[o] = pmat; }
                else gc.oreChunkMeshes[o] = ChunkMesh(o, S);
            }
            gc.nuggets = new Transform[N]; gc.nuggetPickups = new VRC.SDKBase.VRC_Pickup[N]; gc.nuggetBodies = new Rigidbody[N];
            gc.nuggetFilters = new MeshFilter[N]; gc.nuggetRenderers = new MeshRenderer[N];
            for (int i = 0; i < N; i++)
            {
                var go = new GameObject("OreChunk_" + i);
                go.transform.SetParent(pools, false);
                go.layer = 13;   // VRChat の Pickup の層
                var mf = go.AddComponent<MeshFilter>(); mf.sharedMesh = gc.oreChunkMeshes[MineGen.COAL];
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = gc.oreChunkMat; mr.shadowCastingMode = ShadowCastingMode.Off;
                var bc = go.AddComponent<BoxCollider>(); bc.size = Vector3.one * S;
                var rb = go.AddComponent<Rigidbody>(); rb.mass = 1.5f; rb.drag = 0.2f; rb.angularDrag = 0.6f;
                rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                var pu = go.AddComponent<VRC.SDK3.Components.VRCPickup>();
                pu.pickupable = true; pu.AutoHold = VRC.SDKBase.VRC_Pickup.AutoHoldMode.Yes;
                pu.InteractionText = "拾う"; pu.UseText = "しまう";
                var oc = UdonSharpUndo.AddComponent<OreChunk>(go);
                oc.owner = gc; oc.index = i;
                UdonSharpEditorUtility.CopyProxyToUdon(oc); EditorUtility.SetDirty(oc);
                go.SetActive(false);
                gc.nuggets[i] = go.transform; gc.nuggetPickups[i] = pu; gc.nuggetBodies[i] = rb; gc.nuggetFilters[i] = mf; gc.nuggetRenderers[i] = mr;
            }
        }

        /// <summary>鉱石のブロックを s m の箱に（6 面とも同じタイル、面の向きの明るさは頂点の色＝鉱山と同じ）。</summary>
        static Mesh ChunkMesh(int ore, float s)
        {
            float[] u0 = new float[MineGen.BLOCK_TYPES * 2], v0 = new float[MineGen.BLOCK_TYPES * 2], u1 = new float[MineGen.BLOCK_TYPES * 2], v1 = new float[MineGen.BLOCK_TYPES * 2];
            MineMesher.BuildUvTable(u0, v0, u1, v1);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color>(); var t = new List<int>();
            Vector3[] N6 = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            float[] shade = { 0.86f, 0.86f, 1f, 0.62f, 0.76f, 0.76f };
            float h = s / 2f;
            for (int f = 0; f < 6; f++)
            {
                Vector3 nn = N6[f];
                Vector3 a = Mathf.Abs(nn.y) > 0.5f ? Vector3.forward : Vector3.up;
                Vector3 r = Vector3.Cross(a, nn);   // 右
                Vector3 up = Vector3.Cross(nn, r);  // 上
                int b = v.Count;
                Vector3 ctr = nn * h;
                v.Add(ctr + (-r - up) * h); v.Add(ctr + (-r + up) * h); v.Add(ctr + (r + up) * h); v.Add(ctr + (r - up) * h);
                uv.Add(new Vector2(u0[ore], v0[ore])); uv.Add(new Vector2(u0[ore], v1[ore])); uv.Add(new Vector2(u1[ore], v1[ore])); uv.Add(new Vector2(u1[ore], v0[ore]));
                for (int k = 0; k < 4; k++) { n.Add(nn); c.Add(new Color(shade[f], shade[f], shade[f], 1f)); }
                // 外から見て時計回り（Unity の表）
                Vector3 e1 = v[b + 1] - v[b], e2 = v[b + 2] - v[b];
                if (Vector3.Dot(Vector3.Cross(e1, e2), nn) < 0f) { t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3); }
                else { t.Add(b); t.Add(b + 2); t.Add(b + 1); t.Add(b); t.Add(b + 3); t.Add(b + 2); }
            }
            var m = new Mesh { name = "OreChunk_" + ore };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            string path = "Assets/BlockWorld/Generated/Gadgets/OreChunk_" + ore + ".asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ---- 工房：道具棚・モジュールの棚・取り付け台 ----
        public static ModuleBench BuildWorkshop(Transform lobbyRoot, Transform game, PlayerState state, Hud hud, BackpackWear wear,
                                                System.Func<Transform, string, Vector3, float, TMPro.TextMeshPro> text)
        {
            var root = new GameObject("Workshop"); root.transform.SetParent(game, false);
            Quaternion face = Quaternion.LookRotation(Vector3.left);   // 拠点の作業台と同じく +x 側（部屋の中）を向く物の回転（文字は手前から読める）
            // 道具棚（拠点の中に置く見た目）
            var rack = Prop(lobbyRoot, "gadget_rack", "GadgetRack");
            rack.transform.localPosition = RACK; rack.transform.localRotation = Quaternion.Euler(0f, 270f, 0f);
            float[] ys = { 4f / 16f, 17f / 16f, 30f / 16f };
            float[] xs = { -16.5f / 16f, -5.5f / 16f, 5.5f / 16f, 16.5f / 16f };
            for (int i = 0; i < GadgetMath.SHELF; i++)
            {
                int kind = GadgetMath.ShelfItem(i);
                Vector3 data = RACK + new Vector3(0.1f, ys[i / 4], xs[i % 4]);
                Vector3 w = lobbyRoot.TransformPoint(data);
                var item = Prop(root.transform, GadgetMath.ItemModel(kind), "Shelf_" + GadgetMath.ItemModel(kind));
                item.transform.position = w;
                item.transform.rotation = Quaternion.Euler(0f, -90f, 0f);   // 前（-Z）を部屋の中（+x）へ
                float big = kind == BackpackMath.ITEM_LADDER || kind == BackpackMath.ITEM_SUPPORT ? 0.24f : kind == BackpackMath.ITEM_JUMPPAD || kind == BackpackMath.ITEM_ZIPLINE ? 0.35f : 0.8f;
                item.transform.localScale = Vector3.one * big;
                var bc = item.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 0.3f / big, 0f); bc.size = new Vector3(0.6f, 0.6f, 0.6f) / big;
                var si = UdonSharpUndo.AddComponent<GadgetShelfItem>(item);
                si.kind = kind; si.state = state; si.hud = hud;
                si.models = item.GetComponentsInChildren<Renderer>(true);
                si.label = text(root.transform, "Label_" + kind, w + new Vector3(0.35f, -0.08f, 0f), 0.9f);
                si.label.transform.rotation = face; si.label.rectTransform.sizeDelta = new Vector2(0.7f, 0.25f);
                SetInteract(si, "道具：" + GadgetMath.ItemName(kind));
            }
            // 遺物の飾り棚（持っている遺物だけ並ぶ）
            {
                var shelfGo = new GameObject("ArtifactShelf"); shelfGo.transform.SetParent(root.transform, false);
                var shelf = UdonSharpUndo.AddComponent<ArtifactShelf>(shelfGo);
                shelf.state = state; shelf.items = new GameObject[ArtifactMath.COUNT];
                var board = Prop(lobbyRoot, "bar_shelf", "ArtifactShelfBoard");
                board.transform.localPosition = TABLE + new Vector3(0f, 0f, 2.4f); board.transform.localRotation = Quaternion.Euler(0f, 270f, 0f);
                for (int k = 0; k < ArtifactMath.COUNT; k++)
                {
                    var a = Prop(lobbyRoot, "artifact_" + k, "Artifact_" + k);
                    a.transform.localPosition = TABLE + new Vector3(0.1f, 1.0f + (k / 6) * 0.55f, 1.6f + (k % 6) * 0.3f);
                    a.transform.localRotation = Quaternion.Euler(0f, 270f, 0f); a.transform.localScale = Vector3.one * 0.6f;
                    a.SetActive(false);
                    shelf.items[k] = a;
                }
                UdonSharpEditorUtility.CopyProxyToUdon(shelf); EditorUtility.SetDirty(shelf);
            }
            // モジュールの棚
            var mrack = Prop(lobbyRoot, "gadget_rack", "ModuleRack");
            mrack.transform.localPosition = MOD_RACK; mrack.transform.localRotation = Quaternion.Euler(0f, 270f, 0f);
            // 取り付け台とバックパック
            var table = Prop(lobbyRoot, "module_table", "ModuleTable");
            table.transform.localPosition = TABLE; table.transform.localRotation = Quaternion.Euler(0f, 270f, 0f);
            var benchGo = new GameObject("ModuleBench"); benchGo.transform.SetParent(root.transform, false);
            var bench = UdonSharpUndo.AddComponent<ModuleBench>(benchGo);
            bench.state = state; bench.hud = hud; bench.wear = wear;
            var clickGo = new GameObject("Sound_click"); clickGo.transform.SetParent(benchGo.transform, false);
            bench.clickSound = clickGo.AddComponent<AudioSource>(); bench.clickSound.playOnAwake = false; bench.clickSound.spatialBlend = 1f;
            bench.clickSound.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/BlockWorld/Audio/click.wav");
            Vector3 packW = lobbyRoot.TransformPoint(TABLE + new Vector3(-0.05f, 28f / 16f, 0f));
            var pack = Prop(root.transform, "worn_backpack", "BenchBackpack");
            pack.transform.position = packW; pack.transform.rotation = Quaternion.Euler(0f, -90f, 0f);   // 背中側（+Z）を壁（-x）へ
            // 差し込み口：バックパックの右（+X）・左（-X）。台の向きでは世界の -z と +z
            bench.socketR = new GameObject("SocketR").transform; bench.socketR.SetParent(pack.transform, false); bench.socketR.localPosition = new Vector3(8f / 16f, -1f / 16f, 5f / 16f);
            bench.socketL = new GameObject("SocketL").transform; bench.socketL.SetParent(pack.transform, false); bench.socketL.localPosition = new Vector3(-8f / 16f, -1f / 16f, 5f / 16f);
            bench.displayR = SocketDisplays(pack.transform, bench, 0); bench.displayL = SocketDisplays(pack.transform, bench, 1);
            var glow = Mat("Assets/BlockWorld/Materials/Gadgets/SocketGlow.mat", "BlockWorld/XrayGlow", new Color(0.3f, 0.65f, 1f));
            bench.glowR = Primitive(bench.socketR, PrimitiveType.Quad, "Glow", glow).gameObject; bench.glowR.transform.localScale = Vector3.one * 0.5f; bench.glowR.SetActive(false);
            bench.glowL = Primitive(bench.socketL, PrimitiveType.Quad, "Glow", glow).gameObject; bench.glowL.transform.localScale = Vector3.one * 0.5f; bench.glowL.SetActive(false);
            // つかめるモジュール（棚に 3 つずつ）
            for (int m = 1; m < GadgetMath.MODULES; m++)
            {
                int i = m - 1;
                Vector3 data = MOD_RACK + new Vector3(0.1f, ys[i / 3], xs[i % 3] + 0.2f);
                Vector3 w = lobbyRoot.TransformPoint(data);
                var go = Prop(root.transform, GadgetMath.ModuleModel(m), "Module_" + GadgetMath.ModuleModel(m));
                go.transform.position = w + new Vector3(0f, 0.15f, 0f); go.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
                go.transform.localScale = Vector3.one * 1.6f;
                var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0.2f, 0f, 0.3f); bc.size = new Vector3(0.45f, 0.8f, 0.6f);
                var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
                var pu = go.AddComponent<VRC.SDK3.Components.VRCPickup>(); pu.pickupable = true;
                var mi = UdonSharpUndo.AddComponent<ModuleItem>(go);
                mi.module = m; mi.state = state; mi.hud = hud; mi.bench = bench;
                mi.label = text(root.transform, "ModLabel_" + m, w + new Vector3(0.35f, -0.12f, 0f), 0.9f);
                mi.label.transform.rotation = face; mi.label.rectTransform.sizeDelta = new Vector2(0.7f, 0.25f);
                UdonSharpEditorUtility.CopyProxyToUdon(mi); EditorUtility.SetDirty(mi);
            }
            UdonSharpEditorUtility.CopyProxyToUdon(bench); EditorUtility.SetDirty(bench);
            return bench;
        }

        static GameObject[] SocketDisplays(Transform pack, ModuleBench bench, int slot)
        {
            var arr = new GameObject[GadgetMath.MODULES];
            for (int m = 0; m < GadgetMath.MODULES; m++)
            {
                var go = Prop(pack, GadgetMath.ModuleModel(m), (slot == 0 ? "R_" : "L_") + GadgetMath.ModuleModel(m));
                go.transform.localPosition = new Vector3((slot == 0 ? 8f : -8f) / 16f, 0f, 0f);
                if (slot == 1) go.transform.localScale = new Vector3(-1f, 1f, 1f);
                if (m > 0)
                {
                    var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0.2f, 0f, 0.3f); bc.size = new Vector3(0.4f, 0.8f, 0.6f);
                    var d = UdonSharpUndo.AddComponent<ModuleDisplay>(go); d.bench = bench; d.slot = slot;
                    SetInteract(d, GadgetMath.ModuleName(m) + "を外す");
                }
                go.SetActive(m == 0);
                arr[m] = go;
            }
            return arr;
        }

        // ---- みんなの背中のバックパック ----
        public static BackpackWear BuildWear(Transform game, PlayerState state)
        {
            var root = new GameObject("BackpackWear"); root.transform.SetParent(game, false);
            var wear = UdonSharpUndo.AddComponent<BackpackWear>(root);
            wear.state = state;
            const int N = 16;
            wear.packs = new Transform[N]; wear.modsR = new GameObject[N * 10]; wear.modsL = new GameObject[N * 10];
            for (int i = 0; i < N; i++)
            {
                var p = Prop(root.transform, "worn_backpack", "Pack_" + i);
                for (int m = 0; m < 10; m++)
                {
                    var r = Prop(p.transform, GadgetMath.ModuleModel(m), "R" + m); r.transform.localPosition = new Vector3(8f / 16f, 0f, 0f); r.SetActive(m == 0);
                    var l = Prop(p.transform, GadgetMath.ModuleModel(m), "L" + m); l.transform.localPosition = new Vector3(-8f / 16f, 0f, 0f); l.transform.localScale = new Vector3(-1f, 1f, 1f); l.SetActive(m == 0);
                    wear.modsR[i * 10 + m] = r; wear.modsL[i * 10 + m] = l;
                }
                p.SetActive(false);
                wear.packs[i] = p.transform;
            }
            UdonSharpEditorUtility.CopyProxyToUdon(wear); EditorUtility.SetDirty(wear);
            return wear;
        }

        // ---- 施設の強化の掲示板（依頼の掲示板）・相場の掲示板 ----
        public static void BuildBoards(Transform lobbyRoot, Transform game, LobbyBuilder.LData d, PlayerState state, Hud hud,
                                       System.Func<Transform, string, Vector3, float, TMPro.TextMeshPro> text)
        {
            var root = new GameObject("Boards"); root.transform.SetParent(game, false);
            var back = Mat("Assets/BlockWorld/Materials/Gadgets/BoardBack.mat", "Sprites/Default", new Color(0.05f, 0.04f, 0.03f, 0.82f));
            foreach (var pi in d.propInstances)
            {
                if (pi.model != "quest_board" && pi.model != "price_board") continue;
                // 前（モデルの -Z）を rot 回だけ (x, z) → (z, −x) で回す
                float fx = 0f, fz = -1f;
                for (int k = 0; k < pi.rot % 4; k++) { float t = fx; fx = fz; fz = -t; }
                Vector3 data = new Vector3(pi.pos[0], pi.pos[1], pi.pos[2]);
                Vector3 frontW = lobbyRoot.TransformVector(new Vector3(fx, 0f, fz)).normalized;   // 根の z の −1 倍も入れる
                Quaternion face = Quaternion.LookRotation(-frontW);   // 文字は前から読める
                float front = FrontDepth(d, pi.model) + 0.03f;        // モデルの一番前（貼った紙や飾り）より前に板を出す
                if (pi.model == "quest_board")
                {
                    Vector3 c = lobbyRoot.TransformPoint(data + new Vector3(fx, 0f, fz) * front + Vector3.up * 1.62f);
                    if (ShopUIBuilder.Plate(root.transform, "FacilityBack", "panel_guild", c - frontW * 0.005f, face) == null)
                    { var bq = Primitive(root.transform, PrimitiveType.Quad, "FacilityBack", back); bq.position = c - frontW * 0.005f; bq.rotation = face; bq.localScale = new Vector3(2.8f, 1.7f, 1f); }
                    var fbGo = new GameObject("FacilityBoard"); fbGo.transform.SetParent(root.transform, false);
                    var fb = UdonSharpUndo.AddComponent<FacilityBoard>(fbGo);
                    fb.state = state; fb.hud = hud;
                    fb.text = text(root.transform, "FacilityText", c + Vector3.up * 0.25f + frontW * 0.02f, 0.9f);
                    fb.text.transform.rotation = face; fb.text.rectTransform.sizeDelta = new Vector2(2.7f, 1.1f); fb.text.alignment = TMPro.TextAlignmentOptions.TopLeft;
                    // 遺物：12 個の絵を 6 × 2 に並べる（持っていない物は影・下に数とかけら）
                    fb.artSlots = new MeshFilter[ArtifactMath.COUNT]; fb.artCounts = new TMPro.TextMeshPro[ArtifactMath.COUNT];
                    fb.artIcons = new Mesh[ArtifactMath.COUNT]; fb.artDim = new Mesh[ArtifactMath.COUNT];
                    Vector3 right = Vector3.Cross(Vector3.up, -frontW).normalized;   // 読む向きの右
                    if (Vector3.Dot(face * Vector3.right, right) < 0f) right = -right;
                    for (int a = 0; a < ArtifactMath.COUNT; a++)
                    {
                        fb.artIcons[a] = ShopUIBuilder.ArtMesh(a, false); fb.artDim[a] = ShopUIBuilder.ArtMesh(a, true);
                        if (a == 0) fb.fragIcons = new Mesh[ArtifactMath.COUNT];
                        fb.fragIcons[a] = ShopUIBuilder.NamedMesh("frag_" + a);
                        Vector3 p = c + right * (-1.12f + (a % 6) * 0.45f) - Vector3.up * (0.4f + (a / 6) * 0.25f) + frontW * 0.02f;
                        var q = ShopUIBuilder.ArtQuad(root.transform, "Art" + a, a, true);
                        if (q != null) { q.transform.position = p; q.transform.rotation = face; q.transform.localScale = new Vector3(1.1f, 1.1f, 1f); fb.artSlots[a] = q; }
                        var ct = text(root.transform, "ArtCount" + a, p + right * 0.2f, 0.5f);
                        ct.transform.rotation = face; ct.rectTransform.sizeDelta = new Vector2(0.24f, 0.22f); ct.alignment = TMPro.TextAlignmentOptions.Left;
                        ct.transform.position = p + right * 0.21f; ct.text = "";
                        fb.artCounts[a] = ct;
                    }
                    // 施設の印（行の左。文字は少し右へ）
                    for (int f = 0; f < RunRules.FACILITIES; f++)
                    {
                        var fq = ShopUIBuilder.NamedQuad(root.transform, "FacIcon" + f, "fac_" + f);
                        if (fq == null) continue;
                        fq.transform.position = c + Vector3.up * (0.25f + 0.55f - 0.135f * (f + 1.5f)) - right * 1.42f + frontW * 0.02f;
                        fq.transform.rotation = face; fq.transform.localScale = new Vector3(0.8f, 0.8f, 1f);
                    }
                    // 行ごとの見えないボタン（文字の行の高さ 0.135）
                    for (int f = 0; f < RunRules.FACILITIES; f++)
                    {
                        var bgo = new GameObject("Upgrade_" + f); bgo.transform.SetParent(root.transform, false);
                        bgo.transform.position = c + Vector3.up * (0.25f + 0.55f - 0.135f * (f + 1.5f)) + frontW * 0.05f; bgo.transform.rotation = face;
                        bgo.AddComponent<BoxCollider>().size = new Vector3(2.6f, 0.12f, 0.05f);
                        var btn = UdonSharpUndo.AddComponent<FacilityButton>(bgo); btn.board = fb; btn.facility = f;
                        SetInteract(btn, PlayerState.FacilityName(f) + "を強化する");
                    }
                    UdonSharpEditorUtility.CopyProxyToUdon(fb); EditorUtility.SetDirty(fb);
                }
                else
                {
                    Vector3 c = lobbyRoot.TransformPoint(data + new Vector3(fx, 0f, fz) * front + Vector3.up * 2.1f);
                    if (ShopUIBuilder.Plate(root.transform, "PriceBack", "panel_prices", c - frontW * 0.005f, face) == null)
                    { var bq = Primitive(root.transform, PrimitiveType.Quad, "PriceBack", back); bq.position = c - frontW * 0.005f; bq.rotation = face; bq.localScale = new Vector3(3.1f, 1.9f, 1f); }
                    var pgo = new GameObject("PriceBoard"); pgo.transform.SetParent(root.transform, false);
                    var pb = UdonSharpUndo.AddComponent<PriceBoard>(pgo);
                    pb.text = text(root.transform, "PriceText", c + frontW * 0.02f, 1.15f);
                    pb.text.transform.rotation = face; pb.text.rectTransform.sizeDelta = new Vector2(2.9f, 1.7f);
                    pb.text.alignment = TMPro.TextAlignmentOptions.Top;   // 題を板の題の線の上に
                    UdonSharpEditorUtility.CopyProxyToUdon(pb); EditorUtility.SetDirty(pb);
                }
            }
        }

        /// <summary>モデルの前（-Z）へ一番出ている所までの距離（ブロック単位）。</summary>
        static float FrontDepth(LobbyBuilder.LData d, string model)
        {
            if (d.propModels != null)
                foreach (var m in d.propModels)
                {
                    if (m.name != model || m.v == null) continue;
                    float minZ = 0f;
                    for (int i = 2; i < m.v.Length; i += 3) if (m.v[i] < minZ) minZ = m.v[i];
                    return -minZ;
                }
            return 0.12f;
        }

        static void SetInteract(UdonSharpBehaviour b, string text)
        {
            UdonSharpEditorUtility.CopyProxyToUdon(b);
            var ub = UdonSharpEditorUtility.GetBackingUdonBehaviour(b);
            if (ub != null) ub.interactText = text;
            EditorUtility.SetDirty(b);
        }
    }
}
