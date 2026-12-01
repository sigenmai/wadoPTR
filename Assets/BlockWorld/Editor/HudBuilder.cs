using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlockWorld.EditorTools
{
    /// <summary>
    /// ダンジョンズ風の HUD を作る（tools/ui/gen_hud.py の hud_atlas.png と hud_atlas.json の配置どおり）。
    /// 絵はアトラスの切り抜きの板（HudSprite：いつも手前に描く）、文字は TMP の Overlay の材質（いつも手前）。
    /// </summary>
    public static class HudBuilder
    {
        const string TEX = "Assets/BlockWorld/Textures/hud_atlas.png";
        const string JSON = "Assets/BlockWorld/Textures/hud_atlas.json";
        const string OUT = "Assets/BlockWorld/Generated/Hud";
        const string MAT = "Assets/BlockWorld/Materials/Hud";

        [System.Serializable] class Item { public string name, group, parent, sprite, pivot; public float x, y, z, s; }
        [System.Serializable] class TextItem { public string name, parent, align; public float x, y, size, width; public int bold; }
        [System.Serializable] class Data { public int[] size; public float px; public string[] spriteNames; public int[] spriteRects; public Item[] itemsU; public TextItem[] textsU; }

        static Data data;
        static Dictionary<string, Mesh> meshes;
        static Material spriteMat, textMat;

        public static void Build(Transform hudRoot, Hud hud, System.Func<Transform, string, Vector3, float, TMPro.TextMeshPro> text)
        {
            if (!File.Exists(JSON)) { Debug.LogWarning("[BlockWorld] HUD の配置がありません：" + JSON + "（python3 tools/ui/gen_hud.py Assets/BlockWorld/Textures）"); return; }
            data = JsonUtility.FromJson<Data>(File.ReadAllText(JSON));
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
            spriteMat = Mat(MAT + "/HudSprite.mat", "BlockWorld/HudSprite", tex);
            textMat = TextMaterial();

            var mineGroup = new GameObject("MineGroup").transform; mineGroup.SetParent(hudRoot, false);
            hud.mineGroup = mineGroup.gameObject;
            var nodes = new Dictionary<string, Transform>();
            foreach (var it in data.itemsU)
            {
                Transform par = it.parent != "" ? nodes[it.parent] : (it.group == "mine" ? mineGroup : hudRoot);
                var go = new GameObject(it.name);
                go.transform.SetParent(par, false);
                go.transform.localPosition = new Vector3(it.x, it.y, it.z);
                go.transform.localScale = Vector3.one * it.s;
                if (it.sprite != "")
                {
                    go.AddComponent<MeshFilter>().sharedMesh = SpriteMesh(it.sprite, it.pivot == "l");
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = it.name == "OrbLiquid" ? LiquidMat(tex, it.sprite) : spriteMat;
                    r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                }
                nodes[it.name] = go.transform;
            }
            var texts = new Dictionary<string, TMPro.TextMeshPro>();
            foreach (var t in data.textsU)
            {
                var tm = text(nodes[t.parent], t.name, Vector3.zero, t.size);
                tm.transform.SetParent(nodes[t.parent], false);
                tm.transform.localPosition = new Vector3(t.x, t.y, -0.004f);
                tm.transform.localRotation = Quaternion.identity;
                tm.rectTransform.sizeDelta = new Vector2(t.width, 0.2f);
                tm.alignment = t.align == "l" ? TMPro.TextAlignmentOptions.Left : t.align == "r" ? TMPro.TextAlignmentOptions.Right : TMPro.TextAlignmentOptions.Center;
                if (t.bold == 1) tm.fontStyle = TMPro.FontStyles.Bold;
                tm.enableWordWrapping = false;
                if (textMat != null) tm.fontSharedMaterial = textMat;
                tm.text = "";
                texts[t.name] = tm;
            }
            // つなぐ
            hud.timerPlate = nodes["Timer"]; hud.orbRoot = nodes["Orb"]; hud.ribbonRoot = nodes["Ribbon"]; hud.bannerRoot = nodes["Banner"];
            hud.orbLiquid = nodes["OrbLiquid"].GetComponent<MeshRenderer>();
            hud.slotRoots = new[] { nodes["Slot0"].gameObject, nodes["Slot1"].gameObject, nodes["Slot2"].gameObject };
            hud.slotIcons = new[] { nodes["Slot0Icon"].GetComponent<MeshFilter>(), nodes["Slot1Icon"].GetComponent<MeshFilter>(), nodes["Slot2Icon"].GetComponent<MeshFilter>() };
            hud.pickIcon = nodes["PickIcon"].GetComponent<MeshFilter>();
            hud.bagFill = nodes["BagFill"]; hud.digFill = nodes["DigFill"]; hud.digRoot = nodes["Dig"].gameObject;
            hud.feedRoots = new Transform[4]; hud.feedIcons = new MeshFilter[4]; hud.feedTexts = new TMPro.TextMeshPro[4];
            for (int i = 0; i < 4; i++)
            {
                hud.feedRoots[i] = nodes["Feed" + i]; hud.feedIcons[i] = nodes["Feed" + i + "Icon"].GetComponent<MeshFilter>(); hud.feedTexts[i] = texts["Feed" + i + "Text"];
                nodes["Feed" + i].gameObject.SetActive(false);
            }
            hud.timerText = texts["TimerText"]; hud.messageText = texts["MessageText"]; hud.labelText = texts["LabelText"]; hud.titleText = texts["TitleText"];
            hud.titleText.color = new Color(1f, 0.85f, 0.3f);
            hud.bagText = texts["BagText"]; hud.moneyText = texts["MoneyText"]; hud.keyHint = texts["KeyHint"];
            hud.keyHint.text = "Q 選ぶ / F 使う";
            hud.countTexts = new[] { texts["Count0"], texts["Count1"], texts["Count2"] };
            nodes["Ribbon"].gameObject.SetActive(false); nodes["Banner"].gameObject.SetActive(false);
            // アイコン
            hud.oreIcons = new Mesh[MineGen.BLOCK_TYPES];
            for (int o = 0; o < MineGen.BLOCK_TYPES; o++) if (Has("ore_" + o)) hud.oreIcons[o] = SpriteMesh("ore_" + o, false);
            hud.itemIcons = new Mesh[BackpackMath.ITEM_KINDS];
            for (int k = 0; k < BackpackMath.ITEM_KINDS; k++) if (Has("item_" + k)) hud.itemIcons[k] = SpriteMesh("item_" + k, false);
            hud.pickIcons = new Mesh[PickaxeMath.TIERS];
            for (int t = 0; t < PickaxeMath.TIERS; t++) hud.pickIcons[t] = SpriteMesh("pick_" + t, false);
            hud.coinIcon = SpriteMesh("coin", false); hud.gemIcon = SpriteMesh("gem", false);
            AssetDatabase.SaveAssets();
        }

        static bool Has(string name) { return System.Array.IndexOf(data.spriteNames, name) >= 0; }

        static int[] Rect(string name)
        {
            int i = System.Array.IndexOf(data.spriteNames, name);
            return new[] { data.spriteRects[i * 4], data.spriteRects[i * 4 + 1], data.spriteRects[i * 4 + 2], data.spriteRects[i * 4 + 3] };
        }

        /// <summary>アトラスの切り抜きの板（大きさ = ピクセル × px メートル）。left なら左端が原点（ゲージ）。</summary>
        static Mesh SpriteMesh(string name, bool left)
        {
            string key = name + (left ? "_l" : "");
            Mesh m;
            if (meshes.TryGetValue(key, out m)) return m;
            int[] r = Rect(name);
            float W = data.size[0], H = data.size[1];
            float w = r[2] * data.px, h = r[3] * data.px;
            float x0 = left ? 0f : -w / 2f, x1 = left ? w : w / 2f;
            float u0 = r[0] / W, u1 = (r[0] + r[2]) / W, v0 = 1f - (r[1] + r[3]) / H, v1 = 1f - r[1] / H;
            m = new Mesh { name = "Hud_" + key };
            m.vertices = new[] { new Vector3(x0, -h / 2f, 0f), new Vector3(x1, -h / 2f, 0f), new Vector3(x1, h / 2f, 0f), new Vector3(x0, h / 2f, 0f) };
            m.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds(); m.RecalculateNormals();
            AssetDatabase.CreateAsset(m, OUT + "/" + m.name + ".asset");
            meshes[key] = m;
            return m;
        }

        static Material Mat(string path, string shader, Texture2D tex)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(m, path); }
            m.mainTexture = tex;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>体力の玉の液体：_Fill で下から何割まで描くか。切り抜きの V の範囲を渡す。</summary>
        static Material LiquidMat(Texture2D tex, string sprite)
        {
            var m = Mat(MAT + "/HudLiquid.mat", "BlockWorld/HudSprite", tex);
            int[] r = Rect(sprite);
            float H = data.size[1];
            m.SetFloat("_FillMin", 1f - (r[1] + r[3]) / H); m.SetFloat("_FillMax", 1f - r[1] / H); m.SetFloat("_Fill", 1f);
            m.renderQueue = 4009;   // 枠より先
            return m;
        }

        /// <summary>TMP の文字もいつも手前に（Distance Field Overlay）。</summary>
        static Material TextMaterial()
        {
            var font = BWFont.Font();
            var sh = Shader.Find("TextMeshPro/Distance Field Overlay");
            if (font == null || sh == null) return null;
            string path = MAT + "/HudText.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.CopyPropertiesFromMaterial(font.material);
            m.shader = sh;
            m.renderQueue = 4020;   // 絵（4010）より後
            // 黒いふち（ダンジョンズの文字のように）
            m.EnableKeyword("OUTLINE_ON");
            m.SetFloat("_OutlineWidth", 0.22f);
            m.SetColor("_OutlineColor", new Color(0.07f, 0.05f, 0.04f, 1f));
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
