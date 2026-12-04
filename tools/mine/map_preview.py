import json, sys, numpy as np
from PIL import Image, ImageDraw, ImageFont
raw = json.load(open(sys.argv[1])); out = sys.argv[2]
X, Y, Z = raw['size']; names = raw['names']
flat = np.zeros(X * Y * Z, np.uint8); pos = 0; r = raw['rle']
for k in range(0, len(r), 2): flat[pos:pos + r[k + 1]] = r[k]; pos += r[k + 1]
a = flat.reshape(Y, Z, X)          # [y, z, x]
N = {n: i for i, n in enumerate(names)}
F = ImageFont.truetype('/home/user/wadoPTR/Assets/BlockWorld/Fonts/ipag.ttf', 15)
FB = ImageFont.truetype('/home/user/wadoPTR/Assets/BlockWorld/Fonts/ipag.ttf', 22)
LAYER = ['浅い坑道', '地底湖', '熱の層', '深淵']
BASE = [(168, 150, 120), (120, 160, 185), (200, 130, 90), (150, 110, 200)]
ORE = {'coal_ore': (40, 40, 40), 'copper_ore': (220, 120, 60), 'iron_ore': (220, 200, 180), 'silver_ore': (230, 230, 240), 'teal_ore': (80, 220, 200),
       'gold_ore': (255, 210, 60), 'red_ore': (255, 70, 60), 'diamond_ore': (120, 240, 255), 'rainbow_ore': (255, 120, 255), 'star_iron': (150, 190, 255)}
P = 5
def layer_map(k):
    y1 = Y - 1 - 32 * k; y0 = max(0, y1 - 31)
    band = a[y0:y1 + 1]                        # [dy, z, x]
    air = (band == 0).mean(axis=0)
    img = np.zeros((Z, X, 3), np.float32) + np.array([22, 20, 26])
    base = np.array(BASE[k], np.float32)
    m = air > 0
    img[m] = (base * (0.35 + 0.65 * np.clip(air[m] * 4, 0, 1))[:, None])
    for nm, col in (('water', (60, 120, 230)), ('lava', (255, 110, 20)), ('magma', (170, 60, 30)), ('silk', (230, 230, 240)), ('bone', (235, 225, 200))):
        if nm in N:
            hit = (band == N[nm]).any(axis=0); img[hit] = col
    big = Image.fromarray(img.astype(np.uint8)).resize((X * P, Z * P), Image.NEAREST)
    d = ImageDraw.Draw(big)
    # 鉱石（壁に見えている所だけ点で）
    for nm, col in ORE.items():
        if nm not in N: continue
        zz, xx = np.nonzero((band == N[nm]).any(axis=0) & (air > 0))
        for z, x in zip(zz, xx): d.rectangle([x * P + 2, z * P + 2, x * P + 5, z * P + 5], fill=col)
    # 生成物
    for st, cx, fy, cz in raw['centers']:
        if not (y0 <= fy <= y1 + 2): continue
        n = raw['structureNames'][st]
        x, z = cx * P + P // 2, cz * P + P // 2
        d.ellipse([x - 6, z - 6, x + 6, z + 6], outline=(255, 255, 255), width=2)
        tw = d.textlength(n, font=F)
        d.rectangle([x - tw / 2 - 3, z + 8, x + tw / 2 + 3, z + 27], fill=(0, 0, 0, 180))
        d.text((x - tw / 2, z + 9), n, font=F, fill=(255, 240, 200))
    if k == 0:
        x, z = (X // 2) * P, (Z // 2) * P   # 入口は鉱山の真ん中（MineGen.ENTRY_X, ENTRY_Z）
        d.rectangle([x - 18, z - 18, x + 18, z + 18], outline=(120, 255, 120), width=3); d.text((x + 22, z - 10), '入口', font=F, fill=(120, 255, 120))
    canvas = Image.new('RGB', (X * P, Z * P + 34), (12, 12, 16)); canvas.paste(big, (0, 34))
    ImageDraw.Draw(canvas).text((10, 5), '層 %d：%s（深さ %d〜%d）' % (k + 1, LAYER[k], 32 * k, 32 * k + 31), font=FB, fill=(240, 240, 240))
    return canvas
maps = [layer_map(k) for k in range(4)]
# 横から見た断面（x と深さ。z 方向に空洞の割合を重ねる）
air = (a == 0).mean(axis=1)                  # [y, x]
side = np.zeros((Y, X, 3), np.float32) + 22
for y in range(Y):
    k = min(3, (Y - 1 - y) // 32); base = np.array(BASE[k], np.float32)
    v = np.clip(air[y] * 5, 0, 1)
    side[y] = np.where(v[:, None] > 0, base * (0.3 + 0.7 * v[:, None]), side[y])
for nm, col in (('lava', (255, 110, 20)), ('water', (60, 120, 230))):
    hit = (a == N[nm]).any(axis=1); side[hit] = col
SP = 5
sideimg = Image.fromarray(side[::-1][::-1].astype(np.uint8)).resize((X * SP, Y * SP), Image.NEAREST)
# y は上が大きい：画像は上 = 地表になるよう反転
sideimg = Image.fromarray(np.flipud(side).astype(np.uint8)).resize((X * SP, Y * SP), Image.NEAREST)
d = ImageDraw.Draw(sideimg)
for k in range(1, 4): d.line([0, 32 * k * SP, X * SP, 32 * k * SP], fill=(255, 255, 255), width=1)
for k in range(4): d.text((6, 32 * k * SP + 6), LAYER[k], font=FB, fill=(255, 255, 255))
for st, cx, fy, cz in raw['centers']:
    if st < 10: continue
    yy = (Y - 1 - fy) * SP; xx = cx * SP
    n = raw['structureNames'][st]; tw = d.textlength(n, font=F)
    d.rectangle([xx - tw / 2 - 3, yy - 22, xx + tw / 2 + 3, yy - 3], fill=(0, 0, 0)); d.text((xx - tw / 2, yy - 21), n, font=F, fill=(255, 240, 200))
side_c = Image.new('RGB', (X * SP, Y * SP + 34), (12, 12, 16)); side_c.paste(sideimg, (0, 34))
ImageDraw.Draw(side_c).text((10, 5), '横から見た断面（%d × 深さ %d）' % (X, Y), font=FB, fill=(240, 240, 240))
W = X * P
sheet = Image.new('RGB', (W * 2 + side_c.width + 30, max(maps[0].height * 2 + 10, side_c.height)), (12, 12, 16))
for i, m in enumerate(maps): sheet.paste(m, ((i % 2) * (W + 10), (i // 2) * (m.height + 10)))
sheet.paste(side_c, (W * 2 + 30, 0))
sheet.save(out, quality=90); print(sheet.size, len(raw['centers']))
