"""足りなかったアイコン（16x16 のドット絵）：遺物のかけら・モジュール・施設・イベント・縛り・★6 の姿・シーズン・大きな鉱石・剣なし。
gen_hud.py と gen_shop.py が最後に足す（前の絵の場所を変えない）。"""
import numpy as np
from gen_hud import C, hx, artifact_icons, simple_icon

K = hx('#120c0a')


def _new():
    return C(16, 16)


def _done(c):
    c.outline(); return c


def _line(c, x0, y0, x1, y1, col):
    n = max(abs(x1 - x0), abs(y1 - y0), 1)
    for i in range(n + 1):
        c.px(round(x0 + (x1 - x0) * i / n), round(y0 + (y1 - y0) * i / n), col)


def _ban(c):
    """縛り：右下に赤い丸の禁止の印。"""
    c.ring(11.5, 11.5, 2.6, 3.8, hx('#e0302a')); _line(c, 9, 14, 14, 9, hx('#e0302a'))


# ---- 遺物のかけら：遺物の絵を割って暗くし、ひびを入れる ----
def fragment_icons():
    out = []
    for f in artifact_icons():
        c = simple_icon(f)
        a = c.a.astype(int)
        for y in range(16):
            for x in range(16):
                if a[y, x, 3] == 0: continue
                if x + y > 17: c.a[y, x, 3] = 0                       # 右下を欠く
                elif x + y in (15, 16) or (x == 7 and y < 9): c.a[y, x, :3] = K   # ひび
                else: c.a[y, x, :3] = (a[y, x, :3] * 0.8).astype(np.uint8)
        out.append(c)
    return out


# ---- モジュール（1..9）----
def module_icons():
    d = {}
    def compress(c):
        c.rect(3, 4, 12, 13, hx('#8a6a3a')); c.rect(4, 5, 11, 12, hx('#b08a50'))
        _line(c, 7, 1, 7, 4, hx('#e0e0e8')); _line(c, 5, 2, 7, 4, hx('#e0e0e8')); _line(c, 9, 2, 7, 4, hx('#e0e0e8'))
        _line(c, 7, 13, 7, 15, hx('#e0e0e8'))
    def pouch(c):
        c.rect(3, 5, 12, 13, hx('#6a4a2a')); c.rect(3, 5, 12, 7, hx('#8a6234')); c.rect(7, 7, 8, 9, hx('#e0b040'))
    def magnet(c):
        c.rect(3, 3, 5, 11, hx('#d8343a')); c.rect(10, 3, 12, 11, hx('#3a6ad8')); c.rect(3, 11, 12, 13, hx('#9aa0aa'))
        c.rect(3, 3, 5, 4, hx('#e8ecf4')); c.rect(10, 3, 12, 4, hx('#e8ecf4'))
    def detector(c):
        c.disc(8, 9, 5, hx('#2a3a2a')); c.ring(8, 9, 4, 5.2, hx('#7dff8a')); c.ring(8, 9, 1.5, 2.4, hx('#7dff8a'))
        _line(c, 8, 9, 11, 6, hx('#c8ffd0')); c.rect(7, 1, 8, 4, hx('#9aa0aa'))
    def silencer(c):
        for y in range(3, 14, 2): c.rect(3, y, 12, y, hx('#5a5e6a'))
        for y in range(4, 14, 2): c.rect(3, y, 12, y, hx('#8a8e9a'))
    def frame(c):
        _line(c, 3, 3, 12, 3, hx('#c8ccd4')); _line(c, 3, 12, 12, 12, hx('#c8ccd4')); _line(c, 3, 3, 3, 12, hx('#c8ccd4')); _line(c, 12, 3, 12, 12, hx('#c8ccd4'))
        _line(c, 3, 3, 12, 12, hx('#9aa0aa')); _line(c, 12, 3, 3, 12, hx('#9aa0aa'))
    def insurance(c):
        c.rect(3, 6, 12, 13, hx('#3a6ad8')); c.rect(3, 6, 12, 7, hx('#5a8af0')); c.rect(6, 4, 9, 6, hx('#9aa0aa'))
        c.rect(7, 8, 8, 12, hx('#ffffff')); c.rect(5, 9, 10, 10, hx('#ffffff'))
    def battery(c):
        c.rect(4, 4, 11, 13, hx('#3a3e48')); c.rect(6, 2, 9, 3, hx('#9aa0aa')); c.rect(5, 8, 10, 12, hx('#7dff8a')); c.rect(5, 5, 10, 7, hx('#2a5a32'))
    def cooler(c):
        c.rect(5, 2, 10, 13, hx('#9ad8f0')); c.rect(6, 3, 9, 12, hx('#4fb0e0')); c.rect(5, 1, 10, 2, hx('#3a3e48'))
        for (x, y) in ((7, 5), (8, 8), (7, 10)): c.px(x, y, hx('#ffffff'))
    for k, f in enumerate((compress, pouch, magnet, detector, silencer, frame, insurance, battery, cooler), 1):
        c = _new(); f(c); d[k] = _done(c)
    return d


