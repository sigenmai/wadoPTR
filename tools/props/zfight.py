"""重なった面（z ファイティング）を見つけて、ずらす。

同じ平面にあって重なる面（向きが同じでも逆でも：小物は両面を描く Cull Off）が、ちがう箱どうしにあると
描くたびに前後が入れかわってちらつく。面積の小さいほうの箱を、その面の外向きに EPS（2mm）だけ丸ごと動かす
（同じ向き＝細工が手前に出る、逆向き＝くっついた箱にもぐる）。動かしたあともう一度調べ、無くなるまで。

quads_by_cube：箱ごとの面のリスト。面は {'p': 4 点, 'n': 法線}。位置は同じ単位（ブロック＝m）。
"""
import os
import numpy as np

EPS = 0.002       # ずらす量（m）。0.001 だと遠くで深度の精度が足りずにまだちらつくことがある
PLANE_TOL = 2e-5
AREA_TOL = 1e-6


def _basis(n):
    n = np.asarray(n, float)
    a = np.array([1.0, 0, 0]) if abs(n[0]) < 0.9 else np.array([0, 1.0, 0])
    u = np.cross(n, a); u /= np.linalg.norm(u)
    v = np.cross(n, u)
    return u, v


def _sat(A, B):
    """2D の凸の四角形 A, B が面積を持って重なるか（分離軸）。"""
    for P in (A, B):
        for i in range(len(P)):
            e = P[(i + 1) % len(P)] - P[i]
            ax = np.array([-e[1], e[0]])
            if np.linalg.norm(ax) < 1e-12: continue
            ax /= np.linalg.norm(ax)
            pa, pb = A @ ax, B @ ax
            if min(pa.max(), pb.max()) - max(pa.min(), pb.min()) <= 1e-4: return False   # 辺で触れているだけ（0.1mm 未満）は重なりにしない
    return True


def _area(P):
    a, b = P[1] - P[0], P[3] - P[0]
    return abs(a[0] * b[1] - a[1] * b[0])


def _faces(qs, ci):
    out = []
    for qi, q in enumerate(qs):
        p = np.array(q['p'], float); n = np.array(q['n'], float); n /= np.linalg.norm(n)
        u, v = _basis(n)
        A = np.stack([p @ u, p @ v], 1)
        if _area(A) < AREA_TOL: continue
        out.append((ci, qi, p, n, float(n @ p[0]), p.min(0), p.max(0)))
    return out


def _hit(f, g):
    ci, qi, p, n, d, lo, hi = f
    cj, qj, p2, n2, d2, lo2, hi2 = g
    if (np.minimum(hi, hi2) - np.maximum(lo, lo2) < -1e-6).any(): return False
    if abs(float(n @ n2)) < 0.9999: return False
    if abs(float(n @ p2[0]) - d) > PLANE_TOL: return False
    u, v = _basis(n)
    return _sat(np.stack([p @ u, p @ v], 1), np.stack([p2 @ u, p2 @ v], 1))


def conflicts(cubes):
    """（箱 i, 面 a, 箱 j, 面 b）の重なりのリスト。"""
    faces = [f for ci, qs in enumerate(cubes) for f in _faces(qs, ci)]
    out = []
    for i in range(len(faces)):
        for j in range(i + 1, len(faces)):
            if faces[i][0] != faces[j][0] and _hit(faces[i], faces[j]):
                out.append((faces[i][0], faces[i][1], faces[j][0], faces[j][1]))
    return out


def _size(qs):
    return sum(_area(np.stack([np.array(q['p']) @ _basis(q['n'])[0], np.array(q['p']) @ _basis(q['n'])[1]], 1)) for q in qs)


def fix(cubes, name=''):
    """cubes をその場で直す。動かした回数を返す。
    大きい箱から順に置いて動かさない。小さい箱は、置いた箱と重なる面があれば、大きい箱から離れる向きへずらす
    （同じ向きの面：その面の外へ＝細工が手前に出る／逆向きの面：相手の面の向きへ＝上に乗った物は少し浮く）。"""
    order = sorted(range(len(cubes)), key=lambda k: -_size(cubes[k]))
    placed = []
    moved = 0

    def shifted(qs, dvec):
        return [{'p': [[round(float(x), 5) for x in (np.array(pt) + dvec)] for pt in q['p']], 'n': q['n']} for q in qs]   # 書き出すときと同じに丸めて調べる

    def inflated(qs, amount):
        # 面ごとに外へ（巻いた帯など、4 方向とも同じ面にあるとき：ひと回り大きくする）
        return [{'p': [[round(float(x), 5) for x in (np.array(pt) + np.array(q['n'], float) / np.linalg.norm(q['n']) * amount)] for pt in q['p']], 'n': q['n']} for q in qs]

    def hits(qs, k):
        out = []
        for f in _faces(qs, k):
            for g in placed:
                if _hit(f, g): out.append(f[3] if float(f[3] @ g[3]) > 0 else g[3])
        return out

    for k in order:
        cand = hits(cubes[k], k)
        if cand:
            # 押す向きの候補（重なりごと）を 1 つずつ試し、一番少ないずらしで重ならなくなる向きを選ぶ
            dirs = []
            for v in cand:
                if not any(np.allclose(v, w) for w in dirs): dirs.append(v)
            best = None
            for dvec in dirs:
                for m in range(1, 31):
                    if not hits(shifted(cubes[k], dvec * EPS * m), k):
                        if best is None or m < best[1]: best = (dvec, m)
                        break
            for m in range(1, 31):
                if best is not None and m >= best[1]: break
                if not hits(inflated(cubes[k], EPS * m), k): best = (None, m); break
            if best is None and os.environ.get('ZF_DEBUG'): print('    直せない箱', name, k, [list(np.round(d, 3)) for d in dirs])
            if best is not None:
                dvec, m = best
                new = inflated(cubes[k], EPS * m) if dvec is None else shifted(cubes[k], dvec * EPS * m)
                for q, nq in zip(cubes[k], new):
                    q['p'] = [[round(float(x), 5) for x in pt] for pt in nq['p']]
                moved += 1
        placed += _faces(cubes[k], k)
    left = conflicts(cubes)
    if left: print('  まだ重なっている面', name, len(left))
    return moved
