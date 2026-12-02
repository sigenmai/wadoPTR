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
        const string ASKED = "BlockWorld.OneClick.Asked.";   // EditorPrefs：版の印が無いとき、このプロジェクトで自動で作ったか
        const string TRIED = "BlockWorld.OneClick.Version."; // EditorPrefs：このプロジェクトで最後に自動で作り始めた版

        /// <summary>入れた BlockWorld の版の印（Assets/BlockWorld/version.txt。無ければ ""）。</summary>
        static string Version()
        {
            string f = Path.Combine(Application.dataPath, "BlockWorld/version.txt");
            try { return File.Exists(f) ? File.ReadAllText(f).Trim() : ""; } catch (System.Exception) { return ""; }
        }
        const string SCENE = "Assets/Scenes/BlockWorld_Game.unity";
        static int waitFrames, notReadyTries, compileRounds;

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
            if (AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/BlockWorld/Textures/atlas.png") == null && File.Exists(Path.Combine(ProjectRoot(), "Assets/BlockWorld/Textures/atlas.png")))
                BWAssetFix.Fix();   // 絵が「ただのファイル」として読まれている（.meta に読み込み方が無い）：直してから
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
            // Assets に入れたら、聞かずに自動で作る：version.txt（zip に入っている版の印）が、前に自動で作った版と違えば作り直す。
            // 同じ版では 1 回だけ（止まっても読み込みのたびにやり直さない。やり直しはメニューから）
            string ver = Version();
            string key = TRIED + Application.dataPath;
            if (ver.Length == 0) { if (EditorPrefs.GetBool(ASKED + Application.dataPath, false) || File.Exists(SCENE)) return; EditorPrefs.SetBool(ASKED + Application.dataPath, true); }
            else { if (EditorPrefs.GetString(key, "") == ver) return; EditorPrefs.SetString(key, ver); }
            compileRounds = 0;
            Log("BlockWorld（版 " + (ver.Length > 0 ? ver : "?") + "）を見つけたので、自動でシーンを作ります");
            SessionState.SetInt(STEP, 1);
            Schedule();
        }

        [MenuItem("BlockWorld/★ ワンボタンで全部作る", false, 0)]
        public static void Run()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            compileRounds = 0;
            Log("メニューから作り始めました");
            SessionState.SetInt(STEP, 1);
            Schedule();
        }

        // ---- 記録（プロジェクトのフォルダの BlockWorld_build_log.txt。止まったらこれを送ってもらう）----
        static string LogPath() { return Path.Combine(ProjectRoot(), "BlockWorld_build_log.txt"); }

        public static void Log(string line)
        {
            try { File.AppendAllText(LogPath(), System.DateTime.Now.ToString("HH:mm:ss") + "  " + line + "\n"); } catch (System.Exception) { }
            Debug.Log("[BlockWorld] " + line);
        }

        static bool listening;
        static void Listen(bool on)
        {
            if (on == listening) return;
            listening = on;
            if (on) Application.logMessageReceived += OnLog; else Application.logMessageReceived -= OnLog;
        }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (msg.StartsWith("[BlockWorld]")) return;
            try { File.AppendAllText(LogPath(), "    [" + type + "] " + msg + "\n" + (type == LogType.Exception ? stack + "\n" : "")); } catch (System.Exception) { }
        }

        static void Fail(string why)
        {
            SessionState.SetInt(STEP, 0);
            EditorUtility.ClearProgressBar();
            Log("止まりました：" + why);
            Listen(false);
            EditorUtility.DisplayDialog("BlockWorld", why + "\n\n何が起きたかを次のファイルに書きました。このファイルを Claude に送ってください：\n" + LogPath(), "OK");
        }

        static void Schedule()
        {
            Listen(true);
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
                Log("ファイルがそろわない：" + MissingOnDisk().Replace("\n", " "));
                ReportMissing();
                return;
            }
            notReadyTries = 0;
            EditorApplication.update -= Tick;
            try { Step(); }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                try { File.AppendAllText(LogPath(), e.ToString() + "\n"); } catch (System.Exception) { }
                Fail("途中で止まりました：" + e.Message);
            }
        }

        static void Step()
        {
            int step = SessionState.GetInt(STEP, 0);
            if (step == 1)
            {
                Log("1/4 TextMeshPro の準備");
                EditorUtility.DisplayProgressBar("BlockWorld", "1/4 TextMeshPro の準備", 0.05f);
                SessionState.SetInt(STEP, 2);
                if (!BWFont.EnsureTmp())   // 必須ファイル（シェーダーと設定）だけ、窓を出さずに入れる
                {
                    if (++compileRounds > 6) { Fail("TextMeshPro の必須ファイルが入りません（Window > TextMeshPro > Import TMP Essential Resources を押してください）"); return; }
                    EditorUtility.ClearProgressBar();
                    Schedule();
                    return;
                }
                step = 2;
            }
            if (step == 2)
            {
                Log("2/4 UdonSharp のプログラムを作ってコンパイル");
                EditorUtility.DisplayProgressBar("BlockWorld", "2/4 UdonSharp のコンパイル", 0.2f);
                PerfTestBuilder.Quiet = true;
                bool ready = PerfTestBuilder.EnsurePrograms();
                PerfTestBuilder.Quiet = false;
                EditorUtility.ClearProgressBar();
                if (!ready)
                {
                    if (PerfTestBuilder.LastError.Length > 0) { string err = PerfTestBuilder.LastError; PerfTestBuilder.LastError = ""; Fail(err); return; }
                    if (++compileRounds > 6) { Fail("UdonSharp のコンパイルが終わりません"); return; }
                    Schedule();   // プログラムアセットを作ってコンパイル中：落ち着いたらもう一度
                    return;
                }
                SessionState.SetInt(STEP, 3);
                step = 3;
            }
            if (step == 3)
            {
                Log("3/4 シーンを作る（拠点・鉱山・敵・道具・酒場）");
                EditorUtility.DisplayProgressBar("BlockWorld", "3/4 拠点・鉱山・敵・道具を作っています（1〜3 分）", 0.4f);
                PerfTestBuilder.Quiet = true;
                try { GameSceneBuilder.Build(); }
                finally { PerfTestBuilder.Quiet = false; EditorUtility.ClearProgressBar(); }
                if (!File.Exists(SCENE)) { Fail("シーンを作れませんでした"); return; }
                Log("シーンを保存しました：" + SCENE);
                AddToBuildSettings();
                SessionState.SetInt(STEP, 4);
                step = 4;
            }
            if (step == 4)
            {
                SessionState.SetInt(STEP, 0);
                Log("4/4 光を焼く（数分）");
                Lightmapping.bakeCompleted -= Baked;
                Lightmapping.bakeCompleted += Baked;
                if (!Lightmapping.BakeAsync()) Baked();
                else Debug.Log("[BlockWorld] 4/4 光を焼いています（右下の進み具合。数分）");
            }
        }

        // ---- 1 つずつ進めるメニュー（ワンボタンが止まるときに）----
        [MenuItem("BlockWorld/手で進める/1 UdonSharp を準備してコンパイル", false, 20)]
        public static void ManualPrograms()
        {
            Listen(true);
            Log("手で 1：UdonSharp");
            int fixedFiles = BWAssetFix.Fix();
            if (fixedFiles > 0) Log("読み込み方の無かったファイルを " + fixedFiles + " 個直しました（絵が白い原因）");
            if (!BWFont.EnsureTmp()) Log("TextMeshPro の必須ファイルを入れています（読み込みが止まってから次へ）");
            PerfTestBuilder.LastError = "";
            bool ok = PerfTestBuilder.EnsurePrograms();
            Log(ok ? "UdonSharp の準備ができました（次は 2）" : "UdonSharp：コンパイル中かエラー。右下の読み込みが止まってからもう一度 1（赤い行があれば記録に書きました）");
            EditorUtility.DisplayDialog("BlockWorld", ok ? "UdonSharp の準備ができました。次は「2 シーンを作る」。" : "コンパイル中か、エラーがあります。右下の読み込みが止まってからもう一度「1」。\n記録：" + LogPath(), "OK");
        }

        [MenuItem("BlockWorld/手で進める/2 シーンを作る", false, 21)]
        public static void ManualScene()
        {
            Listen(true);
            Log("手で 2：シーンを作る");
            int fixedFiles = BWAssetFix.Fix();
            if (fixedFiles > 0) Log("読み込み方の無かったファイルを " + fixedFiles + " 個直しました（絵が白い原因）");
            if (!BWFont.EnsureTmp())
            {
                Log("TextMeshPro の必須ファイルを入れました。読み込みが止まってからもう一度 2");
                EditorUtility.DisplayDialog("BlockWorld", "TextMeshPro の必須ファイル（TMP Essentials）を入れました。\n右下の読み込みが止まってから、もう一度「2 シーンを作る」を押してください。", "OK");
                return;
            }
            try { GameSceneBuilder.Build(); AddToBuildSettings(); Log(File.Exists(SCENE) ? "シーンができました（次は 3）" : "シーンができませんでした"); }
            catch (System.Exception e) { Debug.LogException(e); try { File.AppendAllText(LogPath(), e.ToString() + "\n"); } catch (System.Exception) { } Fail("シーンを作る途中で止まりました：" + e.Message); return; }
            EditorUtility.DisplayDialog("BlockWorld", File.Exists(SCENE) ? "シーンができました。次は「3 光を焼く」。" : "シーンができませんでした。記録：" + LogPath(), "OK");
        }

        [MenuItem("BlockWorld/手で進める/3 光を焼く", false, 22)]
        public static void ManualBake()
        {
            Log("手で 3：光を焼く");
            Lightmapping.bakeCompleted -= Baked; Lightmapping.bakeCompleted += Baked;
            if (!Lightmapping.BakeAsync()) Baked();
        }

        [MenuItem("BlockWorld/手で進める/記録のファイルを開く", false, 40)]
        public static void OpenLog() { if (File.Exists(LogPath())) EditorUtility.RevealInFinder(LogPath()); else EditorUtility.DisplayDialog("BlockWorld", "まだ記録がありません。", "OK"); }

        static void Baked()
        {
            Lightmapping.bakeCompleted -= Baked;
            EditorSceneManager.SaveOpenScenes();
            Log("できました");
            Listen(false);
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
