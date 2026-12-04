using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using BlockWorld;

namespace BlockWorld.Tests
{
    public class MineTests
    {
        static byte[] Gen(int seed)
        {
            var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
            MineGen.GenerateAll(b, seed);
            return b;
        }

        [Test]
        public void FaceWindingPointsOutward()
        {
            for (int d = 0; d < 6; d++)
            {
                var p = new int[4, 3];
                for (int c = 0; c < 4; c++) for (int a = 0; a < 3; a++) p[c, a] = MineMesher.Corner(d, c, a);
                int[] e1 = { p[1, 0] - p[0, 0], p[1, 1] - p[0, 1], p[1, 2] - p[0, 2] };
                int[] e2 = { p[2, 0] - p[0, 0], p[2, 1] - p[0, 1], p[2, 2] - p[0, 2] };
                int nx = e1[1] * e2[2] - e1[2] * e2[1];
                int ny = e1[2] * e2[0] - e1[0] * e2[2];
                int nz = e1[0] * e2[1] - e1[1] * e2[0];
                Assert.AreEqual(MineMesher.DirX(d), nx, "dir " + d);
                Assert.AreEqual(MineMesher.DirY(d), ny, "dir " + d);
                Assert.AreEqual(MineMesher.DirZ(d), nz, "dir " + d);
                // 4 隅はその面の上（法線の軸の値が全部同じ：+ なら 1、- なら 0）
                int axis = MineMesher.DirX(d) != 0 ? 0 : MineMesher.DirY(d) != 0 ? 1 : 2;
                int want = (MineMesher.DirX(d) + MineMesher.DirY(d) + MineMesher.DirZ(d)) > 0 ? 1 : 0;
                for (int c = 0; c < 4; c++) Assert.AreEqual(want, p[c, axis]);
            }
        }

        [Test]
        public void SameSeedSameMine_DifferentSeedDifferentMine()
        {
            var a = Gen(1234); var b = Gen(1234); var c = Gen(1235);
            Assert.AreEqual(a, b);
            Assert.AreNotEqual(a, c);
        }

        [Test]
        public void BorderIsNeverCarved()
        {
            foreach (int seed in new[] { 1, 2, 3, 99, 777 })
            {
                var b = Gen(seed);
                for (int y = 0; y < MineGen.SY; y++)
                    for (int z = 0; z < MineGen.SZ; z++)
                        for (int x = 0; x < MineGen.SX; x++)
                            if (MineGen.IsBorder(x, y, z) && b[MineGen.Index(x, y, z)] == MineGen.AIR
                                && !(y == MineGen.SY - 1))   // 天井の外枠も残す（下の Assert で確認）
                                Assert.Fail($"seed {seed}: border carved at {x},{y},{z}");
                for (int z = 0; z < MineGen.SZ; z++)
                    for (int x = 0; x < MineGen.SX; x++)
                        Assert.AreNotEqual(MineGen.AIR, b[MineGen.Index(x, MineGen.SY - 1, z)]);
            }
        }

        static int ReachableDepth(byte[] b, out int airReach)
        {
            var seen = new bool[b.Length];
            var q = new Queue<int>();
            int start = MineGen.Index(MineGen.ENTRY_X, MineGen.ENTRY_FLOOR_Y, MineGen.ENTRY_Z);
            Assert.AreEqual(MineGen.AIR, b[start]);
            q.Enqueue(start); seen[start] = true;
            int deepest = 0; airReach = 0;
            while (q.Count > 0)
            {
                int i = q.Dequeue(); airReach++;
                int y = i / MineGen.LAYER, z = (i % MineGen.LAYER) / MineGen.SX, x = i % MineGen.SX;
                deepest = Math.Max(deepest, MineGen.DepthOf(y));
                for (int d = 0; d < 6; d++)
                {
                    int nx = x + MineMesher.DirX(d), ny = y + MineMesher.DirY(d), nz = z + MineMesher.DirZ(d);
                    if (!MineGen.Inside(nx, ny, nz)) continue;
                    int j = MineGen.Index(nx, ny, nz);
                    if (seen[j] || b[j] != MineGen.AIR) continue;
                    seen[j] = true; q.Enqueue(j);
                }
            }
            return deepest;
        }

