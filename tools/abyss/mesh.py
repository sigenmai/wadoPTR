"""ブロックの格子 → 描画用のメッシュ（numpy でまとめて作る）。
B[x, y, z] = ブロックの番号（0 = 空気）。KINDS[番号] = (名前, 形, 上, 横, 下)
  形：'cube'（不透明）、'leaf'（切り抜きの立方体：となりの葉との面は省く）、'cross'（斜め 2 枚の板：ツタ・草・花）、
      'water'（上の面だけ半透明）、'fall'（切り抜きの立方体：滝）
角の暗がり（頂点の AO）を頂点色に焼く。
"""
import json, os, struct
import numpy as np

SHADE = {(1, 0, 0): 0.84, (-1, 0, 0): 0.84, (0, 1, 0): 1.0, (0, -1, 0): 0.58, (0, 0, 1): 0.74, (0, 0, -1): 0.74}

def build(B, kinds, atlas, out, extra=None, tint=None):
    cols, rows = atlas['cols'], atlas['rows']
    def rect(name):
        c, r = atlas['tiles'][name]; e = 0.0008
        return (c / cols + e, 1 - (r + 1) / rows + e, (c + 1) / cols - e, 1 - r / rows - e)
    X, Y, Z = B.shape
    shape = np.array([k[1] if k else 'air' for k in kinds])
    opaque_ids = np.array([k is not None and k[1] == 'cube' for k in kinds])
    P = np.zeros((X + 2, Y + 2, Z + 2), np.uint8); P[1:-1, 1:-1, 1:-1] = B
    OP = opaque_ids[P]   # 不透明（AO と面の省略に使う）
    groups = {'opaque': [], 'cutout': [], 'water': []}
    for kid, k in enumerate(kinds):
        if k is None: continue
        name, shp, top, side, bot = k
        mask = (B == kid)
        if not mask.any(): continue
        g = 'opaque' if shp == 'cube' else ('water' if shp == 'water' else 'cutout')
        if shp == 'cross':
            xs, ys, zs = np.nonzero(mask)
            groups[g].append(cross_quads(xs, ys, zs, rect(side)))
            continue
        for d in SHADE:
            dx, dy, dz = d
            if shp == 'water' and d != (0, 1, 0): continue
            nb = P[1 + dx:X + 1 + dx, 1 + dy:Y + 1 + dy, 1 + dz:Z + 1 + dz]
            if shp == 'cube': vis = mask & ~opaque_ids[nb]
            elif shp in ('leaf', 'fall'): vis = mask & ~opaque_ids[nb] & (nb != kid)
            else: vis = mask & (nb == 0)
            xs, ys, zs = np.nonzero(vis)
            if len(xs) == 0: continue
            tex = top if dy > 0 else (bot if dy < 0 else side)
            q = face_quads(xs, ys, zs, d, rect(tex), OP, shp == 'cube' or shp == 'leaf', water=shp == 'water')
            if tint is not None:
                t = np.repeat(tint[xs, ys, zs], 4, axis=0)
                q = (q[0], q[1], q[2], q[3] * t)
            groups[g].append(q)
    meta = {'groups': [], 'size': [X, Y, Z]}
    if extra: meta.update(extra)
    blob = bytearray()
    for gname, parts in groups.items():
        if not parts: continue
        pos = np.concatenate([p[0] for p in parts]); nrm = np.concatenate([p[1] for p in parts])
        uv = np.concatenate([p[2] for p in parts]); col = np.concatenate([p[3] for p in parts])
        n = len(pos) // 4
        base = (np.arange(n, dtype=np.uint32) * 4)[:, None]
        idx = (base + np.array([0, 1, 2, 0, 2, 3], np.uint32)[None, :]).reshape(-1)
        ent = {'name': gname}
        for key, arr in (('position', pos), ('normal', nrm), ('uv', uv), ('color', col)):
            a = arr.astype(np.float32).tobytes(); ent[key] = [len(blob), a.__len__() // 4]; blob += a
        a = idx.tobytes(); ent['index'] = [len(blob), len(idx)]; blob += a
        meta['groups'].append(ent)
        print(gname, n, 'quads')
    os.makedirs(out, exist_ok=True)
    open(os.path.join(out, 'mesh.bin'), 'wb').write(bytes(blob))
    json.dump(meta, open(os.path.join(out, 'mesh.json'), 'w'))

# 面ごとの 4 隅（法線の向きに見て反時計回り）。u, v は面の中の 2 方向
FACE = {
    (1, 0, 0): ([(1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1)], (0, 1, 0), (0, 0, 1)),
    (-1, 0, 0): ([(0, 0, 1), (0, 1, 1), (0, 1, 0), (0, 0, 0)], (0, 1, 0), (0, 0, -1)),
    (0, 1, 0): ([(0, 1, 0), (0, 1, 1), (1, 1, 1), (1, 1, 0)], (0, 0, 1), (1, 0, 0)),
    (0, -1, 0): ([(0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1)], (1, 0, 0), (0, 0, 1)),
    (0, 0, 1): ([(1, 0, 1), (1, 1, 1), (0, 1, 1), (0, 0, 1)], (0, 1, 0), (-1, 0, 0)),
    (0, 0, -1): ([(0, 0, 0), (0, 1, 0), (1, 1, 0), (1, 0, 0)], (0, 1, 0), (1, 0, 0)),
}

def face_quads(xs, ys, zs, d, r, OP, ao, water=False):
    corners, _, _ = FACE[d]
    n = len(xs)
    pos = np.zeros((n, 4, 3), np.float32); col = np.zeros((n, 4, 3), np.float32); uv = np.zeros((n, 4, 2), np.float32)
    base = np.stack([xs, ys, zs], 1).astype(np.float32)
    shade = SHADE[d]
    u0, v0, u1, v1 = r
    # 面の UV：横の面は縦を v に（上が上）
    for i, c in enumerate(corners):
        pos[:, i] = base + np.array(c, np.float32)
        if water: pos[:, i, 1] -= 0.12
        cc = np.array(c)
        if d[1] != 0: a, b = cc[0], cc[2]
        elif d[0] != 0: a, b = (cc[2] if d[0] > 0 else 1 - cc[2]), cc[1]
        else: a, b = (1 - cc[0] if d[2] > 0 else cc[0]), cc[1]
        uv[:, i] = (u0 + (u1 - u0) * a, v0 + (v1 - v0) * b)
        # AO：面の外側の 3 マス（2 つの横と角）
        if ao:
            off = [ci * 2 - 1 for ci in c]   # 隅の向き（-1 / +1）
            t = [0, 0, 0]
            s = []
            axes = [k for k in range(3) if d[k] == 0]
            p = [xs + 1 + d[0], ys + 1 + d[1], zs + 1 + d[2]]
            def at(dd):
                q = [p[k] + dd[k] for k in range(3)]
                return OP[q[0], q[1], q[2]]
            e1 = [0, 0, 0]; e1[axes[0]] = off[axes[0]]
            e2 = [0, 0, 0]; e2[axes[1]] = off[axes[1]]
            e3 = [0, 0, 0]; e3[axes[0]] = off[axes[0]]; e3[axes[1]] = off[axes[1]]
            s1, s2, s3 = at(e1), at(e2), at(e3)
            occ = np.where(s1 & s2, 3, s1.astype(int) + s2.astype(int) + s3.astype(int))
            f = 1.0 - occ * 0.2
        else:
            f = np.ones(n)
        col[:, i] = (f * shade)[:, None]
    nrm = np.broadcast_to(np.array(d, np.float32), (n, 4, 3))
    return pos.reshape(-1, 3), nrm.reshape(-1, 3).copy(), uv.reshape(-1, 2), col.reshape(-1, 3)

def cross_quads(xs, ys, zs, r):
    n = len(xs)
    base = np.stack([xs, ys, zs], 1).astype(np.float32)
    # ずらし（同じ並びに見えないように）
    jit = ((xs * 73 + zs * 151 + ys * 37) % 7 / 7.0 - 0.5).astype(np.float32) * 0.3
    u0, v0, u1, v1 = r
    quads = []
    for (ax, az, bx, bz) in ((0.15, 0.15, 0.85, 0.85), (0.15, 0.85, 0.85, 0.15)):
        for flip in (0, 1):
            pts = [(ax, 0, az), (ax, 1, az), (bx, 1, bz), (bx, 0, bz)]
            if flip: pts = pts[::-1]
            pos = np.zeros((n, 4, 3), np.float32); uv = np.zeros((n, 4, 2), np.float32)
            for i, pt in enumerate(pts):
                pos[:, i] = base + np.array(pt, np.float32); pos[:, i, 0] += jit; pos[:, i, 2] -= jit
                a = 0 if pt[0] == ax else 1
                uv[:, i] = (u0 + (u1 - u0) * a, v0 + (v1 - v0) * pt[1])
            quads.append((pos, uv))
    pos = np.concatenate([q[0] for q in quads], 0); uv = np.concatenate([q[1] for q in quads], 0)
    m = len(pos)
    col = np.full((m, 4, 3), 0.9, np.float32)
    nrm = np.zeros((m, 4, 3), np.float32); nrm[..., 1] = 1
    return pos.reshape(-1, 3), nrm.reshape(-1, 3), uv.reshape(-1, 2), col.reshape(-1, 3)
