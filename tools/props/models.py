"""拠点の専用モデル（1/16 ブロック単位。前 = -Z、足元の中心が原点）。

作りのルール（オーナーと決めたこと）：
  1. 1 マスの箱にしない。張り出す天板・内側に引っ込む脚・飛び出す引き出し・縁の段差で輪郭を崩す
  2. 家具には必ず物を載せる（大・中・小の 3 段階。小は 2〜4px）
  3. 部品ごとに専用の絵（木目は長い向き、上の縁は明るく、継ぎ目と内側は暗く）
  4. 色は土台 1〜2 色 ＋ 施設の差し色 1 色（工房 青・救護所 赤・買い取り 金・依頼 緑・鍛冶 橙・倉庫 紫）
  5. 意味の分かる物を大げさに（十字の救急箱・金貨・ツルハシ・バックパック・「！」）
  6. 主役の物にランプ（光る部品）を付け、場所ごとに主役 ＋ 小物の場面にする
"""
import math
from kit import Part, Group, flame, glass, wood, log_wood, metal, stone, stripes, cloth, solid, glow, nuggets, leaves, paper, art, compose, hx
from pixel_art import ICONS

# ---- 共通の描き方 ----
OAK = wood('#8a5a34'); OAK_V = wood('#8a5a34', along='v')
DARK = wood('#5a3a24'); DARK_V = wood('#5a3a24', along='v')
REDW = wood('#93412e'); REDW_V = wood('#93412e', along='v')
IRON = metal('#7a808a'); IRON_D = metal('#4a4e56'); GOLD = metal('#d9a42a'); COPPER = metal('#c06a34')
STONE = stone('#7c7f88'); STONE_B = stone('#6e717a', bricks=True); STONE_D = stone('#4a4c55')
LEATHER = solid('#7a4a28', 0.1); LEATHER_D = solid('#5a3418', 0.1)
WHITE = cloth('#ece6da'); RED = cloth('#c8343a'); BLUE = cloth('#2f6fc4'); GREEN = cloth('#3f9a48'); PURPLE = cloth('#7a3ab8')
GLASS = lambda c: glass(c)   # ガラスの瓶（光らせない。液面の線とハイライトで見せる）


def P(name, a, b, paint, rot=None, outline=True, ao=None):
    return Part(name, a, b, paint, rot, outline, ao)


def icon_face(name, bg=None, scale=1, emissive=False, frame=None):
    rows, pal = ICONS[name]
    return art(rows, pal, bg=bg, scale=scale, emissive=emissive, frame=frame)


# ---------------------------------------------------------------------------
# 家具の部品
# ---------------------------------------------------------------------------
def table(p, w, d, h, top=OAK, leg=DARK_V, x=0, z=0, th=3, over=2, shelf=False):
    """天板が張り出し、脚は内側に引っ込み、天板の下に幕板。"""
    hw, hd = w / 2, d / 2
    parts = [P(p + 'top', (x - hw, h - th, z - hd), (x + hw, h, z + hd), top)]
    lx, lz = hw - over - 3, hd - over - 3
    for i, (sx, sz) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1))):
        parts.append(P(p + 'leg%d' % i, (x + sx * lx - 1.5 + (0 if sx < 0 else 0), 0, z + sz * lz - 1.5), (x + sx * lx + 1.5, h - th, z + sz * lz + 1.5), leg))
    parts.append(P(p + 'apron_f', (x - lx, h - th - 3, z - lz - 1), (x + lx, h - th, z - lz + 1), leg))
    parts.append(P(p + 'apron_b', (x - lx, h - th - 3, z + lz - 1), (x + lx, h - th, z + lz + 1), leg))
    if shelf:
        parts.append(P(p + 'shelf', (x - lx, 4, z - lz), (x + lx, 6, z + lz), top))
    return parts


def crate(p, x, z, s=12, y=0, paint=OAK):
    c = s / 2
    return [P(p, (x - c, y, z - c), (x + c, y + s, z + c),
              compose(paint, frame_paint('#5a3a24')))]


def frame_paint(col):
    """木箱の外枠（縁 2px）と斜めの板。"""
    c = hx(col)
    def f(w, h, rng, face):
        import numpy as np
        img = np.zeros((h, w, 4))
        for y in range(h):
            for x in range(w):
                if x < 2 or y < 2 or x >= w - 2 or y >= h - 2 or (face not in ('up', 'down') and abs(x - y * w / max(1, h)) < 1.2):
                    img[y, x, :3] = c * (1.15 if (x < 1 or y < 1) else 1.0); img[y, x, 3] = 255
        return img, None
    return f


def barrel(p, x, z, y=0, r=6, h=16, lid=OAK):
    return [P(p, (x - r, y, z - r), (x + r, y + h, z + r), {'side': barrel_side(), 'up': lid, 'down': lid}),
            P(p + '_hoop1', (x - r - 0.5, y + 2, z - r - 0.5), (x + r + 0.5, y + 4, z + r + 0.5), IRON_D),
            P(p + '_hoop2', (x - r - 0.5, y + h - 4, z - r - 0.5), (x + r + 0.5, y + h - 2, z + r + 0.5), IRON_D)]


def barrel_side():
    return wood('#7a4c2a', along='v', board=3, nails=False)


def sack(p, x, z, y=0, s=8):
    """袋：ふくらんだ下・すぼまった上・首・ひも（4 部品で袋の形）。"""
    h = s // 2; lo = int(s * 0.6); hi = int(s * 0.9)
    return [P(p, (x - h, y, z - h), (x + h, y + lo, z + h), cloth('#b09a6a'), ao={'bottom': 1}),
            P(p + '_up', (x - h + 1, y + lo, z - h + 1), (x + h - 1, y + hi, z + h - 1), cloth('#a48e60')),
            P(p + '_neck', (x - 1, y + hi, z - 1), (x + 1, y + s + 2, z + 1), cloth('#a48e60')),
            P(p + '_tie', (x - 2, y + hi, z - 2), (x + 2, y + hi + 1, z + 2), solid('#6a4a2a'))]


def bottle(p, x, z, y, col, h=6):
    return [P(p, (x - 1.5, y, z - 1.5), (x + 1.5, y + h - 2, z + 1.5), GLASS(col), outline=False),
            P(p + '_neck', (x - 0.5, y + h - 2, z - 0.5), (x + 0.5, y + h, z + 0.5), solid('#cfe7ef', 0.04), outline=False),
            P(p + '_cork', (x - 1, y + h, z - 1), (x + 1, y + h + 1, z + 1), solid('#a07a4a'))]


def lantern(p, x, y, z, s=6, col='#ffb04a'):
    h = s / 2
    return [P(p + '_cap', (x - h, y + s, z - h), (x + h, y + s + 1, z + h), IRON_D),
            P(p + '_glass', (x - h + 0.5, y + 1, z - h + 0.5), (x + h - 0.5, y + s, z + h - 0.5), glow(col, '#fff2c0'), outline=False),
            P(p + '_base', (x - h, y, z - h), (x + h, y + 1, z + h), IRON_D),
            P(p + '_handle', (x - 0.5, y + s + 1, z - 0.5), (x + 0.5, y + s + 3, z + 0.5), IRON_D)]


def candle(p, x, y, z):
    return [P(p, (x - 1, y, z - 1), (x + 1, y + 4, z + 1), solid('#f0e6c8', 0.05)),
            P(p + '_f', (x - 0.5, y + 4, z - 0.5), (x + 0.5, y + 6, z + 0.5), glow('#ffb04a', '#fff6c0'), outline=False)]


def book(p, x, y, z, col, w=2, h=7, d=5):
    return [P(p, (x, y, z - d / 2), (x + w, y + h, z + d / 2), {'*': cloth(col), 'up': paper(False), 'north': cloth(col, 'trim')})]


def papers(p, x, y, z, n=3, rot=0):
    return [P(p + str(i), (x + i * 2 - 3, y, z - 3 + i), (x + i * 2 + 3, y + 0.5, z + 3 + i), paper(), rot=('y', [0, 22.5, -22.5][i % 3], (x, y, z)), outline=False)
            for i in range(n)]


def mug(p, x, y, z, foam=True):
    """ジョッキ：胴・取っ手・金属の輪・泡。"""
    out = [P(p, (x - 2, y, z - 2), (x + 2, y + 5, z + 2), wood('#9a6a3c', along='v', board=2, nails=False), ao={'bottom': 1}),
           P(p + '_band', (x - 2, y + 1, z - 2), (x + 2, y + 2, z + 2), IRON_D),
           P(p + '_h', (x + 2, y + 1, z - 1), (x + 3, y + 4, z + 1), DARK)]
    if foam: out.append(P(p + '_foam', (x - 2, y + 5, z - 2), (x + 2, y + 6, z + 2), solid('#f4efe2')))
    return out


def pot(p, x, y, z, s=8):
    """鍋：胴・ふち・取っ手 2 つ・ふた・つまみ。"""
    h = s // 2
    return [P(p, (x - h, y, z - h), (x + h, y + s - 2, z + h), IRON_D, ao={'bottom': 1}),
            P(p + '_rim', (x - h - 1, y + s - 3, z - h - 1), (x + h + 1, y + s - 2, z + h + 1), IRON),
            P(p + '_hL', (x - h - 2, y + s - 4, z - 1), (x - h - 1, y + s - 3, z + 1), IRON),
            P(p + '_hR', (x + h + 1, y + s - 4, z - 1), (x + h + 2, y + s - 3, z + 1), IRON),
            P(p + '_lid', (x - h + 1, y + s - 2, z - h + 1), (x + h - 1, y + s - 1, z + h - 1), IRON),
            P(p + '_knob', (x - 1, y + s - 1, z - 1), (x + 1, y + s, z + 1), metal('#d9a42a', rivets=False))]


def loaf(p, x, y, z):
    return [P(p, (x - 3, y, z - 2), (x + 3, y + 3, z + 2), solid('#c88a40')),
            P(p + '_top', (x - 2, y + 3, z - 1), (x + 2, y + 4, z + 1), solid('#e0a85a')),
            P(p + '_cut', (x - 1, y + 3, z - 2), (x, y + 4, z + 2), solid('#f0d8a0'))]


def scroll(p, x, y, z, w=8):
    """巻物：紙・芯の両端の金具・ひも。"""
    hw = w // 2
    return [P(p, (x - hw, y, z - 1), (x + hw, y + 2, z + 1), paper(False)),
            P(p + '_eL', (x - hw - 1, y, z - 1), (x - hw, y + 2, z + 1), metal('#d9a42a', rivets=False)),
            P(p + '_eR', (x + hw, y, z - 1), (x + hw + 1, y + 2, z + 1), metal('#d9a42a', rivets=False)),
            P(p + '_tie', (x - 1, y + 2, z - 1), (x + 1, y + 3, z + 1), solid('#b83a3a'))]


def plant(p, x, z, y=0, s=8):
    return [P(p + '_pot', (x - s / 2, y, z - s / 2), (x + s / 2, y + s * 0.8, z + s / 2), solid('#ad5833', 0.1)),
            P(p + '_rim', (x - s / 2 - 0.5, y + s * 0.8 - 1, z - s / 2 - 0.5), (x + s / 2 + 0.5, y + s * 0.8, z + s / 2 + 0.5), solid('#c46a3e', 0.08)),
            P(p + '_leaf', (x - s * 0.7, y + s * 0.8, z - s * 0.7), (x + s * 0.7, y + s * 2.0, z + s * 0.7), leaves(), outline=False)]


