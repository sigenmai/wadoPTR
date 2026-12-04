"""lobby.json をメッシュにする（確認画像用。Unity では LobbyBuilder.cs が同じことをする）。

python3 tools/lobby/mesh_lobby.py <lobby.json> <atlas.json> <出力フォルダ>
  mesh.bin / mesh.json … three.js 用（不透明と切り抜きの 2 組。位置・法線・UV・頂点色・添字）
立方体は見えている面だけ、角の暗がり（アンビエントオクルージョン）を頂点色に焼く。
"""
import json, os, struct, sys
import numpy as np

SHADE = {0: 0.86, 1: 0.86, 2: 1.0, 3: 0.62, 4: 0.76, 5: 0.76}   # +X -X +Y -Y +Z -Z
DIRS = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]
CORNER_BITS = [0x9BD, 0x2D0, 0x4FE, 0x129, 0xBD9, 0x0B4]           # MineMesher.CornerBits と同じ


def corner(d, c):
    b = CORNER_BITS[d]; sh = 9 - c * 3
    return ((b >> (sh + 2)) & 1, (b >> (sh + 1)) & 1, (b >> sh) & 1)


class Buf:
    def __init__(self):
        self.p, self.n, self.uv, self.c, self.i = [], [], [], [], []
        self.count = 0

    def quad(self, pts, nrm, uvs, cols, flip=False):
        b = self.count
        self.p += pts; self.n += [nrm] * 4; self.uv += uvs; self.c += cols
        self.i += ([b, b + 1, b + 3, b + 1, b + 2, b + 3] if flip else [b, b + 1, b + 2, b, b + 2, b + 3])
        self.count += 4


def rot_xz(x, z, rot):
    for _ in range(rot % 4):
        x, z = z, -x
    return x, z


