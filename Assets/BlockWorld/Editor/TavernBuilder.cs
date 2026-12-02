using UnityEditor;
using UnityEngine;
using UdonSharp;
using UdonSharpEditor;

namespace BlockWorld.EditorTools
{
    /// <summary>
    /// 酒場と広場の遊べる物：ジョッキ 4 つ（飲む・乾杯）、ジュークボックス（曲を替える）、ダーツの的と矢 3 本、蹴れる樽。
    /// 見た目の的・ジュークボックスは拠点の小物（tools/lobby/gen_lobby.py の bar()）。ここは同じ場所に当たり判定と仕組みを足す。
    /// つかむ物は拠点の根（z を −1 倍）の外（ゲームの根）に、世界の位置で置く。
    /// </summary>
    public static class TavernBuilder
    {
        const float F0 = 4f;
        // 拠点のデータの座標（gen_lobby.py の bar() と同じ）
        static readonly Vector3[] MUGS = { new Vector3(64.4f, F0 + 19f / 16f, 55.45f), new Vector3(65.0f, F0 + 19f / 16f, 55.45f),
                                            new Vector3(67.0f, F0 + 19f / 16f, 55.45f), new Vector3(67.6f, F0 + 19f / 16f, 55.45f) };
        static readonly Vector3 JUKEBOX = new Vector3(58.6f, F0, 58.2f);
        static readonly Vector3 BOARD = new Vector3(76.5f - 4f / 16f, F0 + 1.7f, 48.0f);      // 的の面の真ん中（壁 x = 77 の手前）
        static readonly Vector3[] DARTS = { new Vector3(71.3f, F0 + 1.05f, 47.4f), new Vector3(71.6f, F0 + 1.05f, 47.6f), new Vector3(71.9f, F0 + 1.05f, 47.8f) };
        static readonly Vector3 BARREL = new Vector3(47.5f, F0, 33.5f);

