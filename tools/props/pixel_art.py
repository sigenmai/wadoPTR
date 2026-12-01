"""拠点の小物の看板などに描くアイコンのドット絵（16x16 の文字の絵と色）。

ICONS[名前] = (rows, palette)。props/models.py が看板・浮かぶマークの専用の面に描く。
（下の 16x16 タイルの関数は試作の名残。今は ICONS だけを使う）
PROP_EMISSIVE：光るタイル（アイコン・火・薬・宝石）の光る所。
"""
import numpy as np

N = 16

def hexc(h):
    h = h.lstrip('#'); return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))

def ramp(*hs): return [hexc(h) for h in hs]

def blank():
    return np.zeros((N, N, 4), np.uint8)

def put(img, y, x, c, a=255):
    if 0 <= y < N and 0 <= x < N:
        img[y, x, :3] = c; img[y, x, 3] = a

def draw(img, rows, pal, ox=0, oy=0):
    """文字の絵（'.' は透明、数字はパレットの番号）を描く。"""
    for y, row in enumerate(rows):
        for x, ch in enumerate(row):
            if ch != '.': put(img, oy + y, ox + x, pal[int(ch)])

def noise_fill(rng, pal, lo=0, hi=None, p=0.5):
    hi = len(pal) - 1 if hi is None else hi
    a = rng.random((N, N)); c = np.kron(rng.random((N // 2, N // 2)), np.ones((2, 2)))
    idx = (lo + np.floor((a * (1 - p) + c * p) * (hi - lo + 1))).astype(int).clip(lo, hi)
    img = blank(); img[..., :3] = np.array(pal)[idx]; img[..., 3] = 255
    return img

# ---- 日よけ（縞。上の行は縁取り）----
def awning(col_hex, light='#f4eedc'):
    c = ramp(col_hex)[0]; w = hexc(light)
    dk = tuple(int(v * 0.72) for v in c); wd = tuple(int(v * 0.85) for v in w)
    def f(rng):
        img = blank(); img[..., 3] = 255
        for x in range(N):
            band = (x // 4) % 2 == 0
            for y in range(N):
                col = c if band else w
                if y >= 13: col = dk if band else wd        # 下の影
                if (x % 4 == 0) and band: col = tuple(min(255, int(v * 1.12)) for v in c)
                img[y, x, :3] = col
        img[0, :, :3] = dk
        return img
    return f

def t_wood_red(rng):
    pal = ramp('#7a2f1e', '#8f3a24', '#a3472c', '#b55634', '#c4663e')
    idx = np.zeros((N, N), int)
    for row in range(4):
        y0 = row * 4; sh = [2, 3, 2, 3][row]
        idx[y0:y0 + 4, :] = sh; idx[y0 + 3, :] = 0; idx[y0, :] = min(4, sh + 1)
        cut = (row * 6 + 4) % N; idx[y0:y0 + 3, cut] = 1
        x = int(rng.integers(0, N - 5)); idx[y0 + 1, x:x + 3] = sh - 1
    img = blank(); img[..., :3] = np.array(pal)[idx]; img[..., 3] = 255
    return img

def t_sign_wood(rng):
    pal = ramp('#9c6b3c', '#b07c47', '#c28d55', '#d29e64', '#e0b277')
    idx = np.zeros((N, N), int) + 2
    for y in range(N): idx[y, :] = 2 + (y // 2) % 2
    idx[0, :] = 4; idx[:, 0] = 4; idx[N - 1, :] = 0; idx[:, N - 1] = 0
    img = blank(); img[..., :3] = np.array(pal)[idx]; img[..., 3] = 255
    return img

# ---- アイコン（透明の背景。黒い縁取りで読みやすく）----
K = hexc('#1a1410')
IRON = ramp('#1a1410', '#6f757e', '#a9afb8', '#e2e6ea')
WOOD = ramp('#1a1410', '#6b4426', '#9a6a3c', '#c89a62')
GOLD = ramp('#1a1410', '#b5821c', '#f0c247', '#fff2b8')
RED = ramp('#1a1410', '#a3242e', '#e04a4a', '#ffb0a0')
GRN = ramp('#1a1410', '#2f7d3a', '#5cc25a', '#c8f7a8')
BLU = ramp('#1a1410', '#2a5aa8', '#4f8ee6', '#bfe0ff')
PUR = ramp('#1a1410', '#6a0ca8', '#b44af0', '#f0c8ff')
PAPER = ramp('#1a1410', '#b89a68', '#e6d3a8', '#fff6dc')

ICONS = {}

def icon(rows, pal):
    def f(rng):
        img = blank(); draw(img, rows, pal); return img
    f.rows, f.pal = rows, pal
    return f

ICON_PICKAXE = ['................',
                '...0000000000...',
                '..0333333332220.',
                '.03322222222110.',
                '.0220.0000.0110.',
                '.010..0110..00..',
                '..0...0110......',
                '......0110......',
                '......0110......',
                '......0110......',
                '......0110......',
                '......0110......',
                '......0110......',
                '......0220......',
                '.......00.......',
                '................']

def t_icon_pickaxe(rng):
    img = blank(); draw(img, ICON_PICKAXE[:5] + ['.0........0.....'] + ['................'] * 10, IRON)
    # 柄は木の色
    for y in range(4, 15):
        for x in range(6, 10):
            ch = ICON_PICKAXE[y][x]
            if ch != '.': put(img, y, x, WOOD[int(ch)])
    draw(img, ICON_PICKAXE[:4], IRON)
    return img

t_icon_backpack = icon(['................',
                        '.....000000.....',
                        '....01111110....',
                        '...0122222210...',
                        '..012222222210..',
                        '..012000000210..',
                        '..012033330210..',
                        '..012033330210..',
                        '..012000000210..',
                        '..012222222210..',
                        '..012222222210..',
                        '..011222222110..',
                        '..011111111110..',
                        '...0000000000...',
                        '................',
                        '................'], BLU)

t_icon_heart = icon(['................',
                     '................',
                     '..0000....0000..',
                     '.033220..022220.',
                     '.0322220022222 0'.replace(' ', '2'),
                     '.02222222222220.',
                     '.02222222222210.',
                     '..022222222210..',
                     '...0222222210...',
                     '....02222210....',
                     '.....022210.....',
                     '......0210......',
                     '.......00.......',
                     '................',
                     '................',
                     '................'], RED)

t_icon_coin = icon(['................',
                    '.....000000.....',
                    '...0022222200...',
                    '..023333332220..',
                    '..023222222120..',
                    '.0232220022212 0'.replace(' ', '0'),
                    '.02322022022120.',
                    '.02322022022120.',
                    '.02322220222120.',
                    '.02322022022120.',
                    '.0232220022212 0'.replace(' ', '0'),
                    '..022222222120..',
                    '..021111111120..',
                    '...0022222200...',
                    '.....000000.....',
                    '................'], GOLD)

t_icon_scroll = icon(['................',
                      '..00000000000...',
                      '.0133333333310..',
                      '.0122222222210..',
                      '..022020022200..',
                      '..022222222220..',
                      '..022002002020..',
                      '..022222222220..',
                      '..020022000220..',
                      '..022222222220..',
                      '..022002220020..',
                      '..022222222220..',
                      '.0122222222210..',
                      '.0133333333310..',
                      '..00000000000...',
                      '................'], PAPER)

t_icon_chart = icon(['................',
                     '.00000000000000.',
                     '.03333333333330.',
                     '.03333333332330.',
                     '.03333333322230.',
                     '.03333333233330.',
                     '.03322332333330.',
                     '.03233223333330.',
                     '.02333333333330.',
                     '.03333333333330.',
                     '.01101101101100.',
                     '.01101101101100.',
                     '.01101101101100.',
                     '.00000000000000.',
                     '................',
                     '................'], ramp('#1a1410', '#4a8a3a', '#f0c247', '#203028'))

t_icon_crown = icon(['................',
                     '................',
                     '..0....00....0..',
                     '.020..0220..020.',
                     '.0230.0230.0230.',
                     '.02230223022230.',
                     '.02222222222220.',
                     '.02232222232220.',
                     '.02222222222220.',
                     '.01111111111110.',
                     '.00000000000000.',
                     '................',
                     '................',
                     '................',
                     '................',
                     '................'], GOLD)

t_icon_chest = icon(['................',
                     '................',
                     '..000000000000..',
                     '..012222222210..',
                     '..011111111110..',
                     '..022223322220..',
                     '..000003300000..',
                     '..012220022210..',
                     '..012222222210..',
                     '..012222222210..',
                     '..011111111110..',
                     '..000000000000..',
                     '................',
                     '................',
                     '................',
                     '................'], ramp('#1a1410', '#6b4426', '#9a6a3c', '#f0c247'))

t_icon_minecart = icon(['................',
                        '................',
                        '..0..........0..',
                        '..020000000020..',
                        '..023322233320..',
                        '..022222222220..',
                        '..022222222220..',
                        '..011111111110..',
                        '...0000000000...',
                        '...010....010...',
                        '...000....000...',
                        '................',
                        '.00000000000000.',
                        '................',
                        '................',
                        '................'], ramp('#1a1410', '#4a4e56', '#8a8f98', '#f0c247'))

t_icon_target = icon(['................',
                      '.....000000.....',
                      '...0022222200...',
                      '..023333333320..',
                      '..023222222320..',
                      '.02320000002320.',
                      '.02320222202320.',
                      '.02320233202320.',
                      '.02320233202320.',
                      '.02320222202320.',
                      '.02320000002320.',
                      '..023222222320..',
                      '..023333333320..',
                      '...0022222200...',
                      '.....000000.....',
                      '................'], RED)

t_icon_exclaim = icon(['................',
                       '......0000......',
                       '.....023320.....',
                       '.....022220.....',
                       '.....022220.....',
                       '.....022220.....',
                       '.....022220.....',
                       '.....012210.....',
                       '......0110......',
                       '......0000......',
                       '................',
                       '......0000......',
                       '.....023320.....',
                       '.....012210.....',
                       '......0000......',
                       '................'], GOLD)

# ---- 薬びん・植物・小物 ----
def potion(col):
    p = ramp('#1a1410', '#cfe7ef', col, '#ffffff')
    return icon(['................',
                 '................',
                 '......0000......',
                 '......0110......',
                 '.......00.......',
                 '......0110......',
                 '.....012210.....',
                 '....01232210....',
                 '....01222210....',
                 '....01222210....',
                 '....01222210....',
                 '.....012210.....',
                 '......0000......',
                 '................',
                 '................',
                 '................'], p)

def t_leaves_bush(rng):
    pal = ramp('#24502c', '#2f6436', '#3c7a41', '#4c904d', '#62a65c', '#7cc16a')
    img = noise_fill(rng, pal, 1, 5, 0.6)
    a = np.where(rng.random((N, N)) < 0.18, 0, 255).astype(np.uint8); img[..., 3] = a
    for _ in range(4):                                   # 赤い実
        y, x = rng.integers(1, 15, 2); put(img, y, x, hexc('#d8343c')); put(img, y - 1, x, hexc('#ff8a80'))
    return img

def t_vine(rng):
    img = blank(); pal = ramp('#2f6436', '#3c7a41', '#4c904d', '#62a65c')
    for x0 in (2, 7, 12):
        x = x0
        for y in range(N):
            if rng.random() < 0.25: x += int(rng.integers(-1, 2))
            put(img, y, x % N, pal[int(rng.integers(0, 4))])
            if rng.random() < 0.35: put(img, y, (x + 1) % N, pal[3])
    return img

def t_flower(rng):
    img = blank(); stem = hexc('#3c7a41')
    for y in range(6, 16): put(img, y, 7, stem)
    put(img, 10, 6, stem); put(img, 11, 5, stem); put(img, 9, 8, stem); put(img, 8, 9, stem)
    for (cy, cx, col) in ((4, 7, '#e8b23a'), (6, 4, '#d84a6a'), (5, 11, '#7a6ae0')):
        for dy, dx in ((0, 0), (-1, 0), (1, 0), (0, -1), (0, 1)):
            put(img, cy + dy, cx + dx, hexc(col) if (dy, dx) != (0, 0) else hexc('#fff2b0'))
    return img

def t_pot(rng):
    pal = ramp('#7a3a22', '#94482a', '#ad5833', '#c46a3e')
    img = noise_fill(rng, pal, 1, 3, 0.8)
    img[0:2, :, :3] = pal[3]; img[2, :, :3] = pal[0]
    return img

def t_sack(rng):
    pal = ramp('#8a7650', '#9c875f', '#ae996e', '#c0ab80')
    img = noise_fill(rng, pal, 0, 3, 0.3)
    for y in range(0, N, 2): img[y, ::2, :3] = pal[0]
    img[2, 5:11, :3] = hexc('#5c4a30')                 # しばった紐
    return img

def carpet(c1, c2):
    a, b = hexc(c1), hexc(c2)
    def f(rng):
        img = blank(); img[..., 3] = 255; img[..., :3] = a
        img[1, :, :3] = b; img[N - 2, :, :3] = b; img[:, 1, :3] = b; img[:, N - 2, :3] = b
        for k in range(4, 12):
            put(img, k, k, b); put(img, k, N - 1 - k, b)
        return img
    return f

def t_fire(rng):
    img = blank(); pal = ramp('#9c2a05', '#e04a00', '#ff8a1a', '#ffc14a', '#fff2b0')
    for x in range(1, 15):
        h = int(6 + 7 * np.sin(x / 15 * np.pi) + rng.integers(-2, 3))
        for k in range(h):
            y = 15 - k; t = k / max(1, h)
            put(img, y, x, pal[int(np.clip(4 - t * 4.2 + rng.uniform(-.6, .6), 0, 4))])
    return img

def gem(col_hexes):
    p = ramp('#14101c', *col_hexes, '#ffffff')
    return icon(['................',
                 '......0000......',
                 '.....023420.....',
                 '....02334420....',
                 '...0223344220...',
                 '..022233442220..',
                 '..011223342110..',
                 '...0112333210...',
                 '....01122210....',
                 '.....011210.....',
                 '......0110......',
                 '.......00.......',
                 '................',
                 '................',
                 '................',
                 '................'], p)

# ---- 店員（ブロック調の人。顔は前の面だけ）----
SKIN = ramp('#c98e62', '#d9a073', '#e8b386', '#f2c49a')
def t_skin(rng):
    img = noise_fill(rng, SKIN, 1, 2, 0.9); return img

def face(beard=None, goggles=False, cap=None, eyes='#2a2a40'):
    def f(rng):
        img = t_skin(rng)
        img[0:3, :, :3] = hexc('#5c3b22')                          # 前髪
        img[3, 2:14, :3] = SKIN[0]
        for x in (4, 5, 10, 11): put(img, 7, x, hexc('#ffffff'))  # 白目
        put(img, 7, 5, hexc(eyes)); put(img, 7, 10, hexc(eyes))    # 黒目
        img[6, 3:7, :3] = hexc('#5c3b22'); img[6, 9:13, :3] = hexc('#5c3b22')   # 眉
        put(img, 9, 7, SKIN[0]); put(img, 9, 8, SKIN[0]); put(img, 10, 7, SKIN[0]); put(img, 10, 8, SKIN[0])   # 鼻
        img[12, 6:10, :3] = hexc('#8a4a3a')                        # 口
        if goggles:
            for x0 in (3, 9):
                img[6:9, x0:x0 + 4, :3] = hexc('#3a3f48'); img[7, x0 + 1:x0 + 3, :3] = hexc('#7fd8ff')
            img[7, 7:9, :3] = hexc('#3a3f48')
        if beard:
            b = ramp(*beard)
            for y in range(10, 16):
                for x in range(1, 15):
                    if y == 10 and x in range(6, 10): continue
                    if y >= 11 or x < 5 or x > 10:
                        img[y, x, :3] = b[(x + y) % len(b)]
            img[11, 6:10, :3] = hexc('#5a2a1a')                    # ひげの中の口
        if cap:
            img[0:3, :, :3] = hexc(cap); img[3, :, :3] = tuple(int(v * .7) for v in hexc(cap))
        return img
    return f

def cloth(base, light, dark, apron=None, belt=None):
    def f(rng):
        pal = ramp(dark, base, light)
        img = noise_fill(rng, pal, 0, 2, 0.6)
        if apron:
            img[3:, 3:13, :3] = hexc(apron); img[3, 3:13, :3] = tuple(int(v * 0.75) for v in hexc(apron))
            img[8, 6:10, :3] = tuple(int(v * 0.75) for v in hexc(apron))
        if belt: img[10:12, :, :3] = hexc(belt); img[10:12, 7:9, :3] = hexc('#f0c247')
        return img
    return f

def t_hair(rng):
    return noise_fill(rng, ramp('#3e2716', '#4f331d', '#5c3b22', '#6e4a2c'), 0, 3, 0.4)

def t_helmet(rng):
    img = noise_fill(rng, ramp('#b5821c', '#d9a42a', '#f0c247', '#ffe07a'), 1, 3, 0.8)
    img[N - 2:, :, :3] = hexc('#8a5f12')
    return img

PROP_BLOCKS = [
    ('awning_red', awning('#c8343a')), ('awning_blue', awning('#2f6fc4')), ('awning_green', awning('#3f9a48')),
    ('awning_gold', awning('#e0a72a')), ('awning_orange', awning('#e06a1e')), ('awning_purple', awning('#8a3ac8')),
    ('wood_red', t_wood_red), ('sign_wood', t_sign_wood),
    ('icon_pickaxe', t_icon_pickaxe), ('icon_backpack', t_icon_backpack), ('icon_heart', t_icon_heart),
    ('icon_coin', t_icon_coin), ('icon_scroll', t_icon_scroll), ('icon_chart', t_icon_chart), ('icon_crown', t_icon_crown),
    ('icon_chest', t_icon_chest), ('icon_minecart', t_icon_minecart), ('icon_target', t_icon_target), ('icon_exclaim', t_icon_exclaim),
    ('potion_red', potion('#e0384a')), ('potion_blue', potion('#3a7ae8')), ('potion_green', potion('#4ac25a')),
    ('leaves_bush', t_leaves_bush), ('vine', t_vine), ('flower', t_flower), ('pot', t_pot), ('sack', t_sack),
    ('carpet_red', carpet('#9a2a30', '#e0b34a')), ('carpet_blue', carpet('#2a4a8a', '#d8c08a')), ('fire', t_fire),
    ('gem_1', gem(('#8a8f98', '#c8ccd2', '#eef0f2'))), ('gem_2', gem(('#2f8a3a', '#5cc25a', '#b8f0a8'))),
    ('gem_3', gem(('#2a5aa8', '#4f8ee6', '#bfe0ff'))), ('gem_4', gem(('#6a0ca8', '#b44af0', '#f0c8ff'))),
    ('gem_5', gem(('#c05a10', '#ff9a2a', '#ffe0a0'))),
    ('skin', t_skin), ('hair', t_hair), ('helmet_gold', t_helmet),
    ('face_smith', face(beard=('#c8601e', '#e07a2a', '#f0923c'))), ('face_trader', face(cap='#d9a42a')),
    ('face_engineer', face(goggles=True)), ('face_nurse', face(cap='#f4f0ea')), ('face_clerk', face(eyes='#1a3a6a')),
    ('face_guide', face(beard=('#9a9a9a', '#b8b8b8', '#d0d0d0'))),
    ('shirt_smith', cloth('#5a4a3a', '#6a5848', '#3e3228', apron='#3a2a1e')),
    ('shirt_trader', cloth('#b8862a', '#d09a38', '#8a6420', belt='#5a3a1e')),
    ('shirt_engineer', cloth('#2f5a8a', '#3f6fa4', '#22426a', belt='#3a2a1e')),
    ('shirt_nurse', cloth('#e8e4dc', '#f6f2ea', '#c8c2b8', apron='#c8343a')),
    ('shirt_clerk', cloth('#3f7a48', '#4f9258', '#2c5a34', belt='#5a3a1e')),
    ('shirt_guide', cloth('#6a3a8a', '#7e4aa0', '#4a2866', belt='#f0c247')),
    ('pants', cloth('#3a3a48', '#46465a', '#2a2a36')),
]

def _icon_glow(img):
    return img[..., 3] > 0

def _fire_glow(img):
    return img[..., 3] > 0

PROP_EMISSIVE = {
    'fire': _fire_glow, 'icon_exclaim': _icon_glow,
    'potion_red': lambda im: (im[..., 3] > 0) & (im[..., 0] > 180) & (im[..., 1] < 120),
    'potion_blue': lambda im: (im[..., 3] > 0) & (im[..., 2] > 180) & (im[..., 0] < 120),
    'potion_green': lambda im: (im[..., 3] > 0) & (im[..., 1] > 160) & (im[..., 0] < 120),
    'gem_1': _icon_glow, 'gem_2': _icon_glow, 'gem_3': _icon_glow, 'gem_4': _icon_glow, 'gem_5': _icon_glow,
}
# 看板の浮かぶマーク（marker_*）は、アイコンを光らせた別名のタイルにする
for _n in ('pickaxe', 'backpack', 'heart', 'coin', 'scroll', 'chart', 'crown', 'chest', 'minecart', 'target'):
    PROP_BLOCKS.append(('marker_' + _n, dict(PROP_BLOCKS)['icon_' + _n]))
    PROP_EMISSIVE['marker_' + _n] = _icon_glow


def _hexs(pal):
    return ['#%02x%02x%02x' % tuple(int(v) for v in c) for c in pal]

for _n, _f in (('backpack', t_icon_backpack), ('heart', t_icon_heart), ('coin', t_icon_coin), ('scroll', t_icon_scroll),
               ('chart', t_icon_chart), ('crown', t_icon_crown), ('chest', t_icon_chest), ('minecart', t_icon_minecart),
               ('target', t_icon_target), ('exclaim', t_icon_exclaim)):
    ICONS[_n] = (_f.rows, _hexs(_f.pal))
# ツルハシは頭が鉄・柄が木の 2 色
ICONS['pickaxe'] = (['................',
                     '...0000000000...',
                     '..0333333332220.',
                     '.03322222222110.',
                     '.0220.0440.0110.',
                     '.010..0450..00..',
                     '..0...0450......',
                     '......0450......',
                     '......0450......',
                     '......0450......',
                     '......0450......',
                     '......0450......',
                     '......0450......',
                     '......0560......',
                     '.......00.......',
                     '................'], ['#1a1410', '#6f757e', '#a9afb8', '#e2e6ea', '#6b4426', '#9a6a3c', '#c89a62'])

# ジョッキ（酒場の看板）：泡・金色の酒・取っ手
ICONS['mug'] = (['................',
                 '...0000000......',
                 '..066666660.....',
                 '..066766760.....',
                 '..0222222200000.',
                 '..0233332220110.',
                 '..0233332220.10.',
                 '..0223332220.10.',
                 '..0223332220.10.',
                 '..0222332220110.',
                 '..0222232220000.',
                 '..0222222220....',
                 '..0111111110....',
                 '...00000000.....',
                 '................',
                 '................'], ['#1a1410', '#8a5a1c', '#c8902a', '#f0c247', '#6f757e', '#a9afb8', '#f4f0e6', '#ffffff'])

