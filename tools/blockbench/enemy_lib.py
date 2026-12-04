"""ブロック調の敵モデルを Python で組み、Blockbench の .bbmodel・テクスチャ・確認画像を書き出す道具。

単位は Blockbench と同じ（16 = 1 ブロック = Unity で 1m）。前は北（-Z）。
テクスチャは box UV（Blockbench の Minecraft 方式の展開）で、立方体ごとの領域を詰めて 1 枚に並べ、
材質（石・苔・結晶など）ごとにドット絵を描く。結晶など光る所は別の発光マップ（*_emission.png）にも描く。
"""
import base64, io, json, math, uuid
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

NS = uuid.UUID('6b1e5f2a-7f0c-4c55-9a51-0d6c3b9e2a10')

def uid(*parts):
    return str(uuid.uuid5(NS, '/'.join(str(p) for p in parts)))

def hexc(h):
    h = h.lstrip('#'); return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], np.float64)

# ---- 共通の 3 色（暗い石の灰色 ＋ 黄緑の苔 ＋ 紫の光）----
STONE = [hexc(c) for c in ('#2b2f3b', '#3a3f4d', '#4a5060', '#5c6273', '#717889', '#888fa0')]
MOSS = [hexc(c) for c in ('#2d4f35', '#3b6a3a', '#4f8a35', '#6aa832', '#86c23a', '#a6da4e')]
CRYSTAL = [hexc(c) for c in ('#1a0626', '#6a0ca8', '#a10ee6', '#d21eff', '#ec5cff', '#ffa8ff')]   # 彩度を高く（白に寄せない）
EMBER = [hexc(c) for c in ('#2a0a02', '#8c2400', '#e84800', '#ff7000', '#ffa600', '#ffd84a')]
BURNT = [hexc(c) for c in ('#2a1410', '#4a1f15', '#6b2f1f', '#8f4027', '#b5562d', '#d0743a')]
SOCKET = [hexc(c) for c in ('#0b0810', '#150f1c', '#21182b')]
CYAN = [hexc(c) for c in ('#06222e', '#0a5a7a', '#0e94b8', '#1ec8e8', '#6ae8ff', '#c8faff')]   # 侵食の光る筋
LAVAROCK = [hexc(c) for c in ('#1e1a1d', '#2a2428', '#383035', '#463c42', '#574b52', '#6a5c64')]


class Cube:
    def __init__(self, name, frm, to, mat='stone', rot=None, faces_moss=None):
        """mat: stone / stone_dark / stone_light / moss（垂れる苔、下は透ける）/ crystal / ember / burnt / lavarock / wing
        rot: (axis 'x'|'y'|'z', 角度, origin) — 1 軸回転、または ('xyz', (rx, ry, rz), origin) — 好きな角度の 3 軸回転（斜めの部品）"""
        self.name, self.frm, self.to, self.mat, self.rot = name, list(frm), list(to), mat, rot
        self.size = [max(1, int(round(self.to[i] - self.frm[i]))) for i in range(3)]
        self.uv = None


class Group:
    def __init__(self, name, origin, children):
        self.name, self.origin, self.children = name, list(origin), children


def all_cubes(node):
    if isinstance(node, Cube):
        yield node
    else:
        for c in node.children:
            yield from all_cubes(c)


def all_groups(node):
    if isinstance(node, Group):
        yield node
        for c in node.children:
            yield from all_groups(c)


# ---------------------------------------------------------------------------
# box UV
# ---------------------------------------------------------------------------

def box_faces(u, v, w, h, d):
    """Blockbench の box UV と同じ面ごとの UV [u0, v0, u1, v1]。"""
    return {
        'east': [u, v + d, u + d, v + d + h],
        'north': [u + d, v + d, u + d + w, v + d + h],
        'west': [u + d + w, v + d, u + 2 * d + w, v + d + h],
        'south': [u + 2 * d + w, v + d, u + 2 * d + 2 * w, v + d + h],
        'up': [u + d + w, v + d, u + d, v],
        'down': [u + d + 2 * w, v, u + d + w, v + d],
    }


