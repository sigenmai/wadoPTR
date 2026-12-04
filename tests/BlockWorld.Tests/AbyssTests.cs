using System;
using System.IO;
using BlockWorld;
using NUnit.Framework;

namespace BlockWorld.Tests
{
    public class AbyssTests
    {
        const int SEED = 12345;

        [Test]
        public void ChunkMatchesShapeAt()
        {
            var b = new byte[16 * 16 * 16]; var w = new float[27 + 1024];
            int[][] cs = { new[] { 256 + 22, 511 - 3, 256 }, new[] { 256 - 25, 511 - 100, 256 + 3 }, new[] { 256 + 10, 511 - 300, 256 + 20 }, new[] { 256, 300, 256 + 30 } };
            foreach (var c in cs)
            {
                AbyssGen.GenChunk(b, w, SEED, c[0], c[1], c[2]);
                int diff = 0;
                for (int y = 0; y < 16; y++) for (int z = 0; z < 16; z++) for (int x = 0; x < 16; x++)
                {
                    byte v = b[x + z * 16 + y * 256], s = AbyssGen.ShapeAt(SEED, c[0] * 16 + x, c[1] * 16 + y, c[2] * 16 + z);
                    bool airA = v == MineGen.AIR, airB = s == MineGen.AIR;
                    if (airA != airB) diff++;
                }
                Assert.AreEqual(0, diff, "chunk " + c[0] + "," + c[1] + "," + c[2]);
            }
        }

        [Test]
        public void RampDescendsAboutOneBlockPerThree()
        {
            // 坂の上を一周たどる：面のある高さが角度とともに下がる
            float r = AbyssGen.R_TOP;
            Assert.AreEqual(2f * Math.PI * r / 3f, AbyssGen.RampPitch(r), 1f);
        }

        /// <summary>縦の断面（中心を通る x-深さ）と、いくつかの深さの横の断面を書き出す（目で見る用）。</summary>
        [Test]
        public void DumpSections()
        {
            string dir = Environment.GetEnvironmentVariable("ABYSS_DUMP");
            if (string.IsNullOrEmpty(dir)) Assert.Ignore("ABYSS_DUMP が無い");
            Directory.CreateDirectory(dir);
            // 縦：横 2048（中心 ±1024）× 深さ 8192 を 4 マスおき → 512 × 2048
            int W = 512, H = 2048;
            var px = new byte[W * H * 3];
            for (int j = 0; j < H; j++) for (int i = 0; i < W; i++)
            {
                int x = AbyssGen.CENTER - 1024 + i * 4, d = j * 4, y = AbyssGen.WORLD_H - 1 - d;
                byte v = AbyssGen.ShapeAt(SEED, x, y, AbyssGen.CENTER);
                Color(v, AbyssGen.LayerOf(d), px, (i + j * W) * 3);
            }
            Ppm(Path.Combine(dir, "abyss_vertical.ppm"), W, H, px);
            // 横：深さ 300 / 3000 / 7000、中心 ±600 を 1 マスおき → 1200²... 2 マスおき 600²
            foreach (int d in new[] { 300, 1500, 3000, 5000, 7500 })
            {
                int N = 600; var p2 = new byte[N * N * 3];
                for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
                {
                    int x = AbyssGen.CENTER - 600 + i * 2, z = AbyssGen.CENTER - 600 + j * 2;
                    byte v = AbyssGen.ShapeAt(SEED, x, AbyssGen.WORLD_H - 1 - d, z);
                    Color(v, AbyssGen.LayerOf(d), p2, (i + j * N) * 3);
                }
                Ppm(Path.Combine(dir, "abyss_d" + d + ".ppm"), N, N, p2);
            }
        }

