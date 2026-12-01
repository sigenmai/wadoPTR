"""拠点（地下の鍛冶の都）のブロック配置を作る（設計書「7. ロビー（拠点）」）。

python3 tools/lobby/gen_lobby.py <出力 json>
  出力：大きさ・ブロックの種類・配置（ランレングス）・光・スポーン・確認用のカメラ位置（ロケーション）

座標は 1 = 1 ブロック = 1m。x 右、y 上、z 奥。手前（z = 0 側）の壁に鉱山への出動口がある。
大きな洞窟（約 74×52×56）の中に、吹き抜け（アトリウム）を囲む 3 段の建物：
  下の段（床 y = 4）：鍛冶場（溶岩の炉 4 つ）・出動口（トロッコの坑道）・脇の洞穴の練習場
  中の段（床 y = 16）：工房・救護所・依頼の掲示板・見張り台・番人の石像
  上の段（床 y = 28）：売り場（鉱石の山）・相場の掲示板・稼ぎのランキング・倉庫・レール
天井の真ん中に地上への大きな穴（光が差し込む）、天井から吹き抜けへ鎖とランタンが下がる。
"""
import json, math, os, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from blocks import BLOCKS

X, Y, Z = 80, 62, 64
F0, F1, F2 = 4, 16, 28          # 各段の床の上（立つ高さ）
AX0, AX1, AZ0, AZ1 = 26, 57, 14, 45   # 吹き抜け（両端を含む）


class World:
    def __init__(self):
        self.names = ['air'] + list(BLOCKS.keys())
        self.idof = {n: i for i, n in enumerate(self.names)}
        self.a = np.zeros((X, Y, Z), np.uint8)
        self.lights = []      # (x, y, z, r, g, b, range, intensity)
        self.labels = []

    def set(self, x, y, z, n):
        if 0 <= x < X and 0 <= y < Y and 0 <= z < Z:
            self.a[x, y, z] = self.idof[n]

    def get(self, x, y, z):
        if 0 <= x < X and 0 <= y < Y and 0 <= z < Z: return self.names[self.a[x, y, z]]
        return 'stone'

    def fill(self, x0, y0, z0, x1, y1, z1, n):
        xa, xb = sorted((x0, x1)); ya, yb = sorted((y0, y1)); za, zb = sorted((z0, z1))
        xa, ya, za = max(xa, 0), max(ya, 0), max(za, 0)
        xb, yb, zb = min(xb, X - 1), min(yb, Y - 1), min(zb, Z - 1)
        if xa > xb or ya > yb or za > zb: return
        self.a[xa:xb + 1, ya:yb + 1, za:zb + 1] = self.idof[n]

    def light(self, x, y, z, col, rng, inten):
        self.lights.append([round(x, 2), round(y, 2), round(z, 2), *col, rng, inten])


WARM = (1.0, 0.72, 0.42); LAVA = (1.0, 0.45, 0.12); PURPLE = (0.78, 0.3, 1.0); SKY = (0.75, 0.85, 1.0)


def hashf(x, y, z, s=0):
    h = (x * 374761393 + y * 668265263 + z * 2147483647 + s * 1274126177) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return (h & 0xFFFF) / 65535.0


def value_noise(x, y, z, cell, s):
    """なめらかなノイズ（0..1）。"""
    fx, fy, fz = x / cell, y / cell, z / cell
    x0, y0, z0 = math.floor(fx), math.floor(fy), math.floor(fz)
    tx, ty, tz = fx - x0, fy - y0, fz - z0
    tx, ty, tz = tx * tx * (3 - 2 * tx), ty * ty * (3 - 2 * ty), tz * tz * (3 - 2 * tz)
    v = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (tx if dx else 1 - tx) * (ty if dy else 1 - ty) * (tz if dz else 1 - tz)
                v += w * hashf(x0 + dx, y0 + dy, z0 + dz, s)
    return v


# ---------------------------------------------------------------------------
# 洞窟
# ---------------------------------------------------------------------------
SKY_X, SKY_Z, SKY_R = 44, 38, 7

