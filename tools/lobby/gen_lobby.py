"""拠点（地下の鍛冶の都）のブロック配置を作る（設計書「7. ロビー（拠点）」）。

python3 tools/lobby/gen_lobby.py <出力 json>
  出力：大きさ・ブロックの種類・配置（ランレングス）・光・スポーン・確認用のカメラ位置（ロケーション）

座標は 1 = 1 ブロック = 1m。x 右、y 上、z 奥。手前（z = 0 側）の壁に鉱山への出動口がある。
大きな洞窟（約 74×52×56）の 1 階建て（床 y = 4）。柱の並ぶ広間のまわりに施設：
  手前の真ん中：出動口（トロッコの坑道と乗り場）。左右に溶岩の炉
  広場：たき火と番人の石像
  左の壁：工房（手前）・鍛冶屋（奥）　奥の壁：買い取り所・相場の掲示板・ランキング
  右の壁：救護所・依頼の掲示板　右の手前：倉庫　右奥の角：酒場（カウンター・酒の棚・バーテンダー・樽のテーブル）
天井の真ん中に地上への大きな穴（光が差し込む）、天井から広間へ鎖とランタンが下がる。
"""
import json, math, os, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from blocks import BLOCKS, is_full_opaque

X, Y, Z = 80, 62, 64
F0, F1, F2 = 4, 16, 28          # 各段の床の上（立つ高さ）
AX0, AX1, AZ0, AZ1 = 26, 57, 14, 45   # 吹き抜け（両端を含む）


class World:
    def __init__(self):
        self.names = ['air'] + list(BLOCKS.keys())
        self.idof = {n: i for i, n in enumerate(self.names)}
        self.a = np.zeros((X, Y, Z), np.uint8)
        self.lights = []      # (x, y, z, r, g, b, range, intensity)
        self.props = []       # [モデル名, x, y, z, 向き 0..3]（tools/props/models.py の専用モデル）
        self.train = None
        self.spots = []       # 主役に当てるスポットの光 [x, y, z, 狙う x, y, z, r, g, b, 強さ, 角度（度）, 届く距離]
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

    def prop(self, model, x, y, z, rot=0, light=None):
        """専用モデルを置く。rot：前（モデルの -Z）が向く方向。0 = -Z、1 = -X、2 = +Z、3 = +X。
        light：(dx, dy, dz, 色, 届く距離, 強さ) モデルの中の光る物の位置（置いた向きで回す）。"""
        self.props.append([model, x, y, z, rot])
        if light:
            for (dx, dy, dz, col, rng, inten) in light:
                rx, rz = rot_xz(dx, dz, rot)
                self.light(x + rx, y + dy, z + rz, col, rng, inten)

    def key(self, x, y, z, rot, col=(1.0, 0.86, 0.66), inten=1.0, dist=3.2, height=3.4, aim_y=1.2, angle=38, side=0.8):
        """主役（x, y, z、前の向き rot）に、前の斜め上から当てるスポットの光（キーライト）。"""
        fx, fz = rot_xz(0, -1, rot); sx, sz = rot_xz(1, 0, rot)
        px, pz = x + fx * dist + sx * side, z + fz * dist + sz * side
        self.spots.append([round(px, 2), round(y + height, 2), round(pz, 2), round(x, 2), round(y + aim_y, 2), round(z, 2), *col, inten, angle, 12])

    def light(self, x, y, z, col, rng, inten):
        self.lights.append([round(x, 2), round(y, 2), round(z, 2), *col, rng, inten])


