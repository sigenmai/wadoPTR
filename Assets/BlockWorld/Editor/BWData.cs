using System.IO;
using UnityEditor;
using UnityEngine;

namespace BlockWorld.EditorTools
{
    /// <summary>
    /// データ（json）を読む。決まった場所に無ければ、Unity が読み込んだ物（TextAsset）、それも無ければ同じ名前のファイルを Assets の中から探す
    /// （BlockWorld のフォルダを動かした・読み込みの途中・作業フォルダがちがう、のどれでも読めるように）。
    /// </summary>
    public static class BWData
    {
        public static string ReadText(string assetPath)
        {
            string full = Path.Combine(Path.GetDirectoryName(Application.dataPath), assetPath);
            if (File.Exists(full)) return File.ReadAllText(full);
            if (File.Exists(assetPath)) return File.ReadAllText(assetPath);
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath);
            if (ta != null) return ta.text;
            string name = Path.GetFileNameWithoutExtension(assetPath), file = Path.GetFileName(assetPath);
            foreach (string guid in AssetDatabase.FindAssets(name))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileName(p) != file) continue;
                Debug.LogWarning("[BlockWorld] " + assetPath + " が無いので " + p + " を使います");
                string f2 = Path.Combine(Path.GetDirectoryName(Application.dataPath), p);
                if (File.Exists(f2)) return File.ReadAllText(f2);
                var t2 = AssetDatabase.LoadAssetAtPath<TextAsset>(p);
                if (t2 != null) return t2.text;
            }
            Debug.LogError("[BlockWorld] 見つかりません：" + assetPath + "（探した所：" + full + "）。Assets/BlockWorld が入っているか確かめてください");
            return null;
        }

        public static bool Exists(string assetPath) { return ReadText(assetPath) != null; }
    }
}
