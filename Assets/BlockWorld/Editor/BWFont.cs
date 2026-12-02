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

        /// <summary>TextMeshPro の必須ファイル（TMP Essentials：シェーダーと設定）があるか。無ければ窓を出さずに入れる。</summary>
        public static bool EnsureTmp()
        {
            if (Shader.Find("TextMeshPro/Distance Field") != null && Resources.Load<TMPro.TMP_Settings>("TMP Settings") != null) return true;
            Debug.Log("[BlockWorld] TextMeshPro の必須ファイル（TMP Essentials）が入っていないので入れます");
            TMPro.TMP_PackageResourceImporter.ImportResources(true, false, false);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            return Shader.Find("TextMeshPro/Distance Field") != null;
        }

        public static TMPro.TMP_FontAsset Font()
        {
            if (font != null) return font;
            if (!EnsureTmp())
                throw new System.Exception("TextMeshPro の必須ファイル（TMP Essentials）を入れました。右下の読み込みが止まってから、もう一度「2 シーンを作る」を押してください"
                                           + "（直らなければ Window > TextMeshPro > Import TMP Essential Resources）");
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