def rot_xz(x, z, rot):
    """+Y まわりに rot × 90°。(x, z) → (z, −x) を rot 回。前 (0,-1) → rot 1 で (-1,0)、2 で (0,1)、3 で (1,0)。
    mesh_lobby.py・export_unity.py（Unity）も同じ回し方。"""
    for _ in range(rot % 4):
        x, z = z, -x
    return x, z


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
    # 床の上の空気を空ける（洞窟の壁にめり込む所は掘る）
    def clear(y, rects, h=10):
        for (x0, z0, x1, z1) in rects:
            for x in range(x0, x1 + 1):
                for z in range(z0, z1 + 1):
                    for yy in range(y, y + h):
                        if w.get(x, yy, z) in ('stone', 'hardstone', 'coal_ore', 'copper_ore'): w.set(x, yy, z, 'air')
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
        if pz == AZ0 - 3 and 36 <= px <= 50: continue   # 出動口の前も柱を抜く（坑道・看板・出動ランクの台が見通せる）
        under_top = False
        top = F2 + 9
        for y in range(F0, top):
            for dx in (0, 1):
                for dz in (0, 1):
                    n = 'stone_trim' if y in (F1 - 1, F2 - 1, top - 1) else ('stone_bricks_dark' if y < F0 + 2 else 'stone_bricks')
                    w.set(px + dx, y, pz + dz, n)
        # 柱のそば（吹き抜けの外側）にランタン
        ox = -1 if px < AX0 else 2 if px > AX1 else 0
        oz = -1 if pz < AZ0 else 2 if pz > AZ1 else 0
        if ox or oz:
            for L in (F0,):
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
    # 階段の外側に手すり（横から落ちると炉の池に入って出られない）
    for i in range(F1 - F0):
        z = AZ1 - 1 - i; y = F0 + i
        if w.get(AX0 + 3, y + 1, z) == 'air': w.set(AX0 + 3, y + 1, z, 'fence_z')
    for i in range(F2 - F1):
        z = 34 + i; y = F1 + i
        if w.get(AX1 - 3, y + 1, z) == 'air': w.set(AX1 - 3, y + 1, z, 'fence_z')
    # 階段の出入口の手すりを外す（吹き抜けのふちの手すりが階段の出口をふさいでいた）
    for z in range(zl - 2, zl + 1): w.set(AX0 - 1, F1, z, 'air')                 # 下→中：踊り場から中の段の左へ
    for z in range(30, 34): w.set(AX1 + 1, F1, z, 'air')                        # 中→上：中の段の右から渡り板へ
    for x in range(AX1 - 2, AX1 + 1): w.set(x, F2, 34 + (F2 - F1), 'air')        # 中→上：最後の段から上の段へ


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
                # 縁の上に手すり（池に落ちると 1 段の縁を越えられず出られないので、入れないように）
                w.set(x, F0 + 1, z, 'fence_x' if abs(z - cz) == 3 and abs(x - cx) != 3 else 'fence_z')
            elif (abs(x - cx) == 2 or abs(z - cz) == 2) and hashf(x, 0, z, 41) < 0.55:
                w.set(x, F0 - 1, z, 'blackrock')          # 縁の冷えて固まった殻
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
    for (cx, cz) in ((32, 22), (51, 22)):   # 出動口の両わき（奥の 2 つは広場にした）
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
    for z in range(0, 30):                     # 2 本のレール（ホームを広げたので 2 本目は外側へ）
        w.set(39, F0, z, 'rail_z'); w.set(45, F0, z, 'rail_z')
    w.set(39, F0, 29, 'crate'); w.set(45, F0, 29, 'crate')        # 車止め
    w.set(gx0 - 1, F0 + 3, 7, 'lantern'); w.set(gx1 + 1, F0 + 3, 7, 'lantern')
    w.set(gx0 - 2, F0, 7, 'crystal_lamp'); w.set(gx1 + 2, F0, 7, 'crystal_lamp')
    w.light(41, F0 + 4, 8, WARM, 12, 1.6)
    w.light(41, F0 + 3, 2, PURPLE, 8, 1.0)


