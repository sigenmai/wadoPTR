using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UdonSharpEditor;

namespace BlockWorld.EditorTools
{
    /// <summary>
    /// 店ごとの専用の看板を作る（tools/ui/gen_shop.py の shop_atlas.png と shop_atlas.json の配置どおり）。
    /// 板・紋章・ボタン・アイコンはアトラスの切り抜きの板（明かりの要らない切り抜き）、文字は TMP。中身は ShopUI が書き直す。
    /// 拠点の根は z を −1 倍にしているので、看板はゲームの根に世界の位置で置く。
    /// </summary>
    public static class ShopUIBuilder
    {
        const string TEX = "Assets/BlockWorld/Textures/shop_atlas.png";
        const string JSON = "Assets/BlockWorld/Textures/shop_atlas.json";
        const string OUT = "Assets/BlockWorld/Generated/ShopUI";
        const string MAT = "Assets/BlockWorld/Materials/ShopUI";
        const float Z_ART = -0.003f, Z_TEXT = -0.006f;

        [System.Serializable] public class TextDef { public string name, align; public float x, y, size, width; }
        [System.Serializable] public class ShopDef
        {
            public string key, panel, emblem, title, button, buttonLabel, compare, colAlign;
            public float buttonX, buttonY, emblemX, emblemY, rowStep, colStep, arrowX;
            public int rows, rowsCols;
            public float[] row0, colX, colSize, colWidth, shelf, compareXY, grids, bar;
            public TextDef[] texts;
        }
        [System.Serializable] class Data { public int[] size; public float px; public string[] spriteNames; public int[] spriteRects; public ShopDef[] shops; }

        static Data data;
        static Dictionary<string, Mesh> meshes;
        static Material mat;
        static System.Func<Transform, string, Vector3, float, TMPro.TextMeshPro> textFn;

        /// <summary>読み込み（1 回のシーン作りに 1 回）。無ければ false（看板なしで続ける）。</summary>
        public static bool Load(System.Func<Transform, string, Vector3, float, TMPro.TextMeshPro> text)
        {
            textFn = text;
            string json = BWData.ReadText(JSON);
            if (json == null) { Debug.LogWarning("[BlockWorld] 店の看板の配置がありません：" + JSON + "（python3 tools/ui/gen_shop.py Assets/BlockWorld/Textures）"); data = null; return false; }
            data = JsonUtility.FromJson<Data>(json);
            meshes = new Dictionary<string, Mesh>();
            Directory.CreateDirectory(OUT); Directory.CreateDirectory(MAT);
            var ti = AssetImporter.GetAtPath(TEX) as TextureImporter;
            if (ti != null)
            {
                ti.textureType = TextureImporterType.Default; ti.filterMode = FilterMode.Point; ti.mipmapEnabled = false;
                ti.textureCompression = TextureImporterCompression.Uncompressed; ti.wrapMode = TextureWrapMode.Clamp;
                ti.alphaIsTransparency = true; ti.sRGBTexture = true; ti.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TEX);
            if (tex == null) { Debug.LogWarning("[BlockWorld] 店の看板の絵がありません：" + TEX); data = null; return false; }
            string path = MAT + "/ShopSprite.mat";
            mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("Unlit/Transparent Cutout");
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = sh; mat.mainTexture = tex; mat.SetFloat("_Cutoff", 0.5f);
            EditorUtility.SetDirty(mat);
            return true;
        }

        static ShopDef Def(string key)
        {
            if (data == null || data.shops == null) return null;
            foreach (var s in data.shops) if (s.key == key) return s;
            return null;
        }

        static bool Has(string name) { return System.Array.IndexOf(data.spriteNames, name) >= 0; }

        static int[] Rect(string name)
        {
            int i = System.Array.IndexOf(data.spriteNames, name);
            if (i < 0) return null;
            return new[] { data.spriteRects[i * 4], data.spriteRects[i * 4 + 1], data.spriteRects[i * 4 + 2], data.spriteRects[i * 4 + 3] };
        }