        public static void Build(Transform lobbyRoot, Transform game, Hud hud, System.Func<string, AudioClip> clip,
                                 System.Func<Transform, string, Vector3, float, TMPro.TextMeshPro> text)
        {
            var root = new GameObject("Tavern").transform; root.SetParent(game, false);
            // ---- ジョッキ ----
            var mugs = new BarMug[MUGS.Length];
            const string FOAM = "Assets/BlockWorld/Materials/MugFoam.mat";   // 作り直しても同じ物を使う
            var foamMat = AssetDatabase.LoadAssetAtPath<Material>(FOAM);
            if (foamMat == null) { foamMat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(foamMat, FOAM); }
            foamMat.color = new Color(0.96f, 0.93f, 0.85f); EditorUtility.SetDirty(foamMat);
            for (int i = 0; i < MUGS.Length; i++)
            {
                var go = WorkshopBuilder.Prop(root, "toy_mug", "Mug_" + i);
                go.transform.position = lobbyRoot.TransformPoint(MUGS[i]);
                var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 0.16f, 0f); bc.size = new Vector3(0.28f, 0.32f, 0.28f);
                var rb = go.AddComponent<Rigidbody>(); rb.mass = 0.5f;
                var pu = go.AddComponent<VRC.SDK3.Components.VRCPickup>(); pu.pickupable = true; pu.AutoHold = VRC.SDKBase.VRC_Pickup.AutoHoldMode.Yes;
                pu.InteractionText = "ジョッキ"; pu.UseText = "飲む";
                go.AddComponent<VRC.SDK3.Components.VRCObjectSync>();
                var foam = GameObject.CreatePrimitive(PrimitiveType.Cube); foam.name = "Foam";
                Object.DestroyImmediate(foam.GetComponent<BoxCollider>());
                foam.transform.SetParent(go.transform, false); foam.transform.localPosition = new Vector3(0f, 0.335f, 0f); foam.transform.localScale = new Vector3(0.24f, 0.05f, 0.24f);
                foam.GetComponent<MeshRenderer>().sharedMaterial = foamMat;
                var m = UdonSharpUndo.AddComponent<BarMug>(go);
                m.foam = foam; m.hud = hud; m.sfx = Sfx(go.transform, 0.8f); m.gulpClip = clip("gulp"); m.clinkClip = clip("clink");
                mugs[i] = m;
            }
            foreach (var m in mugs) { m.others = mugs; UdonSharpEditorUtility.CopyProxyToUdon(m); EditorUtility.SetDirty(m); }
            // ---- ジュークボックス ----
            {
                var go = new GameObject("Jukebox"); go.transform.SetParent(root, false);
                go.transform.position = lobbyRoot.TransformPoint(JUKEBOX + new Vector3(0f, 1f, 0f));
                go.AddComponent<BoxCollider>().size = new Vector3(1.3f, 2.1f, 1.3f);
                var jb = UdonSharpUndo.AddComponent<Jukebox>(go);
                var music = Sfx(go.transform, 0.45f); music.loop = true; music.maxDistance = 28f; music.minDistance = 3f;
                jb.music = music; jb.hud = hud;
                jb.clips = new[] { clip("music_jig_loop"), clip("music_drink_loop"), clip("music_ballad_loop") };
                jb.titles = new[] { "坑夫の踊り", "乾杯の歌", "地底の夜" };
                UdonSharpEditorUtility.CopyProxyToUdon(jb); EditorUtility.SetDirty(jb);
                var ub = UdonSharpEditorUtility.GetBackingUdonBehaviour(jb); if (ub != null) ub.interactText = "曲を替える";
            }
            // ---- ダーツの的と矢 ----
            DartBoard board;
            Collider boardCol;
            {
                Vector3 n = lobbyRoot.TransformVector(new Vector3(-1f, 0f, 0f)).normalized;   // 的の面が向く方（拠点の根の z の −1 倍も入れる）
                var go = new GameObject("DartBoard"); go.transform.SetParent(root, false);
                go.transform.position = lobbyRoot.TransformPoint(BOARD) + n * 0.02f;
                go.transform.rotation = Quaternion.LookRotation(n, Vector3.up);
                var bc = go.AddComponent<BoxCollider>(); bc.size = new Vector3(1.0f, 1.0f, 0.08f);
                boardCol = bc;
                board = UdonSharpUndo.AddComponent<DartBoard>(go);
                board.radius = 0.5f; board.sfx = Sfx(go.transform, 0.9f); board.thunkClip = clip("dart_thunk");
                var label = text(root, "DartScore", lobbyRoot.TransformPoint(BOARD + new Vector3(-0.05f, 0.9f, 0f)), 1.2f);
                label.transform.rotation = Quaternion.LookRotation(-n, Vector3.up);
                label.rectTransform.sizeDelta = new Vector2(1.6f, 0.5f); label.text = "ダーツ";
                board.label = label;
                UdonSharpEditorUtility.CopyProxyToUdon(board); EditorUtility.SetDirty(board);
            }
            for (int i = 0; i < DARTS.Length; i++)
            {
                var go = WorkshopBuilder.Prop(root, "toy_dart", "Dart_" + i);
                go.transform.position = lobbyRoot.TransformPoint(DARTS[i]);
                go.transform.rotation = Quaternion.Euler(0f, 90f + i * 8f, 0f);
                var bc = go.AddComponent<BoxCollider>(); bc.size = new Vector3(0.1f, 0.1f, 0.65f);
                var rb = go.AddComponent<Rigidbody>(); rb.mass = 0.05f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                var pu = go.AddComponent<VRC.SDK3.Components.VRCPickup>(); pu.pickupable = true; pu.InteractionText = "ダーツの矢（投げる）";
                go.AddComponent<VRC.SDK3.Components.VRCObjectSync>();
                var d = UdonSharpUndo.AddComponent<Dart>(go);
                d.board = boardCol; d.boardScript = board;
                UdonSharpEditorUtility.CopyProxyToUdon(d); EditorUtility.SetDirty(d);
            }
            // ---- 蹴れる樽（広場）----
            {
                var go = WorkshopBuilder.Prop(root, "barrel", "KickBarrel");
                go.transform.position = lobbyRoot.TransformPoint(BARREL);
                var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 0.5f, 0f); bc.size = new Vector3(0.75f, 1.0f, 0.75f);
                var rb = go.AddComponent<Rigidbody>(); rb.mass = 8f;
                go.AddComponent<VRC.SDK3.Components.VRCObjectSync>();
                var kb = UdonSharpUndo.AddComponent<KickBarrel>(go);
                kb.sfx = Sfx(go.transform, 1f); kb.kickClip = clip("kick_barrel");
                UdonSharpEditorUtility.CopyProxyToUdon(kb); EditorUtility.SetDirty(kb);
                var ub = UdonSharpEditorUtility.GetBackingUdonBehaviour(kb); if (ub != null) ub.interactText = "蹴る";
            }
        }

        static AudioSource Sfx(Transform parent, float volume)
        {
            var go = new GameObject("Sound"); go.transform.SetParent(parent, false);
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false; a.spatialBlend = 1f; a.volume = volume;
            a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 1f; a.maxDistance = 15f;
            return a;
        }
    }
}
