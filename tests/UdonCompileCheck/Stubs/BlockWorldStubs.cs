// BlockWorld（鉱山の試作）が使う API のスタブ。既存のスタブ（partial）に足す。
namespace UnityEngine
{
    public partial struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float magnitude => 0f;
    }

    public static partial class Random
    {
        public static float value => 0f;
        public static float Range(float min, float max) => min;
        public static int Range(int min, int max) => min;
        public static Vector3 insideUnitSphere => Vector3.zero;
    }

    public partial class Mesh : Object
    {
        public Vector3[] vertices { get; set; }
        public Vector2[] uv { get; set; }
        public Color[] colors { get; set; }
        public int[] triangles { get; set; }
        public void Clear() { }
        public void RecalculateNormals() { }
        public void RecalculateBounds() { }
    }

    public partial class MeshFilter : Component
    {
        public Mesh mesh { get; set; }
        public Mesh sharedMesh { get; set; }
    }

    public partial class MeshCollider : Collider
    {
        public Mesh sharedMesh { get; set; }
    }

    public static partial class Time
    {
        public static float realtimeSinceStartup => 0f;
    }
}

namespace UdonSharp
{
    public abstract partial class UdonSharpBehaviour
    {
        public virtual void PostLateUpdate() { }
    }
}

namespace VRC.SDKBase
{
    public partial class VRCPlayerApi
    {
        public void SetWalkSpeed(float speed) { }
        public void SetRunSpeed(float speed) { }
        public void SetJumpImpulse(float impulse) { }
        public void Immobilize(bool immobile) { }
        public VRC_Pickup GetPickupInHand(VRC_Pickup.PickupHand hand) => null;
    }
}

namespace UnityEngine
{
    public struct Color32 { public byte r, g, b, a; public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    public partial class Texture2D : Texture
    {
        public Color32[] GetPixels32() => new Color32[0];
        public Color[] GetPixels(int x, int y, int w, int h) => new Color[0];
    }
}

namespace UnityEngine
{
    public partial class Transform
    {
        public int childCount => 0;
        public Transform GetChild(int i) => null;
    }
}