        /// <summary>切り抜きの板（中心が原点。pivotLeft なら左端が原点）。前（見える面）は −Z。</summary>
        static Mesh SpriteMesh(string name, bool pivotLeft)
        {
            string key = name + (pivotLeft ? "_L" : "");
            if (meshes.TryGetValue(key, out var cached)) return cached;
            int[] r = Rect(name);
            if (r == null) { Debug.LogWarning("[BlockWorld] 店の看板の絵がありません：" + name); return null; }
            float W = data.size[0], H = data.size[1], px = data.px;
            float w = r[2] * px, h = r[3] * px, x0 = pivotLeft ? 0f : -w / 2f, x1 = x0 + w;
            float u0 = r[0] / W, u1 = (r[0] + r[2]) / W, v1 = 1f - r[1] / H, v0 = 1f - (r[1] + r[3]) / H;
            var m = new Mesh { name = "Shop_" + key };
            m.vertices = new[] { new Vector3(x0, -h / 2f, 0f), new Vector3(x0, h / 2f, 0f), new Vector3(x1, h / 2f, 0f), new Vector3(x1, -h / 2f, 0f) };
            m.uv = new[] { new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, OUT + "/" + m.name + ".asset");
            meshes[key] = m;
            return m;
        }

        static MeshFilter Quad(Transform parent, string name, string sprite, float x, float y, float z, float scale, bool pivotLeft = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(x, y, z);
            go.transform.localScale = new Vector3(scale, scale, 1f);
            var mf = go.AddComponent<MeshFilter>();
            if (sprite != null) mf.sharedMesh = SpriteMesh(sprite, pivotLeft);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return mf;
        }

        static TMPro.TextMeshPro Label(Transform parent, string name, float x, float y, float size, float width, string align, Color col, int lines)
        {
            var t = textFn(parent, name, Vector3.zero, size);
            t.transform.SetParent(parent, false);
            t.transform.localPosition = new Vector3(x, y, Z_TEXT);
            t.transform.localRotation = Quaternion.identity;
            t.transform.localScale = Vector3.one;
            t.rectTransform.sizeDelta = new Vector2(width, size * 0.12f * lines + 0.02f);
            t.alignment = align == "l" ? TMPro.TextAlignmentOptions.Left : align == "r" ? TMPro.TextAlignmentOptions.Right : TMPro.TextAlignmentOptions.Center;
            t.enableWordWrapping = false;
            t.enableAutoSizing = true; t.fontSizeMax = size; t.fontSizeMin = size * 0.45f;
            t.color = col;
            t.text = "";
            return t;
        }

        static Mesh[] Icons(string prefix, int n)
        {
            var a = new Mesh[n];
            for (int i = 0; i < n; i++) if (Has(prefix + i)) a[i] = SpriteMesh(prefix + i, false);
            return a;
        }

