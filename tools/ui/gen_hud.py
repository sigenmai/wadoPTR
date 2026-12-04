"""HUD のドット絵アトラス（ダンジョンズ風：太い黒ふち・石と木の枠・金の縁・あざやかなアイコン）。

python3 tools/ui/gen_hud.py Assets/BlockWorld/Textures
  hud_atlas.png  … 512x512（点で拡大する。Unity の HudBuilder が読み込み設定を直す）
  hud_atlas.json … {"size":[512,512], "sprites":{名前:[x,y,w,h]}}（左上原点のピクセル）
"""
import json, os, sys
import numpy as np
from PIL import Image

W = H = 512
atlas = np.zeros((H, W, 4), np.uint8)
sprites = {}
cursor = [0, 0, 0]   # x, y, 行の高さ


def hx(h):
    h = h.lstrip('#'); return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], np.uint8)


OUT = hx('#120c0a')


class C:
    """1 枚の絵（ピクセル単位で描く）。"""
    def __init__(self, w, h):
        self.w, self.h = w, h
        self.a = np.zeros((h, w, 4), np.uint8)

    def px(self, x, y, c, a=255):
        if 0 <= x < self.w and 0 <= y < self.h:
            self.a[y, x, :3] = c; self.a[y, x, 3] = a

    def rect(self, x0, y0, x1, y1, c, a=255):
        for y in range(max(0, y0), min(self.h, y1 + 1)):
            for x in range(max(0, x0), min(self.w, x1 + 1)): self.px(x, y, c, a)

    def disc(self, cx, cy, r, c, a=255):
        for y in range(self.h):
            for x in range(self.w):
                if (x + 0.5 - cx) ** 2 + (y + 0.5 - cy) ** 2 <= r * r: self.px(x, y, c, a)

    def ring(self, cx, cy, r0, r1, c):
        for y in range(self.h):
            for x in range(self.w):
                d = ((x + 0.5 - cx) ** 2 + (y + 0.5 - cy) ** 2) ** 0.5
                if r0 <= d <= r1: self.px(x, y, c)

    def outline(self, c=OUT):
        """不透明な所のまわりに 1px の黒ふち。"""
        m = self.a[..., 3] > 0
        o = np.zeros_like(m)
        o[1:] |= m[:-1]; o[:-1] |= m[1:]; o[:, 1:] |= m[:, :-1]; o[:, :-1] |= m[:, 1:]
        o &= ~m
        self.a[o, :3] = c; self.a[o, 3] = 255

    def art(self, rows, pal, ox=0, oy=0):
        for y, row in enumerate(rows):
            for x, ch in enumerate(row):
                if ch != '.': self.px(ox + x, oy + y, hx(pal[ch]))


def put(name, c):
    x, y, rowh = cursor
    if x + c.w > W: x, y, rowh = 0, y + rowh + 1, 0
    atlas[y:y + c.h, x:x + c.w] = c.a
    sprites[name] = [x, y, c.w, c.h]
    cursor[:] = [x + c.w + 1, y, max(rowh, c.h)]


# ---- 体力の玉（ダンジョンズの赤い玉）----
def orb_parts():
    n = 48; cx = cy = n / 2
    back = C(n, n); back.disc(cx, cy, 20, hx('#1a0a0c')); back.disc(cx, cy + 2, 17, hx('#240e12'))
    put('orb_back', back)
    liq = C(n, n)
    for y in range(n):
        for x in range(n):
            d = ((x + 0.5 - cx) ** 2 + (y + 0.5 - cy) ** 2) ** 0.5
            if d <= 19.5:
                t = y / n
                col = hx('#ff5a4a') if d < 6 and y < cy else hx('#e0262a') if t < 0.55 else hx('#b0141e') if t < 0.8 else hx('#7a0a14')
                if (x + y) % 7 == 0 and t > 0.5: col = hx('#c81c24')
                liq.px(x, y, col)
    put('orb_liquid', liq)
    shine = C(n, n)
    for (x, y, a) in ((15, 12, 200), (16, 11, 230), (17, 11, 200), (14, 13, 160), (14, 14, 120), (18, 10, 150), (19, 10, 110), (30, 33, 70), (31, 32, 60)):
        shine.px(x, y, hx('#ffffff'), a)
    shine.rect(13, 15, 13, 18, hx('#ffffff'), 80)
    put('orb_shine', shine)
    m = 56; c2 = m / 2
    fr = C(m, m)
    fr.ring(c2, c2, 20.5, 25.5, hx('#5a5048'))       # 石の輪
    fr.ring(c2, c2, 20.5, 21.5, hx('#2e2620'))
    fr.ring(c2, c2, 24.5, 25.5, hx('#3a3028'))
    for y in range(m):
        for x in range(m):
            d = ((x + 0.5 - c2) ** 2 + (y + 0.5 - c2) ** 2) ** 0.5
            if 21.5 < d < 24.5 and y < c2 - 4: fr.px(x, y, hx('#7a6e62'))   # 上が明るい
    for ang in range(0, 360, 45):                    # 金の鋲
        import math
        x = c2 + math.cos(math.radians(ang)) * 23; y = c2 + math.sin(math.radians(ang)) * 23
        fr.rect(int(x) - 1, int(y) - 1, int(x), int(y), hx('#e0b040')); fr.px(int(x) - 1, int(y) - 1, hx('#fff0a0'))
    fr.rect(int(c2) - 6, m - 6, int(c2) + 5, m - 3, hx('#c8962a'))   # 下の金具
    fr.rect(int(c2) - 5, m - 6, int(c2) + 4, m - 6, hx('#f0c850'))
    fr.outline()
    put('orb_frame', fr)


