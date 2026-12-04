"""大縦穴（円形）の景色の試作。vista.py の要素を円い縦穴の壁に。縮尺：半径およそ 1/3。
python3 tools/abyss/shaft.py <出力フォルダ>  （先に tex.py で同じフォルダに atlas を作る）
"""
import json, os, sys
import numpy as np
from scipy import ndimage
sys.path.insert(0, os.path.dirname(__file__))
import mesh

X, Y, Z = 200, 330, 200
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

xs, ys, zs = np.meshgrid(np.arange(X), np.arange(Y), np.arange(Z), indexing='ij')
B = np.zeros((X, Y, Z), np.uint8)
C = (X / 2, Z / 2)
rr = np.sqrt((xs - C[0]) ** 2 + (zs - C[1]) ** 2)
th = np.arctan2(zs - C[1], xs - C[0])
# 角度方向にもつながるうねり（cos/sin の 2 次元ノイズで一周させる）
def ring_noise(scale, seed, amp):
    n = noise((64, Y, 64), scale, seed, 3)
    u = ((np.cos(th) * 0.5 + 0.5) * 63).astype(int); v = ((np.sin(th) * 0.5 + 0.5) * 63).astype(int)
    return n[u, ys, v] * amp
# 壁の半径：上ほど広い／段々に後退／うねり／縦の溝
yy = np.arange(Y)
steps = np.zeros(Y); r_ = np.random.default_rng(11)
for e in sorted(r_.choice(np.arange(15, Y - 8), 10, replace=False)): steps[e:] += r_.integers(1, 5)
steps = ndimage.gaussian_filter1d(steps, 0.8)
Rw = 50 + yy * 0.06 + steps
R = Rw[ys] + ring_noise(14, 1, 9) + np.sin(th * 34) * 1.3
solid = rr > R
# 底：深い湖
ground = (6 + noise((X, Z), 14, 4) * 3)
solid |= ys < ground[:, None, :]
WATER_Y = 9
# 螺旋の坂道：壁から 6 マス張り出す帯（1 周で 70 下がる）
turn = (th + np.pi) / (2 * np.pi)
for k in range(-1, 7):
    yr = Y - 12 - (turn + k) * 70
    band = (ys <= yr) & (ys > yr - 3) & (rr > R - 7) & (rr < R + 1)
    solid |= band
    cut = (ys > yr) & (ys <= yr + 5) & (rr > R - 7) & (rr < R + 2.5)   # 坂の上は歩けるように空ける
    solid &= ~cut
# 中の岩の塔（裾が広い）と、壁へ架かるアーチ
towers = [(C[0] + 20, C[1] - 12, 8, 230), (C[0] - 22, C[1] + 18, 6, 170)]
for (px, pz, pr, top) in towers:
    rrad = pr * (1.0 + 0.6 * np.exp(-yy / 30.0) - 0.15 * np.sin(yy / 40.0))
    d = np.sqrt((xs - px) ** 2 + (zs - pz) ** 2) + 1.2 * np.sin(np.arctan2(zs - pz, xs - px) * 9)
    solid |= (d < rrad[ys]) & (ys < top)
def arch(x0, z0, x1, z1, y0, rise, thick, width):
    for t in np.linspace(0, 1, 500):
        cx = x0 + (x1 - x0) * t; cz = z0 + (z1 - z0) * t; cy = y0 + rise * 4 * t * (1 - t)
        xi = slice(max(0, int(cx - width - 1)), min(X, int(cx + width + 2))); zi = slice(max(0, int(cz - width - 1)), min(Z, int(cz + width + 2)))
        gx, gz = np.meshgrid(np.arange(xi.start, xi.stop), np.arange(zi.start, zi.stop), indexing='ij')
        m = (np.abs(gx - cx) <= width) & (np.abs(gz - cz) <= width)
        solid[xi, int(cy - thick):int(cy + 1), zi] |= m[:, None, :]
for (px, pz, pr, top) in towers:
    for a in (np.arctan2(pz - C[1], px - C[0]), np.arctan2(pz - C[1], px - C[0]) + 1.3):
        wx = C[0] + np.cos(a) * 70; wz = C[1] + np.sin(a) * 70
        arch(px, pz, wx, wz, top - 30, 10, 3, 2)
# ---- 張り出した岩棚（地層の帯ごとに外へ出る：横の流れ）----
shelfn = noise((X, Y, Z), 14, 21, 2)
for y0 in range(24, Y - 6, 11):
    for y in (y0, y0 + 1, y0 + 2):
        lay = solid[:, y, :]
        it = int(2 + 5 * (0.5 + 0.5 * np.sin(y0 / 23.0 + 1.3)))   # 高さで出たり引っ込んだり
        grow = ndimage.binary_dilation(lay, iterations=it) & ~lay & (shelfn[:, y, :] > -0.1)
        grow &= rr[:, y, :] > Rw[y] - 16      # 真ん中の抜けは空けておく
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
B[topface & (B <= ID['rock3']) & (B >= 1) & (noise((X, Y, Z), 10, 61, 2) > 0.0)] = ID['moss']
mossdown = topface.copy()
for k in range(1, 2):
    sh = np.roll(topface, -k, 1); sh[:, -k:, :] = False
    pick = sh & solid & (noise((X, Y, Z), 6, 8 + k, 1) > 0.3)
    B[pick & (B <= ID['rock3'])] = ID['moss']
    B[pick & (B >= ID['brick']) & (B <= ID['brick_big'])] = ID['brick_moss']