        /// <summary>店の看板を 1 枚作る。key：SELL・DEPOSIT・PICKAXE・WEAPON・BACKPACK・RETURN・GADGETS。</summary>
        public static ShopUI Build(Transform parent, string key, int mode, Vector3 worldPos, Quaternion worldRot,
                                   ShopCounter counter, PlayerState state, RunController run, DepartureTrain train)
        {
            var s = Def(key);
            if (s == null) { if (data != null) Debug.LogWarning("[BlockWorld] 店の看板の配置がありません：" + key); return null; }
            float px = data.px;
            var root = new GameObject("ShopUI_" + key);
            root.transform.SetParent(parent, false);
            root.transform.position = worldPos; root.transform.rotation = worldRot;
            var ui = UdonSharpEditor.UdonSharpUndo.AddComponent<ShopUI>(root);
            ui.mode = mode; ui.counter = counter; ui.state = state; ui.run = run; ui.train = train;
            ui.dark = s.panel != "panel_market";
            Color ink = ui.dark ? new Color(0.96f, 0.93f, 0.84f) : new Color(0.2f, 0.12f, 0.055f);
            Color gold = new Color(1f, 0.925f, 0.7f);

            Quad(root.transform, "Panel", s.panel, 0f, 0f, 0f, 1f);
            Quad(root.transform, "Emblem", s.emblem, s.emblemX * px, s.emblemY * px, Z_ART, 1f);
            var byName = new Dictionary<string, TMPro.TextMeshPro>();
            foreach (var t in s.texts)
            {
                int lines = t.name == "cur" || t.name == "next" ? 3 : t.name == "cost" ? 2 : 1;
                var tm = Label(root.transform, "Text_" + t.name, t.x * px, t.y * px, t.size, t.width * px, t.align, t.name == "title" ? gold : ink, lines);
                byName[t.name] = tm;
            }
            if (byName.TryGetValue("title", out var title)) title.text = s.title;
            byName.TryGetValue("total", out ui.tTotal); byName.TryGetValue("status", out ui.tStatus); byName.TryGetValue("info", out ui.tInfo);
            byName.TryGetValue("cur", out ui.tCur); byName.TryGetValue("next", out ui.tNext); byName.TryGetValue("cost", out ui.tCost);
            byName.TryGetValue("quota", out ui.tQuota);

            // 絵（ShopUI が差し替える）
            ui.oreIcons = Icons("ore_", MineGen.BLOCK_TYPES);
            ui.pickIcons = Icons("pick_", PickaxeMath.TIERS);
            ui.swordIcons = Icons("sword_", WeaponMath.TIERS);
            ui.itemIcons = Icons("item_", BackpackMath.ITEM_KINDS);
            ui.itemDim = new Mesh[BackpackMath.ITEM_KINDS];
            for (int k = 0; k < BackpackMath.ITEM_KINDS; k++) if (Has("item_" + k + "_dim")) ui.itemDim[k] = SpriteMesh("item_" + k + "_dim", false);
            ui.arrowUp = SpriteMesh("arrow_up", false); ui.arrowDown = SpriteMesh("arrow_down", false);
            ui.cellMesh = SpriteMesh("cell", false); ui.cellNewMesh = SpriteMesh("cell_new", false);
            ui.barFillMesh = SpriteMesh("bar_fill", true); ui.barDoneMesh = SpriteMesh("bar_done", true);

            // 行（買い取り所：アイコン・名前・単価・小計・矢印／道具屋：2 列のアイコンと名前）
            if (s.rows > 0)
            {
                int cols = s.rowsCols > 0 ? s.rowsCols : 1;
                ui.rowRoots = new GameObject[s.rows]; ui.rowIcons = new MeshFilter[s.rows]; ui.rowArrows = new MeshFilter[s.rows];
                ui.rowA = new TMPro.TextMeshPro[s.rows]; ui.rowB = new TMPro.TextMeshPro[s.rows]; ui.rowC = new TMPro.TextMeshPro[s.rows];
                for (int i = 0; i < s.rows; i++)
                {
                    float rx = (s.row0[0] + (i % cols) * s.colStep) * px, ry = (s.row0[1] + (i / cols) * s.rowStep) * px;
                    var row = new GameObject("Row" + i).transform; row.SetParent(root.transform, false); row.localPosition = new Vector3(rx, ry, 0f);
                    ui.rowRoots[i] = row.gameObject;
                    bool gadgets = key == "GADGETS";
                    ui.rowIcons[i] = Quad(row, "Icon", null, 0f, 0f, Z_ART, gadgets ? 0.55f : 0.6f);
                    for (int c = 0; c < s.colX.Length && c < 3; c++)
                    {
                        float cx = gadgets ? 7f * px : (s.colX[c] - s.row0[0]) * px;
                        string al = s.colAlign.Substring(c, 1);
                        var tm = Label(row, "Col" + c, 0f, 0f, s.colSize[c], s.colWidth[c] * px, al, ink, 1);
                        // 左ぞろえは左端、右ぞろえは右端を cx に合わせる（板の幅の半分ずらす）
                        float half = s.colWidth[c] * px / 2f;
                        tm.transform.localPosition = new Vector3(al == "l" ? cx + half : al == "r" ? cx - half : cx, 0f, Z_TEXT);
                        if (c == 0) ui.rowA[i] = tm; else if (c == 1) ui.rowB[i] = tm; else ui.rowC[i] = tm;
                    }
                    if (!gadgets) { ui.rowArrows[i] = Quad(row, "Arrow", "arrow_up", (s.arrowX - s.row0[0]) * px, 0f, Z_ART, 1f); }
                }
            }
            // 倉庫の棚（10 種）
            if (s.shelf != null && s.shelf.Length == 4)
            {
                ui.shelfIcons = new MeshFilter[10]; ui.shelfTexts = new TMPro.TextMeshPro[10];
                for (int i = 0; i < 10; i++)
                {
                    float x = (s.shelf[0] + (i % 5) * s.shelf[2]) * px, y = (s.shelf[1] + (i / 5) * s.shelf[3]) * px;
                    int ore = ui.ShelfOre(i);
                    ui.shelfIcons[i] = Quad(root.transform, "Shelf" + i, Has("ore_" + ore) ? "ore_" + ore : null, x, y, Z_ART, 0.7f);
                    float w = 16f * px;
                    ui.shelfTexts[i] = Label(root.transform, "ShelfText" + i, x + 7f * px + w / 2f, y, 0.55f, w, "l", ink, 1);
                }
            }
            // 今 → 次 の絵（鍛冶屋）
            if (!string.IsNullOrEmpty(s.compare) && s.compareXY != null && s.compareXY.Length == 3)
            {
                float y = s.compareXY[2] * px;
                ui.curIcon = Quad(root.transform, "CurIcon", null, s.compareXY[0] * px, y, Z_ART, 1.4f);
                ui.nextIcon = Quad(root.transform, "NextIcon", null, s.compareXY[1] * px, y, Z_ART, 1.4f);
                Quad(root.transform, "Arrow", "arrow_right", 0f, y, Z_ART, 1.2f);
            }
            // 要る遺物（ボタンの右：アイコンと 持っている数 / 要る数）
            if (!string.IsNullOrEmpty(s.compare) || (s.grids != null && s.grids.Length == 3))
            {
                ui.reqIcons = new MeshFilter[2]; ui.reqTexts = new TMPro.TextMeshPro[2];
                for (int k = 0; k < 2; k++)
                {
                    float rx = (36f + k * 22f) * px, ry = -45f * px;
                    ui.reqIcons[k] = Quad(root.transform, "ReqArt" + k, null, rx, ry, Z_ART, 0.9f);
                    ui.reqTexts[k] = Label(root.transform, "ReqArtText" + k, rx + 8f * px + 7f * px, ry, 0.55f, 14f * px, "l", ink, 1);
                }
                ui.artIcons = new Mesh[ArtifactMath.COUNT];
                for (int a = 0; a < ArtifactMath.COUNT; a++) ui.artIcons[a] = ArtMesh(a, false);
            }
            // 今 → 次 のマス目（工房）
            if (s.grids != null && s.grids.Length == 3)
            {
                float y = s.grids[2] * px;
                ui.cellStep = 7f * px; ui.gridSpan = 42f * px;
                var cg = new GameObject("CurGrid").transform; cg.SetParent(root.transform, false); cg.localPosition = new Vector3(s.grids[0] * px, y, Z_ART);
                var ng = new GameObject("NextGrid").transform; ng.SetParent(root.transform, false); ng.localPosition = new Vector3(s.grids[1] * px, y, Z_ART);
                ui.curGrid = cg; ui.nextGrid = ng;
                ui.curCells = new Transform[64]; ui.nextCells = new Transform[64]; ui.nextCellFilters = new MeshFilter[64];
                for (int k = 0; k < 64; k++)
                {
                    ui.curCells[k] = Quad(cg, "Cell" + k, "cell", 0f, 0f, 0f, 1f).transform;
                    var nf = Quad(ng, "Cell" + k, "cell", 0f, 0f, 0f, 1f);
                    ui.nextCells[k] = nf.transform; ui.nextCellFilters[k] = nf;
                }
                Quad(root.transform, "Arrow", "arrow_right", 0f, y, Z_ART, 1.2f);
            }
            // 要る遺物（ボタンの右：アイコンと 持っている数 / 要る数）
            if (!string.IsNullOrEmpty(s.compare) || (s.grids != null && s.grids.Length == 3))
            {
                ui.reqIcons = new MeshFilter[2]; ui.reqTexts = new TMPro.TextMeshPro[2];
                for (int k = 0; k < 2; k++)
                {
                    float rx = (36f + k * 22f) * px, ry = -45f * px;
                    ui.reqIcons[k] = Quad(root.transform, "ReqArt" + k, null, rx, ry, Z_ART, 0.9f);
                    ui.reqTexts[k] = Label(root.transform, "ReqArtText" + k, rx + 8f * px + 7f * px, ry, 0.55f, 14f * px, "l", ink, 1);
                }
                ui.artIcons = new Mesh[ArtifactMath.COUNT];
                for (int a = 0; a < ArtifactMath.COUNT; a++) ui.artIcons[a] = ArtMesh(a, false);
            }
            // ノルマの棒（帰りのトロッコ）
            if (s.bar != null && s.bar.Length == 2)
            {
                const float k = 1.2f;
                int[] br = Rect("bar_back");
                float bw = br[2] * px * k;
                Quad(root.transform, "BarBack", "bar_back", s.bar[0] * px, s.bar[1] * px, Z_ART * 0.5f, k);
                var fill = Quad(root.transform, "BarFill", null, s.bar[0] * px - bw / 2f, s.bar[1] * px, Z_ART, k);
                fill.sharedMesh = ui.barFillMesh;
                ui.barFill = fill.transform; ui.barFillFilter = fill;
            }
            // ボタン（窓口と同じことをする）
            if (!string.IsNullOrEmpty(s.button))
            {
                var bf = Quad(root.transform, "Button", s.button, s.buttonX * px, s.buttonY * px, Z_ART, 1f);
                ui.buttonFilter = bf; ui.buttonOn = bf.sharedMesh; ui.buttonOff = SpriteMesh("btn_gray", false);
                int[] r = Rect(s.button);
                var bc = bf.gameObject.AddComponent<BoxCollider>(); bc.size = new Vector3(r[2] * px, r[3] * px, 0.06f);
                ui.tButton = Label(bf.transform, "Label", 0f, 0f, 0.7f, r[2] * px * 0.9f, "c", new Color(1f, 0.98f, 0.93f), 1);
                ui.tButton.transform.localPosition = new Vector3(0f, 0.004f, Z_TEXT - Z_ART);
                ui.tButton.text = s.buttonLabel;
                var b = UdonSharpEditor.UdonSharpUndo.AddComponent<ShopButton>(bf.gameObject);
                b.counter = counter; b.ui = ui;
                UdonSharpEditorUtility.CopyProxyToUdon(b);
                var ub = UdonSharpEditorUtility.GetBackingUdonBehaviour(b);
                if (ub != null) ub.interactText = s.buttonLabel;
                EditorUtility.SetDirty(b);
            }
            UdonSharpEditorUtility.CopyProxyToUdon(ui); EditorUtility.SetDirty(ui);
            return ui;
        }