        [Test]
        public void MainShaftReachesDeepFromEntry()
        {
            for (int seed = 1; seed <= 20; seed++)
            {
                var b = Gen(seed);
                int deepest = ReachableDepth(b, out int reach);
                TestContext.WriteLine($"seed {seed}: 入口から歩ける深さ {deepest}, 空気 {reach}");
                Assert.GreaterOrEqual(deepest, MineGen.DEPTH_HEAT, "seed " + seed + "：入口から熱の層まで降りられない");
            }
        }

        static void Tables(out float[] u0, out float[] v0, out float[] u1, out float[] v1)
        {
            u0 = new float[MineGen.BLOCK_TYPES * 2]; v0 = new float[MineGen.BLOCK_TYPES * 2];
            u1 = new float[MineGen.BLOCK_TYPES * 2]; v1 = new float[MineGen.BLOCK_TYPES * 2];
            MineMesher.BuildUvTable(u0, v0, u1, v1);
        }

        static int Mesh(byte[] b, int ci, out Vector3[] v)
        {
            Tables(out var u0, out var v0, out var u1, out var v1);
            v = new Vector3[MineMesher.MAX_QUADS * 4];
            var uv = new Vector2[MineMesher.MAX_QUADS * 4];
            var col = new Color[MineMesher.MAX_QUADS * 4];
            var tri = new int[MineMesher.MAX_QUADS * 6];
            return MineMesher.BuildChunk(b, MineMesher.ChunkX(ci), MineMesher.ChunkY(ci), MineMesher.ChunkZ(ci), u0, v0, u1, v1, v, uv, col, tri);
        }

        [Test]
        public void ShapedBlocksDrawTheirBoxesAndDoNotHideNeighbours()
        {
            var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
            MineGen.FillRange(b, 0, b.Length, MineGen.STONE);
            // 空気の 3×3×3 の部屋の真ん中に半ブロック
            for (int y = 4; y <= 6; y++) for (int z = 4; z <= 6; z++) for (int x = 4; x <= 6; x++) b[MineGen.Index(x, y, z)] = MineGen.AIR;
            int ci = MineMesher.ChunkIndex(0, 0, 0);
            int empty = Mesh(b, ci, out _);
            b[MineGen.Index(5, 5, 5)] = MineGen.SLAB_DARK;
            int withSlab = Mesh(b, ci, out var v);
            Assert.AreEqual(empty + 6, withSlab, "半ブロックの箱の 6 面が増え、部屋の壁の面は減らない");
            // 階段は箱 2 つ、柵は 3 つ
            b[MineGen.Index(5, 5, 5)] = MineGen.STAIRS_N; Assert.AreEqual(empty + 12, Mesh(b, ci, out _));
            b[MineGen.Index(5, 5, 5)] = MineGen.FENCE_X; Assert.AreEqual(empty + 18, Mesh(b, ci, out _));
            // 床に置いた半ブロックの下の石の面は、隠れずに残る（半ブロックの下にすき間は無いが、面を省かない）
            b[MineGen.Index(5, 4, 5)] = MineGen.SLAB_DARK; b[MineGen.Index(5, 5, 5)] = MineGen.AIR;
            Assert.AreEqual(empty + 6, Mesh(b, ci, out _));
        }

        [Test]
        public void SingleAirCellGivesSixInwardFaces()
        {
            var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
            MineGen.FillRange(b, 0, b.Length, MineGen.STONE);
            b[MineGen.Index(5, 5, 5)] = MineGen.AIR;
            int n = Mesh(b, MineMesher.ChunkIndex(0, 0, 0), out var v);
            Assert.AreEqual(6, n);
            // どの面もそのマス (5..6) の境目に乗っている
            for (int i = 0; i < 24; i++)
            {
                Assert.That(v[i].x, Is.InRange(4f, 7f)); Assert.That(v[i].y, Is.InRange(4f, 7f)); Assert.That(v[i].z, Is.InRange(4f, 7f));
            }
        }

