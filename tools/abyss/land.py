"""広い峡谷の地形（1000×1000）。段々の台地・深い峡谷・縦穴・岩の塔・天然の橋・張り出した棚・滝。
python3 tools/abyss/land.py <種類> <出力フォルダ> [tile x0 z0 size]
  種類：rim green flood crystal rot ancient heat abyss（docs/abyss_ecology.md の層）
2 次元の高さの場（全体）を作り、3 次元の中身は区画（tile）ごとに作る。
"""
import json, os, sys
import numpy as np
from scipy import ndimage
sys.path.insert(0, os.path.dirname(__file__))

W, Y = 1000, 240
THEMES = {
    #           seed 木   煉瓦 水位 塔   橋  縦穴 苔
    'rim':     dict(seed=1, trees=1.0, brick=0.25, water=26, pillars=40, bridges=8, holes=3, moss=0.0, sky=[0.78, 0.85, 0.90], fog=[0.82, 0.86, 0.84], fogD=0.0022),
    'green':   dict(seed=2, trees=2.2, brick=0.15, water=26, pillars=55, bridges=12, holes=2, moss=-0.4, sky=[0.70, 0.82, 0.74], fog=[0.66, 0.78, 0.66], fogD=0.0030),
    'flood':   dict(seed=3, trees=0.5, brick=0.35, water=70, pillars=60, bridges=10, holes=4, moss=0.0, sky=[0.70, 0.80, 0.86], fog=[0.68, 0.78, 0.82], fogD=0.0028),
    'crystal': dict(seed=4, trees=0.25, brick=0.1, water=26, pillars=70, bridges=6, holes=3, moss=0.3, sky=[0.20, 0.26, 0.40], fog=[0.24, 0.32, 0.46], fogD=0.0032),
    'rot':     dict(seed=5, trees=1.2, brick=0.2, water=30, pillars=45, bridges=8, holes=3, moss=-0.3, sky=[0.36, 0.30, 0.40], fog=[0.40, 0.33, 0.42], fogD=0.0036),
    'ancient': dict(seed=6, trees=0.4, brick=0.85, water=26, pillars=50, bridges=16, holes=2, moss=0.2, sky=[0.76, 0.74, 0.66], fog=[0.78, 0.74, 0.64], fogD=0.0024),
    'heat':    dict(seed=7, trees=0.0, brick=0.3, water=28, pillars=50, bridges=8, holes=4, moss=0.6, sky=[0.50, 0.30, 0.22], fog=[0.56, 0.32, 0.22], fogD=0.0030),
    'abyss':   dict(seed=8, trees=0.15, brick=0.4, water=22, pillars=80, bridges=6, holes=6, moss=0.4, sky=[0.06, 0.06, 0.10], fog=[0.08, 0.08, 0.13], fogD=0.0040),
}
KINDS = [None,
    ('rock', 'cube', 'rock', 'rock', 'rock'), ('rock2', 'cube', 'rock2', 'rock2', 'rock2'), ('rock3', 'cube', 'rock3', 'rock3', 'rock3'),
    ('moss', 'cube', 'moss', 'rock_moss', 'rock'), ('brick', 'cube', 'brick', 'brick', 'brick'), ('brick_red', 'cube', 'brick_red', 'brick_red', 'brick_red'),
    ('brick_moss', 'cube', 'moss', 'brick_moss', 'brick'), ('brick_big', 'cube', 'brick_big', 'brick_big', 'brick_big'),
    ('leaves_d', 'leaf', 'leaves_d', 'leaves_d', 'leaves_d'), ('leaves_l', 'leaf', 'leaves_l', 'leaves_l', 'leaves_l'),
    ('vine', 'cross', 'vine', 'vine', 'vine'), ('log', 'cube', 'log_top', 'bark', 'log_top'), ('water', 'water', 'water', 'water', 'water'),
    ('fall', 'fall', 'fall', 'fall', 'fall'), ('foam', 'fall', 'foam', 'foam', 'foam'), ('flowers', 'cross', 'flowers', 'flowers', 'flowers'),
    ('grass', 'cross', 'grass', 'grass', 'grass'), ('gravel', 'cube', 'gravel', 'gravel', 'gravel'), ('dirt', 'cube', 'dirt', 'dirt', 'dirt'),
]
ID = {k[0]: i for i, k in enumerate(KINDS) if k}
ROCKS = [ID[n] for n in ('rock', 'rock2', 'rock3', 'moss', 'brick', 'brick_red', 'brick_moss', 'brick_big', 'gravel', 'dirt')]

