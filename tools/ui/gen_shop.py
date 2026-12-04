"""店ごとの専用の板（拠点の窓口の上に立つ。ドット絵のアトラスと配置）。

python3 tools/ui/gen_shop.py Assets/BlockWorld/Textures [確認画像のフォルダ]
  shop_atlas.png  … 512x512（点で拡大）
  shop_atlas.json … 絵の切り抜き（spriteNames / spriteRects）と、店ごとの配置（shops：板・絵・文字・ボタン）
  確認画像：shops.png（店ごとの板に見本の文字を入れたもの）

店ごとに見た目を変える（同じ枠の色ちがいにしない）：
  買い取り所 … 金の縁の羊皮紙の帳簿・はかりの紋・帳簿の罫線・金貨のボタン
  倉庫       … 木箱の板・鉄の角金具・ステンシルの枠・宝箱の紋・赤い封蝋のボタン
  鍛冶屋     … 黒い鉄の板に鋲・下から炉の赤い光・金床（剣）の紋・焼けた鉄のボタン
  工房       … 青い設計図（方眼と白い線）・バックパックの下書き・白い線のボタン
  帰りのトロッコ … さびた鉄の看板・黄と黒の縞・トロッコの紋・緑のレバーのボタン
  道具屋の品書き … 黒板にチョーク・値札の木の枠
"""
import json, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gen_hud import C, hx, ORES, ore_icon, hot_ore_icon, laser_icon, pickaxe_icon, PICK, item_icons, simple_icon, artifact_icons

W, H = 512, 1024
PX = 0.01          # 1 ピクセル = 1cm（板 160px = 1.6m）
atlas = np.zeros((H, W, 4), np.uint8)
sprites = {}
cursor = [0, 0, 0]
rng = np.random.default_rng(11)


def put(name, c):
    x, y, rowh = cursor
    if x + c.w > W: x, y, rowh = 0, y + rowh + 1, 0
    assert y + c.h <= H, 'アトラスに入らない：' + name
    atlas[y:y + c.h, x:x + c.w] = c.a
    sprites[name] = [x, y, c.w, c.h]
    cursor[:] = [x + c.w + 1, y, max(rowh, c.h)]


def shade(col, k):
    return np.clip(hx(col).astype(float) * k, 0, 255).astype(np.uint8)


def noise_fill(c, x0, y0, x1, y1, col, amp=0.08):
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            c.px(x, y, shade(col, 1 + (rng.random() - 0.5) * 2 * amp))


# ---------------------------------------------------------------------------
# 板（160x112、帰りのトロッコは 160x88）
# ---------------------------------------------------------------------------
def panel_market():
    c = C(160, 112)
    noise_fill(c, 0, 0, 159, 111, '#e6d3a8', 0.06)                 # 羊皮紙
    for y in range(0, 112):                                       # ふちが焼けて濃い
        for x in range(0, 160):
            d = min(x, y, 159 - x, 111 - y)
            if d < 8: c.px(x, y, shade('#c9b07a', 0.8 + d * 0.025))
    for y in range(36, 90, 11): c.rect(12, y, 147, y, hx('#c4a878'))   # 帳簿の罫線（行の下）
    c.rect(0, 0, 159, 2, hx('#5c3a1e')); c.rect(0, 109, 159, 111, hx('#5c3a1e'))
    c.rect(0, 0, 2, 111, hx('#5c3a1e')); c.rect(157, 0, 159, 111, hx('#5c3a1e'))
    c.rect(3, 3, 156, 4, hx('#e0b040')); c.rect(3, 107, 156, 108, hx('#e0b040'))   # 金の縁
    c.rect(3, 3, 4, 108, hx('#e0b040')); c.rect(155, 3, 156, 108, hx('#e0b040'))
    for (cx, cy) in ((8, 8), (151, 8), (8, 103), (151, 103)):      # 角の金貨
        c.disc(cx + 0.5, cy + 0.5, 5, hx('#b5821c')); c.disc(cx + 0.5, cy + 0.5, 3.5, hx('#f0c247')); c.px(cx - 1, cy - 1, hx('#fff2b8'))
    c.rect(30, 8, 129, 24, hx('#7a3a1c')); c.rect(31, 9, 128, 23, hx('#9a4a24'))   # 題の帯（赤茶の革）
    c.rect(31, 9, 128, 9, hx('#b8603a'))
    return c


