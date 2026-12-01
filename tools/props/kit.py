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
    """明るさを k 倍。暗くするほど色相を青紫へ回して彩度を上げ、明るくするほど黄へ寄せる（掛け算だけの濁った影にしない）。"""
    import colorsys
    c = np.array(c, float)
    if c.ndim > 1:
        return np.stack([shade(x, k) for x in c.reshape(-1, 3)]).reshape(c.shape)
    h, sat, v = colorsys.rgb_to_hsv(*(np.clip(c, 0, 255) / 255.0))
    if k < 1:
        t = 1 - k
        target = 0.68                                         # 青紫
        dh = ((target - h + 0.5) % 1.0) - 0.5
        h = (h + dh * min(0.35, t * 0.45)) % 1.0
        sat = min(1.0, sat * (1 + t * 0.35) + t * 0.05)
    elif k > 1:
        t = k - 1
        target = 0.13                                         # 黄
        dh = ((target - h + 0.5) % 1.0) - 0.5
        h = (h + dh * min(0.3, t * 0.6)) % 1.0
        sat = sat * (1 - t * 0.25)
    v = min(1.0, v * k)
    return np.array(colorsys.hsv_to_rgb(h, sat, v)) * 255.0


class Part(Cube):
    """部品。座標は整数 px にそろえる（1 マス 16px の格子。0.5px の部品は作らない）。
    ao：合わさる所の陰 {'top': 段, 'bottom': 段, 'inner': 倍率}。top は上から n px を暗く（天板の下など）、
    bottom は下から n px（床や棚に置いた物の足元）、inner は面全体を暗く（棚の内側・奥の板）。"""
    def __init__(self, name, frm, to, paint, rot=None, outline=True, ao=None):
        frm = [int(round(v)) for v in frm]; to = [int(round(v)) for v in to]
        for i in range(3):
            if to[i] <= frm[i]: to[i] = frm[i] + 1
        super().__init__(name, frm, to, 'stone', rot)
        self.paint = paint if isinstance(paint, dict) else {'*': paint}
        self.outline = outline
        self.ao = ao or {}

    def painter(self, face):
        return self.paint.get(face, self.paint.get('side' if face not in ('up', 'down') else face, self.paint.get('*')))


# ---------------------------------------------------------------------------
# 描き方（painter）：(w, h, rng, face) → (rgba[h,w,4], emission[h,w,3] または None)
# ---------------------------------------------------------------------------

def _img(w, h):
    a = np.zeros((h, w, 4)); a[..., 3] = 255; return a