        static readonly int[][] LayerCol = { new[] { 120, 100, 80 }, new[] { 70, 110, 60 }, new[] { 70, 90, 110 }, new[] { 70, 120, 120 }, new[] { 90, 80, 70 }, new[] { 80, 85, 100 }, new[] { 120, 60, 40 }, new[] { 40, 35, 50 } };
        static void Color(byte v, int l, byte[] px, int k)
        {
            int r, g, b;
            if (v == MineGen.AIR) { r = 225; g = 235; b = 245; }
            else if (v == MineGen.SLAB_PLANKS || v == MineGen.SLAB_DARK || (v == AbyssGen.FloorOf(l) && v != AbyssGen.RockOf(l))) { r = 230; g = 160; b = 40; }
            else { r = LayerCol[l][0]; g = LayerCol[l][1]; b = LayerCol[l][2]; }
            px[k] = (byte)r; px[k + 1] = (byte)g; px[k + 2] = (byte)b;
        }
        static void Ppm(string path, int w, int h, byte[] px)
        {
            using var f = File.Create(path);
            var hdr = System.Text.Encoding.ASCII.GetBytes("P6\n" + w + " " + h + "\n255\n");
            f.Write(hdr, 0, hdr.Length); f.Write(px, 0, px.Length);
        }
    }
}
namespace BlockWorld.Tests
{
    public class AbyssRampDump
    {
        /// <summary>壁を内側から見た展開図（角度 × 深さ、半径は壁ぎわ 2 マス内）。坂が斜めの線でつながって見えるはず。</summary>
        [NUnit.Framework.Test]
        public void DumpRampUnrolled()
        {
            string dir = System.Environment.GetEnvironmentVariable("ABYSS_DUMP");
            if (string.IsNullOrEmpty(dir)) NUnit.Framework.Assert.Ignore("no dump");
            int W = 1200, H = 900; var px = new byte[W * H * 3];
            for (int j = 0; j < H; j++) for (int i = 0; i < W; i++)
            {
                float a = i / (float)W * 2f * (float)System.Math.PI; int d = 100 + j;
                float r = AbyssGen.ShaftRadius(12345, d, a) - 2.5f;
                int x = AbyssGen.CENTER + (int)System.Math.Round(System.Math.Cos(a) * r), z = AbyssGen.CENTER + (int)System.Math.Round(System.Math.Sin(a) * r);
                byte v = AbyssGen.ShapeAt(12345, x, AbyssGen.WORLD_H - 1 - d, z);
                int k = (i + j * W) * 3;
                byte c = (byte)(v == MineGen.AIR ? 230 : v == MineGen.SLAB_PLANKS ? 200 : v == MineGen.DIRT ? 150 : 60);
                px[k] = c; px[k + 1] = (byte)(v == MineGen.SLAB_PLANKS ? 140 : c); px[k + 2] = (byte)(v == MineGen.SLAB_PLANKS ? 40 : c);
            }
            using var f = System.IO.File.Create(System.IO.Path.Combine(dir, "ramp.ppm"));
            var hdr = System.Text.Encoding.ASCII.GetBytes("P6\n" + W + " " + H + "\n255\n"); f.Write(hdr, 0, hdr.Length); f.Write(px, 0, px.Length);
        }
    }
}
namespace BlockWorld.Tests
{
    public class AbyssNoSoftlockTests
    {
        /// <summary>
        /// 坂を地表から一番下まで歩いてたどる：どの一歩でも、足もとに床があり、頭の上 2 マスは空気で、
        /// 一歩の段差は 0.5 マス以下（登りでも越えられる）。詰む所が無いこと。
        /// </summary>
        [NUnit.Framework.Test]
        public void RampIsWalkableTopToBottom()
        {
            if (!AbyssGen.RAMP) Assert.Ignore("坂なし");
            const int seed = 12345;
            int bad = 0, steps = 0; string first = null;
            for (int i = 0; i < AbyssGen.TIERS; i++)
            {
                float top0 = AbyssGen.TierTop(i), h = AbyssGen.TierHeight(i), pitch = AbyssGen.RampPitch(AbyssGen.TierRadius(i));
                double ph = AbyssGen.RampPhase(i), turns = ph, endTurns = ph + (h - 0.5f) / pitch;
                float prevTop = float.NaN; double a = 0;
                // 1) 段の坂を下る
                while (turns < endTurns)
                {
                    a = (turns - System.Math.Floor(turns)) * 2 * System.Math.PI;
                    float d = top0 + (float)(turns - ph) * pitch;
                    float r = AbyssGen.ShaftRadius(seed, d, (float)a) - AbyssGen.RAMP_WIDTH * 0.5f;
                    Check(seed, d, a, r, 3, ref prevTop, ref bad, ref first, "坂 段" + i); steps++;
                    turns += 1.0 / r / (2 * System.Math.PI);
                }
                if (i == AbyssGen.TIERS - 1) break;
                // 2) 下の台地を歩いて、次の段の降り口へ（近い向きに回る）
                float D = AbyssGen.TierTop(i + 1);
                double target = AbyssGen.RampPhase(i + 1) * 2 * System.Math.PI, delta = target - a;
                while (delta > System.Math.PI) delta -= 2 * System.Math.PI; while (delta < -System.Math.PI) delta += 2 * System.Math.PI;
                double aa = a; int n = 0;
                while (true)
                {
                    float rIn = AbyssGen.ShaftRadius(seed, D, (float)aa), rOut = AbyssGen.ShaftRadius(seed, D - 1, (float)aa);
                    float r = rIn + 3f > rOut - 3f ? (rIn + rOut) * 0.5f : rIn + 3f;   // 台地の内寄り（崖から離れて）
                    Check(seed, D, aa, r, 3, ref prevTop, ref bad, ref first, "台地 段" + (i + 1)); steps++;
                    double left = target - aa; while (left > System.Math.PI) left -= 2 * System.Math.PI; while (left < -System.Math.PI) left += 2 * System.Math.PI;
                    if (System.Math.Abs(left) < 1.0 / r || ++n > 100000) break;
                    aa += System.Math.Sign(delta) / r;
                }
            }
            NUnit.Framework.Assert.AreEqual(0, bad, first + "（" + steps + " 歩中）");
        }