# ---------------------------------------------------------------------------
# 中の段
# ---------------------------------------------------------------------------
def middle_level(w):
    # 見張り台（手前の真ん中から吹き抜けへ張り出す）
    for x in range(38, 46):
        for z in range(AZ0, AZ0 + 5):
            w.set(x, F1 - 1, z, 'planks_dark'); w.set(x, F1 - 2, z, 'stone_bricks')
            w.set(x, F1, z, 'air')
    for x in range(38, 46): w.set(x, F1, AZ0 + 4, 'fence_x')
    for z in range(AZ0, AZ0 + 5): w.set(37, F1, z, 'fence_z'); w.set(46, F1, z, 'fence_z')
    w.set(38, F1 + 1, AZ0 + 4, 'lantern'); w.set(45, F1 + 1, AZ0 + 4, 'lantern')
    # 見張り台は中の段の床から張り出す（下に柱を立てない。真下が出動トロッコの乗り場なので）
    for x in (38, 45): w.set(x, F1 - 3, AZ0 + 3, 'log_dark'); w.set(x, F1 - 3, AZ0 + 2, 'log_dark')   # 床下の腕木
    w.light(41.5, F1 + 2, AZ0 + 3, WARM, 9, 1.1)
    for x in range(38, 46): w.set(x, F1, AZ0 - 1, 'air')   # 中の段から見張り台へ入る口（吹き抜けのふちの手すりを外す）
    # 番人の石像（奥の回廊、門の両わき）と奥の門
    for x in range(38, 45):
        for y in range(F1, F1 + 8): w.set(x, y, 58, 'stone_bricks_dark')
    for x in range(39, 44):
        for y in range(F1, F1 + 6): w.set(x, y, 58, 'chest' if y == F1 and x in (39, 43) else 'air')
    for y in range(F1, F1 + 7): w.set(38, y, 57, 'stone_trim'); w.set(44, y, 57, 'stone_trim')
    w.set(41, F1 + 6, 57, 'crystal_lamp')


# ---------------------------------------------------------------------------
# 上の段
# ---------------------------------------------------------------------------
def top_level(w):
    # レール（奥の段の手前のふち沿い）とトロッコ
    for x in range(8, 74): w.set(x, F2, 47, 'rail_x')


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


G = (1.0, 0.75, 0.45)


