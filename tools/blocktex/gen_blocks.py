"""16x16 のブロックテクスチャを描く（オリジナルの配色・模様。明るく温かい色、まとまった模様、積み木のふち）。

python3 tools/blocktex/gen_blocks.py <出力フォルダ> [確認画像フォルダ]
  <出力>/<name>.png   … 16x16 のテクスチャ 1 枚ずつ
  <出力>/atlas.png    … 全部を 4x4 に並べた 64x64 のアトラス（Unity 用）
  <出力>/atlas.json   … アトラスの並び（名前 → 列・行）
  <確認>/sheet.png    … 拡大した一覧（名前つき）
  <確認>/scene.png    … ブロックを積んだ見本
乱数は固定なので何度描いても同じ絵になる。
"""
import json, os, sys
import numpy as np
from PIL import Image, ImageDraw

N = 16

def hexc(h):
    h = h.lstrip('#'); return tuple(int(h[i:i+2], 16) for i in (0, 2, 4))

def ramp(*hs):
    return [hexc(h) for h in hs]

def paint(idx, pal, alpha=None):
    """idx（0..len(pal)-1 の 16x16）をパレットで塗る。"""
    idx = np.clip(idx, 0, len(pal) - 1)
    img = np.zeros((N, N, 4), np.uint8)
    for i, c in enumerate(pal):
        img[idx == i, :3] = c
    img[..., 3] = 255 if alpha is None else alpha
    return img

def noise(rng, scale=1.0):
    return rng.random((N, N)) * scale

