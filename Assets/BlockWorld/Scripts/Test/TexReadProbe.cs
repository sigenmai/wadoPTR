using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 確かめ用：Udon でテクスチャの色（= 詰めたデータ）を読めるか。読めた画素の数と最初の値を Debug.Log に出す。
    /// 使い方：Read/Write を有効にした RGBA32（圧縮なし）のテクスチャを tex に入れて再生。
    /// </summary>
    public class TexReadProbe : UdonSharpBehaviour
    {
        public Texture2D tex;
        void Start()
        {
            if (tex == null) { Debug.Log("[TexReadProbe] tex is null"); return; }
            var sw = new System.Diagnostics.Stopwatch(); sw.Start();
            Color32[] px = tex.GetPixels32();
            long ms1 = sw.ElapsedMilliseconds;
            Color[] blk = tex.GetPixels(0, 0, 64, 64);
            long ms2 = sw.ElapsedMilliseconds - ms1;
            int sum = 0; for (int i = 0; i < px.Length; i++) sum += px[i].r;
            Debug.Log("[TexReadProbe] GetPixels32 " + px.Length + " px in " + ms1 + " ms, first=" + px[0].r + "," + px[0].g + "," + px[0].b + "," + px[0].a
                + " | GetPixels(64x64) " + blk.Length + " in " + ms2 + " ms | loop sum " + sum + " total " + sw.ElapsedMilliseconds + " ms");
        }
    }
}
