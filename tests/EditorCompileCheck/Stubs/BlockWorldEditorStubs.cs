// BlockWorld のエディタスクリプトが使う API のスタブ。
namespace UnityEditor
{
    public enum TextureImporterType { Default = 0 }
    public enum TextureImporterCompression { Uncompressed = 0, Compressed = 1 }

    public class TextureImporter : AssetImporter
    {
        public TextureImporterType textureType { get; set; }
        public UnityEngine.FilterMode filterMode { get; set; }
        public bool mipmapEnabled { get; set; }
        public TextureImporterCompression textureCompression { get; set; }
        public UnityEngine.TextureWrapMode wrapMode { get; set; }
        public bool alphaIsTransparency { get; set; }
        public bool sRGBTexture { get; set; }
    }
}