def panel_storage():
    c = C(160, 112)
    for row in range(7):                                         # 横の板
        y0 = row * 16; base = ['#7a5030', '#6e482a', '#845836'][row % 3]
        noise_fill(c, 0, y0, 159, y0 + 15, base, 0.07)
        c.rect(0, y0 + 15, 159, y0 + 15, hx('#3a2414'))
        for k in range(3):                                       # 木目
            x = int(rng.integers(4, 150)); c.rect(x, y0 + 4 + k * 4, x + int(rng.integers(8, 20)), y0 + 4 + k * 4, shade(base, 0.82))
        for x in (6, 153): c.px(x, y0 + 7, hx('#2a2420')); c.px(x, y0 + 8, hx('#8a8e96'))   # 釘
    for (x0, y0) in ((0, 0), (144, 0), (0, 96), (144, 96)):        # 鉄の角金具
        c.rect(x0, y0, x0 + 15, y0 + 15, hx('#4a4e56')); c.rect(x0 + 2, y0 + 2, x0 + 13, y0 + 13, hx('#5e626a'))
        c.px(x0 + 4, y0 + 4, hx('#9da1a8')); c.px(x0 + 11, y0 + 11, hx('#9da1a8'))
    for x in range(14, 146, 6): c.rect(x, 30, x + 2, 30, hx('#e8dcc0')); c.rect(x, 100, x + 2, 100, hx('#e8dcc0'))   # ステンシルの枠
    for y in range(30, 101, 6): c.rect(14, y, 14, y + 2, hx('#e8dcc0')); c.rect(145, y, 145, y + 2, hx('#e8dcc0'))
    c.rect(36, 6, 123, 24, hx('#2a1e16')); c.rect(37, 7, 122, 23, hx('#3a2a1e'))   # 題の板
    return c


def panel_forge():
    c = C(160, 112)
    noise_fill(c, 0, 0, 159, 111, '#3a3c44', 0.1)                 # 黒い鉄
    for y in range(80, 112):                                      # 下から炉の赤い光
        k = (y - 80) / 31
        for x in range(160):
            base = c.a[y, x, :3].astype(float)
            glow = np.array([255, 110, 30], float)
            c.a[y, x, :3] = np.clip(base * (1 - 0.45 * k) + glow * 0.45 * k * (0.8 + 0.2 * rng.random()), 0, 255).astype(np.uint8)
    c.rect(0, 0, 159, 3, hx('#1e1f24')); c.rect(0, 108, 159, 111, hx('#1e1f24')); c.rect(0, 0, 3, 111, hx('#1e1f24')); c.rect(156, 0, 159, 111, hx('#1e1f24'))
    c.rect(4, 4, 155, 4, hx('#6e717a'))
    for x in range(10, 152, 14):                                  # 鋲
        for y in (8, 103):
            c.rect(x, y, x + 2, y + 2, hx('#26272d')); c.px(x, y, hx('#9a9ca4'))
    c.rect(10, 28, 149, 98, hx('#2a2b31')); c.rect(10, 28, 149, 28, hx('#18181c'))   # くぼんだ中
    c.rect(30, 8, 129, 22, hx('#1e1f24')); c.rect(31, 9, 128, 21, hx('#4a3a30'))
    c.rect(31, 21, 128, 21, hx('#ff8c1a'))                         # 題の下の熱い線
    return c


def panel_blueprint():
    c = C(160, 112)
    noise_fill(c, 0, 0, 159, 111, '#2a5598', 0.04)
    for x in range(0, 160, 8): c.rect(x, 0, x, 111, hx('#3a68b0'))   # 方眼
    for y in range(0, 112, 8): c.rect(0, y, 159, y, hx('#3a68b0'))
    for x in range(6, 154, 4): c.rect(x, 5, x + 1, 5, hx('#e8f0ff')); c.rect(x, 106, x + 1, 106, hx('#e8f0ff'))   # 白い点線の枠
    for y in range(5, 107, 4): c.rect(5, y, 5, y + 1, hx('#e8f0ff')); c.rect(154, y, 154, y + 1, hx('#e8f0ff'))
    c.rect(30, 9, 129, 23, hx('#1e3f78')); c.rect(30, 23, 129, 23, hx('#e8f0ff'))
    return c


