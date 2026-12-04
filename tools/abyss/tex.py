"""大縦穴の地形のブロックテクスチャ（16x16、オリジナル）。
python3 tools/abyss/tex.py <出力フォルダ>   → atlas.png / atlas.json / sheet.png
見本の絵の方向：風化した温かい石、苔むした古いレンガ、垂れるツタ、明暗のある葉、筋の入った岩肌。
"""
import json, os, sys
import numpy as np
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'blocktex'))
from gen_blocks import ramp, paint, noise, smooth_noise, quant, N

R = lambda *h: ramp(*h)
P_ROCK   = R('#4e4a46', '#5d5853', '#6d6761', '#7e7770', '#8f8880', '#a19991')     # 温かい灰の岩
P_ROCK2  = R('#575049', '#675e55', '#776d62', '#887d70', '#998d7f')                # 少し茶色い層
P_ROCK3  = R('#4b4f52', '#595e62', '#686d72', '#787e83', '#898f94')                # 青みの層
P_BRICKW = R('#5f5650', '#6f655d', '#80756b', '#90857a', '#a19588', '#b2a596')     # 風化したレンガ（灰）
P_BRICKR = R('#6a4a3a', '#7b5643', '#8c634d', '#9d7258', '#ae8264')                # 赤茶の古いレンガ
P_MORT   = R('#3d3834', '#4a4440')
P_MOSS   = R('#2f4a22', '#3b5c28', '#4a6f2f', '#5b8438', '#6f9a43', '#86ae50')
P_LEAFD  = R('#1d3a20', '#264a28', '#305b30', '#3b6c38', '#487f42')
P_LEAFL  = R('#3f6a2a', '#4f7f31', '#629539', '#78aa43', '#91c052', '#aad064')
P_VINE   = R('#24401f', '#2f5226', '#3d672d', '#4e7c36', '#629141')
P_BARK   = R('#3a2a1e', '#4a3526', '#5a4230', '#6b4f3a')
P_DIRT   = R('#4a3525', '#5a422e', '#6b5038', '#7c5f43')
P_WATER  = R('#173c3a', '#1d4a46', '#245853', '#2d6861', '#3c7c73')
P_FALL   = R('#3f6f7c', '#5f93a0', '#8fbcc6', '#c4e0e5', '#eef7f8', '#ffffff')
P_FLOWR  = R('#b23a2e', '#d4523c', '#ef7a52')
P_GRAVEL = R('#5a5550', '#6a645e', '#7a746d', '#8b847c')

