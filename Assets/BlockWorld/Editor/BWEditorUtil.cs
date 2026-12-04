using UnityEditor;
using UnityEngine;

namespace BlockWorld.EditorTools
{
    /// <summary>ビルダー共通：シェーダーが見つからない時の代わり・フォルダを AssetDatabase で作る。</summary>
    public static class BWEditorUtil
    {
        /// <summary>名前のシェーダー。無ければ（初回の読み込み前など）近い組み込みのものに置き換える（null を返さない）。</summary>
        public static Shader Sh(string name)
        {
            var s = Shader.Find(name);
            if (s != null) return s;
            Debug.LogWarning("[BlockWorld] シェーダーが見つかりません：" + name + "（代わりを使います。シェーダーの読み込み後にもう一度作ってください）");
            string[] alt = { "Unlit/Transparent", "Sprites/Default", "Standard" };
            foreach (var a in alt) { s = Shader.Find(a); if (s != null) return s; }
            return Shader.Find("Hidden/InternalErrorShader");
        }

        /// <summary>Assets/... のフォルダを（親から順に）作る。</summary>
        public static void Folder(string path)
        {
            path = path.TrimEnd('/');
            if (AssetDatabase.IsValidFolder(path)) return;
            int i = path.LastIndexOf('/');
            string parent = path.Substring(0, i), leaf = path.Substring(i + 1);
            Folder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        /// <summary>粒子の材質（組み込みが見つからなければ作る）。</summary>
        public static Material ParticleMat()
        {
            var m = AssetDatabase.GetBuiltinExtraResource<Material>("Default-ParticleSystem.mat");
            if (m != null) return m;
            const string p = "Assets/BlockWorld/Materials/Particle.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m != null) return m;
            Folder("Assets/BlockWorld/Materials");
            m = new Material(Sh("Particles/Standard Unlit"));
            AssetDatabase.CreateAsset(m, p);
            return m;
        }
    }
}