def carve_cave(w):
    w.fill(0, 0, 0, X - 1, Y - 1, Z - 1, 'stone')
    cx, cz = 40, 32
    for x in range(X):
        for z in range(Z):
            # 壁の内側までの距離（角の丸い四角）＋ ゆるいゆらぎ（宙に浮く岩を作らないよう、細かいノイズは使わない）
            dx = max(0, abs(x - cx) - 34); dz = max(0, abs(z - cz) - 27)
            # 壁からの符号つき距離（外 = +、内 = −）。ゆらぎは壁の近くでだけ効く
            sd = math.hypot(dx, dz) if (dx or dz) else -min(34 - abs(x - cx), 27 - abs(z - cz))
            n2 = (value_noise(x, 0, z, 7, 1) - 0.5) * 5
            ceil = 56 - ((x - cx) / 40) ** 2 * 10 - ((z - cz) / 32) ** 2 * 8 + (value_noise(x, 0, z, 5, 3) - 0.5) * 5
            for y in range(1, Y):
                lean = (value_noise(x, y, z, 9, 2) - 0.5) * 3
                wall = sd + n2 + lean - 1.5
                if wall < 0 and 1 <= y < ceil:
                    w.a[x, y, z] = 0
                else:
                    r = hashf(x, y, z, 9)
                    if r < 0.012: w.set(x, y, z, 'coal_ore')
                    elif r < 0.018: w.set(x, y, z, 'copper_ore')
                    elif value_noise(x, y, z, 4, 4) > 0.72: w.set(x, y, z, 'hardstone')
    # 地上への穴
    for x in range(X):
        for z in range(Z):
            d = math.hypot(x - SKY_X, z - SKY_Z)
            rr = SKY_R + (value_noise(x, 0, z, 3, 5) - 0.5) * 2.5
            for y in range(40, Y):
                grow = (y - 40) * 0.15
                if d < rr + grow:
                    w.a[x, y, z] = 0
                elif d < rr + grow + 1.6 and w.a[x, y, z] != 0:
                    w.set(x, y, z, 'skylight_stone')   # 光の当たる縁
    # 床の下は全部埋める
    w.fill(0, 0, 0, X - 1, F0 - 2, Z - 1, 'stone')
    remove_floating(w)


def remove_floating(w):
    """外の岩とつながっていない岩のかたまり（宙に浮く岩）を消す。"""
    solid = w.a != 0
    keep = np.zeros_like(solid)
    keep[0, :, :] = keep[-1, :, :] = True; keep[:, 0, :] = keep[:, -1, :] = True; keep[:, :, 0] = keep[:, :, -1] = True
    keep &= solid
    while True:
        g = keep.copy()
        g[1:] |= keep[:-1]; g[:-1] |= keep[1:]
        g[:, 1:] |= keep[:, :-1]; g[:, :-1] |= keep[:, 1:]
        g[:, :, 1:] |= keep[:, :, :-1]; g[:, :, :-1] |= keep[:, :, 1:]
        g &= solid
        if (g == keep).all(): break
        keep = g
    w.a[solid & ~keep] = 0


# ---------------------------------------------------------------------------
# 床と建物
# ---------------------------------------------------------------------------
def in_atrium(x, z):
    return AX0 <= x <= AX1 and AZ0 <= z <= AZ1


