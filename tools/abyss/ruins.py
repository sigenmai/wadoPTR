"""古代の巨大都市の地形（試作 320×240×320）。建物そのものが地形：
  ・巨大な石の建物の塊が、深い谷（霧と水の谷底）から立ち上がる。下の方は自然の岩（地層・棚）、上は石造り。
  ・建物：段々に後退する構え、付け柱、階ごとの軒、張り出した大きな軒と持ち送り、アーチ窓（階で種類が変わる）、
    吹き放ちの回廊、バルコニー、崩れた上端と穴。屋上は苔の庭と崩れた低い壁、池からこぼれる滝。
  ・ドームの丸い塔、二段の水道橋（途中が崩れて滝）、谷をまたぐ大門。
python3 tools/abyss/ruins.py <出力フォルダ>
"""
import json, os, sys
import numpy as np
from scipy import ndimage
sys.path.insert(0, os.path.dirname(__file__))
from land import KINDS, ID, noise

X, Y, Z = 320, 240, 320
rng = np.random.default_rng(3)
B = np.zeros((X, Y, Z), np.uint8)
WALL, TRIM, PIL, FLOOR, DOME, ROCK = ID['brick'], ID['brick_big'], ID['brick_red'], ID['rock2'], ID['rock3'], ID['rock']
WATER_Y = 8

def box(x0, x1, y0, y1, z0, z1, v, only_air=False):
    x0, x1 = max(0, int(x0)), min(X, int(x1)); y0, y1 = max(0, int(y0)), min(Y, int(y1)); z0, z1 = max(0, int(z0)), min(Z, int(z1))
    if x0 >= x1 or y0 >= y1 or z0 >= z1: return
    if only_air:
        s = B[x0:x1, y0:y1, z0:z1]; s[s == 0] = v
    else: B[x0:x1, y0:y1, z0:z1] = v

def arch_mask(w, h):
    """幅 w・高さ h のアーチ形（下が四角、上が半円）。[u, v] で True = 開口。"""
    u = np.arange(w)[:, None] - (w - 1) / 2; v = np.arange(h)[None, :]
    r = w / 2; spring = h - r
    return (v < spring) | ((v - spring) ** 2 + u ** 2 <= r * r)

# ---------------- 建物 ----------------
def facade_cells(x0, x1, z0, z1):
    """外周の 4 面：(面の向き, u の範囲, 外側の座標を返す関数)。"""
    return [((0, -1), x0, x1, lambda u, d: (u, z0 - 1 - d)), ((0, 1), x0, x1, lambda u, d: (u, z1 + d)),
            ((-1, 0), z0, z1, lambda u, d: (x0 - 1 - d, u)), ((1, 0), z0, z1, lambda u, d: (x1 + d, u))]

def put(x, y, z, v, only_air=True):
    if 0 <= x < X and 0 <= y < Y and 0 <= z < Z and (not only_air or B[x, y, z] == 0): B[x, y, z] = v

def carve_face(x0, x1, z0, z1, y, mask, u0, depth):
    """面ごとに、壁の外側の面から depth マス奥まで mask の形を空ける（u0 = 面上の左端）。"""
    w, h = mask.shape
    for (n, a, b, _) in facade_cells(x0, x1, z0, z1):
        pass