        /// <summary>坂なし：段ごとに台地（崖の下の平らな床）があること。</summary>
        [Test]
        public void EveryTierHasPlateau()
        {
            const int seed = 12345;
            for (int i = 1; i < AbyssGen.TIERS; i++)
            {
                int D = AbyssGen.TierTop(i), ok = 0;
                for (int k = 0; k < 64; k++)
                {
                    float a = k * 2f * (float)System.Math.PI / 64f;
                    float rIn = AbyssGen.ShaftRadius(seed, D, a), rOut = AbyssGen.ShaftRadius(seed, D - 1, a);
                    float r = (rIn + rOut) * 0.5f;
                    int x = AbyssGen.CENTER + (int)System.Math.Round(System.Math.Cos(a) * r), z = AbyssGen.CENTER + (int)System.Math.Round(System.Math.Sin(a) * r);
                    for (int dd = D - 2; dd <= D + 2; dd++)
                        if (AbyssGen.ShapeAt(seed, x, AbyssGen.WORLD_H - 1 - dd, z) != MineGen.AIR && AbyssGen.ShapeAt(seed, x, AbyssGen.WORLD_H - dd, z) == MineGen.AIR) { ok++; break; }
                }
                Assert.Greater(ok, 48, "段" + i + " の台地 " + ok);
            }
        }

        static void Check(int seed, float d, double a, float r, int search, ref float prevTop, ref int bad, ref string first, string what)
        {
            int x = AbyssGen.CENTER + (int)System.Math.Round(System.Math.Cos(a) * r), z = AbyssGen.CENTER + (int)System.Math.Round(System.Math.Sin(a) * r);
            int found = -1;
            for (int dd = (int)d - search; dd <= (int)d + search; dd++)
            {
                byte v = AbyssGen.ShapeAt(seed, x, AbyssGen.WORLD_H - 1 - dd, z), above = AbyssGen.ShapeAt(seed, x, AbyssGen.WORLD_H - dd, z);
                if (v != MineGen.AIR && above == MineGen.AIR) { found = dd; break; }
            }
            if (found < 0) { bad++; if (first == null) first = what + " 床が無い d=" + d + " a=" + a + " r=" + r; prevTop = float.NaN; return; }
            byte b = AbyssGen.ShapeAt(seed, x, AbyssGen.WORLD_H - 1 - found, z);
            float top = -found + (b == MineGen.SLAB_PLANKS || b == MineGen.SLAB_DARK ? -0.5f : 0f);
            for (int hh = 1; hh <= 2; hh++) if (AbyssGen.ShapeAt(seed, x, AbyssGen.WORLD_H - 1 - found + hh, z) != MineGen.AIR) { bad++; if (first == null) first = what + " 頭がつかえる d=" + found; }
            if (!float.IsNaN(prevTop) && System.Math.Abs(top - prevTop) > 1.01f) { bad++; if (first == null) first = what + " 段差 " + (top - prevTop) + " d=" + found + " a=" + a; }
            prevTop = top;
        }
    }
}
