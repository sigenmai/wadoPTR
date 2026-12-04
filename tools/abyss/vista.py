"""大縦穴の景色の試作（見本：苔むした煉瓦の峡谷・アーチ・滝・段々の縁）。
python3 tools/abyss/vista.py <出力フォルダ>  （先に tex.py で同じフォルダに atlas を作る）
"""
import json, os, sys
import numpy as np
from scipy import ndimage
sys.path.insert(0, os.path.dirname(__file__))
import mesh

X, Y, Z = 176, 230, 150
rng = np.random.default_rng(7)

# 番号 → (名前, 形, 上, 横, 下)
KINDS = [None,
    ('rock', 'cube', 'rock', 'rock', 'rock'),
    ('rock2', 'cube', 'rock2', 'rock2', 'rock2'),
    ('rock3', 'cube', 'rock3', 'rock3', 'rock3'),
    ('moss', 'cube', 'moss', 'rock_moss', 'rock'),
    ('brick', 'cube', 'brick', 'brick', 'brick'),
    ('brick_red', 'cube', 'brick_red', 'brick_red', 'brick_red'),
    ('brick_moss', 'cube', 'moss', 'brick_moss', 'brick'),
    ('brick_big', 'cube', 'brick_big', 'brick_big', 'brick_big'),
    ('leaves_d', 'leaf', 'leaves_d', 'leaves_d', 'leaves_d'),
    ('leaves_l', 'leaf', 'leaves_l', 'leaves_l', 'leaves_l'),
    ('vine', 'cross', 'vine', 'vine', 'vine'),
    ('log', 'cube', 'log_top', 'bark', 'log_top'),
    ('water', 'water', 'water', 'water', 'water'),
    ('fall', 'fall', 'fall', 'fall', 'fall'),
    ('foam', 'fall', 'foam', 'foam', 'foam'),
    ('flowers', 'cross', 'flowers', 'flowers', 'flowers'),
    ('grass', 'cross', 'grass', 'grass', 'grass'),
    ('gravel', 'cube', 'gravel', 'gravel', 'gravel'),
    ('dirt', 'cube', 'dirt', 'dirt', 'dirt'),
]
ID = {k[0]: i for i, k in enumerate(KINDS) if k}