def sign_board(p, x, y, z, icon, w=14, h=14, frame='#3a2414', two_sided=True, emissive=False):
    """木の看板（前と後ろに大きなアイコン）。"""
    face = icon_face(icon, bg=wood('#c28d55', board=3, nails=False), scale=max(1, int(min(w, h) * 0.75 // 16)), emissive=emissive, frame=frame)
    paint = {'*': DARK, 'north': face}
    if two_sided: paint['south'] = face
    return [P(p, (x - w / 2, y, z - 1), (x + w / 2, y + h, z + 1), paint)]


def marker(p, y, icon):
    """浮かぶマーク：光るアイコンの板を 2 枚、斜めに交差（どの向きからも見える）。"""
    face = icon_face(icon, emissive=True)
    out = []
    for i, ang in enumerate((45, -45)):
        out.append(P(p + str(i), (-8, y, -0.5), (8, y + 16, 0.5), {'*': art(['.'], ['#000000']), 'north': face, 'south': face},
                     rot=('y', ang, (0, y + 8, 0)), outline=False))
    return out


def awning(p, x0, x1, y, z, depth, color, slope=-22.5):
    """縞の日よけ（前へ下がる）と、前のふちの波形（スカラップ）。"""
    parts = [P(p, (x0, y - 2, z - depth), (x1, y, z), stripes(color), rot=('x', slope, (0, y, z)))]
    dz = depth * math.cos(math.radians(abs(slope))); dy = depth * math.sin(math.radians(abs(slope)))
    k = 0
    for xx in range(int(x0), int(x1), 8):                                # 波形のふち：真ん中が深い 3 段
        for (a, b, dd) in ((0, 2, 2), (2, 6, 5), (6, 8, 2)):
            parts.append(P(p + '_sc%d' % k, (xx + a, y - dy - dd - 1, z - dz - 1), (xx + b, y - dy - 1, z - dz), stripes(color, width=4)))
            k += 1
    return parts


# ---------------------------------------------------------------------------
# 店員（ブロック調の人：頭 10px、前の面に顔）
# ---------------------------------------------------------------------------
def face_paint(kind):
    """顔（前の面。頭 10px）：目は 2×2（白目・黒目・白い光の点）、太い眉、鼻の陰、口、ほお。ひげ・ゴーグルは種類ごと。"""
    import numpy as np
    skin = hx('#e3a978'); hair = HAIR[kind]
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255; img[..., :3] = skin
        img[h - 1, :, :3] = hx('#c98e62')                                   # あごの下の陰
        ey = 4
        for ex in (2, 6):
            img[ey:ey + 2, ex:ex + 2, :3] = hx('#1e2236')                    # 黒目 2×2
            img[ey, ex, :3] = hx('#ffffff')                                  # 光の点
        img[ey:ey + 2, 1, :3] = hx('#f4f4f4'); img[ey:ey + 2, 8, :3] = hx('#f4f4f4')   # 白目（外側）
        img[ey - 1, 1:4, :3] = hx(hair); img[ey - 1, 6:9, :3] = hx(hair)         # 眉
        img[6, 4:6, :3] = hx('#c98e62')                                     # 鼻の陰
        img[8, 3:7, :3] = hx('#8a3a32'); img[8, 4:6, :3] = hx('#b85a4a')    # 口
        img[6, 1, :3] = hx('#f0907a'); img[6, 8, :3] = hx('#f0907a')        # ほお
        if kind in ('smith', 'guide', 'elder'):                              # ひげ（3 段の色）
            bc = [hx(c) for c in (('#a84a14', '#d06a24', '#f0923c') if kind == 'smith' else ('#8a8a8a', '#b8b8b8', '#e0e0e0'))]
            for y in range(6, h):
                for x in range(w):
                    if y == 6 and 3 <= x <= 6: continue
                    if y == 7 and 4 <= x <= 5: continue
                    img[y, x, :3] = bc[min(2, (y - 6) // 2) if x % 3 else 0]
            img[7, 3:7, :3] = bc[2]                                          # 口ひげ
        if kind in ('dwarf', 'sage', 'ginger', 'brute'):                     # 大きなひげ（口のまわりから下まで）
            bc = [hx(c) for c in {'dwarf': ('#bcb6aa', '#dcd6ca', '#f4f0e8'), 'sage': ('#c8c2b6', '#e4e0d8', '#fbf8f2'),
                                  'ginger': ('#a84a14', '#d06a24', '#f0923c'), 'brute': ('#2a221c', '#4a3a2c', '#6a5440')}[kind]]
            for y in range(6, h):
                for x in range(w):
                    if y == 7 and 4 <= x <= 5: img[y, x, :3] = hx('#6a2a24'); continue
                    img[y, x, :3] = bc[(x + y) % 3 if y > 7 else 2]
            img[6, 2:8, :3] = bc[2]
        if kind == 'noble':                                                  # 大きな口ひげ（左右に跳ねる）と片めがね
            for x in range(0, w): img[7, x, :3] = hx('#6a3a1e')
            img[6, 0, :3] = hx('#6a3a1e'); img[6, w - 1, :3] = hx('#6a3a1e')
            img[ey - 1:ey + 3, 5:9, :3] = hx('#d9a42a'); img[ey:ey + 2, 6:8, :3] = hx('#9ae8e0')
        if kind == 'sage':                                                   # 丸めがね（金のふち）
            img[ey - 1:ey + 3, 1:4, :3] = hx('#d9a42a'); img[ey - 1:ey + 3, 6:9, :3] = hx('#d9a42a')
            img[ey:ey + 2, 2, :3] = hx('#bff0ff'); img[ey:ey + 2, 7, :3] = hx('#bff0ff'); img[ey:ey + 2, 4:6, :3] = hx('#d9a42a')
        if kind == 'wizard':                                                 # 顔は帽子の影、目だけ光る
            img[:, :, :3] = hx('#2a2236'); img[ey:ey + 2, 2:4, :3] = hx('#7fffe0'); img[ey:ey + 2, 6:8, :3] = hx('#7fffe0')
            for y in range(6, h):
                for x in range(w): img[y, x, :3] = hx('#c8c4d0') if (x + y) % 2 else hx('#a8a4b4')   # 白いひげ
        if kind == 'cook':                                                   # 赤いほお
            img[6, 1:3, :3] = hx('#f07a7a'); img[6, 7:9, :3] = hx('#f07a7a')
        if kind == 'engineer':                                               # ゴーグル
            img[ey - 1:ey + 3, 1:9, :3] = hx('#3a3f48')
            img[ey:ey + 2, 2:4, :3] = hx('#7fd8ff'); img[ey:ey + 2, 6:8, :3] = hx('#7fd8ff')
            img[ey, 2, :3] = 255; img[ey, 6, :3] = 255
        return img, None
    return f


HAIR = {'smith': '#3a2414', 'trader': '#5c3b22', 'engineer': '#2a2a2a', 'nurse': '#7a4a26', 'clerk': '#4a2a18', 'guide': '#9a9a9a', 'bartender': '#1e1a18',
        'miner': '#2a1e14', 'woman': '#8a4a1e', 'elder': '#d8d8d8', 'merchant': '#3a2a1a', 'kid': '#c8862a',
        'wizard': '#3a2a5a', 'adventurer': '#6a3a1e', 'cook': '#7a3a1e', 'dwarf': '#e8e4dc', 'sage': '#ece8e0', 'noble': '#5a3418', 'brute': '#2a2420', 'ginger': '#d06a24'}


def npc(kind, x=0, z=0, y=0, pose='stand'):
    """店員（約 2.1 ブロック）：頭 10px。髪は前髪・横髪・後ろ髪を別の部品にして段差をつけ、手に職業の持ち物。"""
    shirt = {'smith': '#5a4a3a', 'trader': '#c8962a', 'engineer': '#2f5a8a', 'nurse': '#ece6da', 'clerk': '#3f7a48', 'guide': '#6a3a8a', 'bartender': '#ece6da'}[kind]
    hair = HAIR[kind]; H = solid(hair); skin = solid('#e3a978')
    torso = {'*': cloth(shirt)}
    if kind == 'smith': torso['north'] = compose(cloth(shirt), apron_paint('#3a2a1e'))
    if kind == 'nurse': torso['north'] = compose(cloth(shirt), apron_paint('#c8343a', cross=True))
    if kind == 'bartender': torso['north'] = compose(cloth(shirt), apron_paint('#2a1e1a'))
    if kind in ('trader', 'engineer', 'clerk', 'guide'): torso['north'] = compose(cloth(shirt), belt_paint())
    parts = [
        P('legL', (x - 4, y, z - 2), (x, y + 10, z + 2), cloth('#3a3a48')),
        P('legR', (x, y, z - 2), (x + 4, y + 10, z + 2), cloth('#3a3a48')),
        P('bootL', (x - 4, y, z - 3), (x, y + 3, z + 2), LEATHER_D), P('bootR', (x, y, z - 3), (x + 4, y + 3, z + 2), LEATHER_D),
        P('body', (x - 5, y + 10, z - 3), (x + 5, y + 22, z + 3), torso),
        P('collar', (x - 3, y + 21, z - 3), (x + 3, y + 22, z - 2), cloth(shirt)),
        P('armL', (x - 8, y + 12, z - 2), (x - 5, y + 22, z + 2), {'*': cloth(shirt), 'down': skin}),
        P('armR', (x + 5, y + 12, z - 2), (x + 8, y + 22, z + 2), {'*': cloth(shirt), 'down': skin}),
        P('cuffL', (x - 8, y + 12, z - 2), (x - 5, y + 13, z + 2), cloth(shirt)),
        P('handL', (x - 8, y + 9, z - 2), (x - 5, y + 12, z + 2), skin),
        P('handR', (x + 5, y + 9, z - 2), (x + 8, y + 12, z + 2), skin),
        P('head', (x - 5, y + 22, z - 5), (x + 5, y + 32, z + 5), {'*': skin, 'north': face_paint(kind)}),
        P('earL', (x - 6, y + 25, z - 1), (x - 5, y + 27, z + 1), skin), P('earR', (x + 5, y + 25, z - 1), (x + 6, y + 27, z + 1), skin),
        # 髪：頭頂・前髪（1px 張り出す）・横髪・後ろ髪（首まで）
        P('hairtop', (x - 6, y + 30, z - 6), (x + 6, y + 33, z + 6), H),
        P('bangs', (x - 5, y + 29, z - 6), (x + 3, y + 30, z - 5), H),
        P('sideL', (x - 6, y + 26, z - 5), (x - 5, y + 30, z + 5), H), P('sideR', (x + 5, y + 26, z - 5), (x + 6, y + 30, z + 5), H),
        P('back', (x - 5, y + 23, z + 5), (x + 5, y + 31, z + 6), {'*': H, 'south': hair_strands(hair)}),
    ]
    if kind == 'trader':      # 金の帽子・つば・金貨の袋
        parts += [P('cap', (x - 6, y + 32, z - 6), (x + 6, y + 35, z + 6), GOLD), P('brim', (x - 6, y + 32, z - 9), (x + 6, y + 33, z - 6), GOLD),
                  P('pouch', (x + 5, y + 5, z - 3), (x + 9, y + 9, z + 1), cloth('#7a4a28')), P('pouch_tie', (x + 6, y + 9, z - 2), (x + 8, y + 10, z), solid('#f0c247'))]
    if kind == 'nurse':       # 白い帽子・板挟み
        parts += [P('cap', (x - 5, y + 32, z - 5), (x + 5, y + 35, z + 5), {'*': WHITE, 'north': cloth('#ece6da', 'cross')}),
                  P('clip', (x + 5, y + 8, z - 5), (x + 6, y + 15, z), {'*': solid('#8a5a34'), 'east': paper()})]
    if kind == 'engineer':    # 道具のベルト・スパナ
        parts += [P('toolbelt', (x - 6, y + 10, z - 4), (x + 6, y + 12, z + 4), LEATHER),
                  P('wrench', (x + 6, y + 3, z - 4), (x + 7, y + 11, z - 2), IRON), P('wrench_hd', (x + 5, y + 2, z - 4), (x + 8, y + 4, z - 2), IRON)]
    if kind == 'guide':       # 坑夫の兜とランプ・巻物
        parts += [P('helmet', (x - 6, y + 32, z - 6), (x + 6, y + 36, z + 6), metal('#c8a040')),
                  P('helmrim', (x - 7, y + 32, z - 7), (x + 7, y + 33, z + 7), metal('#a88830')),
                  P('helmlamp', (x - 2, y + 33, z - 8), (x + 2, y + 36, z - 7), glow('#fff2b0', '#ffffff'), outline=False)]
        parts += scroll('scroll', x + 7, y + 8, z - 3, 6)
    if kind == 'smith':       # ひげの下の房・金槌
        parts += [P('beardlow', (x - 4, y + 18, z - 4), (x + 4, y + 24, z - 3), cloth('#d06a24')),
                  P('beardtip', (x - 2, y + 16, z - 4), (x + 2, y + 18, z - 3), cloth('#a84a14')),
                  P('ham_h', (x + 6, y + 2, z - 1), (x + 7, y + 11, z + 1), solid('#6b4426')), P('ham_hd', (x + 5, y + 1, z - 2), (x + 8, y + 4, z + 2), IRON_D)]
    if kind == 'bartender':   # 赤い蝶ネクタイ・黒いベスト・口ひげ・拭いているジョッキ
        parts += [P('vestL', (x - 5.5, y + 12, z - 3.5), (x - 2, y + 21, z + 3.5), cloth('#2a1e1a')),
                  P('vestR', (x + 2, y + 12, z - 3.5), (x + 5.5, y + 21, z + 3.5), cloth('#2a1e1a')),
                  P('bowtie', (x - 2, y + 20, z - 4), (x + 2, y + 22, z - 3), solid('#c8343a')),
                  P('stache', (x - 3, y + 24, z - 5.5), (x + 3, y + 25, z - 5), H)]
        parts += mug('held', x + 7, y + 9, z - 3)
    if kind == 'clerk':       # 帳簿
        parts += [P('clerk_book', (x + 5, y + 6, z - 4), (x + 7, y + 13, z + 1), {'*': cloth('#7a3ab8'), 'up': paper(False)})]
    return parts


def folk(kind):
    """町の人（歩く）：腰から上（腰 = 原点）。脚は folk_leg を左右に付けて振る（TownNpc）。
    一人ずつ形（シルエット）で見分けがつくように、帽子・服の丈・持ち物・体つきを大きく変える：
      wizard 魔法使い（とんがり帽子・宝石・紫のローブ・光る目）／adventurer 冒険者（羽根の帽子・ランタンの杖・背負い袋）
      cook 料理人（高い白い帽子・前掛け・おたま）／dwarf ドワーフ（ずんぐり・白ひげ・ゴーグルの帽子・木箱）
      sage 賢者（白い髪とひげ・丸めがね・青いローブ・本）／noble 商人の旦那（はげ頭・口ひげ・片めがね・赤い長い上着）
      brute 石割り（太い腕の大きな籠手・とさか頭・黒ひげ）／ginger 赤ひげの坑夫（はげ頭・編んだ赤ひげ・革の胴着）／kid 子ども"""
    y = -10
    skin = solid('#e3a978'); hair = HAIR.get(kind, '#3a2a1a'); H = solid(hair)
    C = {'wizard': '#5a3a8a', 'adventurer': '#3f7a48', 'cook': '#8a5a3a', 'dwarf': '#4a5a5a', 'sage': '#3a5a9a', 'noble': '#a8402a',
         'brute': '#5a5a64', 'ginger': '#b8b4ac', 'kid': '#3a8ac8', 'miner': '#6a5a48', 'woman': '#a8486a', 'elder': '#5a6a4a', 'merchant': '#7a3a2a'}
    shirt = C.get(kind, '#6a5a48')
    trim = {'wizard': '#e8b040', 'sage': '#e8b040', 'noble': '#e8b040'}.get(kind)
    wide = kind in ('dwarf', 'brute', 'ginger')
    bw = 6 if wide else 5                                  # 胴の半分の幅（ドワーフは太い）
    torso = {'*': cloth(shirt), 'north': compose(cloth(shirt), belt_paint())}
    parts = [
        P('body', (-bw, y + 10, -3.5 if wide else -3), (bw, y + 22, 3.5 if wide else 3), torso),
        P('armL', (-bw - 3, y + 12, -2), (-bw, y + 22, 2), {'*': cloth(shirt), 'down': skin}),
        P('armR', (bw, y + 12, -2), (bw + 3, y + 22, 2), {'*': cloth(shirt), 'down': skin}),
        P('handL', (-bw - 3, y + 9, -2), (-bw, y + 12, 2), skin), P('handR', (bw, y + 9, -2), (bw + 3, y + 12, 2), skin),
        P('head', (-5, y + 22, -5), (5, y + 32, 5), {'*': skin, 'north': face_paint(kind)}),
        P('earL', (-6, y + 25, -1), (-5, y + 27, 1), skin), P('earR', (5, y + 25, -1), (6, y + 27, 1), skin),
    ]
    bald = kind in ('noble', 'ginger', 'brute')
    if not bald and kind not in ('wizard',):
        parts += [P('hairtop', (-6, y + 30, -6), (6, y + 33, 6), H), P('sideL', (-6, y + 26, -5), (-5, y + 30, 5), H),
                  P('sideR', (5, y + 26, -5), (6, y + 30, 5), H), P('back', (-5, y + 23, 5), (5, y + 31, 6), {'*': H, 'south': hair_strands(hair)})]
    if trim:
        parts += [P('trimL', (-1.5, y + 10, -3.6), (-0.5, y + 22, -3.4), GOLD), P('trimR', (0.5, y + 10, -3.6), (1.5, y + 22, -3.4), GOLD)]
    if kind == 'wizard':
        parts += [P('robe', (-5.5, y - 8, -3.5), (5.5, y + 11, 3.5), {'*': cloth('#4a2e78'), 'north': compose(cloth('#4a2e78'), belt_paint())}),
                  P('robehem', (-6, y - 9, -4), (6, y - 7, 4), GOLD),
                  P('hatbrim', (-9, y + 31, -9), (9, y + 33, 9), cloth('#4a2e78')), P('hatband', (-6, y + 33, -6), (6, y + 35, 6), GOLD),
                  P('hat1', (-6, y + 33, -6), (6, y + 38, 6), cloth('#5a3a8a')), P('hat2', (-4, y + 38, -3), (4, y + 43, 5), cloth('#5a3a8a')),
                  P('hat3', (-2, y + 43, 0), (2, y + 47, 5), cloth('#6a4a9a')), P('hat4', (-1, y + 46, 4), (1, y + 48, 8), cloth('#6a4a9a')),
                  P('gem', (-1.5, y + 33, -6.6), (1.5, y + 36, -6), glow('#5ae8d0', '#ffffff'), outline=False)]
    if kind == 'adventurer':
        parts += [P('brim', (-9, y + 31, -9), (9, y + 32.5, 9), cloth('#6a3a1e')), P('crown', (-6, y + 32, -6), (6, y + 37, 6), cloth('#7a4a28')),
                  P('band', (-6.2, y + 32, -6.2), (6.2, y + 33.5, 6.2), cloth('#2f6a3a')),
                  P('feather', (5, y + 33, -2), (6, y + 41, 1), cloth('#c8343a'), rot=('z', -25, (5.5, y + 33, 0))),
                  P('scarf', (-4, y + 21, -4), (4, y + 23, -3), cloth('#b83a2a')),
                  P('pack', (-6, y + 10, 3), (6, y + 26, 9), cloth('#2f5a3a')), P('roll', (-7, y + 26, 4), (7, y + 29, 8), cloth('#c8b48a')),
                  P('staff', (-bw - 2.5, y - 10, -4), (-bw - 1, y + 34, -2.5), solid('#7a4a28')),
                  P('staffhook', (-bw - 6, y + 32, -4), (-bw - 1, y + 34, -2.5), solid('#7a4a28'))]
        parts += lantern('lamp', -bw - 5.5, y + 25, -3.2, 5)
    if kind == 'cook':
        parts += [P('dress', (-5.5, y - 2, -3.5), (5.5, y + 11, 3.5), cloth('#7a4a2e')),
                  P('apron', (-4, y - 1, -3.8), (4, y + 20, -3.5), WHITE),
                  P('cap1', (-6, y + 31, -6), (6, y + 35, 6), WHITE), P('cap2', (-7, y + 35, -7), (7, y + 41, 7), cloth('#f4f0e8')),
                  P('ladle', (bw + 1, y + 2, -4), (bw + 2, y + 12, -3), IRON), P('ladlecup', (bw, y, -5), (bw + 3, y + 2, -2), IRON)]
    if kind == 'dwarf':
        parts += [P('beard', (-5, y + 13, -6), (5, y + 24, -5), cloth('#ece8e0')), P('beardtip', (-3, y + 10, -6), (3, y + 13, -5), cloth('#dcd6ca')),
                  P('cap', (-6, y + 30, -6), (6, y + 36, 6), cloth('#3a4a4a')), P('goggle', (-6, y + 31, -7), (6, y + 34, -6), solid('#5a5040')),
                  P('lensL', (-5, y + 31.5, -7.4), (-1, y + 33.5, -7), glow('#7fd8d0', '#ffffff')), P('lensR', (1, y + 31.5, -7.4), (5, y + 33.5, -7), glow('#7fd8d0', '#ffffff')),
                  P('crate', (-5, y + 0, -9), (5, y + 9, -5), wood('#a8a8a0'))]
    if kind == 'sage':
        parts += [P('robe', (-5.5, y - 8, -3.5), (5.5, y + 11, 3.5), cloth('#2f4a8a')), P('robehem', (-6, y - 9, -4), (6, y - 7, 4), GOLD),
                  P('collar', (-6, y + 20, -4), (6, y + 23, 4), cloth('#e8b040')),
                  P('beard', (-4, y + 8, -6), (4, y + 24, -5), cloth('#f4f0e8')),
                  P('tuftL', (-7, y + 31, -2), (-5, y + 36, 2), cloth('#ece8e0')), P('tuftR', (5, y + 31, -2), (7, y + 36, 2), cloth('#ece8e0')),
                  P('book', (-bw - 3.5, y + 6, -5), (-bw + 0.5, y + 14, -1), {'*': cloth('#8a3a2a'), 'west': paper(False)})]
    if kind == 'noble':
        parts += [P('coat', (-6, y - 6, -4), (6, y + 21, 4), {'*': cloth('#a8402a'), 'north': compose(cloth('#a8402a'), belt_paint())}),
                  P('coattrimL', (-1.5, y - 6, -4.3), (-0.5, y + 21, -4), GOLD), P('coattrimR', (0.5, y - 6, -4.3), (1.5, y + 21, -4), GOLD),
                  P('vest', (-3, y + 12, -4.4), (3, y + 20, -4.2), cloth('#2f6a5a')),
                  P('stacheL', (-8, y + 24, -5.5), (-4, y + 26, -5), cloth('#6a3a1e')), P('stacheR', (4, y + 24, -5.5), (8, y + 26, -5), cloth('#6a3a1e')),
                  P('pouch', (bw, y + 4, -3), (bw + 4, y + 9, 1), LEATHER)]
    if kind == 'brute':
        parts += [P('mohawk', (-1, y + 32, -4), (1, y + 38, 5), solid('#1e1a18')),
                  P('beard', (-5, y + 12, -6), (5, y + 25, -5), cloth('#3a2c22')),
                  P('gauntL', (-bw - 5, y + 4, -4), (-bw + 1, y + 14, 4), metal('#6a7080')), P('gauntR', (bw - 1, y + 4, -4), (bw + 5, y + 14, 4), metal('#6a7080')),
                  P('apronB', (-5, y - 4, -4), (5, y + 12, -3.5), LEATHER_D)]
    if kind == 'ginger':
        parts += [P('vest', (-6.3, y + 11, -3.8), (6.3, y + 21, 3.8), {'*': LEATHER_D, 'north': compose(cloth('#4a3a2e'), belt_paint())}),
                  P('beard', (-5, y + 15, -6), (5, y + 24, -5), cloth('#d06a24')),
                  P('braidL', (-4, y + 10, -6), (-2, y + 15, -5), cloth('#a84a14')), P('braidR', (2, y + 10, -6), (4, y + 15, -5), cloth('#a84a14')),
                  P('beadL', (-4, y + 10, -6.3), (-2, y + 11, -5), GOLD), P('beadR', (2, y + 10, -6.3), (4, y + 11, -5), GOLD),
                  P('brows', (-5, y + 28, -5.3), (5, y + 29, -5), cloth('#d06a24'))]
    if kind == 'kid':
        parts += [P('cap', (-6, y + 32, -6), (6, y + 34, 6), cloth('#c8343a')), P('capbrim', (-5, y + 32, -9), (5, y + 33, -6), cloth('#c8343a'))]
    # 前の版の種類（まだ使っている所のため）
    if kind == 'miner':
        parts += [P('helmet', (-6, y + 32, -6), (6, y + 36, 6), metal('#c8a040')), P('helmlamp', (-2, y + 33, -8), (2, y + 36, -7), glow('#fff2b0', '#ffffff'), outline=False)]
    if kind == 'woman':
        parts += [P('skirt', (-5.5, y + 4, -3.5), (5.5, y + 12, 3.5), cloth('#6a2a48'))]
    if kind == 'elder':
        parts += [P('robe', (-5.5, y + 4, -3.5), (5.5, y + 11, 3.5), cloth('#4a5a3a'))]
    if kind == 'merchant':
        parts += [P('pack', (-6, y + 8, 3), (6, y + 26, 9), cloth('#8a6a3a'))]
    return parts


def folk_leg():
    """町の人の脚（腰 = 原点、下へ 10px）。左右とも同じ物を使う。"""
    return [P('leg', (-2, -10, -2), (2, 0, 2), cloth('#3a3a48')), P('boot', (-2, -10, -3), (2, -7, 2), LEATHER_D)]


def hair_strands(col):
    """後ろ髪の房（縦の筋 2px おき、下のはね）。"""
    import numpy as np
    c = hx(col)
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255; img[..., :3] = c
        for x in range(1, w, 2): img[:, x, :3] = c * 0.8
        img[-1, ::2, 3] = 0
        return img, None
    return f


def apron_paint(col, cross=False):
    import numpy as np
    c = hx(col)
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4))
        img[1:, 2:w - 2, :3] = c; img[1:, 2:w - 2, 3] = 255
        img[0, 3:w - 3, :3] = c * 0.8; img[0, 3:w - 3, 3] = 255
        if cross:
            cy, cx = h // 2, w // 2
            img[cy - 2:cy + 3, cx - 1:cx + 1, :3] = hx('#ffffff'); img[cy - 1:cy + 1, cx - 2:cx + 2, :3] = hx('#ffffff')
        return img, None
    return f


def belt_paint():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4))
        img[h - 3:h - 1, :, :3] = hx('#4a2a14'); img[h - 3:h - 1, :, 3] = 255
        img[h - 3:h - 1, w // 2 - 1:w // 2 + 1, :3] = hx('#f0c247')
        return img, None
    return f


# ---------------------------------------------------------------------------
# 工房（差し色：青）：作業台 ＋ 穴あき板の工具 ＋ バックパックの見本 ＋ 店員（技師）
# ---------------------------------------------------------------------------
def pegboard_paint():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255
        img[..., :3] = hx('#d8c9a8') * (0.95 + 0.06 * rng.random((h, w)))[..., None]
        for y in range(1, h, 3):
            for x in range(1, w, 3): img[y, x, :3] = hx('#8a7a5a')
        return img, None
    return f


def workshop():
    W = 48
    parts = table('bench_', W, 22, 16, top=wood('#7a5a3a'), leg=IRON_D, shelf=True, z=0)
    parts += [P('drawer', (-20, 8, -9), (-6, 12, -7), {'*': OAK, 'north': compose(OAK, knob())}),
              P('drawer2', (6, 8, -9), (20, 12, -7), {'*': OAK, 'north': compose(OAK, knob())})]
    # 天板の上：青いマット、図面、バイス、工具箱、部品、ランプ
    parts += [P('mat', (-14, 16, -8), (6, 16.5, 6), cloth('#2f6fc4'), outline=False),
              P('plan', (-12, 16.5, -6), (-2, 17, 2), paper(), rot=('y', 22.5, (-7, 16.5, -2)), outline=False),
              P('vise_base', (14, 16, -6), (20, 18, 0), metal('#3f6fc4')), P('vise_jaw', (15, 18, -6), (19, 22, -3), metal('#3f6fc4')),
              P('vise_screw', (16.5, 19, -9), (17.5, 20, -6), IRON),
              P('toolbox', (-22, 16, -2), (-14, 21, 6), {'*': metal('#c8343a'), 'up': metal('#a82a30')}),
              P('toolbox_h', (-20, 21, 1), (-16, 22.5, 3), IRON_D),
              P('gear1', (2, 16.5, -4), (6, 17.5, 0), metal('#d9a42a')), P('gear2', (7, 16.5, 2), (10, 17.5, 5), IRON),
              P('module_part', (-4, 16.5, 2), (0, 19.5, 6), {'*': IRON_D, 'up': glow('#4aa8ff', '#e0f4ff')})]
    parts += lantern('lamp', 21, 16, 6, s=5, col='#9ad0ff')
    # 後ろの穴あき板と工具
    parts += [P('peg', (-W / 2 + 2, 18, 10), (W / 2 - 2, 44, 11), {'*': DARK, 'north': pegboard_paint()}),
              P('peg_top', (-W / 2, 44, 8), (W / 2, 46, 12), DARK),
              P('peg_postL', (-W / 2, 16, 9), (-W / 2 + 3, 46, 12), DARK_V), P('peg_postR', (W / 2 - 3, 16, 9), (W / 2, 46, 12), DARK_V)]
    for i, (tx, col, ln) in enumerate(((-18, '#7a808a', 10), (-13, '#c8343a', 8), (-8, '#7a808a', 12), (8, '#2f6fc4', 9), (14, '#7a808a', 7))):
        parts += [P('tool%d_h' % i, (tx - 0.5, 28, 9), (tx + 0.5, 28 + ln, 10), solid('#6b4426')),
                  P('tool%d_hd' % i, (tx - 2, 28 + ln - 2, 9), (tx + 2, 28 + ln + 1, 10), metal(col))]
    parts += [P('blueprint', (-3, 26, 9.5), (5, 38, 10), {'*': solid('#2a5aa8'), 'north': blueprint_paint()}, outline=False)]
    return parts


def knob():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); cy, cx = h // 2, w // 2
        img[cy - 1:cy + 1, cx - 1:cx + 1, :3] = hx('#d9a42a'); img[cy - 1:cy + 1, cx - 1:cx + 1, 3] = 255
        return img, None
    return f


def blueprint_paint():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255; img[..., :3] = hx('#2a5aa8')
        c = hx('#bfe0ff')
        img[2, 1:w - 1, :3] = c; img[h - 3, 1:w - 1, :3] = c; img[2:h - 2, 1, :3] = c; img[2:h - 2, w - 2, :3] = c
        img[h // 2, 2:w - 2, :3] = c; img[3:h // 2, w // 2, :3] = c
        return img, None
    return f


def backpack_stand():
    """ゲームのバックパックの見本（全員共通の見た目）。横の差し込み口に光るモジュール。"""
    parts = [P('base', (-7, 0, -7), (7, 2, 7), DARK), P('pole', (-1, 2, -1), (1, 18, 1), DARK_V),
             P('yoke', (-6, 18, -1), (6, 20, 1), DARK)]
    parts += [P('pack', (-6, 18, 1), (6, 34, 9), {'*': LEATHER, 'up': LEATHER_D}),
              P('flap', (-6.5, 28, 0.5), (6.5, 34.5, 9.5), {'*': LEATHER_D, 'north': compose(LEATHER_D, knob())}),
              P('pocket', (-4, 20, 9), (4, 27, 11), LEATHER_D),
              P('strapL', (-5, 20, 0.5), (-3, 33, 1.5), solid('#3a2414')), P('strapR', (3, 20, 0.5), (5, 33, 1.5), solid('#3a2414')),
              P('roll', (-7, 34, 2), (7, 38, 7), cloth('#6a8a3a')),
              P('socketR', (6, 23, 2), (8, 31, 8), IRON_D), P('moduleR', (8, 24, 3), (11, 30, 7), {'*': metal('#2f6fc4'), 'east': glow('#4aa8ff', '#e0f4ff')}),
              P('socketL', (-8, 23, 2), (-6, 31, 8), IRON_D), P('capL', (-9, 24, 3), (-8, 30, 7), IRON)]
    return parts


# ---------------------------------------------------------------------------
# 救護所（差し色：赤）：寝台・薬棚・救急箱の台
# ---------------------------------------------------------------------------
def bed():
    parts = [P('frame', (-9, 4, -16), (9, 8, 16), OAK), P('headboard', (-9, 4, 14), (9, 18, 17), {'*': OAK_V, 'north': OAK_V}),
             P('footboard', (-9, 4, -17), (9, 11, -15), OAK_V)]
    for i, (sx, sz) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1))):
        parts.append(P('leg%d' % i, (sx * 8 - 1, 0, sz * 15 - 1), (sx * 8 + 1, 4, sz * 15 + 1), DARK))
    parts += [P('mattress', (-8, 8, -14), (8, 11, 14), WHITE),
              P('blanket', (-8.5, 8.5, -14.5), (8.5, 11.5, 6), cloth('#c8343a', 'trim')),
              P('pillow', (-6, 11, 8), (6, 14, 13), WHITE)]
    return parts


def medicine_cabinet():
    # 前の開いた棚：側板・背板・底・天板（中の薬びんが見える）
    parts = [P('sideL', (-14, 0, -6), (-12, 36, 6), OAK_V), P('sideR', (12, 0, -6), (14, 36, 6), OAK_V),
             P('back', (-12, 0, 4), (12, 36, 6), {'*': OAK_V, 'north': wood('#4a2e1c', along='v', board=3, nails=False)}, ao={'inner': 0.62}),
             P('bottom', (-12, 0, -6), (12, 11, 4), OAK),
             P('top', (-15, 36, -7), (15, 38, 7), OAK)]
    for k, y in enumerate((12, 22, 30)):
        parts.append(P('shelf%d' % k, (-13, y, -7), (13, y + 2, 5), OAK))
    cols = ['#e0384a', '#3a7ae8', '#4ac25a', '#e0384a', '#e8b23a', '#3a7ae8']
    k = 0
    for y in (13.5, 23.5):
        for x in range(-10, 12, 5):
            parts += bottle('btl%d' % k, x, -2 + (k % 2), y, cols[k % len(cols)], h=6 + (k % 3)); k += 1
    parts += [P('drawer1', (-13, 3, -7), (-1, 10, -6), {'*': OAK, 'north': compose(OAK, knob())}),
              P('drawer2', (1, 3, -7), (13, 10, -6), {'*': OAK, 'north': compose(OAK, knob())}),
              P('crossbox', (-6, 38, -4), (6, 44, 4), {'*': WHITE, 'north': cloth('#ece6da', 'cross'), 'south': cloth('#ece6da', 'cross')})]
    parts += book('bk1', 4, 31.5, 0, '#3a5a8a') + book('bk2', 6.5, 31.5, 0, '#8a3a3a', h=6) + book('bk3', 9, 31.5, 0, '#3a7a4a', h=7.5)
    return parts


def first_aid_table():
    parts = table('t_', 30, 18, 15, top=metal('#9aa2ac', rivets=False), leg=metal('#7a808a', rivets=False), shelf=True)
    parts += [P('kit', (-12, 15, -6), (0, 22, 2), {'*': metal('#d8343c', rivets=False), 'north': compose(metal('#d8343c', rivets=False), white_cross())}),
              P('kit_h', (-8, 22, -3), (-4, 23.5, -1), IRON_D),
              P('bandage', (3, 15, -5), (8, 19, 0), WHITE), P('bandage2', (9, 15, -4), (12, 18, -1), WHITE),
              P('jar', (5, 15, 2), (9, 21, 6), GLASS('#e8b23a'), outline=False), P('jar_lid', (4.5, 21, 1.5), (9.5, 22, 6.5), solid('#c8343a'))]
    parts += papers('pp', -2, 15, 4, 2)
    parts += [P('boxes', (-12, 6, -6), (0, 11, 6), solid('#c8a878', 0.1)), P('boxes2', (2, 6, -5), (11, 10, 5), solid('#b89868', 0.1))]
    return parts


def white_cross():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); cy, cx = h // 2, w // 2; r = max(1, min(w, h) // 3)
        img[cy - r:cy + r, cx - 1:cx + 1, :3] = 255; img[cy - r:cy + r, cx - 1:cx + 1, 3] = 255
        img[cy - 1:cy + 1, cx - r:cx + r, :3] = 255; img[cy - 1:cy + 1, cx - r:cx + r, 3] = 255
        return img, None
    return f