def floors(w):
    # 下の段：全面の床（真ん中は黒いタイル、ふちは磨いた石）
    for x in range(X):
        for z in range(Z):
            if w.a[x, F0, z] == 0 or w.a[x, F0 - 1, z] == 0:
                inner = 8 <= x <= 71 and 6 <= z <= 57
                w.set(x, F0 - 1, z, 'dark_tiles' if inner and not (x % 8 == 0 or z % 8 == 0) else 'polished_stone')
    # 中と上の段：吹き抜けのまわり
    def level(y, rects):
        for (x0, z0, x1, z1) in rects:
            for x in range(x0, x1 + 1):
                for z in range(z0, z1 + 1):
                    if in_atrium(x, z): continue
                    w.set(x, y - 1, z, 'polished_stone' if (x % 8 == 0 or z % 8 == 0) else 'planks_dark')
                    w.set(x, y - 2, z, 'stone_bricks')     # 床の下の梁
    level(F1, [(6, 6, 74, 13), (6, 6, 25, 58), (58, 6, 74, 58), (6, 46, 74, 58)])     # 中の段：吹き抜けを囲む輪
    level(F2, [(6, 20, 21, 58), (6, 46, 74, 58), (62, 30, 74, 58)])                  # 上の段：左・奥・右奥
    # 床の上の空気を空ける（洞窟の壁にめり込む所は掘る）
    def clear(y, rects, h=10):
        for (x0, z0, x1, z1) in rects:
            for x in range(x0, x1 + 1):
                for z in range(z0, z1 + 1):
                    if in_atrium(x, z): continue
                    for yy in range(y, y + h):
                        if w.get(x, yy, z) in ('stone', 'hardstone', 'coal_ore', 'copper_ore'): w.set(x, yy, z, 'air')
    clear(F1, [(6, 6, 74, 13), (6, 6, 25, 58), (58, 6, 74, 58), (6, 46, 74, 58)], 10)
    clear(F2, [(6, 20, 21, 58), (6, 46, 74, 58), (62, 30, 74, 58)], 12)
    clear(F0, [(4, 4, 76, 60)], 11)


def edge_band(w):
    """吹き抜けに面した床のふち：石レンガの帯と、木の手すり。"""
    for y in (F1, F2):
        for x in range(AX0 - 1, AX1 + 2):
            for z in range(AZ0 - 1, AZ1 + 2):
                if in_atrium(x, z): continue
                if w.get(x, y - 1, z) == 'air': continue
                nb = [(x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1)]
                if not any(in_atrium(a, b) for a, b in nb): continue
                w.set(x, y - 1, z, 'stone_trim'); w.set(x, y - 2, z, 'stone_bricks')
                ax = 'x' if (in_atrium(x, z + 1) or in_atrium(x, z - 1)) else 'z'
                w.set(x, y, z, 'fence_' + ax)


def pillars(w):
    """吹き抜けのまわりの石の柱（下の段から天井近くまで）。"""
    pts = []
    for x in range(AX0 - 3, AX1 + 3, 8):
        pts += [(x, AZ0 - 3), (x, AZ1 + 2)]
    for z in range(AZ0 + 5, AZ1, 8):
        pts += [(AX0 - 3, z), (AX1 + 2, z)]
    for (px, pz) in pts:
        if pz == AZ1 + 2 and 36 <= px <= 50: continue   # 奥の門と石像の前は柱を抜いて見通す
        under_top = w.get(px, F2 - 1, pz) != 'air'    # 上の段の床がある所は、その床で止める
        top = F2 if under_top else F2 + 9
        for y in range(F0, top):
            for dx in (0, 1):
                for dz in (0, 1):
                    n = 'stone_trim' if y in (F1 - 1, F2 - 1, top - 1) else ('stone_bricks_dark' if y < F0 + 2 else 'stone_bricks')
                    w.set(px + dx, y, pz + dz, n)
        # 柱のそば（吹き抜けの外側）にランタン
        ox = -1 if px < AX0 else 2 if px > AX1 else 0
        oz = -1 if pz < AZ0 else 2 if pz > AZ1 else 0
        if ox or oz:
            for L in (F0, F1, F2):
                lx, lz = px + (ox if ox else 0), pz + (oz if oz else 0)
                if w.get(lx, L, lz) == 'air' and w.get(lx, L - 1, lz) != 'air':
                    w.set(lx, L, lz, 'lantern'); w.light(lx + 0.5, L + 1.2, lz + 0.5, WARM, 9, 0.9)
        # 柱の頭から天井へ太い木の梁（上の段の床の下の柱は床で終わり）
        for y in (range(top, top + 14) if not under_top else []):
            if w.get(px, y, pz) in ('stone', 'hardstone'): break
            w.set(px, y, pz, 'log_dark')