def pack(cubes):
    """立方体ごとの展開（幅 2d+2w、高さ d+h）を棚詰めで並べる。テクスチャの大きさ（2 の累乗）を返す。"""
    items = sorted(cubes, key=lambda c: -(c.size[2] + c.size[1]))
    for W in (32, 64, 128, 256, 512, 1024):
        x = y = row = 0
        ok = True
        for c in items:
            w, h, d = c.size[0], c.size[1], c.size[2]
            bw, bh = max(1, 2 * d + 2 * w), max(1, d + h)
            if bw > W: ok = False; break
            if x + bw > W: x = 0; y += row; row = 0
            c.uv = (x, y); x += bw; row = max(row, bh)
        H = y + row
        if ok and H <= W:
            Hp = 16
            while Hp < H: Hp *= 2
            return W, max(Hp, W // 2 if H <= W // 2 else W)
    raise ValueError('テクスチャに入りきらない')


# ---------------------------------------------------------------------------
# 描く
# ---------------------------------------------------------------------------

def shade_noise(rng, w, h, levels, lo=0, hi=None, blob=0.55):
    hi = levels - 1 if hi is None else hi
    base = rng.random((h, w))
    # まとまった斑（2x2 のかたまり）を混ぜる
    coarse = rng.random(((h + 1) // 2 + 1, (w + 1) // 2 + 1))
    coarse = np.kron(coarse, np.ones((2, 2)))[:h, :w]
    v = base * (1 - blob) + coarse * blob
    idx = lo + np.floor(v * (hi - lo + 1)).astype(int)
    return np.clip(idx, lo, hi)


def paint_cube(c, rgb, alpha, emis, rng):
    w, h, d = c.size
    u, v = c.uv
    faces = box_faces(u, v, w, h, d)
    def region(f):
        a, b, cc, dd = faces[f]
        x0, x1 = sorted((a, cc)); y0, y1 = sorted((b, dd))
        return x0, y0, x1 - x0, y1 - y0
    for f in ('east', 'north', 'west', 'south', 'up', 'down'):
        x0, y0, fw, fh = region(f)
        if fw <= 0 or fh <= 0: continue
        side = f not in ('up', 'down')
        m = c.mat
        if m.startswith('stone') or m in ('lavarock', 'wing'):
            pal = LAVAROCK if m == 'lavarock' else STONE
            lo, hi = {'stone': (1, 4), 'stone_dark': (0, 3), 'stone_light': (2, 5), 'lavarock': (0, 4), 'wing': (2, 5)}[m]
            idx = shade_noise(rng, fw, fh, 6, lo, hi)
            if side and fh >= 3:            # 上は少し明るく、下は暗く（形が読める）
                idx[0, :] = np.minimum(idx[0, :] + 1, 5)
                idx[-1, :] = np.maximum(idx[-1, :] - 1, 0)
            for _ in range(max(1, fw * fh // 24)):   # 明るい欠け
                yy, xx = rng.integers(0, fh), rng.integers(0, fw); idx[yy, xx] = min(hi + 1, 5)
            rgb[y0:y0 + fh, x0:x0 + fw] = np.array(pal)[idx]
            alpha[y0:y0 + fh, x0:x0 + fw] = 255
            if m == 'lavarock':             # 溶岩のひび（光る）
                for _ in range(max(1, fw * fh // 30)):
                    yy, xx = rng.integers(0, fh), rng.integers(0, fw)
                    for k in range(int(rng.integers(2, 5))):
                        py, px = yy + (k if rng.random() < .5 else 0), xx + k // 2
                        if py < fh and px < fw:
                            col = EMBER[3 if k else 4]
                            rgb[y0 + py, x0 + px] = col; emis[y0 + py, x0 + px] = col
            if m == 'wing':                 # 羽の紫の点
                for _ in range(max(1, fw * fh // 40)):
                    yy, xx = rng.integers(0, fh), rng.integers(0, fw)
                    rgb[y0 + yy, x0 + xx] = CRYSTAL[3]; emis[y0 + yy, x0 + xx] = CRYSTAL[3]
        elif m in ('moss', 'burnt'):
            pal = MOSS if m == 'moss' else BURNT
            if not side:
                idx = shade_noise(rng, fw, fh, 6, 2, 5)
                rgb[y0:y0 + fh, x0:x0 + fw] = np.array(pal)[idx]
                alpha[y0:y0 + fh, x0:x0 + fw] = 255 if f == 'up' else 0
            else:
                # 垂れる苔：列ごとに長さがちがう。下ほど暗い緑。垂れの下は透ける
                lens = np.clip((fh * (0.3 + 0.7 * rng.random(fw) ** 0.6)).astype(int), 1, fh)   # 長めに垂らす
                # となりと似た長さにして、房に見せる
                for i in range(1, fw):
                    if rng.random() < 0.55: lens[i] = max(1, min(fh, lens[i - 1] + int(rng.integers(-1, 2))))
                for xx in range(fw):
                    L = lens[xx]
                    for yy in range(L):
                        t = yy / max(1, fh - 1)
                        k = int(round(5 - t * 4.2 + rng.uniform(-0.7, 0.7)))
                        k = int(np.clip(k, 0, 5))
                        if yy == L - 1 and L > 1: k = max(0, k - 1)
                        rgb[y0 + yy, x0 + xx] = pal[k]; alpha[y0 + yy, x0 + xx] = 255
        elif m in ('crystal', 'ember', 'vein'):
            pal = CRYSTAL if m == 'crystal' else EMBER if m == 'ember' else CYAN
            small = fw <= 2 or fh <= 2
            for yy in range(fh):
                for xx in range(fw):
                    if small:
                        k = 4 if (xx == 0 and yy == 0) else 3
                    elif not side:
                        k = (4 if f == 'up' else 1)
                        if f == 'up' and abs(xx - (fw - 1) / 2) < 1 and abs(yy - (fh - 1) / 2) < 1: k = 5   # 先端の光
                    else:
                        t = yy / max(1, fh - 1)                       # 0 = 先（上）、1 = 根元
                        k = 4 - t * 2.6                               # 先ほど明るい
                        split = fw * 0.42
                        if xx < split: k += 0.8                       # 光の当たる面（左）
                        if abs((fw - 1 - xx) - yy * fw / max(1, fh) * 0.9) < 0.6 and yy < fh - 1: k -= 1.2   # 斜めの面の境
                        if xx == 0 and t < 0.6: k = 5                 # 左の稜線の光
                        if yy == fh - 1: k = 0.6                      # 根元は暗く沈む
                        k = int(np.clip(round(k + rng.uniform(-0.25, 0.25)), 0, 5))
                    rgb[y0 + yy, x0 + xx] = pal[k]; alpha[y0 + yy, x0 + xx] = 255
                    if k > 0: emis[y0 + yy, x0 + xx] = pal[k]
            if side and not small and fw * fh >= 9:                   # 中のきらめき
                for _ in range(1 + fw * fh // 30):
                    yy, xx = int(rng.integers(0, fh - 1)), int(rng.integers(1, fw))
                    rgb[y0 + yy, x0 + xx] = pal[5]; emis[y0 + yy, x0 + xx] = pal[5]
        elif m == 'chain' or m.split('_')[0] in RICH:
            pal, idx = paint_chain(fw, fh) if m == 'chain' else paint_rich(m, f, side, fw, fh, rng)
            for yy in range(fh):
                for xx in range(fw):
                    k = idx[yy, xx]
                    if k == -1: continue
                    col = np.array([150, 70, 40]) if k == -2 else pal[int(np.clip(k, 0, len(pal) - 1))]
                    rgb[y0 + yy, x0 + xx] = col; alpha[y0 + yy, x0 + xx] = 255
        elif m == 'eye':
            # 光る目（兜の細いすき間の紫）：芯ほど明るい
            for yy in range(fh):
                for xx in range(fw):
                    k = 5 if (0 < xx < fw - 1 and fh <= 2) else 4 if fh <= 2 else (5 if abs(yy - (fh - 1) / 2) < 0.6 else 3)
                    rgb[y0 + yy, x0 + xx] = CRYSTAL[k]; alpha[y0 + yy, x0 + xx] = 255; emis[y0 + yy, x0 + xx] = CRYSTAL[k]
        elif m == 'socket':
            # 結晶の台座：黒に近い紫。中心にかすかな光
            idx = shade_noise(rng, fw, fh, 3, 0, 2)
            rgb[y0:y0 + fh, x0:x0 + fw] = np.array(SOCKET)[idx]; alpha[y0:y0 + fh, x0:x0 + fw] = 255
            for _ in range(max(1, fw * fh // 12)):
                yy, xx = rng.integers(0, fh), rng.integers(0, fw)
                rgb[y0 + yy, x0 + xx] = CRYSTAL[1]; emis[y0 + yy, x0 + xx] = CRYSTAL[1]


# ---- リッチな質感（ハンター）：鎧・布・毛皮・革・鉄・木・骨・金・鎖・光る目 ----
RICH = {
    'armor': [hexc(c) for c in ('#232a36', '#2e3848', '#3e4a5e', '#536178', '#6a7a92', '#8a9ab0', '#b4c2d4')],
    'cloth': [hexc(c) for c in ('#0e1a14', '#14261c', '#1c3626', '#264a32', '#326040', '#427a50')],
    'fur': [hexc(c) for c in ('#241e1a', '#352c26', '#4a3e34', '#5e5044', '#746454')],
    'leather': [hexc(c) for c in ('#2a180e', '#3e2414', '#56341e', '#6e4528', '#8a5a34')],
    'iron': [hexc(c) for c in ('#1a1a1e', '#2a2a30', '#3a3a42', '#4e4e58', '#6a6a74')],
    'wood': [hexc(c) for c in ('#2a1a0e', '#3e2818', '#563822', '#6e4a2c', '#86603a')],
    'bone': [hexc(c) for c in ('#7a6e58', '#a09276', '#c4b694', '#e0d4b4', '#f4ecd4')],
    'gold': [hexc(c) for c in ('#5a3a0a', '#8a6418', '#c8962a', '#e0b040', '#fff0a0')],
    # 灰色がかった青黒い肌（暗い所は寒く、明るい所は少し暖かく）
    # 侵食：深い青緑の黒（まだらの斑）と、色あせた黄色い毛
    'abyss': [hexc(c) for c in ('#060c10', '#0a1a1e', '#102628', '#163434', '#1e4444', '#2a5654')],
    'pale': [hexc(c) for c in ('#3a4436', '#6a7454', '#a0a070', '#c8c48a', '#e6dca4')],
    'skin': [hexc(c) for c in ('#16161e', '#22242e', '#30343f', '#424754', '#575c68', '#706f78', '#8c8890')],
}


def paint_rich(m, f, side, fw, fh, rng):
    """リッチな質感の 1 面（rgb の色の番号、透ける所は -1、光る所は emis で返す）。"""
    base = m.split('_')[0]
    pal = RICH[base]
    n = len(pal)
    shift = -1 if m.endswith('_dark') else 1 if m.endswith('_light') else 0
    idx = np.full((fh, fw), n // 2 + shift, int)
    if base == 'armor':
        # 板金：ふちの光と影、継ぎ目、角の鋲、使い込んだ傷
        idx = shade_noise(rng, fw, fh, n, 2 + shift, 4 + shift, blob=0.8)
        if fw >= 3 and fh >= 3:
            idx[0, :] = 5 + shift; idx[:, 0] = np.maximum(idx[:, 0], 4 + shift)
            idx[-1, :] = 1 + shift; idx[:, -1] = np.minimum(idx[:, -1], 2 + shift)
            if side and fh >= 8:
                for yy in range(4, fh - 2, 5): idx[yy, 1:-1] = 1 + shift; idx[yy - 1, 1:-1] = np.minimum(idx[yy - 1, 1:-1] + 1, n - 1)
            if fw >= 5 and fh >= 5:
                for (yy, xx) in ((1, 1), (1, fw - 2), (fh - 2, 1), (fh - 2, fw - 2)): idx[yy, xx] = n - 1
        for _ in range(max(0, fw * fh // 40)):
            yy, xx = rng.integers(0, fh), rng.integers(0, fw); idx[yy, xx] = max(0, idx[yy, xx] - 2)
    elif base == 'cloth':
        idx = np.zeros((fh, fw), int)
        for xx in range(fw):
            fold = 3 + shift + (1 if (xx // 2) % 2 == 0 else 0) - (1 if xx % 5 == 4 else 0)
            for yy in range(fh):
                idx[yy, xx] = fold - (1 if yy > fh * 0.7 else 0)
        if side and fh >= 4:
            for xx in range(fw):
                cut = int(rng.integers(0, max(1, min(4, fh // 3))))
                for yy in range(fh - cut, fh): idx[yy, xx] = -1         # すそのぼろぼろ
        if side:
            for _ in range(max(0, fw * fh // 50)):                       # 小さな穴
                yy, xx = rng.integers(1, max(2, fh - 3)), rng.integers(0, fw); idx[yy, xx] = -1
    elif base == 'fur':
        idx = shade_noise(rng, fw, fh, n, 1, 4, blob=0.3)
        for xx in range(fw):
            if xx % 2 == 0: idx[:, xx] = np.maximum(idx[:, xx] - 1, 0)   # 毛の筋
        if side and fh >= 3:
            for xx in range(fw):
                cut = int(rng.integers(0, 3))
                for yy in range(fh - cut, fh): idx[yy, xx] = -1
    elif base == 'leather':
        idx = shade_noise(rng, fw, fh, n, 1 + shift, 3 + shift, blob=0.7)
        if fh >= 4 and side:
            for xx in range(0, fw, 2): idx[1, xx] = 4                      # 縫い目
            for xx in range(1, fw, 2): idx[fh - 2, xx] = 4
    elif base == 'iron':
        idx = shade_noise(rng, fw, fh, n, 1, 3, blob=0.6)
        if fh >= 2: idx[0, :] = 4
        for _ in range(max(0, fw * fh // 20)):
            yy, xx = rng.integers(0, fh), rng.integers(0, fw); idx[yy, xx] = -2   # さび（あとで色を付ける）
    elif base == 'wood':
        idx = np.zeros((fh, fw), int)
        for xx in range(fw): idx[:, xx] = 2 + (1 if xx % 3 == 1 else 0) - (1 if xx % 4 == 3 else 0)
        for _ in range(max(0, fw * fh // 25)):
            yy, xx = rng.integers(0, fh), rng.integers(0, fw); idx[yy, xx] = 0
    elif base == 'bone':
        for yy in range(fh):
            t = yy / max(1, fh - 1)
            idx[yy, :] = int(round(4 - t * 2.5))
            if fh >= 6 and yy % 4 == 2: idx[yy, :] = max(0, idx[yy, 0] - 1)   # 角の節
    elif base == 'skin':
        # 手で描いたような肌：上が明るく下が暗い大きな面、ふちの光、斜めの暗い縞（戦いの化粧）、少しの斑
        for yy in range(fh):
            t = yy / max(1, fh - 1)
            for xx in range(fw):
                k = (4.6 - t * 2.8) if side else (5.2 if f == 'up' else 1.2)
                if side and (xx == 0 or xx == fw - 1): k -= 0.6         # 横のふちは少し暗く（丸みに見える）
                if side and yy == 0: k += 0.8                           # 上のふちの光
                idx[yy, xx] = int(np.clip(round(k + shift), 0, n - 1))
        if side and fw >= 4 and fh >= 6:
            for k in range(fh // 5):
                y = 2 + k * 5 + int(rng.integers(0, 2))
                for xx in range(fw):
                    yy = y + xx // 3
                    if 0 <= yy < fh and (xx + k) % 7 < 4: idx[yy, xx] = max(0, idx[yy, xx] - 2)
        for _ in range(max(0, fw * fh // 60)):
            yy, xx = rng.integers(0, fh), rng.integers(0, fw); idx[yy, xx] = min(n - 1, idx[yy, xx] + 1)
    elif base == 'abyss':
        idx = shade_noise(rng, fw, fh, n, 0 + max(0, shift), 3 + shift, blob=0.45)
        if side and fh >= 3: idx[0, :] = np.minimum(idx[0, :] + 1, n - 1)
    elif base == 'pale':
        idx = shade_noise(rng, fw, fh, n, 1, 4, blob=0.3)
        for xx in range(fw):
            if xx % 2 == 0: idx[:, xx] = np.maximum(idx[:, xx] - 1, 0)
        if side and fh >= 3:
            for xx in range(fw):
                cut = int(rng.integers(0, max(1, fh // 3)))
                for yy in range(fh - cut, fh): idx[yy, xx] = -1             # 毛先のぎざぎざ
    elif base == 'gold':
        idx = shade_noise(rng, fw, fh, n, 2, 3, blob=0.8)
        if fh >= 2: idx[0, :] = 4
        if fw >= 2: idx[:, 0] = np.maximum(idx[:, 0], 3)
        if fh >= 2: idx[-1, :] = 1
    return pal, idx


def paint_chain(fw, fh):
    """鎖の輪（輪の真ん中は透ける）。"""
    pal = RICH['iron']
    idx = np.full((fh, fw), -1, int)
    for yy in range(fh):
        for xx in range(fw):
            edge = xx == 0 or yy == 0 or xx == fw - 1 or yy == fh - 1
            if edge: idx[yy, xx] = 4 if (yy == 0 or xx == 0) else 2
    if fw <= 2 or fh <= 2: idx[:, :] = 3
    return pal, idx


GLOWING = ('crystal', 'ember', 'eye', 'vein')


def spill_light(cubes, rgb, alpha, emis):
    """結晶のまわりの石や苔に、結晶の色の照り返しを描く（光る所が浮かずに周りへなじむ）。"""
    glows = []
    for g in cubes:
        if g.mat in GLOWING:
            col = (EMBER if g.mat == 'ember' else CYAN if g.mat == 'vein' else CRYSTAL)[3]
            glows.append((np.array(g.frm, float), np.array(g.to, float), col, 2.0 + 0.3 * max(g.size)))
    if not glows: return
    for c in cubes:
        if c.mat in GLOWING: continue
        geo = face_geo(c)
        faces = box_faces(c.uv[0], c.uv[1], *c.size)
        for f, (p0, U, V, n) in geo.items():
            u0, v0, u1, v1 = faces[f]
            if u0 == u1 or v0 == v1: continue
            for tx in range(int(min(u0, u1)), int(max(u0, u1))):
                for ty in range(int(min(v0, v1)), int(max(v0, v1))):
                    if alpha[ty, tx] == 0: continue
                    s_ = (tx + 0.5 - u0) / (u1 - u0); t_ = (ty + 0.5 - v0) / (v1 - v0)
                    pos = p0 + s_ * U + t_ * V + n * 0.01
                    w_tot = 0.0; col_tot = np.zeros(3)
                    for lo, hi, col, R in glows:
                        d = np.linalg.norm(np.maximum(np.maximum(lo - pos, 0), pos - hi))
                        w = max(0.0, 1 - d / R) ** 2
                        w_tot += w; col_tot += col * w
                    if w_tot <= 0.01: continue
                    w = min(0.5, w_tot * 0.55); col = col_tot / w_tot
                    rgb[ty, tx] = rgb[ty, tx] * (1 - w) + col * w
                    emis[ty, tx] = np.maximum(emis[ty, tx], col * w * 0.45)


def build_texture(cubes, seed):
    W, H = pack(cubes)
    rgb = np.zeros((H, W, 3)); alpha = np.zeros((H, W), np.uint8); emis = np.zeros((H, W, 3))
    rng = np.random.default_rng(seed)
    for c in cubes:
        paint_cube(c, rgb, alpha, emis, rng)
    spill_light(cubes, rgb, alpha, emis)
    img = np.dstack([np.clip(rgb, 0, 255).astype(np.uint8), alpha])
    em = np.dstack([np.clip(emis, 0, 255).astype(np.uint8), np.full((H, W), 255, np.uint8)])
    return img, em


# ---------------------------------------------------------------------------
# .bbmodel
# ---------------------------------------------------------------------------

def png_b64(arr):
    buf = io.BytesIO(); Image.fromarray(arr, 'RGBA').save(buf, 'PNG')
    return 'data:image/png;base64,' + base64.b64encode(buf.getvalue()).decode()


def write_bbmodel(path, name, root, tex, animations):
    cubes = list(all_cubes(root))
    H, W = tex.shape[:2]
    elements = []
    for c in cubes:
        w, h, d = c.size
        rot = [0, 0, 0]; origin = [(c.frm[i] + c.to[i]) / 2 for i in range(3)]
        if c.rot:
            ax, ang, org = c.rot
            if ax == 'xyz': rot = list(ang)
            else: rot['xyz'.index(ax)] = ang
            origin = list(org)
        faces = {f: {'uv': uvr, 'texture': 0} for f, uvr in box_faces(c.uv[0], c.uv[1], w, h, d).items()}
        elements.append({
            'name': c.name, 'box_uv': True, 'rescale': False, 'locked': False, 'render_order': 'default',
            'allow_mirror_modeling': True, 'from': c.frm, 'to': c.to, 'autouv': 0, 'color': 0,
            'origin': origin, 'rotation': rot, 'uv_offset': list(c.uv), 'faces': faces,
            'type': 'cube', 'uuid': uid(name, 'cube', c.name)})

    def outline(node):
        return {'name': node.name, 'origin': node.origin, 'color': 0, 'uuid': uid(name, 'group', node.name),
                'export': True, 'mirror_uv': False, 'isOpen': True, 'locked': False, 'visibility': True, 'autouv': 0,
                'children': [outline(ch) if isinstance(ch, Group) else uid(name, 'cube', ch.name) for ch in node.children]}

    anims = []
    for a in animations:
        animators = {}
        for gname, chans in a['bones'].items():
            kfs = []
            for channel, keys in chans.items():
                for t, (x, y, z) in keys:
                    kfs.append({'channel': channel, 'data_points': [{'x': x, 'y': y, 'z': z}],
                                'uuid': uid(name, a['name'], gname, channel, t), 'time': t, 'color': -1,
                                'interpolation': a.get('interp', 'linear')})
            animators[uid(name, 'group', gname)] = {'name': gname, 'type': 'bone', 'keyframes': kfs}
        anims.append({'uuid': uid(name, 'anim', a['name']), 'name': a['name'], 'loop': a.get('loop', 'loop'),
                      'override': False, 'length': a['length'], 'snapping': 24, 'selected': False,
                      'anim_time_update': '', 'blend_weight': '', 'start_delay': '', 'loop_delay': '',
                      'animators': animators})

    model = {
        'meta': {'format_version': '4.10', 'model_format': 'free', 'box_uv': True},
        'name': name, 'model_identifier': '', 'visible_box': [1, 1, 0], 'variable_placeholders': '',
        'variable_placeholder_buttons': [], 'timeline_setups': [], 'unhandled_root_fields': {},
        'resolution': {'width': W, 'height': H},
        'elements': elements,
        'outliner': [outline(root)],
        'textures': [{'path': '', 'name': name + '.png', 'folder': '', 'namespace': '', 'id': '0', 'width': W,
                      'height': H, 'uv_width': W, 'uv_height': H, 'particle': False, 'use_as_default': False,
                      'layers_enabled': False, 'sync_to_project': '', 'render_mode': 'default',
                      'render_sides': 'auto', 'frame_time': 1, 'frame_order_type': 'loop', 'frame_order': '',
                      'frame_interpolate': False, 'visible': True, 'internal': True, 'saved': True,
                      'uuid': uid(name, 'tex'), 'source': png_b64(tex)}],
        'animations': anims,
    }
    with open(path, 'w') as f:
        json.dump(model, f, ensure_ascii=False, indent=1)


# ---------------------------------------------------------------------------
# 確認画像（正射影・Z バッファのソフト描画）
# ---------------------------------------------------------------------------

def rot_matrix(ax, deg):
    r = math.radians(deg); c, s = math.cos(r), math.sin(r)
    if ax == 'x': return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])
    if ax == 'y': return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])


def face_geo(c):
    f, T = np.array(c.frm, float), np.array(c.to, float)
    w, h, d = T - f
    g = {
        'north': ((T[0], T[1], f[2]), (-w, 0, 0), (0, -h, 0), (0, 0, -1)),
        'south': ((f[0], T[1], T[2]), (w, 0, 0), (0, -h, 0), (0, 0, 1)),
        'east': ((T[0], T[1], T[2]), (0, 0, -d), (0, -h, 0), (1, 0, 0)),
        'west': ((f[0], T[1], f[2]), (0, 0, d), (0, -h, 0), (-1, 0, 0)),
        'up': ((f[0], T[1], f[2]), (w, 0, 0), (0, 0, d), (0, 1, 0)),
        'down': ((f[0], f[1], T[2]), (w, 0, 0), (0, 0, -d), (0, -1, 0)),
    }
    out = {}
    for k, (p0, U, V, n) in g.items():
        p0, U, V, n = map(lambda a: np.array(a, float), (p0, U, V, n))
        if c.rot:
            ax, ang, org = c.rot
            # 'xyz' なら好きな角度で 3 軸（Blockbench と同じ順：X → Y → Z）
            R = rot_matrix('z', ang[2]) @ rot_matrix('y', ang[1]) @ rot_matrix('x', ang[0]) if ax == 'xyz' else rot_matrix(ax, ang)
            org = np.array(org, float)
            p0 = R @ (p0 - org) + org; U = R @ U; V = R @ V; n = R @ n
        out[k] = (p0, U, V, n)
    return out


def render(cubes, tex, emis, yaw=35, pitch=25, scale=6, size=(520, 560), ref_human=True, bg=(24, 26, 34)):
    """yaw：正面（-Z）から右回りの角度。"""
    W, H = size
    fwd = np.array([math.sin(math.radians(yaw)) * math.cos(math.radians(pitch)) * -1,
                    -math.sin(math.radians(pitch)),
                    math.cos(math.radians(yaw)) * math.cos(math.radians(pitch))])
    # カメラは前（-Z）寄りから原点を見る：fwd は +Z 向き寄り
    fwd = fwd / np.linalg.norm(fwd)
    right = np.cross(fwd, [0, 1, 0]); right /= np.linalg.norm(right)
    up = np.cross(right, fwd)
    L = np.array([-0.45, 0.85, -0.55]); L /= np.linalg.norm(L)
    # 全体の大きさから中心を決める
    pts = []
    for c in cubes:
        for (p0, U, V, n) in face_geo(c).values():
            for q in (p0, p0 + U, p0 + V, p0 + U + V): pts.append(q)
    pts = np.array(pts)
    sx, sy = pts @ right, pts @ up
    cxs, cys = (sx.min() + sx.max()) / 2, (sy.min() + sy.max()) / 2
    ox, oy = W / 2 - cxs * scale, H / 2 + cys * scale + 10
    color = np.zeros((H, W, 3)); color[:] = bg
    # 背景：下にいくほど少し明るい洞窟の床
    for yy in range(H): color[yy] = np.array(bg) * (0.85 + 0.3 * yy / H)
    glow = np.zeros((H, W, 3)); z = np.full((H, W), np.inf)
    ys, xs = np.mgrid[0:H, 0:W]
    def draw(cs, texarr, emarr, uvfn, tint=None):
        th, tw = texarr.shape[:2]
        for c in cs:
            for fname, (p0, U, V, n) in face_geo(c).items():
                if np.dot(n, fwd) >= 0: continue
                P = np.array([ox + p0 @ right * scale, oy - p0 @ up * scale])
                Us = np.array([U @ right * scale, -(U @ up) * scale])
                Vs = np.array([V @ right * scale, -(V @ up) * scale])
                M = np.array([[Us[0], Vs[0]], [Us[1], Vs[1]]])
                if abs(np.linalg.det(M)) < 1e-6: continue
                Mi = np.linalg.inv(M)
                corners = np.array([P, P + Us, P + Vs, P + Us + Vs])
                x0, x1 = int(max(0, corners[:, 0].min() - 1)), int(min(W - 1, corners[:, 0].max() + 1))
                y0, y1 = int(max(0, corners[:, 1].min() - 1)), int(min(H - 1, corners[:, 1].max() + 1))
                if x1 <= x0 or y1 <= y0: continue
                gx, gy = xs[y0:y1 + 1, x0:x1 + 1] + 0.5 - P[0], ys[y0:y1 + 1, x0:x1 + 1] + 0.5 - P[1]
                s = Mi[0, 0] * gx + Mi[0, 1] * gy; t = Mi[1, 0] * gx + Mi[1, 1] * gy
                inside = (s >= 0) & (s < 1) & (t >= 0) & (t < 1)
                if not inside.any(): continue
                depth = (p0 @ fwd) + s * (U @ fwd) + t * (V @ fwd)
                u0, v0, u1, v1 = uvfn(c, fname)
                tu = np.clip(np.floor(u0 + s * (u1 - u0) - (1e-6 if u1 < u0 else 0)).astype(int), 0, tw - 1)
                tv = np.clip(np.floor(v0 + t * (v1 - v0) - (1e-6 if v1 < v0 else 0)).astype(int), 0, th - 1)
                px = texarr[tv, tu]
                ok = inside & (px[..., 3] > 127) & (depth < z[y0:y1 + 1, x0:x1 + 1])
                if not ok.any(): continue
                lam = 0.42 + 0.58 * max(0.0, float(np.dot(n, L)))
                col = px[..., :3].astype(float) * lam
                if tint is not None: col = col * 0 + np.array(tint) * lam
                e = emarr[tv, tu][..., :3].astype(float) if emarr is not None else np.zeros_like(col)
                col = np.maximum(col, e)   # 光る所は暗くならない（照り返しは石の色に足す）
                region = color[y0:y1 + 1, x0:x1 + 1]; region[ok] = col[ok]
                gr = glow[y0:y1 + 1, x0:x1 + 1]; gr[ok] = e[ok]
                zr = z[y0:y1 + 1, x0:x1 + 1]; zr[ok] = depth[ok]
    draw(cubes, tex, emis, lambda c, f: box_faces(c.uv[0], c.uv[1], *c.size)[f])
    if ref_human:   # 大きさの目安：身長 1.8m（29）の人の影
        xsurf = pts @ right
        off = (xsurf.max() + 10)
        base = right * off
        hum = [Cube('h_leg', (-4, 0, -2), (4, 12, 2)), Cube('h_body', (-4, 12, -2), (4, 22, 2)),
               Cube('h_head', (-3.5, 22, -3.5), (3.5, 29, 3.5))]
        for hc in hum:
            hc.frm = list(np.array(hc.frm) + base); hc.to = list(np.array(hc.to) + base)
        white = np.full((1, 1, 4), 255, np.uint8)
        draw(hum, white, None, lambda c, f: (0, 0, 1, 1), tint=(70, 76, 92))
    # 光のにじみ
    gimg = Image.fromarray(np.clip(glow, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(6))
    out = np.clip(color + np.array(gimg, float) * 0.6, 0, 255).astype(np.uint8)
    return Image.fromarray(out)