def place_props(w):
    """場所ごとに「主役 ＋ まわりの小物」の場面（モデルは tools/props/models.py）。
    施設の後ろは木の仕切り壁（施設の色の帯）で囲み、床には敷物、まわりに小物を寄せて置く。"""
    def wall(model, x, y, z0, z1, rot, step=3.125):   # 仕切り 1 枚の幅（50px）。隙間も重なりも無く並ぶ
        z = z0
        while z <= z1 + 0.01:
            w.prop(model, x, y, z, rot); z += step

    def wall_x(model, z, y, x0, x1, rot, step=3.125):
        x = x0
        while x <= x1 + 0.01:
            w.prop(model, x, y, z, rot); x += step

    # ---- 奥の壁：買い取り所・相場の掲示板・ランキング ----
    w.prop('market_stall', 41, F0, 52.6, 0, light=[(-2.6, 2.3, -0.3, WARM, 9, 0.8)])
    w.key(41, F0, 52.6, 0, inten=0.75, dist=3.6, height=3.2, aim_y=1.0)
    w.prop('price_board', 32.4, F0, 55.8, 0, light=[(0, 1.4, -0.4, WARM, 6, 0.4)]); w.key(32.4, F0, 55.8, 0, inten=0.9, aim_y=2.2)
    w.prop('ranking_podium', 50.6, F0, 55.4, 0, light=[(0, 2.2, -0.6, (1.0, 0.82, 0.4), 7, 0.5)]); w.key(50.6, F0, 55.4, 0, inten=0.55, aim_y=1.4)
    wall_x('partition_purple', 57.8, F0, 26.5, 54.5, 0)
    w.prop('minecart_gold', 27.5, F0, 54.5, 1)
    w.prop('lamp_post', 29.5, F0, 51.5, 0, light=[(0.5, 2.4, 0, WARM, 9, 1.2)])
    w.prop('lamp_post', 54.5, F0, 51.5, 0, light=[(0.5, 2.4, 0, WARM, 9, 1.2)])
    w.prop('plant', 46.8, F0, 53.4); w.prop('crate_stack', 36.2, F0, 53.6); w.prop('sack_pile', 47.6, F0, 55.6)
    w.prop('sack_pile', 30.5, F0, 52.5); w.prop('barrel', 54.5, F0, 55.5); w.prop('stool', 44.5, F0, 51.2)
    # ---- 右の手前：倉庫（手前の壁を背に、広間を向く）----
    wall_x('partition_purple', 6.2, F0, 53.5, 71.5, 2)
    w.prop('warehouse_stall', 63, F0, 9.0, 2, light=[(1.3, 1.3, -0.8, WARM, 8, 0.6)]); w.key(63, F0, 9.0, 2, inten=1.1, dist=4)
    w.prop('rug_green', 63, F0, 13, 2)
    w.prop('crate_stack', 56.5, F0, 8.5, 2); w.prop('crate_stack', 71, F0, 8.5, 2); w.prop('sack_pile', 69.5, F0, 12.5)
    w.prop('barrel', 57.5, F0, 12.5); w.prop('plant', 72.5, F0, 12.5); w.prop('stool', 60.5, F0, 12)
    # ---- 左の手前：工房（左の壁を背に）。道具棚・モジュールの棚・取り付け台は WorkshopBuilder が置く ----
    wall('partition_pegboard', 7.2, F0, 16, 28.5, 3)
    w.prop('workshop_bench', 9.4, F0, 21, 3, light=[(1.3, 1.3, -0.5, (0.6, 0.8, 1.0), 6, 0.6)]); w.key(10.5, F0, 22.5, 3, inten=1.2, dist=4.5)
    w.prop('rug_blue', 14.5, F0, 21.5, 3)
    w.prop('backpack_stand', 14.2, F0, 26.6, 3, light=[(0.6, 1.7, 0, (0.4, 0.7, 1.0), 4, 0.6)])
    w.prop('tool_rack', 8.6, F0, 26.6, 3); w.prop('bookshelf', 8.6, F0, 16.6, 3, light=[(0.1, 2.8, 0, WARM, 4, 0.4)])
    w.prop('npc_engineer', 12.6, F0, 19.2, 3); w.prop('stool', 12.2, F0, 23.4)
    w.prop('crate_stack', 9.2, F0, 29.4, 3); w.prop('sack_pile', 18.8, F0, 28.6); w.prop('barrel', 17.6, F0, 15.6)
    w.prop('plant', 19.8, F0, 15.4)
    w.prop('lamp_post', 20.2, F0, 24.5, 3, light=[(0, 2.4, -0.5, WARM, 9, 1.2)])
    # ---- 左の奥：鍛冶屋（と、わら人形の試し斬り）----
    wall('partition_orange', 7.6, F0, 39.5, 49, 3)
    w.prop('smith_stall', 12.8, F0, 44, 3, light=[(-2.6, 2.3, -0.3, WARM, 7, 0.6)]); w.key(12.8, F0, 44, 3, inten=1.3, dist=4.5)
    w.prop('tool_rack', 18.6, F0, 49.6, 3); w.prop('sack_pile', 19.2, F0, 38.2); w.prop('barrel', 20.5, F0, 40.4)
    w.prop('crate_stack', 19.4, F0, 51.2, 3); w.prop('stool', 17.4, F0, 46.2)
    w.prop('lamp_post', 21, F0, 43, 3, light=[(0, 2.4, -0.5, WARM, 9, 1.2)])
    w.prop('training_dummy', 11.5, F0, 54.5, 0)
    # ---- 右の壁：救護所 ----
    wall('partition_curtain', 73.9, F0, 15.5, 28, 1)
    w.prop('bed', 71.6, F0, 16.6, 1); w.prop('bed', 71.6, F0, 20.6, 1)
    w.prop('medicine_cabinet', 72.9, F0, 25.6, 1, light=[(0, 1.4, 0, (1.0, 0.5, 0.6), 4, 0.6)])
    w.prop('rug_red', 67.5, F0, 21.5, 1); w.key(70.5, F0, 21.5, 1, inten=1.2, dist=4.5)
    w.prop('first_aid_table', 66.6, F0, 17.6, 1, light=[(0.3, 1.2, 0, WARM, 5, 0.7)])
    w.prop('npc_nurse', 68.6, F0, 23.4, 1); w.prop('potion_crate', 66.2, F0, 26.4, 1); w.prop('stool', 65.6, F0, 20.6)
    w.prop('plant', 70.2, F0, 28.6); w.prop('sack_pile', 73, F0, 28.9)
    w.prop('lamp_post', 62.6, F0, 27.6, 1, light=[(0, 2.4, 0.5, WARM, 9, 1.2)])
    # ---- 右の壁：依頼の掲示板 ----
    wall('partition_green', 73.9, F0, 32, 41, 1)
    w.prop('quest_board', 70.6, F0, 36, 1, light=[(-0.3, 2.8, 1.6, WARM, 7, 0.6), (-0.3, 2.8, -1.6, WARM, 7, 0.6)]); w.key(70.6, F0, 36, 1, inten=1.2, aim_y=1.8, dist=4)
    w.prop('rug_green', 66, F0, 36, 1)
    w.prop('crate_stack', 72.2, F0, 31.4, 1); w.prop('bookshelf', 72.9, F0, 40.2, 1)
    w.prop('stool', 64.6, F0, 34.2); w.prop('stool', 64.4, F0, 37.8)
    # ---- 右奥の角：酒場 ----
    bar(w, wall)
    # ---- 広場：たき火と番人の石像 ----
    w.prop('campfire_set', 41.5, F0, 39.5, 0, light=[(0, 0.7, 0, (1.0, 0.55, 0.2), 12, 2.4)])
    for (sx, sz) in ((38.5, 37), (44.5, 37), (38.5, 42), (44.5, 42)): w.prop('stool', sx, F0, sz)
    w.prop('guardian_statue', 33, F0, 44, 0, light=[(0, 6.1, -1.1, PURPLE, 5, 0.4)]); w.key(33, F0, 44, 0, inten=1.3, aim_y=4, dist=4, height=6, side=0)
    w.prop('guardian_statue', 50, F0, 44, 0, light=[(0, 6.1, -1.1, PURPLE, 5, 0.4)]); w.key(50, F0, 44, 0, inten=1.3, aim_y=4, dist=4, height=6, side=0)
    # ---- 手前：出動口 ----
    w.prop('gate_sign', 41, F0 + 7.6, 7.15, 2, light=[(-2.9, -0.1, 0.2, WARM, 6, 0.8), (2.9, -0.1, 0.2, WARM, 6, 0.8)])
    departure(w)
    w.prop('lamp_post', 34.5, F0, 9.5, 2, light=[(-0.5, 2.4, 0, WARM, 9, 1.2)])
    w.prop('crate_stack', 33.0, F0, 13.5); w.prop('barrel', 48.5, F0, 13.5); w.prop('sack_pile', 34.5, F0, 17.5)
    w.prop('minecart_gold', 45.5, F0, 25.5, 0)


