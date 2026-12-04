using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using BlockWorld;

public class AbyssLodTests
{
    [Test]
    public void SlabHasReasonableFaceCount()
    {
        var pos = new List<Vector3>(); var col = new List<Color>(); var idx = new List<int>();
        int top = AbyssGen.WORLD_H / AbyssLodCore.CELL;
        AbyssLodCore.BuildSlab(1, top - 16, top, pos, col, idx);
        int quads = pos.Count / 4;
        TestContext.WriteLine("top slab quads " + quads);
        Assert.Greater(quads, 3000);
        Assert.Less(quads, 120000);
    }

    /// <summary>ABYSS_LOD_DUMP=フォルダ で、上から gy 範囲の遠景を mesh.bin / mesh.json（tools/abyss/render.html 用）に書く。</summary>
    [Test]
    public void DumpLod()
    {
        string dir = Environment.GetEnvironmentVariable("ABYSS_LOD_DUMP");
        if (string.IsNullOrEmpty(dir)) Assert.Ignore("ABYSS_LOD_DUMP not set");
        int slabs = int.Parse(Environment.GetEnvironmentVariable("ABYSS_LOD_SLABS") ?? "8");
        var pos = new List<Vector3>(); var col = new List<Color>(); var idx = new List<int>();
        int top = AbyssGen.WORLD_H / AbyssLodCore.CELL;
        for (int k = 0; k < slabs; k++) AbyssLodCore.BuildSlab(1, top - 16 * (k + 1), top - 16 * k, pos, col, idx);
        Directory.CreateDirectory(dir);
        using (var f = new BinaryWriter(File.Create(Path.Combine(dir, "mesh.bin"))))
        {
            int n = pos.Count;
            foreach (var p in pos) { f.Write(p.x - AbyssGen.CENTER + 400); f.Write(p.y - (AbyssGen.WORLD_H - slabs * 64)); f.Write(p.z - AbyssGen.CENTER + 400); }
            for (int q = 0; q < n / 4; q++)
            {
                Vector3 a = pos[q * 4], b = pos[q * 4 + 1], c = pos[q * 4 + 2];
                float ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, vx = c.x - a.x, vy = c.y - a.y, vz = c.z - a.z;
                float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx; float m = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                for (int k = 0; k < 4; k++) { f.Write(nx / m); f.Write(ny / m); f.Write(nz / m); }
            }
            for (int i = 0; i < n; i++) { f.Write(0f); f.Write(0f); }
            foreach (var c in col) { f.Write(c.r); f.Write(c.g); f.Write(c.b); }
            for (int t = 0; t < idx.Count; t += 3) { f.Write(idx[t]); f.Write(idx[t + 2]); f.Write(idx[t + 1]); }   // Unity（時計回り）→ three（反時計回り）
            int fl = 4;
            string json = "{\"noTex\":true,\"size\":[800," + (slabs * 64) + ",800],\"groups\":[{\"name\":\"opaque\",\"position\":[0," + n * 3 + "],\"normal\":[" + n * 3 * fl + "," + n * 3 + "],\"uv\":[" + n * 6 * fl + "," + n * 2 + "],\"color\":[" + n * 8 * fl + "," + n * 3 + "],\"index\":[" + n * 11 * fl + "," + idx.Count + "]}],"
                + "\"views\":[{\"name\":\"l1_rim\",\"eye\":[40," + (slabs * 64 + 10) + ",400],\"look\":[700," + (slabs * 64 - 300) + ",420],\"fov\":75},{\"name\":\"l2_down\",\"eye\":[400," + (slabs * 64 + 200) + ",380],\"look\":[400,0,400],\"fov\":80}],"
                + "\"fogDensity\":0.0009,\"ambI\":1.4,\"sunI\":3.0}";
            File.WriteAllText(Path.Combine(dir, "mesh.json"), json);
            TestContext.WriteLine("quads " + n / 4);
        }
    }
}

