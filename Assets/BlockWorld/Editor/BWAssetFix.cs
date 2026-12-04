using System.IO;
using UnityEditor;
using UnityEngine;

namespace BlockWorld.EditorTools
{
    /// <summary>
    /// 絵・音・フォント・シェーダーが、その種類として読み込まれているかを確かめて直す。
    /// .meta に読み込み方（TextureImporter など）が書かれていないと、Unity が「ただのファイル」として読み、
    /// 材質に絵が付かない（全部白い・灰色になる）。その .meta を、guid はそのままで書き直して読み込み直す。
    /// 中身は tools/package/make_unitypackage.py の IMPORTERS と同じ（どちらかを変えたら両方）。
    /// </summary>
    public static class BWAssetFix
    {
        const string TAIL = "  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n";

        static string Header(string ext)
        {
            switch (ext)
            {
                case ".png":
                    return "TextureImporter:\n  internalIDToNameTable: []\n  serializedVersion: 12\n  mipmaps:\n    enableMipMap: 0\n    sRGBTexture: 1\n"
                         + "  textureSettings:\n    serializedVersion: 2\n    filterMode: 0\n    aniso: 1\n    wrapU: 1\n    wrapV: 1\n    wrapW: 1\n"
                         + "  alphaUsage: 1\n  alphaIsTransparency: 1\n  textureType: 0\n  textureShape: 1\n" + TAIL;
                case ".wav":
                    return "AudioImporter:\n  serializedVersion: 6\n  defaultSettings:\n    loadType: 0\n    sampleRateSetting: 0\n    compressionFormat: 1\n    quality: 1\n  forceToMono: 0\n  loadInBackground: 0\n  preloadAudioData: 1\n" + TAIL;
                case ".ttf":
                    return "TrueTypeFontImporter:\n  serializedVersion: 4\n  fontSize: 16\n  forceTextureCase: -2\n  characterSpacing: 0\n  characterPadding: 1\n  includeFontData: 1\n  fontNames: []\n  fallbackFontReferences: []\n  customCharacters: \n  fontRenderingMode: 0\n  ascentCalculationMode: 1\n  useLegacyBoundsCalculation: 0\n  shouldRoundAdvanceValue: 1\n" + TAIL;
                case ".shader":
                    return "ShaderImporter:\n  defaultTextures: []\n  nonModifiableTextures: []\n" + TAIL;
            }
            return null;
        }

        static System.Type Expected(string ext)
        {
            switch (ext)
            {
                case ".png": return typeof(Texture2D);
                case ".wav": return typeof(AudioClip);
                case ".ttf": return typeof(Font);
                case ".shader": return typeof(Shader);
            }
            return null;
        }

        /// <summary>直した数を返す（0 なら全部正しい）。</summary>
        public static int Fix()
        {
            string data = Application.dataPath.Replace('\\', '/');
            string dir = Path.Combine(Application.dataPath, "BlockWorld");
            if (!Directory.Exists(dir)) return 0;
            int n = 0;
            foreach (string f0 in Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories))
            {
                string f = f0.Replace('\\', '/');
                string ext = Path.GetExtension(f).ToLowerInvariant();
                var want = Expected(ext);
                if (want == null) continue;
                string ap = "Assets" + f.Substring(data.Length);
                var got = AssetDatabase.GetMainAssetTypeAtPath(ap);
                if (got != null && want.IsAssignableFrom(got)) continue;
                string meta = f + ".meta", guid = "";
                if (File.Exists(meta))
                    foreach (string line in File.ReadAllLines(meta))
                        if (line.StartsWith("guid:")) { guid = line.Substring(5).Trim(); break; }
                if (guid.Length == 32) File.WriteAllText(meta, "fileFormatVersion: 2\nguid: " + guid + "\n" + Header(ext));
                else if (File.Exists(meta)) File.Delete(meta);   // guid も無い：Unity に作り直させる
                AssetDatabase.ImportAsset(ap, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                n++;
            }
            if (n > 0)
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                Debug.Log("[BlockWorld] 読み込み方の無かったファイルを " + n + " 個直しました（絵・音・フォント・シェーダー）");
            }
            return n;
        }

        [MenuItem("BlockWorld/手で進める/絵が白いときに直す", false, 30)]
        public static void FixMenu()
        {
            int n = Fix();
            EditorUtility.DisplayDialog("BlockWorld", n > 0 ? n + " 個のファイルを読み込み直しました。\n右下の読み込みが止まってから「2 シーンを作る」をもう一度押してください。"
                                                           : "絵・音・フォント・シェーダーは全部正しく読み込まれています。", "OK");
        }
    }
}
