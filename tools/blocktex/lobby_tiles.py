"""拠点（地下の鍛冶の都）用の 16x16 ブロック。gen_blocks.py の BLOCKS の後ろに足す。

色と描き方は最初の版に合わせる（少し温かい灰色の石、木の茶色、金・銅・溶岩の橙）。
EMISSIVE は光るタイルの「光る所」を決める関数（発光アトラス用）。
"""
import numpy as np

N = 16

def hexc(h):
    h = h.lstrip('#'); return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))

def ramp(*hs): return [hexc(h) for h in hs]

def paint(idx, pal, alpha=None):
    idx = np.clip(idx, 0, len(pal) - 1)
    img = np.zeros((N, N, 4), np.uint8)
    for i, c in enumerate(pal): img[idx == i, :3] = c
    img[..., 3] = 255 if alpha is None else alpha
    return img

def speck(rng, lo, hi, p=0.5):
    """lo..hi のまだら（2x2 のかたまり混じり）。"""
    a = rng.random((N, N)); c = np.kron(rng.random((N // 2, N // 2)), np.ones((2, 2)))
    v = a * (1 - p) + c * p
    return lo + np.floor(v * (hi - lo + 1)).astype(int).clip(0, hi - lo)

P_SB    = ramp('#4c4e55', '#5d6068', '#6e717a', '#80838b', '#93959c', '#a4a6ac')   # 石レンガ
P_SBD   = ramp('#2c2d33', '#383a41', '#45474f', '#53555d', '#62646c', '#70727a')   # 暗い石レンガ
P_TILE  = ramp('#26272d', '#303138', '#3a3c44', '#464850', '#52545c')               # 黒っぽい石タイル
P_POL   = ramp('#6d7077', '#7b7e85', '#898c93', '#979aa0', '#a6a8ae')               # 磨いた石
P_PD    = ramp('#3f2a1a', '#4d3421', '#5c3f29', '#6b4a31', '#7b563a')               # 濃い板
P_LOGD  = ramp('#2a1d14', '#35251a', '#422f21', '#4f3928')
P_RINGD = ramp('#6b4a2c', '#7d5733', '#8f663d', '#a07548')
P_CRATE = ramp('#5e4024', '#714d2b', '#845b33', '#976a3c', '#a97a47')
P_IRONB = ramp('#2e3036', '#45484f', '#5e626a', '#7b7f87', '#9da1a8')
P_GOLD  = ramp('#8a5f12', '#b5821c', '#d9a42a', '#f0c247', '#ffe07a', '#fff2b8')
P_COPP  = ramp('#6e3518', '#8f4721', '#b25b2b', '#cc7038', '#e3894b', '#f2a76c')
P_IRON  = ramp('#8b8f96', '#a1a5ac', '#b6b9bf', '#caccd1', '#dcdee2')
P_LAVA  = ramp('#9c2a05', '#cf4a08', '#ee6a10', '#ff8c1a', '#ffb43a', '#ffe08a')
P_PAPER = ramp('#c9b78f', '#dccb a3'.replace(' ', ''), '#eadcb8')
P_RED   = ramp('#6b1f22', '#86282b', '#a03235', '#b84243')
P_ORNG  = ramp('#9a4a17', '#b85d1f', '#d4722a', '#e88a38', '#f5a44e')
P_CRY   = ramp('#3a0f55', '#6a0ca8', '#a10ee6', '#d21eff', '#ec5cff', '#ffa8ff')

def bricks(rng, pal, rows=4, bw=8, mortar=0):
    idx = speck(rng, 2, 4)
    for r in range(rows):
        y0 = r * (N // rows); h = N // rows
        idx[y0 + h - 1, :] = mortar                        # 横の目地
        off = 0 if r % 2 == 0 else bw // 2
        for x in range(off, N + bw, bw):
            idx[y0:y0 + h, (x - 1) % N] = mortar             # 縦の目地
        idx[y0, :] = np.where(idx[y0, :] == mortar, mortar, np.minimum(idx[y0, :] + 1, len(pal) - 1))   # 上の縁が明るい
        idx[y0 + h - 2, :] = np.where(idx[y0 + h - 2, :] == mortar, mortar, np.maximum(idx[y0 + h - 2, :] - 1, 1))
    return paint(idx, pal)

def t_stone_bricks(rng): return bricks(rng, P_SB)
def t_stone_bricks_dark(rng): return bricks(rng, P_SBD)

def t_dark_tiles(rng):
    idx = speck(rng, 1, 3, 0.6)
    for k in (0, 8):
        idx[k, :] = 0; idx[:, k] = 0
        idx[k + 1, :] = np.where(idx[k + 1, :] > 0, 4, 0)    # 角の光
    for (y, x) in ((3, 4), (12, 11), (5, 13)):
        idx[y, x] = 0
    return paint(idx, P_TILE)

def t_polished_stone(rng):
    idx = speck(rng, 2, 3, 0.8)
    idx[0, :] = 4; idx[:, 0] = 4; idx[N - 1, :] = 0; idx[:, N - 1] = 0
    idx[1, 1:N - 1] = 3; idx[N - 2, 1:N - 1] = 1
    return paint(idx, P_POL)

def t_planks_dark(rng):
    idx = np.zeros((N, N), int)
    for row in range(4):
        y0 = row * 4; sh = [2, 3, 2, 3][row]
        idx[y0:y0 + 4, :] = sh; idx[y0 + 3, :] = 0; idx[y0, :] = min(sh + 1, 4)
        cut = (row * 5 + 6) % N; idx[y0:y0 + 3, cut] = 1
        x = int(rng.integers(0, N - 5)); idx[y0 + 1 + int(rng.integers(0, 2)), x:x + 4] = sh - 1
        idx[y0 + 1, (cut + 2) % N] = 0
    return paint(idx, P_PD)

def t_log_dark_side(rng):
    cols = [1, 2, 1, 0, 2, 3, 2, 1, 1, 2, 3, 2, 0, 1, 2, 1]
    idx = np.array([cols] * N)
    for x in (3, 8, 12):
        y0 = int(rng.integers(0, N))
        for k in range(6): idx[(y0 + k) % N, x] = 0
    return paint(idx, P_LOGD)

def t_log_dark_top(rng):
    idx = np.zeros((N, N), int); c = 7.5
    for y in range(N):
        for x in range(N):
            r = max(abs(x - c), abs(y - c))
            idx[y, x] = -1 if r >= 7 else 3 - int(r) % 3
    img = paint(np.clip(idx, 0, 3), P_RINGD)
    bark = t_log_dark_side(rng); img[idx < 0] = bark[idx < 0]
    return img

def t_crate(rng):
    idx = speck(rng, 2, 3, 0.7)
    for k in range(N):                                        # 枠と斜めの板
        for (y, x) in ((0, k), (N - 1, k), (k, 0), (k, N - 1), (1, k), (N - 2, k), (k, 1), (k, N - 2)):
            idx[y, x] = 4 if (y in (0, 1) or x in (0, 1)) else 1
        if 2 <= k <= N - 3:
            idx[k, k] = 4; idx[min(k + 1, N - 3), k] = 1
    for (y, x) in ((2, 2), (2, N - 3), (N - 3, 2), (N - 3, N - 3)): idx[y, x] = 0   # 釘
    return paint(idx, P_CRATE)

def t_barrel_side(rng):
    idx = np.zeros((N, N), int)
    staves = [2, 3, 2, 1, 2, 3, 3, 2, 1, 2, 3, 2, 1, 2, 3, 2]
    for x in range(N): idx[:, x] = staves[x]
    for x in (3, 8, 12): idx[:, x] = 0
    img = paint(idx, P_CRATE)
    for y in (2, 3, 12, 13):                                  # 鉄の輪
        sh = P_IRONB[2] if y in (2, 12) else P_IRONB[1]
        img[y, :, :3] = sh
    img[2, ::3, :3] = P_IRONB[3]; img[12, ::3, :3] = P_IRONB[3]
    return img

def t_barrel_top(rng):
    idx = np.zeros((N, N), int) + 2
    for y in range(N):
        idx[y, :] = [2, 3][(y // 3) % 2]
    img = paint(idx, P_CRATE)
    for k in range(N):
        for (y, x) in ((0, k), (N - 1, k), (k, 0), (k, N - 1)): img[y, x, :3] = P_IRONB[2]
    img[7:9, 7:9, :3] = P_IRONB[0]
    return img

def t_chest_side(rng):
    img = t_planks_dark(rng)
    for k in range(N):
        for (y, x) in ((0, k), (N - 1, k), (k, 0), (k, N - 1)): img[y, x, :3] = P_GOLD[1]
    img[5, :, :3] = P_GOLD[2]; img[6, :, :3] = P_PD[0]                 # ふたの境
    img[4:9, 6:10, :3] = P_GOLD[3]; img[5:8, 7:9, :3] = P_GOLD[1]      # 留め金
    img[4, 6:10, :3] = P_GOLD[4]
    return img

def t_chest_top(rng):
    img = t_planks_dark(rng)
    for k in range(N):
        for (y, x) in ((0, k), (N - 1, k), (k, 0), (k, N - 1)): img[y, x, :3] = P_GOLD[1]
    img[:, 7:9, :3] = P_GOLD[2]
    return img

def t_furnace_side(rng):
    img = bricks(rng, P_SBD, rows=4, bw=8)
    return img

def t_furnace_front(rng):
    img = bricks(rng, P_SBD, rows=4, bw=8)
    # 口：アーチの中に炎
    for y in range(7, 15):
        for x in range(3, 13):
            img[y, x, :3] = P_SBD[0]
    for y in range(9, 14):
        for x in range(4, 12):
            k = 5 - (y - 9) if (x + y) % 3 else 4 - (y - 9)
            img[y, x, :3] = P_LAVA[int(np.clip(5 - abs(x - 7.5) / 1.6 - (13 - y) * 0.6 + rng.uniform(-.5, .5), 0, 5))]
    img[6, 4:12, :3] = P_SBD[5]; img[7, 3:13, :3] = P_SBD[4]             # アーチの縁
    return img

def t_anvil(rng):
    idx = speck(rng, 1, 2, 0.8)
    idx[0, :] = 4; idx[1, :] = 3; idx[N - 1, :] = 0
    for (y, x) in ((5, 3), (9, 11), (12, 6)): idx[y, x] = 3
    return paint(idx, P_IRONB)

def metal_block(rng, pal):
    idx = speck(rng, 2, 3, 0.85)
    idx[0, :] = 5; idx[:, 0] = 5; idx[N - 1, :] = 0; idx[:, N - 1] = 0
    idx[1, 1:N - 1] = 4; idx[1:N - 1, 1] = 4; idx[N - 2, 1:N - 1] = 1; idx[1:N - 1, N - 2] = 1
    for _ in range(4):                                         # 光の点
        y, x = rng.integers(3, 12, 2); idx[y, x] = 5; idx[y, x + 1] = 4
    return paint(idx, pal + [pal[-1]] * (6 - len(pal)) if len(pal) < 6 else pal)

def t_gold_block(rng): return metal_block(rng, P_GOLD)
def t_copper_block(rng): return metal_block(rng, P_COPP)
def t_iron_block(rng): return metal_block(rng, P_IRON + [P_IRON[-1]])

def t_lava(rng):
    v = np.zeros((N, N))
    for _ in range(6):                                          # 流れの渦
        cy, cx = rng.random(2) * N; r = 2 + rng.random() * 4
        yy, xx = np.mgrid[0:N, 0:N]
        dy = (yy - cy + N / 2) % N - N / 2; dx = (xx - cx + N / 2) % N - N / 2
        v += np.exp(-(dx * dx + dy * dy) / (r * r))
    v += rng.random((N, N)) * 0.35
    idx = np.clip((v / v.max() * 6).astype(int), 0, 5)
    return paint(idx, P_LAVA)

def t_rail(rng):
    a = np.zeros((N, N), np.uint8); img = np.zeros((N, N, 4), np.uint8)
    for y in range(0, N, 4):                                    # 枕木
        img[y:y + 2, 1:15, :3] = P_PD[2]; img[y, 1:15, :3] = P_PD[3]; a[y:y + 2, 1:15] = 255
    for x in (3, 12):                                           # レール
        img[:, x, :3] = P_IRON[3]; img[:, x + 1, :3] = P_IRONB[2]; a[:, x:x + 2] = 255
    img[..., 3] = a
    return img

def t_chain(rng):
    img = np.zeros((N, N, 4), np.uint8)
    for y0 in range(0, N, 4):                                   # 縦の輪と横の輪を交互
        if (y0 // 4) % 2 == 0:
            for y in range(y0, y0 + 4):
                for x in (6, 9): img[y, x, :3] = P_IRONB[3]; img[y, x, 3] = 255
            img[y0, 7:9, :3] = P_IRONB[4]; img[y0, 7:9, 3] = 255; img[y0 + 3, 7:9, :3] = P_IRONB[1]; img[y0 + 3, 7:9, 3] = 255
        else:
            for y in range(y0, y0 + 4):
                img[y, 7:9, :3] = P_IRONB[2]; img[y, 7:9, 3] = 255
    return img

def t_lantern(rng):
    img = np.zeros((N, N, 4), np.uint8)
    img[2:14, 3:13, :3] = P_IRONB[1]; img[2:14, 3:13, 3] = 255  # 枠
    for y in range(4, 12):
        for x in range(5, 11):
            r = abs(x - 7.5) / 3 + abs(y - 7.5) / 4
            img[y, x, :3] = P_LAVA[int(np.clip(5 - r * 3, 2, 5))]  # 中の火
    img[2, 3:13, :3] = P_IRONB[3]; img[13, 3:13, :3] = P_IRONB[0]
    img[0:2, 6:10, :3] = P_IRONB[2]; img[0:2, 6:10, 3] = 255
    return img

def t_notice_board(rng):
    img = t_planks_dark(rng)
    for k in range(N):
        for (y, x) in ((0, k), (N - 1, k), (k, 0), (k, N - 1)): img[y, x, :3] = P_LOGD[1]
    papers = [(2, 2, 6, 5), (3, 9, 5, 5), (9, 3, 5, 5), (9, 10, 4, 5)]
    for (y, x, h, w) in papers:
        img[y:y + h, x:x + w, :3] = P_PAPER[1]; img[y, x:x + w, :3] = P_PAPER[2]
        for yy in range(y + 1, y + h - 1, 2): img[yy, x + 1:x + w - 1, :3] = (110, 95, 75)   # 字
        img[y, x + w // 2, :3] = P_RED[2]                                                  # 画鋲
    return img

def t_market_board(rng):
    img = np.zeros((N, N, 4), np.uint8); img[..., 3] = 255
    img[..., :3] = (34, 40, 36)                                  # 黒板
    for k in range(N):
        for (y, x) in ((0, k), (N - 1, k), (k, 0), (k, N - 1)): img[y, x, :3] = P_PD[3]
    pts = [12, 10, 11, 7, 8, 4, 6, 3, 5]                         # 金の相場の折れ線
    for i in range(len(pts) - 1):
        x0, x1 = 2 + i * 1.5, 2 + (i + 1) * 1.5
        for s in np.linspace(0, 1, 6):
            x = int(round(x0 + (x1 - x0) * s)); y = int(round(pts[i] + (pts[i + 1] - pts[i]) * s))
            img[y, x, :3] = P_GOLD[4]
    img[13, 2:14, :3] = (90, 100, 92); img[2:14, 2, :3] = (90, 100, 92)
    return img

def t_cloth_red(rng):
    idx = speck(rng, 1, 2, 0.8)
    for y in range(0, N, 4): idx[y, :] = 3
    idx[:, ::5] = np.minimum(idx[:, ::5], 1)
    return paint(idx, P_RED)

def t_cloth_orange(rng):
    idx = speck(rng, 1, 3, 0.4)
    for x in range(0, N, 3):                                     # ひげの筋
        idx[:, x] = np.maximum(idx[:, x] - 1, 0)
    idx[0, :] = 4
    return paint(idx, P_ORNG)

def t_crystal_lamp(rng):
    img = t_polished_stone(rng)
    for y in range(3, 13):
        for x in range(3, 13):
            r = max(abs(x - 7.5), abs(y - 7.5))
            img[y, x, :3] = P_CRY[int(np.clip(5 - r * 0.9 + rng.uniform(-.4, .4), 1, 5))]
    for k in range(3, 13):
        for (y, x) in ((3, k), (12, k), (k, 3), (k, 12)): img[y, x, :3] = P_CRY[0]
    return img

def t_stone_trim(rng):
    img = bricks(rng, P_SB, rows=2, bw=16)
    for y in (3, 4, 11, 12):                                     # 彫りの帯
        img[y, 2:14, :3] = P_SB[1 if y in (4, 12) else 4]
    for x in (4, 8, 12): img[5:11, x, :3] = P_SB[1]
    return img

def t_skylight(rng):
    """天井の穴のふち用の明るい石（光が当たっている）。"""
    idx = speck(rng, 3, 5, 0.6)
    return paint(idx, ramp('#9ea2a8', '#b0b3b8', '#c2c4c8', '#d3d5d8', '#e3e4e6', '#f0f1f2'))

LOBBY_BLOCKS = [
    ('stone_bricks', t_stone_bricks), ('stone_bricks_dark', t_stone_bricks_dark), ('dark_tiles', t_dark_tiles),
    ('polished_stone', t_polished_stone), ('planks_dark', t_planks_dark), ('log_dark_side', t_log_dark_side),
    ('log_dark_top', t_log_dark_top), ('crate', t_crate), ('barrel_side', t_barrel_side), ('barrel_top', t_barrel_top),
    ('chest_side', t_chest_side), ('chest_top', t_chest_top), ('furnace_side', t_furnace_side),
    ('furnace_front', t_furnace_front), ('anvil', t_anvil), ('gold_block', t_gold_block),
    ('copper_block', t_copper_block), ('iron_block', t_iron_block), ('lava', t_lava), ('rail', t_rail),
    ('chain', t_chain), ('lantern', t_lantern), ('notice_board', t_notice_board), ('market_board', t_market_board),
    ('cloth_red', t_cloth_red), ('cloth_orange', t_cloth_orange), ('crystal_lamp', t_crystal_lamp),
    ('stone_trim', t_stone_trim), ('skylight_stone', t_skylight),
    # 鉱山用（MineMesher.TileOf の 55・56）
    ('moss_stone', None), ('magma', None),
]

def _hot(img):
    r, g, b = img[..., 0].astype(int), img[..., 1].astype(int), img[..., 2].astype(int)
    return (r > 200) & (g > 60) & (b < 140)

def _purple(img):
    r, g, b = img[..., 0].astype(int), img[..., 1].astype(int), img[..., 2].astype(int)
    return (b > 150) & (r > 90) & (g < 140)

# 光るタイル：名前 → 光る所の判定
def t_moss_stone(rng):
    pal = ramp('#5d6066', '#6e7178', '#80838a', '#93969c')
    g = ramp('#3f6a34', '#4f8a3a', '#68a844', '#86c252')
    idx = speck(rng, 1, 2, 0.7); img = paint(idx, pal)
    for x in range(N):
        d = int(rng.integers(3, 8))                        # 上から垂れる苔
        for y in range(d): img[y, x, :3] = g[min(3, 3 - y * 3 // d + (x % 2))]
    for _ in range(4):
        y, x = rng.integers(8, 15), rng.integers(0, 15); img[y, x, :3] = g[2]
    return img

def t_magma(rng):
    pal = ramp('#2a1e1c', '#3a2a26', '#4a3630', '#5a423a')
    img = paint(speck(rng, 0, 3, 0.7), pal)
    lava = ramp('#cf4a08', '#ff8c1a', '#ffc040')
    for _ in range(5):                                     # 光るひび
        y, x = int(rng.integers(0, N)), int(rng.integers(0, N))
        for k in range(int(rng.integers(3, 7))):
            yy, xx = (y + k // 2) % N, (x + k) % N
            img[yy, xx, :3] = lava[1 if k % 2 else 2]
    return img

LOBBY_BLOCKS[-2] = ('moss_stone', t_moss_stone)
LOBBY_BLOCKS[-1] = ('magma', t_magma)

def t_bone(rng):
    """大きな骨：白っぽい黄の面に、長い向きの筋と、ところどころの小さな穴（骨の谷・ハンターの巣）。"""
    pal = ramp('#b8b0a0', '#d6cfc0', '#e8e2d4', '#f6f2e8')
    idx = speck(rng, 2, 3, 0.8)
    for y in range(N):
        if y % 7 == 3:
            for x in range(N):
                if (x + y) % 5 != 0: idx[y, x] = 1          # 細い筋（とぎれとぎれ）
    for _ in range(4):
        y, x = int(rng.integers(1, N - 2)), int(rng.integers(1, N - 2))
        idx[y, x] = 0; idx[y, x + 1] = 1                   # 小さな穴と、その右の影
    idx[0, :] = 3                                           # 上の縁は明るく
    return paint(idx, pal)

def t_silk(rng):
    """クモの糸のかたまり：灰白の地に、斜めに重なる糸の線（少しだけ青紫の影）。"""
    pal = ramp('#a6a2b2', '#c4c0d0', '#dcd8e4', '#f2f1f6')
    idx = speck(rng, 1, 2, 0.6)
    for k in range(-N, N, 5):
        for t in range(N):
            x, y = t, t + k
            if 0 <= y < N: idx[y, x] = 3
            x2, y2 = t, N - 1 - t + k + 2
            if 0 <= y2 < N and (t % 2 == 0): idx[y2, x2] = 2
    return paint(idx, pal)

def t_star_iron(rng):
    """星の鉄（流れ星の穴）：黒い焦げた岩に、青白く光る金属の筋と星形のきらめき。"""
    pal = ramp('#1c1a24', '#26232f', '#302c3a', '#3a3546')
    img = paint(speck(rng, 0, 3, 0.7), pal)
    met = ramp('#6a8ac8', '#9ac0ff', '#e0f0ff')
    for _ in range(3):
        y, x = int(rng.integers(0, N)), int(rng.integers(0, N))
        for k in range(int(rng.integers(4, 8))):
            img[(y + k // 3) % N, (x + k) % N, :3] = met[1]
    for _ in range(3):
        y, x = int(rng.integers(2, N - 2)), int(rng.integers(2, N - 2))
        img[y, x, :3] = met[2]
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)): img[y + dy, x + dx, :3] = met[1]
    return img

LOBBY_BLOCKS += [('bone', t_bone), ('silk', t_silk), ('star_iron', t_star_iron)]   # MineMesher.TileOf の 57・58・59

# ---- 町の建物（拠点）----
def t_plaster(rng):
    """漆喰の壁：あたたかい生成り色、ところどころ剥げて石が見える、下の方が煤けて少し暗い。"""
    pal = ramp('#8a7a62', '#b8a684', '#cbb994', '#d9c9a4', '#e6d8b6')
    idx = speck(rng, 2, 4, 0.5)
    for _ in range(2):                                     # 剥げた所（石の色）
        y, x = int(rng.integers(2, N - 4)), int(rng.integers(1, N - 5))
        idx[y:y + 2, x:x + 3] = 0; idx[y, x + 3] = 1
    idx[N - 3:, :] = np.maximum(idx[N - 3:, :] - 1, 1)    # 下の汚れ
    return paint(idx, pal)

def t_roof_tiles(rng):
    """屋根瓦：赤茶の瓦が段になって重なる（段ごとに半分ずらし、下の縁が影）。"""
    pal = ramp('#3a1a14', '#5e2a1c', '#7a3624', '#93442c', '#ab5638')
    idx = np.zeros((N, N), int)
    for row in range(4):
        y0 = row * 4; off = 0 if row % 2 == 0 else 2
        idx[y0:y0 + 4, :] = 3
        idx[y0 + 3, :] = 1                                  # 下の縁の影
        idx[y0, :] = 4                                      # 上の光
        for x in range(off, N + 4, 4): idx[y0:y0 + 3, x % N] = 2   # 瓦の継ぎ目
    idx = np.clip(idx + (rng.random((N, N)) < 0.12) * -1, 0, 4)
    return paint(idx, pal)

def t_window_lit(rng):
    """明かりの灯った窓：濃い木の枠に十字の桟、中は暖かいランプの光（下ほど明るい）。"""
    img = paint(np.zeros((N, N), int) + 1, P_PD)
    glow = ramp('#c8702a', '#e89a3a', '#ffc25a', '#ffe08a')
    for y in range(2, 14):
        for x in range(2, 14):
            k = 1 + (y - 2) // 4 + (1 if 5 <= x <= 10 else 0)
            img[y, x, :3] = glow[min(3, k)]
    img[7:9, 2:14, :3] = P_PD[0]; img[2:14, 7:9, :3] = P_PD[0]     # 桟
    img[1, :, :3] = P_PD[4]; img[14, :, :3] = P_PD[0]
    return img

LOBBY_BLOCKS += [('plaster', t_plaster), ('roof_tiles', t_roof_tiles), ('window_lit', t_window_lit)]

# ---- 鉱山の建築（63〜。MineMesher.TileOf と同じ番号）----
def t_cracked_bricks(rng):
    """ひびの入った暗いレンガ（廃墟）：レンガの上を、細いひびが斜めに走る。欠けた所は暗い。"""
    img = bricks(rng, P_SBD)
    for _ in range(3):
        y, x = int(rng.integers(0, N)), int(rng.integers(0, N))
        for k in range(int(rng.integers(5, 10))):
            yy, xx = (y + k) % N, (x + (k // 2) * (1 if rng.random() < 0.6 else -1)) % N
            img[yy, xx, :3] = np.array(P_SBD[0]) * 0.6
    for _ in range(2):
        y, x = int(rng.integers(0, N - 2)), int(rng.integers(0, N - 2))
        img[y:y + 2, x:x + 2, :3] = np.array(P_SBD[0]) * 0.7                         # 欠け
    return img

def t_vein_stone(rng):
    """青緑に光る筋の石：黒に近い青緑の石に、枝分かれする光る筋と点（光る）。"""
    pal = ramp('#0a1416', '#0f1e20', '#15292a', '#1c3434')
    img = paint(speck(rng, 0, 3, 0.6), pal)
    glow = ramp('#0e94b8', '#1ec8e8', '#6ae8ff', '#c8faff')
    for _ in range(3):
        y, x = int(rng.integers(0, N)), int(rng.integers(0, N))
        for k in range(int(rng.integers(5, 11))):
            img[y % N, x % N, :3] = glow[1 if k % 3 else 2]
            if rng.random() < 0.5: x += 1
            else: y += 1 if rng.random() < 0.5 else -1
    for _ in range(5):
        y, x = int(rng.integers(0, N)), int(rng.integers(0, N)); img[y, x, :3] = glow[3]
    return img

def t_mossy_bricks(rng):
    """苔むした暗いレンガ：目地にそって苔が入り、上の縁から垂れる。"""
    img = bricks(rng, P_SBD)
    g = ramp('#2e4a28', '#3e6430', '#56803a', '#6e9a44')
    for y in range(N):
        for x in range(N):
            if (img[y, x, :3].sum() < np.array(P_SBD[1]).sum() * 1.02 and rng.random() < 0.55) or (y < int(3 + 3 * np.sin(x * 1.3) ** 2) and rng.random() < 0.8):
                img[y, x, :3] = g[int(rng.integers(0, 4))]
    return img

def t_carved_stone(rng):
    """彫った石：磨いた石の枠の中に、古い紋様（菱と線）を浅く彫る。"""
    img = paint(speck(rng, 2, 3, 0.7), P_POL)
    dark = np.array(P_POL[0]) * 0.75
    img[0, :, :3] = P_POL[4]; img[N - 1, :, :3] = dark; img[:, 0, :3] = P_POL[3]; img[:, N - 1, :3] = dark
    img[2, 2:N - 2, :3] = dark; img[N - 3, 2:N - 2, :3] = dark
    c = N // 2
    for k in range(5):
        for (yy, xx) in ((c - k, c - 5 + k), (c + k, c - 5 + k), (c - k, c + 4 - k), (c + k, c + 4 - k)):
            if 0 <= yy < N and 0 <= xx < N: img[yy, xx, :3] = dark
    img[c - 1:c + 1, c - 1:c + 1, :3] = P_GOLD[3]
    return img

LOBBY_BLOCKS += [('cracked_bricks', t_cracked_bricks), ('vein_stone', t_vein_stone), ('mossy_bricks', t_mossy_bricks), ('carved_stone', t_carved_stone)]

# ---- 古都（深い所の、冷たい青灰の石の都。67〜72）----
P_DEEP = ramp('#15191d', '#1c2126', '#232a30', '#2b333a', '#343d45', '#3f4951')
P_DEEPT = ramp('#14181c', '#1b2025', '#22282e', '#2a3138', '#333b43')

def t_deep_bricks(rng):
    """古都の石レンガ：冷たい青灰の小さめのレンガ（4 段・幅 4）、角が少し欠ける。"""
    img = bricks(rng, P_DEEP, rows=4, bw=8)
    for _ in range(3):
        y, x = int(rng.integers(0, N)), int(rng.integers(0, N)); img[y, x, :3] = P_DEEP[0]
    return img

def t_deep_tiles(rng):
    """古都の石タイル：4×4 の四角いタイルの目地（床・壁）。"""
    idx = speck(rng, 2, 3, 0.6)
    for k in range(0, N, 4): idx[k, :] = 0; idx[:, k] = 0
    for k in range(1, N, 4): idx[k, :] = np.where(idx[k, :] == 0, 0, 4)
    return paint(idx, P_DEEPT)

def t_deep_cracked(rng):
    img = t_deep_bricks(rng)
    for _ in range(3):
        y, x = int(rng.integers(0, N)), int(rng.integers(0, N))
        for k in range(int(rng.integers(6, 11))):
            img[(y + k) % N, (x + (k // 2) * (1 if k % 3 else -1)) % N, :3] = np.array(P_DEEP[0]) * 0.5
    return img

def t_deep_chiseled(rng):
    """古都の彫った石：同心の四角と、真ん中の目のような紋（光らない）。"""
    idx = speck(rng, 2, 3, 0.7)
    for r, v in ((7, 4), (5, 1), (3, 4), (1, 0)):
        for k in range(8 - r, 8 + r):
            idx[8 - r, k] = v; idx[7 + r, k] = v; idx[k, 8 - r] = v; idx[k, 7 + r] = v
    return paint(idx, P_DEEP)

def t_sculk(rng):
    """光る侵食（古都の床と壁に広がる）：ほとんど黒い青緑の地に、青緑に光る点と筋（光る）。"""
    pal = ramp('#03090b', '#061316', '#0a1d21', '#0f282c')
    img = paint(speck(rng, 0, 3, 0.5), pal)
    glow = ramp('#0b7a96', '#16b4d4', '#5ae4fa', '#c4f8ff')
    for _ in range(9):
        y, x = int(rng.integers(0, N)), int(rng.integers(0, N))
        img[y, x, :3] = glow[int(rng.integers(1, 4))]
        if rng.random() < 0.5: img[y, (x + 1) % N, :3] = glow[0]
    for _ in range(2):
        y, x = int(rng.integers(0, N)), int(rng.integers(0, N))
        for k in range(int(rng.integers(3, 7))):
            img[(y + (k if k % 2 else 0)) % N, (x + k) % N, :3] = glow[1]
    return img

def t_soul_lantern(rng):
    """青い炎のランタン：黒い鉄の枠、中は冷たい青い炎（光る）。"""
    img = np.zeros((N, N, 4), np.uint8)
    img[2:14, 3:13, :3] = P_IRONB[0]; img[2:14, 3:13, 3] = 255
    fire = ramp('#0a5a7a', '#1490c0', '#3ec8f0', '#a8f0ff', '#e8fcff')
    for y in range(4, 12):
        for x in range(5, 11):
            r = abs(x - 7.5) / 3 + abs(y - 7.5) / 4
            img[y, x, :3] = fire[int(np.clip(4 - r * 3, 0, 4))]
    img[2, 3:13, :3] = P_IRONB[2]; img[13, 3:13, :3] = P_IRONB[0]
    img[0:2, 6:10, :3] = P_IRONB[2]; img[0:2, 6:10, 3] = 255
    return img

LOBBY_BLOCKS += [('deep_bricks', t_deep_bricks), ('deep_tiles', t_deep_tiles), ('deep_cracked', t_deep_cracked),
                 ('deep_chiseled', t_deep_chiseled), ('sculk', t_sculk), ('soul_lantern', t_soul_lantern)]

def t_deep_water(rng):
    """深く暗い水：ほとんど黒い紺に、細い横の光のさざ波（映りこみ）。"""
    pal = ramp('#03070c', '#050c14', '#08121c', '#0c1a26', '#16303e', '#2a5466')
    idx = speck(rng, 0, 2, 0.5)
    for y in range(N):
        if y % 4 == int(rng.integers(0, 2)):
            x0 = int(rng.integers(0, N)); L = int(rng.integers(2, 6))
            for k in range(L): idx[y, (x0 + k) % N] = 4 if k % 3 else 5
    return paint(idx, pal)

LOBBY_BLOCKS += [('deep_water', t_deep_water)]

def t_hot_ore(rng):
    """高活性鉱石：暗い岩に、ピンクに脈打つ結晶の粒（光る）。"""
    pal = ramp('#1a1420', '#2a2030', '#5a2850', '#b0408e', '#ff6ad0', '#ffd0f4')
    idx = speck(rng, 0, 1, 0.5)
    for _ in range(7):
        cx, cy = int(rng.integers(1, N - 2)), int(rng.integers(1, N - 2))
        for dx, dy, v in ((0, 0, 5), (1, 0, 4), (0, 1, 4), (-1, 0, 3), (0, -1, 3), (1, 1, 2)):
            idx[(cy + dy) % N, (cx + dx) % N] = max(idx[(cy + dy) % N, (cx + dx) % N], v)
    return paint(idx, pal)

LOBBY_BLOCKS += [('hot_ore', t_hot_ore)]

EMISSIVE = {
    'hot_ore': lambda img: img[..., 0].astype(int) > 150,
    'magma': lambda img: (img[..., 0].astype(int) > 180) & (img[..., 1].astype(int) > 80),
    'star_iron': lambda img: img[..., 2].astype(int) > 180,
    'lava': lambda img: np.ones(img.shape[:2], bool),
    'furnace_front': _hot,
    'lantern': _hot,
    'crystal_lamp': _purple,
    'window_lit': lambda img: (img[..., 0].astype(int) > 190) & (img[..., 1].astype(int) > 100),
    'sculk': lambda img: (img[..., 2].astype(int) > 120) & (img[..., 1].astype(int) > 90),
    'soul_lantern': lambda img: img[..., 2].astype(int) > 150,
    'vein_stone': lambda img: (img[..., 2].astype(int) > 150) & (img[..., 1].astype(int) > 120),
}