def stairs_flights(w):
    # 下 → 中：吹き抜けの左ふちに沿って、奥から手前へ上る（3 列）
    for i in range(F1 - F0):
        z = AZ1 - 1 - i; y = F0 + i
        for x in range(AX0, AX0 + 3):
            w.set(x, y, z, 'stairs_n')
            for yy in range(y - 1, F0 - 1, -1):    # 段の下を埋める板（側面は石レンガ）
                if x == AX0 + 2: w.set(x, yy, z, 'stone_bricks')
        if i % 4 == 0:
            for yy in range(F0, y): w.set(AX0 + 2, yy, z, 'log_dark')
    zl = AZ1 - 1 - (F1 - F0)            # 踊り場
    for z in range(zl - 2, zl + 1):
        for x in range(AX0, AX0 + 3): w.set(x, F1 - 1, z, 'planks_dark')
    for z in range(zl - 2, AZ1 - 1):
        w.set(AX0 + 3, F0 + max(0, (AZ1 - 1 - z)), z, 'fence_z') if False else None
    # 中 → 上：吹き抜けの右ふちに沿って、手前から奥へ上る
    for i in range(F2 - F1):
        z = 34 + i; y = F1 + i
        for x in range(AX1 - 2, AX1 + 1):
            w.set(x, y, z, 'stairs_s')
        for yy in range(F1, y): w.set(AX1 - 2, yy, z, 'stone_bricks')
    for z in range(30, 34):            # 中の段の右からの渡り板
        for x in range(AX1 - 2, AX1 + 1): w.set(x, F1 - 1, z, 'planks_dark')
    for z in range(34 + (F2 - F1), AZ1 + 1):   # 上の段への渡り
        for x in range(AX1 - 2, AX1 + 1): w.set(x, F2 - 1, z, 'planks_dark')


# ---------------------------------------------------------------------------
# 下の段
# ---------------------------------------------------------------------------
def forge(w, cx, cz):
    """溶岩の炉：暗い石レンガの縁で囲んだ溶岩の池、奥に炉（2 段）、そばに金床。"""
    for x in range(cx - 3, cx + 4):
        for z in range(cz - 3, cz + 4):
            edge = abs(x - cx) == 3 or abs(z - cz) == 3
            if edge:
                w.set(x, F0, z, 'stone_bricks_dark')
            else:
                w.set(x, F0 - 1, z, 'lava')
    for x in range(cx - 2, cx + 3):        # 奥の炉
        w.set(x, F0, cz + 4, 'furnace'); w.set(x, F0 + 1, cz + 4, 'furnace')
        w.set(x, F0 + 2, cz + 4, 'stone_bricks_dark')
    for y in range(F0 + 3, F0 + 9):        # 煙突
        w.set(cx, y, cz + 4, 'stone_bricks_dark'); w.set(cx - 1, y, cz + 4, 'stone_bricks_dark')
    w.set(cx + 4, F0, cz - 1, 'anvil'); w.set(cx - 4, F0, cz + 1, 'anvil')
    w.set(cx + 4, F0, cz + 2, 'barrel'); w.set(cx - 4, F0, cz - 2, 'crate')
    w.light(cx + 0.5, F0 + 1.5, cz + 0.5, LAVA, 14, 3.2)