def hang_lantern(w, x, z, low):
    """天井から鎖でランタンを吊る（low = ランタンの高さ）。天井が無ければ何もしない。"""
    top = low + 1
    while top < Y - 1 and w.get(x, top, z) == 'air': top += 1
    if top >= Y - 1: return
    for y in range(low + 1, top): w.set(x, y, z, 'chain')
    w.set(x, low, z, 'lantern'); w.light(x + 0.5, low + 0.4, z + 0.5, WARM, 9, 1.1)


def bar(w, wall):
    """酒場（右奥の角、x 58〜74・z 45〜58）：奥の壁に酒の棚、その前にカウンターとバーテンダー、
    カウンターの前に高い椅子、手前に樽のテーブルと食卓、入口に吊り看板。左は仕切りで広間と分ける。"""
    for x in range(58, 75):                              # 床は板張り（広間の石の床と分ける）
        for z in range(45, 59):
            if w.get(x, F0 - 1, z) != 'air' and w.get(x, F0, z) == 'air': w.set(x, F0 - 1, z, 'planks_dark')
    w.prop('bar_shelf', 66, F0, 57.0, 0, light=[(0, 2.2, -0.8, WARM, 6, 0.6)])
    w.prop('npc_bartender', 66, F0, 55.0, 0)
    w.prop('bar_counter', 66, F0, 53.2, 0, light=[(-1.5, 1.6, -0.6, WARM, 5, 0.6), (1.5, 1.6, -0.6, WARM, 5, 0.6)])
    w.key(66, F0, 53.2, 0, inten=1.1, dist=4.2, height=3.0, aim_y=1.4)
    for sx in (63.5, 65.2, 66.8, 68.5): w.prop('stool', sx, F0, 51.6)
    w.prop('bar_table', 61.2, F0, 48.2); w.prop('stool', 60.0, F0, 47.0); w.prop('stool', 62.4, F0, 49.4)
    w.prop('bar_table', 71.0, F0, 48.2); w.prop('stool', 69.8, F0, 49.4); w.prop('stool', 72.2, F0, 47.0)
    w.prop('rug_red', 66, F0, 47.5, 0)
    w.prop('tavern_table', 66, F0, 46.5, 0, light=[(0.2, 1.1, 0.75, WARM, 5, 0.6)])
    w.prop('barrel', 73.2, F0, 51.5); w.prop('barrel', 73.2, F0, 53.5); w.prop('barrel', 72.4, F0, 52.5)
    w.prop('crate_stack', 59.6, F0, 56.4, 0); w.prop('plant', 58.9, F0, 50.5)
    wall('partition_red', 57.6, F0, 52.0, 56.0, 1)      # 広間との仕切り（入口は手前の z 45〜50）
    # 入口の吊り看板（ジョッキの絵）と、カウンターの上の吊りランタン
    top = F0 + 5
    while top < Y - 1 and w.get(58, top, 48) == 'air': top += 1
    if top < Y - 1:
        for y in range(F0 + 5, top): w.set(58, y, 48, 'chain')
        w.prop('bar_sign', 58.5, F0 + 5, 48.5, 1, light=[(0.5, -1.0, 0, WARM, 4, 0.5)])
    hang_lantern(w, 63, 53, F0 + 4); hang_lantern(w, 69, 53, F0 + 4); hang_lantern(w, 66, 48, F0 + 4)


