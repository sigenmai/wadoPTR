"""拠点の小物・屋台・店員を「専用のモデル ＋ 専用のテクスチャ」で作る道具。

部品（Part）は Blockbench の立方体（1/16 ブロック単位）。部品ごとに「描き方」（painter）を持ち、
box UV で展開した面ごとに、その面の大きさに合わせて専用のドット絵を描く（共通のタイルは使わない）。
描き方は face 名（north/south/east/west/up/down）ごとに変えられる（看板の前の面だけ絵、など）。
"""
import os, sys
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'blockbench'))
from enemy_lib import Cube, Group, all_cubes, box_faces, pack, write_bbmodel, render  # noqa: E402

FACES = ('east', 'north', 'west', 'south', 'up', 'down')


def hx(h):
    h = h.lstrip('#'); return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], np.float64)


def shade(c, k):
    return np.clip(np.array(c, float) * k, 0, 255)


class Part(Cube):
    def __init__(self, name, frm, to, paint, rot=None, outline=True):
        super().__init__(name, frm, to, 'stone', rot)
        self.paint = paint if isinstance(paint, dict) else {'*': paint}
        self.outline = outline

    def painter(self, face):
        return self.paint.get(face, self.paint.get('side' if face not in ('up', 'down') else face, self.paint.get('*')))


# ---------------------------------------------------------------------------
# 描き方（painter）：(w, h, rng, face) → (rgba[h,w,4], emission[h,w,3] または None)
# ---------------------------------------------------------------------------

def _img(w, h):
    a = np.zeros((h, w, 4)); a[..., 3] = 255; return a