# ---------------------------------------------------------------------------
# 屋台（買い取り所・鍛冶屋・依頼・倉庫で色と中身を変える）
# ---------------------------------------------------------------------------
def stall_frame(color, icon, W=80, D=44, H=46):
    hw = W / 2
    parts = []
    for i, (sx, z0) in enumerate(((-1, 0), (1, 0), (-1, D - 6), (1, D - 6))):
        parts.append(P('post%d' % i, (sx * (hw - 3) - 3, 0, z0), (sx * (hw - 3) + 3, H, z0 + 6), log_wood()))
        parts.append(P('postfoot%d' % i, (sx * (hw - 3) - 4, 0, z0 - 1), (sx * (hw - 3) + 4, 3, z0 + 7), STONE))
    TILE = tiles('#a8402c')
    parts += [P('eave', (-hw - 6, H, -6), (hw + 6, H + 3, D + 4), {'*': wood('#6a2c20'), 'up': TILE, 'north': wood('#6a2c20')}),
              P('roof2', (-hw, H + 3, 2), (hw, H + 7, D - 2), {'*': TILE, 'up': TILE}),
              P('ridge', (-hw + 6, H + 7, 16), (hw - 6, H + 9, D - 16), wood('#5a2418')),
              P('backwall', (-hw + 3, 0, D - 3), (hw - 3, H, D), {'*': DARK_V, 'north': panel_paint('#5a3a24'), 'south': panel_paint('#4a3020')}, ao={'inner': 0.78})]
    for k, xx in enumerate(range(int(-hw - 4), int(hw + 6), 8)):          # 垂木の先（軒の下の小さな角材）
        parts.append(P('rafter%d' % k, (xx, H - 2, -6), (xx + 2, H, -4), DARK))
    parts += awning('awn', -hw - 4, hw + 4, H, -6, 14, color)
    # 看板（右の柱から腕木で吊る）と浮かぶマーク
    parts += [P('arm', (hw, H - 6, 0), (hw + 16, H - 4, 2), DARK), P('chainL', (hw + 5, H - 12, 0.5), (hw + 6, H - 6, 1.5), IRON_D),
              P('chainR', (hw + 12, H - 12, 0.5), (hw + 13, H - 6, 1.5), IRON_D)]
    parts += sign_board('sign', hw + 9, H - 28, 1, icon, w=18, h=16)
    parts += marker('mark', H + 30, icon)
    parts += lantern('lampL', -hw - 2, H - 16, -3) + lantern('lampR', -hw + 6, 1, -10, s=7)
    return parts


def tiles(col):
    """瓦：3px の段ごとに下の縁が暗く、互い違いの継ぎ目。"""
    import numpy as np
    c = hx(col)
    def f(w, h, rng, face):
        from kit import shade
        img = np.zeros((h, w, 4)); img[..., 3] = 255; img[..., :3] = c
        dk, lt = shade(c, 0.66), shade(c, 1.15)
        for y0 in range(0, h, 3):
            img[min(h - 1, y0 + 2), :, :3] = dk; img[y0, :, :3] = lt
            off = 0 if (y0 // 3) % 2 == 0 else 3
            for x in range(off, w, 6): img[y0:y0 + 2, x, :3] = dk
        return img, None
    return f


def panel_paint(col):
    """鏡板：外の枠（暗い 2px）と、内側の縦板。大きな無地の面を作らない。"""
    import numpy as np
    def f(w, h, rng, face):
        from kit import shade
        img, _ = wood(col, along='v', board=3, nails=False)(w, h, rng, face)
        c = hx(col); fr, lt = shade(c, 0.6), shade(c, 1.12)
        for x0 in range(0, w, 24):
            x1 = min(w, x0 + 24)
            img[:2, x0:x1, :3] = fr; img[-2:, x0:x1, :3] = fr; img[:, x0:x0 + 2, :3] = fr
            img[2, x0 + 2:x1, :3] = lt
        mid = h // 2; img[mid:mid + 2, :, :3] = fr
        return img, None
    return f


def counter(W=64, z=6, h=16, front=REDW_V, top=DARK):
    return [P('counter', (-W / 2, 0, z), (W / 2, h, z + 10), {'*': front, 'north': panel_paint('#93412e')}, ao={'top': 2}),
            P('ctop', (-W / 2 - 2, h, z - 2), (W / 2 + 2, h + 3, z + 12), top),
            P('ckick', (-W / 2 + 1, 0, z - 1), (W / 2 - 1, 2, z), STONE_D)]


def market_stall():
    parts = stall_frame('#e0a72a', 'coin') + counter()
    # カウンターの上：鉱石の箱（金・銅・銀）とはかり、金貨の山
    for i, (x, col) in enumerate(((-24, '#f0c247'), (-12, '#e07a3a'), (14, '#d8dde4'))):
        parts += [P('bin%d' % i, (x - 5, 19, 4), (x + 5, 25, 14), {'*': OAK, 'up': nuggets(col)}),
                  P('bin%d_tag' % i, (x - 3, 21, 3.5), (x + 3, 24, 4), paper(False), outline=False)]
    parts += [P('scale_base', (0, 19, 8), (8, 21, 14), GOLD), P('scale_pole', (3, 21, 10), (5, 32, 12), GOLD),
              P('scale_beam', (-3, 32, 10.5), (11, 33.5, 11.5), GOLD),
              P('panL', (-4, 27, 9), (2, 28, 13), GOLD), P('panR', (6, 27, 9), (12, 28, 13), GOLD),
              P('panL_ore', (-3, 28, 10), (1, 30, 12), metal('#f0c247'))]
    for i in range(4):
        parts.append(P('coins%d' % i, (22 + (i % 2) * 4, 19, 6 + (i // 2) * 4), (25 + (i % 2) * 4, 19 + 2 + i, 9 + (i // 2) * 4), GOLD))
    parts += sack('sack1', -30, -4) + sack('sack2', -26, -8, s=7) + crate('crateA', 34, -6, 12)
    parts += [P('crateA_ore', (29, 12, -11), (39, 13, -1), nuggets('#f0c247'))]
    parts += npc('trader', 0, 24)
    return parts


def smith_stall():
    parts = stall_frame('#e06a1e', 'pickaxe') + counter(W=56)
    # 後ろの壁のツルハシの掛け台（木 → 銅 → 鉄 → 金 → ダイヤ）
    for i, (x, col) in enumerate(((-24, '#8a5a34'), (-12, '#c06a34'), (0, '#a9afb8'), (12, '#f0c247'), (24, '#7fe0f5'))):
        parts += [P('pk%d_h' % i, (x - 0.5, 14, 39.5), (x + 0.5, 34, 40.5), solid('#6b4426')),
                  P('pk%d_hd' % i, (x - 6, 32, 39.5), (x + 6, 35, 40.5), metal(col)),
                  P('pk%d_tipL' % i, (x - 7, 30, 39.5), (x - 5, 33, 40.5), metal(col)),
                  P('pk%d_tipR' % i, (x + 5, 30, 39.5), (x + 7, 33, 40.5), metal(col)),
                  P('pk%d_peg' % i, (x - 1, 26, 40), (x + 1, 28, 42), IRON_D)]
    parts += [P('rack', (-30, 37, 40), (30, 38.5, 42), DARK)]
    # カウンター：金床・ハンマー・砥石
    parts += [P('anvil_base', (-18, 19, 4), (-8, 21, 12), IRON_D), P('anvil_waist', (-16, 21, 6), (-10, 24, 10), IRON_D),
              P('anvil_top', (-20, 24, 5), (-6, 27, 11), IRON), P('anvil_horn', (-24, 25, 6.5), (-20, 26.5, 9.5), IRON),
              P('hammer_h', (-4, 19, 6), (6, 20, 7), solid('#6b4426')), P('hammer_hd', (4, 19, 4.5), (7, 22, 8.5), IRON_D),
              P('ingot1', (10, 19, 6), (16, 21, 9), GOLD), P('ingot2', (11, 21, 6.5), (17, 23, 9.5), COPPER),
              P('ingot3', (18, 19, 8), (24, 21, 11), IRON)]
    # 横の砥石（車輪）と炭の樽
    parts += [P('grind_frame', (-38, 0, 8), (-34, 14, 18), DARK), P('grind_wheel', (-41, 4, 10), (-35, 16, 16), stone('#9aa0a8'), rot=('x', 22.5, (-38, 10, 13))),
              P('grind_frame2', (-44, 0, 8), (-40, 14, 18), DARK)]
    parts += barrel('coal', 38, 8) + [P('coal_top', (32.5, 15.5, 2.5), (43.5, 16.5, 13.5), nuggets('#2a2a30', '#1a1a1e'))]
    parts += npc('smith', 0, 24)
    return parts


def quest_board():
    """依頼の掲示板：屋根つきの大きな掲示板に、絵のついた依頼の紙。上に光る「！」。"""
    parts = []
    for i, sx in enumerate((-1, 1)):
        parts += [P('post%d' % i, (sx * 26 - 3, 0, -3), (sx * 26 + 3, 44, 3), log_wood()),
                  P('foot%d' % i, (sx * 26 - 4, 0, -4), (sx * 26 + 4, 4, 4), STONE)]
    parts += [P('board', (-23, 12, -1), (23, 40, 1), {'*': DARK, 'north': cork_paint(), 'south': cork_paint()}),
              P('roof', (-30, 44, -8), (30, 47, 8), {'*': wood('#3f6a3a'), 'up': wood('#3f6a3a')}, rot=None),
              P('roof2', (-24, 47, -5), (24, 50, 5), wood('#3f6a3a')),
              P('trim', (-23, 40, -2), (23, 42, 2), wood('#3f9a48'))]
    icons = ['target', 'pickaxe', 'chest', 'minecart', 'crown', 'coin']
    k = 0
    for row, y in enumerate((30, 17)):
        for col, x in enumerate((-17, -5, 7, 18)):
            if k >= len(icons): break
            ic = icons[k]
            parts.append(P('quest%d' % k, (x - 5, y, -2), (x + 5, y + 10, -1),
                           {'*': paper(False), 'north': compose(paper(False), icon_face(ic))},
                           rot=('z', [0, 22.5, -22.5, 0][k % 4] if k % 3 else 0, (x, y + 5, -1.5)), outline=False))
            parts.append(P('pin%d' % k, (x - 0.5, y + 8, -2.5), (x + 0.5, y + 9, -2), solid('#c8343a')))
            k += 1
    parts += marker('excl', 66, 'exclaim')
    parts += lantern('lampL', -26, 44, -4, s=5) + lantern('lampR', 26, 44, -4, s=5)
    # 足元：依頼の巻物の箱と机
    parts += table('desk_', 26, 14, 14, x=0, z=-20)
    parts += [P('map', (-10, 14, -25), (6, 14.5, -15), compose(paper(False), map_paint()), outline=False),
              P('scrolls', (7, 14, -24), (12, 17, -16), paper(False)), P('scroll2', (8, 17, -22), (12, 19, -18), paper(False))]
    parts += candle('cdl', -10, 14, -17)
    parts += npc('guide', -16, -30)
    return parts


def cork_paint():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255
        base = hx('#b88a58'); img[..., :3] = base * (0.88 + 0.2 * rng.random((h, w)))[..., None]
        img[0, :, :3] = base * 0.7; img[-1, :, :3] = base * 0.6
        return img, None
    return f


def map_paint():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4))
        for _ in range(3):
            if h < 3 or w < 3: break
            y, x = int(rng.integers(1, h - 1)), int(rng.integers(1, w - 1))
            for k in range(6):
                yy, xx = min(h - 1, y + k // 2), min(w - 1, x + k)
                img[yy, xx, :3] = hx('#8a5a34'); img[yy, xx, 3] = 255
        img[h // 2, w // 2, :3] = hx('#c8343a'); img[h // 2, w // 2, 3] = 255
        return img, None
    return f


def warehouse_stall():
    """倉庫（差し色：紫）：背の高い棚に木箱・樽・袋、帳簿の机、店員。"""
    parts = []
    for i, x in enumerate((-30, 0, 30)):
        parts += [P('upL%d' % i, (x - 14, 0, 20), (x - 12, 48, 34), DARK_V), P('upR%d' % i, (x + 12, 0, 20), (x + 14, 48, 34), DARK_V)]
        parts.append(P('shback%d' % i, (x - 12, 0, 32), (x + 12, 48, 34), {'*': DARK_V, 'north': wood('#3a2416', along='v', board=3, nails=False)}, ao={'inner': 0.6}))
        for j, y in enumerate((14, 30, 46)):
            parts.append(P('sh%d_%d' % (i, j), (x - 14, y, 20), (x + 14, y + 2, 34), DARK))
    goods = 0
    for i, x in enumerate((-30, 0, 30)):
        for j, y in enumerate((0, 16, 32)):
            kind = (i + j) % 3
            if kind == 0: parts += crate('g%d' % goods, x - 5, 27, 11, y=y) + crate('g%db' % goods, x + 6, 27, 10, y=y)
            elif kind == 1: parts += barrel('g%d' % goods, x - 5, 27, y=y, r=5, h=13) + sack('g%ds' % goods, x + 7, 27, y=y)
            else: parts += [P('g%dc' % goods, (x - 11, y, 22), (x + 2, y + 9, 32), {'*': DARK, 'north': compose(DARK, knob()), 'up': GOLD})] + sack('g%dt' % goods, x + 7, 27, y=y)
            goods += 1
    parts += table('desk_', 36, 16, 15, z=0, top=wood('#5a3a6a'))
    parts += [P('ledger', (-10, 15, -4), (2, 16.5, 4), {'*': cloth('#7a3ab8'), 'up': paper()}),
              P('quill', (4, 15, -2), (5, 21, -1), solid('#f2f2f2'), rot=('z', -22.5, (4.5, 15, -1.5))),
              P('ink', (6, 15, -4), (9, 18, -1), solid('#2a2440'))]
    parts += candle('cdl', 12, 15, 2) + crate('crt', -24, -12, 12) + crate('crt2', -24, -12, 10, y=12) + sack('sk', 22, -10)
    parts += sign_board('sign', 0, 50, 26, 'chest', w=20, h=14, two_sided=False)
    parts += marker('mark', 76, 'chest')
    parts += npc('clerk', 0, 12)
    return parts


def price_board():
    """相場の掲示板：金の枠の黒板に、相場のグラフと上がり下がりの矢印。"""
    parts = [P('legL', (-28, 0, -2), (-24, 52, 2), DARK_V), P('legR', (24, 0, -2), (28, 52, 2), DARK_V),
             P('board', (-26, 18, -1), (26, 50, 1), {'*': DARK, 'north': chart_paint(), 'south': chart_paint()}),
             P('frame_t', (-27, 50, -2), (27, 53, 2), GOLD), P('frame_b', (-27, 16, -2), (27, 18, 2), GOLD),
             P('crown', (-6, 53, -1), (6, 58, 1), {'*': GOLD, 'north': icon_face('coin'), 'south': icon_face('coin')})]
    parts += candle('cL', -22, 18, -3) + candle('cR', 22, 18, -3)
    return parts


def chart_paint():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255; img[..., :3] = hx('#1f2e28') * (0.9 + 0.15 * rng.random((h, w)))[..., None]
        lines = [('#f0c247', [0.7, 0.6, 0.65, 0.4, 0.45, 0.25, 0.3]), ('#e07a3a', [0.5, 0.55, 0.5, 0.6, 0.55, 0.6, 0.62]),
                 ('#d8dde4', [0.8, 0.82, 0.78, 0.8, 0.75, 0.78, 0.76])]
        cw = w * 0.62
        for col, pts in lines:
            for i in range(len(pts) - 1):
                for s in np.linspace(0, 1, 12):
                    x = int(2 + (i + s) * cw / (len(pts) - 1)); y = int((pts[i] + (pts[i + 1] - pts[i]) * s) * (h - 4)) + 2
                    if 0 <= y < h and 0 <= x < w: img[y, x, :3] = hx(col); img[y, x, 3] = 255
        # 右側：鉱石ごとの矢印（上がり＝緑、下がり＝赤）
        for k, (col, up) in enumerate((('#f0c247', True), ('#e07a3a', False), ('#d8dde4', True))):
            y0 = 3 + k * (h - 6) // 3; x0 = int(cw + 6)
            img[y0:y0 + 3, x0:x0 + 3, :3] = hx(col)
            ac = hx('#5cd25a') if up else hx('#e04a4a')
            for j in range(4):
                yy = y0 + (3 - j if up else j)
                img[yy, x0 + 6 + j:x0 + 13 - j, :3] = ac
            img[y0 + 1, x0 + 15:min(w - 2, x0 + 24), :3] = hx('#c8c8b8')
        img[:, int(cw + 3), :3] = hx('#c8c8b8') * 0.5
        return img, None
    return f


def ranking_podium():
    """ランキング：1・2・3 位の台（金・銀・銅）、トロフィー、王冠の旗。"""
    parts = []
    for i, (x, h, col, n) in enumerate(((0, 18, '#e0b030', '1'), (-16, 12, '#b8bec8', '2'), (16, 8, '#c07040', '3'))):
        parts += [P('ped%d' % i, (x - 8, 0, -8), (x + 8, h, 8), {'*': stone('#d8d4c8'), 'north': compose(stone('#d8d4c8'), digit_paint(n, col))}),
                  P('ped%d_trim' % i, (x - 8.5, h - 2, -8.5), (x + 8.5, h, 8.5), metal(col))]
    parts += [P('cup_base', (-4, 18, -3), (4, 20, 3), GOLD), P('cup_stem', (-1, 20, -1), (1, 24, 1), GOLD),
              P('cup', (-4, 24, -4), (4, 31, 4), GOLD), P('cup_hL', (-6, 26, -1), (-4, 29, 1), GOLD), P('cup_hR', (4, 26, -1), (6, 29, 1), GOLD),
              P('cup_gem', (-1.5, 26, -4.5), (1.5, 29, -4), glow('#ec5cff', '#ffd8ff'), outline=False)]
    parts += [P('bannerpole', (-1, 0, 14), (1, 54, 16), GOLD),
              P('banner', (-12, 26, 14.5), (12, 52, 15.5), {'*': cloth('#7a3ab8', 'trim'), 'north': compose(cloth('#7a3ab8', 'trim'), icon_face('crown', scale=1))})]
    parts += marker('mark', 64, 'crown')
    return parts


def digit_paint(n, col):
    import numpy as np
    D = {'1': ['.11.', '111.', '.11.', '.11.', '.11.', '1111'], '2': ['111.', '...1', '.11.', '1...', '1...', '1111'],
         '3': ['111.', '...1', '.11.', '...1', '...1', '111.']}
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); rows = D[n]; s = max(1, h // 9)
        oy, ox = (h - 6 * s) // 2, (w - 4 * s) // 2
        for y, r in enumerate(rows):
            for x, ch in enumerate(r):
                if ch == '1':
                    img[oy + y * s:oy + (y + 1) * s, ox + x * s:ox + (x + 1) * s, :3] = hx(col)
                    img[oy + y * s:oy + (y + 1) * s, ox + x * s:ox + (x + 1) * s, 3] = 255
        return img, None
    return f


# ---------------------------------------------------------------------------
# 出動口：出動ランクの台（★1〜★5 の宝石）とレバー、行き先の看板
# ---------------------------------------------------------------------------
def departure_console():
    parts = [P('base', (-30, 0, -6), (30, 10, 6), {'*': STONE_B, 'north': STONE_B}), P('base_top', (-31, 10, -7), (31, 12, 7), stone('#9aa0a8'))]
    cols = ['#c8ccd2', '#5cc25a', '#4f8ee6', '#b44af0', '#ff9a2a']
    for i, c in enumerate(cols):
        x = -24 + i * 12
        parts += [P('ped%d' % i, (x - 3, 12, -3), (x + 3, 16 + i * 2, 3), STONE_D),
                  P('gem%d' % i, (x - 2.5, 16 + i * 2, -2.5), (x + 2.5, 22 + i * 2, 2.5), glow(c, '#ffffff'), rot=('y', 45, (x, 0, 0)), outline=False)]
        for s in range(i + 1):   # ★の数の小さな点
            parts.append(P('star%d_%d' % (i, s), (x - 3 + s * 1.4, 8, -6.5), (x - 2 + s * 1.4, 9, -6), glow('#ffe07a', '#ffffff'), outline=False))
    parts += [P('lever_base', (33, 0, -4), (41, 6, 4), IRON_D), P('lever', (36.5, 6, -1), (37.5, 20, 1), IRON, rot=('x', -22.5, (37, 6, 0))),
              P('lever_knob', (35.5, 18, -5), (38.5, 21, -2), metal('#c8343a'))]
    return parts


def gate_sign():
    """坑道の上の行き先の看板（トロッコのアイコンと★）。"""
    parts = [P('plank', (-40, 0, -2), (40, 18, 2), {'*': DARK, 'north': compose(wood('#5a3a24'), icon_face('minecart', scale=1))}),
             P('trim', (-41, 18, -3), (41, 20, 3), GOLD), P('trimb', (-41, -2, -3), (41, 0, 3), GOLD)]
    parts += lantern('lL', -46, -4, -3) + lantern('lR', 46, -4, -3)
    parts += marker('mark', 30, 'minecart')
    return parts


# ---------------------------------------------------------------------------
# 生活感の小物
# ---------------------------------------------------------------------------
def campfire_set():
    """たき火：大きさのちがう石の輪・年輪の見える薪・炎（芯だけ光る）・鍋（ふた・取っ手）・丸太の腰かけ・ジョッキ。"""
    parts = []
    for i in range(9):
        a = i / 9 * 2 * math.pi
        x, z = round(math.cos(a) * 9), round(math.sin(a) * 9)
        r = 2 + (i % 3); hgt = 2 + (i * 7) % 3
        parts.append(P('rock%d' % i, (x - r, 0, z - r + (i % 2)), (x + r, hgt, z + r), stone('#7a7d86', moss=(i % 4 == 0)), ao={'bottom': 1}))
    parts += [P('logA', (-7, 1, -2), (7, 4, 2), log_wood(), rot=('y', 45, (0, 0, 0))),
              P('logB', (-7, 1, -2), (7, 4, 2), log_wood(), rot=('y', -45, (0, 0, 0))),
              P('fireA', (-6, 3, 0), (6, 17, 1), {'*': art(['.'], ['#000000']), 'north': flame(), 'south': flame()}, rot=('y', 45, (0, 0, 0)), outline=False),
              P('fireB', (-6, 3, 0), (6, 17, 1), {'*': art(['.'], ['#000000']), 'north': flame(), 'south': flame()}, rot=('y', -45, (0, 0, 0)), outline=False),
              P('embers', (-4, 1, -4), (4, 2, 4), glow('#e8501a', '#ffb43a', core_size=0.7), outline=False)]
    for i, (x0, z0, x1, z1) in enumerate(((-30, -4, -14, 4), (14, -4, 30, 4), (-8, 14, 8, 22))):
        parts += [P('seat%d' % i, (x0, 0, z0), (x1, 7, z1), log_wood(), ao={'bottom': 2})]
    parts += [P('pot_stand', (-1, 0, -16), (1, 14, -14), IRON_D), P('pot_arm', (-1, 13, -16), (1, 14, -10), IRON_D)]
    parts += pot('pot', 0, 5, -10, 8)
    parts += mug('mug1', -22, 7, 0) + mug('mug2', 22, 7, 1, foam=False)
    return parts


def lamp_post():
    parts = [P('foot', (-4, 0, -4), (4, 3, 4), STONE), P('post', (-1.5, 3, -1.5), (1.5, 44, 1.5), IRON_D),
             P('arm', (-1, 42, -1), (10, 44, 1), IRON_D)]
    parts += lantern('lan', 8, 33, 0, s=7)
    return parts


def banner(color, icon):
    return [P('rod', (-10, 0, -1), (10, 2, 1), DARK),
            P('cloth', (-8, -36, -0.5), (8, 0, 0.5), {'*': cloth(color, 'trim'), 'north': compose(cloth(color, 'trim'), icon_face(icon)),
                                                    'south': compose(cloth(color, 'trim'), icon_face(icon))}),
            P('tail', (-8, -40, -0.5), (0, -36, 0.5), cloth(color)), P('tail2', (2, -40, -0.5), (8, -36, 0.5), cloth(color))]


def tavern_table():
    """食卓：天板の下は暗く、ジョッキ（取っ手・輪・泡）・皿の上のパンとチーズ・ろうそく・巻物。"""
    parts = table('t_', 34, 20, 14, top=OAK)
    for q in parts:
        if q.name.startswith('t_apron') or q.name.startswith('t_leg'): q.ao = {'top': 3}
    parts += [P('benchA', (-17, 0, -16), (17, 7, -11), OAK, ao={'bottom': 2}), P('benchB', (-17, 0, 11), (17, 7, 16), OAK, ao={'bottom': 2})]
    parts += mug('mug1', -11, 14, -4) + mug('mug2', 7, 14, 3) + mug('mug3', -4, 14, 5, foam=False)
    parts += [P('plate', (-3, 14, -4), (5, 15, 2), solid('#d8d2c4'))] + loaf('bread', 0, 15, -2)
    parts += [P('cheese', (3, 15, -3), (5, 17, -1), solid('#f0c247')), P('knife', (-6, 14, 0), (-2, 15, 1), IRON)]
    parts += candle('cd', 12, 14, -3) + scroll('menu', -12, 14, 4, 6)
    return parts


def minecart_ore(col='#f0c247'):
    parts = [P('body', (-8, 3, -10), (8, 13, 10), {'*': IRON, 'up': nuggets(col)}),
             P('rim', (-8.5, 12, -10.5), (8.5, 14, 10.5), IRON_D)]
    for i, (sx, sz) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1))):
        parts.append(P('wheel%d' % i, (sx * 8.5 - 1, 0, sz * 6 - 3), (sx * 8.5 + 1, 6, sz * 6 + 3), IRON_D))
    parts.append(P('ore', (-6, 13, -8), (6, 16, 8), nuggets(col)))
    return parts


def training_dummy():
    parts = [P('post', (-1.5, 0, -1.5), (1.5, 30, 1.5), log_wood()), P('body', (-5, 12, -3), (5, 26, 3), solid('#c8a868', .12)),
             P('arms', (-10, 20, -1.5), (10, 23, 1.5), log_wood()), P('head', (-4, 26, -4), (4, 34, 4), {'*': solid('#c8a868', .12), 'north': icon_face('target')})]
    parts += sign_board('sign', 18, 14, 0, 'target', w=14, h=12)
    parts += [P('signpost', (17, 0, -1), (19, 14, 1), DARK_V)]
    return parts


# ---------------------------------------------------------------------------
# 番人の石像（坑夫。約 9 ブロック）
# ---------------------------------------------------------------------------
def guardian_statue():
    """番人の石像：坑夫の巨人。鎧の肩当て（金の縁の段）・胸当ての継ぎ目・ひげは 3 段の色の房・欠け・台座の苔と銘板。"""
    S = stone('#a8a49a'); SD = stone('#86827a'); SB = stone('#8a867e', bricks=True, moss=True)
    TRIM = metal('#c89a2a', rivets=False)
    beard = [cloth(c) for c in ('#a84a14', '#d06a24', '#f0923c')]
    parts = [P('plinth', (-28, 0, -24), (28, 12, 24), {'*': SB, 'north': compose(SB, plaque_paint())}, ao={'bottom': 2}),
             P('plinth_top', (-30, 12, -26), (30, 16, 26), stone('#b8b4aa', moss=True)),
             P('bootL', (-17, 16, -12), (-3, 26, 8), SD), P('bootR', (3, 16, -12), (17, 26, 8), SD),
             P('legL', (-15, 26, -8), (-3, 40, 6), S), P('legR', (3, 26, -8), (15, 40, 6), S),
             P('belly', (-20, 40, -12), (20, 72, 10), S),
             P('chestplate', (-16, 54, -14), (16, 70, -12), SD), P('chest_trim', (-17, 69, -15), (17, 71, -12), TRIM),
             P('belt', (-21, 48, -13), (21, 54, 11), metal('#8a6a2a')), P('buckle', (-5, 47, -15), (5, 55, -13), metal('#f0c247')),
             P('shoulders', (-26, 66, -10), (26, 76, 8), S),
             P('padL', (-32, 68, -11), (-20, 78, 9), SD), P('padL_trim', (-33, 67, -12), (-19, 69, 10), TRIM),
             P('padR', (20, 68, -11), (32, 78, 9), SD), P('padR_trim', (19, 67, -12), (33, 69, 10), TRIM),
             P('armL', (-32, 42, -6), (-22, 68, 4), S), P('bracerL', (-33, 42, -7), (-21, 48, 5), SD), P('fistL', (-33, 34, -7), (-21, 42, 5), SD),
             P('armR', (22, 46, -6), (32, 68, 4), S), P('bracerR', (21, 46, -7), (33, 52, 5), SD), P('fistR', (21, 40, -10), (33, 48, 2), SD),
             P('head', (-14, 76, -12), (14, 102, 12), {'*': S, 'north': stone_face()}),
             P('nose', (-3, 84, -16), (3, 92, -12), SD)]
    # ひげ：外側ほど暗い 3 段の房、長さを変えて段差
    for i, (x0, x1, y0, dz, tone) in enumerate(((-14, -9, 52, 0, 0), (-9, -3, 44, 1, 1), (-3, 3, 38, 2, 2), (3, 9, 44, 1, 1),
                                               (9, 14, 52, 0, 0), (-7, -1, 60, 3, 2), (1, 7, 58, 3, 2))):
        parts.append(P('beard%d' % i, (x0, y0, -15 - dz), (x1, 84, -11), beard[tone]))
    parts += [P('mustL', (-11, 82, -17), (-1, 86, -12), beard[2]), P('mustR', (1, 82, -17), (11, 86, -12), beard[2]),
              P('eyeL', (-9, 92, -13), (-4, 95, -12), glow('#b02ae0', '#ffd8ff', core_size=0.35), outline=False),
              P('eyeR', (4, 92, -13), (9, 95, -12), glow('#b02ae0', '#ffd8ff', core_size=0.35), outline=False),
              P('browL', (-11, 95, -14), (-2, 98, -12), SD), P('browR', (2, 95, -14), (11, 98, -12), SD),
              P('chip1', (-14, 98, -12), (-11, 102, -10), stone('#c8c4ba')), P('chip2', (16, 60, -8), (20, 64, -4), stone('#c8c4ba')),
              # 兜：つば・鉢・前の飾り・ランプ（芯だけ光る）
              P('helm_brim', (-18, 100, -16), (18, 104, 16), metal('#6a7078')), P('helm_brim_trim', (-18, 100, -17), (18, 101, -16), TRIM),
              P('helm', (-15, 104, -13), (15, 114, 13), metal('#7a808a')),
              P('helm_crest', (-2, 104, -15), (2, 118, 15), TRIM),
              P('helm_lamp', (-4, 105, -17), (4, 110, -15), glow('#b02ae0', '#ffd8ff', core_size=0.35), outline=False)]
    # 金槌（右手）
    parts += [P('ham_handle', (25, 20, -5), (29, 92, -1), log_wood()),
              P('ham_head', (17, 88, -9), (37, 102, 3), {'*': metal('#5a6068'), 'up': metal('#9aa0a8')}),
              P('ham_band', (24, 87, -8), (30, 103, 2), TRIM)]
    return parts


def stone_face():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255
        img[..., :3] = hx('#a8a49a') * (0.88 + 0.18 * rng.random((h, w)))[..., None]
        img[int(h * 0.62):int(h * 0.66), int(w * 0.15):int(w * 0.85), :3] = hx('#6a665e')   # 目の下の影
        return img, None
    return f


def plaque_paint():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); cy, cx = h // 2, w // 2
        img[cy - 3:cy + 4, cx - 12:cx + 12, :3] = hx('#d9a42a'); img[cy - 3:cy + 4, cx - 12:cx + 12, 3] = 255
        img[cy - 2:cy + 3, cx - 11:cx + 11, :3] = hx('#7a5a14')
        for x in range(cx - 9, cx + 9, 3): img[cy, x:x + 2, :3] = hx('#f0c247')
        return img, None
    return f


MODELS = {
    'workshop_bench': workshop, 'backpack_stand': backpack_stand,
    'bed': bed, 'medicine_cabinet': medicine_cabinet, 'first_aid_table': first_aid_table,
    'market_stall': market_stall, 'smith_stall': smith_stall, 'quest_board': quest_board, 'warehouse_stall': warehouse_stall,
    'price_board': price_board, 'ranking_podium': ranking_podium, 'departure_console': departure_console, 'gate_sign': gate_sign,
    'campfire_set': campfire_set, 'lamp_post': lamp_post, 'tavern_table': tavern_table, 'minecart_gold': minecart_ore,
    'minecart_copper': lambda: minecart_ore('#e07a3a'), 'training_dummy': training_dummy, 'guardian_statue': guardian_statue,
    'npc_engineer': lambda: npc('engineer'), 'npc_nurse': lambda: npc('nurse'), 'npc_bartender': lambda: npc('bartender'),
    'banner_blue': lambda: banner('#2f6fc4', 'backpack'), 'banner_red': lambda: banner('#c8343a', 'heart'),
    'banner_gold': lambda: banner('#e0a72a', 'coin'), 'banner_orange': lambda: banner('#e06a1e', 'pickaxe'),
    'banner_green': lambda: banner('#3f9a48', 'scroll'), 'banner_purple': lambda: banner('#7a3ab8', 'chest'),
    'barrel': lambda: barrel('b', 0, 0), 'crate_stack': lambda: crate('a', 0, 0, 14) + crate('b', 2, 0, 11, y=14) + crate('c', 14, 2, 12) + sack('s', -11, -3),
    'plant': lambda: plant('p', 0, 0, s=9),
}


# ---------------------------------------------------------------------------
# 場面を埋める家具（部屋らしく囲む・床を埋める）
# ---------------------------------------------------------------------------
def partition(color='#3f6fc4'):
    """木の仕切り壁（3 ブロック幅）：柱・梁・鏡板の枠、上に施設の色の帯。色は暗く低い彩度にして、主役より目立たせない。"""
    parts = [P('postL', (-25, 0, -2), (-21, 48, 2), log_wood()), P('postR', (21, 0, -2), (25, 48, 2), log_wood()),
             P('panel', (-21, 0, -1), (21, 44, 1), {'*': DARK_V, 'north': panel_paint('#4a3020')}, ao={'inner': 0.8}),
             P('beam', (-25, 44, -3), (25, 48, 3), DARK), P('band', (-21, 39, -2), (21, 42, -1), cloth(color, 'trim'), outline=False),
             P('skirt', (-21, 0, -2), (21, 4, -1), STONE_D)]
    return parts


def partition_pegboard():
    """工房の壁：穴あき板に掛けた工具の影絵（スパナ・のこぎり・ハンマー）と小さな棚。"""
    parts = [P('postL', (-25, 0, -2), (-21, 48, 2), log_wood()), P('postR', (21, 0, -2), (25, 48, 2), log_wood()),
             P('panel', (-21, 0, -1), (21, 44, 1), {'*': DARK_V, 'north': pegboard_paint()}),
             P('beam', (-25, 44, -3), (25, 48, 3), DARK), P('band', (-21, 39, -2), (21, 42, -1), cloth('#2f6fc4', 'trim'), outline=False),
             P('shelf', (-18, 20, -5), (18, 22, -1), OAK, ao={'bottom': 1})]
    for i, (x, h, col) in enumerate(((-14, 10, '#7a808a'), (-8, 7, '#c8343a'), (6, 12, '#7a808a'), (13, 8, '#2f6fc4'))):
        parts += [P('t%d' % i, (x, 26, -2), (x + 1, 26 + h, -1), solid('#6b4426')), P('th%d' % i, (x - 1, 26 + h - 2, -2), (x + 2, 26 + h + 1, -1), metal(col))]
    parts += [P('jar1', (-12, 22, -4), (-9, 26, -2), glass('#c8a040')), P('jar2', (-6, 22, -4), (-3, 25, -2), glass('#7a808a')),
              P('box1', (2, 22, -5), (8, 25, -1), metal('#c8343a', rivets=False)), P('coil', (10, 22, -4), (14, 24, -2), metal('#c06a34'))]
    return parts


def partition_curtain():
    """救護所の衝立：木の枠に、しわのある白と赤の布（真ん中に赤い十字）。"""
    parts = [P('postL', (-25, 0, -2), (-22, 44, 2), OAK_V), P('postR', (22, 0, -2), (25, 44, 2), OAK_V),
             P('rail', (-25, 42, -2), (25, 45, 2), OAK),
             P('cloth', (-21, 4, -1), (21, 41, 0), {'*': cloth('#ece6da'), 'north': compose(cloth('#ece6da'), white_red_cross())}),
             P('hem', (-21, 3, -1), (21, 5, 0), cloth('#c8343a')),
             P('footL', (-25, 0, -4), (-19, 2, 4), OAK), P('footR', (19, 0, -4), (25, 2, 4), OAK)]
    return parts


def white_red_cross():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); cy, cx = h // 2, w // 2
        img[cy - 6:cy + 6, cx - 2:cx + 2, :3] = hx('#c8343a'); img[cy - 6:cy + 6, cx - 2:cx + 2, 3] = 255
        img[cy - 2:cy + 2, cx - 6:cx + 6, :3] = hx('#c8343a'); img[cy - 2:cy + 2, cx - 6:cx + 6, 3] = 255
        return img, None
    return f