def smooth_noise(rng, cell=4):
    """タイルしてもつながる、ぼかしたノイズ。"""
    g = rng.random((N // cell, N // cell))
    out = np.zeros((N, N))
    for y in range(N):
        for x in range(N):
            fx, fy = x / cell, y / cell
            x0, y0 = int(fx) % g.shape[1], int(fy) % g.shape[0]
            x1, y1 = (x0 + 1) % g.shape[1], (y0 + 1) % g.shape[0]
            tx, ty = fx - int(fx), fy - int(fy)
            a = g[y0, x0] * (1 - tx) + g[y0, x1] * tx
            b = g[y1, x0] * (1 - tx) + g[y1, x1] * tx
            out[y, x] = a * (1 - ty) + b * ty
    return out

def quant(v, levels, lo=None, hi=None):
    lo = v.min() if lo is None else lo
    hi = v.max() if hi is None else hi
    t = (v - lo) / max(hi - lo, 1e-6)
    return np.clip((t * levels).astype(int), 0, levels - 1)

# ---- パレット（明るく温かい・コントラストやわらかめで親しみやすく） ----
P_GRASS = ramp('#5fa44a', '#6fb853', '#82c95e', '#98d86c', '#b2e57f')
P_DIRT  = ramp('#8a5d3f', '#9b6b49', '#ad7c55', '#bf8e63', '#d0a173')
P_STONE = ramp('#8c8f9a', '#9da0aa', '#afb2bb', '#c1c3cb', '#d3d5dc')
P_SAND  = ramp('#e7c98f', '#efd49c', '#f5deab', '#f9e7bb', '#fdf0cd')
P_BARK  = ramp('#6e4a32', '#7f583c', '#916748', '#a37755')
P_RING  = ramp('#d39f62', '#e2b072', '#eec184', '#f7d398')
P_PLANK = ramp('#b57c45', '#c58b50', '#d49b5d', '#e1ac6c', '#ecbe80')
P_LEAF  = ramp('#3f8a46', '#4c9d4f', '#5cb05a', '#70c468', '#8ad77b')
P_WATER = ramp('#3f86d0', '#4b95db', '#5aa5e4', '#6fb6ec', '#a5d6f7')
P_BRICK = ramp('#c0594a', '#d06a56', '#de7d66', '#e99379')
P_MORTAR= ramp('#e3d6c4', '#f0e6d8')
P_SNOW  = ramp('#dbe8f5', '#e7f0f9', '#f1f6fc', '#ffffff')
P_GRAVEL= ramp('#948b84', '#a59c95', '#b6aea7', '#c7c0b9', '#d8d2cc')
P_GLASS = ramp('#a8dcef', '#d4f0fa', '#ffffff')
P_ORE   = ramp('#3fbfb0', '#62dccb', '#b5fff2')   # オリジナルの青緑の鉱石
P_CLAY  = ramp('#a9a3c4', '#b6b0cf', '#c3bed9', '#d0cce3')
P_FLOWER= ramp('#ffd54a', '#ff8fa3', '#ffffff', '#f2a23a')

def soft(rng, smooth=0.75, cell=4):
    """ざらざらを減らした、まとまりのあるノイズ（ドットが散らばらない）。"""
    return smooth_noise(rng, cell) * smooth + noise(rng) * (1 - smooth)

def bevel(img, light=1.12, dark=0.86, keep_alpha=True):
    """おもちゃの積み木のような、ふちの明暗（上・左が明るく、下・右が暗い）。"""
    a = img.astype(float)
    a[0, :, :3] *= light; a[:, 0, :3] *= light
    a[N - 1, :, :3] *= dark; a[:, N - 1, :3] *= dark
    return np.clip(a, 0, 255).astype(np.uint8)

def blob(idx, x, y, v, shape):
    for dx, dy in shape:
        idx[(y + dy) % N, (x + dx) % N] = v

ROUND = [(0, 0), (1, 0), (0, 1), (1, 1)]
PEBBLE = [(0, 0), (1, 0), (2, 0), (0, 1), (1, 1), (2, 1)]

def t_dirt(rng):
    idx = quant(soft(rng, 0.8), 4)
    idx = np.clip(idx, 1, 3)
    # 丸い小石（明るい 2x2 に下の影）
    for _ in range(4):
        x, y = rng.integers(0, N, 2)
        blob(idx, x, y, 4, ROUND); idx[(y + 2) % N, x] = 0; idx[(y + 2) % N, (x + 1) % N] = 0
    return bevel(paint(idx, P_DIRT))

def flowers(img, rng, count):
    for _ in range(count):
        x, y = rng.integers(1, N - 2, 2)
        petal = P_FLOWER[1] if rng.random() < .5 else P_FLOWER[2]
        for dx, dy in ((0, -1), (-1, 0), (1, 0), (0, 1)):
            img[y + dy, x + dx, :3] = petal
        img[y, x, :3] = P_FLOWER[0]

def t_grass_top(rng):
    idx = quant(soft(rng, 0.85, 8), 4) + 1
    # 草の房（明るい V の字）
    for _ in range(7):
        x, y = rng.integers(0, N, 2)
        idx[y, x] = 4; idx[(y - 1) % N, (x - 1) % N] = 4; idx[(y - 1) % N, (x + 1) % N] = 4
        idx[(y + 1) % N, x] = 1
    img = paint(idx, P_GRASS)
    flowers(img, rng, 2)
    return bevel(img, 1.06, 0.93)   # 草の上は格子が目立たないよう弱め

def t_grass_side(rng):
    img = t_dirt(rng)
    top = t_grass_top(rng)
    # 上の草の縁：丸くたれる帯（とがらせない）
    wave = [4, 4, 5, 5, 5, 4, 4, 3, 3, 4, 5, 6, 5, 4, 4, 4]
    for x in range(N):
        d = wave[x]
        img[:d, x] = top[:d, x]
        img[d - 1, x, :3] = P_GRASS[1]
        img[d, x, :3] = P_DIRT[0]       # 草の下にやわらかい影
    img[0, :, :3] = np.clip(img[0, :, :3].astype(float) * 1.1, 0, 255)
    return img

def t_stone(rng):
    idx = quant(soft(rng, 0.85), 3) + 1
    # 丸っこい明るい面と影
    for _ in range(4):
        x, y = rng.integers(0, N, 2)
        blob(idx, x, y, 4, PEBBLE); blob(idx, x, y + 2, 0, [(0, 0), (1, 0), (2, 0)])
    return bevel(paint(idx, P_STONE))

def t_cobble(rng):
    # ボロノイで丸い石を並べる（石ごとに明るさを変え、上に光、下に影）
    pts = [(rng.random() * N, rng.random() * N, int(rng.integers(2, 4))) for _ in range(8)]
    idx = np.zeros((N, N), int)
    for y in range(N):
        for x in range(N):
            ds = []
            for (px, py, sh) in pts:
                dx = (x - px + N / 2) % N - N / 2; dy = (y - py + N / 2) % N - N / 2
                ds.append((dx * dx + dy * dy, dx, dy, sh))
            ds.sort()
            edge = ds[1][0] ** .5 - ds[0][0] ** .5
            _, dx, dy, sh = ds[0]
            if edge < 1.0: idx[y, x] = 0
            elif dy < -1.5 and dx < 1: idx[y, x] = min(4, sh + 1)   # 上の光
            elif dy > 1.5: idx[y, x] = sh - 1                       # 下の影
            else: idx[y, x] = sh
    return bevel(paint(idx, P_STONE))

def t_sand(rng):
    idx = quant(soft(rng, 0.85, 8), 3) + 1
    # 風紋：ゆるい弧
    for y0 in (3, 10):
        for x in range(N):
            y = y0 + (1 if 4 <= x % 8 <= 6 else 0)
            if x % 8 != 7: idx[y % N, x] = 0
            idx[(y - 1) % N, x] = max(idx[(y - 1) % N, x], 3)
    for _ in range(3):
        x, y = rng.integers(0, N, 2); idx[y, x] = 4
    return bevel(paint(idx, P_SAND))

def t_log_side(rng):
    idx = np.zeros((N, N), int)
    cols = [2, 2, 1, 2, 3, 3, 2, 1, 2, 2, 3, 2, 1, 2, 3, 2]
    for x in range(N): idx[:, x] = cols[x]
    # 樹皮の筋（短く、間を空けて）
    for x in (2, 7, 12):
        y0 = int(rng.integers(0, N))
        for k in range(5): idx[(y0 + k) % N, x] = 0
    # 丸い節
    x, y = 9, 6
    blob(idx, x, y, 0, ROUND); idx[y - 1, x] = 3; idx[y - 1, x + 1] = 3
    return bevel(paint(idx, P_BARK), 1.06, 0.9)

def t_log_top(rng):
    idx = np.zeros((N, N), int)
    c = 7.5
    for y in range(N):
        for x in range(N):
            r = ((x - c) ** 2 + (y - c) ** 2) ** .5     # 丸い年輪
            r = max(r, max(abs(x - c), abs(y - c)) * 0.92)
            idx[y, x] = -1 if r > 6.6 else 3 - int(r / 1.7) % 3
    img = paint(np.clip(idx, 0, 3), P_RING)
    bark = t_log_side(rng)
    img[idx < 0] = bark[idx < 0]
    img[7:9, 7:9, :3] = P_RING[1]
    return img

def t_planks(rng):
    idx = np.zeros((N, N), int)
    for row in range(4):
        y0 = row * 4
        shade = [2, 3, 2, 3][row]
        idx[y0:y0 + 4, :] = shade
        idx[y0, :] = shade + 1                   # 板の上の縁は明るく
        idx[y0 + 3, :] = 0                       # 継ぎ目の影
        cut = (row * 7 + 3) % N                  # 板の端を段ごとにずらす
        idx[y0:y0 + 3, cut] = 1
        # 木目（短い線をひとつ）
        x = int(rng.integers(0, N - 5)); yy = y0 + int(rng.integers(1, 3))
        for k in range(4): idx[yy, (x + k) % N] = shade - 1
    return bevel(paint(idx, P_PLANK))

def t_leaves(rng):
    idx = np.full((N, N), 1, int)
    alpha = np.full((N, N), 255, np.uint8)
    # 丸い葉の房：明るい上、暗い下
    for cy in (2, 6, 10, 14):
        for cx in range(((cy // 4) % 2) * 2, N, 4):
            for dy in range(-1, 2):
                for dx in range(-1, 2):
                    if abs(dx) + abs(dy) == 2: continue
                    v = 4 if dy < 0 else 3 if dy == 0 else 2
                    idx[(cy + dy) % N, (cx + dx) % N] = v
    # 小さなすき間（カットアウト）をいくつか
    for _ in range(6):
        x, y = rng.integers(0, N, 2)
        if idx[y, x] == 1: alpha[y, x] = 0
    # 赤い木の実
    img = paint(idx, P_LEAF, alpha)
    for _ in range(2):
        x, y = rng.integers(1, N - 1, 2)
        img[y, x, :3] = (232, 84, 84); img[y, x, 3] = 255
        img[y - 1, x, :3] = (255, 160, 150)
    return img

def t_water(rng):
    idx = quant(smooth_noise(rng, 8), 2) + 1
    # 丸い波（∪ の形）
    for (x0, y0) in ((1, 3), (9, 6), (4, 11), (12, 13)):
        for dx, dy in ((0, 0), (1, 1), (2, 1), (3, 0)):
            idx[(y0 + dy) % N, (x0 + dx) % N] = 4
        idx[(y0 + 2) % N, (x0 + 1) % N] = 3; idx[(y0 + 2) % N, (x0 + 2) % N] = 3
    alpha = np.full((N, N), 205, np.uint8)
    return paint(idx, P_WATER, alpha)

def t_brick(rng):
    pal = P_BRICK + P_MORTAR
    idx = np.zeros((N, N), int) + 5             # 5 = 明るい目地
    for row in range(4):
        y0 = row * 4
        off = 0 if row % 2 == 0 else 4
        for b in range(2):
            x0 = (off + b * 8) % N
            shade = int(rng.integers(1, 3))
            for y in range(y0, y0 + 3):
                for k in range(7):
                    idx[y, (x0 + k) % N] = shade
            for k in range(7): idx[y0, (x0 + k) % N] = 3          # 上の縁の光
            idx[y0 + 2, (x0 + 5) % N] = 0; idx[y0 + 2, (x0 + 6) % N] = 0   # 右下の影
            idx[y0, x0 % N] = shade                                # 角を少し丸める
            idx[y0, (x0 + 6) % N] = shade
    return bevel(paint(idx, pal))

def t_snow(rng):
    idx = quant(soft(rng, 0.9, 8), 3) + 1
    # きらっと光る粒
    for _ in range(3):
        x, y = rng.integers(1, N - 1, 2)
        idx[y, x] = 3; idx[y - 1, x] = 2; idx[y + 1, x] = 2; idx[y, x - 1] = 2; idx[y, x + 1] = 2
    return bevel(paint(idx, P_SNOW), 1.0, 0.92)

def t_gravel(rng):
    idx = quant(soft(rng, 0.7), 3) + 1
    # 丸い粒（光と影つき）
    for _ in range(9):
        x, y = rng.integers(0, N, 2)
        blob(idx, x, y, int(rng.integers(3, 5)), ROUND)
        idx[(y + 2) % N, x] = 0; idx[(y + 2) % N, (x + 1) % N] = 0
    return bevel(paint(idx, P_GRAVEL))

def t_glass(rng):
    idx = np.zeros((N, N), int)
    alpha = np.full((N, N), 45, np.uint8)
    for i in range(N):                           # 太めでやわらかい枠
        for (y, x) in ((0, i), (N - 1, i), (i, 0), (i, N - 1)):
            idx[y, x] = 0; alpha[y, x] = 255
        for (y, x) in ((1, i), (i, 1)):
            idx[y, x] = 1; alpha[y, x] = 180
    for k in range(4):                           # 光の筋
        for d in (0, 1):
            y, x = 3 + k, 7 - k + d
            idx[y, x] = 2; alpha[y, x] = 230
    idx[4, 10] = 2; alpha[4, 10] = 230
    idx[11, 12] = 2; alpha[11, 12] = 170; idx[12, 11] = 2; alpha[12, 11] = 170
    return paint(idx, P_GLASS, alpha)

def t_ore(rng):
    img = t_stone(rng)
    # 青緑の宝石（ひし形）ときらめき
    for (x, y) in ((3, 4), (10, 3), (6, 10), (12, 11)):
        for dx, dy, c in ((0, -1, 2), (-1, 0, 1), (0, 0, 2), (1, 0, 1), (0, 1, 0)):
            img[(y + dy) % N, (x + dx) % N, :3] = P_ORE[c]
    img[2, 13, :3] = (255, 255, 255)
    return img

def t_clay(rng):
    idx = quant(soft(rng, 0.85), 3) + 1
    for y in (5, 10):
        idx[y, :] = np.minimum(idx[y, :], 1)
    return bevel(paint(idx, P_CLAY))

BLOCKS = [
    ('grass_top', t_grass_top), ('grass_side', t_grass_side), ('dirt', t_dirt), ('stone', t_stone),
    ('cobble', t_cobble), ('sand', t_sand), ('log_side', t_log_side), ('log_top', t_log_top),
    ('planks', t_planks), ('leaves', t_leaves), ('water', t_water), ('brick', t_brick),
    ('snow', t_snow), ('gravel', t_gravel), ('glass', t_glass), ('ore', t_ore),
]
# 1 つのブロックの面ごとの割り当て（top, side, bottom）
FACES = {
    'grass': ('grass_top', 'grass_side', 'dirt'), 'dirt': ('dirt',) * 3, 'stone': ('stone',) * 3,
    'cobble': ('cobble',) * 3, 'sand': ('sand',) * 3, 'log': ('log_top', 'log_side', 'log_top'),
    'planks': ('planks',) * 3, 'leaves': ('leaves',) * 3, 'water': ('water',) * 3, 'brick': ('brick',) * 3,
    'snow': ('snow',) * 3, 'gravel': ('gravel',) * 3, 'glass': ('glass',) * 3, 'ore': ('ore',) * 3,
}

def main():
    out = sys.argv[1]; prev = sys.argv[2] if len(sys.argv) > 2 else None
    os.makedirs(out, exist_ok=True)
    tex = {}
    for i, (name, fn) in enumerate(BLOCKS):
        rng = np.random.default_rng(1000 + i * 17)
        tex[name] = fn(rng)
        Image.fromarray(tex[name], 'RGBA').save(os.path.join(out, name + '.png'))
    cols = 4
    atlas = np.zeros((N * cols, N * cols, 4), np.uint8)
    layout = {}
    for i, (name, _) in enumerate(BLOCKS):
        c, r = i % cols, i // cols
        atlas[r * N:(r + 1) * N, c * N:(c + 1) * N] = tex[name]
        layout[name] = [c, r]
    Image.fromarray(atlas, 'RGBA').save(os.path.join(out, 'atlas.png'))
    with open(os.path.join(out, 'atlas.json'), 'w') as f:
        json.dump({'tile': N, 'cols': cols, 'rows': cols, 'tiles': layout, 'blocks': FACES}, f, indent=1)
    if prev:
        os.makedirs(prev, exist_ok=True)
        sheet_preview(tex, os.path.join(prev, 'sheet.png'))
        scene_preview(tex, os.path.join(prev, 'scene.png'))

def checker(w, h, s=8):
    a = np.zeros((h, w, 3), np.uint8) + 60
    for y in range(h):
        for x in range(w):
            if (x // s + y // s) % 2: a[y, x] = 80
    return a

def sheet_preview(tex, path):
    S = 8; pad = 12; lab = 18; cols = 4
    cell = N * S
    W = cols * (cell * 2 + pad) + pad
    rows = (len(BLOCKS) + cols - 1) // cols
    H = rows * (cell + lab + pad) + pad
    canvas = Image.new('RGB', (W, H), (40, 40, 44))
    d = ImageDraw.Draw(canvas)
    for i, (name, _) in enumerate(BLOCKS):
        c, r = i % cols, i // cols
        x0 = pad + c * (cell * 2 + pad); y0 = pad + r * (cell + lab + pad)
        bg = Image.fromarray(checker(cell, cell))
        t = Image.fromarray(tex[name], 'RGBA').resize((cell, cell), Image.NEAREST)
        bg.paste(t, (0, 0), t)
        canvas.paste(bg, (x0, y0))
        # 2x2 で並べてつながりを見る
        tile2 = np.tile(tex[name], (2, 2, 1))
        bg2 = Image.fromarray(checker(cell, cell))
        t2 = Image.fromarray(tile2, 'RGBA').resize((cell, cell), Image.NEAREST)
        bg2.paste(t2, (0, 0), t2)
        canvas.paste(bg2, (x0 + cell + 2, y0))
        d.text((x0, y0 + cell + 3), name + '  (1 / 2x2)', fill=(230, 230, 230))
    canvas.save(path)

def scene_preview(tex, path):
    """斜め上から見た積み木（等角投影）で、面の組み合わせを確かめる。"""
    S = 3                       # 1 テクセル = 3px
    B = N * S                   # ブロック 1 辺の画面上の幅
    def face_img(name, shade):
        a = tex[name].astype(float); a[..., :3] *= shade
        return np.clip(a, 0, 255).astype(np.uint8)
    W, H = 900, 640
    img = Image.new('RGB', (W, H), (172, 214, 240))
    # ワールド：地面の草、川、砂、木、家
    world = {}
    for x in range(10):
        for z in range(10):
            world[(x, 0, z)] = 'stone' if (x + z) % 7 == 0 else 'dirt'
            world[(x, 1, z)] = 'grass'
    for z in range(10):
        world[(6, 1, z)] = 'water'; world[(5, 1, z)] = 'sand'; world[(7, 1, z)] = 'sand'
    world[(2, 1, 2)] = 'gravel'; world[(3, 1, 2)] = 'gravel'
    for y in range(2, 6): world[(2, y, 7)] = 'log'
    for dx in (-1, 0, 1):
        for dz in (-1, 0, 1):
            for y in (5, 6):
                if (dx, dz) != (0, 0) or y == 6: world[(2 + dx, y, 7 + dz)] = 'leaves'
    world[(2, 7, 7)] = 'leaves'
    for x in range(8, 10):
        for z in range(1, 4):
            for y in range(2, 4):
                if x == 8 or z in (1, 3): world[(x, y, z)] = 'brick' if y == 2 else 'planks'
    world[(8, 3, 2)] = 'glass'
    for x in range(8, 10):
        for z in range(1, 4): world[(x, 4, z)] = 'planks'
    world[(0, 2, 0)] = 'cobble'; world[(0, 3, 0)] = 'cobble'; world[(1, 2, 0)] = 'ore'
    world[(0, 2, 1)] = 'snow'; world[(4, 2, 4)] = 'stone'
    # 等角投影の 3 面を affine で描く
    ox, oy = W // 2, 140
    def proj(x, y, z):
        return (ox + (x - z) * B * 0.86, oy + (x + z) * B * 0.5 - y * B)
    order = sorted(world, key=lambda p: (p[0] + p[2], p[1]))
    def draw_face(a, corners):
        # corners: 画面上の (左上, 右上, 左下) に対応するテクスチャの (0,0),(16,0),(0,16)
        p0, p1, p2 = corners
        im = Image.fromarray(a, 'RGBA')
        # 逆変換: 画面 (X,Y) → テクスチャ (u,v)
        ax, ay = (p1[0] - p0[0]) / N, (p1[1] - p0[1]) / N
        bx, by = (p2[0] - p0[0]) / N, (p2[1] - p0[1]) / N
        det = ax * by - ay * bx
        ia, ib, ic, id_ = by / det, -bx / det, -ay / det, ax / det
        coeffs = (ia, ib, -(ia * p0[0] + ib * p0[1]), ic, id_, -(ic * p0[0] + id_ * p0[1]))
        layer = im.transform((W, H), Image.AFFINE, coeffs, resample=Image.NEAREST)
        mask = Image.new('L', (W, H), 0)
        p3 = (p1[0] + p2[0] - p0[0], p1[1] + p2[1] - p0[1])
        ImageDraw.Draw(mask).polygon([p0, p1, p3, p2], fill=255)
        alpha = Image.fromarray(np.minimum(np.array(layer)[..., 3], np.array(mask)))
        img.paste(layer.convert('RGB'), (0, 0), alpha)
    for (x, y, z) in order:
        b = world[(x, y, z)]
        top, side, _ = FACES[b]
        if world.get((x, y + 1, z)) not in (None, 'glass', 'leaves', 'water') and b != 'water': pass
        else:
            draw_face(face_img(top, 1.0), (proj(x, y + 1, z), proj(x + 1, y + 1, z), proj(x, y + 1, z + 1)))
        if world.get((x, y, z + 1)) in (None, 'glass', 'leaves', 'water') and not (b == 'water' and world.get((x, y, z + 1)) == 'water'):
            draw_face(face_img(side, 0.78), (proj(x, y + 1, z + 1), proj(x + 1, y + 1, z + 1), proj(x, y, z + 1)))
        if world.get((x + 1, y, z)) in (None, 'glass', 'leaves', 'water') and not (b == 'water' and world.get((x + 1, y, z)) == 'water'):
            draw_face(face_img(side, 0.62), (proj(x + 1, y + 1, z + 1), proj(x + 1, y + 1, z), proj(x + 1, y, z + 1)))
    img.save(path)

if __name__ == '__main__':
    main()