def tier(x0, x1, z0, z1, yb, yt, style, r):
    """建物の 1 段（四角の殻）。style で窓の種類が変わる。"""
    T = 3   # 壁の厚さ
    box(x0, x1, yb, yt, z0, z1, WALL)
    box(x0 + T, x1 - T, yb, yt - 2, z0 + T, z1 - T, 0)          # 中は空（窓から暗い中が見える）
    fh = 12 if style != 'tall' else 18
    for y in range(yb + fh, yt - 2, fh): box(x0 + T, x1 - T, y, y + 1, z0 + T, z1 - T, FLOOR)   # 床
    P = 8 if style != 'arcade' else 10
    for (n, a, b, at) in facade_cells(x0, x1, z0, z1):
        L = b - a
        n_bays = max(1, L // P); off = a + (L - n_bays * P) // 2
        # 付け柱（2 幅・1 張り出し、根元と頭は 2 張り出し）
        for k in range(n_bays + 1):
            u = off + k * P
            for uu in (u - 1, u):
                for y in range(yb, yt):
                    x, z = at(uu, 0); put(x, y, z, PIL)
                    if y < yb + 3 or (y - yb) % fh == fh - 1: x, z = at(uu, 1); put(x, y, z, PIL)
        # 階ごとの軒（1 張り出しの帯）
        for y in list(range(yb + fh - 1, yt, fh)):
            for u in range(a - 1, b + 1):
                x, z = at(u, 0); put(x, y, z, TRIM)
        # 窓
        for k in range(n_bays):
            uc = off + k * P + P // 2
            for yf in range(yb, yt - fh + 1, fh):
                if style == 'arcade':   w, h, gap = P - 3, fh - 3, 0        # 吹き放ちの大アーチ
                elif style == 'paired': w, h, gap = 2, fh - 5, 1            # 細い窓 2 つ
                elif style == 'tall':   w, h, gap = 4, fh - 4, 0
                else:                   w, h, gap = 3, fh - 5, 0
                m = arch_mask(w, h)
                cents = [uc] if gap == 0 else [uc - 2, uc + 1]
                for c in cents:
                    for i in range(w):
                        for j in range(h):
                            if not m[i, j]: continue
                            u = c - w // 2 + i; y = yf + 2 + j
                            for d in range(1, T + 1):
                                x, z = at(u, -d)
                                if 0 <= x < X and 0 <= z < Z and 0 <= y < Y: B[x, y, z] = 0
                    # 窓の下の小さな台
                    for i in range(-1, w + 1):
                        x, z = at(c - w // 2 + i, 0); put(x, yf + 1, z, TRIM)
    # 段の頭：大きな軒（2 段の張り出し）と持ち送り
    for (n, a, b, at) in facade_cells(x0, x1, z0, z1):
        for u in range(a - 3, b + 3):
            for d in (0, 1, 2):
                x, z = at(u, d); put(x, yt - 1, z, TRIM); put(x, yt - 2, z, TRIM)
            if (u - a) % 4 == 0:
                for d in (0, 1):
                    x, z = at(u, d); put(x, yt - 3, z, TRIM)
                x, z = at(u, 0); put(x, yt - 4, z, TRIM)
    # バルコニー
    for _ in range(int(r.integers(0, 4))):
        (n, a, b, at) = facade_cells(x0, x1, z0, z1)[int(r.integers(0, 4))]
        if b - a < 10: continue
        u = int(r.integers(a + 3, b - 8)); y = int(r.integers(yb + 6, max(yb + 7, yt - 8)))
        for uu in range(u, u + 6):
            for d in range(0, 3):
                x, z = at(uu, d); put(x, y, z, TRIM)
                if d == 2 or uu in (u, u + 5): put(x, y + 1, z, TRIM)
            x, z = at(uu, 0); put(x, y - 1, z, TRIM)

def building(x0, x1, z0, z1, top, r):
    """自然の岩の台座の上に、段々に後退する石の建物。"""
    base = int(r.integers(30, 70))
    # 岩の台座（地層。少し裾広がり）
    for y in range(0, base):
        g = int((base - y) * 0.12 + 2)
        box(x0 - g, x1 + g, y, y + 1, z0 - g, z1 + g, ROCK)
    y = base; k = 0
    styles = ['plain', 'arcade', 'paired', 'tall', 'plain', 'arcade']
    while y < top - 20:
        h = int(r.integers(28, 56)); yt = min(top, y + h)
        st = styles[(k + int(r.integers(0, 3))) % len(styles)]
        tier(x0, x1, z0, z1, y, yt, st, r)
        ins = [int(r.integers(1, 6)) for _ in range(4)]
        if x1 - x0 - ins[0] - ins[1] < 16 or z1 - z0 - ins[2] - ins[3] < 16: break
        x0 += ins[0]; x1 -= ins[1]; z0 += ins[2]; z1 -= ins[3]; y = yt; k += 1
    # 屋上：胸壁（凸凹）
    for (n, a, b, at) in facade_cells(x0, x1, z0, z1):
        for u in range(a, b):
            if u % 3 != 0:
                x, z = at(u, -1); put(x, y, z, TRIM)
    return (x0, x1, z0, z1, y)

def tower(cx, cz, R, yb, yt, r):
    """丸い塔：輪の軒・ぐるりのアーチ窓・吹き放ちの最上階・ドームと尖塔。"""
    xx, zz = np.ogrid[:X, :Z]; d = np.sqrt((xx - cx) ** 2 + (zz - cz) ** 2); a = np.arctan2(zz - cz, xx - cx)
    for y in range(0, yb): B[:, y, :][d <= R + (yb - y) * 0.1 + 2] = ROCK
    shell = (d <= R) & (d > R - 2.5); inner = d <= R - 2.5
    fh = 12
    for y in range(yb, yt):
        B[:, y, :][shell] = WALL
        if (y - yb) % fh == fh - 1: B[:, y, :][(d <= R + 1) & (d > R - 2.5)] = TRIM; B[:, y, :][inner] = FLOOR
    n = max(6, int(2 * np.pi * R / 7))
    cell = ((a + np.pi) / (2 * np.pi) * n) % 1.0
    for yf in range(yb, yt - fh + 1, fh):
        top_open = yf >= yt - fh
        w = 0.42 if not top_open else 0.62; hh = fh - 5 if not top_open else fh - 3
        for j in range(hh):
            uu = np.abs(cell - 0.5) / w   # 0..1 窓の中
            rad = 1.0 if j < hh - 3 else np.sqrt(max(0.0, 1 - ((j - (hh - 3)) / 3.0) ** 2))
            B[:, yf + 2 + j, :][shell & (uu < rad * 0.5)] = 0
    # ドーム（肋つき）と尖塔
    for j in range(int(R) + 1):
        rr = np.sqrt(max(0.0, R * R - j * j))
        ring = (d <= rr) & (d > rr - 2.5)
        rib = (np.abs(((a + np.pi) / (2 * np.pi) * 12) % 1.0 - 0.5) > 0.42)
        B[:, yt + j, :][ring] = DOME; B[:, yt + j, :][ring & rib] = TRIM
    box(cx - 1, cx + 2, yt + R, yt + R + 10, cz - 1, cz + 2, TRIM)
    box(cx, cx + 1, yt + R + 10, yt + R + 16, cz, cz + 1, TRIM)
    for y in range(yt - 1, yt + 1): B[:, y, :][(d <= R + 2) & (d > R - 1)] = TRIM

def aqueduct(axis, c, a0, a1, ydeck, r, broken=None, two=True):
    """水道橋：axis=0 で x 方向。c = 横の位置。橋脚の間は半円のアーチ。上に水路。"""
    span, pw, W2 = 16, 4, 4
    for t in range(a0, a1):
        if broken and broken[0] <= t < broken[1]: continue
        k = (t - a0) % span
        for y in range(0, ydeck + 1):
            # アーチ：橋脚の間を半円で空ける
            if k >= pw:
                u = k - pw - (span - pw - 1) / 2; R = (span - pw) / 2
                tiers = [(ydeck - 4, R)] + ([(ydeck - 4 - 34, R)] if two else [])
                hole = any(y < yt0 and (y <= yt0 - R or (y - (yt0 - R)) ** 2 + u * u <= R * R) and y > (yt0 - 30 if i == 0 and two else -1) for i, (yt0, R) in enumerate(tiers))
                if two and ydeck - 4 - 34 < y <= ydeck - 4 - 30: hole = False   # 上下の段の間の梁
                if hole: continue
            v = TRIM if (y == ydeck or y == ydeck - 34 - 4 + 1 and two) else WALL
            for w in range(-W2, W2 + 1):
                x, z = (t, c + w) if axis == 0 else (c + w, t)
                if 0 <= x < X and 0 <= z < Z and B[x, y, z] == 0: B[x, y, z] = v
        # 水路と手すり
        for w in range(-W2, W2 + 1):
            x, z = (t, c + w) if axis == 0 else (c + w, t)
            if not (0 <= x < X and 0 <= z < Z): continue
            if abs(w) == W2: B[x, ydeck + 1, z] = TRIM
            elif abs(w) <= 1: B[x, ydeck, z] = ID['water']
    if broken:   # 崩れた口から滝
        for t in (broken[0] - 1, broken[1]):
            for w in (-1, 0, 1):
                x, z = (t, c + w) if axis == 0 else (c + w, t)
                for y in range(ydeck, 0, -1):
                    xx, zz = (x + (1 if t >= broken[1] else 0) * 0, z)
                    tx, tz = (t + (1 if t < broken[1] - 1 else -1) * 1, c + w) if axis == 0 else (c + w, t + (1 if t < broken[1] - 1 else -1))
                    if 0 <= tx < X and 0 <= tz < Z and B[tx, y, tz] in (0, ID['water']): B[tx, y, tz] = ID['fall']

def gate(axis, c, a0, a1, yb, yt, R):
    """谷をまたぐ大門：厚い壁に巨大なアーチ。アーチは 3 段に奥まる。上に窓の帯。"""
    th = 14; mid = (a0 + a1) / 2
    for t in range(a0, a1):
        for w in range(-th // 2, th // 2):
            for y in range(yb, yt):
                u = t - mid; spring = yb + 70
                rec = 0 if abs(w) > 4 else (2 if abs(w) > 2 else 4)   # 奥ほどアーチが小さい
                Rr = R - rec
                hole = (abs(u) < Rr and y < spring) or ((y - spring) ** 2 + u * u < Rr * Rr)
                if hole: continue
                x, z = (t, c + w) if axis == 0 else (c + w, t)
                if 0 <= x < X and 0 <= z < Z: B[x, y, z] = TRIM if rec and ((y - spring) ** 2 + u * u < (Rr + 2) ** 2) else WALL
    # 上の窓の帯と軒
    for t in range(a0, a1):
        for w in (-th // 2 - 1, th // 2):
            x, z = (t, c + w) if axis == 0 else (c + w, t)
            for y in range(yt - 30, yt, 10): put(x, y, z, TRIM)
            put(x, yt, z, TRIM)
        if (t - a0) % 7 in (2, 3, 4):
            for y in range(yt - 26, yt - 4):
                if (y - (yt - 26)) % 10 < 7:
                    for w in range(-th // 2, th // 2):
                        x, z = (t, c + w) if axis == 0 else (c + w, t)
                        if 0 <= x < X and 0 <= z < Z: B[x, y, z] = 0
    for t in (a0 - 6, a1):   # 両側の塔
        box(t, t + 6, 0, yt + 24, c - th // 2 - 2, c + th // 2 + 2, WALL) if axis == 0 else box(c - th // 2 - 2, c + th // 2 + 2, 0, yt + 24, t, t + 6, WALL)

# ---------------- 配置 ----------------
masses = []
plan = [(10, 90, 10, 100, 210), (120, 200, 0, 70, 190), (225, 310, 15, 120, 225), (0, 70, 140, 230, 170),
        (100, 175, 105, 170, 150), (215, 300, 165, 250, 200), (20, 110, 255, 318, 185), (150, 210, 215, 300, 165)]
for (x0, x1, z0, z1, top) in plan:
    masses.append(building(x0, x1, z0, z1, top + int(rng.integers(-15, 15)), rng))
tower(196, 125, 11, 70, 160, rng)
tower(95, 205, 9, 50, 128, rng)
tower(300, 140, 8, 60, 150, rng)
aqueduct(0, 100, 0, 320, 120, rng, broken=(140, 162))
aqueduct(1, 210, 120, 320, 95, rng, two=True)
gate(1, 112, 230, 300, 0, 140, 22)

# 谷底：岩と水
g = (3 + noise((X, Z), 16, 4) * 3).astype(int)
for x in range(X):
    for z in range(Z):
        B[x, :max(1, g[x, z]), z][B[x, :max(1, g[x, z]), z] == 0] = ROCK
B[:, 1:WATER_Y + 1, :][B[:, 1:WATER_Y + 1, :] == 0] = ID['water']

# ---------------- 崩れ ----------------
solid = np.isin(B, [WALL, TRIM, PIL, FLOOR, DOME])
xs, ys, zs = np.meshgrid(np.arange(X), np.arange(Y), np.arange(Z), indexing='ij')
n1 = noise((X, Y, Z), 14, 71, 3)
hi = ys > 60
B[solid & hi & (n1 > 0.42)] = 0                                   # 大きな欠け
n2 = noise((X, Y, Z), 4, 72, 1)
surf = solid & ~ndimage.binary_erosion(solid, iterations=1)
B[surf & (n2 > 0.75) & hi] = 0                                   # 表面の小さな欠け
# 浮いた欠片を取る
sol = B != 0
sol &= ~np.isin(B, [ID['water'], ID['fall']])
lab, nl = ndimage.label(sol)
keep = np.unique(lab[:, 0:2, :]); keep = keep[keep > 0]
B[sol & ~np.isin(lab, keep)] = 0
# 崩れた石が谷底と棚に積もる
# ---------------- 自然 ----------------
air = B == 0
stone = np.isin(B, [WALL, TRIM, PIL, FLOOR, ROCK, DOME])
top = stone & np.roll(air, -1, 1); top[:, -1, :] = False
mn = noise((X, Y, Z), 9, 61, 2)
B[top & (mn > -0.35) & (B != DOME)] = ID['moss']
# 苔の筋：苔の下へ壁を伝って垂れる
streak = noise((X, 1, Z), 3, 62, 1)[:, 0, :] > 0.3
for k in range(1, 7):
    sh = np.roll(top, -k, 1); sh[:, -k:, :] = False
    m = sh & stone & streak[:, None, :] & (mn > 0.1 + k * 0.08)
    B[m & np.isin(B, [WALL, PIL])] = ID['brick_moss']
    B[m & (B == ROCK)] = ID['moss']
# 屋上の池からこぼれる滝
for (x0, x1, z0, z1, yt) in masses:
    if rng.random() < 0.5: continue
    px, pz = int(rng.integers(x0 + 4, x1 - 10)), int(rng.integers(z0 + 4, z1 - 10))
    box(px, px + 8, yt - 1, yt + 1, pz, pz + 8, ID['water'])
    # 近い縁まで水路、縁から下へ
    for y in range(yt, 0, -1):
        for w in range(3):
            xx, zz = px + 3 + w, z0 - 1
            if 0 <= zz < Z and B[xx, y, zz] in (0, ID['vine']): B[xx, y, zz] = ID['fall']
    box(px + 3, px + 6, yt, yt + 1, z0 - 1, pz, ID['water'])
# 木
cand = np.argwhere((B == ID['moss']) & np.roll(B == 0, -1, 1))
rng.shuffle(cand); t = 0
for (x, y, z) in cand:
    if t > 160: break
    if y + 16 >= Y or x < 6 or x >= X - 6 or z < 6 or z >= Z - 6 or B[x, y + 1:y + 7, z].any(): continue
    h = int(rng.integers(4, 9)); B[x, y + 1:y + 1 + h, z] = ID['log']
    rr_ = rng.uniform(2.5, 4.5); cy = y + h
    lx, ly, lz = np.ogrid[-5:6, -3:5, -5:6]
    blob = (lx ** 2 + (ly * 1.4) ** 2 + lz ** 2) < rr_ * rr_ * (0.75 + 0.5 * rng.random((11, 8, 11)))
    sub = B[x - 5:x + 6, cy - 3:cy + 5, z - 5:z + 6]
    sub[(sub == 0) & blob] = ID['leaves_d'] if rng.random() < 0.5 else ID['leaves_l']; t += 1
# ツタ：軒・窓の上・バルコニーから
sb = np.isin(B, [WALL, TRIM, PIL, ROCK, ID['moss'], ID['brick_moss'], ID['leaves_d'], ID['leaves_l']])
under = sb & np.roll(B == 0, 1, 1)
seeds = np.argwhere(under & (ys > 12))
pk = seeds[rng.random(len(seeds)) < 0.05 * (0.5 + 0.5 * (noise((X, Y, Z), 20, 63, 2)[tuple(seeds.T)] > 0))]
for (x, y, z) in pk:
    for k in range(1, int(rng.integers(3, 30))):
        if y - k < 1 or B[x, y - k, z] != 0: break
        B[x, y - k, z] = ID['vine']
tops = np.argwhere((B == ID['moss']) & np.roll(B == 0, -1, 1))
r_ = rng.random(len(tops))
for (x, y, z), v in zip(tops, r_):
    if y + 1 < Y:
        if v < 0.35: B[x, y + 1, z] = ID['grass']
        elif v < 0.40: B[x, y + 1, z] = ID['flowers']

if __name__ == '__main__':
    import mesh, tex
    out = sys.argv[1]; os.makedirs(out, exist_ok=True)
    tex.main(out, 'ruin')
    atlas = json.load(open(os.path.join(out, 'atlas.json')))
    views = [
        {'name': 'r1_balcony', 'eye': [60, 225, 60], 'look': [200, 60, 200], 'fov': 70},
        {'name': 'r2_gate', 'eye': [112, 14, 200], 'look': [112, 120, 270], 'fov': 80},
        {'name': 'r3_chasm', 'eye': [205, 90, 100], 'look': [140, 140, 250], 'fov': 80},
        {'name': 'r4_vista', 'eye': [-30, 150, 300], 'look': [200, 80, 80], 'fov': 70},
    ]
    tint = np.ones(B.shape + (3,), np.float32)
    n = noise(B.shape, 18, 90, 2)[..., None]
    st = np.isin(B, [WALL, TRIM, PIL, ROCK])[..., None]
    tint = np.where(st, 1 + n * np.array([0.10, 0.08, 0.12]) + (ys[..., None] / Y - 0.5) * 0.12, 1.0).astype(np.float32)
    mesh.build(B, KINDS, atlas, out, tint=tint, extra={'views': views, 'sky': [0.66, 0.78, 0.90], 'fogDensity': 0.0042,
        'fog': [0.80, 0.85, 0.90], 'ambI': 1.6, 'sunI': 3.2, 'sun': [-0.4, 0.8, 0.35], 'shafts': [[120, 140, 8], [200, 180, 6]]})