def _noise(rng, w, h, p=None):
    """2px と 4px の塊だけのゆらぎ（1px の点は作らない。素材が「砂利」に見えるのを防ぐ）。"""
    c2 = np.kron(rng.random(((h + 1) // 2 + 1, (w + 1) // 2 + 1)), np.ones((2, 2)))[:h, :w]
    c4 = np.kron(rng.random(((h + 3) // 4 + 1, (w + 3) // 4 + 1)), np.ones((4, 4)))[:h, :w]
    return c4 * 0.65 + c2 * 0.35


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
    """金属：ベタ塗り ＋ 上の 1px の光 ＋ 傷 1 本 ＋ 四隅の鋲。"""
    b = hx(base); pal = [shade(b, k) for k in (0.6, 0.8, 1.0, 1.25)]
    def f(w, h, rng, face):
        img = _img(w, h); img[..., :3] = pal[2]
        m = _noise(rng, w, h) > 0.78; img[m, :3] = pal[1]
        if shine and h > 2 and face != 'down': img[0, :, :3] = pal[3]
        if w >= 6 and h >= 4:                                     # 傷
            y, x = int(rng.integers(1, h - 1)), int(rng.integers(1, w - 4))
            img[y, x:x + 3, :3] = pal[3]
        if rivets and w >= 6 and h >= 6:
            for (y, x) in ((1, 1), (1, w - 2), (h - 2, 1), (h - 2, w - 2)): img[y, x, :3] = pal[3]
        return img, None
    return f


def stone(base='#7c7f88', bricks=False, moss=False):
    """石：ベタ塗り ＋ 大きめの明暗の塊 ＋ ひびの線 ＋ 欠け（明るい点）。bricks は目地、moss は苔の溜まり。"""
    b = hx(base); pal = [shade(b, k) for k in (0.6, 0.82, 1.0, 1.16)]
    def f(w, h, rng, face):
        img = _img(w, h); img[..., :3] = pal[2]
        n = _noise(rng, w, h); img[n > 0.72, :3] = pal[1]; img[n < 0.22, :3] = pal[3]
        for _ in range(max(1, w * h // 120)):                     # ひび
            y, x = int(rng.integers(0, h)), int(rng.integers(0, w))
            for k in range(int(rng.integers(3, 6))):
                yy, xx = y + k // 2, x + (k if rng.random() < .5 else k // 2)
                if 0 <= yy < h and 0 <= xx < w: img[yy, xx, :3] = pal[0]
        if bricks:
            for y in range(0, h, 4):
                img[min(h - 1, y + 3), :, :3] = pal[0]
                off = 0 if (y // 4) % 2 == 0 else 4
                for x in range(off, w + 8, 8):
                    if 0 <= x - 1 < w: img[y:y + 3, x - 1, :3] = pal[0]
                if y < h: img[y, :, :3] = np.where((img[y, :, :3] == pal[0]).all(-1, keepdims=True), pal[0], pal[3])
        if moss and face not in ('down',):
            g = [hx('#4f7a34'), hx('#6a9a3c')]
            for x in range(w):
                for y in range(int(rng.integers(0, 3)) if face != 'up' else h):
                    if face == 'up' and rng.random() > 0.35: continue
                    img[y, x, :3] = g[(x + y) % 2]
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
    """布：ベタ塗り ＋ しわの線 2〜3 本（暗い線と、その横に明るい線）＋ すその縫い目。"""
    c = hx(color); pal = [shade(c, k) for k in (0.68, 0.84, 1.0, 1.14)]
    def f(w, h, rng, face):
        img = _img(w, h); img[..., :3] = pal[2]
        if face not in ('up', 'down') and w >= 4 and h >= 4:
            for _ in range(min(3, max(1, w // 5))):
                x = int(rng.integers(1, w - 1)); y0 = int(rng.integers(0, max(1, h // 3)))
                L = int(rng.integers(h // 3, h))
                img[y0:y0 + L, x, :3] = pal[1]
                if x + 1 < w: img[y0:y0 + L, x + 1, :3] = pal[3]
            img[-1, :, :3] = pal[0]
        if pattern == 'cross' and w >= 6 and h >= 6:
            cy, cx = h // 2, w // 2; r = max(1, min(w, h) // 5)
            img[cy - r:cy + r + 1, cx - 1:cx + 1, :3] = hx('#e83a3a')
            img[cy - 1:cy + 1, cx - r:cx + r + 1, :3] = hx('#e83a3a')
        if pattern == 'trim':
            img[:1, :, :3] = hx('#e8c04a'); img[-1:, :, :3] = hx('#b8902a')
        return img, None
    return f


def solid(color, var=0.03):
    """ベタ塗り（ゆらぎは 2〜4px の塊でごく弱く）。"""
    c = hx(color)
    def f(w, h, rng, face):
        img = _img(w, h)
        img[..., :3] = c * (1 - var + 2 * var * _noise(rng, w, h))[..., None]
        return img, None
    return f


def glow(color, core='#ffffff', emissive=True, core_size=0.45):
    """光る物：真ん中の芯（core_size の内側）だけを発光にし、外は光を受けた明るい色として描く（白飛びさせない）。"""
    c, k = hx(color), hx(core)
    def f(w, h, rng, face):
        img = _img(w, h); em = np.zeros((h, w, 3))
        cy, cx = (h - 1) / 2, (w - 1) / 2
        for y in range(h):
            for x in range(w):
                r = max(abs(x - cx) / max(cx, .5), abs(y - cy) / max(cy, .5))
                if r < core_size:
                    col = c * 0.45 + k * 0.55; em[y, x] = col * 0.9
                else:
                    col = c * (1.0 - (r - core_size) * 0.35)
                img[y, x, :3] = col
        return img, (em if emissive else None)
    return f


def glass(liquid=None):
    """ガラス（光らない）：薄い水色の地、液体は下 6 割、液面の明るい線、左上の 1px の白いハイライト、右のふちは暗く。"""
    def f(w, h, rng, face):
        img = _img(w, h); img[..., :3] = hx('#bcdce6')
        if liquid is not None and face not in ('up', 'down'):
            L = hx(liquid); top = int(h * 0.4)
            img[top:, :, :3] = L; img[top, :, :3] = shade(L, 1.3)
            img[-1, :, :3] = shade(L, 0.7)
        if face == 'up' and liquid is not None: img[..., :3] = shade(hx(liquid), 1.1)
        if w >= 2 and h >= 2:
            img[1 if h > 2 else 0, 0, :3] = 255
            img[:, -1, :3] = img[:, -1, :3] * 0.8
        return img, None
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

# 光は左上の手前から：上の面がいちばん明るく、前と後ろ、横、下の順に暗い（テクスチャに描き込む）
FACE_K = {'up': 1.14, 'north': 1.0, 'south': 0.94, 'east': 0.86, 'west': 0.86, 'down': 0.62}


def _shade_px(px, k):
    """画素の配列（..., 3）を shade で k 倍（色相もずらす）。"""
    flat = px.reshape(-1, 3)
    uniq, inv = np.unique(flat.round().astype(int), axis=0, return_inverse=True)
    sh = np.array([shade(u, k) for u in uniq])
    return sh[inv.reshape(-1)].reshape(px.shape)


def light_face(px, face, c, fw, fh, em):
    """面の明るさ（光の向き）・面取り（上と左の縁を明るく、下と右を暗く）・足元の陰・合わさる所の陰。光る所はさわらない。"""
    out = _shade_px(px, FACE_K[face])
    glowmask = None if em is None else (np.asarray(em).sum(-1) > 0)
    if c.outline and fw >= 3 and fh >= 3:
        out[0, :] = _shade_px(out[0, :], 1.16); out[:, 0] = _shade_px(out[:, 0], 1.1)
        out[-1, :] = _shade_px(out[-1, :], 0.72); out[:, -1] = _shade_px(out[:, -1], 0.8)
    side = face not in ('up', 'down')
    if side and fh >= 4:                                          # 足元の 1px の接地の陰
        out[-1, :] = _shade_px(out[-1, :], 0.85)
    ao = c.ao
    if side and ao.get('top'):
        for i in range(min(fh, ao['top'])):
            out[i, :] = _shade_px(out[i, :], 0.6 + 0.4 * i / max(1, ao['top']))
    if side and ao.get('bottom'):
        for i in range(min(fh, ao['bottom'])):
            out[fh - 1 - i, :] = _shade_px(out[fh - 1 - i, :], 0.62 + 0.38 * i / max(1, ao['bottom']))
    if ao.get('inner'):
        out = _shade_px(out, ao['inner'])
    if glowmask is not None:
        out[glowmask] = px[glowmask]
    return out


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
            img[..., :3] = light_face(img[..., :3], face, c, fw, fh, e)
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