def bookshelf(accent='#7a3ab8'):
    parts = [P('sideL', (-16, 0, -6), (-14, 40, 6), OAK_V), P('sideR', (14, 0, -6), (16, 40, 6), OAK_V),
             P('back', (-14, 0, 4), (14, 40, 6), {'*': OAK_V, 'north': wood('#3e2618', along='v', board=3, nails=False)}, ao={'inner': 0.62}),
             P('crown', (-17, 40, -7), (17, 43, 7), OAK), P('crown_trim', (-16, 39, -8), (16, 40, -6), metal('#c8a040', rivets=False)),
             P('base', (-15, 0, -7), (15, 3, 5), DARK)]
    cols = ['#8a3a3a', '#3a5a8a', '#3a7a4a', accent, '#c8a040', '#5a3a2a', '#2a4a6a']
    k = 0
    for j, y in enumerate((3, 15, 27)):
        parts.append(P('shelf%d' % j, (-14, y + 11, -6), (14, y + 13, 4), OAK, ao={'bottom': 1}))
        x = -13
        while x < 12:
            if (k + j) % 7 == 3:                 # ところどころ巻物・横に寝た本
                parts.append(P('scroll%d' % k, (x, y, -4), (x + 5, y + 3, 2), {'*': paper(False), 'east': solid('#c8a040'), 'west': solid('#c8a040')}))
                x += 6
            else:
                h = 7 + (k * 3) % 4; wdt = 2 + (k % 2)
                parts += book('b%d' % k, x, y, -1, cols[k % len(cols)], w=wdt, h=h, d=7)
                x += wdt + (1 if k % 5 == 0 else 0)
            k += 1
    parts += candle('cdl', 10, 43, 0) + papers('pp', -6, 43, 0, 2)
    return parts


def rug(c1, c2):
    import numpy as np
    A, B = hx(c1), hx(c2)
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255; img[..., :3] = A * (0.92 + 0.1 * rng.random((h, w)))[..., None]
        img[1:3, :, :3] = B; img[-3:-1, :, :3] = B; img[:, 1:3, :3] = B; img[:, -3:-1, :3] = B
        cy, cx = h // 2, w // 2
        for k in range(min(h, w) // 3):
            for (y, x) in ((cy - k, cx), (cy + k, cx), (cy, cx - k), (cy, cx + k)):
                if 0 <= y < h and 0 <= x < w: img[y, x, :3] = B
        return img, None
    return [P('rug', (-24, 0, -16), (24, 0.5, 16), {'*': solid(c2), 'up': f}, outline=False),
            P('fringeA', (-24, 0, -17), (24, 0.3, -16), solid('#e8d8b0'), outline=False),
            P('fringeB', (-24, 0, 16), (24, 0.3, 17), solid('#e8d8b0'), outline=False)]


def stool():
    return [P('seat', (-4, 8, -4), (4, 10, 4), OAK)] + [P('l%d' % i, (sx * 3 - 1, 0, sz * 3 - 1), (sx * 3 + 1, 8, sz * 3 + 1), DARK_V)
                                                       for i, (sx, sz) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1)))]


def potion_crate():
    parts = [P('box', (-8, 0, -6), (8, 8, 6), compose(OAK, frame_paint('#5a3a24'))),
             P('straw', (-7, 8, -5), (7, 8.5, 5), solid('#d8c070', 0.15), outline=False)]
    k = 0
    for x in (-5, 0, 5):
        for z in (-2.5, 2.5):
            parts += bottle('p%d' % k, x, z, 8, ['#e0384a', '#3a7ae8', '#4ac25a'][k % 3], h=6); k += 1
    return parts


def sack_pile():
    return sack('a', -5, 0, s=9) + sack('b', 5, -1, s=8) + sack('c', 0, 6, s=8) + sack('d', 0, 1, y=9, s=7) + \
        [P('spill', (-9, 0, -9), (-1, 0.5, -3), nuggets('#e07a3a', '#6a5a40'), outline=False)]


def tool_rack():
    """壁に立てかける工具の台（ツルハシ・シャベル・つるはし用の柄）。"""
    parts = [P('base', (-14, 0, -4), (14, 3, 4), DARK), P('bar', (-14, 20, 1), (14, 22, 3), DARK)]
    for i, (x, col) in enumerate(((-10, '#a9afb8'), (-4, '#c06a34'), (2, '#a9afb8'), (8, '#f0c247'))):
        parts += [P('h%d' % i, (x - 0.75, 2, 0), (x + 0.75, 26, 1.5), solid('#6b4426'), rot=('z', 22.5 if i % 2 else -22.5, (x, 2, 0.75)))]
        parts += [P('hd%d' % i, (x - 4, 24, -0.5), (x + 4, 27, 2), metal(col), rot=('z', 22.5 if i % 2 else -22.5, (x, 2, 0.75)))]
    return parts


MODELS.update({
    'partition_blue': lambda: partition('#2f6fc4'), 'partition_red': lambda: partition('#c8343a'),
    'partition_green': lambda: partition('#3f9a48'), 'partition_purple': lambda: partition('#7a3ab8'),
    'partition_orange': lambda: partition('#e06a1e'),
    'partition_pegboard': partition_pegboard, 'partition_curtain': partition_curtain,
    'bookshelf': bookshelf, 'rug_red': lambda: rug('#8a2a30', '#e0b34a'), 'rug_blue': lambda: rug('#2a4a8a', '#d8c08a'),
    'rug_green': lambda: rug('#2f6a3a', '#e0c070'), 'stool': stool, 'potion_crate': potion_crate, 'sack_pile': sack_pile,
    'tool_rack': tool_rack,
})


# ---------------------------------------------------------------------------
# みんなで乗る出動トロッコ（2 両・4 人乗り）と乗り場
# ---------------------------------------------------------------------------
BRASS = metal('#c89a2a', rivets=False)
CUSHION = cloth('#9a2a30')