def bottom_level(w):
    for (cx, cz) in ((32, 22), (51, 22), (32, 38), (51, 38)):
        forge(w, cx, cz)
    # 出動口：手前の壁の坑道（トロッコ）
    gx0, gx1 = 37, 45
    for x in range(gx0 - 2, gx1 + 3):
        for y in range(F0, F0 + 10):
            for z in range(0, 7):
                w.set(x, y, z, 'stone_bricks')
    for x in range(gx0, gx1 + 1):
        for y in range(F0, F0 + 7):
            for z in range(0, 7): w.set(x, y, z, 'air')
        w.set(x, F0 + 7, 6, 'stone_trim')
    for y in range(F0, F0 + 7):
        w.set(gx0 - 1, y, 6, 'stone_trim'); w.set(gx1 + 1, y, 6, 'stone_trim')
    for z in range(0, 30):                     # 2 本のレール
        w.set(39, F0, z, 'rail_z'); w.set(43, F0, z, 'rail_z')
    w.set(39, F0, 9, 'minecart_copper'); w.set(43, F0, 12, 'minecart')
    w.set(39, F0, 29, 'crate'); w.set(43, F0, 29, 'crate')        # 車止め
    for x in range(gx0 + 1, gx1):              # 出動ランクと縛りの掲示板（坑道の上）
        w.set(x, F0 + 8, 7, 'market_board')
    w.set(gx0 - 1, F0 + 3, 7, 'lantern'); w.set(gx1 + 1, F0 + 3, 7, 'lantern')
    w.set(gx0 - 2, F0, 7, 'crystal_lamp'); w.set(gx1 + 2, F0, 7, 'crystal_lamp')
    w.light(41, F0 + 4, 8, WARM, 12, 1.6)
    w.light(41, F0 + 3, 2, PURPLE, 8, 1.0)
    # 道具棚（鍛冶場の売り物）
    for z in range(16, 44, 4):
        w.set(24, F0, z, 'chest'); w.set(24, F0 + 1, z, 'iron_block' if z % 8 else 'copper_block')
    # 練習場：左の壁の洞穴
    for x in range(0, 9):
        for z in range(18, 32):
            for y in range(F0, F0 + 6):
                if 1 <= x <= 6 and (x - 3) ** 2 / 9 + ((z - 25) / 7) ** 2 + ((y - F0 - 2) / 4) ** 2 < 1.4:
                    w.set(x, y, z, 'air')
            if x <= 6: w.set(x, F0 - 1, z, 'gravel')
    # 洞穴の壁（空気に面した石）に鉱石を埋める
    ores = ['coal_ore', 'copper_ore', 'iron_ore', 'coal_ore', 'gold_ore', 'copper_ore']
    k = 0
    for x in range(0, 9):
        for z in range(17, 33):
            for y in range(F0, F0 + 7):
                if w.get(x, y, z) not in ('stone', 'hardstone'): continue
                nb = [w.get(x + 1, y, z), w.get(x - 1, y, z), w.get(x, y + 1, z), w.get(x, y, z + 1), w.get(x, y, z - 1)]
                if 'air' in nb and hashf(x, y, z, 31) < 0.3:
                    w.set(x, y, z, ores[k % len(ores)]); k += 1
    for z in (19, 31):
        for y in range(F0, F0 + 5): w.set(7, y, z, 'log_dark')
    for z in range(19, 32): w.set(7, F0 + 5, z, 'log_dark')
    w.set(6, F0 + 4, 25, 'lantern'); w.light(5, F0 + 3, 25, WARM, 8, 1.2)


# ---------------------------------------------------------------------------
# 中の段
# ---------------------------------------------------------------------------
def statue(w, cx, cz, hs=1):
    """番人の石像：金槌を持ったひげの坑夫（前 = -Z を向く）。足元 y = F1、高さ 11。"""
    y = F1
    w.fill(cx - 3, y, cz - 2, cx + 3, y, cz + 2, 'stone_trim')                     # 台座
    w.fill(cx - 2, y + 1, cz - 1, cx - 1, y + 2, cz + 1, 'stone_bricks')            # 脚（太く短い）
    w.fill(cx + 1, y + 1, cz - 1, cx + 2, y + 2, cz + 1, 'stone_bricks')
    w.fill(cx - 3, y + 3, cz - 1, cx + 3, y + 6, cz + 1, 'polished_stone')          # 胴（樽のように太い）
    w.fill(cx - 3, y + 4, cz - 1, cx + 3, y + 4, cz + 1, 'gold_block')              # 金の帯
    w.fill(cx - 4, y + 4, cz, cx - 4, y + 6, cz, 'polished_stone')                  # 腕
    w.fill(cx + 4, y + 4, cz, cx + 4, y + 6, cz, 'polished_stone')
    w.set(cx - 4, y + 3, cz, 'iron_block'); w.set(cx + 4, y + 3, cz, 'iron_block')   # こぶし
    w.fill(cx - 2, y + 7, cz - 1, cx + 2, y + 9, cz + 1, 'polished_stone')          # 頭
    w.fill(cx - 2, y + 4, cz - 2, cx + 2, y + 8, cz - 2, 'cloth_orange')            # ひげ（胸まで）
    w.fill(cx - 1, y + 3, cz - 2, cx + 1, y + 3, cz - 2, 'cloth_orange')
    w.set(cx - 1, y + 9, cz - 2, 'crystal_lamp'); w.set(cx + 1, y + 9, cz - 2, 'crystal_lamp')   # 光る目
    w.set(cx, y + 9, cz - 2, 'polished_stone')
    w.fill(cx - 3, y + 10, cz - 2, cx + 3, y + 10, cz + 2, 'iron_block')            # 兜のつば
    w.set(cx, y + 10, cz - 2, 'gold_block')                                        # 兜の前の飾り（上の段の床に当たらない高さ）
    for yy in range(y + 1, y + 9): w.set(cx + 5 * hs, yy, cz - 1, 'log_dark')       # 金槌の柄（外側の手）
    w.fill(cx + 5 * hs, y + 8, cz - 2, cx + 6 * hs, y + 10, cz, 'iron_block')       # 金槌の頭
    w.light(cx, y + 9, cz - 3, PURPLE, 6, 0.8)


