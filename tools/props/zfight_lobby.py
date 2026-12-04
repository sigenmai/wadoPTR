"""拠点に置いた小物の面が、ブロックの面や、ほかの小物の面と同じ所に重なっていないか調べて直す（z ファイティング）。

python3 tools/props/zfight_lobby.py Assets/BlockWorld/Lobby/lobby.json Assets/BlockWorld/Models/Props/props.json
  同じ向きの面が同じ平面で重なっている所を出す（逆向きは、くっついた面で小物の中に隠れるので出さない）。
nudge(lob, pdata)：大きい小物から順に置き、重なる小物は 2mm ずつ面の外へずらす（export_unity.py が使う）。
"""
import json, os, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from zfight import _basis, _sat, EPS


def rot_xz(x, z, rot):
    for _ in range(rot % 4): x, z = z, -x
    return x, z


class Lobby:
    def __init__(self, lob, pdata):
        self.lob, self.pdata = lob, pdata
        X, Y, Z = self.size = lob['size']
        flat = np.zeros(X * Y * Z, np.uint8); pos = 0; r = lob['rle']
        for k in range(0, len(r), 2): flat[pos:pos + r[k + 1]] = r[k]; pos += r[k + 1]
        self.a = flat.reshape(Y, Z, X).transpose(2, 0, 1)
        self.local = {}   # モデル → [(点, 法線)]（置き場所の回転ごと）

    def solid(self, x, y, z):
        X, Y, Z = self.size
        if x < 0 or y < 0 or z < 0 or x >= X or y >= Y or z >= Z: return False
        b = self.a[x, y, z]
        if b == 0: return False
        info = self.lob['blocks'].get(self.lob['names'][b], {})
        return isinstance(info, dict) and info.get('shape', 'cube') == 'cube' and not info.get('cutout')

    def faces(self, p, off=(0.0, 0.0, 0.0)):
        """置き場所 p（[モデル, x, y, z, 回り]）の面：[(点, 法線)]。軸に沿った面だけ（斜めの面は調べない）。"""
        model, px, py, pz, rot = p
        key = (model, rot)
        if key not in self.local:
            out = []
            for q in self.pdata[model]['quads']:
                nx, nz = rot_xz(q['n'][0], q['n'][2], rot)
                n = np.array([nx, q['n'][1], nz], float)
                if np.max(np.abs(n)) < 0.999: continue
                pts = []
                for (x, y, z) in q['p']:
                    rx, rz = rot_xz(x, z, rot); pts.append([rx, y, rz])
                out.append((np.array(pts), n))
            self.local[key] = out
        o = np.array([px + off[0], py + off[1], pz + off[2]])
        return [(pts + o, n) for pts, n in self.local[key]]

    def block_hits(self, fs):
        out = []
        for p, n in fs:
            ax = int(np.argmax(np.abs(n))); c = p[0][ax]
            if abs(c - round(c)) > 1e-4: continue
            s = 1 if n[ax] > 0 else -1
            lo, hi = p.min(0), p.max(0)
            others = [i for i in range(3) if i != ax]
            for t0 in (0.15, 0.5, 0.85):
                hit = False
                for t1 in (0.15, 0.5, 0.85):
                    q = np.zeros(3); q[ax] = c
                    q[others[0]] = lo[others[0]] + (hi[others[0]] - lo[others[0]]) * t0
                    q[others[1]] = lo[others[1]] + (hi[others[1]] - lo[others[1]]) * t1
                    cin = [int(np.floor(v)) for v in q]; cin[ax] = int(round(c)) - (1 if s > 0 else 0)
                    cout = list(cin); cout[ax] += s
                    if self.solid(*cin) and not self.solid(*cout): hit = True; break
                if hit: out.append(n); break
        return out

    @staticmethod
    def prop_hits(fs, others):
        out = []
        for p, n in fs:
            ax = int(np.argmax(np.abs(n))); c = p[0][ax]
            lo, hi = p.min(0), p.max(0)
            for q, n2 in others:
                if float(n @ n2) < 0.999 or abs(q[0][ax] - c) > 2e-5: continue   # 同じ向き・同じ平面
                if (np.minimum(hi, q.max(0)) - np.maximum(lo, q.min(0)) < -1e-6).any(): continue
                u, v = _basis(n)
                if _sat(np.stack([p @ u, p @ v], 1), np.stack([q @ u, q @ v], 1)): out.append(n); break
        return out


def _box(fs):
    pts = np.concatenate([p for p, n in fs]) if fs else np.zeros((1, 3))
    return pts.min(0), pts.max(0)


def nudge(lob, pdata, verbose=True):
    """重なった置き場所を面の外へずらす（lob['props'] をその場で直す）。ずらした数を返す。"""
    L = Lobby(lob, pdata)
    props = lob.get('props', [])
    order = sorted(range(len(props)), key=lambda i: (-len(pdata[props[i][0]]['quads']), i))
    placed = []   # (箱の下, 箱の上, 面)
    moved = 0

    def near(lo, hi):
        out = []
        for plo, phi, pf in placed:
            if (np.minimum(hi, phi) - np.maximum(lo, plo) >= -0.01).all(): out += pf
        return out

    def conflicts(i, off):
        fs = L.faces(props[i], off)
        lo, hi = _box(fs)
        return L.block_hits(fs) + L.prop_hits(fs, near(lo, hi)), fs

    for i in order:
        hits, fs = conflicts(i, (0.0, 0.0, 0.0))
        if hits:
            dirs = []
            axes = [np.array(v, float) for v in ((1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, 1, 0), (0, -1, 0))]
            for v in hits + axes:   # 重なった面の向き → だめなら 6 方向（並んだ仕切りは横へずらすと直る）
                if not any(np.allclose(v, w) for w in dirs): dirs.append(v)
            best = None
            for dvec in dirs:
                for m in range(1, 26):
                    off = tuple(float(x) for x in dvec * EPS * m)
                    h2, f2 = conflicts(i, off)
                    if not h2:
                        if best is None or m < best[0]: best = (m, off, f2)
                        break
            if best is not None:
                m, off, fs = best
                for k in range(3): props[i][1 + k] = round(props[i][1 + k] + off[k], 4)
                moved += 1
        lo, hi = _box(fs)
        placed.append((lo, hi, fs))
    if verbose:
        left = report(lob, pdata, quiet=True)
        print('拠点の小物の重なり：ずらした %d か所、残り %d' % (moved, left))
    return moved


def report(lob, pdata, quiet=False):
    """今の置き方での重なりの数（全部の組を調べる）。"""
    L = Lobby(lob, pdata)
    props = lob.get('props', [])
    allf = [L.faces(p) for p in props]
    boxes = [_box(f) for f in allf]
    n = 0
    for i in range(len(props)):
        bad = L.block_hits(allf[i])
        others = []
        for j in range(len(props)):
            if j == i: continue
            if (np.minimum(boxes[i][1], boxes[j][1]) - np.maximum(boxes[i][0], boxes[j][0]) >= -0.01).all(): others += allf[j]
        bad += L.prop_hits(allf[i], others)
        if bad:
            n += 1
            if not quiet: print('  重なり', props[i])
    return n


def main():
    lob = json.load(open(sys.argv[1])); pdata = json.load(open(sys.argv[2]))
    print('重なっている置き場所:', report(lob, pdata))


if __name__ == '__main__':
    main()