# 出動トロッコ（データの座標。トロッコは 1 本目のレール x = 39 の上、前 = -Z の坑道へ）
TRAIN_X, TRAIN_Z = 39.5, 14.5
TRAIN_PATH = [(TRAIN_X, F0, TRAIN_Z), (TRAIN_X, F0, 1.0), (TRAIN_X, F0, -28.0)]


def departure(w):
    """みんなで乗る出動トロッコの乗り場：トロッコ・ホーム（2 本のレールの間）・遮断の棒・信号・ランクの台・坑道の続き。"""
    w.prop('mine_train', TRAIN_X, F0, TRAIN_Z, 0, light=[(0, 1.7, -3.2, (1.0, 0.85, 0.6), 7, 0.8), (0, 1.0, 6.0, (1.0, 0.3, 0.3), 3, 0.4)])
    w.prop('boarding_platform', 42.0, F0, 16.0, 2, light=[(0, 3.0, -3.5, WARM, 7, 0.9), (0, 3.0, 1.0, WARM, 7, 0.9), (0, 3.0, 4.0, WARM, 7, 0.9)])   # 3 両に合わせて長く広く
    w.key(41.0, F0, 16.0, 2, inten=1.0, dist=5.5, height=3.6, aim_y=1.0, side=0)
    w.prop('gate_post', 40.7, F0, 22.4, 0); w.prop('gate_arm_up', 40.7, F0 + 1.15, 22.4, 0)   # 3 両の後ろ
    w.prop('signal_post', 37.8, F0, 8.4, 2)
    w.prop('signal_lamp_red', 37.8, F0 + 47 / 16, 8.4 + 4.5 / 16, 2, light=[(0, 0.15, 0.2, (1.0, 0.25, 0.2), 4, 0.6)])
    w.prop('rank_selector', 41.5, F0 + 10 / 16, 12.2, 2, light=[(0, 0.9, 0, PURPLE, 4, 0.5)])
    for k in range(15):                                         # 坑道の続き（拠点の外、-Z へ）
        w.prop('ride_tunnel', 41.0, F0, -1.0 - k * 2.0, 0)
    w.train = {'pos': [TRAIN_X, F0, TRAIN_Z], 'path': [list(p) for p in TRAIN_PATH],
               # 席（トロッコのローカル、ブロック単位）：3 両に 2 席ずつ（最大 6 人）、座面の高さ
               'seats': [[-0.34, 0.85, -1.62], [0.34, 0.85, -1.62], [-0.34, 0.85, 0.9], [0.34, 0.85, 0.9], [-0.34, 0.85, 4.03], [0.34, 0.85, 4.03]],
               'lever': [0.56, 1.5, -2.5], 'crystal': [-0.78, 2.2, -2.8],
               'gate': [40.7, F0 + 1.15, 22.4], 'signal': [37.8, F0, 8.4],
               'lamps': [[37.8, F0 + 47 / 16, 8.4 + 4.5 / 16], [37.8, F0 + 39 / 16, 8.4 + 4.5 / 16], [37.8, F0 + 31 / 16, 8.4 + 4.5 / 16]],
               'selector': [41.5, F0 + 10 / 16, 12.2], 'board': [42.0, F0 + 2.9, 16.0]}


