using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BlockWorld.EditorTools
{
    /// <summary>
    /// ワンボタンで全部作る：
    ///   1. TextMeshPro の必須ファイル（無ければ入れる）
    ///   2. UdonSharp のプログラムアセットを作ってコンパイル（コンパイルで Unity が読み直しても、自動で続きから）
    ///   3. ゲームのシーン（拠点 ＋ 鉱山 ＋ 敵 ＋ 道具 ＋ 工房 ＋ 掲示板）を作って保存
    ///   4. 光を焼く（数分。終わると知らせる）
    /// パッケージを入れた直後は、自動で「作りますか？」と聞く。メニュー「BlockWorld/★ ワンボタンで全部作る」でいつでもやり直せる。
    /// </summary>
    [InitializeOnLoad]
    public static class OneClickBuild
    {
        const string STEP = "BlockWorld.OneClick.Step";     // SessionState：Unity の読み直しをまたいで続きを覚える
        const string ASKED = "BlockWorld.OneClick.Asked.";   // EditorPrefs：このプロジェクトで最初の確認をしたか
        const string SCENE = "Assets/Scenes/BlockWorld_Game.unity";
        static int waitFrames, notReadyTries;

        static double waitStart;

        // 作るのに要るファイル（どれかが無いと作れない）
        static readonly string[] NEED = {
            "Assets/BlockWorld/Lobby/lobby_unity.json", "Assets/BlockWorld/Textures/atlas.png",
            "Assets/BlockWorld/Models/Props/props.json", "Assets/BlockWorld/Models/Enemies/enemies.json",
            "Assets/BlockWorld/Scripts/Logic/RunRules.cs" };

        static string ProjectRoot() { return Path.GetDirectoryName(Application.dataPath); }

        /// <summary>ディスクに無いファイル（改行区切り。全部あれば ""）。</summary>
        static string MissingOnDisk()
        {
            string m = "";
            foreach (string p in NEED) if (!File.Exists(Path.Combine(ProjectRoot(), p))) m += "・" + p + "\n";
            return m;
        }

        /// <summary>ディスクにあり、Unity も読み込み終わったか。</summary>
        static bool FilesReady()
        {
            if (MissingOnDisk().Length > 0) return false;
            return AssetDatabase.IsValidFolder("Assets/BlockWorld/Scripts")
                && AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/BlockWorld/Lobby/lobby_unity.json") != null
                && AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/BlockWorld/Textures/atlas.png") != null
                && AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/BlockWorld/Models/Props/props.json") != null;
        }

        /// <summary>プロジェクトのフォルダの中で、別の場所に展開された BlockWorld（lobby_unity.json のある所）を探す。</summary>
        static string FindMisplaced()
        {
            string root = ProjectRoot(), found = "";
            try
            {
                foreach (string f in Directory.GetFiles(root, "lobby_unity.json", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(root.Length + 1).Replace('\\', '/');
                    if (rel.StartsWith("Library/") || rel.StartsWith("Temp/") || rel == NEED[0]) continue;
                    found = Path.GetDirectoryName(Path.GetDirectoryName(f));   // …/BlockWorld
                    break;
                }
            }
            catch (System.Exception) { }
            return found;
        }

        static void CopyDir(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
        }

        /// <summary>そろっていないときの案内。別の場所に展開されていたら、正しい場所へ写すか聞く。</summary>
        static void ReportMissing()
        {
            string miss = MissingOnDisk();
            if (miss.Length == 0)
            {
                EditorUtility.DisplayDialog("BlockWorld", "ファイルはありますが、Unity の読み込みが終わりません。\n右下の読み込みが止まってから、もう一度メニュー「BlockWorld/★ ワンボタンで全部作る」。", "OK");
                return;
            }
            string other = FindMisplaced();
            if (other.Length > 0 && EditorUtility.DisplayDialog("BlockWorld",
                "BlockWorld が別の場所に展開されています：\n" + other + "\n\n正しい場所（" + Application.dataPath + "/BlockWorld）へ写して、続けますか？", "写して続ける", "やめる"))
            {
                CopyDir(other, Path.Combine(Application.dataPath, "BlockWorld"));
                AssetDatabase.Refresh();
                SessionState.SetInt(STEP, 1);
                Schedule();
                return;
            }
            EditorUtility.DisplayDialog("BlockWorld", "BlockWorld のファイルが足りません：\n" + miss
                + "\nBlockWorld_Assets.zip の中の「Assets」フォルダを、このプロジェクトのフォルダへ展開（上書き）してください：\n" + ProjectRoot()
                + "\n（Assets/BlockWorld になるように。Assets/Assets にならないように）", "OK");
        }

        static OneClickBuild()
        {
            EditorApplication.delayCall += OnLoad;
        }

        static void OnLoad()
        {
            // 読み込みの途中なら、終わるまで待ってから聞く
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || !FilesReady())
            {
                if (++notReadyTries < 600) { EditorApplication.delayCall += OnLoad; return; }
                notReadyTries = 0;
            }
            if (SessionState.GetInt(STEP, 0) > 0) { Schedule(); return; }   // 途中だった：続きから
            string key = ASKED + Application.dataPath;
            if (EditorPrefs.GetBool(key, false) || File.Exists(SCENE)) return;
            EditorPrefs.SetBool(key, true);
            if (EditorUtility.DisplayDialog("BlockWorld（鉱山ワールド）",
                "鉱山ワールドのシーンを今すぐ全部作りますか？\n\n"
                + "・UdonSharp のコンパイル、拠点・鉱山・敵・道具の配置、光の焼き込みまで自動でします（5〜15 分）\n"
                + "・終わったら VRChat SDK の Build & Test で入れます\n\n"
                + "あとでやるときは、上のメニュー「BlockWorld/★ ワンボタンで全部作る」。", "作る", "あとで"))
                Run();
        }

        [MenuItem("BlockWorld/★ ワンボタンで全部作る", false, 0)]
        public static void Run()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SessionState.SetInt(STEP, 1);
            Schedule();
        }

        static void Schedule()
        {
            waitFrames = 30;
            notReadyTries = 0;
            waitStart = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            // コンパイル・読み込みが落ち着くまで待つ
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { waitFrames = 30; return; }
            if (--waitFrames > 0) return;
            if (!FilesReady())
            {
                // ディスクにあるなら Unity の読み込みを待つ（最大 10 分）。ディスクに無いなら 20 秒待って案内
                double waited = EditorApplication.timeSinceStartup - waitStart;
                bool onDisk = MissingOnDisk().Length == 0;
                if (++notReadyTries % 10 == 1) AssetDatabase.Refresh();
                if (waited < (onDisk ? 600.0 : 20.0)) { waitFrames = 30; return; }
                EditorApplication.update -= Tick;
                SessionState.SetInt(STEP, 0);
                ReportMissing();
                return;
            }
            notReadyTries = 0;
            EditorApplication.update -= Tick;
            try { Step(); }
            catch (System.Exception e)
            {
                SessionState.SetInt(STEP, 0);
                EditorUtility.ClearProgressBar();
                Debug.LogException(e);
                EditorUtility.DisplayDialog("BlockWorld", "途中で止まりました：\n" + e.Message + "\n\nConsole の赤い行を Claude に送ってください。", "OK");
            }
        }

        static void Step()
        {
            int step = SessionState.GetInt(STEP, 0);
            if (step == 1)
            {
                EditorUtility.DisplayProgressBar("BlockWorld", "1/4 TextMeshPro の準備", 0.05f);
                SessionState.SetInt(STEP, 2);
                if (Resources.Load<TMPro.TMP_Settings>("TMP Settings") == null)
                {
                    TMPro.TMP_PackageResourceImporter.ImportResources(true, false, false);   // 必須ファイルだけ、窓を出さずに
                    EditorUtility.ClearProgressBar();
                    Schedule();
                    return;
                }
                step = 2;
            }
            if (step == 2)
            {
                EditorUtility.DisplayProgressBar("BlockWorld", "2/4 UdonSharp のコンパイル", 0.2f);
                PerfTestBuilder.Quiet = true;
                bool ready = PerfTestBuilder.EnsurePrograms();
                PerfTestBuilder.Quiet = false;
                EditorUtility.ClearProgressBar();
                if (!ready)
                {
                    if (PerfTestBuilder.LastError.Length > 0) { SessionState.SetInt(STEP, 0); EditorUtility.DisplayDialog("BlockWorld", PerfTestBuilder.LastError, "OK"); return; }
                    Schedule();   // プログラムアセットを作ってコンパイル中：落ち着いたらもう一度
                    return;
                }
                SessionState.SetInt(STEP, 3);
                step = 3;
            }
            if (step == 3)
            {
                EditorUtility.DisplayProgressBar("BlockWorld", "3/4 拠点・鉱山・敵・道具を作っています（1〜3 分）", 0.4f);
                PerfTestBuilder.Quiet = true;
                try { GameSceneBuilder.Build(); }
                finally { PerfTestBuilder.Quiet = false; EditorUtility.ClearProgressBar(); }
                if (!File.Exists(SCENE)) { SessionState.SetInt(STEP, 0); EditorUtility.DisplayDialog("BlockWorld", "シーンを作れませんでした。Console の赤い行を Claude に送ってください。", "OK"); return; }
                AddToBuildSettings();
                SessionState.SetInt(STEP, 4);
                step = 4;
            }
            if (step == 4)
            {
                SessionState.SetInt(STEP, 0);
                Lightmapping.bakeCompleted -= Baked;
                Lightmapping.bakeCompleted += Baked;
                if (!Lightmapping.BakeAsync()) Baked();
                else Debug.Log("[BlockWorld] 4/4 光を焼いています（右下の進み具合。数分）");
            }
        }

        static void Baked()
        {
            Lightmapping.bakeCompleted -= Baked;
            EditorSceneManager.SaveOpenScenes();
            EditorUtility.DisplayDialog("BlockWorld（鉱山ワールド）",
                "できました！\n\n"
                + "VRChat SDK のウィンドウ（VRChat SDK > Show Control Panel）の Builder で「Build & Test」を押すと入れます。\n"
                + "遊び方：Assets/BlockWorld/はじめに.txt", "OK");
        }

        static void AddToBuildSettings()
        {
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var s in list) if (s.path == SCENE) return;
            list.Insert(0, new EditorBuildSettingsScene(SCENE, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