water = (~solid) & (ys <= WATER_Y) & (ys >= 2)
B[water] = ID['water']
# ---- 廃墟の窓：煉瓦の面に縦長のアーチ窓を等間隔にくり抜く ----
isb = (B >= ID['brick']) & (B <= ID['brick_big'])
for y0 in range(104, Y - 20, 26):
    wy = (ys >= y0) & (ys < y0 + 12)
    cell = ((xs + zs) % 9)
    arch_top = (ys - y0 - 9) ** 2 + ((cell - 4) * 1.6) ** 2
    win = wy & (np.abs(cell - 4) <= 2) & ((ys < y0 + 9) | (arch_top < 9))
    surf = isb & ~ndimage.binary_erosion(solid, iterations=2)
    B[win & surf] = 0
# ---- 壁を伝って落ちる滝（縁から湖まで、段に当たって折れる）----
fallcols = []
for ang in np.linspace(-np.pi, np.pi, 13)[:-1]:
    if rng.random() < 0.35: continue
    ytop = int(rng.integers(160, Y - 4)); wid = int(rng.integers(1, 4))
    tx, tz = -np.sin(ang), np.cos(ang)
    for y in range(ytop, 2, -1):
        for w in range(-wid, wid + 1):
            x = z = -1; hitw = False; path = []
            for r0 in np.arange(25, 100, 0.5):
                qx = int(round(C[0] + np.cos(ang) * r0 + tx * w * 0.9)); qz = int(round(C[1] + np.sin(ang) * r0 + tz * w * 0.9))
                if not (1 <= qx < X - 1 and 1 <= qz < Z - 1): break
                if rr[qx, y, qz] >= R[qx, y, qz] - 0.5: hitw = True; break   # 本来の壁（棚は無視）
                x, z = qx, qz
                path.append((qx, qz))
            if not hitw or x < 0: continue
            # 棚を切り欠いて、滝を壁沿いに 1 本で通す
            for (px, pz) in path[-6:-1]:
                if B[px, y, pz] != ID['water'] and rr[px, y, pz] > R[px, y, pz] - 8: B[px, y, pz] = 0; solid[px, y, pz] = False
            if B[x, y, z] in (0, ID['vine'], ID['water']) or solid[x, y, z]: B[x, y, z] = ID['fall']; solid[x, y, z] = False
            if y == WATER_Y: fallcols.append((x, z))
# 滝つぼのしぶき
for (cx, cz) in fallcols[::3]:
    for _ in range(25):
        x = int(cx + rng.normal(0, 4)); y = int(WATER_Y + abs(rng.normal(0, 3))); z = int(cz + rng.normal(0, 4))
        if 0 <= x < X and 0 <= y < Y and 0 <= z < Z and B[x, y, z] in (0, ID['water']): B[x, y, z] = ID['fall']
# ---- 泡：滝の落ち口（上が空き）と、下が何かに当たるところ ----
isf = B == ID['fall']
above = np.roll(B, -1, 1); below = np.roll(B, 1, 1)
near = ndimage.binary_dilation(isf, structure=np.ones((3, 1, 3), bool), iterations=2)
lip = isf & ~np.roll(near, -1, 1)   # 上（となりも含む）に滝が続いていない所だけが落ち口
hit = isf & (below == ID['water'])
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
    if trees > 90: break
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
pick = seeds[rng.random(len(seeds)) < np.where(under[tuple(seeds.T)], 0.14, 0.03)]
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
    cx, cz = C
    views = [
        {'name': 's1_rim', 'eye': [cx - 62, Y + 4, cz - 30], 'look': [cx + 30, 60, cz + 20], 'fov': 75},
        {'name': 's2_ramp', 'eye': [cx - 45, 200, cz + 20], 'look': [cx + 60, 150, cz - 10], 'fov': 75},
        {'name': 's3_down', 'eye': [cx + 5, Y + 30, cz - 5], 'look': [cx, 0, cz], 'fov': 80},
        {'name': 's4_up', 'eye': [cx - 30, 14, cz - 30], 'look': [cx + 25, Y, cz + 25], 'fov': 85},
    ]
    n1 = noise((X, Y, Z), 22, 41, 2); n2 = noise((X, Y, Z), 9, 42, 2)
    warm = np.stack([1.28, 1.0, 0.74]); cool = np.stack([0.80, 0.92, 1.12]); green = np.stack([0.72, 1.18, 0.66])
    a = np.clip(n1 * 1.5, -1, 1)[..., None]; g = np.clip(n2 * 2.5 - 0.1, 0, 1)[..., None] * (1 - ys[..., None] / Y * 0.5)
    tint = np.where(a > 0, 1 + (warm - 1) * a, 1 + (cool - 1) * -a)
    tint = tint * (1 - g) + green * g * tint
    tint = (tint * (0.92 + 0.16 * (ys[..., None] / Y))).astype(np.float32)
    rocky = np.isin(B, [ID[n] for n in ('rock', 'rock2', 'rock3', 'brick', 'brick_red', 'brick_big')])
    tint[~rocky] = 1.0
    mesh.build(B, KINDS, atlas, out, tint=tint, extra={'views': views, 'sky': [0.78, 0.85, 0.90], 'fogDensity': 0.0035,
        'fog': [0.82, 0.86, 0.84], 'ambI': 1.5, 'sunI': 3.4, 'sun': [-0.5, 0.75, -0.2], 'shafts': [[cx, cz, 8], [cx + 20, cz - 15, 5], [cx - 25, cz + 10, 4]]})
