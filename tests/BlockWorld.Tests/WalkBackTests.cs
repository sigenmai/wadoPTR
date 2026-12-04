using System.Collections.Generic;
using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    /// <summary>
    /// 入口から歩いて深く下り、また歩いて入口（帰りのトロッコ）へ戻れるか。
    /// 歩く：横のマスへ。上がる：1 段まで（ジャンプ）。下りる：何段落ちてもよい。立てるマス = 空気 2 段 ＋ 下がブロック。
    /// </summary>
    public class WalkBackTests
    {
        static bool Air(byte[] b, int x, int y, int z) => MineGen.Inside(x, y, z) && b[MineGen.Index(x, y, z)] == MineGen.AIR;
        static bool Stand(byte[] b, int x, int y, int z) => Air(b, x, y, z) && Air(b, x, y + 1, z) && MineGen.Inside(x, y - 1, z) && !Air(b, x, y - 1, z);

        /// <summary>(x,z) の列で、y から落ちて立てる高さ（無ければ -1）。</summary>
        static int Land(byte[] b, int x, int y, int z)
        {
            for (int yy = y; yy > 0; yy--) { if (!Air(b, x, yy, z)) return -1; if (Stand(b, x, yy, z)) return yy; }
            return -1;
        }

        static IEnumerable<int> Next(byte[] b, int x, int y, int z)
        {
            int[] dx = { 1, -1, 0, 0 }, dz = { 0, 0, 1, -1 };
            for (int k = 0; k < 4; k++)
            {
                int nx = x + dx[k], nz = z + dz[k];
                if (Stand(b, nx, y + 1, nz) && Air(b, x, y + 2, z)) yield return MineGen.Index(nx, y + 1, nz);   // 1 段上がる
                if (Air(b, nx, y, nz) && Air(b, nx, y + 1, nz))
                {
                    int l = Land(b, nx, y, nz);                                                                    // 歩く・落ちる
                    if (l >= 0) yield return MineGen.Index(nx, l, nz);
                }
            }
        }

        static void Decode(int i, out int x, out int y, out int z)
        {
            // MineGen.Index と逆（x が一番速い順を仮定せず、総当たりの代わりに表を使う）
            x = idxX[i]; y = idxY[i]; z = idxZ[i];
        }
        static int[] idxX, idxY, idxZ;

        [Test]
        public void CanWalkDeepAndBackToEntry()
        {
            int n = MineGen.SX * MineGen.SY * MineGen.SZ;
            idxX = new int[n]; idxY = new int[n]; idxZ = new int[n];
            for (int y = 0; y < MineGen.SY; y++) for (int z = 0; z < MineGen.SZ; z++) for (int x = 0; x < MineGen.SX; x++)
            { int i = MineGen.Index(x, y, z); idxX[i] = x; idxY[i] = y; idxZ[i] = z; }
            for (int seed = 1; seed <= 6; seed++)
            {
                var b = new byte[n];
                MineGen.GenerateAll(b, seed * 7919 + 3);
                int start = MineGen.Index(MineGen.ENTRY_X, MineGen.ENTRY_FLOOR_Y, MineGen.ENTRY_Z);
                Assert.IsTrue(Stand(b, MineGen.ENTRY_X, MineGen.ENTRY_FLOOR_Y, MineGen.ENTRY_Z));
                // 入口から行ける所
                var fwd = new bool[n]; var q = new Queue<int>(); fwd[start] = true; q.Enqueue(start);
                var edges = new List<int>[0];
                var back = new Dictionary<int, List<int>>();
                while (q.Count > 0)
                {
                    int c = q.Dequeue(); Decode(c, out int x, out int y, out int z);
                    foreach (int nb in Next(b, x, y, z))
                    {
                        if (!back.TryGetValue(nb, out var list)) back[nb] = list = new List<int>();
                        list.Add(c);
                        if (!fwd[nb]) { fwd[nb] = true; q.Enqueue(nb); }
                    }
                }
                // 入口へ戻れる所（逆向きにたどる）
                var ok = new bool[n]; ok[start] = true; q.Enqueue(start);
                // 入口の部屋の中はどこも入口とみなす
                for (int z = MineGen.ENTRY_Z - MineGen.ENTRY_HALF; z <= MineGen.ENTRY_Z + MineGen.ENTRY_HALF; z++)
                    for (int x = MineGen.ENTRY_X - MineGen.ENTRY_HALF; x <= MineGen.ENTRY_X + MineGen.ENTRY_HALF; x++)
                    { int i = MineGen.Index(x, MineGen.ENTRY_FLOOR_Y, z); if (!ok[i]) { ok[i] = true; q.Enqueue(i); } }
                while (q.Count > 0)
                {
                    int c = q.Dequeue();
                    if (!back.TryGetValue(c, out var preds)) continue;
                    foreach (int p in preds) if (!ok[p]) { ok[p] = true; q.Enqueue(p); }
                }
                int deepBack = 0, deepFwd = 0;
                for (int i = 0; i < n; i++)
                {
                    if (!fwd[i]) continue;
                    int depth = MineGen.ENTRY_FLOOR_Y - idxY[i];
                    if (depth > deepFwd) deepFwd = depth;
                    if (ok[i] && depth > deepBack) deepBack = depth;
                }
                TestContext.Out.WriteLine("seed " + seed + "：歩いて下りられる深さ " + deepFwd + "、そこから戻れる一番深い所 " + deepBack);
                Assert.GreaterOrEqual(deepBack, 30, "seed " + seed + "：入口へ歩いて戻れるのが浅すぎる");
            }
        }
    }
}