def _noise(rng, w, h, p=0.5):
    a = rng.random((h, w))
    c = np.kron(rng.random(((h + 1) // 2 + 1, (w + 1) // 2 + 1)), np.ones((2, 2)))[:h, :w]
    return a * (1 - p) + c * p


def ramp_img(rng, w, h, pal, lo=0, hi=None, p=0.5):
    pal = [hx(c) if isinstance(c, str) else c for c in pal]
    hi = len(pal) - 1 if hi is None else hi
    idx = (lo + np.floor(_noise(rng, w, h, p) * (hi - lo + 1))).astype(int).clip(lo, hi)
    img = _img(w, h); img[..., :3] = np.array(pal)[idx]
    return img


def wood(base, along='h', board=4, nails=True):
    """板：board px ごとの板、継ぎ目の影、木目、端の釘。along='h' は板が横に並ぶ（横長の板）。"""
    b = hx(base)
    pal = [shade(b, k) for k in (0.62, 0.8, 0.92, 1.0, 1.1)]
    def f(w, h, rng, face):
        img = _img(w, h)
        L, S = (w, h) if along == 'h' else (h, w)
        out = np.zeros((S, L, 3))
        for s0 in range(0, S, board):
            sh = 3 if (s0 // board) % 2 == 0 else 2
            out[s0:s0 + board] = pal[sh]
            out[min(S - 1, s0 + board - 1)] = pal[0]
            if s0 + 1 < S: out[s0] = pal[min(4, sh + 1)]
            for _ in range(max(1, L // 10)):                       # 木目
                x = int(rng.integers(0, max(1, L - 4))); y = s0 + 1 + int(rng.integers(0, max(1, board - 2)))
                if y < S: out[y, x:x + int(rng.integers(2, 5))] = pal[sh - 1]
            cut = int(rng.integers(L // 3, max(L // 3 + 1, 2 * L // 3)))  # 板の切れ目
            out[s0:min(S, s0 + board - 1), cut] = pal[1]
            if nails and board >= 3 and s0 + 1 < S:
                for x in (1, L - 2):
                    if 0 <= x < L: out[s0 + 1, x] = pal[0] * 0.8
        img[..., :3] = out if along == 'h' else out.transpose(1, 0, 2)
        return img, None
    return f


def log_wood(bark='#4a3020', ring='#a0703c'):
    def f(w, h, rng, face):
        if face in ('up', 'down'):
            img = _img(w, h); rp = [shade(hx(ring), k) for k in (0.75, 0.9, 1.05)]
            cy, cx = (h - 1) / 2, (w - 1) / 2
            for y in range(h):
                for x in range(w):
                    r = max(abs(x - cx), abs(y - cy))
                    img[y, x, :3] = shade(hx(bark), 0.9) if r >= min(w, h) / 2 - 1 else rp[int(r) % 3]
            return img, None
        b = hx(bark); pal = [shade(b, k) for k in (0.65, 0.85, 1.0, 1.15)]
        img = _img(w, h)
        cols = rng.integers(1, 4, w)
        for x in range(w): img[:, x, :3] = pal[cols[x]]
        for _ in range(max(1, w // 3)):
            x = int(rng.integers(0, w)); y0 = int(rng.integers(0, h))
            img[y0:y0 + int(rng.integers(2, 6)), x, :3] = pal[0]
        return img, None
    return f


def metal(base, rivets=True, shine=True):
    b = hx(base); pal = [shade(b, k) for k in (0.55, 0.75, 0.9, 1.0, 1.25)]
    def f(w, h, rng, face):
        img = ramp_img(rng, w, h, pal, 1, 3, 0.85)
        if shine and h > 2: img[0, :, :3] = pal[4]; img[-1, :, :3] = pal[0]
        if rivets and w >= 6 and h >= 6:
            for (y, x) in ((1, 1), (1, w - 2), (h - 2, 1), (h - 2, w - 2)): img[y, x, :3] = pal[4]
        return img, None
    return f


def stone(base='#7c7f88', bricks=False):
    b = hx(base); pal = [shade(b, k) for k in (0.6, 0.78, 0.9, 1.0, 1.12)]
    def f(w, h, rng, face):
        img = ramp_img(rng, w, h, pal, 1, 3, 0.6)
        if bricks:
            for y in range(0, h, 4):
                img[min(h - 1, y + 3), :, :3] = pal[0]
                off = 0 if (y // 4) % 2 == 0 else 4
                for x in range(off, w + 8, 8):
                    if 0 <= x - 1 < w: img[y:y + 4, x - 1, :3] = pal[0]
                img[y, :, :3] = np.where(img[y, :, :3] == pal[0], pal[0], pal[4])
        return img, None
    return f


def stripes(color, cream='#f2ead6', width=4, along='v'):
    c, k = hx(color), hx(cream)
    def f(w, h, rng, face):
        img = _img(w, h)
        for y in range(h):
            for x in range(w):
                t = x if along == 'v' else y
                band = (t // width) % 2 == 0
                col = c if band else k
                if (t % width == 0) and band: col = shade(c, 1.12)
                img[y, x, :3] = shade(col, 0.95 + 0.05 * ((x * 7 + y * 3) % 3))
        if face not in ('up', 'down') and h >= 3:
            img[0, :, :3] = shade(c, 0.6)                       # 上の縁
            img[-1, :, :3] = shade(img[-1, :, :3], 0.78)
        return img, None
    return f


def cloth(color, pattern=None):
    c = hx(color); pal = [shade(c, k) for k in (0.7, 0.85, 1.0, 1.1)]
    def f(w, h, rng, face):
        img = ramp_img(rng, w, h, pal, 1, 3, 0.4)
        for y in range(0, h, 2): img[y, ::2, :3] = shade(img[y, ::2, :3], 0.92)
        if pattern == 'cross' and w >= 6 and h >= 6:
            cy, cx = h // 2, w // 2; r = max(1, min(w, h) // 5)
            img[cy - r:cy + r + 1, cx - r // 2 - 0:cx + r // 2 + 1, :3] = hx('#e83a3a')
            img[cy - r // 2:cy + r // 2 + 1, cx - r:cx + r + 1, :3] = hx('#e83a3a')
        if pattern == 'trim':
            img[:1, :, :3] = hx('#e8c04a'); img[-1:, :, :3] = hx('#e8c04a')
        return img, None
    return f


def solid(color, var=0.06):
    c = hx(color)
    def f(w, h, rng, face):
        img = _img(w, h)
        img[..., :3] = c * (1 - var + 2 * var * _noise(rng, w, h, 0.7))[..., None]
        return img, None
    return f


def glow(color, core='#ffffff', emissive=True):
    """光る物（ランプのガラス・火・結晶）：中心が明るい。"""
    c, k = hx(color), hx(core)
    def f(w, h, rng, face):
        img = _img(w, h)
        cy, cx = (h - 1) / 2, (w - 1) / 2
        for y in range(h):
            for x in range(w):
                r = max(abs(x - cx) / max(cx, .5), abs(y - cy) / max(cy, .5))
                img[y, x, :3] = c * (1 - (1 - r) * .5) + k * (1 - r) * .5
        return img, (img[..., :3].copy() if emissive else None)
    return f


def nuggets(color, base='#3a2a1e'):
    """箱の中の鉱石の山（上の面）。"""
    c = hx(color); pal = [shade(c, k) for k in (0.55, 0.8, 1.0, 1.25)]
    def f(w, h, rng, face):
        img = _img(w, h); img[..., :3] = hx(base)
        for _ in range(max(4, w * h // 5)):
            y, x = int(rng.integers(0, h)), int(rng.integers(0, w))
            img[y, x, :3] = pal[1]
            if y + 1 < h: img[y + 1, x, :3] = pal[0]
            if x + 1 < w: img[y, x + 1, :3] = pal[2]
            if rng.random() < .3: img[y, x, :3] = pal[3]
        return img, None
    return f


def leaves():
    pal = [hx(c) for c in ('#24502c', '#2f6436', '#3c7a41', '#4c904d', '#62a65c', '#7cc16a')]
    def f(w, h, rng, face):
        img = ramp_img(rng, w, h, pal, 1, 5, 0.6)
        img[..., 3] = np.where(rng.random((h, w)) < 0.15, 0, 255)
        for _ in range(max(1, w * h // 40)):
            y, x = int(rng.integers(0, h)), int(rng.integers(0, w)); img[y, x, :3] = hx('#d8343c'); img[y, x, 3] = 255
        return img, None
    return f


def paper(lines=True, color='#efe2c0'):
    c = hx(color)
    def f(w, h, rng, face):
        img = _img(w, h); img[..., :3] = c
        img[0, :, :3] = shade(c, 1.05); img[-1, :, :3] = shade(c, 0.8)
        if lines and face not in ('up', 'down'):
            for y in range(2, h - 1, 2):
                L = int(rng.integers(max(1, w // 3), max(2, w - 2)))
                img[y, 1:1 + L, :3] = hx('#7a6650')
        return img, None
    return f


def transparent():
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); return img, None
    return f


def art(rows, pal, bg=None, scale=1, emissive=False, frame=None):
    """ドット絵（文字の絵）を面の真ん中に。bg は下地の描き方（None なら透明）、frame は縁の色。"""
    P = [hx(c) for c in pal]
    def f(w, h, rng, face):
        if bg is None:
            img = np.zeros((h, w, 4))
        else:
            img, _ = bg(w, h, rng, face)
        em = np.zeros((h, w, 3))
        H, W = len(rows) * scale, len(rows[0]) * scale
        oy, ox = (h - H) // 2, (w - W) // 2
        for y, row in enumerate(rows):
            for x, ch in enumerate(row):
                if ch == '.': continue
                for sy in range(scale):
                    for sx in range(scale):
                        yy, xx = oy + y * scale + sy, ox + x * scale + sx
                        if 0 <= yy < h and 0 <= xx < w:
                            img[yy, xx, :3] = P[int(ch)]; img[yy, xx, 3] = 255
                            if emissive: em[yy, xx] = P[int(ch)]
        if frame is not None and h > 2 and w > 2:
            fr = hx(frame)
            img[0, :, :3] = fr; img[-1, :, :3] = shade(fr, .7); img[:, 0, :3] = fr; img[:, -1, :3] = shade(fr, .7)
            img[0, :, 3] = img[-1, :, 3] = img[:, 0, 3] = img[:, -1, 3] = 255
        return img, (em if emissive else None)
    return f


def compose(*painters):
    """先の描き方の上に、後の描き方の不透明な所を重ねる。"""
    def f(w, h, rng, face):
        out, em = None, np.zeros((h, w, 3))
        for p in painters:
            img, e = p(w, h, rng, face)
            if out is None: out = img
            else:
                m = img[..., 3] > 0; out[m] = img[m]
            if e is not None: em = np.maximum(em, e)
        return out, (em if em.any() else None)
    return f


# ---------------------------------------------------------------------------
# テクスチャを描く
# ---------------------------------------------------------------------------

def build(cubes, seed):
    W, H = pack(cubes)
    rgb = np.zeros((H, W, 4)); em = np.zeros((H, W, 3))
    rng = np.random.default_rng(seed)
    for c in cubes:
        w, h, d = c.size
        for face, (a, b, cc, dd) in box_faces(c.uv[0], c.uv[1], w, h, d).items():
            x0, x1 = sorted((a, cc)); y0, y1 = sorted((b, dd))
            fw, fh = int(x1 - x0), int(y1 - y0)
            if fw <= 0 or fh <= 0: continue
            img, e = c.painter(face)(fw, fh, rng, face)
            img = np.array(img, float)
            if c.outline and fw >= 4 and fh >= 4:                 # 面のふちを少し暗く（積み木らしい輪郭）
                m = img[..., 3] > 0
                for sl in (np.s_[0, :], np.s_[-1, :], np.s_[:, 0], np.s_[:, -1]):
                    img[sl][..., :3] = np.where(m[sl][..., None], img[sl][..., :3] * 0.8, img[sl][..., :3])
            rgb[y0:y0 + fh, x0:x0 + fw] = img
            if e is not None: em[y0:y0 + fh, x0:x0 + fw] = e
    return np.clip(rgb, 0, 255).astype(np.uint8), np.dstack([np.clip(em, 0, 255).astype(np.uint8), np.full((H, W), 255, np.uint8)])


def flame(core='#fff2b0', mid='#ffb43a', edge='#e8501a'):
    """炎の形に切り抜いた絵（光る）。交差した板に貼る。"""
    C, M, E = hx(core), hx(mid), hx(edge)
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); em = np.zeros((h, w, 3))
        for x in range(w):
            t = abs(x - (w - 1) / 2) / max(1, (w - 1) / 2)
            top = int(h * (0.15 + 0.55 * t + 0.15 * rng.random()))
            for y in range(top, h):
                k = (y - top) / max(1, h - top)
                d = max(t, 1 - k * 1.4)
                col = C if d < 0.35 else M if d < 0.7 else E
                img[y, x, :3] = col; img[y, x, 3] = 255; em[y, x] = col
        return img, em
    return f
