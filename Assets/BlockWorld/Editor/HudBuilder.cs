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
            string json = BWData.ReadText(JSON);
            if (json == null) { Debug.LogWarning("[BlockWorld] HUD の配置がありません：" + JSON + "（python3 tools/ui/gen_hud.py Assets/BlockWorld/Textures）"); return; }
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
                    // 同じ並び（Overlay）の絵は距離だけで順が決まり、枠と中の絵がほぼ同じ距離だと枠が上に描かれることがある：子ほど後に描く
                    int level = 0; for (string p = it.parent; p != ""; ) { level++; var pi = System.Array.Find(data.itemsU, x => x.name == p); p = pi != null ? pi.parent : ""; }
                    r.sortingOrder = level * 10 + Mathf.RoundToInt(-it.z * 1000f);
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
            if (nodes.ContainsKey("BannerIcon")) hud.bannerIcon = nodes["BannerIcon"].GetComponent<MeshFilter>();
            hud.orbLiquid = nodes["OrbLiquid"].GetComponent<MeshRenderer>();
            hud.slotRoots = new[] { nodes["Slot0"].gameObject, nodes["Slot1"].gameObject, nodes["Slot2"].gameObject };
            hud.slotIcons = new[] { nodes["Slot0Icon"].GetComponent<MeshFilter>(), nodes["Slot1Icon"].GetComponent<MeshFilter>(), nodes["Slot2Icon"].GetComponent<MeshFilter>() };
            hud.pickIcon = nodes["PickIcon"].GetComponent<MeshFilter>();
            hud.weaponIcon = nodes["WeaponIcon"].GetComponent<MeshFilter>(); nodes["WeaponIcon"].gameObject.SetActive(false);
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
            hud.evIcons = Set("ev_", 12); hud.rsIcons = Set("rs_", RunRules.RESTRICTION_TYPES); hud.seasonIcons = Set("season_", MapCycle.SEASONS);
            hud.biomeIcons = Set("biome_", 4); hud.fragIcons = Set("frag_", ArtifactMath.COUNT); hud.modIcons = Set("mod_", GadgetMath.MODULES);
            hud.itemIcons = new Mesh[BackpackMath.ITEM_KINDS];
            for (int k = 0; k < BackpackMath.ITEM_KINDS; k++) if (Has("item_" + k)) hud.itemIcons[k] = SpriteMesh("item_" + k, false);
            hud.pickIcons = new Mesh[PickaxeMath.TIERS];
            for (int t = 0; t < PickaxeMath.TIERS; t++) hud.pickIcons[t] = SpriteMesh("pick_" + t, false);
            hud.artIcons = new Mesh[ArtifactMath.COUNT];
            for (int a = 0; a < ArtifactMath.COUNT; a++) hud.artIcons[a] = SpriteMesh("art_" + a, false);
            hud.coinIcon = SpriteMesh("coin", false); hud.gemIcon = SpriteMesh("gem", false);
            hud.weaponIcons = new Mesh[WeaponMath.TIERS];
            if (Has("sword_0")) hud.weaponIcons[0] = SpriteMesh("sword_0", false);
            for (int t = 1; t < WeaponMath.TIERS; t++) hud.weaponIcons[t] = SpriteMesh("sword_" + t, false);
            AssetDatabase.SaveAssets();
        }

        // ---- 開いたバックパック（BackpackView）----
        public static BackpackView BuildBag(Transform game, PlayerState state, RunController run, GadgetController gadgets, Hud hud,
                                            System.Func<Transform, string, Vector3, float, TMPro.TextMeshPro> text, System.Func<string, AudioClip> clip)
        {
            const float CELL = 0.07f;
            var holder = new GameObject("BackpackView"); holder.transform.SetParent(game, false);
            var view = UdonSharpEditor.UdonSharpUndo.AddComponent<BackpackView>(holder);
            view.state = state; view.run = run; view.gadgets = gadgets; view.hud = hud; view.cell = CELL;
            var root = new GameObject("OpenBag").transform; root.SetParent(holder.transform, false);
            view.root = root;
            // バックパックの模型は出さない（マス目の板だけ。付けているモジュールは題の行に名前で出す）
            view.modR = new GameObject[0]; view.modL = new GameObject[0];
            // 板（いちばん大きいマス目 8×8 が入る木の板）
            var bg = Quad(root, "Board", "plate_board", 0.002f);
            float bs = (8 * CELL + 0.06f) / (64 * data.px); bg.localScale = new Vector3(bs, bs, 1f); bg.localPosition = new Vector3(0f, 0f, 0.006f); Order(bg, 0);
            var board = new GameObject("Grid").transform; board.SetParent(root, false); view.board = board;
            float slotScale = CELL / (28 * data.px) * 0.98f, iconScale = CELL * 0.8f / (16 * data.px);
            view.cellQuads = new Transform[64]; view.cellRenderers = new Renderer[64];
            for (int i = 0; i < 64; i++)
            {
                var q = Quad(board, "Cell" + i, "slot", 0.002f); q.localScale = Vector3.one * slotScale; Order(q, 10);
                view.cellQuads[i] = q; view.cellRenderers[i] = q.GetComponent<MeshRenderer>();
                q.gameObject.SetActive(false);
            }
            view.tiles = new Transform[64]; view.tileIcons = new MeshFilter[64]; view.tileCounts = new TMPro.TextMeshPro[64]; view.tileBacks = new Transform[64];
            float backScale = CELL * 0.96f / (16 * data.px);
            view.iconBase = Vector3.one * iconScale; view.backBase = new Vector3(backScale, backScale, 1f);
            for (int i = 0; i < 64; i++)
            {
                var t = new GameObject("Tile" + i).transform; t.SetParent(board, false);
                var back = Quad(t, "Back", "tile", 0.001f); back.localScale = new Vector3(backScale, backScale, 1f); view.tileBacks[i] = back; Order(back, 20);
                var ic = Quad(t, "Icon", "ore_11", 0f); ic.localScale = Vector3.one * iconScale; Order(ic, 30);
                var cnt = text(t, "Count", Vector3.zero, 0.3f);
                cnt.transform.SetParent(t, false); cnt.transform.localPosition = new Vector3(CELL * 0.28f, -CELL * 0.3f, -0.003f); cnt.transform.localRotation = Quaternion.identity;
                cnt.rectTransform.sizeDelta = new Vector2(CELL, 0.04f); cnt.alignment = TMPro.TextAlignmentOptions.Right; cnt.fontStyle = TMPro.FontStyles.Bold; Order(cnt.transform, 60);
                if (textMat != null) cnt.fontSharedMaterial = textMat;
                view.tiles[i] = t; view.tileIcons[i] = ic.GetComponent<MeshFilter>(); view.tileCounts[i] = cnt;
                t.gameObject.SetActive(false);
            }
            var cur = new GameObject("Cursor").transform; cur.SetParent(board, false); view.cursor = cur;
            var cq = Quad(cur, "Frame", "slot_sel", -0.002f); cq.localScale = Vector3.one * (CELL / (28 * data.px)); Order(cq, 40);
            view.cursorRenderer = cq.GetComponent<MeshRenderer>();
            var held = new GameObject("Held").transform; held.SetParent(root, false); view.held = held;
            var hq = Quad(held, "Icon", "ore_11", 0f); hq.localScale = Vector3.one * iconScale * 1.1f; Order(hq, 50); view.heldIcon = hq.GetComponent<MeshFilter>();
            held.gameObject.SetActive(false);
            // 文字（板の上と下）
            view.titleText = text(root, "Title", Vector3.zero, 0.42f);
            view.titleText.transform.SetParent(root, false); view.titleText.transform.localPosition = new Vector3(0f, 4 * CELL + 0.06f, -0.004f); view.titleText.transform.localRotation = Quaternion.identity;
            view.titleText.rectTransform.sizeDelta = new Vector2(0.8f, 0.06f); view.titleText.fontStyle = TMPro.FontStyles.Bold;
            view.helpText = text(root, "Help", Vector3.zero, 0.26f);
            view.helpText.transform.SetParent(root, false); view.helpText.transform.localPosition = new Vector3(0f, -4 * CELL - 0.05f, -0.004f); view.helpText.transform.localRotation = Quaternion.identity;
            view.helpText.rectTransform.sizeDelta = new Vector2(0.9f, 0.05f);
            if (textMat != null) { view.titleText.fontSharedMaterial = textMat; view.helpText.fontSharedMaterial = textMat; }
            // 倉庫（チェストのように：倉庫の窓口で開くと板の右に出る。鉱石 10 種の棚と「全部預ける」）
            const float SS = 0.1f;
            var st = new GameObject("Storage").transform; st.SetParent(root, false); view.storageRoot = st; view.storageCell = SS;
            var sbg = Quad(st, "Back", "plate_board", 0.006f);
            float sbs = (5 * SS + 0.06f) / (64 * data.px); sbg.localScale = new Vector3(sbs, sbs * (2 * SS + 0.2f) / (5 * SS + 0.06f), 1f);
            sbg.localPosition = new Vector3(2.5f * SS, -SS - 0.02f, 0.006f); Order(sbg, 0);
            view.storageSlots = new Transform[10]; view.storageIcons = new MeshFilter[10]; view.storageCounts = new TMPro.TextMeshPro[10];
            for (int i = 0; i < 10; i++)
            {
                var sl = Quad(st, "Slot" + i, "slot", 0.002f); sl.localScale = Vector3.one * (SS * 0.94f / (28 * data.px)); Order(sl, 10);
                sl.localPosition = new Vector3((i % 5 + 0.5f) * SS, -(i / 5 + 0.5f) * SS, 0.002f);
                var ic = Quad(sl, "Icon", "ore_11", -0.001f); ic.localScale = Vector3.one * (SS * 0.62f / (16 * data.px)) / sl.localScale.x; Order(ic, 30);
                var cnt = text(st, "Count" + i, Vector3.zero, 0.32f);
                cnt.transform.SetParent(st, false); cnt.transform.localPosition = new Vector3((i % 5 + 0.5f) * SS + SS * 0.18f, -(i / 5 + 0.5f) * SS - SS * 0.3f, -0.004f); cnt.transform.localRotation = Quaternion.identity;
                cnt.rectTransform.sizeDelta = new Vector2(SS, 0.04f); cnt.alignment = TMPro.TextAlignmentOptions.Right; cnt.fontStyle = TMPro.FontStyles.Bold;
                if (textMat != null) cnt.fontSharedMaterial = textMat;
                view.storageSlots[i] = sl; view.storageIcons[i] = ic.GetComponent<MeshFilter>(); view.storageCounts[i] = cnt;
            }
            view.storageTitle = text(st, "Title", Vector3.zero, 0.36f);
            view.storageTitle.transform.SetParent(st, false); view.storageTitle.transform.localPosition = new Vector3(2.5f * SS, 0.045f, -0.004f); view.storageTitle.transform.localRotation = Quaternion.identity;
            view.storageTitle.rectTransform.sizeDelta = new Vector2(0.6f, 0.05f); view.storageTitle.fontStyle = TMPro.FontStyles.Bold;
            if (textMat != null) view.storageTitle.fontSharedMaterial = textMat;
            var btn = Quad(st, "DepositAll", "plate_money", 0.002f); btn.localScale = Vector3.one * 1.1f; Order(btn, 10); btn.localPosition = new Vector3(2.5f * SS, -2 * SS - 0.06f, 0.002f);
            view.depositButton = btn;
            var bt = text(st, "DepositAllText", Vector3.zero, 0.3f);
            bt.transform.SetParent(st, false); bt.transform.localPosition = new Vector3(2.5f * SS, -2 * SS - 0.06f, -0.004f); bt.transform.localRotation = Quaternion.identity;
            bt.rectTransform.sizeDelta = new Vector2(0.3f, 0.04f); bt.text = "鉱石を全部預ける";
            if (textMat != null) bt.fontSharedMaterial = textMat;
            // ホットバー（板の下の 3 マス。位置は BackpackView.Layout がマス目の高さに合わせる）
            var hr = new GameObject("Hotbar").transform; hr.SetParent(root, false); view.hotRoot = hr; view.hotStep = 0.085f;
            view.hotSlots = new Transform[3]; view.hotIcons = new MeshFilter[3]; view.hotCounts = new TMPro.TextMeshPro[3];
            for (int i = 0; i < 3; i++)
            {
                float hx = (i - 1) * 0.085f;
                var hs = Quad(hr, "Hot" + i, "slot_hud", 0.002f); hs.localScale = Vector3.one * (0.08f / (28 * data.px)); hs.localPosition = new Vector3(hx, 0f, 0.002f); Order(hs, 10);
                var hi = Quad(hr, "HotIcon" + i, "ore_11", 0f); hi.localScale = Vector3.one * (0.056f / (16 * data.px)); hi.localPosition = new Vector3(hx, 0f, 0f); Order(hi, 30);
                var hc = text(hr, "HotCount" + i, Vector3.zero, 0.3f);
                hc.transform.SetParent(hr, false); hc.transform.localPosition = new Vector3(hx + 0.012f, -0.026f, -0.003f); hc.transform.localRotation = Quaternion.identity;
                hc.rectTransform.sizeDelta = new Vector2(0.06f, 0.03f); hc.alignment = TMPro.TextAlignmentOptions.Right; hc.fontStyle = TMPro.FontStyles.Bold;
                if (textMat != null) hc.fontSharedMaterial = textMat;
                view.hotSlots[i] = hs; view.hotIcons[i] = hi.GetComponent<MeshFilter>(); view.hotCounts[i] = hc;
            }
            var hsel = Quad(hr, "HotSel", "slot_hud_sel", -0.002f); hsel.localScale = Vector3.one * (0.088f / (28 * data.px)); Order(hsel, 40); view.hotSelFrame = hsel;
            // 自分の姿（板の左）：鏡に映る自分の層（MirrorReflection = 18）だけを写す小さなカメラ
            var rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(MAT + "/SelfView.renderTexture");
            if (rt == null) { rt = new RenderTexture(256, 384, 16); AssetDatabase.CreateAsset(rt, MAT + "/SelfView.renderTexture"); }
            var camGo = new GameObject("SelfCam"); camGo.transform.SetParent(holder.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.targetTexture = rt; cam.cullingMask = 1 << 18; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.16f, 0.11f, 0.08f, 1f);
            cam.fieldOfView = 40f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 6f; cam.enabled = false;
            view.selfCam = cam; view.selfCamTf = camGo.transform; view.helpTf = view.helpText.transform;
            var sv = GameObject.CreatePrimitive(PrimitiveType.Quad); sv.name = "SelfView"; Object.DestroyImmediate(sv.GetComponent<MeshCollider>());
            sv.transform.SetParent(root, false); sv.transform.localPosition = new Vector3(-(8 * CELL * 0.5f + 0.2f), 0f, 0.004f); sv.transform.localScale = new Vector3(0.26f, 0.39f, 1f);
            var svm = AssetDatabase.LoadAssetAtPath<Material>(MAT + "/SelfView.mat");
            if (svm == null) { svm = new Material(BWEditorUtil.Sh("Unlit/Texture")); AssetDatabase.CreateAsset(svm, MAT + "/SelfView.mat"); }
            svm.mainTexture = rt; EditorUtility.SetDirty(svm);
            sv.GetComponent<MeshRenderer>().sharedMaterial = svm; sv.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            view.selfView = sv.transform;
            // 文字はいちばん上（並べた絵は「同じ距離なら近い順」なので、見る向きで板がマスの上に描かれてしまう：順番を決める）
            foreach (var tm in root.GetComponentsInChildren<TMPro.TextMeshPro>(true)) Order(tm.transform, 60);
            st.gameObject.SetActive(false);
            // VR の右手の光線
            var laser = GameObject.CreatePrimitive(PrimitiveType.Cube);
            laser.name = "BagLaser"; Object.DestroyImmediate(laser.GetComponent<BoxCollider>());
            laser.transform.SetParent(holder.transform, false);
            var lm = new Material(BWEditorUtil.Sh("BlockWorld/HudSprite")); lm.mainTexture = Texture2D.whiteTexture; lm.color = new Color(0.5f, 0.9f, 1f, 0.7f);
            AssetDatabase.CreateAsset(lm, MAT + "/BagLaser.mat");
            laser.GetComponent<MeshRenderer>().sharedMaterial = lm; laser.SetActive(false);
            view.laser = laser.transform;
            // 音
            var sfx = new GameObject("Sound").AddComponent<AudioSource>(); sfx.transform.SetParent(root, false); sfx.playOnAwake = false; sfx.spatialBlend = 0f; sfx.volume = 0.7f;
            view.sfx = sfx; view.pickClip = clip("click"); view.placeClip = clip("dig_hit"); view.dropClip = clip("whoosh"); view.openClip = clip("chest_open");
            root.gameObject.SetActive(false);
            UdonSharpEditor.UdonSharpEditorUtility.CopyProxyToUdon(view); EditorUtility.SetDirty(view);
            return view;
        }

        static void Order(Transform t, int o) { var r = t.GetComponent<Renderer>(); if (r != null) r.sortingOrder = o; }

        static Transform Quad(Transform parent, string name, string sprite, float z)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            go.AddComponent<MeshFilter>().sharedMesh = SpriteMesh(sprite, false);
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = spriteMat; r.shadowCastingMode = ShadowCastingMode.Off;
            return go.transform;
        }

        static bool Has(string name) { return System.Array.IndexOf(data.spriteNames, name) >= 0; }

        static int[] Rect(string name)
        {
            int i = System.Array.IndexOf(data.spriteNames, name);
            return new[] { data.spriteRects[i * 4], data.spriteRects[i * 4 + 1], data.spriteRects[i * 4 + 2], data.spriteRects[i * 4 + 3] };
        }

        /// <summary>アトラスの切り抜きの板（大きさ = ピクセル × px メートル）。left なら左端が原点（ゲージ）。</summary>
        static Mesh[] Set(string prefix, int n)
        {
            var a = new Mesh[n];
            for (int i = 0; i < n; i++) if (Has(prefix + i)) a[i] = SpriteMesh(prefix + i, false);
            return a;
        }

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
            if (m == null) { m = new Material(BWEditorUtil.Sh(shader)); AssetDatabase.CreateAsset(m, path); }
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