# ---- 枠 ----
def slot(name, gold=False, light=False):
    """light：HUD の道具・ツルハシの枠（明るい羊皮紙の中。暗い色のツルハシや道具が沈まない）。"""
    n = 28
    c = C(n, n)
    c.rect(1, 1, n - 2, n - 2, hx('#e0b040') if gold else hx('#4a4038'))
    c.rect(2, 2, n - 3, 2, hx('#fff0a0') if gold else hx('#6a5e52'))
    c.rect(3, 3, n - 4, n - 4, hx('#d8c49a') if light else hx('#1c1614'))
    c.rect(3, 3, n - 4, 4, hx('#b8a27a') if light else hx('#2a221e'))
    if light: c.rect(3, n - 5, n - 4, n - 4, hx('#eadcb8'))
    if gold:
        for (x, y) in ((1, 1), (n - 2, 1), (1, n - 2), (n - 2, n - 2)): c.rect(x - 1, y - 1, x + 1, y + 1, hx('#fff0a0'))
    c.outline()
    put(name, c)


def plate(name, w, h, wood=False, gold=True):
    """札（石か木の板に金の縁）。"""
    c = C(w, h)
    base, light, dark = (hx('#5a3a22'), hx('#7a5230'), hx('#3a2414')) if wood else (hx('#2a2422'), hx('#3e3632'), hx('#1a1514'))
    c.rect(1, 1, w - 2, h - 2, base)
    c.rect(1, 1, w - 2, 1, light)
    c.rect(1, h - 2, w - 2, h - 2, dark)
    if wood:
        for y in range(3, h - 2, 4): c.rect(2, y, w - 3, y, dark)
    if gold:
        c.rect(0, 0, w - 1, 0, hx('#c8962a')); c.rect(0, h - 1, w - 1, h - 1, hx('#8a6418'))
        c.rect(0, 0, 0, h - 1, hx('#c8962a')); c.rect(w - 1, 0, w - 1, h - 1, hx('#8a6418'))
        for (x, y) in ((0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1)): c.px(x, y, hx('#fff0a0'))
    c.outline()
    put(name, c)


def bar(name, w, h, col, hi):
    c = C(w, h); c.rect(0, 0, w - 1, h - 1, hx(col)); c.rect(0, 0, w - 1, 0, hx(hi)); put(name, c)


def ribbon():
    """知らせの帯（両端が燕尾の布、上下の縁に金の糸）。"""
    w, h = 220, 40
    c = C(w, h)
    for x in range(w):
        for y in range(1, h - 1):
            edge = min(x, w - 1 - x)
            if edge < 10 and abs(y - h / 2) < (10 - edge) * 1.1 and edge < 6: continue   # 燕尾の切れ込み
            c.px(x, y, hx('#3e2844') if y < 4 or y > h - 5 else hx('#2a1a2e'))
        if 8 <= x <= w - 9:
            c.px(x, 2, hx('#c8962a')); c.px(x, h - 3, hx('#c8962a'))
    c.outline()
    put('ribbon', c)


def banner():
    w, h = 180, 44
    c = C(w, h)
    c.rect(4, 6, w - 5, h - 7, hx('#7a1a1a'))
    c.rect(4, 6, w - 5, 8, hx('#a02a24'))
    c.rect(4, h - 9, w - 5, h - 7, hx('#5a1010'))
    c.rect(4, 4, w - 5, 5, hx('#e0b040')); c.rect(4, h - 6, w - 5, h - 5, hx('#c8962a'))
    for x in (0, 1, 2, 3): c.rect(x, 8 + x, x, h - 9 - x, hx('#5a1010'))
    for x in (0, 1, 2, 3): c.rect(w - 1 - x, 8 + x, w - 1 - x, h - 9 - x, hx('#5a1010'))
    c.outline()
    put('banner', c)


