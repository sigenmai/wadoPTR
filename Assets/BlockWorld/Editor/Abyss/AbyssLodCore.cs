using System.Collections.Generic;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 縦穴の遠景（4×4×4 マスを 1 つにまとめた粗い壁）の面を作る。エディタで前もって焼く（UnityEditor に頼らない部分。テストからも呼ぶ）。
    /// 形は AbyssGen の壁・段・棚・坂と同じ式を粗くたどる（洞窟は省く：遠くからは見えない）。
    /// </summary>
    public static class AbyssLodCore
    {
        public const int CELL = 4;
        public const int N = AbyssGen.WORLD_W / CELL;   // 粗い格子の 1 辺

        /// <summary>粗いマス (gx, gy, gz) が岩か。中の 2 つの高さを調べ、どちらかが岩なら岩（薄い坂を取りこぼさない）。</summary>
        public static bool Solid(int seed, int gx, int gy, int gz)
        {
            float wx = gx * CELL + CELL * 0.5f - AbyssGen.CENTER, wz = gz * CELL + CELL * 0.5f - AbyssGen.CENTER;
            float dist = Mathf.Sqrt(wx * wx + wz * wz);
            float a = Mathf.Atan2(wz, wx); if (a < 0f) a += 2f * Mathf.PI;
            for (int k = 0; k < 2; k++)
            {
                int y = gy * CELL + 1 + k * 2;
                int d = AbyssGen.DepthOfY(y);
                if (d < 0) continue;
                float r = AbyssGen.ShaftRadius(seed, d, a);
                if (dist > r + AbyssGen.STEP_RECESS + 2f) return true;
                int l = AbyssGen.LayerOf(d);
                byte c = AbyssGen.ShaftCell(d, l, dist, a, r, AbyssGen.Relief(seed, d, a), AbyssGen.RampTurns(d), AbyssGen.RampPitch(AbyssGen.BaseRadius(d)));
                if (c == 255 || c != MineGen.AIR) return true;
            }
            return false;
        }

        /// <summary>層ごとの遠景の色（岩・上面）。</summary>
        public static Color RockColor(int l)
        {
            switch (l)
            {
                case 0: return new Color(0.50f, 0.45f, 0.40f);
                case 1: return new Color(0.42f, 0.44f, 0.38f);
                case 2: return new Color(0.36f, 0.42f, 0.46f);
                case 3: return new Color(0.48f, 0.46f, 0.58f);
                case 4: return new Color(0.40f, 0.34f, 0.30f);
                case 5: return new Color(0.56f, 0.50f, 0.40f);
                case 6: return new Color(0.46f, 0.26f, 0.20f);
                default: return new Color(0.16f, 0.15f, 0.20f);
            }
        }
        public static Color TopColor(int l)
        {
            switch (l)
            {
                case 0: return new Color(0.36f, 0.56f, 0.24f);
                case 1: return new Color(0.28f, 0.52f, 0.22f);
                case 2: return new Color(0.30f, 0.48f, 0.38f);
                case 3: return new Color(0.62f, 0.60f, 0.74f);
                case 4: return new Color(0.42f, 0.40f, 0.22f);
                case 5: return new Color(0.60f, 0.56f, 0.44f);
                case 6: return new Color(0.30f, 0.22f, 0.18f);
                default: return new Color(0.10f, 0.10f, 0.14f);
            }
        }

        /// <summary>
        /// 粗い層 gy0..gy1-1 の面を pos / col / idx に足す（座標は世界のブロック単位）。
        /// 壁の帯（縦穴の半径の内 14 ～ 外 STEP_RECESS+6）だけを調べる。外の面（帯の外の岩に面する側）は出さない。
        /// </summary>
        public static void BuildSlab(int seed, int gy0, int gy1, List<Vector3> pos, List<Color> col, List<int> idx)
        {
            int ly = gy1 - gy0 + 2;
            // 調べる範囲：この高さで一番広い半径まで
            int dTop = AbyssGen.DepthOfY(gy1 * CELL);
            float rMax = AbyssGen.BaseRadius(Mathf.Max(0, dTop)) * 1.12f + 8f + AbyssGen.STEP_RECESS + 6f;
            int g0 = Mathf.FloorToInt((AbyssGen.CENTER - rMax) / CELL) - 1, g1 = Mathf.CeilToInt((AbyssGen.CENTER + rMax) / CELL) + 1;
            int w = g1 - g0 + 1;
            bool[] s = new bool[w * w * ly];
            for (int y = 0; y < ly; y++)
            {
                int gy = gy0 - 1 + y;
                int d = AbyssGen.DepthOfY(gy * CELL + 2);
                float rIn = AbyssGen.BaseRadius(Mathf.Max(0, d)) * 0.78f - 26f;   // これより内は空気
                for (int z = 0; z < w; z++)
                    for (int x = 0; x < w; x++)
                    {
                        float dx = (g0 + x) * CELL + 2 - AbyssGen.CENTER, dz = (g0 + z) * CELL + 2 - AbyssGen.CENTER;
                        float dist = Mathf.Sqrt(dx * dx + dz * dz);
                        bool v;
                        if (gy * CELL >= AbyssGen.WORLD_H) v = false;
                        else if (dist < rIn) v = false;
                        else if (dist > rMax) v = true;
                        else v = Solid(seed, g0 + x, gy, g0 + z);
                        s[x + z * w + y * w * w] = v;
                    }
            }
            // 層の色（段の高さ 64 = 粗い 16 は層 1024 の区切りにそろうので、1 枚の中では層は 1 つ）
            int l = AbyssGen.LayerOf(Mathf.Max(0, AbyssGen.DepthOfY(gy0 * CELL + 2)));
            Color rc = RockColor(l), tc = TopColor(l);
            int[] dims = { w, ly, w };
            bool[] m = new bool[w * w];   // 1 枚の面の印（一番大きい面ぶん）
            int[] q = new int[3], du = new int[3], dv = new int[3];
            for (int axis = 0; axis < 3; axis++)
            {
                int ua = (axis + 1) % 3, va = (axis + 2) % 3;
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    float shade = axis == 1 ? (sg > 0 ? 1f : 0.55f) : (axis == 0 ? 0.84f : 0.72f);
                    Color fc = axis == 1 && sg > 0 ? tc : rc;
                    fc = new Color(fc.r * shade, fc.g * shade, fc.b * shade, 1f);
                    int lo = axis == 1 ? 1 : 1, hi = axis == 1 ? ly - 1 : w - 1;
                    for (int p = lo; p < hi; p++)
                    {
                        // 面の印：p のマスが岩で、sg 側が空気（帯の外の岩は除く）
                        int nu = dims[ua], nv = dims[va];
                        for (int v = 0; v < nv; v++)
                            for (int u = 0; u < nu; u++)
                            {
                                q[axis] = p; q[ua] = u; q[va] = v;
                                bool on = false;
                                if (q[1] >= 1 && q[1] < ly - 1 && q[0] >= 1 && q[0] < w - 1 && q[2] >= 1 && q[2] < w - 1)
                                {
                                    int i = q[0] + q[2] * w + q[1] * w * w;
                                    if (s[i])
                                    {
                                        q[axis] = p + sg;
                                        int jn = q[0] + q[2] * w + q[1] * w * w;
                                        if (!s[jn])
                                        {
                                            float dx = (g0 + q[0]) * CELL + 2 - AbyssGen.CENTER, dz = (g0 + q[2]) * CELL + 2 - AbyssGen.CENTER;
                                            on = Mathf.Sqrt(dx * dx + dz * dz) < rMax - 1f;
                                        }
                                    }
                                }
                                m[u + v * nu] = on;
                            }
                        // まとめる（貪欲に長方形）
                        for (int v = 0; v < nv; v++)
                            for (int u = 0; u < nu; u++)
                            {
                                if (!m[u + v * nu]) continue;
                                int u1 = u + 1; while (u1 < nu && m[u1 + v * nu]) u1++;
                                int v1 = v + 1;
                                while (v1 < nv)
                                {
                                    bool ok = true;
                                    for (int k = u; k < u1; k++) if (!m[k + v1 * nu]) { ok = false; break; }
                                    if (!ok) break;
                                    v1++;
                                }
                                for (int vv = v; vv < v1; vv++) for (int k = u; k < u1; k++) m[k + vv * nu] = false;
                                Emit(pos, col, idx, axis, ua, va, sg, p, u, v, u1, v1, g0, gy0 - 1, fc);
                            }
                    }
                }
            }
        }

        static void Emit(List<Vector3> pos, List<Color> col, List<int> idx, int axis, int ua, int va, int sg, int p, int u0, int v0, int u1, int v1, int g0, int gyBase, Color c)
        {
            float pl = p + (sg > 0 ? 1 : 0);
            Vector3 a = P(axis, ua, va, pl, u0, v0, g0, gyBase), b = P(axis, ua, va, pl, u1, v0, g0, gyBase);
            Vector3 cc = P(axis, ua, va, pl, u1, v1, g0, gyBase), d = P(axis, ua, va, pl, u0, v1, g0, gyBase);
            // 向き：(b-a)×(d-a) が外向き（sg の方）になるように
            float ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, vx = d.x - a.x, vy = d.y - a.y, vz = d.z - a.z;
            float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            float dn = axis == 0 ? nx : (axis == 1 ? ny : nz);
            int bi = pos.Count;
            if (dn * sg > 0) { pos.Add(a); pos.Add(b); pos.Add(cc); pos.Add(d); }
            else { pos.Add(a); pos.Add(d); pos.Add(cc); pos.Add(b); }
            col.Add(c); col.Add(c); col.Add(c); col.Add(c);
            idx.Add(bi); idx.Add(bi + 2); idx.Add(bi + 1); idx.Add(bi); idx.Add(bi + 3); idx.Add(bi + 2);
        }

        static Vector3 P(int axis, int ua, int va, float p, float u, float v, int g0, int gyBase)
        {
            float x = 0, y = 0, z = 0;
            if (axis == 0) x = p; else if (axis == 1) y = p; else z = p;
            if (ua == 0) x = u; else if (ua == 1) y = u; else z = u;
            if (va == 0) x = v; else if (va == 1) y = v; else z = v;
            return new Vector3((g0 + x) * CELL, (gyBase + y) * CELL, (g0 + z) * CELL);
        }
    }
}