def build():
    w = World()
    carve_cave(w)
    floors(w)
    pillars(w)
    bottom_level(w)
    chains(w)
    place_props(w)
    # 上からの光（穴の中）
    w.light(SKY_X + 0.5, 50, SKY_Z + 0.5, SKY, 40, 2.0)
    fill_lights(w)
    return w


def fill_lights(w):
    """暗い所に柔らかい光を足す：各段の歩ける床を 7 マスおきに調べ、近く（6 マス）に光が無ければ天井の近くにランタンと光。"""
    for fy in (F0,):
        for x in range(6, X - 6, 7):
            for z in range(6, Z - 6, 7):
                if w.get(x, fy, z) != 'air' or w.get(x, fy + 1, z) != 'air' or w.get(x, fy - 1, z) == 'air': continue
                if in_atrium(x, z) and fy > F0: continue
                if any((l[0] - x) ** 2 + (l[2] - z) ** 2 < 36 and abs(l[1] - fy - 2) < 5 for l in w.lights): continue
                top = fy + 2
                while top < fy + 13 and w.get(x, top + 1, z) == 'air': top += 1
                if top - fy < 4 or top >= fy + 13:
                    # 天井が無い：壁ぎわならそこの床にランタンを置く（通り道はふさがない）
                    for dx, dz in ((1, 0), (-1, 0), (0, 1), (0, -1), (2, 0), (-2, 0), (0, 2), (0, -2)):
                        wx, wz = x + dx, z + dz
                        if w.get(wx, fy, wz) != 'air' or w.get(wx, fy - 1, wz) == 'air': continue
                        if not any(w.get(wx + ex, fy, wz + ez) != 'air' and is_full_opaque(BLOCKS[w.get(wx + ex, fy, wz + ez)])
                                   for ex, ez in ((1, 0), (-1, 0), (0, 1), (0, -1))): continue   # 壁（不透明の箱）のそばだけ。レール・手すりは壁ではない
                        w.set(wx, fy, wz, 'lantern'); w.light(wx + 0.5, fy + 0.9, wz + 0.5, WARM, 8, 0.9)
                        break
                    else:
                        # 壁も天井も無い広い所：街灯を立てる（まわり 1 マスが空いている所だけ）
                        if all(w.get(x + ex, fy, z + ez) == 'air' and w.get(x + ex, fy - 1, z + ez) != 'air' for ex in (-1, 0, 1) for ez in (-1, 0, 1)):
                            w.prop('lamp_post', x + 0.5, fy, z + 0.5, 0, light=[(0.5, 2.4, 0, WARM, 9, 1.0)])
                    continue
                for y in range(fy + 4, top + 1): w.set(x, y, z, 'chain')        # 天井から鎖で
                w.set(x, fy + 3, z, 'lantern')                                 # 頭より上に吊ったランタン
                w.light(x + 0.5, fy + 2.7, z + 0.5, WARM, 9, 0.9)


