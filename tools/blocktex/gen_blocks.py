"""16x16 のブロックテクスチャを描く（オリジナルの配色・模様）。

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
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lobby_tiles import LOBBY_BLOCKS, EMISSIVE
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

# ---- パレット（少し温かく、彩度ひかえめ） ----
P_GRASS = ramp('#3f6b2f', '#4f8236', '#62983f', '#7aad4a', '#93c25a')
P_DIRT  = ramp('#5a3d29', '#6b4a32', '#7d593c', '#8f6a48', '#a27c57')
P_STONE = ramp('#5d6066', '#6e7178', '#80838a', '#93969c', '#a7a9ae')
P_SAND  = ramp('#c9ad78', '#d6bb85', '#e0c793', '#e9d3a3', '#f1dfb4')
P_BARK  = ramp('#3e2a1c', '#4d3524', '#5e422d', '#6f5037')
P_RING  = ramp('#9a7548', '#ad8656', '#bf9864', '#d0aa75')
P_PLANK = ramp('#7a5530', '#8c6338', '#9e7343', '#b0844f', '#c09460')
P_LEAF  = ramp('#24502c', '#2f6436', '#3c7a41', '#4c904d', '#62a65c')
P_WATER = ramp('#2a5c9c', '#3369ab', '#3d77b9', '#4d88c6', '#6aa0d4')
P_BRICK = ramp('#7e3a2e', '#93463a', '#a65446', '#b86655')
P_MORTAR= ramp('#a79e91', '#bdb4a6')
P_SNOW  = ramp('#cfd9e4', '#dde5ee', '#e9eff5', '#f5f8fb')
P_GRAVEL= ramp('#6b6560', '#7d7771', '#8f8983', '#a29c96', '#b6b0aa')
P_GLASS = ramp('#bfe0ea', '#dff1f6', '#ffffff')
P_ORE   = ramp('#4fb3a6', '#6fd1c2', '#a6eee2')   # オリジナルの青緑の鉱石
P_CLAY  = ramp('#8e8aa0', '#9b97ad', '#a9a5ba', '#b7b3c7')

def t_dirt(rng):
    v = noise(rng) * 0.6 + smooth_noise(rng, 4) * 0.4
    idx = quant(v, 5)
    # 小石の点
    for _ in range(6):
        x, y = rng.integers(0, N, 2); idx[y, x] = 4
    return paint(idx, P_DIRT)

def t_grass_top(rng):
    v = noise(rng) * 0.55 + smooth_noise(rng, 8) * 0.45
    idx = quant(v, 5)
    # 短い草の筋（縦 2px の明るい点）
    for _ in range(10):
        x, y = rng.integers(0, N, 2); idx[y, x] = 4; idx[(y + 1) % N, x] = 3
    return paint(idx, P_GRASS)

def t_grass_side(rng):
    img = t_dirt(rng)
    top = t_grass_top(rng)
    # 上の草の縁：3〜5px の波打つ帯
    depth = 3 + (smooth_noise(rng, 4)[0] * 3).astype(int)
    for x in range(N):
        d = depth[x]
        img[:d, x] = top[:d, x]
        img[d, x, :3] = P_GRASS[0]       # 帯の下に濃い一列
    return img

def t_stone(rng, pal=None):
    """石：ざらざらの点ではなく、2〜4 ドットのかたまり（面）とひび数本で見せる。"""
    v = smooth_noise(rng, 4) * 0.62 + smooth_noise(rng, 8) * 0.30 + noise(rng) * 0.08
    idx = quant(v, 5)
    idx = np.clip(idx, 1, 3)
    # 明るい面のかけら（2x1〜2x2、上側に光）
    for _ in range(4):
        x, y = rng.integers(0, N, 2)
        w, h = int(rng.integers(2, 4)), int(rng.integers(1, 3))
        for dy in range(h):
            for dx in range(w):
                idx[(y + dy) % N, (x + dx) % N] = 4 if dy == 0 else 3
        for dx in range(w): idx[(y + h) % N, (x + dx) % N] = 1     # 下に影
    # ひび（斜めの暗い線、2 本）
    for _ in range(2):
        x, y = rng.integers(0, N, 2); sx = 1 if rng.random() < .5 else -1
        for k in range(int(rng.integers(3, 6))):
            idx[(y + k) % N, (x + (k // 2) * sx) % N] = 0
    return paint(idx, P_STONE if pal is None else pal)

def t_cobble(rng):
    # ボロノイで丸い石を並べる
    pts = [(rng.random() * N, rng.random() * N) for _ in range(9)]
    idx = np.zeros((N, N), int)
    for y in range(N):
        for x in range(N):
            ds = []
            for (px, py) in pts:
                dx = min(abs(x - px), N - abs(x - px)); dy = min(abs(y - py), N - abs(y - py))
                ds.append(dx * dx + dy * dy)
            ds.sort()
            edge = (ds[1] ** .5 - ds[0] ** .5)
            if edge < 0.9: idx[y, x] = 0
            else:
                shade = 4 - int(min(ds[0] ** .5 / 2.2, 3))   # 石の中心ほど明るい
                idx[y, x] = max(1, shade)
    return paint(idx, P_STONE)

def t_sand(rng):
    v = smooth_noise(rng, 8) * 0.3 + noise(rng) * 0.7
    idx = quant(v, 5)
    idx = np.where(idx == 0, 1, idx)
    # 風紋：ゆるい横の帯
    for y in (4, 11):
        for x in range(N):
            if (x + y) % 5 < 3: idx[(y + (x // 6)) % N, x] = 0
    return paint(idx, P_SAND)

def t_log_side(rng):
    idx = np.zeros((N, N), int)
    for x in range(N):
        base = [1, 2, 1, 0, 2, 3, 2, 1, 0, 1, 2, 2, 1, 0, 2, 1][x]
        for y in range(N):
            idx[y, x] = base
    # 樹皮の割れ目（縦に途切れる暗い筋）と節
    for _ in range(5):
        x = rng.integers(0, N); y0 = rng.integers(0, N)
        for k in range(int(rng.integers(3, 8))): idx[(y0 + k) % N, x] = 0
    x, y = rng.integers(3, 13, 2)
    idx[y, x] = 0; idx[y, x + 1] = 0; idx[y - 1, x] = 3
    return paint(idx, P_BARK)

def t_log_top(rng):
    img = paint(np.zeros((N, N), int), P_RING)
    idx = np.zeros((N, N), int)
    c = 7.5
    for y in range(N):
        for x in range(N):
            r = max(abs(x - c), abs(y - c))          # 四角い年輪（ドット絵らしく）
            idx[y, x] = 3 - int(r) % 3 if r < 7 else 0
            if r >= 7: idx[y, x] = -1
    img = paint(np.clip(idx, 0, 3), P_RING)
    bark = t_log_side(rng)
    img[idx < 0] = bark[idx < 0]
    img[7:9, 7:9, :3] = P_RING[0]
    return img

def t_planks(rng):
    idx = np.zeros((N, N), int)
    for row in range(4):
        y0 = row * 4
        shade = [2, 3, 2, 3][row]
        idx[y0:y0 + 4, :] = shade
        idx[y0 + 3, :] = 0                       # 板の継ぎ目（下の影）
        idx[y0, :] = np.maximum(idx[y0, :], 4) if row % 2 == 0 else idx[y0, :]
        cut = (row * 7 + 3) % N                  # 板の端（縦の切れ目）を段ごとにずらす
        idx[y0:y0 + 3, cut] = 1
        # 木目
        for _ in range(2):
            x = rng.integers(0, N); yy = y0 + int(rng.integers(1, 3))
            for k in range(int(rng.integers(2, 5))): idx[yy, (x + k) % N] = 1
        # 釘
        nx = (cut + 2) % N
        idx[y0 + 1, nx] = 0
    return paint(idx, P_PLANK)

def t_leaves(rng):
    v = smooth_noise(rng, 4) * 0.5 + noise(rng) * 0.5
    idx = quant(v, 5)
    alpha = np.full((N, N), 255, np.uint8)
    holes = noise(rng) < 0.12                    # すきま（カットアウト）
    alpha[holes] = 0
    # 葉の房のハイライト
    for _ in range(8):
        x, y = rng.integers(0, N - 1, 2); idx[y, x] = 4; idx[y + 1, x + 1] = 3
    return paint(idx, P_LEAF, alpha)

def t_water(rng):
    idx = np.full((N, N), 2, int)
    v = smooth_noise(rng, 8)
    idx = quant(v, 3) + 1
    # 波頭（ゆるい横の明るい線）
    for y in (2, 7, 12):
        for x in range(N):
            if (x + y * 3) % 8 < 4: idx[(y + (x % 8 > 3)) % N, x] = 4
    alpha = np.full((N, N), 200, np.uint8)
    return paint(idx, P_WATER, alpha)

def t_brick(rng):
    idx = np.zeros((N, N), int) + 10            # 10 = 目地
    pal = P_BRICK + P_MORTAR
    for row in range(4):
        y0 = row * 4
        off = 0 if row % 2 == 0 else 4
        for b in range(2):
            x0 = (off + b * 8) % N
            shade = int(rng.integers(1, 3))
            for y in range(y0, y0 + 3):
                for k in range(7):
                    x = (x0 + k) % N
                    idx[y, x] = shade
            for k in range(7): idx[y0, (x0 + k) % N] = 3 if shade == 2 else 2   # 上の縁の明るさ
            idx[y0 + 2, (x0 + 6) % N] = 0
            # 小さな欠け
            idx[y0 + int(rng.integers(0, 3)), (x0 + int(rng.integers(1, 6))) % N] = 0
    idx[idx == 10] = 4
    # 目地のかげ
    return paint(idx, pal)

def t_snow(rng):
    v = smooth_noise(rng, 8) * 0.6 + noise(rng) * 0.4
    idx = quant(v, 4)
    for _ in range(6):
        x, y = rng.integers(0, N, 2); idx[y, x] = 3
    return paint(idx, P_SNOW)

def t_gravel(rng):
    idx = quant(noise(rng), 5)
    # 粒（2x2 の明暗）
    for _ in range(14):
        x, y = rng.integers(0, N - 1, 2)
        idx[y, x] = 4; idx[y, x + 1] = 3; idx[y + 1, x] = 2; idx[y + 1, x + 1] = 0
    return paint(idx, P_GRAVEL)

def t_glass(rng):
    idx = np.zeros((N, N), int)
    alpha = np.zeros((N, N), np.uint8)
    # 枠
    for i in range(N):
        for (y, x) in ((0, i), (N - 1, i), (i, 0), (i, N - 1)):
            idx[y, x] = 0; alpha[y, x] = 255
    # 斜めの光の筋
    for k in range(4):
        for d in (0, 1):
            y, x = 3 + k, 6 - k + d
            idx[y, x] = 2; alpha[y, x] = 200
    for k in range(2):
        y, x = 10 + k, 12 - k
        idx[y, x] = 1; alpha[y, x] = 160
    alpha[(alpha == 0)] = 40
    return paint(idx, P_GLASS, alpha)

def t_ore(rng):
    img = t_stone(rng)
    # 青緑の結晶（3〜4 個の小さなかたまり）
    for _ in range(4):
        x, y = rng.integers(2, 13, 2)
        shape = [(0, 0), (1, 0), (0, 1), (1, 1), (2, 1)] if rng.random() < .5 else [(0, 0), (1, 0), (1, 1), (0, 1), (1, -1)]
        for i, (dx, dy) in enumerate(shape):
            c = P_ORE[2] if i == 0 else P_ORE[1] if i < 3 else P_ORE[0]
            img[(y + dy) % N, (x + dx) % N, :3] = c
        img[(y + 2) % N, (x + 1) % N, :3] = P_STONE[0]
    return img

def t_clay(rng):
    idx = quant(smooth_noise(rng, 4) * 0.7 + noise(rng) * 0.3, 4)
    for y in (5, 10):                                # 層の筋
        idx[y, :] = np.minimum(idx[y, :], 1)
    return paint(idx, P_CLAY)

# ---- 鉱山用（鉱石と深い層の石）。鉱石は石の上に、鉱石ごとの形と色の粒を乗せる ----
P_HARD  = ramp('#4a4d57', '#585b66', '#676a76', '#777a86', '#888b97')   # 熱の層の硬い石
P_BLACK = ramp('#1f1d26', '#28252f', '#312e3a', '#3b3745', '#474253')   # 深淵の黒い岩
P_COAL  = ramp('#1b1b1f', '#2a2a30', '#3d3d45')
P_COPPER= ramp('#9a4f2a', '#c96f3c', '#eb9a62')
P_IRON  = ramp('#8a6d5a', '#b8957e', '#dcc0ab')
P_SILVER= ramp('#9aa3b0', '#c8d0db', '#f4f8ff')
P_GOLD  = ramp('#b9851c', '#e6b42f', '#ffe27a')
P_DIAM  = ramp('#3fb7d9', '#7fe0f5', '#e2fbff')
P_RED   = ramp('#a3242e', '#e04a4a', '#ff9c8a')
P_RAIN  = [ramp('#e0475b', '#ff8a8a', '#ffd0d0'), ramp('#e0b347', '#ffe08a', '#fff5cf'),
           ramp('#47c26a', '#8af0a5', '#d6ffe0'), ramp('#4774e0', '#8ab0ff', '#d6e3ff'),
           ramp('#9a47e0', '#c88aff', '#efd6ff')]

def ore_on(base, rng, pal, style):
    img = base.copy()
    def put(x, y, c): img[y % N, x % N, :3] = c
    if style == 'flecks':          # 石炭：角ばった黒いかけら
        for _ in range(6):
            x, y = rng.integers(1, 14, 2)
            for dx, dy in ((0, 0), (1, 0), (0, 1), (1, 1)): put(x + dx, y + dy, pal[0])
            put(x, y, pal[2]); put(x + 2, y + 1, pal[1])
    elif style == 'nugget':        # 銅・鉄・金：丸い粒（左上が光り、右下が影）
        for _ in range(5):
            x, y = rng.integers(1, 14, 2)
            for dx, dy in ((1, 0), (0, 1), (1, 1), (2, 1), (1, 2)): put(x + dx, y + dy, pal[1])
            put(x + 1, y + 1, pal[2]); put(x + 1, y, pal[2]); put(x + 2, y + 2, pal[0]); put(x + 1, y + 3, P_STONE[0])
    elif style == 'vein':          # 銀：細い筋
        for _ in range(3):
            x, y = rng.integers(0, N, 2)
            for k in range(5):
                put(x + k, y + (k // 2), pal[1]); put(x + k, y + (k // 2) - 1, pal[2] if k % 2 else pal[1])
                put(x + k, y + (k // 2) + 1, pal[0])
    elif style == 'gem':           # ダイヤ・赤い結晶：ひし形の宝石
        for _ in range(4):
            x, y = rng.integers(2, 13, 2)
            for dx, dy, c in ((0, -1, 2), (-1, 0, 1), (0, 0, 2), (1, 0, 1), (0, 1, 0)): put(x + dx, y + dy, pal[c])
            put(x + 1, y + 1, P_STONE[0])
    elif style == 'rainbow':       # 虹色の宝石：色ちがいのひし形
        for i in range(5):
            x, y = 2 + (i * 5) % 13, 2 + (i * 7) % 12
            q = P_RAIN[i]
            for dx, dy, c in ((0, -1, 2), (-1, 0, 1), (0, 0, 2), (1, 0, 1), (0, 1, 0)): put(x + dx, y + dy, q[c])
    return img

def t_hardstone(rng): return t_stone(rng, P_HARD)
def t_blackrock(rng): return t_stone(rng, P_BLACK)
def mk_ore(pal, style, base='stone'):
    def f(rng):
        b = t_stone(rng, {'stone': None, 'hard': P_HARD, 'black': P_BLACK}[base])
        return ore_on(b, rng, pal, style)
    return f

BLOCKS = [
    ('grass_top', t_grass_top), ('grass_side', t_grass_side), ('dirt', t_dirt), ('stone', t_stone),
    ('cobble', t_cobble), ('sand', t_sand), ('log_side', t_log_side), ('log_top', t_log_top),
    ('planks', t_planks), ('leaves', t_leaves), ('water', t_water), ('brick', t_brick),
    ('snow', t_snow), ('gravel', t_gravel), ('glass', t_glass), ('ore', t_ore),
    # ここから鉱山用（後ろに足すだけにして、上の 16 枚の絵と並びは変えない）
    ('hardstone', t_hardstone), ('blackrock', t_blackrock),
    ('coal_ore', mk_ore(P_COAL, 'flecks')), ('copper_ore', mk_ore(P_COPPER, 'nugget')),
    ('iron_ore', mk_ore(P_IRON, 'nugget')), ('silver_ore', mk_ore(P_SILVER, 'vein')),
    ('gold_ore', mk_ore(P_GOLD, 'nugget', 'hard')), ('red_ore', mk_ore(P_RED, 'gem', 'hard')),
    ('diamond_ore', mk_ore(P_DIAM, 'gem', 'black')), ('rainbow_ore', mk_ore(None, 'rainbow', 'black')),
] + LOBBY_BLOCKS   # 拠点用（lobby_tiles.py）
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
    cols = 16                                  # 16x16 = 256 枚まで入る 256x256 のアトラス（MineMesher.ATLAS_COLS と同じ）
    atlas = np.zeros((N * cols, N * cols, 4), np.uint8)
    layout = {}
    for i, (name, _) in enumerate(BLOCKS):
        c, r = i % cols, i // cols
        atlas[r * N:(r + 1) * N, c * N:(c + 1) * N] = tex[name]
        layout[name] = [c, r]
    Image.fromarray(atlas, 'RGBA').save(os.path.join(out, 'atlas.png'))
    # 発光アトラス：光るタイルの光る所だけ（それ以外は黒）。Unity の Emission マップ
    emis = np.zeros((N * cols, N * cols, 4), np.uint8); emis[..., 3] = 255
    for i, (name, _) in enumerate(BLOCKS):
        if name in EMISSIVE:
            c, r = i % cols, i // cols
            m = EMISSIVE[name](tex[name])
            tile = np.zeros((N, N, 3), np.uint8); tile[m] = tex[name][m, :3]
            emis[r * N:(r + 1) * N, c * N:(c + 1) * N, :3] = tile
    Image.fromarray(emis, 'RGBA').convert('RGB').save(os.path.join(out, 'atlas_emission.png'))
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
    img = Image.new('RGB', (W, H), (150, 196, 230))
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
