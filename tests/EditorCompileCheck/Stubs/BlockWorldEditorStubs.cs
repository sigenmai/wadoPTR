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

namespace UnityEngine.Rendering
{
    public enum IndexFormat { UInt16 = 0, UInt32 = 1 }
}

namespace UnityEngine
{
    public enum LightmapBakeType { Realtime = 4, Baked = 2, Mixed = 1 }
    public enum LightmapsMode { NonDirectional = 0, CombinedDirectional = 1 }
    [System.Flags] public enum MaterialGlobalIlluminationFlags { None = 0, RealtimeEmissive = 1, BakedEmissive = 2, EmissiveIsBlack = 4 }

    public sealed partial class Light
    {
        public LightmapBakeType lightmapBakeType { get; set; }
        public float spotAngle { get; set; }
    }

    public partial class Material
    {
        public MaterialGlobalIlluminationFlags globalIlluminationFlags { get; set; }
        public int renderQueue { get; set; }
    }

    public partial class Mesh
    {
        public Rendering.IndexFormat indexFormat { get; set; }
        public void SetVertices(System.Collections.Generic.List<Vector3> v) { }
        public void SetNormals(System.Collections.Generic.List<Vector3> v) { }
        public void SetUVs(int channel, System.Collections.Generic.List<Vector2> v) { }
        public void SetColors(System.Collections.Generic.List<Color> v) { }
        public void SetTriangles(System.Collections.Generic.List<int> t, int submesh) { }
    }

    public sealed class LightingSettings : Object
    {
        public bool bakedGI { get; set; }
        public bool realtimeGI { get; set; }
        public float lightmapResolution { get; set; }
        public int lightmapMaxSize { get; set; }
        public int lightmapPadding { get; set; }
        public LightmapsMode directionalityMode { get; set; }
    }

    public static class JsonUtility
    {
        public static T FromJson<T>(string json) => default(T);
    }
}

namespace UnityEditor
{
    [System.Flags]
    public enum StaticEditorFlags { ContributeGI = 1, OccluderStatic = 2, BatchingStatic = 4, NavigationStatic = 8, OccludeeStatic = 16 }

    public static class GameObjectUtility
    {
        public static void SetStaticEditorFlags(UnityEngine.GameObject go, StaticEditorFlags flags) { }
    }

    public static class Unwrapping
    {
        public static bool GenerateSecondaryUVSet(UnityEngine.Mesh src) => true;
    }

    public static class Lightmapping
    {
        public static UnityEngine.LightingSettings lightingSettings { get; set; }
        public static event System.Action bakeCompleted;
        public static bool BakeAsync() { bakeCompleted?.Invoke(); return true; }
    }

    public class EditorBuildSettingsScene
    {
        public string path;
        public EditorBuildSettingsScene(string path, bool enabled) { this.path = path; }
    }

    public static class EditorBuildSettings
    {
        public static EditorBuildSettingsScene[] scenes { get; set; }
    }
}

namespace TMPro
{
    public partial class TMP_Settings : UnityEngine.ScriptableObject { }
    public static partial class TMP_PackageResourceImporter
    {
        public static void ImportResources(bool importEssentials, bool importExamples, bool interactive) { }
    }
}

namespace UnityEngine
{
    public static partial class Resources
    {
        public static T Load<T>(string path) where T : Object => null;
    }
    public static partial class Debug
    {
        public static void LogException(System.Exception exception) { }
    }
}