def strata(rng, pal, warp=2):
    """横の筋が入った岩（崖の面）。少しうねる。"""
    v = smooth_noise(rng, 4) * 0.55 + noise(rng) * 0.25
    for y in range(N):
        band = 0.25 * np.sin((y + smooth_noise(rng, 8)[y] * warp * 3) * 1.1)
        v[y] += band
    idx = quant(v, len(pal))
    # ひび（縦の短い線）
    for _ in range(3):
        x, y = rng.integers(0, N, 2)
        for k in range(int(rng.integers(2, 5))): idx[(y + k) % N, (x + (k // 2)) % N] = 0
    return paint(idx, pal)

def bricks(rng, pal, rows=4, mossy=0.0):
    idx = np.zeros((N, N), int); h = N // rows
    out_moss = np.zeros((N, N), bool)
    for r in range(rows):
        y0 = r * h; off = 0 if r % 2 == 0 else 4
        for b in range(3):
            x0 = (off + b * 6) % N; w = 6 if b < 2 else 4
            base = int(rng.integers(1, len(pal) - 1))
            for y in range(y0, y0 + h - 1):
                for k in range(w - 1):
                    x = (x0 + k) % N
                    idx[y, x] = np.clip(base + (1 if y == y0 else 0) - (1 if k == w - 2 else 0) + int(rng.random() < 0.15) - int(rng.random() < 0.15), 1, len(pal) - 1)
    mort = idx == 0
    img = paint(idx, pal)
    img[mort, :3] = P_MORT[0]
    if mossy > 0:
        m = smooth_noise(rng, 4) + noise(rng) * 0.4
        # 上ほど苔が多い
        m += np.linspace(0.5, -0.3, N)[:, None]
        mm = m > (1.2 - mossy)
        mi = quant(m, len(P_MOSS))
        mo = paint(mi, P_MOSS)
        img[mm] = mo[mm]
    return img

def moss_top(rng):
    v = smooth_noise(rng, 4) * 0.6 + noise(rng) * 0.4
    idx = quant(v, len(P_MOSS))
    for _ in range(6):
        x, y = rng.integers(0, N, 2); idx[y, x] = len(P_MOSS) - 1
    return paint(idx, P_MOSS)

def moss_side(rng, pal):
    """上から苔が垂れた岩の横の面。"""
    img = strata(rng, pal)
    drip = np.zeros(N, int)
    for x in range(N):
        drip[x] = 3 + int(smooth_noise(rng, 4)[0, x] * 6) + int(rng.random() < 0.2) * 3
    mi = quant(smooth_noise(rng, 4) + noise(rng) * 0.3, len(P_MOSS))
    mo = paint(mi, P_MOSS)
    for x in range(N):
        img[:drip[x], x] = mo[:drip[x], x]
    return img

def leaves(rng, pal, holes=0.14):
    v = smooth_noise(rng, 4) * 0.5 + noise(rng) * 0.5
    idx = quant(v, len(pal))
    # 葉の房（明るい上・暗い下の小さな塊）
    for _ in range(10):
        x, y = rng.integers(0, N - 2, 2)
        idx[y, x] = len(pal) - 1; idx[y, x + 1] = len(pal) - 2; idx[y + 1, x] = len(pal) - 2; idx[y + 1, x + 1] = 1
    a = np.full((N, N), 255, np.uint8); a[noise(rng) < holes] = 0
    return paint(idx, pal, a)

def vine(rng):
    """垂れるツタ（切り抜き）。縦の筋に葉。"""
    a = np.zeros((N, N), np.uint8); idx = np.zeros((N, N), int)
    for x in range(1, N, 3):
        x0 = x + int(rng.integers(-1, 2))
        if rng.random() < 0.25: continue
        for y in range(N):
            xx = (x0 + (1 if (y // 5) % 2 and rng.random() < 0.3 else 0)) % N
            a[y, xx] = 255; idx[y, xx] = int(rng.integers(0, 3))
            if rng.random() < 0.35:   # 葉
                for dx in (-1, 1):
                    if 0 <= xx + dx < N: a[y, xx + dx] = 255; idx[y, xx + dx] = int(rng.integers(2, 5))
    return paint(idx, P_VINE, a)

def bark(rng):
    v = noise(rng) * 0.4
    for x in range(N): v[:, x] += 0.6 * ((x * 5 + int(rng.integers(0, 3))) % 7 < 3)
    return paint(quant(v, len(P_BARK)), P_BARK)

def water(rng):
    v = smooth_noise(rng, 8) * 0.7 + noise(rng) * 0.2
    idx = quant(v, len(P_WATER))
    for y in (3, 9, 14):
        for x in range(N):
            if (x + y) % 7 < 2: idx[y, x] = len(P_WATER) - 1
    return paint(idx, P_WATER, np.full((N, N), 215, np.uint8))

def fall(rng):
    """滝（縦の白い筋。切り抜きで少し透ける）。"""
    idx = np.zeros((N, N), int); a = np.full((N, N), 235, np.uint8)
    for x in range(N):
        base = int(rng.integers(0, len(P_FALL)))
        for y in range(N): idx[y, x] = np.clip(base + int(rng.integers(-1, 2)), 0, len(P_FALL) - 1)
        if rng.random() < 0.15: a[:, x] = 0
    return paint(idx, P_FALL, a)

def foam(rng):
    """落ち口・滝つぼの白い泡。"""
    v = smooth_noise(rng, 4) * 0.6 + noise(rng) * 0.4
    idx = np.clip(quant(v, 3) + 3, 0, len(P_FALL) - 1)
    a = np.where(noise(rng) > -1.2, 240, 0).astype(np.uint8)
    return paint(idx, P_FALL, a)

def flowers(rng):
    a = np.zeros((N, N), np.uint8); img = paint(np.zeros((N, N), int), P_FLOWR, a)
    st = paint(np.ones((N, N), int), P_VINE)
    for _ in range(5):
        x = int(rng.integers(2, N - 2)); h = int(rng.integers(5, 11))
        for y in range(N - h, N): img[y, x] = st[y, x]; img[y, x, 3] = 255
        y = N - h
        for dx, dy in ((0, 0), (-1, 0), (1, 0), (0, -1), (0, 1)):
            img[y + dy, x + dx, :3] = P_FLOWR[int(rng.integers(0, 3))]; img[y + dy, x + dx, 3] = 255
    return img

def grass(rng):
    a = np.zeros((N, N), np.uint8); idx = np.zeros((N, N), int)
    for x in range(N):
        if rng.random() < 0.3: continue
        h = int(rng.integers(4, 13))
        for y in range(N - h, N): a[y, x] = 255; idx[y, x] = 4 if y < N - h + 2 else int(rng.integers(1, 4))
    return paint(idx, P_MOSS, a)

def gravel(rng):
    return paint(quant(noise(rng) * 0.6 + smooth_noise(rng, 2) * 0.4, len(P_GRAVEL)), P_GRAVEL)

def dirt(rng):
    return paint(quant(noise(rng) * 0.6 + smooth_noise(rng, 4) * 0.4, len(P_DIRT)), P_DIRT)

def log_top(rng):
    idx = np.zeros((N, N), int)
    for y in range(N):
        for x in range(N):
            r = ((x - 7.5) ** 2 + (y - 7.5) ** 2) ** 0.5
            idx[y, x] = 0 if r > 7 else (int(r) % 3) + 1
    return paint(idx, P_BARK)

TILES = [
    ('rock', lambda r: strata(r, P_ROCK)), ('rock2', lambda r: strata(r, P_ROCK2)), ('rock3', lambda r: strata(r, P_ROCK3)),
    ('rock_moss', lambda r: moss_side(r, P_ROCK)), ('moss', moss_top),
    ('brick', lambda r: bricks(r, P_BRICKW)), ('brick_red', lambda r: bricks(r, P_BRICKR)),
    ('brick_moss', lambda r: bricks(r, P_BRICKW, mossy=0.7)), ('brick_big', lambda r: bricks(r, P_BRICKW, rows=2)),
    ('leaves_d', lambda r: leaves(r, P_LEAFD)), ('leaves_l', lambda r: leaves(r, P_LEAFL)),
    ('vine', vine), ('bark', bark), ('log_top', log_top), ('water', water), ('fall', fall), ('foam', foam),
    ('flowers', flowers), ('grass', grass), ('gravel', gravel), ('dirt', dirt),
]

# 谷の種類ごとの色の差し替え（名前 → 色の列）
THEME_PAL = {
    'ruin':    {'P_BRICKW': ['#7d807f', '#8f9291', '#a2a5a3', '#b4b7b4', '#c6c8c4', '#d6d8d3'], 'P_BRICKR': ['#8c867a', '#9e978a', '#b0a99a', '#c2bbab', '#d2cbbb'],
                'P_ROCK': ['#5e6466', '#6e7476', '#7f8587', '#909698', '#a1a7a9', '#b2b8b9'], 'P_ROCK2': ['#666660', '#77776f', '#88887f', '#99998f'], 'P_ROCK3': ['#3e4650', '#4a535e', '#57616d', '#65707c', '#737f8b'],
                'P_MORT': ['#5a5c5c', '#686a6a'], 'P_MOSS': ['#3e6a2a', '#4c8232', '#5c9a3a', '#6fb244', '#86c650', '#a2d864'],
                'P_WATER': ['#1e4a48', '#255a56', '#2e6a64', '#387a72', '#468c82'], 'P_GRAVEL': ['#7a7c7a', '#8a8c8a', '#9a9c9a', '#aaacaa']},
    'green':   {'P_MOSS': ['#24401a', '#2e5420', '#3b6a27', '#4b8030', '#5e973a', '#74ad45'], 'P_ROCK': ['#45473f', '#53564b', '#626558', '#727565', '#828673']},
    'flood':   {'P_ROCK': ['#3f4a4c', '#4c585a', '#5a6769', '#697779', '#7a888a'], 'P_MOSS': ['#294a3a', '#335c47', '#3f6f55', '#4d8364', '#5e9774', '#72ab86']},
    'crystal': {'P_ROCK': ['#2e3646', '#384256', '#444f66', '#515e77', '#5f6d88'], 'P_ROCK2': ['#343a52', '#3f4662', '#4b5373', '#586184'], 'P_ROCK3': ['#2b3c4a', '#35495a', '#41576b', '#4e667c'],
                'P_MOSS': ['#3b6a7a', '#4a8292', '#5c9aaa', '#72b2c0', '#8ccad5', '#a8e0e8'], 'P_FALL': ['#4fa8d8', '#76c4ea', '#a2dcf5', '#c9eefa', '#e8f8ff', '#ffffff'],
                'P_LEAFD': ['#2a5a78', '#33708f', '#3f88a8', '#4c9fc0', '#5cb6d6'], 'P_LEAFL': ['#5ab8d8', '#74cce6', '#90def2', '#aeecfa', '#ccf6ff', '#e6fcff']},
    'rot':     {'P_ROCK': ['#3e3640', '#4a404c', '#574c59', '#655867', '#736575'], 'P_MOSS': ['#3a2448', '#4a2c5c', '#5c3770', '#704384', '#865198', '#9c62ac'],
                'P_LEAFD': ['#5a1e22', '#70262a', '#883034', '#a03c3e', '#b84a4a'], 'P_LEAFL': ['#a8604a', '#bc7458', '#cc8a68', '#dca07a', '#e8b890', '#f2d0a8'],
                'P_VINE': ['#2c2038', '#382848', '#46335a', '#55406c', '#664e80'], 'P_WATER': ['#2a2034', '#33283f', '#3d304a', '#483957', '#544366']},
    'ancient': {'P_BRICKW': ['#5a554e', '#6b655d', '#7c756c', '#8d867b', '#9e968a', '#afa698']},
    'heat':    {'P_ROCK': ['#2a2220', '#352b28', '#413430', '#4e3e39', '#5b4842'], 'P_ROCK2': ['#3a241c', '#4a2d22', '#5a372a', '#6b4232'], 'P_ROCK3': ['#262326', '#302c30', '#3b363b', '#474147'],
                'P_MOSS': ['#3a3330', '#4a413c', '#5a5049', '#6b5f57', '#7c6f66', '#8e8075'], 'P_WATER': ['#c03810', '#d84a14', '#ee6a1c', '#ff8a28', '#ffb040'],
                'P_FALL': ['#a02a08', '#cc3e0c', '#ee5a14', '#ff8424', '#ffb244', '#ffe080'], 'P_BRICKW': ['#3e3632', '#4a403b', '#574b45', '#64574f', '#71635a', '#7e6f65'],
                'P_LEAFD': ['#3a2a20', '#4a3426', '#5a3f2e', '#6b4a36', '#7c5640'], 'P_LEAFL': ['#5a4030', '#6b4c38', '#7c5840', '#8e654a', '#a07254', '#b2805e']},
    'abyss':   {'P_ROCK': ['#141418', '#1b1b21', '#23232a', '#2c2c34', '#36363f'], 'P_ROCK2': ['#18161e', '#201d27', '#282431', '#312c3b'], 'P_ROCK3': ['#121820', '#18202a', '#1f2834', '#27313f'],
                'P_MOSS': ['#1c2a3a', '#22344a', '#2a405a', '#344d6c', '#3f5b80', '#4c6a94'], 'P_BRICKW': ['#222028', '#2a2832', '#33303c', '#3c3946', '#464250', '#504c5a'],
                'P_FALL': ['#4a4fa8', '#6268c4', '#8088dc', '#a2aaf0', '#c8ccfa', '#ecefff'], 'P_WATER': ['#0c0e1a', '#111424', '#171b30', '#1e233c', '#262c4a'],
                'P_VINE': ['#1a2638', '#203048', '#283b58', '#31476a', '#3b547c'], 'P_LEAFD': ['#202850', '#283264', '#323e7a', '#3e4b90', '#4c5aa6'], 'P_LEAFL': ['#5a64c0', '#6e78d0', '#848ede', '#9ca6ea', '#b6bef4', '#d0d6fc']},
}

def main(out=None, theme=None):
    out = out or sys.argv[1]; os.makedirs(out, exist_ok=True)
    for k, v in THEME_PAL.get(theme, {}).items(): globals()[k] = R(*v)
    cols = 8; rows = (len(TILES) + cols - 1) // cols
    atlas = Image.new('RGBA', (cols * N, rows * N)); meta = {'cols': cols, 'rows': rows, 'tiles': {}}
    for i, (name, fn) in enumerate(TILES):
        rng = np.random.default_rng(1000 + i)
        im = Image.fromarray(fn(rng), 'RGBA')
        atlas.paste(im, ((i % cols) * N, (i // cols) * N)); meta['tiles'][name] = [i % cols, i // cols]
    atlas.save(os.path.join(out, 'atlas.png')); json.dump(meta, open(os.path.join(out, 'atlas.json'), 'w'))
    s = 6; sheet = Image.new('RGB', (cols * (N * s + 8), rows * (N * s + 22)), (30, 30, 34)); d = ImageDraw.Draw(sheet)
    for i, (name, _) in enumerate(TILES):
        c, r = meta['tiles'][name]; t = atlas.crop((c * N, r * N, c * N + N, r * N + N)).resize((N * s, N * s), Image.NEAREST)
        bg = Image.new('RGB', t.size, (120, 150, 190)); bg.paste(t, (0, 0), t)
        x, y = (i % cols) * (N * s + 8), (i // cols) * (N * s + 22); sheet.paste(bg, (x, y)); d.text((x, y + N * s + 4), name, fill=(230, 230, 230))
    sheet.save(os.path.join(out, 'sheet.png'))

if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None)