def main():
    lob = json.load(open(sys.argv[1])); atl = json.load(open(sys.argv[2])); out = sys.argv[3]
    os.makedirs(out, exist_ok=True)
    X, Y, Z = lob['size']; names = lob['names']; blocks = lob['blocks']; cols = atl['cols']
    tint = lob.get('tint', {})
    flat = np.zeros(X * Y * Z, np.uint8); pos = 0
    rle = lob['rle']
    for k in range(0, len(rle), 2):
        flat[pos:pos + rle[k + 1]] = rle[k]; pos += rle[k + 1]
    a = flat.reshape(Y, Z, X).transpose(2, 0, 1)   # a[x, y, z]

    def tile_rect(name):
        c, r = atl['tiles'][name]; s = 1.0 / cols; e = 0.0005
        return c * s + e, 1 - (r + 1) * s + e, (c + 1) * s - e, 1 - r * s - e   # u0 v0 u1 v1

    nb = len(names)
    full = np.zeros(nb, bool); cube = np.zeros(nb, bool)
    for i, n in enumerate(names):
        if n == 'air': continue
        b = blocks[n]
        cube[i] = b['shape'] == 'cube'
        full[i] = cube[i] and not b['cutout']
    F = full[a]
    Fp = np.pad(F, 1, constant_values=True)
    opq, cut = Buf(), Buf()

    # ---- 立方体 ----
    for d, (dx, dy, dz) in enumerate(DIRS):
        nbr = Fp[1 + dx:1 + dx + X, 1 + dy:1 + dy + Y, 1 + dz:1 + dz + Z]
        face = cube[a] & ~nbr
        xs, ys, zs = np.nonzero(face)
        axis = [i for i in range(3) if (dx, dy, dz)[i] != 0][0]
        tang = [i for i in range(3) if i != axis]
        key = 'top' if d == 2 else 'bottom' if d == 3 else 'side'
        for x, y, z in zip(xs.tolist(), ys.tolist(), zs.tolist()):
            b = blocks[names[a[x, y, z]]]
            u0, v0, u1, v1 = tile_rect(b[key])
            pts, aos = [], []
            for c in range(4):
                cc = corner(d, c)
                pts.append([x + cc[0], y + cc[1], z + cc[2]])
                s = [0, 0, 0]
                for t in tang: s[t] = cc[t] * 2 - 1
                base = (x + dx + 1, y + dy + 1, z + dz + 1)
                def solid(o):
                    return Fp[base[0] + o[0], base[1] + o[1], base[2] + o[2]]
                e1 = [0, 0, 0]; e1[tang[0]] = s[tang[0]]
                e2 = [0, 0, 0]; e2[tang[1]] = s[tang[1]]
                s1, s2, cr = solid(e1), solid(e2), solid([e1[i] + e2[i] for i in range(3)])
                ao = 0 if (s1 and s2) else 3 - (int(s1) + int(s2) + int(cr))
                aos.append(ao)
            sh = SHADE[d]
            tn = tint.get(names[a[x, y, z]], (1, 1, 1))
            colsv = [[sh * (0.42, 0.62, 0.8, 1.0)[o] * tn[k] for k in range(3)] for o in aos]
            uvs = [[u0, v0], [u0, v1], [u1, v1], [u1, v0]]
            opq.quad(pts, [dx, dy, dz], uvs, colsv, flip=(aos[0] + aos[2] < aos[1] + aos[3]))

    # ---- 形のあるもの ----
    others = np.nonzero(~cube[a] & (a > 0))
    for x, y, z in zip(*[v.tolist() for v in others]):
        b = blocks[names[a[x, y, z]]]
        buf = cut if b['cutout'] else opq
        if b['shape'] == 'cross':
            u0, v0, u1, v1 = tile_rect(b['tex'])
            for (p0, p1) in (((0, 0), (1, 1)), ((1, 0), (0, 1))):
                A = [x + p0[0], y, z + p0[1]]; B = [x + p1[0], y, z + p1[1]]
                pts = [A, [A[0], y + 1, A[2]], [B[0], y + 1, B[2]], B]
                uvs = [[u0, v0], [u0, v1], [u1, v1], [u1, v0]]
                n = [p1[1] - p0[1], 0, -(p1[0] - p0[0])]
                buf.quad(pts, n, uvs, [[0.9] * 3] * 4)
                buf.quad(pts[::-1], [-n[0], 0, -n[2]], uvs[::-1], [[0.9] * 3] * 4)
            continue
        for bx in b['boxes']:
            x0, y0, z0, x1, y1, z1 = [v / 16 for v in bx[:6]]
            texs = {'top': bx[6], 'side': bx[7], 'bottom': bx[8]}
            lo, hi = (x0, y0, z0), (x1, y1, z1)
            for d, (dx, dy, dz) in enumerate(DIRS):
                key = 'top' if d == 2 else 'bottom' if d == 3 else 'side'
                tu0, tv0, tu1, tv1 = tile_rect(texs[key])
                pts, uvs = [], []
                for c in range(4):
                    cc = corner(d, c)
                    p = [lo[i] + cc[i] * (hi[i] - lo[i]) for i in range(3)]
                    pts.append([x + p[0], y + p[1], z + p[2]])
                    if d in (2, 3):
                        uu, vv = (p[2], p[0]) if b.get('top_rot') else (p[0], p[2])
                    elif d in (0, 1):
                        uu, vv = p[2], p[1]
                    else:
                        uu, vv = p[0], p[1]
                    uvs.append([tu0 + uu * (tu1 - tu0), tv0 + vv * (tv1 - tv0)])
                buf.quad(pts, [dx, dy, dz], uvs, [[SHADE[d]] * 3] * 4)

    # ---- 専用モデル（tools/props）：置いた向きに回して、モデルごとの組にまとめる ----
    props_dir = os.environ.get('PROPS_DIR') or os.path.join(os.path.dirname(sys.argv[1]), '..', 'Models', 'Props')
    pdata = json.load(open(os.path.join(props_dir, 'props.json')))
    pbufs = {}
    for (model, px, py, pz, rot) in lob.get('props', []):
        buf = pbufs.setdefault(model, Buf())
        for q in pdata[model]['quads']:
            pts = []
            for (x, y, z) in q['p']:
                rx, rz = rot_xz(x, z, rot); pts.append([px + rx, py + y, pz + rz])
            nx, nz = rot_xz(q['n'][0], q['n'][2], rot); ny = q['n'][1]
            k = 1.0   # 面の明るさはテクスチャに描き込み済み（kit.py の FACE_K）
            buf.quad(pts, [nx, ny, nz], q['uv'], [[k] * 3] * 4)

    meta = {'groups': []}
    with open(os.path.join(out, 'mesh.bin'), 'wb') as f:
        off = 0
        for name, buf in [('opaque', opq), ('cutout', cut)] + [('prop:' + m, pb) for m, pb in sorted(pbufs.items())]:
            g = {'name': name}
            if name.startswith('prop:'): g['texture'] = pdata[name[5:]]['texture']; g['emission'] = pdata[name[5:]]['emission']
            for key, arr, typ in (('position', buf.p, 'f'), ('normal', buf.n, 'f'), ('uv', buf.uv, 'f'),
                                  ('color', buf.c, 'f'), ('index', buf.i, 'I')):
                data = np.array(arr, np.float32 if typ == 'f' else np.uint32).reshape(-1)
                f.write(data.tobytes())
                g[key] = [off, int(data.size)]; off += data.nbytes
            meta['groups'].append(g)
    meta['lights'] = lob['lights']; meta['spots'] = lob.get('spots', []); meta['locations'] = lob['locations']; meta['env'] = lob.get('env', 'lobby'); meta['size'] = lob['size']; meta['ambient'] = lob.get('ambient', 0)
    meta['panels'] = lob.get('panels', [])   # 確認用の看板の絵（tools/ui/shop_preview.py）
    json.dump(meta, open(os.path.join(out, 'mesh.json'), 'w'), ensure_ascii=False)
    print('quads opaque', opq.count // 4, 'cutout', cut.count // 4, 'props', sum(b.count for b in pbufs.values()) // 4)


if __name__ == '__main__':
    main()