def middle_level(w):
    # 工房（左）：作業台・バックパックの台・棚
    for z in (18, 22, 26):
        w.set(14, F1, z, 'table'); w.set(15, F1, z, 'table')
        w.set(12, F1, z, 'chest')
    for z in range(16, 30):                     # 壁の棚
        for y in (F1, F1 + 1, F1 + 2):
            n = ['barrel', 'crate', 'barrel', 'copper_block', 'crate', 'iron_block'][(z + y) % 6]
            w.set(7, y, z, n if (z + y) % 3 else 'planks_dark')
        w.set(7, F1 + 3, z, 'log_dark')
    w.set(18, F1, 20, 'anvil')
    for (x, z) in ((11, 17), (11, 27)): w.set(x, F1, z, 'post'); w.set(x, F1 + 1, z, 'lantern')
    w.light(13, F1 + 3, 22, WARM, 10, 1.3)
    # 救護所（右手前）：寝台と薬棚、赤い布の天幕
    for z in (16, 19, 22, 25):
        w.set(70, F1, z, 'bed'); w.set(71, F1, z, 'bed')
    for z in range(15, 28):
        w.set(73, F1, z, 'barrel' if z % 2 else 'chest'); w.set(73, F1 + 1, z, 'crate' if z % 3 == 0 else 'planks_dark')
        w.set(69, F1 + 4, z, 'cloth_red'); w.set(70, F1 + 4, z, 'cloth_red'); w.set(71, F1 + 4, z, 'cloth_red')
    for z in (15, 27):
        for y in range(F1, F1 + 4): w.set(68, y, z, 'post')
    w.set(66, F1, 21, 'lantern'); w.light(70, F1 + 2.5, 21, WARM, 9, 1.2)
    # 依頼の掲示板（右奥の壁）
    for z in range(33, 41):
        for y in range(F1 + 1, F1 + 4): w.set(74, y, z, 'notice_board')
        w.set(74, F1 + 4, z, 'log_dark'); w.set(74, F1, z, 'log_dark')
    w.set(72, F1, 32, 'lantern'); w.set(72, F1, 41, 'lantern'); w.light(71, F1 + 2, 36.5, WARM, 9, 1.2)
    # 見張り台（手前の真ん中から吹き抜けへ張り出す）
    for x in range(38, 46):
        for z in range(AZ0, AZ0 + 5):
            w.set(x, F1 - 1, z, 'planks_dark'); w.set(x, F1 - 2, z, 'stone_bricks')
            w.set(x, F1, z, 'air')
    for x in range(38, 46): w.set(x, F1, AZ0 + 4, 'fence_x')
    for z in range(AZ0, AZ0 + 5): w.set(37, F1, z, 'fence_z'); w.set(46, F1, z, 'fence_z')
    w.set(38, F1 + 1, AZ0 + 4, 'lantern'); w.set(45, F1 + 1, AZ0 + 4, 'lantern')
    for y in range(F1 - 2, F0 - 1, -1):         # 見張り台を支える柱
        for x in (38, 45): w.set(x, y, AZ0 + 4, 'log_dark')
    w.light(41.5, F1 + 2, AZ0 + 3, WARM, 9, 1.1)
    # 番人の石像（奥の回廊、門の両わき）と奥の門
    statue(w, 34, 51, -1); statue(w, 48, 51, 1)
    for x in range(38, 45):
        for y in range(F1, F1 + 8): w.set(x, y, 58, 'stone_bricks_dark')
    for x in range(39, 44):
        for y in range(F1, F1 + 6): w.set(x, y, 58, 'chest' if y == F1 and x in (39, 43) else 'air')
    for y in range(F1, F1 + 7): w.set(38, y, 57, 'stone_trim'); w.set(44, y, 57, 'stone_trim')
    w.set(41, F1 + 6, 57, 'crystal_lamp')