def noise(shape, scale, seed, octaves=3):
    r = np.random.default_rng(seed); out = np.zeros(shape, np.float32); amp = 1.0; tot = 0
    for o in range(octaves):
        s = max(1, int(scale / 2 ** o)); small = r.standard_normal([max(2, n // s + 2) for n in shape]).astype(np.float32)
        z = ndimage.zoom(small, [ (n + s) / (m) for n, m in zip(shape, small.shape)], order=3)[tuple(slice(0, n) for n in shape)]
        out += z * amp; tot += amp; amp *= 0.5
    return out / tot

xs, ys, zs = np.meshgrid(np.arange(X), np.arange(Y), np.arange(Z), indexing='ij')
B = np.zeros((X, Y, Z), np.uint8)
solid = np.zeros((X, Y, Z), bool)

# ---- 峡谷の両壁：段々に後退する崖（高さごとに奥行きが変わる）----
yy = np.arange(Y)
def terrace(seed, steps):
    t = np.zeros(Y); r = np.random.default_rng(seed); off = 0
    edges = sorted(r.choice(np.arange(20, Y - 10), steps, replace=False))
    for e in edges:
        w = r.integers(3, 12); off += w
        t[e:] += w
    return ndimage.gaussian_filter1d(t, 0.8)
wob2 = noise((Y, Z), 18, 1)  # 壁面のうねり
flute = np.sin(np.arange(Z) * 2 * np.pi / 7)[None, :] * 1.3   # 縦の溝（柱状節理）
tL = terrace(11, 9); tR = terrace(12, 9)
canyon = 40 + 10 * np.sin(np.arange(Z) / 26.0)   # 川筋の蛇行（z ごとの中心）
halfw = 22 + yy * 0.22                           # 上ほど広い
wallL = (canyon[None, :] - halfw[:, None] - tL[:, None] * 0.0 + wob2 * 7 + flute)  # (Y,Z)
wallL = canyon[None, :] - halfw[:, None] + tL[:, None] * -1 + wob2 * 7 + flute
wallR = canyon[None, :] + 40 + halfw[:, None] + tR[:, None] + noise((Y, Z), 18, 2) * 7 - flute
solid |= xs < wallL[None].transpose(0, 1, 2)[0][None].repeat(1, 0) if False else (xs < wallL[None, :, :])
solid |= xs > wallR[None, :, :]
# 奥の壁（z の終わり）：滝の落ち口がある大きな壁
back = Z - 18 - noise((X, Y), 16, 3) * 6 - np.sin(np.arange(X) * 2 * np.pi / 9)[:, None] * 1.2
AMC = (88, Z + 30)
STEP = 24
def amphR(y):
    k = np.floor(y / STEP)
    return 56 + k * 7 + np.clip((y % STEP) - (STEP - 5), 0, None) * 2.6
damph = np.sqrt((xs - AMC[0]) ** 2 + (zs - AMC[1]) ** 2) + noise((X, Y, Z), 12, 33, 2) * 3
back_solid = (damph > amphR(ys)) & (zs > 70)
solid |= back_solid
# 奥の壁に V 字の切れ目：遠くの霞んだ柱が見える抜け
notch = (zs > 95) & (ys > 150 + np.abs(xs - 92) * 1.6 + noise((X, Y, Z), 8, 51, 1) * 6)
solid &= ~notch
back_solid &= ~notch
back = np.full((X, Y), Z - 1.0)
for x in range(X):
    for y in range(Y):
        col = np.nonzero(back_solid[x, y, 70:])[0]
        back[x, y] = 70 + col[0] if len(col) else Z - 1
edge = noise((X, Y), 10, 31) * 3
solid |= (xs < 3 + edge[:, :, None]) | (xs > X - 4 - edge[:, :, None]) | (zs < 2)

# ---- 谷底：川と岸 ----
ground = 8 + noise((X, Z), 14, 4) * 3
river_c = canyon + 20 + 6 * np.sin(np.arange(Z) / 15.0)
dist_r = np.abs(np.arange(X)[:, None] - river_c[None, :])
ground = np.where(dist_r < 9, 3, ground)
ground = np.where((dist_r >= 9) & (dist_r < 14), np.floor(ground * 0.5 + 4), ground)
solid |= ys < ground[:, None, :]
WATER_Y = 6

# ---- 大きな柱（裾が広がり、中ほどがくびれる）----
pillars = [(70, 70, 15), (112, 40, 12), (52, 110, 10)]
for (px, pz, pr) in pillars:
    rr = pr * (1.0 + 0.55 * np.exp(-yy / 30.0) - 0.18 * np.sin(yy / 40.0)) + 0.8 * np.sin(yy / 7.0)
    ang = np.arctan2(zs - pz, xs - px)
    d = np.sqrt((xs - px) ** 2 + (zs - pz) ** 2) + 1.2 * np.sin(ang * 9)
    top = 175 + (px % 17)
    solid |= (d < rr[None, :, None]) & (ys < top)

# ---- アーチ橋（壁から柱へ）----
def arch(x0, z0, x1, z1, y0, rise, thick, width):
    n = 400
    for t in np.linspace(0, 1, n):
        cx = x0 + (x1 - x0) * t; cz = z0 + (z1 - z0) * t
        cy = y0 + rise * 4 * t * (1 - t)
        xi = slice(max(0, int(cx - width - 1)), min(X, int(cx + width + 2))); zi = slice(max(0, int(cz - width - 1)), min(Z, int(cz + width + 2)))
        if xi.stop <= xi.start or zi.stop <= zi.start: continue
        yi = slice(int(cy - thick), int(cy + 2))
        gx, gz = np.meshgrid(np.arange(xi.start, xi.stop), np.arange(zi.start, zi.stop), indexing='ij')
        m = (np.abs(gx - cx) <= width) & (np.abs(gz - cz) <= width)
        solid[xi, yi, zi] |= m[:, None, :]
        # 欄干
        ry = slice(int(cy + 2), int(cy + 3))
ARCHES = [(max(2, int(wallL[150, 70]) - 2), 70, 70, 70, 150, 10, 4, 3), (70, 70, 112, 40, 150, 14, 4, 3),
          (112, 40, min(X - 2, int(wallR[190, 40]) + 2), 40, 188, 8, 4, 3), (52, 110, 70, 70, 120, 12, 3, 2)]
for a in ARCHES: arch(*a)

# 横穴（壁にアーチ状の窪み）
for (cx, cy, cz, r) in [(int(wallL[60, 30]), 60, 30, 9), (int(wallR[95, 90]), 95, 90, 11), (90, 120, int(back[90, 120]), 12)]:
    d = np.sqrt((xs - cx) ** 2 + ((ys - cy) * 0.8) ** 2 + (zs - cz) ** 2)
    solid &= ~((d < r) & (ys >= cy - r * 0.6))

# ---- 張り出した岩棚（地層の帯ごとに外へ出る：横の流れ）----
shelfn = noise((X, Y, Z), 14, 21, 2)
for y0 in range(24, Y - 6, 11):
    for y in (y0, y0 + 1, y0 + 2):
        lay = solid[:, y, :]
        it = int(2 + 5 * (0.5 + 0.5 * np.sin(y0 / 23.0 + 1.3)))   # 高さで出たり引っ込んだり
        grow = ndimage.binary_dilation(lay, iterations=it) & ~lay & (shelfn[:, y, :] > -0.1)
        # 谷の真ん中（空の抜け）は空けておく
        mid = np.abs(np.arange(X)[:, None] - (canyon[None, :] + 20)) < (14 + y * 0.12)
        grow &= ~mid
        solid[:, y, :] |= grow
# ---- 宙に浮いた欠片を取り除く（地面につながらない塊）----
lab, nlab = ndimage.label(solid)
keep = np.unique(lab[:, 0, :]); keep = keep[keep > 0]
sizes = ndimage.sum(solid, lab, np.arange(1, nlab + 1))
print('floating parts', [(i + 1, int(s)) for i, s in enumerate(sizes) if s > 500 and (i + 1) not in keep])
keep = np.union1d(keep, np.nonzero(sizes > 3000)[0] + 1)
solid &= np.isin(lab, keep)
# ---- 材質 ----
strata = (ys + (noise((X, Y, Z), 24, 5, 2) * 6).astype(int))
band = (strata // 5) % 4
B[solid] = ID['rock']
B[solid & (band == 1)] = ID['rock2']
B[solid & (band == 3)] = ID['rock3']
# 煉瓦：柱とアーチ・壁の上部に（ある高さから上を人工物で覆ったような見た目）
brickzone = noise((X, Y, Z), 20, 6, 2) > -0.1
art = solid & (ys > 95) & brickzone
B[art] = ID['brick']
B[art & (noise((X, Y, Z), 10, 7, 2) > 0.35)] = ID['brick_red']
B[art & ((ys // 13) % 4 == 0)] = ID['brick_big']   # 帯（コーニス）
# 上が空いた面 → 苔、その下 2 段 → 苔むした側面
air = ~solid
topface = solid & np.roll(air, -1, 1); topface[:, -1, :] = False
B[topface & (B >= ID['brick']) & (B <= ID['brick_big'])] = ID['brick_moss']
B[topface & (B <= ID['rock3']) & (B >= 1)] = ID['moss']
mossdown = topface.copy()
for k in range(1, 4):
    sh = np.roll(topface, -k, 1); sh[:, -k:, :] = False
    pick = sh & solid & (noise((X, Y, Z), 6, 8 + k, 1) > -0.2 + k * 0.25)
    B[pick & (B <= ID['rock3'])] = ID['moss']
    B[pick & (B >= ID['brick']) & (B <= ID['brick_big'])] = ID['brick_moss']
# 谷底：川の岸は砂利、それ以外は土に苔
low = solid & (ys < 14)
B[low & (dist_r[:, None, :] < 14) & topface] = ID['gravel']

# ---- 水 ----
water = (~solid) & (ys <= WATER_Y) & (ys >= 2)
B[water] = ID['water']
# 滝：奥の壁の切れ込みから
fx = 96
for y in range(WATER_Y, 150):
    for x in range(fx - 4 + int(2 * np.sin(y / 9)), fx + 5 + int(2 * np.sin(y / 9))):
        zb = int(back[x, y]) if y < Y else Z - 1
        for z in range(zb - 2, zb + 1):
            if 0 <= z < Z and solid[x, y, min(Z - 1, z + 3)]: solid[x, y, z] = False; B[x, y, z] = ID['fall']
# 落ち口の上は川（棚）
B[fx - 5:fx + 6, 150:154, int(back[fx, 149]) - 2:Z] = 0
B[fx - 5:fx + 6, 149, int(back[fx, 149]) - 2:Z] = ID['water']

# ---- 廃墟の窓：煉瓦の面に縦長のアーチ窓を等間隔にくり抜く ----
isb = (B >= ID['brick']) & (B <= ID['brick_big'])
for y0 in range(104, Y - 20, 26):
    wy = (ys >= y0) & (ys < y0 + 12)
    cell = ((xs + zs) % 9)
    arch_top = (ys - y0 - 9) ** 2 + ((cell - 4) * 1.6) ** 2
    win = wy & (np.abs(cell - 4) <= 2) & ((ys < y0 + 9) | (arch_top < 9))
    surf = isb & ~ndimage.binary_erosion(solid, iterations=2)
    B[win & surf] = 0
# ---- 段々の壁をつたって落ちる滝：段ごとに縁からこぼれ、下の段の壁を流れる ----
fallcols = []
for ang in np.linspace(np.pi * 1.12, np.pi * 1.88, 9):
    if rng.random() < 0.3: continue
    ytop = int(rng.integers(90, Y - 10)); wid = int(rng.integers(1, 4))
    tx, tz = -np.sin(ang), np.cos(ang)
    for y in range(ytop, 2, -1):
        for w in range(-wid, wid + 1):
            x = z = -1; hitw = False
            for rr in np.arange(20, 140, 0.5):   # 中心から外へ進み、最初の岩の手前
                qx = int(round(AMC[0] + np.cos(ang) * rr + tx * w * 0.9)); qz = int(round(AMC[1] + np.sin(ang) * rr + tz * w * 0.9))
                if not (1 <= qx < X - 1 and 1 <= qz < Z - 1): break
                if solid[qx, y, qz] and B[qx, y, qz] != ID['fall']: hitw = True; break
                x, z = qx, qz
            if not hitw or x < 0 or z >= Z - 1 or z < 72: continue
            if B[x, y, z] in (0, ID['vine']): B[x, y, z] = ID['fall']; solid[x, y, z] = False
            if y == ground[x, z] + 1: fallcols.append((x, z))
# 滝つぼのしぶき
for (cx, cz) in fallcols[::3]:
    for _ in range(25):
        x = int(cx + rng.normal(0, 4)); y = int(ground[min(X-1,max(0,cx)), min(Z-1,max(0,cz))] + abs(rng.normal(0, 3))); z = int(cz + rng.normal(0, 4))
        if 0 <= x < X and 0 <= y < Y and 0 <= z < Z and B[x, y, z] in (0, ID['water']): B[x, y, z] = ID['fall']
# ---- 泡：滝の落ち口（上が空き）と、下が何かに当たるところ ----
isf = B == ID['fall']
above = np.roll(B, -1, 1); below = np.roll(B, 1, 1)
lip = isf & (above != ID['fall'])
hit = isf & (below != ID['fall']) & (below != 0)
B[lip] = ID['foam']
for k in range(0, 3):
    h2 = np.roll(hit, k, 1) & isf
    B[h2] = ID['foam']
# 当たったところの周りに泡のしぶき
for (x, y, z) in np.argwhere(hit):
    for _ in range(3):
        qx, qy, qz = x + rng.integers(-2, 3), y + rng.integers(0, 3), z + rng.integers(-2, 3)
        if 0 <= qx < X and 0 <= qy < Y and 0 <= qz < Z and B[qx, qy, qz] == 0: B[qx, qy, qz] = ID['foam']
# ---- 木（段々の上に）----
solidB = np.isin(B, [ID[n] for n in ('rock', 'rock2', 'rock3', 'moss', 'brick', 'brick_red', 'brick_moss', 'brick_big', 'gravel', 'dirt')])
cand = np.argwhere((B == ID['moss']) | (B == ID['brick_moss']))
rng.shuffle(cand)
trees = 0
for (x, y, z) in cand:
    if trees > 220: break
    if y + 14 >= Y or x < 3 or x >= X - 3 or z < 3 or z >= Z - 3: continue
    if B[x, y + 1:y + 6, z].any() or rng.random() < 0.3: continue
    h = int(rng.integers(5, 11))
    B[x, y + 1:y + 1 + h, z] = ID['log']
    r = rng.uniform(3, 5.5); cy = y + h
    lx, ly, lz = np.ogrid[-6:7, -4:6, -6:7]
    blob = (lx ** 2 + (ly * 1.4) ** 2 + lz ** 2) < r * r * (0.75 + 0.5 * rng.random((13, 10, 13)))
    sx, sy, sz = slice(x - 6, x + 7), slice(cy - 4, cy + 6), slice(z - 6, z + 7)
    if sx.start < 0 or sz.start < 0 or sx.stop > X or sz.stop > Z or sy.stop > Y: continue
    sub = B[sx, sy, sz]
    leaf = ID['leaves_d'] if rng.random() < 0.6 else ID['leaves_l']
    sub[(sub == 0) & blob] = leaf
    trees += 1

# ---- ツタ（張り出しの下から垂れる）----
solidB = np.isin(B, [ID[n] for n in ('rock', 'rock2', 'rock3', 'moss', 'brick', 'brick_red', 'brick_moss', 'brick_big', 'leaves_d', 'leaves_l')])
under = solidB & np.roll(B == 0, 1, 1)   # 下が空気
side = np.zeros_like(under)
for ax, s in ((0, 1), (0, -1), (2, 1), (2, -1)):
    side |= solidB & np.roll(B == 0, s, ax)
seeds = np.argwhere((under | (side & (noise((X, Y, Z), 8, 9, 1) > 0.55))) & (ys > 20))
pick = seeds[rng.random(len(seeds)) < np.where(under[tuple(seeds.T)], 0.35, 0.06)]
for (x, y, z) in pick:
    L = int(rng.integers(3, 26))
    # 横の面なら、空いている側へ 1 マス出す
    for (dx, dz) in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        if 0 <= x + dx < X and 0 <= z + dz < Z and B[x + dx, y, z + dz] == 0 and not under[x, y, z]:
            x, z = x + dx, z + dz; y = y + 1; break
    for k in range(1, L):
        if y - k < 1 or B[x, y - k, z] != 0: break
        B[x, y - k, z] = ID['vine']

# ---- 草と花 ----
tops = np.argwhere(((B == ID['moss']) | (B == ID['brick_moss'])) & np.roll(B == 0, -1, 1))
for (x, y, z) in tops:
    if y + 1 >= Y: continue
    r = rng.random()
    if r < 0.30: B[x, y + 1, z] = ID['grass']
    elif r < 0.36: B[x, y + 1, z] = ID['flowers']

if __name__ == '__main__':
    out = sys.argv[1]
    atlas = json.load(open(os.path.join(out, 'atlas.json')))
    views = [
        {'name': 'v1_river', 'eye': [64, 12, 8], 'look': [88, 120, 120], 'fov': 70},
        {'name': 'v2_arch', 'eye': [140, 160, 10], 'look': [70, 140, 90], 'fov': 65},
        {'name': 'v3_high', 'eye': [90, 228, 4], 'look': [80, 60, 110], 'fov': 70},
        {'name': 'v4_fall', 'eye': [80, 60, 30], 'look': [96, 110, 140], 'fov': 70},
        {'name': 'v6_notch', 'eye': [95, 205, 20], 'look': [92, 175, 300], 'fov': 75},
        {'name': 'v5_amph', 'eye': [88, 90, 12], 'look': [88, 110, 140], 'fov': 80},
    ]
    # 色むら：岩は場所と高さで暖色・冷色・苔色に揺らす
    n1 = noise((X, Y, Z), 22, 41, 2); n2 = noise((X, Y, Z), 9, 42, 2)
    warm = np.stack([1.28, 1.0, 0.74]); cool = np.stack([0.80, 0.92, 1.12]); green = np.stack([0.72, 1.18, 0.66])
    a = np.clip(n1 * 1.5, -1, 1)[..., None]; g = np.clip(n2 * 2.5 - 0.1, 0, 1)[..., None] * (1 - ys[..., None] / Y * 0.5)
    tint = np.where(a > 0, 1 + (warm - 1) * a, 1 + (cool - 1) * -a)
    tint = tint * (1 - g) + green * g * tint
    tint = (tint * (0.92 + 0.16 * (ys[..., None] / Y))).astype(np.float32)
    rocky = np.isin(B, [ID[n] for n in ('rock', 'rock2', 'rock3', 'brick', 'brick_red', 'brick_big')])
    tint[~rocky] = 1.0
    far = []
    r2 = np.random.default_rng(5)
    for i in range(18):
        ang = np.pi * (0.15 + 0.7 * r2.random()); dist = r2.uniform(260, 700)
        far.append([92 + np.cos(ang) * dist * 0.6, Z + 60 + np.sin(ang) * dist * 0.8, r2.uniform(14, 40), r2.uniform(160, 420)])
    mesh.build(B, KINDS, atlas, out, tint=tint, extra=dict(farPillars=far, shafts=[[80, 60, 6], [100, 90, 4], [70, 40, 3], [120, 70, 5]], ** {'views': views, 'sky': [0.78, 0.85, 0.90], 'fogDensity': 0.0042, 'fog': [0.82, 0.86, 0.84], 'ambI': 1.5, 'sunI': 3.4, 'sun': [-0.5, 0.75, -0.2]}))