LOCATIONS = [
    # name, 日本語, 目の位置, 見る点
    ('00_overview', '全景（出動口の上から広間を見渡す）', (41.5, 17, 9.5), (41.5, 6, 40)),
    ('01_market', '奥：買い取り所', (42.2, F0 + 1.9, 46.2), (41, F0 + 1.4, 53)),
    ('02_board', '奥：相場の掲示板', (32.6, F0 + 1.9, 50.4), (32.4, F0 + 2.2, 56)),
    ('02b_ranking', '奥：稼ぎのランキング', (50.4, F0 + 2.0, 49.8), (50.6, F0 + 1.8, 56)),
    ('03_warehouse', '右の手前：倉庫', (63, F0 + 1.9, 16.5), (63, F0 + 1.3, 9)),
    ('04_workshop', '左の手前：工房', (18.4, F0 + 1.9, 24.4), (10, F0 + 1.0, 21.6)),
    ('05_infirmary', '右：救護所', (62.4, F0 + 1.9, 23.2), (71, F0 + 0.9, 21)),
    ('06_quest', '右：依頼の掲示板', (63.6, F0 + 2.0, 36.4), (71, F0 + 1.9, 36)),
    ('07_plaza', '広場：たき火と番人の石像', (41.5, F0 + 3.0, 30.5), (41.5, F0 + 2.5, 44)),
    ('08_bar', '右奥の角：酒場', (59.5, F0 + 2.0, 45.0), (66, F0 + 1.4, 53)),
    ('08b_bar_counter', '酒場：カウンターの前から', (64.0, F0 + 1.7, 49.6), (66, F0 + 1.6, 55.5)),
    ('09_smith', '左の奥：鍛冶屋', (19.2, F0 + 1.9, 45.6), (12, F0 + 1.5, 44)),
    ('10_gate', '手前：出動口', (36.2, F0 + 2.3, 22.0), (41.0, F0 + 3.0, 5)),
    ('12_departure', '出動トロッコの乗り場', (33.0, F0 + 4.2, 26.5), (41.5, F0 + 0.8, 14.5)),
    ('13_ride', '出動トロッコの席から（坑道へ）', (39.3, F0 + 1.95, 12.55), (39.5, F0 + 1.2, 0)),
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
        'size': [X, Y, Z], 'floors': [F0], 'names': w.names,
        'blocks': {k: v for k, v in BLOCKS.items()},
        'rle': rle, 'lights': w.lights, 'props': w.props, 'spots': w.spots, 'train': w.train,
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