# ---------------------------------------------------------------------------
# 上の段
# ---------------------------------------------------------------------------
def ore_pile(w, cx, cz, n, h):
    for y in range(h):
        r = h - 1 - y
        for x in range(cx - r, cx + r + 1):
            for z in range(cz - r, cz + r + 1):
                if hashf(x, y, z, 7) < 0.85 or y == 0: w.set(x, F2 + y, z, n)


def top_level(w):
    # レール（奥の段の手前のふち沿い）とトロッコ
    for x in range(8, 74): w.set(x, F2, 47, 'rail_x')
    for (x, n) in ((14, 'minecart_gold'), (22, 'minecart_copper'), (58, 'minecart'), (66, 'minecart_gold')):
        w.set(x, F2, 47, n)
    # 売り場：カウンターと鉱石の山
    for x in range(30, 53):
        w.set(x, F2, 51, 'polished_stone'); w.set(x, F2 + 1, 51, 'slab_planks')
    for x in range(30, 53, 5): w.set(x, F2 + 1, 51, 'lantern')
    ore_pile(w, 33, 55, 'gold_block', 3); ore_pile(w, 40, 56, 'copper_block', 2); ore_pile(w, 46, 55, 'iron_block', 3)
    w.set(36, F2, 54, 'crate'); w.set(36, F2 + 1, 54, 'gold_block'); w.set(50, F2, 54, 'barrel')
    # 相場の掲示板（奥の壁）と稼ぎのランキング
    for x in range(34, 47):
        for y in range(F2 + 3, F2 + 7): w.set(x, y, 59, 'market_board')
        w.set(x, F2 + 7, 59, 'stone_trim'); w.set(x, F2 + 2, 59, 'stone_trim')
    for x in range(52, 58):
        for y in range(F2, F2 + 6):
            w.set(x, y, 59, 'gold_block' if x in (52, 57) or y in (F2, F2 + 5) else 'polished_stone')
    w.light(40, F2 + 4, 56, WARM, 14, 1.8)
    for x in (31, 51): w.set(x, F2, 58, 'lantern')
    # 倉庫（左）：木箱・樽・宝箱の山
    for z in range(22, 45):
        for x in range(7, 20):
            if (x + z) % 5 == 0 or x in (10, 15): continue
            h = int(hashf(x, 0, z, 11) * 4)
            for y in range(h):
                n = ['crate', 'barrel', 'crate', 'chest'][int(hashf(x, y, z, 12) * 4)]
                w.set(x, F2 + y, z, n)
    w.set(12, F2, 24, 'lantern'); w.light(12, F2 + 3, 32, WARM, 12, 1.2)
    # 右奥の上：倉庫の続き
    for z in range(32, 45):
        for x in range(66, 74):
            if (x * 3 + z) % 4 == 0: continue
            for y in range(int(hashf(x, 1, z, 13) * 3)): w.set(x, F2 + y, z, 'crate' if (x + y + z) % 2 else 'barrel')