def panel_cart():
    c = C(160, 88)
    noise_fill(c, 0, 0, 159, 87, '#7a4a2a', 0.1)
    for _ in range(60):                                          # さびの斑点
        x, y = int(rng.integers(0, 160)), int(rng.integers(0, 88)); c.rect(x, y, x + 1, y, hx('#a0603a'))
    for x in range(0, 160):                                       # 上の黄と黒の縞
        for y in range(0, 10):
            c.px(x, y, hx('#e0b020') if ((x + y) // 6) % 2 == 0 else hx('#1e1a16'))
    c.rect(0, 10, 159, 11, hx('#2a1a10')); c.rect(0, 86, 159, 87, hx('#2a1a10'))
    c.rect(10, 16, 149, 80, hx('#3a2618')); c.rect(11, 17, 148, 79, hx('#4a3020'))
    for (x, y) in ((4, 16), (153, 16), (4, 80), (153, 80)): c.rect(x, y, x + 2, y + 2, hx('#26272d')); c.px(x, y, hx('#9a9ca4'))
    return c


def panel_chalk(w=120, h=112):
    """道具屋の品書き：木の枠の黒板にチョーク。"""
    c = C(w, h)
    noise_fill(c, 0, 0, w - 1, h - 1, '#6a4428', 0.08)
    noise_fill(c, 6, 6, w - 7, h - 7, '#263a2e', 0.07)
    for _ in range(40):                                          # チョークの消し跡
        x, y = int(rng.integers(8, w - 10)), int(rng.integers(8, h - 10)); c.rect(x, y, x + int(rng.integers(3, 9)), y, hx('#34493c'))
    c.rect(0, h - 4, w - 1, h - 1, hx('#4a2e1a')); c.rect(12, h - 6, 30, h - 5, hx('#f0ece0'))   # チョークの受け
    return c


def panel_guild(w=280, h=170):
    """ギルドの施設の強化の掲示板：濃い紺の革を張った板に金のふち、四隅の鋲、上に題の帯（文字は明るい色）。"""
    c = C(w, h)
    noise_fill(c, 0, 0, w - 1, h - 1, '#5a3a22', 0.1)                 # 木の枠
    noise_fill(c, 7, 7, w - 8, h - 8, '#1c2436', 0.05)                # 紺の革
    for y in range(7, h - 7, 22): c.rect(10, y, w - 11, y, hx('#232c42'))   # 革の継ぎ目
    c.rect(7, 7, w - 8, 8, hx('#c89a3a')); c.rect(7, h - 9, w - 8, h - 8, hx('#c89a3a'))
    c.rect(7, 7, 8, h - 8, hx('#c89a3a')); c.rect(w - 9, 7, w - 8, h - 8, hx('#c89a3a'))
    for (x, y) in ((3, 3), (w - 6, 3), (3, h - 6), (w - 6, h - 6)):
        c.rect(x, y, x + 2, y + 2, hx('#9da1a8')); c.px(x, y, hx('#e4e6ea'))
    c.rect(10, 10, w - 11, 26, hx('#2c3850')); c.rect(10, 26, w - 11, 26, hx('#c89a3a'))   # 題の帯
    return c


def panel_prices(w=310, h=190):
    """相場の掲示板：太い木の枠の黒板（線のグラフは描かない。文字を読みやすく）。"""
    c = C(w, h)
    noise_fill(c, 0, 0, w - 1, h - 1, '#6a4428', 0.08)
    noise_fill(c, 8, 8, w - 9, h - 9, '#1f2f26', 0.05)
    for _ in range(50):
        x, y = int(rng.integers(10, w - 14)), int(rng.integers(10, h - 14)); c.rect(x, y, x + int(rng.integers(3, 10)), y, hx('#283a30'))
    c.rect(10, 34, w - 11, 34, hx('#5a6a60'))                          # 題の下の線
    c.rect(0, h - 5, w - 1, h - 1, hx('#4a2e1a')); c.rect(20, h - 7, 44, h - 6, hx('#f0ece0'))
    return c


# ---------------------------------------------------------------------------
# 紋（24x24）・ボタン（56x18）・ゲージ・マス
# ---------------------------------------------------------------------------
def emblem(kind):
    c = C(24, 24)
    G, D, I, W_, R = hx('#f0c247'), hx('#8a5f12'), hx('#9da1a8'), hx('#f4f0e6'), hx('#c8343a')
    if kind == 'scale':
        c.rect(11, 3, 12, 20, D); c.rect(4, 6, 19, 7, G); c.rect(8, 20, 15, 21, D)
        for (x0, x1) in ((2, 9), (14, 21)):
            c.rect(x0, 13, x1, 14, G); c.px(x0 + 1, 8, G); c.px(x1 - 1, 8, G)
            for k in range(5): c.px(x0 + 1 + k // 2, 9 + k, D); c.px(x1 - 1 - k // 2, 9 + k, D)
    elif kind == 'chest':
        c.rect(3, 8, 20, 19, hx('#8a5a34')); c.rect(3, 6, 20, 9, hx('#a06a3c')); c.rect(3, 12, 20, 12, D)
        c.rect(10, 10, 13, 14, G); c.rect(3, 6, 4, 19, I); c.rect(19, 6, 20, 19, I)
    elif kind == 'anvil':
        c.rect(3, 8, 20, 11, I); c.rect(16, 7, 22, 9, I); c.rect(8, 12, 15, 15, hx('#6e717a')); c.rect(5, 16, 18, 19, hx('#4a4e56'))
        for k in range(4): c.px(4 + k * 2, 4 - k % 2, hx('#ff8c1a'))
    elif kind == 'sword':
        for i in range(13): c.rect(5 + i, 17 - i, 6 + i, 17 - i, I)
        c.rect(3, 15, 9, 16, G); c.rect(2, 18, 4, 20, hx('#5a3a24'))
    elif kind == 'pack':
        c.rect(5, 6, 18, 20, W_); c.rect(6, 7, 17, 19, hx('#2a5598')); c.rect(8, 3, 15, 6, W_); c.rect(7, 11, 16, 11, W_)
    elif kind == 'cart':
        c.rect(3, 7, 20, 15, hx('#6e717a')); c.rect(4, 5, 19, 8, hx('#f0c247')); c.disc(7, 18, 2.6, hx('#26272d')); c.disc(17, 18, 2.6, hx('#26272d'))
    elif kind == 'tools':
        c.rect(5, 4, 6, 20, hx('#8a5a34')); c.rect(2, 3, 9, 5, I); c.rect(17, 6, 18, 20, hx('#8a5a34')); c.rect(14, 3, 21, 7, hx('#c06a34'))
    c.outline()
    return c


def button(style):
    c = C(56, 18)
    if style == 'gold':
        c.rect(0, 0, 55, 17, hx('#5c3a1e')); c.rect(1, 1, 54, 16, hx('#d9a42a')); c.rect(1, 1, 54, 3, hx('#ffe07a')); c.rect(1, 14, 54, 16, hx('#a87818'))
        for x in (6, 49): c.disc(x + 0.5, 8.5, 3.5, hx('#f0c247')); c.px(x - 1, 7, hx('#fff2b8'))
    elif style == 'wax':
        c.rect(0, 0, 55, 17, hx('#3a0c10')); c.rect(1, 1, 54, 16, hx('#a3242e')); c.rect(1, 1, 54, 2, hx('#e04a4a'))
        for x in range(2, 54, 7): c.px(x, 15, hx('#6b1f22'))
        c.disc(48.5, 8.5, 5, hx('#86282b')); c.ring(48.5, 8.5, 3, 4, hx('#e04a4a'))
    elif style == 'forge':
        c.rect(0, 0, 55, 17, hx('#1e1f24'))
        for x in range(1, 55):
            for y in range(1, 17):
                k = y / 16; c.px(x, y, np.clip(np.array([90 + 160 * k, 60 + 60 * k, 40], float), 0, 255).astype(np.uint8))
        c.rect(1, 1, 54, 1, hx('#ffb43a'))
    elif style == 'blue':
        c.rect(0, 0, 55, 17, hx('#e8f0ff')); c.rect(2, 2, 53, 15, hx('#1e3f78')); c.rect(2, 2, 53, 2, hx('#3a68b0'))
    elif style == 'green':
        c.rect(0, 0, 55, 17, hx('#14301a')); c.rect(1, 1, 54, 16, hx('#3f9a48')); c.rect(1, 1, 54, 3, hx('#7dff8a')); c.rect(1, 14, 54, 16, hx('#2f7d3a'))
    elif style == 'gray':
        c.rect(0, 0, 55, 17, hx('#1e1f24')); c.rect(1, 1, 54, 16, hx('#5e626a')); c.rect(1, 1, 54, 2, hx('#80838b'))
    return c


def bar(name, col, hi):
    c = C(100, 8); c.rect(0, 0, 99, 7, hx(col)); c.rect(0, 0, 99, 1, hx(hi)); put(name, c)


def arrow(name, col, up):
    c = C(8, 8)
    for i in range(4):
        y = 1 + i if up else 6 - i
        c.rect(3 - i, y, 4 + i, y, hx(col))
    c.rect(3, 5 if up else 0, 4, 7 if up else 2, hx(col)); put(name, c)


# ---------------------------------------------------------------------------
# 店ごとの配置（板の中心が原点、ピクセル、y は上が +）。Unity の ShopUIBuilder が読む
#   sprites：[名前, 絵, x, y, 倍率]　texts：[名前, x, y, 大きさ, 幅(px), 寄せ]　button：[絵, x, y, 文字]
#   rows：鉱石の行の数（アイコン row{i}_icon・文字 row{i}）
# ---------------------------------------------------------------------------
SHOPS = {
    'SELL': {'panel': 'panel_market', 'emblem': ['emb_scale', -64, 40], 'title': '買い取り所', 'button': ['btn_gold', 0, -46, '売る'], 'rows': 5,
             'texts': [['title', 4, 40, 0.95, 96, 'c'], ['total', 64, -30, 0.8, 90, 'r'], ['status', -66, -30, 0.55, 80, 'l']],
             'row0': [-62, 25], 'rowStep': -11, 'cols': [[-54, 'l', 0.6, 70], [42, 'r', 0.6, 40], [70, 'r', 0.6, 40]], 'arrowX': 10},
    'DEPOSIT': {'panel': 'panel_storage', 'emblem': ['emb_chest', -58, 41], 'title': '倉庫', 'button': ['btn_wax', 0, -46, '倉庫を開く'], 'rows': 0, 'shelf': [-54, 2, 24, -17],
                'texts': [['title', 0, 41, 1.0, 86, 'c'], ['info', 0, 18, 0.6, 128, 'c'], ['status', 0, -31, 0.55, 128, 'c']]},
    'PICKAXE': {'panel': 'panel_forge', 'emblem': ['emb_anvil', -64, 40], 'title': 'ツルハシを鍛える', 'button': ['btn_forge', 0, -46, '鍛える'], 'rows': 0,
                'compare': ['pick', -38, 38, 18],
                'texts': [['title', 0, 42, 0.95, 96, 'c'], ['cur', -38, -6, 0.58, 70, 'c'], ['next', 38, -6, 0.58, 70, 'c'], ['cost', 0, -30, 0.62, 140, 'c']]},
    'WEAPON': {'panel': 'panel_forge', 'emblem': ['emb_sword', -64, 40], 'title': '剣を鍛える', 'button': ['btn_forge', 0, -46, '鍛える'], 'rows': 0,
               'compare': ['sword', -38, 38, 18],
               'texts': [['title', 0, 42, 0.95, 96, 'c'], ['cur', -38, -6, 0.58, 70, 'c'], ['next', 38, -6, 0.58, 70, 'c'], ['cost', 0, -30, 0.62, 140, 'c']]},
    'BACKPACK': {'panel': 'panel_blueprint', 'emblem': ['emb_pack', -64, 40], 'title': 'バックパックの改造', 'button': ['btn_blue', 0, -46, '改造する'], 'rows': 0,
                 'grids': [-38, 38, 8],
                 'texts': [['title', 4, 40, 0.9, 100, 'c'], ['cur', -38, -14, 0.6, 66, 'c'], ['next', 38, -14, 0.6, 66, 'c'], ['cost', 0, -30, 0.62, 140, 'c']]},
    'RETURN': {'panel': 'panel_cart', 'emblem': ['emb_cart', -60, 25], 'title': '帰りのトロッコ', 'button': ['btn_green', 0, -34, '積む'], 'rows': 0, 'bar': [0, 2],
               'texts': [['title', 6, 25, 0.9, 110, 'c'], ['quota', 0, 13, 0.7, 130, 'c'], ['info', 0, -12, 0.58, 136, 'c']]},
    'GADGETS': {'panel': 'panel_chalk', 'emblem': ['emb_tools', -42, 44], 'title': '道具屋', 'button': None, 'rows': 12, 'rowsCols': 2,
                'texts': [['title', 6, 44, 0.9, 80, 'c'], ['status', 0, -48, 0.48, 108, 'c']], 'row0': [-50, 25], 'rowStep': -12,
                'cols': [[-43, 'l', 0.48, 46]], 'colStep': 54},
}


def main():
    out = sys.argv[1]; prev = sys.argv[2] if len(sys.argv) > 2 else None
    put('panel_market', panel_market()); put('panel_storage', panel_storage()); put('panel_forge', panel_forge())
    put('panel_blueprint', panel_blueprint()); put('panel_cart', panel_cart()); put('panel_chalk', panel_chalk())
    for k in ('scale', 'chest', 'anvil', 'sword', 'pack', 'cart', 'tools'): put('emb_' + k, emblem(k))
    for s in ('gold', 'wax', 'forge', 'blue', 'green', 'gray'): put('btn_' + s, button(s))
    bar('bar_back', '#1e1a16', '#2a2420'); bar('bar_fill', '#e0b040', '#fff0a0'); bar('bar_done', '#3f9a48', '#7dff8a')
    arrow('arrow_up', '#3f9a48', True); arrow('arrow_down', '#c8343a', False)
    c = C(12, 8); c.rect(0, 3, 7, 4, hx('#f0c247')); [c.rect(8 + i, 3 - (3 - i), 8 + i, 4 + (3 - i), hx('#f0c247')) for i in range(4)]; put('arrow_right', c)
    c = C(6, 6); c.rect(0, 0, 5, 5, hx('#e8f0ff')); c.rect(1, 1, 4, 4, hx('#4f7ac0')); put('cell', c)
    c = C(6, 6); c.rect(0, 0, 5, 5, hx('#7dff8a')); c.rect(1, 1, 4, 4, hx('#2f7d3a')); put('cell_new', c)
    c = C(16, 16); c.disc(8, 8, 6.5, hx('#b5821c')); c.disc(8, 8, 5, hx('#f0c247')); c.rect(7, 5, 8, 10, hx('#b5821c')); c.outline(); put('coin', c)
    for o, col in ORES.items(): put('ore_%d' % o, hot_ore_icon() if o == 66 else ore_icon(col))
    for t in range(13):
        head = PICK[min(t, 4)] if t < 5 else PICK[(t - 4) % 5 if t < 9 else min(4, 2 + (t - 9))]
        put('pick_%d' % t, laser_icon() if t == 12 else pickaxe_icon(head, drill=t >= 9, reinforced=5 <= t < 9))
    for t, col in ((0, '#6a6e76'), (1, '#9e7343'), (2, '#c06a34'), (3, '#b8bcc4'), (4, '#e0b040'), (5, '#6ae0f0'), (6, '#9ac0ff')):
        def sw(c, col=col, t=t):
            for i in range(9): c.px(5 + i, 10 - i, hx(col)); c.px(6 + i, 10 - i, hx(col))
            c.px(14, 1, hx('#ffffff') if t == 6 else hx(col))
            c.rect(3, 9, 7, 10, hx('#e0b040') if t >= 4 else hx('#4a4e56'))
            c.rect(2, 11, 4, 13, hx('#3a2414')); c.px(1, 14, hx('#e0b040') if t >= 4 else hx('#4a4e56'))
        put('sword_%d' % t, simple_icon(sw))
    for k, f in item_icons().items(): put('item_%d' % k, simple_icon(f))
    put('panel_guild', panel_guild()); put('panel_prices', panel_prices())   # 拠点の掲示板の板（最後に足す：前の絵の場所を変えない）
    for k, f in item_icons().items():   # 道具：まだ解放されていない物の灰色の絵
        c = simple_icon(f); g = c.a[..., :3].astype(int).mean(-1, keepdims=True) * 0.55 + 30
        d = C(c.w, c.h); d.a[..., :3] = np.clip(g, 0, 255).astype(np.uint8); d.a[..., 3] = c.a[..., 3]; put('item_%d_dim' % k, d)
    for k, f in enumerate(artifact_icons()):   # 遺物：持っている絵と、まだの影
        c = simple_icon(f); put('art_%d' % k, c)
        d = C(c.w, c.h); m = c.a[..., 3] > 0; d.a[m] = (58, 50, 44, 255); d.a[m & (c.a[..., :3].sum(-1) < 60)] = (30, 25, 22, 255); put('art_%d_dim' % k, d)
    from icons_extra import all_extra
    for n, c in all_extra().items():
        if n not in sprites: put(n, c)   # 足りなかったアイコン（最後に足す）
    os.makedirs(out, exist_ok=True)
    Image.fromarray(atlas, 'RGBA').save(os.path.join(out, 'shop_atlas.png'))
    names = list(sprites)
    shopsU = []
    for key, s in SHOPS.items():
        shopsU.append({'key': key, 'panel': s['panel'], 'emblem': s['emblem'][0], 'title': s['title'],
                       'button': s['button'][0] if s['button'] else '', 'buttonX': s['button'][1] if s['button'] else 0,
                       'buttonY': s['button'][2] if s['button'] else 0, 'buttonLabel': s['button'][3] if s['button'] else '',
                       'emblemX': s['emblem'][1], 'emblemY': s['emblem'][2],
                       'rows': s['rows'], 'rowsCols': s.get('rowsCols', 1), 'row0': s.get('row0', [0, 0]), 'rowStep': s.get('rowStep', 0),
                       'colStep': s.get('colStep', 0), 'arrowX': s.get('arrowX', 0),
                       'colX': [c[0] for c in s.get('cols', [])], 'colAlign': ''.join(c[1] for c in s.get('cols', [])),
                       'colSize': [c[2] for c in s.get('cols', [])], 'colWidth': [c[3] for c in s.get('cols', [])],
                       'shelf': s.get('shelf', []), 'compare': s['compare'][0] if s.get('compare') else '', 'compareXY': s['compare'][1:] if s.get('compare') else [],
                       'grids': s.get('grids', []), 'bar': s.get('bar', []),
                       'texts': [{'name': t[0], 'x': t[1], 'y': t[2], 'size': t[3], 'width': t[4], 'align': t[5]} for t in s['texts']]})
    data = {'size': [W, H], 'px': PX, 'spriteNames': names, 'spriteRects': [v for n in names for v in sprites[n]], 'shops': shopsU}
    json.dump(data, open(os.path.join(out, 'shop_atlas.json'), 'w'), ensure_ascii=False, separators=(',', ':'))
    print(len(sprites), 'sprites, used height', cursor[1] + cursor[2])
    if prev: preview(prev)


# ---------------------------------------------------------------------------
# 確認画像（Unity と同じ配置に、見本の文字）
# ---------------------------------------------------------------------------
SAMPLE = {
    'SELL': {'title': '買い取り所', 'total': '合計 1,284 G', 'status': '今日は 金 が高い',
             'rows': [(11, ('金鉱石 ×6', '86 G', '516 G'), True), (8, ('鉄鉱石 ×12', '21 G', '252 G'), False), (7, ('銅鉱石 ×20', '11 G', '220 G'), True),
                      (6, ('石炭 ×31', '5 G', '155 G'), False), (12, ('赤い結晶 ×1', '141 G', '141 G'), True)]},
    'DEPOSIT': {'title': '倉庫', 'info': 'バックパックの鉱石 34 個', 'status': '開くと 1 つずつ出し入れできる'},
    'PICKAXE': {'title': 'ツルハシを鍛える', 'cur': '鉄のツルハシ\n速さ ×1.6\n硬さ 3 まで', 'next': '金のツルハシ\n速さ ×2.2\n硬さ 4 まで',
                'cost': '1,200 G   金鉱石 6 / 10'},
    'WEAPON': {'title': '剣を鍛える', 'cur': '鉄の剣\nダメージ 9', 'next': '金の剣\nダメージ 13\nハンターがひるむ', 'cost': '900 G ✓   金鉱石 8 / 8 ✓'},
    'BACKPACK': {'title': 'バックパックの改造', 'cur': '今 5×4', 'next': '次 6×5', 'cost': '800 G ✓   銀鉱石 2 / 12'},
    'RETURN': {'title': '帰りのトロッコ', 'quota': 'ノルマ 186 / 310', 'info': '積める鉱石 14 個（値打ち 92）'},
    'GADGETS': {'title': '道具屋', 'status': '棚の道具を Use で買う・入れる'},
}


def preview(folder):
    os.makedirs(folder, exist_ok=True)
    font = '/home/user/wadoPTR/Assets/BlockWorld/Fonts/ipag.ttf'
    S = 5
    A = Image.fromarray(atlas, 'RGBA')

    def sp(name):
        x, y, w, h = sprites[name]; return A.crop((x, y, x + w, y + h)).resize((w * S, h * S), Image.NEAREST)

    tiles = []
    for key, s in SHOPS.items():
        P = sp(s['panel']); pw, ph = P.size
        img = Image.new('RGBA', (pw + 40, ph + 40), (20, 18, 24, 255)); img.alpha_composite(P, (20, 20))
        d = ImageDraw.Draw(img)
        ox, oy = 20 + pw // 2, 20 + ph // 2

        def at(x, y): return ox + int(x * S), oy - int(y * S)

        def blit(name, x, y, k=1.0):
            im = sp(name); im = im.resize((max(1, int(im.width * k)), max(1, int(im.height * k))), Image.NEAREST)
            px, py = at(x, y); img.alpha_composite(im, (px - im.width // 2, py - im.height // 2))

        def text(t, x, y, size, width, align, col):
            f = ImageFont.truetype(font, max(6, int(size * 10 * S * 0.8)))   # 大きさ 1 = 約 10px（10cm）
            px, py = at(x, y)
            lines = t.split('\n'); lh = int(size * 10 * S)
            for i, ln in enumerate(lines):
                tw = d.textlength(ln, font=f)
                xx = px - tw / 2 if align == 'c' else (px - tw if align == 'r' else px)
                d.text((xx, py - lh * len(lines) / 2 + i * lh), ln, font=f, fill=col)
        dark = s['panel'] in ('panel_forge', 'panel_blueprint', 'panel_cart', 'panel_chalk', 'panel_storage')
        col = (244, 236, 214) if dark else (52, 30, 14)
        smp = SAMPLE[key]
        blit(s['emblem'][0], s['emblem'][1], s['emblem'][2], 1.0)
        for t in s['texts']:
            if t[0] in smp: text(smp[t[0]], t[1], t[2], t[3], t[4], t[5], (255, 236, 180) if t[0] == 'title' else col)
        if key == 'SELL':
            for i, (ore, cols3, up) in enumerate(smp['rows']):
                y = s['row0'][1] + i * s['rowStep']
                blit('ore_%d' % ore, s['row0'][0], y, 0.6)
                for (cx, al, sz, wd), tx in zip(s['cols'], cols3): text(tx, cx, y, sz, wd, al, col)
                blit('arrow_up' if up else 'arrow_down', s['arrowX'], y, 1)
        if key == 'GADGETS':
            items = [(3, '目印 40G'), (8, '松明 30G'), (12, '弁当 60G'), (7, 'はしご 80G'), (10, '爆薬 120G'), (9, '支え木 70G'),
                     (5, 'パッド 150G'), (13, '煙玉 90G'), (11, '燃料 150G'), (4, 'フック 300G'), (14, '笛 600G'), (6, 'ジップ 250G')]
            for i, (it, ln) in enumerate(items):
                cx = s['row0'][0] + (i % 2) * s['colStep']; y = s['row0'][1] + (i // 2) * s['rowStep']
                blit('item_%d' % it, cx, y, 0.55); text(ln, cx + 7, y, s['cols'][0][2], s['cols'][0][3], 'l', (240, 236, 224))
        if s.get('shelf'):
            x0, y0, dx, dy = s['shelf']
            for i, o in enumerate((6, 7, 8, 9, 10, 11, 12, 13, 14, 25)):
                x = x0 + (i % 5) * dx; y = y0 + (i // 5) * dy
                blit('ore_%d' % o, x, y, 0.7); text('×%d' % (37 - i * 3), x + 7, y, 0.55, 30, 'l', (244, 236, 214))
        if s.get('compare'):
            k, xa, xb, yy = s['compare']
            blit(('pick_%d' if k == 'pick' else 'sword_%d') % 3, xa, yy, 1.4)
            blit(('pick_%d' if k == 'pick' else 'sword_%d') % 4, xb, yy, 1.4)
            blit('arrow_right', 0, yy, 1.2)
        if key in ('PICKAXE', 'BACKPACK'):   # 要る遺物（ShopUIBuilder の ReqArt と同じ場所）
            for k, (a, t) in enumerate(((6, '1/3'), (9, '0/2')) if key == 'PICKAXE' else ((3, '1/1'),)):
                blit('art_%d' % a, 36 + k * 22, -45, 0.9); text(t, 44 + k * 22, -45, 0.55, 14, 'l', (125, 255, 138) if t[0] == t[2] else (255, 110, 100))
        if s.get('grids'):
            xa, xb, yy = s['grids']
            for gi, (gw, gh, gx) in enumerate(((5, 4, xa), (6, 5, xb))):
                for j in range(gh):
                    for i in range(gw):
                        new = gi == 1 and (i >= 5 or j >= 4)
                        blit('cell_new' if new else 'cell', gx - gw * 3.5 + i * 7 + 3.5, yy + gh * 3.5 - j * 7 - 3.5, 1)
            blit('arrow_right', 0, yy, 1.2)
        if s.get('bar'):
            bx0, by0 = s['bar']
            blit('bar_back', bx0, by0, 1.2)
            bx, by, bw, bh = sprites['bar_fill']
            fill = A.crop((bx, by, bx + int(bw * 0.6), by + bh)).resize((int(bw * 0.6 * S * 1.2), int(bh * S * 1.2)), Image.NEAREST)
            px, py = at(bx0 - 60, by0); img.alpha_composite(fill, (px, py - fill.height // 2))
        if s['button']:
            b = s['button']; blit(b[0], b[1], b[2], 1.0)
            text(b[3], b[1], b[2], 0.7, 50, 'c', (255, 250, 236))
        img.crop((20, 20, 20 + pw, 20 + ph)).save(os.path.join(folder, 'shop_%s.png' % key))
        tiles.append(img)
    cols = 2
    tw, th = max(t.width for t in tiles), max(t.height for t in tiles)
    sheet = Image.new('RGBA', (tw * cols, th * ((len(tiles) + cols - 1) // cols)), (20, 18, 24, 255))
    for i, t in enumerate(tiles): sheet.alpha_composite(t, ((i % cols) * tw, (i // cols) * th))
    sheet.convert('RGB').save(os.path.join(folder, 'shops.png'))


if __name__ == '__main__':
    main()