# ---- 施設（0 道具屋・1 倉庫・2 工房・3 エレベーター・4 医務室・5 見張り台）----
def facility_icons():
    def shop(c):
        _line(c, 3, 12, 11, 4, hx('#8a5a34')); c.rect(9, 2, 13, 4, hx('#b8bcc4')); c.rect(2, 3, 5, 5, hx('#b8bcc4'))
    def storage(c):
        c.rect(2, 5, 13, 13, hx('#8a5a34')); c.rect(2, 5, 13, 7, hx('#a87040')); c.rect(7, 7, 8, 9, hx('#e0b040')); c.rect(2, 9, 13, 9, hx('#4a3020'))
    def workshop(c):
        c.rect(2, 8, 13, 10, hx('#5a5e6a')); c.rect(4, 10, 6, 13, hx('#4a4e56')); c.rect(9, 10, 11, 13, hx('#4a4e56'))
        c.rect(6, 3, 9, 7, hx('#8a8e9a')); c.rect(7, 1, 8, 3, hx('#8a5a34'))
    def elevator(c):
        c.rect(3, 1, 12, 14, hx('#3a3e48')); c.rect(4, 2, 11, 13, hx('#6a7486')); c.rect(7, 2, 8, 13, hx('#2a2e36'))
        c.px(6, 4, hx('#ffd24a')); c.px(5, 5, hx('#ffd24a')); c.px(6, 5, hx('#ffd24a')); c.px(9, 11, hx('#ffd24a')); c.px(9, 10, hx('#ffd24a')); c.px(10, 10, hx('#ffd24a'))
    def infirmary(c):
        c.rect(2, 2, 13, 13, hx('#f0f0f4')); c.rect(6, 4, 9, 11, hx('#e0302a')); c.rect(4, 6, 11, 9, hx('#e0302a'))
    def lookout(c):
        c.rect(5, 6, 6, 14, hx('#8a5a34')); c.rect(9, 6, 10, 14, hx('#8a5a34')); c.rect(3, 4, 12, 6, hx('#a87040'))
        c.rect(4, 1, 11, 3, hx('#c8343a')); c.disc(8, 10, 1.4, hx('#ffd24a'))
    out = []
    for f in (shop, storage, workshop, elevator, infirmary, lookout):
        c = _new(); f(c); out.append(_done(c))
    return out