public class AbyssGenSpeed
{
    [Test]
    public void WallChunkCost()
    {
        byte[] b = new byte[4096]; float[] w = new float[27 + 1024];
        // 縁のすぐ下、壁の面にかかる区画をいくつか
        var sw = System.Diagnostics.Stopwatch.StartNew(); int n = 0, mixed = 0;
        int cy = AbyssGen.CHUNKS_H - 4;
        for (int a = 0; a < 64; a++)
        {
            float ang = a / 64f * 6.2831853f, r = AbyssGen.ShaftRadius(1, 50, ang);
            int cx = (int)((AbyssGen.CENTER + Mathf.Cos(ang) * r) / 16), cz = (int)((AbyssGen.CENTER + Mathf.Sin(ang) * r) / 16);
            if (AbyssGen.GenChunk(b, w, 1, cx, cy, cz) == 2) mixed++;
            n++;
        }
        TestContext.WriteLine("chunks " + n + " mixed " + mixed + " ms/chunk " + sw.Elapsed.TotalMilliseconds / n);
    }
}

public class AbyssDataSize
{
    /// <summary>ABYSS_SIZE=1 で、縦穴全体の中身を詰めた大きさを見積もる（深さ方向に間引いて数え、掛け戻す）。</summary>
    [Test]
    public void Estimate()
    {
        if (Environment.GetEnvironmentVariable("ABYSS_SIZE") == null) Assert.Ignore("ABYSS_SIZE not set");
        int step = int.Parse(Environment.GetEnvironmentVariable("ABYSS_SIZE_STEP") ?? "32");
        byte[] b = new byte[4096]; float[] w = new float[27 + 1024];
        long chunks = 0, mixed = 0, rle = 0, rleShallow = 0;
        int nc = AbyssGen.CHUNKS_W;
        for (int cy = AbyssGen.CHUNKS_H - 1; cy >= 0; cy -= step)
        {
            int d = AbyssGen.DepthOfY(cy * 16 + 8); if (d < 0) continue;
            float rmax = AbyssGen.BaseRadius(d) * 1.3f + 12f + AbyssGen.WALL_BAND;
            for (int cz = 0; cz < nc; cz++)
                for (int cx = 0; cx < nc; cx++)
                {
                    float dx = cx * 16 + 8 - AbyssGen.CENTER, dz = cz * 16 + 8 - AbyssGen.CENTER;
                    float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (dist > rmax + 12f || dist < AbyssGen.BaseRadius(d) * 0.7f - 40f) continue;
                    chunks++;
                    if (AbyssGen.GenChunk(b, w, 1, cx, cy, cz) != 2) { rle += 2; continue; }
                    mixed++;
                    int runs = 0; for (int i = 0; i < 4096; i++) if (i == 0 || (b[i] == MineGen.AIR) != (b[i - 1] == MineGen.AIR)) runs++;   // 形だけ（空気か否か）
                    rle += runs * 2;
                    float r = AbyssGen.ShaftRadius(1, d, (float)Math.Atan2(dz, dx) + (dz < 0 ? 6.2831853f : 0));
                    if (dist < r + 40f) rleShallow += runs * 2; else rleShallow += 2;
                }
        }
        TestContext.WriteLine($"step {step}: chunks {chunks * step} mixed {mixed * step} rleMB {rle * step / 1e6:F1} shallow(<=40)MB {rleShallow * step / 1e6:F1}");
    }
}

public class AbyssRampMeshTests
{
    [Test]
    public void RampMeshTop200()
    {
        if (!AbyssGen.RAMP) Assert.Ignore("坂なし");
        var pos = new List<Vector3>(); var col = new List<Color>(); var idx = new List<int>();
        AbyssRampCore.Build(1, 0, 200, pos, col, idx);
        TestContext.WriteLine("ramp quads (depth 0-200) " + pos.Count / 4);
        Assert.Greater(pos.Count / 4, 1000);
    }
}