        [Test]
        public void EveryVisibleFaceIsBuiltExactlyOnceAcrossChunks()
        {
            var b = Gen(42);
            // 総当たり：空気に面したブロックの面の数（鉱山の外は数えない）
            long brute = 0;
            for (int y = 0; y < MineGen.SY; y++)
                for (int z = 0; z < MineGen.SZ; z++)
                    for (int x = 0; x < MineGen.SX; x++)
                    {
                        byte v = b[MineGen.Index(x, y, z)];
                        if (v == MineGen.AIR) continue;
                        if (MineGen.IsShaped(v)) { brute += 6 * MineMesher.BoxCount(v); continue; }   // 形のあるブロックは自分の箱を全部描く
                        for (int d = 0; d < 6; d++)
                        {
                            int nx = x + MineMesher.DirX(d), ny = y + MineMesher.DirY(d), nz = z + MineMesher.DirZ(d);
                            if (!MineGen.Inside(nx, ny, nz)) continue;
                            byte n2 = b[MineGen.Index(nx, ny, nz)];
                            if (n2 == MineGen.AIR || MineGen.IsShaped(n2)) brute++;
                        }
                    }
            long sum = 0; int max = 0; int air = 0;
            foreach (var x in b) if (x == MineGen.AIR) air++;
            for (int ci = 0; ci < MineGen.CX * MineGen.CY * MineGen.CZ; ci++)
            {
                int n = Mesh(b, ci, out _);
                Assert.GreaterOrEqual(n, 0);
                sum += n; max = Math.Max(max, n);
            }
            TestContext.WriteLine($"面 {sum}（1 区画の最大 {max}、平均 {sum / 128}）、空気 {air} マス（{100.0 * air / b.Length:F1}%）");
            Assert.AreEqual(brute, sum);
            Assert.Less(max, MineMesher.MAX_QUADS);
        }

        [Test]
        public void OresAppearInEveryLayer()
        {
            var b = Gen(7);
            var count = new int[MineGen.BLOCK_TYPES];
            foreach (var x in b) count[x]++;
            for (byte o = MineGen.COAL; o <= MineGen.RAINBOW; o++)
            {
                TestContext.WriteLine($"block {o}: {count[o]}");
            }
            Assert.Greater(count[MineGen.COAL], 0); Assert.Greater(count[MineGen.COPPER], 0);
            Assert.Greater(count[MineGen.IRON], 0); Assert.Greater(count[MineGen.SILVER], 0);
            Assert.Greater(count[MineGen.GOLD], 0); Assert.Greater(count[MineGen.DIAMOND], 0);
            Assert.Greater(count[MineGen.HARDSTONE], 0); Assert.Greater(count[MineGen.BLACKROCK], 0);
        }

        [Test]
        public void AffectedChunksIncludeNeighboursOnlyAtEdges()
        {
            var c = new int[7];
            Assert.AreEqual(1, MineMesher.AffectedChunks(20, 20, 20, c));
            Assert.AreEqual(2, MineMesher.AffectedChunks(16, 20, 20, c));
            Assert.AreEqual(MineMesher.ChunkIndex(0, 1, 1), c[1]);
            Assert.AreEqual(4, MineMesher.AffectedChunks(31, 32, 47, c));
            Assert.AreEqual(1, MineMesher.AffectedChunks(0, 0, 0, c));   // 鉱山の外の区画は無い
        }

        [Test]
        public void RngRangesStayInBounds()
        {
            var r = new int[1];
            MineGen.Seed(r, 0);
            for (int i = 0; i < 100000; i++)
            {
                int v = MineGen.Range(r, 7); Assert.That(v, Is.InRange(0, 6));
                float f = MineGen.Value(r); Assert.That(f, Is.GreaterThanOrEqualTo(0f).And.LessThan(1f));
            }
        }

        [Test]
        public void ChunkIndexRoundTrips()
        {
            for (int i = 0; i < 128; i++)
                Assert.AreEqual(i, MineMesher.ChunkIndex(MineMesher.ChunkX(i), MineMesher.ChunkY(i), MineMesher.ChunkZ(i)));
        }
            public static byte[] GenPub(int s) { return Gen(s); }
        public static int ReachPub(byte[] b, out int r) { return ReachableDepth(b, out r); }
}
}