# ---- 16x16 のアイコン ----
ICON = {
    'hourglass': (['..111111111111..', '..122222222221..', '...1333333331...', '...1333333331...', '....13333331....', '.....133331.....', '......1331......', '.......11.......',
                   '......1441......', '.....144441.....', '....14444441....', '...1444444441...', '...1444444441...', '..122222222221..', '..111111111111..', '................'],
                  {'1': '#3a2414', '2': '#c8962a', '3': '#f0d890', '4': '#e0b040'}),
    'coin': (['.....111111.....', '...1122222211...', '..122333333221..', '.12233444333221.', '.12334433443321.', '1233443333443321', '1233433333343321', '1233433333343321',
              '1233433333343321', '1233443333443321', '.12334433443321.', '.12233444333221.', '..122333333221..', '...1122222211...', '.....111111.....', '................'],
             {'1': '#5a3a0a', '2': '#c8962a', '3': '#f0c850', '4': '#fff0a0'}),
    'backpack': (['.....111111.....', '....12222221....', '...1233333321...', '..123444444321..', '..134444444431..', '.13444555544431.', '.13445666654431.', '.13445666654431.',
                  '.13444555544431.', '.13444444444431.', '.13444444444431.', '.13477777777431.', '.13477777777431.', '.13444444444431.', '..133333333331..', '...111111111111.'],
                 {'1': '#2a1a0e', '2': '#5a3a22', '3': '#6a4428', '4': '#8a5a34', '5': '#3a2414', '6': '#e0b040', '7': '#a87040'}),
    'heart': (['................', '..1111....1111..', '.122221..122221.', '12233221122332 1'.replace(' ', '2'), '1233332222333321', '1233333333333321', '1223333333333221', '.12233333333221.',
               '..122333333221..', '...1223333221...', '....12233221....', '.....122221.....', '......1221......', '.......11.......', '................', '................'],
              {'1': '#3a0a0e', '2': '#c81c24', '3': '#ff5a4a'}),
    'skull': (['....11111111....', '...1222222221...', '..122222222221..', '.12222222222221.', '.12211222211221.', '.12111122111121.', '.12111122111121.', '.12222211222221.',
               '..122221122221..', '...1222222221...', '...1212121211...', '...1121212121...', '....11111111....', '................', '................', '................'],
              {'1': '#2a2220', '2': '#e8e0cc'}),
    'gem': (['................', '....11111111....', '...1222332221...', '..122233332221..', '.11111111111111.', '.12233444433221.', '..122344443221..', '...1223443221...',
             '....12234221....', '.....122221.....', '......1221......', '.......11.......', '................', '................', '................', '................'],
            {'1': '#3a0a5a', '2': '#a02ae0', '3': '#d070ff', '4': '#ffd8ff'}),
}

PICK = ['#8a5a34', '#c06a34', '#b8bcc4', '#e0b040', '#6ae0f0']


def laser_icon():
    """採掘レーザー：持ち手と銃身、先からピンクの光。"""
    c = C(16, 16)
    for i in range(6): c.px(3 + i, 13 - i, hx('#6a4428')); c.px(4 + i, 13 - i, hx('#8a5a34'))
    c.rect(6, 4, 11, 8, hx('#4a4e56')); c.rect(7, 5, 10, 7, hx('#6ae0f0'))
    c.rect(11, 5, 12, 7, hx('#2a2a30'))
    for i in range(3): c.px(13 + i, 6 - i, hx('#ff5ad8'))
    c.px(13, 6, hx('#ffe0f8'))
    c.outline()
    return c