def hazard_paint():
    """ホームのふちの黄色と黒の縞（安全の帯）。"""
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255
        for y in range(h):
            for x in range(w):
                img[y, x, :3] = hx('#e8b82a') if ((x + y) // 3) % 2 == 0 else hx('#2a2420')
        return img, None
    return f


def wheel(p, x, z, out):
    """車輪：円盤・ハブ（金）・軸受け。out は外側の向き（−1 左、1 右）。"""
    x0, x1 = (x - 2, x) if out < 0 else (x, x + 2)
    hx0, hx1 = (x - 3, x - 2) if out < 0 else (x + 2, x + 3)
    return [P(p, (x0, 0, z - 4), (x1, 8, z + 4), IRON_D),
            P(p + '_rim', (x0, 1, z - 5), (x1, 7, z + 5), IRON_D),
            P(p + '_hub', (hx0, 3, z - 1), (hx1, 5, z + 1), BRASS)]


def car_body(p, z0, z1, front_h=16, back_h=16):
    """車体：台車・床・側板（鉄の帯が 1px 張り出す）・前後の板・上の縁の金の帯。"""
    parts = [P(p + 'chassis', (-13, 4, z0), (13, 8, z1), IRON_D, ao={'bottom': 2}),
             P(p + 'floor', (-12, 8, z0 + 2), (12, 10, z1 - 2), wood('#6a4428')),
             P(p + 'sideL', (-14, 8, z0), (-12, 20, z1), {'*': wood('#7a4c2a'), 'west': wood('#7a4c2a')}),
             P(p + 'sideR', (12, 8, z0), (14, 20, z1), {'*': wood('#7a4c2a'), 'east': wood('#7a4c2a')}),
             P(p + 'trimL', (-15, 20, z0), (-12, 22, z1), BRASS), P(p + 'trimR', (12, 20, z0), (15, 22, z1), BRASS),
             P(p + 'front', (-12, 8, z0), (12, 8 + front_h, z0 + 2), wood('#7a4c2a', along='h')),
             P(p + 'back', (-12, 8, z1 - 2), (12, 8 + back_h, z1), wood('#7a4c2a', along='h'))]
    for k, zz in enumerate(range(z0 + 4, z1 - 2, 12)):
        parts += [P(p + 'bandL%d' % k, (-15, 8, zz), (-14, 20, zz + 2), IRON), P(p + 'bandR%d' % k, (14, 8, zz), (15, 20, zz + 2), IRON)]
    parts += wheel(p + 'wFL', -14, z0 + 7, -1) + wheel(p + 'wFR', 14, z0 + 7, 1) + wheel(p + 'wBL', -14, z1 - 7, -1) + wheel(p + 'wBR', 14, z1 - 7, 1)
    return parts


def bench(p, z_front, z_back):
    """2 人がけの長椅子：座面（赤い座布団）・背もたれ（木の枠に座布団）・ひじかけ。"""
    return [P(p + 'seat', (-11, 10, z_front), (11, 13, z_back), {'*': wood('#5a3a24'), 'up': CUSHION}),
            P(p + 'cush', (-10, 13, z_front + 1), (10, 14, z_back - 1), CUSHION),
            P(p + 'backrest', (-11, 13, z_back), (11, 26, z_back + 2), {'*': wood('#5a3a24'), 'north': compose(wood('#5a3a24'), cushion_paint())}),
            P(p + 'backtop', (-12, 26, z_back - 1), (12, 28, z_back + 3), BRASS),
            P(p + 'armL', (-12, 13, z_front), (-10, 18, z_back), wood('#5a3a24')), P(p + 'armR', (10, 13, z_front), (12, 18, z_back), wood('#5a3a24'))]


def cushion_paint():
    import numpy as np
    def f(w, h, rng, face):
        from kit import shade
        img = np.zeros((h, w, 4)); c = hx('#9a2a30')
        img[2:h - 2, 2:w - 2, :3] = c; img[2:h - 2, 2:w - 2, 3] = 255
        img[2, 2:w - 2, :3] = shade(c, 1.2); img[h - 3, 2:w - 2, :3] = shade(c, 0.7)
        for x in range(4, w - 3, 5): img[h // 2, x, :3] = hx('#e8c04a')   # ボタン
        return img, None
    return f


def mine_train():
    """出動トロッコ（3 両・6 席）：先頭車（前照灯・鐘・排障器・ランクの結晶・隊長のレバー）＋ 中の車 ＋ 最後の車（荷台・旗・尾灯）。前 = -Z。"""
    parts = car_body('A', -46, -4, front_h=14, back_h=8) + car_body('B', 4, 46, front_h=8, back_h=8) + car_body('C', 54, 96, front_h=8, back_h=10)
    # ---- 先頭車の前 ----
    parts += [P('cow1', (-13, 0, -52), (13, 3, -46), IRON_D), P('cow2', (-11, 3, -50), (11, 6, -46), IRON_D),
              P('cow3', (-8, 6, -48), (8, 8, -46), IRON), P('buffer', (-14, 8, -48), (14, 12, -46), {'*': IRON_D, 'north': hazard_paint()}),
              # 前照灯は前の板の下に（座った人の目の高さより低くして、前が見えるように）
              P('lamp_house', (-6, 12, -51), (6, 21, -46), IRON_D), P('lamp_hood', (-7, 20, -53), (7, 22, -46), BRASS),
              P('lamp_lens', (-4, 13, -52), (4, 19, -51), glow('#ffe0a0', '#ffffff', core_size=0.6), outline=False),
              P('plate', (-10, 22, -47), (10, 27, -46), {'*': BRASS, 'north': icon_face('minecart', bg=metal('#5a3a24', rivets=False), frame='#c89a2a')}),
              # ランクの結晶は左前の角の柱の上（低く、横に寄せる）
              P('crystal_post', (-14, 20, -46), (-11, 30, -43), BRASS), P('crystal_base', (-15, 30, -47), (-10, 32, -42), IRON_D),
              P('crystal', (-14, 32, -46), (-11, 39, -43), glow('#b44af0', '#ffd8ff', core_size=0.4), outline=False),
              # 鐘は左（ホームの反対）の外側に張り出した腕から吊る（右はホームの屋根の柱とランクの台に当たる）
              P('bell_post', (-14, 20, -34), (-12, 40, -32), BRASS), P('bell_arm', (-20, 38, -34), (-12, 40, -32), BRASS),
              P('bell', (-21, 29, -36), (-15, 36, -30), metal('#e0b030', rivets=False)),
              P('bell_lip', (-22, 29, -37), (-14, 30, -29), metal('#e0b030', rivets=False)), P('clapper', (-19, 27, -34), (-17, 29, -32), IRON_D),
              # 隊長のレバー（前の右）
              P('lever_base', (6, 10, -42), (12, 14, -36), IRON_D), P('lever_gate', (7, 14, -41), (11, 15, -37), IRON),
              P('lever', (8, 14, -40), (10, 26, -38), IRON, rot=('x', -22.5, (9, 14, -39))),
              P('lever_knob', (7, 25, -44), (11, 29, -40), metal('#c8343a', rivets=False)),
              # 計器（光る針）
              P('gauge', (-12, 14, -44), (-6, 20, -42), {'*': BRASS, 'south': glow('#9ae0a0', '#ffffff', core_size=0.3)})]
    parts += bench('A_', -30, -22)
    parts += [P('A_rail', (-15, 26, -38), (-13, 28, -10), BRASS), P('A_railR', (13, 26, -38), (15, 28, -10), BRASS)]
    for i, zz in enumerate((-38, -12)):
        parts += [P('A_postL%d' % i, (-15, 20, zz), (-13, 28, zz + 2), BRASS), P('A_postR%d' % i, (13, 20, zz), (15, 28, zz + 2), BRASS)]
    parts += [P('A_crate', (-10, 10, -18), (-2, 16, -8), compose(OAK, frame_paint('#5a3a24'))),
              P('A_pole', (11, 20, -8), (13, 40, -6), IRON_D)] + lantern('A_lan', 12, 40, -7, s=5)
    # ---- つなぎ ----
    parts += [P('coupler', (-2, 5, -4), (2, 8, 4), IRON_D), P('coupler_pin', (-1, 8, -1), (1, 10, 1), BRASS)]
    # ---- 後ろの車 ----
    parts += bench('B_', 10, 18)
    parts += [P('B_rail', (-15, 26, 8), (-13, 28, 22), BRASS), P('B_railR', (13, 26, 8), (15, 28, 22), BRASS)]
    parts += crate('B_crate1', -6, 30, 10, y=10) + crate('B_crate2', 5, 32, 8, y=10) + sack('B_sack', -7, 38, y=10, s=7)
    parts += [P('B_pole', (11, 20, 40), (13, 40, 42), IRON_D)] + lantern('B_lan', 12, 40, 41, s=5)
    # ---- つなぎ（2 本目）----
    parts += [P('coupler2', (-2, 5, 46), (2, 8, 54), IRON_D), P('coupler2_pin', (-1, 8, 49), (1, 10, 51), BRASS)]
    # ---- 最後の車 ----
    parts += bench('C_', 60, 68)
    parts += [P('C_rail', (-15, 26, 58), (-13, 28, 72), BRASS), P('C_railR', (13, 26, 58), (15, 28, 72), BRASS)]
    parts += crate('C_crate1', -6, 80, 10, y=10) + sack('C_sack', 6, 80, y=10, s=7)
    parts += [P('C_pack', (2, 10, 87), (10, 22, 93), {'*': LEATHER, 'up': LEATHER_D}), P('C_packflap', (1, 18, 86), (11, 23, 94), LEATHER_D),
              P('C_rope', (-12, 20, 78), (12, 21, 79), solid('#b89a6a')),
              P('C_flagpole', (11, 20, 92), (13, 47, 94), DARK_V),     # ホームの日よけ（52px〜）の下に収まる高さ
              P('C_flag', (-7, 35, 92), (11, 45, 93), {'*': cloth('#e06a1e', 'trim'), 'north': compose(cloth('#e06a1e', 'trim'), icon_face('pickaxe')),
                                                         'south': compose(cloth('#e06a1e', 'trim'), icon_face('pickaxe'))}),
              P('C_taillamp', (-3, 12, 96), (3, 17, 97), glow('#e83a3a', '#ffb0a0', core_size=0.5), outline=False)]
    return parts


def boarding_platform():
    """乗り場（トロッコの横に沿う板張りのホーム。3 両 6 人が並べる広さ）：安全の縞・階段・手すり・屋根（日よけ）・吊りランタン・行き先の板・長椅子・荷物。
    ローカル：+X がレールの側。幅 3 ブロック、Z に沿って 11 ブロック。"""
    W, L = 24, 88
    parts = [P('deck', (-W, 6, -L), (W, 10, L), wood('#7a5030', along='v'), ao={'bottom': 2}),
             P('edge', (W - 2, 9, -L), (W, 10, L), hazard_paint())]
    for i, zz in enumerate(range(-L + 4, L, 16)):
        parts += [P('legA%d' % i, (-W + 2, 0, zz), (-W + 5, 6, zz + 3), DARK_V), P('legB%d' % i, (W - 5, 0, zz), (W - 2, 6, zz + 3), DARK_V)]
    for i in range(3):   # 階段（-Z の端・+Z の端の両方）
        parts.append(P('step%d' % i, (-W + 4, 0, -L - 12 + i * 4), (W - 8, 3 + i * 3, -L), wood('#7a5030')))
        parts.append(P('stepb%d' % i, (-W + 4, 0, L), (W - 8, 3 + i * 3, L + 12 - i * 4), wood('#7a5030')))
    for i, zz in enumerate(range(-L + 2, L, 12)):   # 後ろの手すり
        parts.append(P('rpost%d' % i, (-W, 10, zz), (-W + 2, 22, zz + 2), DARK_V))
    parts += [P('rtop', (-W - 1, 22, -L + 2), (-W + 3, 24, L - 2), DARK), P('rmid', (-W, 15, -L + 2), (-W + 1, 16, L - 2), DARK)]
    # 屋根：6 本の柱・梁・縞の日よけ・瓦
    for i, (xx, zz) in enumerate(((-W + 1, -L + 8), (-W + 1, -2), (-W + 1, L - 12), (W - 5, -L + 8), (W - 5, -2), (W - 5, L - 12))):
        parts.append(P('cpost%d' % i, (xx, 10, zz), (xx + 4, 58, zz + 4), log_wood()))
    parts += [P('cbeam', (-W - 2, 58, -L + 4), (W + 2, 61, L - 4), DARK),
              P('croof', (-W - 4, 61, -L + 2), (W + 4, 64, L - 2), {'*': tiles('#5a3a6a'), 'up': tiles('#5a3a6a')}),
              P('cawnL', (-W - 4, 55, -L + 2), (-W - 1, 61, L - 2), stripes('#e06a1e')), P('cawnR', (W + 1, 55, -L + 2), (W + 4, 61, L - 2), stripes('#e06a1e'))]
    for k, zz in enumerate(range(-L + 4, L - 4, 8)):
        parts.append(P('scal%d' % k, (W + 1, 52, zz + 2), (W + 4, 55, zz + 6), stripes('#e06a1e')))
    for k, zz in enumerate((-56, -16, 24, 64)):
        parts += lantern('lan%d' % k, 0, 48, zz, s=6) + [P('lan%d_ch' % k, (0, 54, zz), (1, 58, zz + 1), IRON_D)]
    # 行き先の板（屋根から吊る、真ん中）：トロッコのアイコンと★
    parts += [P('dboard', (-12, 40, -2), (12, 52, 0), {'*': DARK, 'north': compose(wood('#3a2416'), icon_face('minecart')),
                                                        'south': compose(wood('#3a2416'), icon_face('minecart'))}),
              P('dboard_ch1', (-10, 52, -1), (-9, 58, 0), IRON_D), P('dboard_ch2', (9, 52, -1), (10, 58, 0), IRON_D)]
    # 長椅子と荷物（待つ人の場所。後ろの手すり沿い）
    parts += [P('bseat', (-W + 2, 10, 30), (-W + 12, 15, 50), wood('#6a4428')), P('bback', (-W + 1, 15, 30), (-W + 3, 22, 50), wood('#6a4428'))]
    parts += sack('bag1', -W + 8, 60, y=10, s=7) + crate('box1', -W + 7, -70, 9, y=10) + mug('m1', -W + 9, 15, 40)
    parts += [P('pack', (-W + 3, 10, 66), (-W + 11, 22, 72), {'*': LEATHER, 'up': LEATHER_D}), P('packflap', (-W + 2, 18, 65), (-W + 12, 23, 73), LEATHER_D)]
    # 時刻表の貼り紙（後ろの手すりに）
    parts += [P('poster', (-W + 2, 16, -40), (-W + 3, 22, -30), {'*': paper(False), 'east': compose(paper(False), icon_face('scroll'))}, outline=False)]
    return parts


# ---------------------------------------------------------------------------
# 酒場（拠点の一角）
# ---------------------------------------------------------------------------
def bar_counter():
    """酒場のカウンター（4 ブロック幅）：前は羽目板と真鍮の足かけ、天板は濃い磨いた木。上にビールの注ぎ口・ジョッキ・瓶・灰皿のろうそく。前 = -Z。"""
    parts = [P('base', (-32, 0, -6), (32, 16, 6), {'*': wood('#4a2e1c', along='v'), 'north': compose(wood('#4a2e1c', along='v'), panel_paint('#5a3a24'))}, ao={'bottom': 2}),
             P('top', (-34, 16, -8), (34, 19, 7), {'*': DARK, 'up': wood('#2e1c12', board=6, nails=False)}),
             P('toprim', (-34, 15, -8.5), (34, 16, -7.5), metal('#c8a040', rivets=False)),
             P('rail', (-31, 3, -10), (31, 4, -9), metal('#c8a040', rivets=False))]
    for i, xx in enumerate(range(-28, 30, 14)):
        parts.append(P('railpost%d' % i, (xx - 0.5, 0, -10), (xx + 0.5, 4, -6), metal('#a88830', rivets=False)))
    # ビールの注ぎ口（真鍮の柱に 3 本の取っ手）
    parts += [P('tapbase', (-6, 19, -1), (6, 21, 3), metal('#c8a040', rivets=False)), P('tapcol', (-1, 21, 0), (1, 30, 2), metal('#c8a040', rivets=False)),
              P('tapbar', (-6, 28, 0), (6, 30, 2), metal('#c8a040', rivets=False))]
    for i, xx in enumerate((-4, 0, 4)):
        parts.append(P('tap%d' % i, (xx - 0.5, 30, 0.5), (xx + 0.5, 35, 1.5), solid(('#c8343a', '#2f5a8a', '#3f9a48')[i])))
    parts += mug('m1', -20, 19, -3) + mug('m2', -13, 19, -2, foam=False) + mug('m3', 16, 19, -3)
    for i, (xx, col) in enumerate(((22, '#3f9a48'), (25, '#8a3a2a'), (28, '#c8a040'))):
        parts += bottle('bt%d' % i, xx, 2, 19, col, h=8)
    parts += candle('cdl', -27, 19, 0)
    return parts


def bar_shelf():
    """酒場の奥の棚（4 ブロック幅、壁 = +Z）：3 段に色とりどりの瓶、下の段に小さな樽、上に看板の板。"""
    parts = [P('back', (-32, 0, 5), (32, 44, 8), {'*': wood('#3a2416', along='v'), 'north': wood('#3a2416', along='v', board=5)}, ao={'inner': 0.7}),
             P('sideL', (-33, 0, -2), (-31, 44, 8), DARK_V), P('sideR', (31, 0, -2), (33, 44, 8), DARK_V),
             P('crown', (-34, 44, -3), (34, 47, 8), DARK), P('base', (-32, 0, -2), (32, 3, 5), DARK)]
    cols = ['#3f9a48', '#8a3a2a', '#c8a040', '#2f5a8a', '#e06a1e', '#7a3ab8', '#d8dde4']
    k = 0
    for j, y in enumerate((14, 26, 38)):
        parts.append(P('shelf%d' % j, (-31, y - 2, -2), (31, y, 5), OAK, ao={'bottom': 1}))
        for xx in range(-28, 29, 5):
            if (k * 7 + j) % 9 == 4: k += 1; continue
            parts += bottle('b%d' % k, xx, 1, y, cols[(k * 3 + j) % len(cols)], h=6 + (k % 3))
            k += 1
    for i, xx in enumerate((-22, -8, 8, 22)):   # 下の段の小さな樽
        parts += [P('keg%d' % i, (xx - 5, 3, -1), (xx + 5, 11, 5), {'side': barrel_side(), 'up': OAK, 'down': OAK}),
                  P('keg%d_tap' % i, (xx - 1, 6, -2), (xx + 1, 8, -1), metal('#c8a040', rivets=False))]
    return parts


def bar_sign():
    """酒場の吊り看板（ジョッキの絵）。原点は看板の上の鎖の付け根。"""
    face = compose(wood('#5a3a24'), icon_face('mug', scale=1))
    return [P('board', (-14, -26, -1.5), (14, -6, 1.5), {'*': DARK, 'north': face, 'south': face}),
            P('trim', (-15, -7, -2), (15, -5, 2), metal('#c8a040', rivets=False)),
            P('chainL', (-11, -5, -0.5), (-10, 0, 0.5), IRON_D), P('chainR', (10, -5, -0.5), (11, 0, 0.5), IRON_D)]


def bar_table():
    """酒場の丸テーブル（立ち飲み・樽を天板に）：樽の脚、丸い天板、ジョッキとトランプ。"""
    parts = [P('keg', (-6, 0, -6), (6, 14, 6), {'side': barrel_side(), 'up': OAK, 'down': OAK}),
             P('top', (-10, 14, -10), (10, 16, 10), {'*': DARK, 'up': wood('#4a2e1c', board=5, nails=False)})]
    parts += mug('m1', -5, 16, -3) + mug('m2', 4, 16, 3)
    parts += [P('cards', (-2, 16, -6), (3, 16.5, -2), solid('#ece6da')), P('cards2', (1, 16, 1), (5, 16.5, 4), solid('#c8343a'))]
    return parts


MODELS.update({'bar_counter': bar_counter, 'bar_shelf': bar_shelf, 'bar_sign': bar_sign, 'bar_table': bar_table})


def wall_sign(icon, col='#5a3a24'):
    """店の吊り看板（壁 = +Z。壁から鉄の腕を突き出し、板を 2 本の鎖で吊る。板は通りから見えるよう ±X を向く）。"""
    face = compose(wood(col), icon_face(icon, scale=1))
    return [P('plate', (-3, 20, 14), (3, 30, 16), IRON_D),
            P('arm', (-1, 28, -8), (1, 30, 16), IRON_D), P('brace', (-1, 22, 6), (1, 24, 14), IRON_D, rot=('x', 45, (0, 23, 10))),
            P('scroll_end', (-1.5, 27, -10), (1.5, 30, -7), metal('#c8a040', rivets=False)),
            P('chainA', (-0.5, 22, -6), (0.5, 28, -5), IRON_D), P('chainB', (-0.5, 22, 5), (0.5, 28, 6), IRON_D),
            P('board', (-1.5, 6, -8), (1.5, 22, 8), {'*': DARK, 'east': face, 'west': face}),
            P('trim', (-2, 21, -9), (2, 23, 9), metal('#c8a040', rivets=False))]


def bunting():
    """広場の上に渡す旗飾り（X に沿って 8 ブロック）：たるんだ綱に三角の旗（色とりどり）と小さなランタン。"""
    import math
    parts = []
    cols = ['#c8343a', '#e0a72a', '#2f6fc4', '#3f9a48', '#7a3ab8', '#e06a1e']
    n = 16
    for i in range(n):
        x0 = -64 + i * 8; x1 = x0 + 8
        sag0 = -10 * math.sin(math.pi * i / n); sag1 = -10 * math.sin(math.pi * (i + 1) / n)
        y = (sag0 + sag1) / 2
        parts.append(P('rope%d' % i, (x0, y - 0.5, -0.5), (x1, y + 0.5, 0.5), solid('#6a4a2a'), outline=False))
        if i % 2 == 0:
            c = cols[(i // 2) % len(cols)]
            parts += [P('flag%d' % i, (x0 + 1, y - 5, -0.3), (x0 + 7, y - 0.5, 0.3), cloth(c), outline=False),
                      P('flagtip%d' % i, (x0 + 3, y - 8, -0.3), (x0 + 5, y - 5, 0.3), cloth(c), outline=False)]
        elif i % 4 == 1:
            parts += lantern('lan%d' % i, x0 + 4, y - 7, 0, s=4)
    return parts


MODELS.update({'wall_sign_' + ic: (lambda ic=ic: wall_sign(ic)) for ic in ('pickaxe', 'coin', 'chest', 'heart', 'scroll', 'backpack', 'mug', 'crown')})
MODELS['bunting'] = bunting


def toy_mug():
    """手で持つジョッキ（原点は底の真ん中）。泡は Unity 側で別の物にする（飲むと消える）。"""
    return mug('m', 0, 0, 0, foam=False)


def toy_dart():
    """ダーツの矢（先 = -Z、原点は重心）。"""
    return [P('tip', (-0.4, -0.4, -6), (0.4, 0.4, -3), IRON), P('barrel', (-0.8, -0.8, -3), (0.8, 0.8, 1), metal('#c8a040', rivets=False)),
            P('shaft', (-0.4, -0.4, 1), (0.4, 0.4, 4), solid('#2a2a30')),
            P('flightA', (-2.5, -0.2, 3), (2.5, 0.2, 6), solid('#c8343a'), outline=False),
            P('flightB', (-0.2, -2.5, 3), (0.2, 2.5, 6), solid('#c8343a'), outline=False)]


def dartboard_paint():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255
        cx, cy = (w - 1) / 2, (h - 1) / 2
        for y in range(h):
            for x in range(w):
                r = np.hypot(x - cx, y - cy) / (w / 2)
                a = int((np.degrees(np.arctan2(y - cy, x - cx)) + 360 + 9) // 18) % 2
                if r < 0.1: c = '#c8343a'
                elif r < 0.2: c = '#3f9a48'
                elif r > 0.95: c = '#1e1a18'
                elif 0.55 < r < 0.62 or 0.88 < r < 0.95: c = ('#c8343a', '#3f9a48')[a]
                else: c = ('#1e1a18', '#e8dcc0')[a]
                img[y, x, :3] = hx(c)
        return img, None
    return f


def dartboard():
    """ダーツの的（壁 = +Z、面は -Z を向く）。直径 1 ブロック。中心は原点の高さ 0。"""
    return [P('back', (-9, -9, 6), (9, 9, 8), DARK),
            P('board', (-8, -8, 4), (8, 8, 6), {'*': solid('#1e1a18'), 'north': dartboard_paint()}),
            P('wire', (-8.5, -8.5, 3.8), (8.5, -8, 6), metal('#c8a040', rivets=False))]


def jukebox():
    """ジュークボックス（壁 = +Z、前 = -Z）：木の箱に光る丸窓、レコードの山、真鍮のつまみと格子。"""
    glowf = glow('#ffb04a', '#fff2c0', core_size=0.5)
    parts = [P('body', (-9, 0, -6), (9, 26, 6), {'*': wood('#5a3420', along='v'), 'north': compose(wood('#5a3420', along='v'), panel_paint('#6a4028'))}, ao={'bottom': 2}),
             P('arch', (-8, 26, -5), (8, 32, 5), {'*': wood('#5a3420')}),
             P('window', (-6, 16, -6.5), (6, 28, -6), glowf, outline=False),
             P('grille', (-6, 4, -6.5), (6, 12, -6), metal('#c8a040')),
             P('knobL', (-5, 13, -7), (-3, 15, -6), metal('#c8a040', rivets=False)), P('knobR', (3, 13, -7), (5, 15, -6), metal('#c8a040', rivets=False)),
             P('trimL', (-9.5, 0, -6.5), (-8, 30, 6.5), metal('#c8a040', rivets=False)), P('trimR', (8, 0, -6.5), (9.5, 30, 6.5), metal('#c8a040', rivets=False))]
    for i in range(4):
        parts.append(P('rec%d' % i, (-4, 18 + i * 2.2, -5.5), (4, 18.6 + i * 2.2, 2), solid('#1a1a1e')))
    return parts


MODELS.update({'toy_mug': toy_mug, 'toy_dart': toy_dart, 'dartboard': dartboard, 'jukebox': jukebox})


def gate_arm():
    """ホームの入口の遮断の棒（赤白の縞）。蝶番が原点、+X へ伸びる。動かすので別のモデル。"""
    return [P('arm', (0, -1, -1), (40, 1, 1), stripes('#c8343a', width=6)), P('arm_tip', (38, -2, -2), (42, 2, 2), metal('#e8e0d0', rivets=False)),
            P('hinge', (-2, -2, -2), (2, 2, 2), BRASS)]


def gate_post():
    return [P('post', (-3, 0, -3), (3, 18, 3), {'*': IRON_D, 'north': hazard_paint()}), P('cap', (-4, 18, -4), (4, 20, 4), BRASS),
            P('foot', (-5, 0, -5), (5, 2, 5), STONE_D)]


def signal_post():
    """出発の信号：柱・3 つのランプの箱（消えたレンズ）・ひさし。点いたランプは signal_lamp_* を重ねて切り替える。"""
    parts = [P('pole', (-1, 0, -1), (1, 52, 1), IRON_D), P('foot', (-4, 0, -4), (4, 3, 4), STONE_D),
             P('box', (-4, 30, -3), (4, 54, 3), IRON_D), P('cap', (-5, 54, -4), (5, 56, 4), BRASS)]
    for i, (y, col) in enumerate(((47, '#5a1a1a'), (39, '#5a4a14'), (31, '#1a4a22'))):
        parts += [P('lens%d' % i, (-2, y, -4), (2, y + 5, -3), solid(col)), P('hood%d' % i, (-3, y + 5, -6), (3, y + 6, -3), IRON_D)]
    return parts


def signal_lamp(col):
    return [P('lit', (-2, 0, -0.5), (2, 5, 0.5), glow(col, '#ffffff', core_size=0.7), outline=False)]


def ride_tunnel():
    """走って抜ける坑道の 1 区切り（2 ブロック）：岩の壁・木の枠（柱と梁）・枕木とレール・ところどころランタン。
    幅は出動口と同じ 9 ブロック。原点は床の中心、-Z へ続ける。"""
    W, Hh, L = 72, 112, 32
    rock = stone('#5a5650'); rock_d = stone('#46433e', moss=True)
    parts = [P('floor', (-W, -2, -L / 2), (W, 0, L / 2), stone('#4a4640')),
             P('wallL', (-W - 8, 0, -L / 2), (-W, Hh, L / 2), rock), P('wallR', (W, 0, -L / 2), (W + 8, Hh, L / 2), rock),
             P('ceil', (-W - 8, Hh, -L / 2), (W + 8, Hh + 8, L / 2), rock_d)]
    parts += [P('postL', (-W, 0, -2), (-W + 6, Hh - 6, 4), log_wood()), P('postR', (W - 6, 0, -2), (W, Hh - 6, 4), log_wood()),
              P('beam', (-W, Hh - 8, -2), (W, Hh - 2, 4), log_wood())]
    for k, zz in enumerate(range(-14, 16, 8)):   # 枕木
        parts += [P('tie%d' % k, (-56, 0, zz), (-24, 2, zz + 3), wood('#5a3a24')), P('tie2_%d' % k, (8, 0, zz), (40, 2, zz + 3), wood('#5a3a24'))]
    for i, xx in enumerate((-50, -32, 14, 32)):
        parts.append(P('rail%d' % i, (xx, 2, -L / 2), (xx + 2, 4, L / 2), metal('#9aa0a8', rivets=False)))
    parts += lantern('lan', -W + 9, 70, 0, s=6) + [P('lan_hook', (-W, 77, -1), (-W + 9, 78, 1), IRON_D)]
    return parts


MODELS.update({
    'mine_train': mine_train, 'boarding_platform': boarding_platform, 'gate_arm': gate_arm, 'gate_post': gate_post,
    'signal_post': signal_post, 'signal_lamp_red': lambda: signal_lamp('#ff3a3a'), 'signal_lamp_yellow': lambda: signal_lamp('#ffc83a'),
    'signal_lamp_green': lambda: signal_lamp('#4aff6a'), 'ride_tunnel': ride_tunnel,
})


def gate_arm_up():
    """遮断の棒が上がった形（乗り込み中）。確認画像用。Unity では gate_arm を回して動かす。"""
    return [P('arm', (-1, 0, -1), (1, 40, 1), stripes('#c8343a', width=6, along='h')), P('arm_tip', (-2, 38, -2), (2, 42, 2), metal('#e8e0d0', rivets=False)),
            P('hinge', (-2, -2, -2), (2, 2, 2), BRASS)]


def rank_selector():
    """出動ランクの台（乗り場に置く小さい版）：★1〜★5 の結晶（光るのは芯だけ）と★の点。触るとランクを選ぶ。"""
    cols = ['#c8ccd2', '#5cc25a', '#4f8ee6', '#b44af0', '#ff9a2a']
    parts = [P('base', (-15, 0, -5), (15, 8, 5), {'*': STONE_B, 'north': STONE_B}), P('top', (-16, 8, -6), (16, 10, 6), stone('#9aa0a8')),
             P('plate', (-12, 2, -6), (12, 6, -5), BRASS)]
    for i, c in enumerate(cols):
        x = -12 + i * 6
        parts += [P('ped%d' % i, (x - 2, 10, -2), (x + 2, 12 + i, 2), STONE_D),
                  P('gem%d' % i, (x - 2, 12 + i, -2), (x + 2, 17 + i, 2), glow(c, '#ffffff', core_size=0.45), rot=('y', 45, (x, 0, 0)), outline=False)]
        for s_ in range(i + 1):
            parts.append(P('star%d_%d' % (i, s_), (x - 2 + s_, 3, -7), (x - 1 + s_, 4, -6), glow('#ffe07a', '#ffffff', core_size=0.9), outline=False))
    return parts


MODELS.update({'gate_arm_up': gate_arm_up, 'rank_selector': rank_selector})


# ---------------------------------------------------------------------------
# ツルハシ 12 段階（手に持つ道具。持つ所の下が原点、柄は +Y、頭は上で X に伸びる）
# 見本の雰囲気（オーナーの参考）：片側へ長く段になって細るとがった先・反対側の幅広い刃と明るい刃先・
# 頭の付け根に巻いた革ひも・柄の握りの巻き・金属の輪・柄頭。形は写さず、段階ごとに専用に作る。
# ---------------------------------------------------------------------------
def wrap_paint(c1, c2):
    """巻いた革ひも・布：斜めの帯。"""
    import numpy as np
    A, B = hx(c1), hx(c2)
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255
        for y in range(h):
            for x in range(w):
                img[y, x, :3] = A if ((x + y) // 2) % 2 == 0 else B
        return img, None
    return f


def spiral_paint(base, groove):
    """ドリルの刃のらせん：斜めの溝。"""
    import numpy as np
    A, B = hx(base), hx(groove)
    def f(w, h, rng, face):
        from kit import shade
        img = np.zeros((h, w, 4)); img[..., 3] = 255; img[..., :3] = A
        for y in range(h):
            for x in range(w):
                if (x + 2 * y) % 5 == 0: img[y, x, :3] = B
                elif (x + 2 * y) % 5 == 1: img[y, x, :3] = shade(A, 1.25)
        return img, None
    return f


PICK_MAT = {   # 頭の金属・刃先の明るい色・差し色（巻き）
    0: ('#6a6872', '#b8b6c0', '#8a6a44'),   # 木（頭は火打ち石）
    1: ('#b8662f', '#f2a878', '#6a4426'),   # 銅
    2: ('#7e848e', '#e6eaee', '#5a3a24'),   # 鉄
    3: ('#d4a030', '#fff0a8', '#7a2a2a'),   # 金
    4: ('#6a7078', '#a8f0ff', '#2a3a5a'),   # ダイヤ（鉄の頭にダイヤの刃）
}


def pickaxe(tier):
    reinforced = 5 <= tier <= 8
    base = tier if tier < 5 else tier - 4 if reinforced else 4
    head, edge, accent = PICK_MAT[base]
    HM, EM = metal(head, rivets=False), metal(edge, rivets=False)
    handle_wood = wood('#7a5230' if tier else '#9a7044', along='v', board=2, nails=False)
    # 頭を大きく、柄は細く長く（見本の比率：頭の幅 ≒ 柄の長さの 9 割）
    parts = [P('pommel', (-3, -3, -3), (3, 2, 3), {'*': metal('#3a3a42', rivets=False), 'down': solid('#1a1a20')}),
             P('pommel_dot', (-2, -4, -2), (2, -3, 2), solid('#1a1a20')),
             P('handle', (-2, 2, -2), (2, 50, 2), handle_wood),
             P('grip', (-3, 3, -3), (3, 17, 3), wrap_paint('#8a6a44', '#5a4028') if tier == 0 else wrap_paint('#b8aa98', '#6a5440')),
             P('grip_end', (-3, 17, -3), (3, 19, 3), wrap_paint(accent, '#2a1a10')),
             P('ring', (-3, 26, -3), (3, 28, 3), metal('#5a5e68', rivets=False)),
             P('nub', (-5, 30, -1), (-2, 33, 1), metal('#5a5e68', rivets=False)),            # 柄の横の小さな突起（見本の雰囲気）
             # 頭の付け根（ソケット）と巻いた革ひも：斜めに 2 本
             P('socket', (-5, 46, -4), (6, 60, 4), metal('#4a4e56', rivets=False)),
             P('lash', (-6, 48, -5), (7, 51, 5), wrap_paint(accent, '#2a1a10'), rot=('z', -22.5, (0, 50, 0))),
             P('lash_b', (-6, 54, -5), (7, 57, 5), wrap_paint(accent, '#2a1a10'), rot=('z', -22.5, (0, 56, 0))),
             # 片側（-X）へ長く、段になって細る先。上の縁は平ら、下が細っていく（見本の長い先）
             P('spike1', (-22, 50, -3), (-5, 60, 3), HM),
             P('spike2', (-38, 52, -3), (-22, 60, 3), HM),
             P('spike3', (-50, 54, -2), (-38, 60, 2), HM),
             P('spike_tip', (-58, 56, -2), (-50, 60, 2), EM),
             P('spike_ridge', (-50, 60, -1), (-6, 61, 1), EM),                                  # 上の稜線の光
             # 反対側（+X）は幅広い刃が下へ垂れ、明るい刃先
             P('blade', (6, 44, -2), (18, 60, 2), HM),
             P('blade_low', (12, 34, -2), (20, 44, 2), HM),
             P('blade_low2', (15, 28, -2), (22, 34, 2), HM),
             P('edge', (20, 28, -1), (23, 46, 1), EM),
             P('edge_tip', (18, 24, -1), (23, 28, 1), EM)]
    if tier == 0:   # 木のツルハシ：石を縄でしばった粗い作り
        parts += [P('twine', (-8, 51, -4), (-5, 59, 4), wrap_paint('#b89a6a', '#8a6a44'))]
    if base == 4:   # ダイヤ：付け根にはめた宝石
        parts += [P('gem', (-2, 52, -5), (2, 56, -4), glass('#7fe0f5'), outline=False)]
    if reinforced:  # 強化：背の金の板・二重の巻き・鋲・刃の光る筋（芯だけ）・柄の金属の補強
        trim = metal('#c89a2a', rivets=False)
        rune = {1: '#ff9a4a', 2: '#9ad0ff', 3: '#fff07a', 4: '#7fe0f5'}[base]
        parts += [P('backplate', (-38, 61, -3), (-6, 63, 3), trim), P('underplate', (-24, 48, -3), (-6, 50, 3), trim),
                  P('lash2', (-6, 52, -5), (6, 55, 5), wrap_paint(accent, '#c89a2a')),
                  P('stud1', (-3, 56, -5), (-1, 58, -4), trim), P('stud2', (1, 56, -5), (3, 58, -4), trim),
                  P('rune', (8, 50, -3), (18, 51, -2), glow(rune, '#ffffff', core_size=0.8), outline=False),
                  P('splint', (-3, 24, -3), (3, 40, -2), trim), P('splint2', (-3, 24, 2), (3, 40, 3), trim),
                  P('crest', (-4, 60, -2), (4, 66, 2), trim)]
    return parts


DRILL_MAT = {9: ('#7e848e', '#c8ccd2'), 10: ('#d4a030', '#fff0a8'), 11: ('#5a8aa0', '#a8f0ff')}


def drill(tier):
    """ドリル（鉄・金・ダイヤ）：握り・引き金・本体（通気の穴）・後ろの燃料の缶・横の取っ手・段になって細るらせんの刃。"""
    body, bit = DRILL_MAT[tier]
    B, BIT = metal(body), spiral_paint(bit, '#3a3a42')
    parts = [P('grip', (-3, 0, -3), (3, 22, 3), wrap_paint('#3a2a1e', '#1e140c')),
             P('pommel', (-4, -3, -4), (4, 0, 4), metal('#3a3a42', rivets=False)),
             P('trigger', (-1, 18, -5), (1, 22, -3), metal('#c8343a', rivets=False)),
             P('body', (-7, 22, -7), (7, 40, 7), {'*': B, 'north': compose(B, vent_paint())}),
             P('collar', (-8, 38, -8), (8, 42, 8), metal('#3a3a42', rivets=False)),
             P('tank', (7, 24, -4), (13, 38, 4), metal('#c8343a')), P('tank_cap', (8, 38, -2), (12, 40, 2), metal('#c89a2a', rivets=False)),
             P('hose', (5, 30, -1), (7, 34, 1), solid('#2a2a2a')),
             P('side_bar', (-14, 30, -1), (-7, 32, 1), metal('#3a3a42', rivets=False)), P('side_grip', (-17, 24, -2), (-13, 34, 2), wrap_paint('#3a2a1e', '#1e140c')),
             P('bit1', (-5, 42, -5), (5, 48, 5), BIT), P('bit2', (-4, 48, -4), (4, 55, 4), BIT), P('bit3', (-3, 55, -3), (3, 62, 3), BIT),
             P('bit4', (-2, 62, -2), (2, 68, 2), BIT), P('bit_tip', (-1, 68, -1), (1, 73, 1), metal(bit, rivets=False)),
             P('lamp', (-2, 34, -8), (2, 38, -7), glow('#fff2b0', '#ffffff', core_size=0.5), outline=False)]
    if tier == 11:
        parts += [P('gem', (-2, 26, -8), (2, 30, -7), glass('#7fe0f5'), outline=False),
                  P('rune', (-6, 41, -8), (6, 42, -7), glow('#7fe0f5', '#ffffff', core_size=0.8), outline=False)]
    return parts


def vent_paint():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4))
        for y in range(2, h - 2, 3):
            img[y, 2:w - 2, :3] = hx('#1e1e24'); img[y, 2:w - 2, 3] = 255
        return img, None
    return f


def laser():
    """採掘レーザー（重い光線銃の形）：+Y が前、+Z が下（手に持つと握りが下へ）。
    紺鉄の機関部・後ろの床尾・上の持ち手と照準・横に高活性鉱石の燃料の筒（ピンクに光る）・橙の表示灯と配線・
    通気の溝と橙の光の筋がある長い銃身の覆い・前の握り・先の焦点とレンズ。"""
    DK, MD, LT = metal('#2c323e'), metal('#454e5e', rivets=False), metal('#6a7486', rivets=False)
    BLK = metal('#1a1c22', rivets=False)
    OR = glow('#ff7a2a', '#ffd0a0', core_size=0.6)
    PK = glow('#ff5ad8', '#ffe0f8', core_size=0.6)
    parts = [
        # 握り・引き金
        P('grip', (-2, -1, 0), (2, 4, 13), wrap_paint('#22242a', '#101114')),
        P('grip_cap', (-2.5, -1.5, 13), (2.5, 4.5, 14.5), BLK),
        P('trigger', (-0.5, 5, 1), (0.5, 7, 4), metal('#ff7a2a', rivets=False)),
        P('guard', (-1, 4, 4), (1, 10, 5), BLK),
        # 機関部
        P('receiver', (-5, -12, -9), (5, 22, 0), {'*': DK, 'north': compose(DK, vent_paint())}),
        P('rail_top', (-3, -10, -11), (3, 20, -9), MD),
        P('side_plate', (5, -6, -7), (6, 12, -1), LT),
        # 床尾
        P('stock', (-3.5, -28, -7), (3.5, -12, -2), DK),
        P('stock_low', (-3, -26, -2), (3, -16, 2), MD),
        P('butt', (-4, -31, -8), (4, -28, 3), BLK),
        # 上の持ち手・照準
        P('handle_post_a', (-1, -6, -16), (1, -4, -11), BLK), P('handle_post_b', (-1, 10, -16), (1, 12, -11), BLK),
        P('handle_bar', (-1.5, -6, -18), (1.5, 12, -16), MD),
        P('sight', (-2, 14, -15), (2, 19, -11), DK), P('sight_lens', (-1, 19, -14), (1, 19.5, -12), OR, outline=False),
        # 燃料の筒（高活性鉱石）× 3、右の横
        P('cell1', (6, -8, -8), (10, -3, -3), PK, outline=False), P('cell2', (6, -1, -8), (10, 4, -3), PK, outline=False), P('cell3', (6, 6, -8), (10, 11, -3), PK, outline=False),
        P('cell_frame_a', (6, -9, -9), (10.5, -8, -2), BLK), P('cell_frame_b', (6, -3, -9), (10.5, -1, -2), BLK),
        P('cell_frame_c', (6, 4, -9), (10.5, 6, -2), BLK), P('cell_frame_d', (6, 11, -9), (10.5, 12, -2), BLK),
        # 表示灯（上の橙）と配線
        P('lamp1', (-4, 0, -9.6), (-2, 2, -9), OR, outline=False), P('lamp2', (-1, 0, -9.6), (1, 2, -9), OR, outline=False), P('lamp3', (2, 0, -9.6), (4, 2, -9), OR, outline=False),
        P('cable1', (5, 12, -2), (6.5, 26, -1), solid('#d89a2a')), P('cable2', (-6.5, 12, -2), (-5, 26, -1), solid('#c8343a')),
        P('coil', (-3, -8, -12), (3, -2, -9), {'*': spiral_paint('#ff7a2a', '#2a2a30')}),
        # 左にも燃料の筒（持つと見える側）
        P('cellL1', (-10, -8, -8), (-6, -3, -3), PK, outline=False), P('cellL2', (-10, -1, -8), (-6, 4, -3), PK, outline=False), P('cellL3', (-10, 6, -8), (-6, 11, -3), PK, outline=False),
        P('cellL_frame_a', (-10.5, -9, -9), (-6, -8, -2), BLK), P('cellL_frame_b', (-10.5, -3, -9), (-6, -1, -2), BLK),
        P('cellL_frame_c', (-10.5, 4, -9), (-6, 6, -2), BLK), P('cellL_frame_d', (-10.5, 11, -9), (-6, 12, -2), BLK),
        # 銃身の覆い（通気の溝と橙の光の筋）
        P('shroud', (-4.5, 22, -8), (4.5, 62, -1), {'*': LT, 'north': compose(LT, vent_paint()), 'south': compose(LT, vent_paint())}),
        P('shroud_top', (-3, 22, -10), (3, 58, -8), MD),
        P('glow_strip_R', (4.5, 26, -5), (5, 56, -4), OR, outline=False), P('glow_strip_L', (-5, 26, -5), (-4.5, 56, -4), OR, outline=False),
        P('vent_block', (-3.5, 50, -1), (3.5, 60, 1), DK),
        # 前の握り
        P('fore_grip', (-1.5, 34, -1), (1.5, 38, 9), wrap_paint('#22242a', '#101114')),
        # 銃口：中の銃身・焦点の輪・レンズ
        P('barrel', (-2, 62, -6), (2, 74, -3), BLK),
        P('muzzle_ring', (-3.5, 70, -7.5), (3.5, 73, -1.5), MD),
        P('focus', (-3, 74, -7), (3, 76, -2), metal('#c89a2a', rivets=False)),
        P('lens', (-1.5, 76, -5.5), (1.5, 77, -3.5), PK, outline=False),
    ]
    return parts


for _t in range(12):
    MODELS['pickaxe_%d' % _t] = (lambda t=_t: pickaxe(t) if t < 9 else drill(t))
MODELS['pickaxe_12'] = laser


# ---------------------------------------------------------------------------
# 鉱山の中の小物（生成物と層の雰囲気）。前 = -Z、床の中心が原点（天井から下がる物は天井の中心が原点で -Y へ）
# ---------------------------------------------------------------------------
def mine_support():
    """坑道の支え（3 ブロック幅）：左右の柱・梁・梁の下の楔・柱の根元の石・吊るした小さなランプの鎖。"""
    parts = [P('postL', (-24, 0, -3), (-18, 44, 3), log_wood(), ao={'bottom': 3}), P('postR', (18, 0, -3), (24, 44, 3), log_wood(), ao={'bottom': 3}),
             P('beam', (-26, 44, -4), (26, 50, 4), log_wood()),
             P('wedgeL', (-18, 40, -2), (-14, 44, 2), DARK), P('wedgeR', (14, 40, -2), (18, 44, 2), DARK),
             P('rockL', (-26, 0, -4), (-17, 4, 4), stone('#6a6670')), P('rockR', (17, 0, -4), (26, 4, 4), stone('#6a6670')),
             P('nail1', (-20, 46, -5), (-18, 48, -4), IRON_D), P('nail2', (18, 46, -5), (20, 48, -4), IRON_D)]
    return parts


def wall_lantern():
    """壁のランタン（壁に打った腕木から吊る。壁 = +Z 側）。"""
    parts = [P('plate', (-3, 30, 6), (3, 38, 8), IRON_D), P('arm', (-1, 35, -2), (1, 37, 7), IRON_D), P('hook', (-1, 31, -2), (1, 35, -1), IRON_D)]
    parts += lantern('lan', 0, 23, -1, s=6)
    return parts


def loot_chest(trim='#d9a42a'):
    """宝箱：板の箱・金の枠と帯・錠前（光る鍵穴）・少し開いたふたの隙間から金色の光。"""
    T = metal(trim, rivets=False)
    parts = [P('box', (-8, 0, -6), (8, 9, 6), {'*': wood('#6a3e22'), 'north': wood('#6a3e22')}, ao={'bottom': 1}),
             P('lid', (-8, 10, -6), (8, 15, 6), {'*': wood('#6a3e22'), 'up': wood('#6a3e22')}),
             P('glowgap', (-7, 9, -5), (7, 10, 5), glow('#ffd24a', '#fff6c0', core_size=0.9), outline=False),
             P('bandL', (-6, 0, -7), (-4, 15, 7), T), P('bandR', (4, 0, -7), (6, 15, 7), T),
             P('rimF', (-9, 8, -7), (9, 10, -6), T), P('lock', (-2, 6, -8), (2, 11, -6), T),
             P('keyhole', (-1, 7, -9), (1, 9, -8), glow('#ffd24a', '#ffffff', core_size=0.8), outline=False)]
    parts += [P('coin%d' % i, (x, 0, z), (x + 2, 1, z + 2), metal('#f0c247', rivets=False)) for i, (x, z) in enumerate(((-12, -8), (10, -10), (-4, -12)))]
    return parts


def glow_mushroom(big=True):
    """光るキノコ：太い柄・ひだ・笠（光る斑点は芯だけ）。big は 2 ブロック超え。"""
    if big:
        stem = [P('stem', (-4, 0, -4), (4, 26, 4), {'*': solid('#d8d2c0'), 'up': solid('#c8c2b0')}, ao={'bottom': 3}),
                P('ring', (-5, 18, -5), (5, 20, 5), solid('#e8e2d0'))]
        cap = [P('cap', (-16, 26, -16), (16, 32, 16), {'*': spots_paint('#2a7ab8', '#9af0ff'), 'down': gills_paint()}),
               P('cap2', (-11, 32, -11), (11, 36, 11), spots_paint('#2a7ab8', '#9af0ff')),
               P('cap3', (-5, 36, -5), (5, 38, 5), spots_paint('#2a7ab8', '#9af0ff'))]
        return stem + cap
    parts = []
    for i, (x, z, h, r) in enumerate(((0, 0, 8, 4), (-6, 4, 5, 3), (5, -4, 6, 3), (4, 6, 4, 2))):
        parts += [P('s%d' % i, (x - 1, 0, z - 1), (x + 1, h, z + 1), solid('#d8d2c0')),
                  P('c%d' % i, (x - r, h, z - r), (x + r, h + 2, z + r), spots_paint('#2a9ab8', '#b0ffff'))]
    return parts


def spots_paint(base, spot):
    import numpy as np
    B, S = hx(base), hx(spot)
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255; img[..., :3] = B
        em = np.zeros((h, w, 3)); em[...] = B * 0.25
        for _ in range(max(1, w * h // 14)):
            y, x = int(rng.integers(0, h)), int(rng.integers(0, max(1, w - 1)))
            img[y, x:x + 2, :3] = S; em[y, x:x + 2] = S
        return img, em
    return f


def gills_paint():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255; img[..., :3] = hx('#1e3a52')
        cy, cx = h / 2, w / 2
        for y in range(h):
            for x in range(w):
                if (int(abs(x - cx)) + int(abs(y - cy))) % 3 == 0: img[y, x, :3] = hx('#3a6a8a')
        return img, None
    return f


def crystal_cluster(color='#4fd8c8', big=False):
    """結晶の群れ：台の岩から、高さと傾きのちがう柱が何本も（光るのは芯だけ）。"""
    k = 2 if big else 1
    parts = [P('base', (-7 * k, 0, -6 * k), (7 * k, 3 * k, 6 * k), stone('#4a4c55'), ao={'bottom': 2})]
    spec = ((0, 0, 3, 16, 0), (-4, 2, 2, 10, 22.5), (4, -2, 2, 12, -22.5), (-2, -4, 2, 8, -22.5), (3, 4, 2, 7, 22.5))
    for i, (x, z, r, h, ang) in enumerate(spec):
        x, z, r, h = x * k, z * k, r * k, h * k
        axis = 'z' if i % 2 else 'x'
        parts.append(P('c%d' % i, (x - r, 2 * k, z - r), (x + r, 2 * k + h, z + r), glow(color, '#ffffff', core_size=0.35),
                       rot=(axis, ang, (x, 2 * k, z)) if ang else None, outline=False))
    return parts


def cobweb():
    """クモの糸：角に張った 2 枚の切り抜きの板。"""
    import numpy as np
    def web(w, h, rng, face):
        img = np.zeros((h, w, 4)); c = hx('#e8e8f0')
        cy, cx = h - 1, 0
        for y in range(h):
            for x in range(w):
                r = ((x - cx) ** 2 + (y - cy) ** 2) ** .5
                ang = np.arctan2(cy - y, x - cx)
                ring = abs(r - round(r / 8) * 8) < 0.5 and r > 3                    # 輪は 8px おき
                spoke = min(abs(ang - k * np.pi / 10) for k in range(6)) * r < 0.6     # 放射の糸 6 本
                if (ring or spoke) and r < min(w, h) * 1.05: img[y, x, :3] = c; img[y, x, 3] = 210
        return img, None
    return [P('w1', (-14, 0, 0), (14, 28, 1), {'*': art(['.'], ['#000000']), 'north': web, 'south': web}, rot=('y', 45, (0, 0, 0)), outline=False),
            P('w2', (-14, 0, 0), (14, 28, 1), {'*': art(['.'], ['#000000']), 'north': web, 'south': web}, rot=('y', -45, (0, 0, 0)), outline=False)]


def egg_sacs():
    parts = []
    for i, (x, z, s_) in enumerate(((0, 0, 6), (-6, 3, 4), (5, -3, 5))):
        parts += [P('e%d' % i, (x - s_ // 2, 0, z - s_ // 2), (x + s_ // 2, s_ + 2, z + s_ // 2), {'*': solid('#d8d0c0'), 'up': solid('#e8e0d0')}, ao={'bottom': 1}),
                  P('v%d' % i, (x - 1, s_ - 1, z - s_ // 2 - 1), (x + 1, s_ + 1, z - s_ // 2), glow('#b44af0', '#ffd8ff', core_size=0.6), outline=False)]
    return parts


def stalactite():
    """天井から下がる鍾乳石（原点は天井、-Y へ細る）。"""
    S = stone('#7a7680')
    return [P('a', (-5, -6, -5), (5, 0, 5), S), P('b', (-4, -14, -4), (4, -6, 4), S), P('c', (-3, -22, -3), (3, -14, 3), S),
            P('d', (-2, -28, -2), (2, -22, 2), S), P('tip', (-1, -32, -1), (1, -28, 1), stone('#9a96a0')),
            P('drip', (0, -34, 0), (1, -33, 1), glow('#9ad8ff', '#ffffff', core_size=0.9), outline=False)]


def stalagmite():
    S = stone('#7a7680')
    return [P('a', (-6, 0, -6), (6, 6, 6), S, ao={'bottom': 2}), P('b', (-4, 6, -4), (4, 14, 4), S), P('c', (-3, 14, -3), (3, 20, 3), S),
            P('tip', (-1, 20, -1), (1, 25, 1), stone('#9a96a0'))]


def altar():
    """祭壇：段の台・彫りの帯・光る紋（芯だけ）・供え物の鉱石の皿・両脇の燭台。"""
    SB = stone('#6e6a78', bricks=True)
    parts = [P('step', (-16, 0, -12), (16, 4, 12), SB, ao={'bottom': 2}), P('base', (-12, 4, -8), (12, 14, 8), {'*': SB, 'north': compose(SB, rune_paint())}),
             P('top', (-14, 14, -10), (14, 17, 10), stone('#8a8694')), P('trim', (-14, 12, -10), (14, 13, -9), metal('#c89a2a', rivets=False)),
             P('dish', (-5, 17, -5), (5, 18, 5), metal('#c89a2a', rivets=False)),
             P('orb', (-3, 18, -3), (3, 24, 3), glow('#b44af0', '#ffd8ff', core_size=0.4), outline=False)]
    for i, x in enumerate((-18, 18)):
        parts += [P('stand%d' % i, (x - 1, 0, -1), (x + 1, 20, 1), metal('#5a5e68', rivets=False)), P('bowl%d' % i, (x - 3, 20, -3), (x + 3, 22, 3), metal('#5a5e68', rivets=False))]
        parts += candle('cd%d' % i, x, 22, 0)
    return parts


def rune_paint():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4)); em = np.zeros((h, w, 3)); c = hx('#c46aff')
        cy, cx = h // 2, w // 2
        for y in range(h):
            for x in range(w):
                d = abs(x - cx) + abs(y - cy)
                if d in (3, 4) or (x == cx and abs(y - cy) < 4) or (y == cy and abs(x - cx) < 7):
                    img[y, x, :3] = c; img[y, x, 3] = 255; em[y, x] = c * 0.9
        return img, em
    return f


def vault_door():
    """宝物庫の扉（3 ブロック幅の石レンガの壁に埋める鉄の扉）：鋲・金の輪の取っ手・錠前（光る）。"""
    D = metal('#4a4e56')
    parts = [P('door', (-12, 0, -2), (12, 36, 2), {'*': D, 'north': compose(D, door_rivets())}),
             P('frameL', (-14, 0, -3), (-12, 38, 3), metal('#c89a2a', rivets=False)), P('frameR', (12, 0, -3), (14, 38, 3), metal('#c89a2a', rivets=False)),
             P('frameT', (-14, 36, -3), (14, 38, 3), metal('#c89a2a', rivets=False)),
             P('wheel', (-5, 14, -4), (5, 24, -2), metal('#c89a2a', rivets=False)), P('hub', (-2, 17, -5), (2, 21, -4), metal('#5a3a1a', rivets=False)),
             P('lockgem', (-1, 26, -3), (1, 28, -2), glow('#ffd24a', '#ffffff', core_size=0.7), outline=False)]
    return parts


def door_rivets():
    import numpy as np
    def f(w, h, rng, face):
        img = np.zeros((h, w, 4))
        for y in range(2, h, 6):
            for x in (2, w - 3):
                img[y, x, :3] = hx('#a8adb5'); img[y, x, 3] = 255
        img[h // 3, 1:w - 1, :3] = hx('#2a2e36'); img[h // 3, 1:w - 1, 3] = 255
        img[2 * h // 3, 1:w - 1, :3] = hx('#2a2e36'); img[2 * h // 3, 1:w - 1, 3] = 255
        return img, None
    return f


def mine_rail():
    """坑道のレール（2 ブロック、Z に沿う）：枕木・鉄のレール・犬釘。"""
    parts = []
    for k, z in enumerate(range(-16, 16, 5)):
        parts.append(P('tie%d' % k, (-10, 0, z), (10, 2, z + 3), wood('#5a3a24')))
    parts += [P('railL', (-7, 2, -16), (-5, 4, 16), metal('#9aa0a8', rivets=False)), P('railR', (5, 2, -16), (7, 4, 16), metal('#9aa0a8', rivets=False))]
    return parts


def bedroll():
    """寝袋：丸めた端・毛布・枕代わりの袋・ランタン。"""
    parts = [P('pad', (-6, 0, -14), (6, 2, 12), cloth('#6a5a3a')), P('blanket', (-6, 2, -14), (6, 4, 4), cloth('#7a3a2a', 'trim')),
             P('roll', (-6, 2, 8), (6, 6, 12), cloth('#8a7a5a')), P('tie', (-1, 2, 7), (1, 7, 13), solid('#3a2a1a'))]
    return parts


def glow_moss():
    """光る苔のかたまり（泉のまわり・壁の下）。"""
    import numpy as np
    parts = []
    for i, (x, z, s_) in enumerate(((0, 0, 8), (-7, 5, 5), (6, -5, 6), (8, 6, 4))):
        parts.append(P('m%d' % i, (x - s_, 0, z - s_), (x + s_, 2, z + s_), spots_paint('#2f6a3a', '#9cff9a'), outline=False))
    return parts


MODELS.update({
    'mine_support': mine_support, 'wall_lantern': wall_lantern, 'loot_chest': loot_chest,
    'glow_mushroom_big': lambda: glow_mushroom(True), 'glow_mushroom_small': lambda: glow_mushroom(False),
    'crystal_teal': lambda: crystal_cluster('#4fd8c8'), 'crystal_teal_big': lambda: crystal_cluster('#4fd8c8', True),
    'crystal_red': lambda: crystal_cluster('#ff5a4a'), 'crystal_purple': lambda: crystal_cluster('#b44af0'),
    'crystal_purple_big': lambda: crystal_cluster('#b44af0', True),
    'cobweb': cobweb, 'egg_sacs': egg_sacs, 'stalactite': stalactite, 'stalagmite': stalagmite, 'altar': altar,
    'vault_door': vault_door, 'mine_rail': mine_rail, 'bedroll': bedroll, 'glow_moss': glow_moss,
})


# ---- 鉱山の大・特大の生成物の小物 ----
def fire_planes(p, y0, w=6, h=14, x=0, z=0):
    return [P(p + 'A', (x - w, y0, z), (x + w, y0 + h, z + 1), {'*': art(['.'], ['#000000']), 'north': flame(), 'south': flame()}, rot=('y', 45, (x, y0, z)), outline=False),
            P(p + 'B', (x - w, y0, z), (x + w, y0 + h, z + 1), {'*': art(['.'], ['#000000']), 'north': flame(), 'south': flame()}, rot=('y', -45, (x, y0, z)), outline=False)]


def guardian_statue():
    """番兵の石像（地下帝国・寺院）：敵と同じ作り（石の体・垂れた苔・光る紫の結晶）。台座に立ち、両手で大きな石の槌を持つ。"""
    BODY = stone('#6e6a70'); BODY_D = stone('#55515a'); MOSS = stone('#5a6a48', moss=True)
    CR = glow('#b44af0', '#ffd8ff', core_size=0.35)
    parts = [P('plinth', (-12, 0, -12), (12, 6, 12), stone('#5a5862', bricks=True), ao={'bottom': 2}),
             P('plinthTop', (-13, 6, -13), (13, 8, 13), stone('#7a7680')),
             P('legL', (-8, 8, -4), (-2, 26, 4), BODY_D), P('legR', (2, 8, -4), (8, 26, 4), BODY_D),
             P('hips', (-10, 26, -6), (10, 32, 6), BODY),
             P('torso', (-12, 32, -7), (12, 50, 7), {'*': BODY, 'up': MOSS}),
             P('mossBack', (-12, 38, 7), (12, 50, 8), MOSS), P('mossDrape', (-9, 44, -8), (-3, 50, -7), MOSS),
             P('chest', (-3, 40, -9), (3, 46, -7), CR, outline=False),
             P('head', (-6, 50, -6), (6, 60, 6), {'*': BODY, 'up': MOSS}),
             P('brow', (-7, 56, -7), (7, 58, -6), BODY_D),
             P('eyeL', (-5, 53, -7), (-2, 55, -6), CR, outline=False), P('eyeR', (2, 53, -7), (5, 55, -6), CR, outline=False),
             P('armL', (-17, 30, -4), (-12, 48, 4), BODY), P('armR', (12, 30, -4), (17, 48, 4), BODY),
             P('handle', (-1, 8, -12), (1, 40, -10), wood('#4a3020', along='v')),
             P('hammer', (-7, 8, -15), (7, 16, -7), BODY_D),
             P('shardL', (-16, 48, -2), (-13, 54, 1), CR, rot=('z', 22.5, (-14, 48, 0)), outline=False),
             P('shardR', (13, 48, -2), (16, 52, 1), CR, rot=('z', -22.5, (14, 48, 0)), outline=False)]
    return parts


def brazier():
    """火の鉢：三本脚の鉄の鉢と、燃える石炭と炎。"""
    parts = [P('leg%d' % i, (x - 1, 0, z - 1), (x + 1, 16, z + 1), IRON_D) for i, (x, z) in enumerate(((-5, -5), (5, -5), (0, 6)))]
    parts += [P('bowl', (-8, 16, -8), (8, 20, 8), metal('#4a4e56'), ao={'top': 1}), P('rim', (-9, 20, -9), (9, 21, 9), metal('#c89a2a', rivets=False)),
              P('coals', (-7, 19, -7), (7, 21, 7), nuggets('#ff8c1a', '#3a1a10'))]
    parts += fire_planes('fire', 21, 6, 14)
    return parts


def empire_banner():
    """壁の旗（地下帝国の紋：紫の地に金の歯車と目）。壁 = +Z 側。"""
    import numpy as np
    def emblem(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255
        base, gold, dark = hx('#4a1f6a'), hx('#e0b34a'), hx('#2e1244')
        img[..., :3] = base
        img[:2, :, :3] = gold; img[-3:, :, :3] = dark
        cx, cy = w // 2, h // 2
        for y in range(h):
            for x in range(w):
                d = ((x - cx) ** 2 + (y - cy) ** 2) ** .5
                if 4.5 <= d <= 6 or (d < 2.2):
                    img[y, x, :3] = gold
                ang = np.arctan2(y - cy, x - cx)
                if 6 <= d <= 7.5 and (int((ang + np.pi) / (np.pi / 4)) % 2 == 0): img[y, x, :3] = gold
        for y in range(h - 3, h):
            for x in range(w):
                if (x + y) % 4 == 0: img[y, x, 3] = 0             # すそのぎざぎざ
        return img, None
    return [P('rod', (-10, 46, 4), (10, 48, 6), metal('#c89a2a', rivets=False)),
            P('cloth', (-8, 14, 5), (8, 46, 6), {'*': cloth('#4a1f6a'), 'north': emblem}, outline=False),
            P('knobL', (-11, 45, 3), (-9, 49, 7), metal('#c89a2a', rivets=False)), P('knobR', (9, 45, 3), (11, 49, 7), metal('#c89a2a', rivets=False))]


def throne():
    """玉座（地下帝国の都の宮殿）：黒い石の段・高い背もたれ・金の縁・紫の結晶の飾り・赤い座布団。"""
    B = stone('#3a3442', bricks=True); G = metal('#d9a42a', rivets=False)
    return [P('dais', (-14, 0, -12), (14, 4, 14), B, ao={'bottom': 2}),
            P('seat', (-9, 4, -6), (9, 14, 8), stone('#4a4252')), P('cushion', (-8, 14, -5), (8, 16, 7), cloth('#a0202a')),
            P('back', (-10, 14, 8), (10, 46, 12), {'*': stone('#4a4252'), 'north': compose(stone('#4a4252'), rune_paint())}),
            P('armL', (-12, 14, -6), (-9, 22, 10), B), P('armR', (9, 14, -6), (12, 22, 10), B),
            P('rimT', (-11, 46, 7), (11, 48, 13), G), P('rimL', (-11, 14, 7), (-10, 46, 8), G), P('rimR', (10, 14, 7), (11, 46, 8), G),
            P('gem', (-3, 48, 8), (3, 56, 12), glow('#b44af0', '#ffd8ff', core_size=0.35), outline=False),
            P('spikeL', (-11, 48, 9), (-8, 52, 11), G), P('spikeR', (8, 48, 9), (11, 52, 11), G)]


def cocoon():
    """繭（巨大クモの巣窟）：天井から糸で吊った白い繭。中の宝が透けて金色に光る。原点は天井。"""
    S = solid('#ddd8e2', 0.06); S2 = solid('#c4bfcc', 0.06)
    return [P('thread', (-1, -10, -1), (1, 0, 1), solid('#e8e8f0')),
            P('top', (-4, -14, -4), (4, -10, 4), S2), P('mid', (-6, -26, -6), (6, -14, 6), S),
            P('wrapA', (-7, -22, -7), (7, -20, 7), S2), P('wrapB', (-7, -17, -7), (7, -16, 7), S2),
            P('bot', (-4, -32, -4), (4, -26, 4), S2),
            P('glint', (-2, -22, -7), (2, -18, -6), glow('#ffd24a', '#fff6c0', core_size=0.7), outline=False)]


def anvil():
    """金床（鍛冶場の跡）：台の丸太・角の付いた鉄の金床・置いたままの金槌と赤く焼けた鉄の板。"""
    A = metal('#5a5e68')
    return [P('stump', (-8, 0, -6), (8, 10, 6), log_wood(), ao={'bottom': 2}),
            P('foot', (-6, 10, -4), (6, 13, 4), A), P('waist', (-3, 13, -2), (3, 17, 2), A),
            P('face', (-9, 17, -4), (9, 22, 4), A), P('horn', (9, 18, -2), (14, 21, 2), A),
            P('hot', (-6, 22, -2), (2, 23, 2), glow('#ff5a1a', '#ffd080', core_size=0.6), outline=False),
            P('hHandle', (-2, 22, 2), (10, 23, 3), wood('#5a3a24')), P('hHead', (-5, 22, 1), (-1, 25, 5), IRON_D)]


def coffin():
    """棺（地下墓地）：石の棺・十字ではない独自の紋（三つの輪）・少しずれたふた・ろうそく。"""
    C = stone('#7a7480'); L = stone('#8a8490')
    import numpy as np
    def rings(w, h, rng, face):
        img = np.zeros((h, w, 4)); c = hx('#5a5462')
        for (cy, cx) in ((h // 2, w // 2 - 5), (h // 2, w // 2), (h // 2, w // 2 + 5)):
            for y in range(h):
                for x in range(w):
                    if 1.5 <= ((x - cx) ** 2 + (y - cy) ** 2) ** .5 <= 2.5: img[y, x, :3] = c; img[y, x, 3] = 255
        return img, None
    return [P('base', (-7, 0, -14), (7, 9, 14), C, ao={'bottom': 2}),
            P('lid', (-8, 9, -13), (8, 12, 15), {'*': L, 'up': compose(L, rings)}, rot=('y', 7.5, (0, 9, 0))),
            P('dust', (-7, 0, -16), (7, 1, -14), solid('#8a8478'))] + candle('cA', -10, 0, -12) + candle('cB', 10, 0, 10)


def rope_post():
    """吊り橋の柱（峡谷の両端）：太い丸太の杭・巻いた縄・縄の結び目・小さなランタン。"""
    R = solid('#b08a50', 0.08)
    parts = [P('post', (-3, 0, -3), (3, 28, 3), log_wood(), ao={'bottom': 2}), P('cap', (-4, 28, -4), (4, 30, 4), DARK),
             P('coil', (-4, 16, -4), (4, 22, 4), R), P('knot', (-2, 18, -6), (2, 21, -4), solid('#8a6a3a', 0.08)),
             P('rope', (-1, 19, -40), (1, 20, -6), R)]
    parts += lantern('lan', 0, 30, 0, s=5)
    return parts


MODELS.update({
    'guardian_statue': guardian_statue, 'brazier': brazier, 'empire_banner': empire_banner, 'throne': throne,
    'cocoon': cocoon, 'anvil': anvil, 'coffin': coffin, 'rope_post': rope_post,
})


# ---- バックパック（背負う形）・モジュール 9 種・採掘ガジェットと消耗品 ----
def worn_backpack():
    """背負うバックパック（全員・全段階で同じ見た目）。原点 = 背中の付け根、+Z が後ろ。左右の差し込み口はふたつき。"""
    S = solid('#3a2414')
    return [P('pack', (-6, -8, 1), (6, 8, 9), {'*': LEATHER, 'up': LEATHER_D}),
            P('flap', (-7, 2, 0), (7, 9, 10), {'*': LEATHER_D, 'south': compose(LEATHER_D, knob())}),
            P('pocket', (-4, -6, 9), (4, 1, 11), LEATHER_D), P('buckle', (-1, -3, 11), (1, -1, 12), GOLD),
            P('strapL', (-5, -7, -1), (-3, 7, 1), S), P('strapR', (3, -7, -1), (5, 7, 1), S),
            P('roll', (-7, 8, 2), (7, 12, 7), cloth('#6a8a3a')), P('rollTie', (-1, 8, 1), (1, 13, 8), S),
            P('socketR', (6, -5, 2), (8, 3, 8), IRON_D), P('socketL', (-8, -5, 2), (-6, 3, 8), IRON_D),
            P('lampHook', (-1, -9, 3), (1, -8, 7), IRON_D)]


def module_cap():
    """まだ開いていない差し込み口のふた（右側の形。左は向きを回す）。"""
    return [P('cap', (0, -4, 3), (1, 2, 7), IRON), P('bolt', (1, -1, 4), (2, 1, 6), IRON_D)]


def _mod_base():
    return [P('plate', (0, -4, 3), (1, 2, 7), IRON_D)]


def module_compress():
    """圧縮袋：ベルトで締めた灰色の袋と、締め金具。"""
    return _mod_base() + [P('bag', (1, -6, 2), (5, 4, 8), cloth('#7a7a82')), P('belt', (1, -2, 1), (6, -1, 9), solid('#3a2414')),
                          P('clamp', (5, -3, 4), (6, 0, 6), IRON)]


def module_pouch():
    """外付けポーチ：ふた付きの革のポーチと金の留め具。"""
    return _mod_base() + [P('pouch', (1, -7, 2), (6, 3, 8), {'*': LEATHER, 'up': LEATHER_D}), P('lid', (1, 0, 1), (7, 3, 9), LEATHER_D),
                          P('clasp', (6, -1, 4), (7, 1, 6), GOLD)]


def module_magnet():
    """磁石：赤と銀の U の字。先が光る（鉱石を吸うときに強く光る）。"""
    R = metal('#c8343a', rivets=False); S = metal('#b8bcc4', rivets=False); G = glow('#ff6a5a', '#ffffff', core_size=0.6)
    return _mod_base() + [P('bridge', (1, -2, 3), (3, 2, 7), R), P('armA', (3, -2, 3), (7, 0, 4), R), P('armB', (3, -2, 6), (7, 0, 7), R),
                          P('tipA', (7, -2, 3), (8, 0, 4), G, outline=False), P('tipB', (7, -2, 6), (8, 0, 7), G, outline=False),
                          P('band', (2, -2, 3), (3, 2, 7), S)]


def module_detector():
    """探知機：箱から伸びるアンテナと、先の光る青緑の結晶（働くと回る）。"""
    return _mod_base() + [P('box', (1, -5, 3), (5, 0, 7), metal('#4a4e56')), P('dial', (5, -4, 4), (6, -1, 6), glow('#4fd8c8', '#ffffff', core_size=0.6), outline=False),
                          P('mast', (2, 0, 4), (3, 9, 5), IRON), P('cross', (1, 7, 2), (4, 8, 7), IRON),
                          P('gem', (1, 9, 3), (4, 12, 6), glow('#4fd8c8', '#ffffff', core_size=0.4), outline=False)]


def module_silencer():
    """防音材：厚い布をキルトにした当て物（縫い目の格子）。"""
    import numpy as np
    def quilt(w, h, rng, face):
        img = np.zeros((h, w, 4)); img[..., 3] = 255; img[..., :3] = hx('#5a3a7a')
        for y in range(h):
            for x in range(w):
                if (x + y) % 4 == 0 or (x - y) % 4 == 0: img[y, x, :3] = hx('#7a5a9a')
        return img, None
    return _mod_base() + [P('pad', (1, -7, 1), (5, 5, 9), {'*': quilt}), P('trim', (1, 5, 1), (5, 6, 9), cloth('#3a2a4a'))]


def module_frame():
    """軽量フレーム：細い銀の棒の枠（三角の補強）。"""
    A = metal('#c8ccd4', rivets=False)
    return _mod_base() + [P('rodT', (1, 3, 2), (6, 4, 8), A), P('rodB', (1, -7, 2), (6, -6, 8), A), P('rodV', (5, -7, 4), (6, 4, 6), A),
                          P('diag', (1, -3, 4), (6, -2, 6), A, rot=('z', 45, (3.5, -2.5, 5)))]


def module_insurance():
    """保険の小箱：金の縁の小さな鉄の箱と、光る鍵穴。"""
    return _mod_base() + [P('box', (1, -4, 2), (6, 1, 8), metal('#4a4e56')), P('lid', (1, 1, 2), (6, 2, 8), GOLD),
                          P('key', (6, -2, 4), (7, 0, 6), glow('#ffd24a', '#ffffff', core_size=0.7), outline=False)]


def module_battery():
    """予備電池：黄色い筒 2 本と、残りを示す緑の光。"""
    Y = metal('#e0b020', rivets=False)
    return _mod_base() + [P('cellA', (1, -6, 2), (4, 3, 5), Y), P('cellB', (1, -6, 5), (4, 3, 8), Y),
                          P('capA', (1, 3, 3), (4, 4, 4), IRON), P('capB', (1, 3, 6), (4, 4, 7), IRON),
                          P('meter', (4, -4, 4), (5, 1, 6), glow('#7dff8a', '#ffffff', core_size=0.6), outline=False)]


def module_cooler():
    """冷却材：霜のついた青い缶と管。"""
    return _mod_base() + [P('can', (1, -6, 2), (6, 3, 8), {'*': metal('#4a8ac8', rivets=False), 'up': solid('#dff1f6')}),
                          P('frost', (1, 3, 2), (6, 4, 8), solid('#e8f6fa')), P('pipe', (2, -8, 4), (3, -6, 6), IRON),
                          P('vent', (6, -4, 3), (7, 1, 7), glow('#9ad8ff', '#ffffff', core_size=0.6), outline=False)]


def marker_stone(col):
    """目印の石：手のひら大の石に光る印（色を選べる）。"""
    return [P('stone', (-3, 0, -3), (3, 4, 3), stone('#6a6670'), ao={'bottom': 1}), P('top', (-2, 4, -2), (2, 5, 2), stone('#7a7680')),
            P('rune', (-2, 2, -4), (2, 4, -3), glow(col, '#ffffff', core_size=0.6), outline=False),
            P('beam', (-1, 5, -1), (1, 12, 1), glow(col, '#ffffff', core_size=0.8), outline=False)]


def hook_gun():
    """フックの発射器：木の握り・鉄の筒・巻いた縄・先の鉤爪。"""
    return [P('grip', (-1, 0, 2), (1, 6, 4), OAK_V), P('body', (-2, 5, -6), (2, 9, 5), IRON_D),
            P('reel', (-3, 6, 0), (3, 10, 3), solid('#b08a50', 0.08)), P('claw', (-3, 5, -9), (3, 9, -6), IRON),
            P('tooth', (-1, 4, -10), (1, 10, -9), IRON)]


def jump_pad():
    """ジャンプパッド（2×2）：鉄の枠、ばね、上向きの矢印が光る板。"""
    import numpy as np
    def arrow(w, h, rng, face):
        img = np.zeros((h, w, 4)); em = np.zeros((h, w, 3)); c = hx('#7dff8a')
        for y in range(h):
            for x in range(w):
                cx = w // 2
                if (abs(x - cx) <= (h // 2 - y) and y < h // 2) or (abs(x - cx) <= 2 and y >= h // 2 - 1):
                    img[y, x, :3] = c; img[y, x, 3] = 255; em[y, x] = c
        return img, em
    return [P('frame', (-15, 0, -15), (15, 3, 15), IRON_D, ao={'bottom': 1}), P('spring', (-10, 3, -10), (10, 5, 10), metal('#c8a040')),
            P('plate', (-13, 5, -13), (13, 7, 13), {'*': metal('#5a5e68'), 'up': compose(metal('#5a5e68'), arrow)})]


def zip_post():
    """ジップラインの杭：打ち込んだ鉄の杭・滑車・ランプ。"""
    return [P('stake', (-2, 0, -2), (2, 30, 2), log_wood(), ao={'bottom': 2}), P('ring', (-3, 4, -3), (3, 6, 3), IRON_D),
            P('pulley', (-3, 24, -4), (3, 30, -2), IRON), P('axle', (-1, 26, -5), (1, 28, -1), IRON_D)] + lantern('lan', 0, 30, 0, s=4)


def ladder():
    """はしご（1×3）：2 本の縦木と横木。原点 = 下の中央、壁は +Z 側。"""
    parts = [P('railL', (-6, 0, 5), (-4, 48, 7), OAK_V), P('railR', (4, 0, 5), (6, 48, 7), OAK_V)]
    for i in range(8):
        parts.append(P('rung%d' % i, (-4, 3 + i * 6, 5), (4, 5 + i * 6, 6), OAK))
    return parts


def torch_stick():
    """松明（床や壁に置く）：棒と布を巻いた先と炎。"""
    return [P('stick', (-1, 0, -1), (1, 10, 1), OAK_V), P('wrap', (-2, 9, -2), (2, 12, 2), cloth('#8a6a3a'))] + fire_planes('fl', 12, 3, 8)


def bomb():
    """爆薬：鉄の帯を巻いた丸い玉と導火線（先が光る）。"""
    return [P('ball', (-4, 0, -4), (4, 7, 4), metal('#2a2a30', rivets=False), ao={'bottom': 1}), P('band', (-5, 3, -5), (5, 4, 5), IRON),
            P('neck', (-1, 7, -1), (1, 9, 1), IRON), P('fuse', (0, 9, 0), (1, 12, 1), solid('#b08a50')),
            P('spark', (0, 12, 0), (1, 13, 1), glow('#ffb04a', '#ffffff', core_size=0.9), outline=False)]


def smoke_ball():
    return [P('ball', (-3, 0, -3), (3, 6, 3), cloth('#8a8a92'), ao={'bottom': 1}), P('tie', (-1, 6, -1), (1, 8, 1), solid('#3a2414'))]


def whistle():
    """帰還の笛：金の笛と赤い紐。"""
    return [P('body', (-2, 0, -4), (2, 3, 4), GOLD), P('mouth', (-1, 1, -6), (1, 2, -4), GOLD), P('ring', (-1, 3, 2), (1, 5, 4), GOLD),
            P('cord', (0, 5, 3), (1, 9, 4), cloth('#c8343a'))]


def bento():
    """弁当：木の箱・布の包み・結び目。"""
    return [P('box', (-6, 0, -4), (6, 4, 4), wood('#9e7343'), ao={'bottom': 1}), P('wrap', (-6.5, 3, -4.5), (6.5, 5, 4.5), cloth('#2f6fc4', 'trim')),
            P('knot', (-2, 5, -1), (2, 7, 1), cloth('#2f6fc4'))]


def fuel_can():
    return [P('can', (-4, 0, -6), (4, 14, 6), {'*': metal('#c8343a', rivets=False)}, ao={'bottom': 1}), P('cap', (-1, 14, 2), (1, 16, 4), IRON),
            P('handle', (-1, 14, -4), (1, 16, 1), IRON_D)]


def support_timber():
    """支え木（1×3）：太い角材と、床と天井に当てる板。"""
    return [P('post', (-3, 0, -3), (3, 46, 3), log_wood(), ao={'bottom': 2}), P('foot', (-6, 0, -4), (6, 2, 4), DARK), P('head', (-6, 46, -4), (6, 48, 4), DARK),
            P('wedge', (-4, 42, -3), (-3, 46, 3), DARK)]


def ore_nugget():
    """落ちた鉱石（バックパックに入らなかった物）：石のかけらと光る鉱石の粒。"""
    return [P('rock', (-4, 0, -3), (4, 5, 3), stone('#6a6670'), ao={'bottom': 1}), P('ore', (-2, 2, -4), (2, 5, -2), glow('#ffd24a', '#ffffff', core_size=0.5), outline=False),
            P('ore2', (1, 4, -1), (3, 6, 1), glow('#ffd24a', '#ffffff', core_size=0.5), outline=False)]


def part_wood():
    """部品：木の部材（短い板 3 枚を紐でしばった束）。"""
    parts = []
    for i, (dx, dz) in enumerate(((0, 0), (0.6, -0.4), (-0.4, 0.5))):
        parts.append(P('plank%d' % i, (-4 + dx, i * 1.2, -1.5 + dz), (4 + dx, i * 1.2 + 1.2, 1.5 + dz), wood('#b8834e' if i % 2 else '#9e7343'), ao={'bottom': 1} if i == 0 else None))
    parts += [P('tieA', (-2.6, -0.1, -2.2), (-1.8, 3.8, 2.4), cloth('#c8343a')), P('tieB', (1.8, -0.1, -2.2), (2.6, 3.8, 2.4), cloth('#c8343a'))]
    return parts


def part_powder():
    """部品：火薬（口をしばった黒い袋と赤い札）。"""
    return [P('sack', (-2.5, 0, -2.5), (2.5, 4, 2.5), cloth('#3a3a42'), ao={'bottom': 1}), P('neck', (-1.2, 4, -1.2), (1.2, 5.2, 1.2), cloth('#2a2a30')),
            P('cord', (-1.5, 4.2, -1.5), (1.5, 4.8, 1.5), cloth('#c89a3a')), P('tag', (-1.5, 1.2, -2.8), (1.5, 3.2, -2.5), solid('#c8343a'))]


def part_spring():
    """部品：バネ（鉄の輪を 4 つ重ねた巻き）。"""
    parts = []
    for i in range(4):
        y = i * 1.6
        M = metal('#d0d4dc', rivets=False)
        parts += [P('r%da' % i, (-2.5, y, -2.5), (2.5, y + 0.7, -1.7), M), P('r%db' % i, (-2.5, y, 1.7), (2.5, y + 0.7, 2.5), M),
                  P('r%dc' % i, (-2.5, y, -1.7), (-1.7, y + 0.7, 1.7), M), P('r%dd' % i, (1.7, y, -1.7), (2.5, y + 0.7, 1.7), M)]
    parts.append(P('core', (-0.4, 0, -0.4), (0.4, 5.5, 0.4), IRON_D))   # 真ん中の軸（輪のすき間から見える）
    return parts


def part_rope():
    """部品：ロープ（巻いた縄の束と垂れた端）。"""
    R = cloth('#c8a46a')
    return [P('coil', (-3.5, 0, -3.5), (3.5, 2, 3.5), R, ao={'bottom': 1}), P('coil2', (-3, 2, -3), (3, 3.2, 3), R),
            P('hole', (-1.2, 3.2, -1.2), (1.2, 3.3, 1.2), solid('#5a4428')), P('end', (3, 0, -0.6), (5.5, 0.9, 0.6), R)]


def part_relic():
    """部品：古い笛（深い所の遺跡の物。緑青の出た青銅と古い札）。"""
    B = metal('#5f8a6a', rivets=False)
    return [P('body', (-1.6, 0, -3.5), (1.6, 2.4, 3.5), B, ao={'bottom': 1}), P('mouth', (-0.8, 0.8, -5), (0.8, 1.6, -3.5), B),
            P('ring', (-0.8, 2.4, 2), (0.8, 4, 3.5), GOLD), P('tag', (0.8, 3, 2.4), (3.2, 4.6, 2.6), solid('#d8c49a'))]


def gold_bat():
    """金のコウモリ（まれに出て逃げる。叩くと金鉱石をばらまく）：金の体・広げた羽・赤い目。"""
    G = metal('#e0b040', rivets=False); D = metal('#a87a20', rivets=False)
    return [P('body', (-2, -2, -2.5), (2, 2.5, 2.5), G), P('head', (-1.8, 2.5, -2.2), (1.8, 5, 1.2), G),
            P('earL', (-1.8, 5, -1), (-0.8, 6.5, 0), D), P('earR', (0.8, 5, -1), (1.8, 6.5, 0), D),
            P('eyeL', (-1.3, 3.5, -2.4), (-0.4, 4.3, -2.2), glow('#ff4a3a', '#ffffff'), outline=False),
            P('eyeR', (0.4, 3.5, -2.4), (1.3, 4.3, -2.2), glow('#ff4a3a', '#ffffff'), outline=False),
            P('wingL', (-10, 0, -0.5), (-2, 3, 0.5), D), P('wingL2', (-8, -2, -0.4), (-3, 0, 0.4), D),
            P('wingR', (2, 0, -0.5), (10, 3, 0.5), D), P('wingR2', (3, -2, -0.4), (8, 0, 0.4), D)]


def gadget_rack():
    """道具棚（工房の横）：3 段の板の棚。品物は別に並べる。"""
    parts = [P('sideL', (-24, 0, -6), (-22, 40, 6), OAK_V, ao={'bottom': 2}), P('sideR', (22, 0, -6), (24, 40, 6), OAK_V, ao={'bottom': 2}),
             P('back', (-22, 0, 5), (22, 40, 6), wood('#6a4428'))]
    for i, y in enumerate((2, 15, 28)):
        parts += [P('shelf%d' % i, (-22, y, -6), (22, y + 2, 6), OAK), P('lip%d' % i, (-22, y + 2, -6), (22, y + 3, -5), DARK)]
    parts += [P('top', (-25, 40, -7), (25, 42, 7), DARK)]
    return parts


MODELS.update({
    'worn_backpack': worn_backpack, 'module_cap': module_cap,
    'module_compress': module_compress, 'module_pouch': module_pouch, 'module_magnet': module_magnet, 'module_detector': module_detector,
    'module_silencer': module_silencer, 'module_frame': module_frame, 'module_insurance': module_insurance, 'module_battery': module_battery,
    'module_cooler': module_cooler,
    'marker_red': lambda: marker_stone('#ff5a4a'), 'marker_blue': lambda: marker_stone('#4aa8ff'), 'marker_green': lambda: marker_stone('#7dff8a'),
    'marker_yellow': lambda: marker_stone('#ffd24a'),
    'hook_gun': hook_gun, 'jump_pad': jump_pad, 'zip_post': zip_post, 'ladder': ladder, 'torch_stick': torch_stick, 'bomb': bomb,
    'smoke_ball': smoke_ball, 'whistle': whistle, 'bento': bento, 'fuel_can': fuel_can, 'support_timber': support_timber,
    'ore_nugget': ore_nugget, 'gadget_rack': gadget_rack,
    'folk_miner': lambda: folk('miner'), 'folk_woman': lambda: folk('woman'), 'folk_elder': lambda: folk('elder'),
    'folk_merchant': lambda: folk('merchant'), 'folk_kid': lambda: folk('kid'), 'folk_leg': folk_leg,
    'folk_wizard': lambda: folk('wizard'), 'folk_adventurer': lambda: folk('adventurer'), 'folk_cook': lambda: folk('cook'),
    'folk_dwarf': lambda: folk('dwarf'), 'folk_sage': lambda: folk('sage'), 'folk_noble': lambda: folk('noble'),
    'folk_brute': lambda: folk('brute'), 'folk_ginger': lambda: folk('ginger'),
    'gold_bat': gold_bat,
    'part_wood': part_wood, 'part_powder': part_powder, 'part_spring': part_spring, 'part_rope': part_rope, 'part_relic': part_relic,
})


def module_table():
    """モジュールの取り付け台：板の机・バックパックを立てて置く受け台・差し込み口を照らす小さなランプ 2 つ。"""
    parts = [P('top', (-14, 14, -9), (14, 17, 9), OAK, ao={'top': 1})]
    for i, (sx, sz) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1))):
        parts.append(P('leg%d' % i, (sx * 12 - 1, 0, sz * 7 - 1), (sx * 12 + 1, 14, sz * 7 + 1), DARK))
    parts += [P('cradle', (-7, 17, 0), (7, 20, 6), DARK), P('cradleBack', (-7, 17, 6), (7, 26, 8), DARK),
              P('mat', (-13, 17, -8), (13, 17.5, -1), cloth('#2f6fc4'))]
    parts += lantern('lanR', 11, 17, 4, s=4, col='#4aa8ff') + lantern('lanL', -11, 17, 4, s=4, col='#4aa8ff')
    return parts


MODELS.update({'module_table': module_table})


# ---- 剣（6 段階）：木・銅・鉄・金・ダイヤ・星の大剣（星は刃の芯が光る）----
SWORD_COLORS = {1: ('#9e7343', None), 2: ('#c06a34', None), 3: ('#b8bcc4', None), 4: ('#e0b040', None), 5: ('#6ae0f0', None), 6: ('#9ac0ff', '#e0f0ff')}


def sword(tier):
    col, core = SWORD_COLORS[tier]
    big = tier == 6
    L = 30 if big else 24; w = 3 if big else 2
    blade = metal(col, rivets=False) if tier > 1 else wood(col, along='v')
    parts = [P('grip', (-1, 0, -1), (1, 7, 1), cloth('#3a2414')), P('pommel', (-2, -2, -2), (2, 0, 2), GOLD if tier >= 4 else IRON_D),
             P('guard', (-6 if big else -5, 7, -2), (6 if big else 5, 9, 2), GOLD if tier >= 4 else IRON_D),
             P('blade', (-w, 9, -1), (w, 9 + L, 1), blade), P('tip', (-w + 1, 9 + L, -1), (w - 1, 11 + L, 1), blade),
             P('fuller', (-0.5, 11, -1.5), (0.5, 7 + L, 1.5), metal('#5a5e68', rivets=False) if tier > 1 else DARK)]
    if core:
        parts.append(P('core', (-1, 12, -1.6), (1, 6 + L, 1.6), glow(core, '#ffffff', core_size=0.5), outline=False))
    if tier == 5:
        parts.append(P('gem', (-1, 7, -2.5), (1, 9, -2), glow('#6ae0f0', '#ffffff', core_size=0.7), outline=False))
    return parts


MODELS.update({('sword_%d' % t): (lambda t=t: sword(t)) for t in range(1, 7)})


# ---------------------------------------------------------------------------
# 拾った鉱石（鉱石ごとに結晶の形を変える）：石の台に、その鉱石らしい形のかたまり。前 = -Z、床の中心が原点
# ---------------------------------------------------------------------------
def _ore_base(dark='#5a5662'):
    return [P('base', (-4, 0, -3), (4, 3, 3), stone(dark), ao={'bottom': 1}), P('base2', (-3, 3, -2), (2, 4, 2), stone(dark))]


def _spike(n, x, z, w, h, col, core='#ffffff', y0=3, rot=0):
    r = ('z', rot, (x, y0, z)) if rot else None
    return P(n, (x - w / 2, y0, z - w / 2), (x + w / 2, y0 + h, z + w / 2), glow(col, core, core_size=0.4), rot=r, outline=False)


def ore_item(ore):
    """鉱石ごとの形：石炭は黒い塊、銅は丸い粒、鉄は角ばった塊、銀は薄い板、青緑は六角の柱の束、金は丸い大粒、
    赤い結晶はとがった針、ダイヤは段になった八面体、虹色は色ちがいの柱、星の鉄は青い隕石に光る点、高活性鉱石はピンクに光るとげ。"""
    p = _ore_base()
    if ore == 6:    # 石炭
        p += [P('lumpA', (-3, 3, -2), (1, 6, 2), solid('#26262a')), P('lumpB', (0, 3, -1), (3, 5, 2), solid('#1e1e22')), P('lumpC', (-2, 6, -1), (0, 7, 1), solid('#34343a'))]
    elif ore == 7:  # 銅
        p += [P('n1', (-3, 3, -2), (-1, 5, 0), metal('#e07a3a', rivets=False)), P('n2', (0, 3, -1), (2, 5, 1), metal('#c8642a', rivets=False)),
              P('n3', (-1, 5, -1), (1, 6, 1), metal('#f09a5a', rivets=False))]
    elif ore == 8:  # 鉄
        p += [P('blk', (-2, 3, -2), (2, 7, 2), metal('#c8beb4', rivets=False)), P('blk2', (1, 3, -1), (4, 5, 2), metal('#a89e94', rivets=False))]
    elif ore == 9:  # 銀
        p += [P('f1', (-3, 3, -1), (1, 8, 0), metal('#e8ecf4', rivets=False), rot=('z', 22.5, (-1, 3, 0))), P('f2', (0, 3, 0), (3, 7, 1), metal('#d0d6e0', rivets=False), rot=('z', -22.5, (1, 3, 0)))]
    elif ore == 10: # 青緑の結晶
        p += [_spike('c1', 0, 0, 2, 7, '#4fd8c8'), _spike('c2', -2, -1, 2, 5, '#3ab8a8', rot=22.5), _spike('c3', 2, 1, 2, 4, '#6ae8d8', rot=-22.5)]
    elif ore == 11: # 金
        p += [P('g1', (-2, 3, -2), (2, 6, 2), metal('#ffd24a', rivets=False)), P('g2', (-1, 6, -1), (1, 7, 1), metal('#fff0a0', rivets=False)),
              P('g3', (2, 3, 0), (4, 4, 2), metal('#e0b040', rivets=False))]
    elif ore == 12: # 赤い結晶
        p += [_spike('r1', 0, 0, 1, 9, '#ff5a4a'), _spike('r2', -2, 0, 1, 6, '#e0402a', rot=22.5), _spike('r3', 2, -1, 1, 7, '#ff7a6a', rot=-22.5), _spike('r4', 1, 2, 1, 5, '#c8302a', rot=-22.5)]
    elif ore == 13: # ダイヤ
        p += [_spike('d1', 0, 0, 4, 2, '#6ae0f0'), _spike('d2', 0, 0, 3, 2, '#9af0ff', y0=5), _spike('d3', 0, 0, 2, 2, '#c8f8ff', y0=7), _spike('d4', 0, 0, 1, 1, '#ffffff', y0=9)]
    elif ore == 14: # 虹色の宝石
        for i, (x, col, h) in enumerate(((-3, '#ff5a4a', 4), (-1.5, '#ffd24a', 6), (0, '#7dff8a', 8), (1.5, '#4fb0e0', 6), (3, '#a07aff', 4))):
            p.append(_spike('rb%d' % i, x, 0, 1, h, col))
    elif ore == 25: # 星の鉄
        p = [P('met', (-4, 0, -3), (4, 6, 3), solid('#3a4060'), ao={'bottom': 1}), P('met2', (-3, 6, -2), (2, 7, 2), solid('#4a5278'))]
        for i, (x, y, z) in enumerate(((-2, 4, -3), (1, 2, -3), (3, 5, -1), (-1, 7, 0))):
            p.append(P('star%d' % i, (x, y, z - 0.5), (x + 1, y + 1, z), glow('#e0f0ff', '#ffffff'), outline=False))
    elif ore == 66: # 高活性鉱石
        p = _ore_base('#3a3640')
        p += [_spike('h1', 0, 0, 2, 9, '#ff5ad8', '#ffe0f8'), _spike('h2', -2, 0, 1, 6, '#e03ab8', '#ffe0f8', rot=22.5),
              _spike('h3', 2, -1, 1, 7, '#ff7ae4', '#ffe0f8', rot=-22.5), _spike('h4', 1, 2, 1, 5, '#c02a9a', '#ffe0f8', rot=-22.5)]
    return p


for _o in (6, 7, 8, 9, 10, 11, 12, 13, 14, 25, 66):
    MODELS['ore_item_%d' % _o] = (lambda o=_o: ore_item(o))


# ---------------------------------------------------------------------------
# 遺物 12 種（見つけたとき・飾り棚に置く）。前 = -Z、床の中心が原点
# ---------------------------------------------------------------------------
def artifact(k):
    G, BR = metal('#c89a2a', rivets=False), metal('#8a5a2a', rivets=False)
    if k == 0:   # 古い坑夫のランプ
        return [P('base', (-3, 0, -3), (3, 1, 3), BR), P('glass', (-2, 1, -2), (2, 6, 2), glass('#ffd24a')), P('flame', (-1, 2, -1), (1, 4, 1), glow('#ffb04a'), outline=False),
                P('top', (-3, 6, -3), (3, 7, 3), BR), P('ring', (-1, 7, -0.5), (1, 9, 0.5), BR)]
    if k == 1:   # 苔むした歯車
        p = [P('hub', (-4, 0, -1), (4, 8, 1), metal('#6a7060')), P('moss', (-4, 6, -1.5), (1, 8, 1.5), solid('#4a7a3a'))]
        for i, (x, y) in enumerate(((-5, 3), (4, 3), (-1, -1), (-1, 8))):
            p.append(P('tooth%d' % i, (x, max(0, y), -1), (x + 2, max(0, y) + 2, 1), metal('#5a6050', rivets=False)))
        return p
    if k == 2:   # 青緑の羅針盤
        return [P('case', (-4, 0, -4), (4, 2, 4), G), P('face', (-3, 2, -3), (3, 2.5, 3), solid('#e8f8f4'), outline=False),
                P('needle', (-0.5, 2, -3), (0.5, 3, 3), glow('#4fd8c8'), outline=False), P('lid', (-4, 2, 4), (4, 9, 5), G)]
    if k == 3:   # 地底湖の真珠
        return [P('shell', (-4, 0, -3), (4, 2, 3), solid('#d8c8b8')), P('pearl', (-2, 2, -2), (2, 6, 2), glow('#f0f4ff', '#ffffff', core_size=0.6), outline=False)]
    if k == 4:   # 溶岩の心臓
        return [P('heart', (-3, 0, -2), (3, 5, 2), glow('#ff5a2a', '#ffd0a0')), P('lobeL', (-4, 4, -2), (-0.5, 7, 2), glow('#ff4a1a', '#ffb070')),
                P('lobeR', (0.5, 4, -2), (4, 7, 2), glow('#ff4a1a', '#ffb070')), P('crust', (-3, 2, -2.5), (3, 3, 2.5), solid('#3a2a26'))]
    if k == 5:   # 熱の層の金槌
        return [P('handle', (-1, 0, -1), (1, 10, 1), wood('#6a4428')), P('head', (-4, 10, -2), (4, 14, 2), metal('#5a5e6a')),
                P('glowband', (-4, 11, -2.5), (4, 12, 2.5), glow('#ff7a2a'), outline=False)]
    if k == 6:   # 深淵の目
        return [P('orb', (-3, 0, -3), (3, 6, 3), solid('#1a1028')), P('iris', (-2, 1, -3.5), (2, 5, -3), glow('#a07aff', '#ffffff'), outline=False),
                P('pupil', (-0.5, 2, -4), (0.5, 4, -3.5), solid('#000000'), outline=False)]
    if k == 7:   # 星の鉄の欠片
        return [P('shard', (-2, 0, -2), (2, 8, 2), solid('#3a4060'), rot=('z', 22.5, (0, 0, 0))), P('spark', (-1, 3, -2.5), (1, 5, -2), glow('#e0f0ff'), outline=False)]
    if k == 8:   # 古代の歯車の王冠
        p = [P('band', (-4, 0, -4), (4, 3, 4), G)]
        for i, (x, z) in enumerate(((-4, -4), (2, -4), (-4, 2), (2, 2))):
            p.append(P('pt%d' % i, (x, 3, z), (x + 2, 6, z + 2), G))
        p.append(P('gem', (-1, 1, -4.5), (1, 3, -4), glow('#ff5a4a'), outline=False))
        return p
    if k == 9:   # 地底帝国の印章
        return [P('grip', (-1.5, 4, -1.5), (1.5, 9, 1.5), metal('#3a3e48')), P('stamp', (-4, 0, -4), (4, 4, 4), G),
                P('mark', (-2, 4, -4.5), (2, 4.5, -4), solid('#c8343a'), outline=False)]
    if k == 10:  # 虹の羽根
        p = [P('quill', (-0.5, 0, -0.5), (0.5, 12, 0.5), solid('#f0f0f4'))]
        for i, col in enumerate(('#ff5a4a', '#ffd24a', '#7dff8a', '#4fb0e0', '#a07aff')):
            p.append(P('vane%d' % i, (-3, 3 + i * 2, -0.25), (3, 5 + i * 2, 0.25), solid(col), outline=False))
        return p
    # 11 ハンターの涙
    return [P('drop', (-2, 0, -2), (2, 5, 2), glass('#9ad8f0')), P('tip', (-1, 5, -1), (1, 8, 1), glass('#9ad8f0')),
            P('core', (-1, 1, -1), (1, 3, 1), glow('#c8f0ff'), outline=False)]


for _k in range(12):
    MODELS['artifact_%d' % _k] = (lambda k=_k: artifact(k))


def elevator_cage():
    """施設：エレベーター（鉄の枠のかご・格子の扉・上の滑車と鎖・横の操作盤とランプ）。前 = -Z、床の中心が原点。"""
    F = metal('#4a4e56'); L = metal('#6a7486', rivets=False)
    p = [P('floor', (-14, 0, -14), (14, 2, 14), metal('#3a3e48')), P('roof', (-14, 40, -14), (14, 42, 14), F)]
    for i, (x, z) in enumerate(((-14, -14), (12, -14), (-14, 12), (12, 12))):
        p.append(P('post%d' % i, (x, 2, z), (x + 2, 40, z + 2), F))
    for i in range(6):
        p.append(P('bar%d' % i, (-12 + i * 4.5, 2, -13.5), (-11 + i * 4.5, 38, -12.5), L))
    p += [P('gate_top', (-12, 36, -14), (12, 38, -12), F), P('gate_mid', (-12, 18, -14), (12, 20, -12), F),
          P('pulley', (-4, 44, -4), (4, 50, 4), metal('#c89a2a', rivets=False)), P('beam', (-16, 42, -1), (16, 44, 1), F),
          P('chainL', (-3, 42, -0.5), (-2, 64, 0.5), metal('#8a8e9a', rivets=False)), P('chainR', (2, 42, -0.5), (3, 64, 0.5), metal('#8a8e9a', rivets=False)),
          P('panel', (14, 14, -6), (17, 26, 0), metal('#3a3e48')), P('lampG', (17, 22, -5), (18, 24, -3), glow('#7dff8a'), outline=False),
          P('lampR', (17, 17, -5), (18, 19, -3), glow('#ff5a4a'), outline=False), P('lever', (17, 19, -2), (19, 21, -1), metal('#c8343a', rivets=False))]
    return p


MODELS['elevator_cage'] = elevator_cage