        /// <summary>アトラスの板を 1 枚、世界の位置に置く（拠点の掲示板の下地など）。読み込めていなければ null。</summary>
        public static Transform Plate(Transform parent, string name, string sprite, Vector3 worldPos, Quaternion worldRot)
        {
            if (data == null || !Has(sprite)) return null;
            var mf = Quad(parent, name, sprite, 0f, 0f, 0f, 1f);
            mf.transform.position = worldPos; mf.transform.rotation = worldRot;
            return mf.transform;
        }

        /// <summary>遺物のアイコンの板（dim = まだ持っていない影）。看板の絵が無ければ null。</summary>
        public static MeshFilter ArtQuad(Transform parent, string name, int a, bool dim)
        {
            if (data == null || !Has("art_" + a)) return null;
            return Quad(parent, name, "art_" + a + (dim ? "_dim" : ""), 0f, 0f, 0f, 1f);
        }

        /// <summary>名前の絵の板（無ければ null）。</summary>
        public static MeshFilter NamedQuad(Transform parent, string name, string sprite)
        {
            if (data == null || !Has(sprite)) return null;
            return Quad(parent, name, sprite, 0f, 0f, 0f, 1f);
        }

        public static Mesh NamedMesh(string sprite) { return data != null && Has(sprite) ? SpriteMesh(sprite, false) : null; }

        public static Mesh ArtMesh(int a, bool dim) { return data != null && Has("art_" + a) ? SpriteMesh("art_" + a + (dim ? "_dim" : ""), false) : null; }

        public static void Finish() { AssetDatabase.SaveAssets(); }
    }
}