def pickaxe_icon(head, drill=False, reinforced=False):
    c = C(16, 16)
    for i in range(11): c.px(3 + i, 13 - i, hx('#6a4428')); c.px(4 + i, 13 - i, hx('#8a5a34'))
    if drill:
        c.rect(7, 2, 13, 8, hx('#4a4e56')); c.rect(8, 3, 12, 7, hx(head))
        for i in range(5): c.px(13 + (i > 2), 4 + i // 2, hx('#e0e0e8'))
    else:
        for i in range(9): c.px(5 + i, 3 + (i - 4) ** 2 // 5, hx(head))
        for i in range(9): c.px(5 + i, 4 + (i - 4) ** 2 // 5, hx(head))
        c.px(4, 5, hx(head)); c.px(14, 5, hx(head))
        if reinforced:
            c.rect(8, 3, 10, 5, hx('#4a4e56')); c.px(9, 4, hx('#ffd84a'))
    c.outline()
    return c


def simple_icon(draw):
    c = C(16, 16); draw(c); c.outline(); return c


def item_icons():
    # 道具（BackpackMath.ITEM_*：3 目印 4 フック 5 パッド 6 ジップ 7 はしご 8 松明 9 支え木 10 爆薬 11 燃料 12 弁当 13 煙玉 14 笛）
    def marker(c):
        c.rect(4, 9, 11, 13, hx('#6a6670')); c.rect(5, 8, 10, 8, hx('#7a7680')); c.rect(7, 2, 8, 8, hx('#ffd24a')); c.px(7, 1, hx('#fff6c0'))
    def hook(c):
        c.rect(2, 9, 10, 11, hx('#4a4e56')); c.rect(3, 12, 5, 14, hx('#8a5a34')); c.rect(10, 7, 12, 13, hx('#b8bcc4')); c.px(13, 6, hx('#b8bcc4')); c.px(13, 14, hx('#b8bcc4'))
        c.rect(6, 6, 9, 8, hx('#b08a50'))
    def pad(c):
        c.rect(1, 10, 14, 13, hx('#4a4e56')); c.rect(3, 8, 12, 9, hx('#c8a040'))
        for y in range(4): c.rect(7 - y, 2 + y, 8 + y, 2 + y, hx('#7dff8a'))
        c.rect(6, 6, 9, 7, hx('#7dff8a'))
    def zip_(c):
        c.rect(1, 3, 2, 14, hx('#6a4428')); c.rect(13, 7, 14, 14, hx('#6a4428'))
        for i in range(12): c.px(2 + i, 3 + i // 3, hx('#e0c080'))
        c.rect(6, 6, 8, 9, hx('#b8bcc4'))
    def ladder(c):
        c.rect(3, 1, 4, 14, hx('#8a5a34')); c.rect(11, 1, 12, 14, hx('#8a5a34'))
        for y in (3, 6, 9, 12): c.rect(5, y, 10, y, hx('#c09460'))
    def torch(c):
        c.rect(7, 7, 8, 14, hx('#8a5a34')); c.rect(6, 5, 9, 7, hx('#8a6a3a')); c.rect(6, 2, 9, 4, hx('#ffb43a')); c.rect(7, 1, 8, 3, hx('#fff2b0'))
    def support(c):
        c.rect(6, 2, 9, 13, hx('#6a4428')); c.rect(3, 1, 12, 2, hx('#3a2414')); c.rect(3, 13, 12, 14, hx('#3a2414'))
    def bomb(c):
        c.disc(7.5, 9.5, 5, hx('#2a2a30')); c.px(6, 7, hx('#6a6a78')); c.rect(7, 3, 8, 4, hx('#b08a50')); c.px(9, 2, hx('#ffb04a')); c.px(10, 1, hx('#fff2b0'))
    def fuel(c):
        c.rect(4, 3, 11, 14, hx('#c8343a')); c.rect(5, 4, 6, 13, hx('#e05a5a')); c.rect(9, 1, 10, 2, hx('#4a4e56')); c.rect(5, 1, 8, 2, hx('#4a4e56'))
    def food(c):
        c.rect(2, 7, 13, 12, hx('#9e7343')); c.rect(2, 6, 13, 7, hx('#2f6fc4')); c.rect(6, 4, 9, 6, hx('#2f6fc4')); c.rect(4, 9, 11, 10, hx('#f2ead6'))
    def smoke(c):
        c.disc(7.5, 9.5, 4.5, hx('#8a8a92')); c.disc(5, 5, 2.5, hx('#b4b4bc')); c.disc(10, 4, 2, hx('#c8c8d0')); c.rect(7, 4, 8, 5, hx('#3a2414'))
    def whistle(c):
        c.rect(3, 7, 12, 10, hx('#e0b040')); c.rect(3, 7, 12, 7, hx('#fff0a0')); c.rect(12, 8, 14, 9, hx('#e0b040')); c.rect(4, 4, 5, 6, hx('#c8343a')); c.rect(5, 2, 7, 3, hx('#c8343a'))
    # 部品（15 木の部材 16 火薬 17 バネ 18 ロープ 19 古い笛）
    def p_wood(c):
        for i, y in enumerate((5, 8, 11)): c.rect(2 + i % 2, y, 13 - (i + 1) % 2, y + 2, hx('#b8834e' if i % 2 else '#9e7343'))
        c.rect(4, 4, 5, 14, hx('#c8343a')); c.rect(10, 4, 11, 14, hx('#c8343a'))
    def p_powder(c):
        c.rect(4, 6, 11, 14, hx('#3a3a42')); c.rect(5, 4, 10, 5, hx('#2a2a30')); c.rect(5, 5, 10, 5, hx('#c89a3a')); c.rect(6, 9, 9, 11, hx('#c8343a'))
    def p_spring(c):
        for y in (3, 6, 9, 12): c.rect(3, y, 12, y + 1, hx('#d0d4dc')); c.px(3, y, hx('#8a8e96'))
        c.rect(7, 2, 8, 14, hx('#4a4e56'))
    def p_rope(c):
        c.disc(7.5, 9, 5.5, hx('#c8a46a')); c.disc(7.5, 9, 3.2, hx('#a8844a')); c.disc(7.5, 9, 1.5, hx('#5a4428')); c.rect(12, 12, 14, 13, hx('#c8a46a'))
    def p_relic(c):
        c.rect(3, 7, 12, 10, hx('#5f8a6a')); c.rect(3, 7, 12, 7, hx('#8ab89a')); c.rect(12, 8, 14, 9, hx('#5f8a6a')); c.rect(4, 4, 5, 6, hx('#e0b040')); c.rect(9, 11, 12, 13, hx('#d8c49a'))
    return {3: marker, 4: hook, 5: pad, 6: zip_, 7: ladder, 8: torch, 9: support, 10: bomb, 11: fuel, 12: food, 13: smoke, 14: whistle,
            15: p_wood, 16: p_powder, 17: p_spring, 18: p_rope, 19: p_relic}


def artifact_icons():
    """遺物（ArtifactMath：0 ランプ 1 苔の歯車 2 羅針盤 3 真珠 4 溶岩の心臓 5 金槌 6 深淵の目 7 星の欠片 8 歯車の王冠 9 帝国の印章 10 虹の羽根 11 ハンターの涙）。"""
    def gear(c, cx, cy, r, col, hole):
        for k in range(8):
            import math
            a = k * math.pi / 4; c.rect(int(cx + math.cos(a) * r) - 1, int(cy + math.sin(a) * r) - 1, int(cx + math.cos(a) * r), int(cy + math.sin(a) * r), hx(col))
        c.disc(cx, cy, r - 0.8, hx(col)); c.disc(cx, cy, hole, hx(OUT_HOLE))
    def lamp(c):
        c.rect(6, 1, 9, 2, hx('#4a4e56')); c.rect(4, 3, 11, 4, hx('#6a5a3a')); c.rect(4, 5, 11, 11, hx('#3a3e46'))
        c.rect(5, 5, 10, 11, hx('#ffb43a')); c.rect(6, 6, 9, 9, hx('#fff2b0')); c.rect(4, 12, 11, 14, hx('#6a5a3a'))
    def mossy(c):
        gear(c, 7.5, 8.5, 6, '#8a8e96', 2)
        for (x, y) in ((3, 5), (4, 4), (5, 3), (4, 5), (3, 6), (10, 12), (11, 11), (10, 11), (12, 10), (12, 6), (2, 9), (2, 10), (3, 11)): c.px(x, y, hx('#5ac85a'))
        for (x, y) in ((6, 12), (11, 4), (4, 6), (9, 13), (2, 8)): c.px(x, y, hx('#2a8a3a'))
    def compass(c):
        c.disc(7.5, 8.5, 6.5, hx('#c89a3a')); c.disc(7.5, 8.5, 5.3, hx('#1e4a50')); c.rect(7, 0, 8, 2, hx('#c89a3a'))
        for i in range(4): c.px(7 + (i > 1), 4 + i, hx('#4fd8c8')); c.px(7 + (i > 1), 9 + i, hx('#d8e0e8'))
        c.px(7, 8, hx('#ffffff')); c.px(8, 8, hx('#ffffff'))
    def pearl(c):
        c.rect(2, 10, 13, 13, hx('#6a7a9a')); c.rect(3, 9, 12, 9, hx('#8a9aba'))
        c.disc(7.5, 7, 4.3, hx('#e8eef8')); c.disc(6.5, 6, 1.6, hx('#ffffff')); c.px(9, 9, hx('#b8c4dc')); c.px(10, 8, hx('#b8c4dc'))
    def heart(c):
        c.disc(5, 6, 3.4, hx('#c81c24')); c.disc(10, 6, 3.4, hx('#c81c24'))
        for y in range(7, 14): c.rect(1 + (y - 6), y, 14 - (y - 6), y, hx('#c81c24'))
        c.rect(5, 6, 6, 8, hx('#ffb43a')); c.rect(8, 8, 10, 9, hx('#ffb43a')); c.px(7, 10, hx('#ffe060')); c.px(4, 4, hx('#ff6a5a'))
    def hammer(c):
        for i in range(9): c.px(3 + i, 14 - i, hx('#6a4428')); c.px(4 + i, 14 - i, hx('#8a5a34'))
        for i in range(7): c.rect(6 + i, 1 + i - 2, 7 + i, 4 + i - 2, hx('#4a4e56'))
        for i in range(3): c.rect(6 + i, -1 + i, 7 + i, 2 + i, hx('#ff7a2a'))
        c.px(7, 0, hx('#ffd24a')); c.px(13, 6, hx('#8a8e96'))
    def eye(c):
        for x in range(1, 15):
            h = int(5 - abs(x - 7.5) ** 2 / 11.5)
            c.rect(x, 8 - h, x, 8 + h, hx('#2a1a3a'))
        c.disc(7.5, 8, 3.6, hx('#9a3aff')); c.disc(7.5, 8, 2.2, hx('#ff7aff')); c.rect(7, 6, 8, 10, hx('#0a0410'))
        c.px(6, 6, hx('#ffffff'))
    def star(c):
        pts = [(7, 1), (8, 1), (6, 3), (9, 3), (5, 5), (10, 5)]
        for y in range(1, 15):
            w = 1 + (y if y < 7 else 14 - y) // 2
            c.rect(7 - w + 1, y, 8 + w - 1, y, hx('#9ac0ff'))
        c.rect(7, 3, 8, 11, hx('#e8f0ff')); c.px(6, 5, hx('#ffffff')); c.px(11, 2, hx('#ffffff')); c.px(2, 12, hx('#ffffff'))
    def crown(c):
        c.rect(2, 8, 13, 13, hx('#c89a3a')); c.rect(2, 13, 13, 13, hx('#8a6a2a'))
        for x in (2, 7, 12): c.rect(x, 4, x + 1, 8, hx('#c89a3a'))
        for x in (2, 7, 12): c.rect(x, 2, x + 1, 3, hx('#ffe060'))
        c.rect(4, 10, 5, 11, hx('#4fd8c8')); c.rect(7, 10, 8, 11, hx('#c8343a')); c.rect(10, 10, 11, 11, hx('#4fd8c8')); c.rect(2, 8, 13, 8, hx('#ffe060'))
    def seal(c):
        c.disc(7.5, 8.5, 6.5, hx('#8a1c24')); c.disc(7.5, 8.5, 5, hx('#c8343a'))
        c.rect(5, 6, 10, 6, hx('#ffd24a')); c.rect(7, 6, 8, 11, hx('#ffd24a')); c.rect(5, 11, 10, 11, hx('#ffd24a'))
        c.px(2, 4, hx('#c8343a')); c.px(13, 13, hx('#c8343a'))
    def feather(c):
        cols = ['#ff5a4a', '#ffb43a', '#ffe060', '#7dff8a', '#4fd8c8', '#7a8aff', '#ff7aff']
        for i in range(10):
            y = 1 + i; w = 2 if i < 2 else 3 if i < 8 else 2
            c.rect(9 - w - i // 3, y, 9 + w - i // 3 - 1, y, hx(cols[i * 7 // 10]))
        for i in range(5): c.px(4 - i // 3 + 0, 11 + i // 1 if 11 + i < 16 else 15, hx('#e8e0d0'))
        for i in range(12): c.px(8 - i // 3, 2 + i, hx('#ffffff'))
    def tear(c):
        for y in range(1, 15):
            w = 0 if y < 3 else min(5, (y - 1) // 2) if y < 11 else 5 - (y - 11)
            c.rect(7 - w, y, 8 + w, y, hx('#c81c24'))
        c.rect(5, 9, 6, 11, hx('#ff8a7a')); c.px(9, 12, hx('#ff5a4a')); c.px(7, 2, hx('#ff5a4a'))
    return [lamp, mossy, compass, pearl, heart, hammer, eye, star, crown, seal, feather, tear]


OUT_HOLE = '#120c0a'


ORES = {6: '#2a2a2e', 7: '#e07a3a', 8: '#d8c8b8', 9: '#e8ecf4', 10: '#4fd8c8', 11: '#ffd24a', 12: '#ff5a4a', 13: '#6ae0f0', 14: '#ff7aff', 25: '#9ac0ff', 66: '#ff5ad8'}


def ore_icon(col):
    c = C(16, 16)
    c.rect(2, 5, 13, 13, hx('#6a6670')); c.rect(3, 4, 12, 4, hx('#7a7680')); c.rect(2, 13, 13, 13, hx('#4a4852'))
    for (x, y) in ((4, 6), (8, 7), (10, 10), (5, 10), (11, 6)):
        c.rect(x, y, x + 1, y + 1, hx(col)); c.px(x, y, np.minimum(hx(col).astype(int) + 60, 255).astype(np.uint8))
    c.outline()
    return c


def hot_ore_icon():
    """高活性鉱石：暗い岩から突き出たピンクの光る結晶（ほかの鉱石と形で見分ける）。"""
    c = C(16, 16)
    c.rect(2, 10, 13, 13, hx('#4a4852')); c.rect(3, 9, 12, 10, hx('#5a5662'))
    for (x0, y0, x1, y1, col) in ((7, 2, 8, 9, '#ff5ad8'), (4, 5, 5, 9, '#d83ab0'), (10, 4, 11, 9, '#ff7ae4'), (12, 7, 12, 9, '#c02a9a')):
        c.rect(x0, y0, x1, y1, hx(col))
    for (x, y) in ((7, 2), (7, 3), (10, 4), (4, 5)): c.px(x, y, hx('#ffe0f8'))
    c.outline()
    return c


# ---- 配置（Unity の HudBuilder と確認画面が同じ物を読む）----
# 単位はメートル（頭の前 1.2m の板の上。+x 右・+y 上）。z は奥（小さいほど手前に描く）。
# group：mine = 鉱山の中だけ／root = いつも。pivot：c 真ん中・l 左端（ゲージ）。
PX = 0.0032   # アトラスの 1 ピクセルの大きさ（倍率 1 のとき）
K = 1.35      # HUD 全体の大きさ
LAYOUT = [
    # 名前, group, 親, スプライト, x, y, z, 倍率, pivot（いちばん上の物の倍率 K で全体の大きさ。子と文字は親の倍率に付いてくる）
    ['Orb', 'mine', '', '', 0.0, -0.39, 0.0, K, 'c'],
    ['OrbBack', 'mine', 'Orb', 'orb_back', 0, 0, 0.006, 1.0, 'c'],
    ['OrbLiquid', 'mine', 'Orb', 'orb_liquid', 0, 0, 0.004, 1.0, 'c'],
    ['OrbShine', 'mine', 'Orb', 'orb_shine', 0, 0, 0.003, 1.0, 'c'],
    ['OrbFrame', 'mine', 'Orb', 'orb_frame', 0, 0, 0.002, 1.0, 'c'],
    ['Slot0', 'mine', '', 'slot_hud_sel', -0.27, -0.40, 0.002, K, 'c'],
    ['Slot0Icon', 'mine', 'Slot0', 'item_3', 0, 0, 0.0, 1.35, 'c'],
    ['Slot1', 'mine', '', 'slot_hud', -0.385, -0.41, 0.002, K * 0.75, 'c'],
    ['Slot1Icon', 'mine', 'Slot1', 'item_7', 0, 0, 0.0, 1.35, 'c'],
    ['Slot2', 'mine', '', 'slot_hud', -0.475, -0.41, 0.002, K * 0.75, 'c'],
    ['Slot2Icon', 'mine', 'Slot2', 'item_12', 0, 0, 0.0, 1.35, 'c'],
    ['Dig', 'mine', '', '', 0.0, -0.215, 0.0, K, 'c'],
    ['DigBack', 'mine', 'Dig', 'bar_back', -0.1024, 0, 0.002, 1.0, 'l'],
    ['DigFill', 'mine', 'Dig', 'bar_dig', -0.1024, 0, 0.0, 1.0, 'l'],
    ['Timer', 'root', '', 'plate_timer', 0.0, 0.31, 0.002, K, 'c'],
    ['TimerIcon', 'root', 'Timer', 'hourglass', -0.125, 0, -0.001, 1.2, 'c'],
    ['Pick', 'root', '', 'slot_hud', 0.24, -0.40, 0.002, K, 'c'],
    ['PickIcon', 'root', 'Pick', 'pick_0', 0, 0, 0.0, 1.35, 'c'],
    ['WeaponIcon', 'root', 'Pick', 'sword_1', 0.038, 0.038, -0.002, 0.85, 'c'],
    ['Bag', 'root', '', 'plate_bag', 0.54, -0.37, 0.002, K, 'c'],   # ツルハシの枠と重ならない所（板の左端 0.34）
    ['BagIcon', 'root', 'Bag', 'backpack', -0.122, 0, -0.001, 1.15, 'c'],
    ['BagBack', 'root', 'Bag', 'bar_back', -0.09, 0, 0.0, 0.62, 'l'],
    ['BagFill', 'root', 'Bag', 'bar_fill', -0.09, 0, -0.001, 0.62, 'l'],
    ['Money', 'root', '', 'plate_money', 0.54, -0.445, 0.002, K, 'c'],
    ['MoneyIcon', 'root', 'Money', 'coin', -0.122, 0, -0.001, 1.15, 'c'],
    ['Ribbon', 'root', '', 'ribbon', 0.0, 0.15, 0.002, K, 'c'],
    ['Banner', 'root', '', 'banner', 0.0, 0.02, 0.002, K, 'c'],
    ['BannerIcon', 'root', 'Banner', 'art_6', 0.0, 0.1, -0.002, 2.6, 'c'],   # 遺物を見つけたとき：旗の上で跳ねる
] + [x for i in range(4) for x in (
    ['Feed%d' % i, 'root', '', 'plate_feed', 0.54, -0.23 + i * 0.095, 0.002, K, 'c'],
    ['Feed%dIcon' % i, 'root', 'Feed%d' % i, 'ore_11', -0.105, 0, -0.001, 1.1, 'c'])]
TEXTS = [
    # 名前, 親, x, y, 文字の大きさ（TMP）, 幅, 寄せ（c/l/r）, 太字
    ['TimerText', 'Timer', 0.025, 0.0, 0.55, 0.22, 'c', 1],
    ['MessageText', 'Ribbon', 0.0, 0.0, 0.40, 0.62, 'c', 0],
    ['LabelText', 'Dig', 0.0, 0.035, 0.36, 0.5, 'c', 0],
    ['Count0', 'Slot0', 0.028, -0.028, 0.34, 0.06, 'r', 1],
    ['Count1', 'Slot1', 0.028, -0.028, 0.34, 0.06, 'r', 1],
    ['Count2', 'Slot2', 0.028, -0.028, 0.34, 0.06, 'r', 1],
    ['KeyHint', 'Slot0', 0.0, -0.065, 0.26, 0.16, 'c', 0],
    ['BagText', 'Bag', 0.11, 0.0, 0.36, 0.08, 'c', 1],
    ['MoneyText', 'Money', 0.0, 0.0, 0.42, 0.2, 'l', 1],
    ['TitleText', 'Banner', 0.0, 0.0, 0.85, 0.55, 'c', 1],
] + [['Feed%dText' % i, 'Feed%d' % i, -0.075, 0.0, 0.36, 0.2, 'l', 0] for i in range(4)]


def main():
    out = sys.argv[1]
    orb_parts()
    slot('slot'); slot('slot_sel', gold=True)
    plate('plate_timer', 96, 24); plate('plate_bag', 92, 22, wood=True); plate('plate_money', 92, 22, wood=True)
    plate('plate_feed', 84, 20, gold=False); plate('plate_board', 64, 64, wood=True)
    bar('bar_back', 64, 6, '#1a1514', '#2a2220'); bar('bar_fill', 64, 6, '#e0b040', '#fff0a0'); bar('bar_red', 64, 6, '#c81c24', '#ff5a4a')
    bar('bar_dig', 64, 6, '#7dd8ff', '#e0f8ff')
    ribbon(); banner()
    t = C(16, 16); t.rect(0, 0, 15, 15, hx('#8a6a4a')); t.rect(1, 1, 14, 14, hx('#4a3628')); t.rect(1, 1, 14, 1, hx('#a07e5a')); put('tile', t)
    for name, (rows, pal) in ICON.items():
        c = C(16, 16); c.art(rows, pal); put(name, c)
    for t in range(13):
        head = PICK[min(t, 4)] if t < 5 else PICK[(t - 4) % 5 if t < 9 else min(4, 2 + (t - 9))]
        put('pick_%d' % t, laser_icon() if t == 12 else pickaxe_icon(head, drill=t >= 9, reinforced=5 <= t < 9))
    for k, f in item_icons().items(): put('item_%d' % k, simple_icon(f))
    for t, col in ((1, '#9e7343'), (2, '#c06a34'), (3, '#b8bcc4'), (4, '#e0b040'), (5, '#6ae0f0'), (6, '#9ac0ff')):
        def sw(c, col=col, t=t):
            for i in range(9): c.px(5 + i, 10 - i, hx(col)); c.px(6 + i, 10 - i, hx(col))
            c.px(14, 1, hx('#ffffff') if t == 6 else hx(col))
            c.rect(3, 9, 7, 10, hx('#e0b040') if t >= 4 else hx('#4a4e56'))
            c.rect(2, 11, 4, 13, hx('#3a2414')); c.px(1, 14, hx('#e0b040') if t >= 4 else hx('#4a4e56'))
        put('sword_%d' % t, simple_icon(sw))
    for o, col in ORES.items(): put('ore_%d' % o, hot_ore_icon() if o == 66 else ore_icon(col))
    slot('slot_hud', light=True); slot('slot_hud_sel', gold=True, light=True)   # 最後に足す（前の絵の場所を変えない）
    for k, f in enumerate(artifact_icons()): put('art_%d' % k, simple_icon(f))
    from icons_extra import all_extra
    for n, c in all_extra().items():
        if n not in sprites: put(n, c)   # 足りなかったアイコン（最後に足す）
    os.makedirs(out, exist_ok=True)
    Image.fromarray(atlas, 'RGBA').save(os.path.join(out, 'hud_atlas.png'))
    # 確認画面用（辞書・配列）と Unity の JsonUtility 用（名前の配列・物の配列）を両方
    names = list(sprites)
    data = {'size': [W, H], 'sprites': sprites, 'px': PX, 'items': LAYOUT, 'texts': TEXTS,
            'spriteNames': names, 'spriteRects': [v for n in names for v in sprites[n]],
            'itemsU': [dict(zip(('name', 'group', 'parent', 'sprite', 'x', 'y', 'z', 's', 'pivot'), r)) for r in LAYOUT],
            'textsU': [dict(zip(('name', 'parent', 'x', 'y', 'size', 'width', 'align', 'bold'), r)) for r in TEXTS]}
    json.dump(data, open(os.path.join(out, 'hud_atlas.json'), 'w'), ensure_ascii=False, separators=(',', ':'))
    print(len(sprites), 'sprites, used height', cursor[1] + cursor[2])


if __name__ == '__main__':
    main()