# ---- イベント 12（0..11）----
def event_icons():
    def nug(c, x, y, col):
        c.rect(x, y, x + 2, y + 1, hx(col)); c.px(x, y, np.minimum(hx(col).astype(int) + 60, 255).astype(np.uint8))
    def rock(c):
        c.rect(1, 6, 14, 14, hx('#5a5662')); c.rect(2, 5, 13, 6, hx('#6a6670'))
    def gold(c): rock(c); [nug(c, x, y, '#ffd24a') for (x, y) in ((3, 7), (8, 8), (5, 11), (10, 11), (11, 6))]
    def flood(c):
        for y, col in ((6, '#4fb0e0'), (9, '#3a8ad0'), (12, '#2a6ab0')):
            for x in range(1, 15): c.px(x, y + (1 if (x // 2) % 2 else 0), hx(col)); c.px(x, y + 1 + (1 if (x // 2) % 2 else 0), hx(col))
    def coal(c): rock(c); [nug(c, x, y, '#2a2a2e') for (x, y) in ((3, 7), (6, 9), (9, 7), (4, 11), (8, 12), (11, 10))]
    def chests(c):
        for ox in (1, 8):
            c.rect(ox, 7, ox + 6, 13, hx('#8a5a34')); c.rect(ox, 7, ox + 6, 9, hx('#a87040')); c.px(ox + 3, 10, hx('#ffd24a'))
    def teal(c):
        for (x, h) in ((3, 6), (6, 10), (9, 8), (12, 5)): c.rect(x, 14 - h, x + 1, 14, hx('#4fd8c8')); c.px(x, 14 - h, hx('#c8fff8'))
    def price(c):
        c.disc(7, 9, 5, hx('#e0b040')); c.disc(7, 9, 3.5, hx('#f0c247')); _line(c, 11, 6, 14, 2, hx('#7dff8a')); _line(c, 12, 2, 14, 2, hx('#7dff8a')); _line(c, 14, 2, 14, 4, hx('#7dff8a'))
    def vault(c):
        c.disc(8, 8, 6.5, hx('#5a5e6a')); c.ring(8, 8, 5, 6.5, hx('#8a8e9a')); c.disc(8, 8, 2, hx('#e0b040'))
        for a in range(0, 360, 90):
            import math; _line(c, 8, 8, round(8 + 4 * math.cos(math.radians(a))), round(8 + 4 * math.sin(math.radians(a))), hx('#3a3e48'))
    def silver(c):
        for x in range(1, 15): c.px(x, 11, hx('#4fb0e0')); c.px(x, 12, hx('#3a8ad0'))
        for (x, y) in ((3, 8), (8, 7), (12, 9)): nug(c, x, y, '#e8ecf4')
    def hall(c):
        c.ring(8, 14, 6, 7.5, hx('#5a5662'))
        for (x, h) in ((4, 4), (7, 7), (10, 5)): c.rect(x, 14 - h, x + 1, 14, hx('#ff7aff')); c.px(x, 14 - h, hx('#ffe0ff'))
    def crater(c):
        c.ring(8, 11, 3, 5.5, hx('#4a4852')); c.disc(8, 11, 2.5, hx('#9ac0ff'))
        _line(c, 13, 1, 9, 6, hx('#ffd24a')); c.px(14, 0, hx('#fff0a0'))
    def rainbow(c):
        for i, col in enumerate(('#ff5a4a', '#ffb04a', '#ffe84a', '#7dff8a', '#4fb0e0', '#a07aff')):
            c.ring(8, 14, 9 - i, 9.9 - i, hx(col))
    def nest(c):
        c.disc(8, 9, 6, hx('#3a2a1e')); c.disc(8, 9, 4, hx('#1a1210')); c.px(6, 8, hx('#ff3a2a')); c.px(10, 8, hx('#ff3a2a'))
    out = []
    for f in (gold, flood, coal, chests, teal, price, vault, silver, hall, crater, rainbow, nest):
        c = _new(); f(c); out.append(_done(c))
    return out


# ---- 縛り 12（0..11）：何を縛るかの絵 ＋ 禁止の印 ----
def restriction_icons():
    def timer(c):
        c.rect(4, 1, 11, 2, hx('#8a5a34')); c.rect(4, 13, 11, 14, hx('#8a5a34'))
        for i in range(5): c.rect(5 + i // 2, 3 + i, 10 - i // 2, 3 + i, hx('#ffd24a')); c.rect(5 + i // 2, 12 - i, 10 - i // 2, 12 - i, hx('#e0b040') if i < 2 else hx('#3a2a1e'))
    def lamp(c):
        c.disc(7, 6, 4, hx('#ffd24a')); c.rect(1, 1, 7, 11, hx('#2a2a30'), a=180); c.rect(5, 10, 9, 12, hx('#5a5e6a'))
    def pack(c):
        c.rect(3, 3, 10, 12, hx('#8a5a34')); c.rect(4, 4, 9, 6, hx('#a87040')); _line(c, 11, 4, 13, 2, hx('#e0e0e8')); _line(c, 11, 2, 13, 4, hx('#e0e0e8'))
    def food(c):
        c.rect(2, 4, 11, 10, hx('#c8343a')); c.rect(2, 4, 11, 5, hx('#e05a4a')); c.rect(3, 6, 10, 9, hx('#f0e8d8'))
    def enemies(c):
        for ox in (1, 6):
            c.disc(ox + 3, 6, 3, hx('#6a3a7a')); c.px(ox + 2, 5, hx('#ff5a4a')); c.px(ox + 4, 5, hx('#ff5a4a'))
    def torch(c):
        c.rect(5, 5, 6, 13, hx('#8a5a34')); c.disc(5.5, 3.5, 2.2, hx('#ffb04a')); c.px(5, 2, hx('#fff0a0'))
    def nomap(c):
        c.rect(1, 3, 10, 11, hx('#e8dcb8')); _line(c, 2, 9, 5, 5, hx('#8a5a34')); _line(c, 5, 5, 9, 8, hx('#8a5a34')); c.px(8, 5, hx('#e0302a'))
    def whistle(c):
        c.rect(2, 6, 9, 9, hx('#e0b040')); c.disc(9, 8, 2.5, hx('#e0b040')); c.rect(1, 7, 2, 8, hx('#8a5a34'))
    def onemod(c):
        c.rect(1, 3, 5, 9, hx('#5a5e6a')); c.rect(6, 3, 10, 9, hx('#5a5e6a'), a=90)
    def norevive(c):
        c.rect(5, 1, 6, 11, hx('#f0f0f4')); c.rect(2, 4, 9, 5, hx('#f0f0f4'))
    def fast(c):
        c.disc(5, 6, 4, hx('#4a2a2a')); c.px(4, 5, hx('#ff3a2a')); c.px(6, 5, hx('#ff3a2a'))
        for y in (3, 6, 9): _line(c, 10, y, 14, y, hx('#e0e0e8'))
    def quiet(c):
        c.disc(5, 6, 4, hx('#4a2a2a')); c.px(4, 5, hx('#ff3a2a')); c.px(6, 5, hx('#ff3a2a'))
        for i in range(3): c.px(10 + i, 3 + i, hx('#9aa0aa')); c.px(12 - i, 3 + i, hx('#9aa0aa'))
    out = []
    for f in (timer, lamp, pack, food, enemies, torch, nomap, whistle, onemod, norevive, fast, quiet):
        c = _new(); f(c); _ban(c); out.append(_done(c))
    return out


# ---- ★6 の姿（1 侵食・2 火山・3 迷宮）----
def biome_icons():
    def corrupt(c):
        c.rect(1, 9, 14, 14, hx('#2a1a30')); c.disc(8, 8, 4, hx('#6a2a8a')); c.disc(8, 8, 2, hx('#c87aff'))
        for (x0, x1) in ((3, 6), (10, 13)): _line(c, x0, 13, x1, 6, hx('#8a3aba'))
    def volcano(c):
        for y in range(5, 15):
            w = (y - 5) // 1
            c.rect(8 - w // 2 - 1, y, 8 + w // 2, y, hx('#4a3a36'))
        c.rect(6, 4, 9, 6, hx('#ff5a2a')); c.px(7, 2, hx('#ffb04a')); c.px(9, 1, hx('#ff7a2a')); _line(c, 7, 6, 5, 12, hx('#ff7a2a'))
    def maze(c):
        c.rect(1, 1, 14, 14, hx('#5a5662'))
        for (x0, y0, x1, y1) in ((2, 2, 13, 2), (2, 2, 2, 13), (2, 13, 13, 13), (13, 2, 13, 10), (4, 4, 11, 4), (4, 4, 4, 11), (4, 11, 9, 11), (6, 6, 11, 6), (11, 6, 11, 11), (6, 6, 6, 9), (8, 8, 8, 9)):
            _line(c, x0, y0, x1, y1, hx('#c8bca8'))
    out = []
    for f in (corrupt, volcano, maze):
        c = _new(); f(c); out.append(_done(c))
    return out


# ---- 採掘シーズン（0..6）----
def season_icons():
    def normal(c):
        c.rect(1, 6, 14, 14, hx('#5a5662')); c.rect(2, 5, 13, 6, hx('#6a6670')); c.rect(5, 9, 7, 10, hx('#e07a3a')); c.rect(9, 11, 11, 12, hx('#d8c8b8'))
    def rich(c):
        normal(c)
        for (x, y) in ((3, 7), (10, 8), (7, 12), (12, 12), (4, 12)): c.rect(x, y, x + 1, y, hx('#ffd24a'))
    def weather(c):
        c.disc(6, 6, 3.5, hx('#d8dce4')); c.disc(10, 6, 3, hx('#d8dce4')); c.rect(3, 6, 12, 9, hx('#d8dce4'))
        _line(c, 8, 9, 6, 13, hx('#ffd24a')); _line(c, 6, 13, 9, 12, hx('#ffd24a')); _line(c, 9, 12, 7, 15, hx('#ffd24a'))
    def flood(c):
        c.rect(1, 2, 14, 14, hx('#5a5662'))
        for y in range(8, 15): c.rect(2, y, 13, y, hx('#3a8ad0') if y % 2 else hx('#4fb0e0'))
    def collapse(c):
        c.rect(1, 1, 14, 4, hx('#5a5662'))
        for (x, y, s) in ((3, 7, 2), (8, 6, 3), (11, 9, 2), (5, 11, 3), (10, 12, 2)): c.rect(x, y, x + s, y + s - 1, hx('#8a8680'))
        _line(c, 6, 4, 8, 2, hx('#2a2a2e'))
    def crystal(c):
        for (x, h, col) in ((2, 7, '#4fd8c8'), (5, 11, '#ff7aff'), (9, 9, '#4fd8c8'), (12, 6, '#ff7aff')):
            c.rect(x, 15 - h, x + 1, 14, hx(col)); c.px(x, 15 - h, hx('#ffffff'))
    def anomaly(c):
        c.disc(8, 8, 6, hx('#2a1a30')); c.ring(8, 8, 3, 4.2, hx('#c87aff')); c.disc(8, 8, 1.5, hx('#ffe0ff'))
    out = []
    for f in (normal, rich, weather, flood, collapse, crystal, anomaly):
        c = _new(); f(c); out.append(_done(c))
    return out


# ---- 大きな鉱石（1 大きな結晶・虹色の宝石 / 2 星の鉄）と剣なし ----
def misc_icons():
    d = {}
    c = _new()
    for (x, h, col) in ((3, 8, '#ff5a4a'), (6, 12, '#ff7aff'), (10, 9, '#6ae0f0')):
        c.rect(x, 15 - h, x + 2, 14, hx(col)); c.px(x + 1, 15 - h, hx('#ffffff'))
    d['item_1'] = _done(c)
    c = _new(); c.rect(2, 3, 13, 13, hx('#3a4060')); c.rect(3, 4, 12, 12, hx('#5a6aa0'))
    for (x, y) in ((5, 6), (9, 5), (7, 9), (11, 10)): c.px(x, y, hx('#e0f0ff')); c.px(x + 1, y, hx('#9ac0ff'))
    d['item_2'] = _done(c)
    c = _new(); c.ring(8, 8, 5, 6.2, hx('#6a6e76')); _line(c, 4, 12, 12, 4, hx('#6a6e76'))
    d['sword_0'] = _done(c)
    return d


def all_extra():
    """名前 → 絵（呼ぶ側が put する）。"""
    d = {}
    for k, c in enumerate(fragment_icons()): d['frag_%d' % k] = c
    for k, c in module_icons().items(): d['mod_%d' % k] = c
    for k, c in enumerate(facility_icons()): d['fac_%d' % k] = c
    for k, c in enumerate(event_icons()): d['ev_%d' % k] = c
    for k, c in enumerate(restriction_icons()): d['rs_%d' % k] = c
    for k, c in enumerate(biome_icons(), 1): d['biome_%d' % k] = c
    for k, c in enumerate(season_icons()): d['season_%d' % k] = c
    d.update(misc_icons())
    return d
