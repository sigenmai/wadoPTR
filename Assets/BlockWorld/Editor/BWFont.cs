using UnityEditor;
using UnityEngine;

namespace BlockWorld.EditorTools
{
    /// <summary>
    /// 日本語の TMP フォント（BlockWorld だけで完結）。Assets/BlockWorld/Generated/Fonts にあればそれ、
    /// 無ければ Fonts/ipag.ttf（IPA ゴシック、IPA フォントライセンス v1.0、同じフォルダに全文）から動的フォントアセットを作る。
    /// </summary>
    public static class BWFont
    {
        const string TTF = "Assets/BlockWorld/Fonts/ipag.ttf";
        const string DIR = "Assets/BlockWorld/Generated/Fonts";
        const string ASSET = DIR + "/JPGothic SDF.asset";   // IPA-1 3.1(4) に配慮し、生成物に「IPA」の名前を付けない
        static TMPro.TMP_FontAsset font;

        public static TMPro.TMP_FontAsset Font()
        {
            if (font != null) return font;
            font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(ASSET);
            if (font != null) return font;
            var ttf = AssetDatabase.LoadAssetAtPath<UnityEngine.Font>(TTF);
            if (ttf == null) { Debug.LogWarning("[BlockWorld] 日本語フォントがありません：" + TTF); return null; }
            var fa = TMPro.TMP_FontAsset.CreateFontAsset(ttf);
            if (fa == null) return null;
            System.IO.Directory.CreateDirectory(DIR);
            fa.name = "JPGothic SDF";
            AssetDatabase.CreateAsset(fa, ASSET);
            if (fa.atlasTextures != null)
                foreach (var t in fa.atlasTextures) if (t != null) { t.name = "JPGothic Atlas"; AssetDatabase.AddObjectToAsset(t, fa); }
            if (fa.material != null) { fa.material.name = "JPGothic Material"; AssetDatabase.AddObjectToAsset(fa.material, fa); }
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
            font = fa;
            return font;
        }
    }
}