def chains(w):
    """天井から吹き抜けへ下がる鎖。先にランタン。"""
    for i, (x, z) in enumerate(((30, 18), (36, 30), (47, 20), (53, 33), (40, 42), (29, 41), (48, 28), (35, 23))):
        top = Y - 1
        while top > 0 and w.a[x, top, z] == 0: top -= 1
        # 天井に当たるまで上へ。穴の真下は避けた配置
        y = top - 1
        end = int(22 + hashf(x, 0, z, 21) * 14)
        while y > end:
            w.set(x, y, z, 'chain'); y -= 1
        w.set(x, y, z, 'lantern')
        w.light(x + 0.5, y + 0.4, z + 0.5, WARM, 11, 1.4)


def build():
    w = World()
    carve_cave(w)
    floors(w)
    pillars(w)
    edge_band(w)
    stairs_flights(w)
    bottom_level(w)
    middle_level(w)
    top_level(w)
    chains(w)
    # 上からの光（穴の中）
    w.light(SKY_X + 0.5, 50, SKY_Z + 0.5, SKY, 40, 2.0)
    return w


LOCATIONS = [
    # name, 日本語, 目の位置, 見る点
    ('00_overview', '全景（手前の上から吹き抜けを見下ろす）', (43.5, 37, 10), (42, 4, 42)),
    ('01_top_market', '上の段：売り場と相場の掲示板', (43, F2 + 1.8, 48.5), (40, F2 + 2.5, 59)),
    ('02_top_ranking_rail', '上の段：レールとランキング', (68, F2 + 1.6, 49), (40, F2 + 1, 50)),
    ('03_top_warehouse', '上の段：倉庫', (14, F2 + 2.2, 52), (12, F2 + 0.5, 26)),
    ('04_mid_workshop', '中の段：工房', (20, F1 + 1.8, 28), (9, F1 + 0.5, 19)),
    ('05_mid_infirmary', '中の段：救護所と依頼の掲示板', (61, F1 + 1.6, 12), (72, F1 + 1, 32)),
    ('06_mid_lookout', '中の段：見張り台から鍛冶場を見下ろす', (41.5, F1 + 2.4, AZ0 + 4.7), (41.5, F0, 34)),
    ('07_mid_statues', '中の段：番人の石像と奥の門', (41.5, F1 + 4, 31), (41.5, F1 + 5, 58)),
    ('08_bottom_forge', '下の段：鍛冶場（溶岩の炉）', (41, F0 + 1.6, 30), (51, F0 + 1, 22)),
    ('09_bottom_gate', '下の段：出動口（トロッコの坑道）', (41, F0 + 2.2, 26), (41, F0 + 3, 0)),
    ('10_practice', '脇の洞穴：練習用の採掘場', (12, F0 + 1.6, 25), (0, F0 + 2, 25)),
    ('11_up_skylight', '下の段から天井の穴を見上げる', (44, F0 + 1.6, 30), (44, 60, 38)),
]


def export(w, path):
    flat = w.a.transpose(1, 2, 0).reshape(-1)   # 添字 = x + z*X + y*X*Z
    rle = []
    cur, n = int(flat[0]), 0
    for v in flat:
        v = int(v)
        if v == cur: n += 1
        else: rle += [cur, n]; cur, n = v, 1
    rle += [cur, n]
    data = {
        'size': [X, Y, Z], 'floors': [F0, F1, F2], 'names': w.names,
        'blocks': {k: v for k, v in BLOCKS.items()},
        'rle': rle, 'lights': w.lights,
        'spawn': [41.5, F0, 30.5],
        'locations': [{'name': a, 'title': b, 'eye': list(c), 'look': list(d)} for a, b, c, d in LOCATIONS],
    }
    with open(path, 'w') as f:
        json.dump(data, f, ensure_ascii=False, separators=(',', ':'))


if __name__ == '__main__':
    w = build()
    export(w, sys.argv[1])
    counts = np.bincount(w.a.reshape(-1), minlength=len(w.names))
    print('blocks:', {w.names[i]: int(c) for i, c in enumerate(counts) if c and i})
    print('lights:', len(w.lights))