def noise(shape, scale, seed, octaves=3):
    r = np.random.default_rng(seed); out = np.zeros(shape, np.float32); amp = 1.0; tot = 0
    for o in range(octaves):
        s = max(1, int(scale / 2 ** o)); small = r.standard_normal([max(2, n // s + 2) for n in shape]).astype(np.float32)
        z = ndimage.zoom(small, [(n + s) / m for n, m in zip(shape, small.shape)], order=3)[tuple(slice(0, n) for n in shape)]
        out += z * amp; tot += amp; amp *= 0.5
    return out / tot

# ---------------- 2 次元：高さの場 ----------------
def heightfield(T):
    shp = T.get('shape', 'canyon')
    if shp != 'canyon': return SHAPES[shp](T)
    s = T['seed'] * 100; rng = np.random.default_rng(s)
    base = 160 + noise((W, W), 320, s + 1, 4) * 45 + noise((W, W), 60, s + 2, 2) * 8
    # 段々の台地（平らな面と切り立った段）
    S = 26.0; f = base / S; fl = np.floor(f); fr = f - fl
    terr = (fl + np.clip((fr - 0.92) / 0.08, 0, 1)) * S
    # 峡谷：うねる川筋（ノイズの 0 の近く）。幅は場所で変わる。壁は 2〜3 段のベンチ。
    floor = T['water'] - 6
    H = terr.copy()
    for k, (sc, wd) in enumerate([(300, 0.20), (170, 0.11)]):
        n = np.abs(noise((W, W), sc, s + 10 + k, 3))
        w = wd * (0.7 + 0.6 * (noise((W, W), 200, s + 20 + k, 2) * 0.5 + 0.5))
        t = n / w   # 0 = 川の中心、1 = 峡谷の縁
        bench = np.floor(np.clip(t, 0, 1) * 3.0 + 0.0) / 3.0
        bench = bench + np.clip((t * 3 - np.floor(t * 3) - 0.93) / 0.07, 0, 1) / 3.0
        prof = floor + (terr - floor) * np.clip(bench, 0, 1)
        inner = t < 0.33
        prof[inner] = floor
        H = np.where(t < 1, np.minimum(H, prof), H)
    # 縦穴（画像のような丸い穴。段々に細くなり、底は湖）
    holes = []
    for _ in range(T['holes']):
        cx, cz = rng.integers(120, W - 120, 2); R = rng.uniform(50, 110); holes.append((cx, cz, R))
        xx, zz = np.ogrid[:W, :W]; d = np.sqrt((xx - cx) ** 2 + (zz - cz) ** 2)
        d = d + noise((W, W), 20, s + 30 + _, 2) * 8
        ring = floor + np.clip((d - R) / (R * 0.8), 0, 1) * (H - floor)
        ring = np.floor((ring - floor) / 40) * 40 + floor
        H = np.where(d < R * 1.8, np.minimum(H, ring), H)
    # 岩の塔：峡谷・縦穴の中に立つ（裾が広い）
    low = H < terr - 30
    cand = np.argwhere(low[::4, ::4]) * 4
    rng.shuffle(cand)
    pillars = []
    for (x, z) in cand[:T['pillars']]:
        top = terr[x, z] - rng.uniform(0, 40); r0 = rng.uniform(4, 11)
        pillars.append((x, z, r0, top))
        sl = (slice(max(0, x - 40), min(W, x + 40)), slice(max(0, z - 40), min(W, z + 40)))
        xx, zz = np.ogrid[sl[0], sl[1]]; d = np.sqrt((xx - x) ** 2 + (zz - z) ** 2)
        hp = np.where(d < r0, top, top - np.maximum(d - r0, 0) ** 1.6 * 3.0)   # 裾
        H[sl] = np.maximum(H[sl], np.where(d < r0 * 3, hp, -1))
    return H.astype(np.float32), terr.astype(np.float32), holes, pillars, floor

# ---------------- 別の地形の形 ----------------
def _terrace(base, S=26.0, sharp=0.92):
    f = base / S; fl = np.floor(f); fr = f - fl
    return (fl + np.clip((fr - sharp) / (1 - sharp), 0, 1)) * S

def _disc(H, x, z, r, top, slope=1.6, k=3.0, rmax=3.0):
    sl = (slice(max(0, int(x - r * rmax - 4)), min(W, int(x + r * rmax + 4))), slice(max(0, int(z - r * rmax - 4)), min(W, int(z + r * rmax + 4))))
    xx, zz = np.ogrid[sl[0], sl[1]]; d = np.sqrt((xx - x) ** 2 + (zz - z) ** 2)
    hp = np.where(d < r, top, top - np.maximum(d - r, 0) ** slope * k)
    H[sl] = np.maximum(H[sl], hp)

def shape_pillars(T):
    """石柱の森：低い谷底から、細く高い石柱が何百本も立つ。柱どうしを橋がつなぐ。"""
    s = T['seed'] * 100; rng = np.random.default_rng(s); floor = T['water'] - 6
    H = floor + 4 + noise((W, W), 80, s + 1, 3) * 6
    H = np.maximum(H, floor)
    pts = []
    for _ in range(12000):
        x, z = rng.uniform(10, W - 10, 2)
        r = rng.uniform(5, 16)
        if any((x - a) ** 2 + (z - b) ** 2 < (r + c + 6) ** 2 for a, b, c, _ in pts[-400:]): continue
        top = 90 + rng.uniform(0, 1) ** 0.7 * 130 + noise((1, 1), 1, s + _, 1)[0, 0]
        pts.append((x, z, r, top))
        if len(pts) > 700: break
    for (x, z, r, top) in pts: _disc(H, x, z, r, top, 1.5, 2.2, 3.0)
    terr = np.full((W, W), 200, np.float32)
    return H.astype(np.float32), terr, [], [(int(x), int(z), r, top) for x, z, r, top in pts], floor

def shape_bowl(T):
    """段々の大鉢：直径 700 のすり鉢。何十段もの広い棚が湖まで続く。周りは高い台地。"""
    s = T['seed'] * 100; floor = T['water'] - 6
    xx, zz = np.ogrid[:W, :W]
    d = np.sqrt((xx - 500) ** 2 + (zz - 520) ** 2) + noise((W, W), 120, s + 3, 3) * 60
    r = np.clip(d / 380, 0, 1)
    base = floor + r ** 1.4 * 190 + noise((W, W), 50, s + 4, 2) * 6
    H = _terrace(base, 14, 0.85)
    H[d < 90] = floor
    return H.astype(np.float32), H.astype(np.float32), [], [], floor

def shape_slots(T):
    """細い裂け目の迷路：高い台地を、幅 6〜20 の深い裂け目が網のように走る。"""
    s = T['seed'] * 100; floor = T['water'] - 6
    base = 200 + noise((W, W), 300, s + 1, 3) * 15
    H = _terrace(base, 30, 0.95)
    for k, sc in enumerate((120, 70, 200)):
        n = np.abs(noise((W, W), sc, s + 10 + k, 2))
        w = 0.035 + 0.02 * (noise((W, W), 150, s + 20 + k, 2) * 0.5 + 0.5)
        t = n / w
        prof = floor + (H - floor) * np.clip((t - 0.5) / 0.5, 0, 1) ** 0.3
        H = np.where(t < 1, np.minimum(H, prof), H)
    return H.astype(np.float32), H.astype(np.float32), [], [], floor

def shape_sinks(T):
    """穴だらけの台地：大小の丸い縦穴が台地に何十も開く。穴どうしは底で湖につながる所も。"""
    s = T['seed'] * 100; rng = np.random.default_rng(s); floor = T['water'] - 6
    base = 185 + noise((W, W), 260, s + 1, 3) * 20
    H = _terrace(base, 24, 0.92)
    xx, zz = np.ogrid[:W, :W]
    for i in range(40):
        cx, cz = rng.uniform(40, W - 40, 2); R = rng.uniform(15, 70) * (1.6 if i < 4 else 1)
        sl = (slice(max(0, int(cx - R * 2)), min(W, int(cx + R * 2))), slice(max(0, int(cz - R * 2)), min(W, int(cz + R * 2))))
        d = np.sqrt((xx[sl[0]] - cx) ** 2 + (zz[:, sl[1]] - cz) ** 2) + noise((sl[0].stop - sl[0].start, sl[1].stop - sl[1].start), 12, s + 30 + i, 2) * R * 0.12
        depth = floor if rng.random() < 0.7 else floor + rng.uniform(40, 100)
        ring = depth + np.clip((d - R) / (R * 0.5), 0, 1) * (H[sl] - depth)
        ring = np.floor((ring - depth) / 30) * 30 + depth
        H[sl] = np.where(d < R * 1.5, np.minimum(H[sl], ring), H[sl])
    return H.astype(np.float32), H.astype(np.float32), [], [], floor

def shape_mesas(T):
    """卓状の台地：広い谷底の平原に、てっぺんが平らな大きな台地と岩山が島のように立つ。"""
    s = T['seed'] * 100; rng = np.random.default_rng(s); floor = T['water'] - 6
    H = floor + 6 + _terrace(noise((W, W), 200, s + 1, 3) * 20 + 20, 8, 0.8)
    n = noise((W, W), 180, s + 2, 4)
    mesa = n > 0.25
    top = 120 + noise((W, W), 300, s + 3, 2) * 50
    edge = ndimage.distance_transform_edt(mesa)
    step = np.where(edge < 6, top - 60, np.where(edge < 14, top - 25, top))
    H = np.where(mesa, np.maximum(H, _terrace(step, 25, 0.9)), H)
    for _ in range(60):
        x, z = rng.uniform(20, W - 20, 2)
        if not mesa[int(x), int(z)]: _disc(H, x, z, rng.uniform(6, 20), rng.uniform(70, 170), 1.4, 2.5)
    return H.astype(np.float32), H.astype(np.float32), [], [], floor

def shape_gorge(T):
    """大峡谷：幅 200 の大きく曲がる 1 本の峡谷。両岸は何段ものベンチ、中に島の台地。"""
    s = T['seed'] * 100; floor = T['water'] - 6
    base = 200 + noise((W, W), 300, s + 1, 3) * 15
    terr = _terrace(base, 26, 0.93)
    xx, zz = np.meshgrid(np.arange(W), np.arange(W), indexing='ij')
    cz = 500 + np.sin(xx / 160) * 180 + noise((W, W), 200, s + 5, 2) * 80
    t = np.abs(zz - cz) / (110 + noise((W, W), 150, s + 6, 2) * 40)
    bench = np.floor(np.clip(t, 0, 1.0) * 5) / 5 + np.clip((t * 5 - np.floor(t * 5) - 0.92) / 0.08, 0, 1) / 5
    prof = floor + (terr - floor) * np.clip(bench, 0, 1)
    prof[t < 0.25] = floor
    H = np.where(t < 1, prof, terr)
    isl = (noise((W, W), 60, s + 7, 2) > 0.55) & (t < 0.6)
    H = np.where(isl, np.maximum(H, _terrace(base - 40, 26, 0.93)), H)
    return H.astype(np.float32), terr.astype(np.float32), [], [], floor

def shape_overhang(T):
    """大きくえぐれた崖：段は少ないが、崖の下が深くえぐれて屋根のように張り出す（3 次元のえぐれを強く）。"""
    H, terr, holes, pillars, floor = heightfield(dict(T, shape='canyon', pillars=10, holes=1))
    return H, terr, holes, pillars, floor

SHAPES = {'pillars': shape_pillars, 'bowl': shape_bowl, 'slots': shape_slots, 'sinks': shape_sinks, 'mesas': shape_mesas, 'gorge': shape_gorge, 'overhang': shape_overhang}
for _k in SHAPES: THEMES['g_' + _k] = dict(THEMES['green'], shape=_k, seed=20 + len(_k))
THEMES['g_overhang']['under'] = 3

# ---------------- 3 次元：区画の中身 ----------------
def tile(T, F, x0, z0, n):
    H, terr, holes, pillars, floor = F
    s = T['seed'] * 100; rng = np.random.default_rng(s + x0 * 7 + z0 * 13)
    pad = 8; X = Z = n + 2 * pad
    gx0, gz0 = x0 - pad, z0 - pad
    def sub(a):
        out = np.full((X, Z), a.min(), np.float32)
        xs, zs = slice(max(0, gx0), min(W, gx0 + X)), slice(max(0, gz0), min(W, gz0 + Z))
        out[xs.start - gx0:xs.stop - gx0, zs.start - gz0:zs.stop - gz0] = a[xs, zs]; return out
    h = sub(H); tr = sub(terr)
    xs, ys, zs = np.meshgrid(np.arange(X), np.arange(Y), np.arange(Z), indexing='ij')
    hj = h + noise((X, Z), 6, s + x0 + z0, 1) * 0.0
    solid = ys < hj[:, None, :]
    # 崖の下のえぐれ（張り出し）：段の高さの少し下を奥へ削る
    edge = ndimage.grey_erosion(h, size=(5 + 4 * (T.get('under', 1) - 1),) * 2) < h - 8
    cut = noise((X, Y, Z), 10, s + 41, 2)
    U = T.get('under', 1)
    under = edge[:, None, :] & (ys < hj[:, None, :] - 4) & (ys > hj[:, None, :] - 4 - 10 * U) & (cut > 0.15 - 0.15 * (U - 1))
    solid &= ~under
    # 張り出した岩棚（横の帯ごとに外へ）
    shelfn = noise((X, Y, Z), 14, s + 21, 2)
    for y0 in range(int(floor) + 8, Y - 6, 11):
        for y in (y0, y0 + 1, y0 + 2):
            lay = solid[:, y, :]
            it = int(2 + 4 * (0.5 + 0.5 * np.sin(y0 / 23.0 + 1.3)))
            grow = ndimage.binary_dilation(lay, iterations=it) & ~lay & (shelfn[:, y, :] > 0.0)
            solid[:, y, :] |= grow
    # 天然の橋（峡谷をまたぐアーチ）
    brng = np.random.default_rng(s + 77)
    for b in range(T['bridges']):
        ax, az = brng.integers(0, W, 2); ang = brng.uniform(0, np.pi); L = brng.uniform(40, 110)
        bx0, bz0 = ax - np.cos(ang) * L / 2, az - np.sin(ang) * L / 2; bx1, bz1 = ax + np.cos(ang) * L / 2, az + np.sin(ang) * L / 2
        ytop = min(H[int(np.clip(bx0, 0, W - 1)), int(np.clip(bz0, 0, W - 1))], H[int(np.clip(bx1, 0, W - 1)), int(np.clip(bz1, 0, W - 1))]) - 2
        if ytop < floor + 30: continue
        wdt = brng.uniform(2.5, 5)
        for t in np.linspace(0, 1, int(L * 2)):
            cx = bx0 + (bx1 - bx0) * t - gx0; cz = bz0 + (bz1 - bz0) * t - gz0
            if not (-8 <= cx < X + 8 and -8 <= cz < Z + 8): continue
            cy = ytop + 8 * 4 * t * (1 - t) * 0.0 - 3 * (1 - 4 * t * (1 - t))
            xi = slice(max(0, int(cx - wdt - 1)), min(X, int(cx + wdt + 2))); zi = slice(max(0, int(cz - wdt - 1)), min(Z, int(cz + wdt + 2)))
            if xi.start >= xi.stop or zi.start >= zi.stop: continue
            gxx, gzz = np.meshgrid(np.arange(xi.start, xi.stop), np.arange(zi.start, zi.stop), indexing='ij')
            m = (gxx - cx) ** 2 + (gzz - cz) ** 2 <= wdt * wdt
            th = 3 + 5 * (1 - 4 * t * (1 - t))   # 端ほど厚い（アーチ）
            solid[xi, max(0, int(cy - th)):int(cy + 1), zi] |= m[:, None, :]
    solid[:, 0:2, :] = True
    # 浮いた欠片を取る
    lab, nl = ndimage.label(solid)
    keep = np.unique(lab[:, 0, :]); keep = keep[keep > 0]
    solid &= np.isin(lab, keep)
    B = np.zeros((X, Y, Z), np.uint8)
    # 材質：地層
    strata = ys + (noise((X, Y, Z), 24, s + 5, 2) * 6).astype(int)
    band = (strata // 5) % 4
    B[solid] = ID['rock']; B[solid & (band == 1)] = ID['rock2']; B[solid & (band == 3)] = ID['rock3']
    # 煉瓦の廃墟（高い所・塔に）
    bz = noise((X, Y, Z), 22, s + 6, 2) > (0.6 - T['brick'] * 1.2)
    art = solid & bz & (ys > floor + 25)
    B[art] = ID['brick']; B[art & (noise((X, Y, Z), 10, s + 7, 2) > 0.35)] = ID['brick_red']; B[art & ((ys // 13) % 4 == 0)] = ID['brick_big']
    air = ~solid
    topf = solid & np.roll(air, -1, 1); topf[:, -1, :] = False
    B[topf & np.isin(B, [ID['brick'], ID['brick_red'], ID['brick_big']])] = ID['brick_moss']
    B[topf & (B <= ID['rock3']) & (B >= 1) & (noise((X, Y, Z), 10, s + 61, 2) > T['moss'])] = ID['moss']
    sh = np.roll(topf, -1, 1); sh[:, -1:, :] = False
    pick = sh & solid & (noise((X, Y, Z), 6, s + 9, 1) > 0.3)
    B[pick & (B <= ID['rock3']) & (B >= 1)] = ID['moss']
    # 廃墟の窓
    isb = np.isin(B, [ID['brick'], ID['brick_red'], ID['brick_big']])
    surf = isb & ~ndimage.binary_erosion(solid, iterations=2)
    for y0 in range(int(floor) + 30, Y - 20, 26):
        cell = (xs + zs) % 9
        win = (ys >= y0) & (ys < y0 + 12) & (np.abs(cell - 4) <= 2) & ((ys < y0 + 9) | ((ys - y0 - 9) ** 2 + ((cell - 4) * 1.6) ** 2 < 9))
        B[win & surf] = 0
    WY = T['water']
    B[(B == 0) & (ys <= WY) & (ys >= 2)] = ID['water']
    # 滝：高い段の縁から、低い隣へ壁沿いに落ちる
    hh = h.astype(int)
    spring = noise((X, Z), 30, s + 50, 2)
    for _ in range(int(n * n / 2500)):
        x, z = rng.integers(pad, X - pad, 2)
        if spring[x, z] < 0.2: continue
        best = None
        for dx, dz in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            for k in (1, 2, 3):
                qx, qz = x + dx * k, z + dz * k
                if 0 <= qx < X and 0 <= qz < Z and hh[qx, qz] < hh[x, z] - 20: best = (qx, qz, dx, dz); break
            if best: break
        if not best: continue
        qx, qz, dx, dz = best
        wid = int(rng.integers(1, 3)); tx, tz = -dz, dx
        for w in range(-wid, wid + 1):
            fx, fz = qx + tx * w, qz + tz * w
            if not (0 <= fx < X and 0 <= fz < Z): continue
            # 縁の上を切って流れ出しを作る
            for y in range(hh[x, z] - 1, 1, -1):
                v = B[fx, y, fz]
                if v == ID['water']:
                    B[fx, y:y + 3, fz] = np.where(B[fx, y:y + 3, fz] == ID['water'], ID['foam'], B[fx, y:y + 3, fz]); break
                if v != 0 and v != ID['vine']:
                    if y < hh[fx, fz] - 1: break   # 底に着いた
                    B[fx, y, fz] = 0               # 棚は切り欠く
                B[fx, y, fz] = ID['fall']
            if hh[x, z] - 1 < Y: B[fx, hh[x, z] - 1, fz] = ID['foam']
    # 木
    cand = np.argwhere((B == ID['moss']) | (B == ID['brick_moss']))
    rng.shuffle(cand)
    ntree = int(len(cand) * 0.0015 * T['trees'])
    trees = 0
    for (x, y, z) in cand:
        if trees >= ntree: break
        if y + 16 >= Y or x < 6 or x >= X - 6 or z < 6 or z >= Z - 6: continue
        if B[x, y + 1:y + 6, z].any(): continue
        big = rng.random() < 0.08
        hgt = int(rng.integers(5, 11)) + (8 if big else 0)
        if y + hgt + 6 >= Y: continue
        B[x, y + 1:y + 1 + hgt, z] = ID['log']
        r = rng.uniform(3, 5.5) + (1.5 if big else 0); cy = y + hgt
        lx, ly, lz = np.ogrid[-6:7, -4:6, -6:7]
        blob = (lx ** 2 + (ly * 1.4) ** 2 + lz ** 2) < r * r * (0.75 + 0.5 * rng.random((13, 10, 13)))
        sub3 = B[x - 6:x + 7, cy - 4:cy + 6, z - 6:z + 7]
        sub3[(sub3 == 0) & blob] = ID['leaves_d'] if rng.random() < 0.6 else ID['leaves_l']
        trees += 1
    # ツタ
    sb = np.isin(B, ROCKS + [ID['leaves_d'], ID['leaves_l']])
    under = sb & np.roll(B == 0, 1, 1)
    side = np.zeros_like(under)
    for ax, sg in ((0, 1), (0, -1), (2, 1), (2, -1)): side |= sb & np.roll(B == 0, sg, ax)
    seeds = np.argwhere((under | (side & (noise((X, Y, Z), 8, s + 9, 1) > 0.55))) & (ys > floor + 6))
    pk = seeds[rng.random(len(seeds)) < np.where(under[tuple(seeds.T)], 0.10, 0.02)]
    for (x, y, z) in pk:
        L = int(rng.integers(3, 24))
        for (dx, dz) in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            if 0 <= x + dx < X and 0 <= z + dz < Z and B[x + dx, y, z + dz] == 0 and not under[x, y, z]: x, z = x + dx, z + dz; y = y + 1; break
        for k in range(1, L):
            if y - k < 1 or B[x, y - k, z] != 0: break
            B[x, y - k, z] = ID['vine']
    # 草と花
    tops = np.argwhere(((B == ID['moss']) | (B == ID['brick_moss'])) & np.roll(B == 0, -1, 1))
    rr = rng.random(len(tops))
    for (x, y, z), r in zip(tops, rr):
        if y + 1 >= Y: continue
        if r < 0.30: B[x, y + 1, z] = ID['grass']
        elif r < 0.36: B[x, y + 1, z] = ID['flowers']
    return B[pad:-pad, :, pad:-pad], solid[pad:-pad, :, pad:-pad]

def tint_for(B, s):
    X, Yy, Z = B.shape
    ysn = np.arange(Yy)[None, :, None, None] / Yy
    n1 = noise(B.shape, 22, s + 41, 2); n2 = noise(B.shape, 9, s + 42, 2)
    warm = np.array([1.28, 1.0, 0.74]); cool = np.array([0.80, 0.92, 1.12]); green = np.array([0.72, 1.18, 0.66])
    a = np.clip(n1 * 1.5, -1, 1)[..., None]; g = np.clip(n2 * 2.5 - 0.1, 0, 1)[..., None] * (1 - ysn * 0.5)
    t = np.where(a > 0, 1 + (warm - 1) * a, 1 + (cool - 1) * -a); t = t * (1 - g) + green * g * t
    t = (t * (0.92 + 0.16 * ysn)).astype(np.float32)
    t[~np.isin(B, [ID[n] for n in ('rock', 'rock2', 'rock3', 'brick', 'brick_red', 'brick_big')])] = 1.0
    return t

if __name__ == '__main__':
    import mesh, tex
    theme, out = sys.argv[1], sys.argv[2]
    T = THEMES[theme]; os.makedirs(out, exist_ok=True)
    tex.main(out, 'green' if theme.startswith('g_') else theme)
    atlas = json.load(open(os.path.join(out, 'atlas.json')))
    F = heightfield(T)
    np.save(os.path.join(out, 'height.npy'), F[0])
    x0, z0, n = (int(v) for v in sys.argv[3:6]) if len(sys.argv) > 5 else (0, 0, 0)
    if n == 0:
        # 一番低い所（峡谷・縦穴）が多い区画を選ぶ
        H = F[0]; best = None
        for tx in range(0, W - 256, 64):
            for tz in range(0, W - 256, 64):
                sc = -abs(np.mean(H[tx:tx + 256, tz:tz + 256] < 60) - 0.35) * 100 + np.std(H[tx:tx + 256, tz:tz + 256]) * 0.05
                if best is None or sc > best[0]: best = (sc, tx, tz)
        _, x0, z0 = best; n = 256
    B, _ = tile(T, F, x0, z0, n)
    hc = F[0][x0:x0 + n, z0:z0 + n]
    lo = np.unravel_index(np.argmin(hc), hc.shape); hi = np.unravel_index(np.argmax(hc), hc.shape)
    c = n / 2
    views = [{'name': theme + '_a', 'eye': [-25, 200, -25], 'look': [150, 60, 150], 'fov': 70}, {'name': theme + '_c', 'eye': [128, float(T['water'] + 30), 128], 'look': [250, 140, 40], 'fov': 85}]
    json.dump({'x0': int(x0), 'z0': int(z0), 'n': int(n)}, open(os.path.join(out, 'tile.json'), 'w'))
    mesh.build(B, KINDS, atlas, out, tint=tint_for(B, T['seed'] * 100), extra={'views': views, 'sky': T['sky'], 'fogDensity': T['fogD'],
        'fog': T['fog'], 'ambI': 1.5, 'sunI': 3.4 if theme not in ('crystal', 'abyss', 'rot') else 1.6, 'sun': [-0.5, 0.75, -0.2]})
