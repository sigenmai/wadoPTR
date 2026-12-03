"""鉱山の確認画像の準備：MineDumpTool が書き出した鉱山（mine_raw.json）に、ブロックの形・光・カメラ（ロケーション）を足して、
tools/lobby/mesh_lobby.py と render が読める形（mine.json）にする。

python3 tools/mine/prep_preview.py <mine_raw.json> <mine.json>
カメラ：生成物ごとに 1 つ（最初に置かれたもの）＋ 層ごとに 1 つ（いちばん開けた床）。頭のランプをつけて撮る。
"""
import json, os, math, sys
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'lobby'))
from blocks import BLOCKS

GLOW = {'wall_lantern': ((1.0, 0.72, 0.42), 8, 1.0, 1.5), 'campfire_set': ((1.0, 0.55, 0.2), 10, 1.4, 0.6),
        'crystal_teal': ((0.3, 0.9, 0.85), 6, 0.8, 0.6), 'crystal_teal_big': ((0.3, 0.9, 0.85), 9, 1.4, 1.0),
        'crystal_red': ((1.0, 0.35, 0.3), 6, 0.8, 0.6), 'crystal_purple': ((0.75, 0.35, 1.0), 6, 0.8, 0.6),
        'crystal_purple_big': ((0.75, 0.35, 1.0), 9, 1.4, 1.0), 'glow_mushroom_big': ((0.35, 0.75, 1.0), 9, 1.3, 2.0),
        'glow_mushroom_small': ((0.35, 0.85, 1.0), 4, 0.5, 0.5), 'glow_moss': ((0.45, 1.0, 0.5), 4, 0.5, 0.2),
        'altar': ((0.75, 0.35, 1.0), 8, 1.3, 1.4), 'loot_chest': ((1.0, 0.8, 0.3), 4, 0.6, 0.6),
        'brazier': ((1.0, 0.6, 0.25), 11, 1.6, 1.8), 'guardian_statue': ((0.75, 0.35, 1.0), 4, 0.5, 2.8),
        'throne': ((0.75, 0.35, 1.0), 6, 0.8, 3.2), 'cocoon': ((1.0, 0.8, 0.3), 3, 0.4, -1.3), 'rope_post': ((1.0, 0.72, 0.42), 7, 0.9, 2.1),
        'anvil': ((1.0, 0.45, 0.2), 3, 0.4, 1.4), 'egg_sacs': ((0.75, 0.35, 1.0), 4, 0.5, 0.5)}
# 大・特大の生成物（MineDeco の Radius と同じ）：カメラを広く引く
BIG_R = {10: 18, 11: 16, 12: 14, 13: 22, 14: 15, 15: 8, 16: 10, 17: 12, 18: 12, 19: 12, 20: 14}
NAMES_JP = ['浅い坑道', '地底湖', '熱の層', '深淵']


def main():
    raw = json.load(open(sys.argv[1]))
    X, Y, Z = raw['size']
    flat = np.zeros(X * Y * Z, np.uint8); pos = 0; r = raw['rle']
    for k in range(0, len(r), 2): flat[pos:pos + r[k + 1]] = r[k]; pos += r[k + 1]
    a = flat.reshape(Y, Z, X).transpose(2, 0, 1)
    air = a == 0
    lights = []
    for (m, x, y, z, rot) in raw['props']:
        if m in GLOW:
            col, rng, inten, h = GLOW[m]
            lights.append([x, y + h, z, *col, rng, inten])
    # 溶岩：池ごとに 1 つ
    lx, ly, lz = np.nonzero(a == raw['names'].index('lava'))
    taken = []
    for x, y, z in zip(lx, ly, lz):
        if any(abs(x - t[0]) < 4 and abs(z - t[2]) < 4 and abs(y - t[1]) < 3 for t in taken): continue
        taken.append((x, y, z)); lights.append([x + 0.5, y + 1.6, z + 0.5, 1.0, 0.45, 0.15, 9, 2.0])

    def is_air(x, y, z):
        return 0 <= x < X and 0 <= y < Y and 0 <= z < Z and air[x, y, z]

    def openness(x, y, z):
        x0, x1 = max(0, x - 4), min(X, x + 5); z0, z1 = max(0, z - 4), min(Z, z + 5); y0, y1 = max(0, y), min(Y, y + 4)
        return int(air[x0:x1, y0:y1, z0:z1].sum())

    def sightline(e, t):
        n = 24; ok = 0
        for i in range(1, n):
            p = [e[j] + (t[j] - e[j]) * i / n for j in range(3)]
            ok += is_air(int(math.floor(p[0])), int(math.floor(p[1])), int(math.floor(p[2])))
        return ok / (n - 1)

    locs = []
    seen = set()
    only = os.environ.get('ONLY_ST')
    only = {int(v) for v in only.split(',')} if only else None
    for (st, cx, fy, cz) in raw['centers']:
        if st in seen or (only is not None and st not in only): continue
        seen.add(st)
        if st in BIG_R:
            R = BIG_R[st]
            target = (cx + 0.5, fy + 2.5, cz + 0.5)
            cands = []
            for ang in range(0, 360, 15):
                for f in (0.85, 0.7, 0.55, 0.95):
                    for dy in (2.2, 3.0, 1.7, 5.0, 8.0):
                        ex, ez = cx + 0.5 + math.cos(math.radians(ang)) * R * f, cz + 0.5 + math.sin(math.radians(ang)) * R * f
                        ey = fy + dy
                        if not is_air(int(ex), int(ey), int(ez)) or not is_air(int(ex), int(ey) + 1, int(ez)): continue
                        if any((ex - L[0]) ** 2 + (ey - L[1]) ** 2 + (ez - L[2]) ** 2 < 2.0 ** 2 for L in lights): continue
                        dl = math.dist((ex, ey, ez), target)
                        near = [tuple(e + (t - e) * k / dl for e, t in zip((ex, ey, ez), target)) for k in (0.8, 1.6, 2.4, 3.2)]
                        if not all(is_air(int(math.floor(q[0])), int(math.floor(q[1])), int(math.floor(q[2]))) for q in near): continue
                        sc = sightline((ex, ey, ez), target) + f * 0.05 + openness(int(ex), int(ey) - 1, int(ez)) / 2000.0 - (dy > 4) * 0.08 + (ang % 90 == 0) * 0.03
                        cands.append((sc, ang, (ex, ey, ez)))
            cands.sort(reverse=True)
            picked = []
            for sc, ang, e in cands:
                if all(min(abs(ang - a2), 360 - abs(ang - a2)) >= 100 for a2, _ in picked): picked.append((ang, e))
                if len(picked) == 2: break
            for k, (ang, e) in enumerate(picked):
                locs.append({'name': '%02d_st_%d_%d' % (len(locs), st, k), 'title': raw['structureNames'][st] + ('' if k == 0 else '（別の向き）'), 'eye': list(e), 'look': list(target), 'lamp': True})
            continue
        target = (cx + 0.5, fy + 0.8, cz + 0.5)
        best = None
        for ang in range(0, 360, 20):
            for dist in (4.5, 3.5, 5.5, 2.8, 6.5):
                ex, ez = cx + 0.5 + math.cos(math.radians(ang)) * dist, cz + 0.5 + math.sin(math.radians(ang)) * dist
                ey = fy + 1.7
                if not is_air(int(ex), int(ey), int(ez)) or not is_air(int(ex), int(ey) - 1, int(ez)): continue
                if any((ex - L[0]) ** 2 + (ey - L[1]) ** 2 + (ez - L[2]) ** 2 < 2.2 ** 2 for L in lights): continue
                if any((ex - pp[1]) ** 2 + (ez - pp[3]) ** 2 < 1.6 ** 2 and abs(ey - pp[2]) < 3 for pp in raw['props']): continue
                sc = sightline((ex, ey, ez), target) + dist * 0.02
                if best is None or sc > best[0]: best = (sc, (ex, ey, ez))
        if best is None: continue
        locs.append({'name': '%02d_st_%d' % (len(locs), st), 'title': raw['structureNames'][st], 'eye': list(best[1]), 'look': list(target), 'lamp': True})
    # 層ごとの景色：その層の見どころ（雰囲気の小物・溶岩）を狙って、生成物と同じ選び方でカメラを置く
    if only is not None: feature = {}
    else: feature = {0: ('wall_lantern', 'mine_support', 'stalagmite'), 1: ('glow_mushroom_small', 'glow_moss'), 2: ('crystal_red',), 3: ('crystal_purple_big',)}
    for layer in (range(4) if feature else []):
        ytop, ybot = Y - 1 - layer * 32, Y - 1 - (layer * 32 + 31)
        cands = [(pp[1], pp[2], pp[3]) for pp in raw['props'] if pp[0] in feature[layer] and ybot <= pp[2] <= ytop]
        if layer == 2:
            cands = [(L[0], L[1] - 1.6, L[2]) for L in lights if L[3] == 1.0 and L[4] == 0.45 and ybot <= L[1] <= ytop + 2] + cands
        placed = False
        for (tx, ty, tz) in cands:
            target = (tx, ty + 0.6, tz)
            best = None
            for ang in range(0, 360, 20):
                for dist in (4.0, 5.0, 3.2, 6.0):
                    ex, ez = tx + math.cos(math.radians(ang)) * dist, tz + math.sin(math.radians(ang)) * dist
                    for dy in (1.7, 2.4, 1.2):
                        ey = ty + dy
                        if not is_air(int(ex), int(ey), int(ez)): continue
                        if any((ex - L[0]) ** 2 + (ey - L[1]) ** 2 + (ez - L[2]) ** 2 < 2.2 ** 2 for L in lights): continue
                        sc = sightline((ex, ey, ez), target) + openness(int(ex), int(ey) - 1, int(ez)) / 400.0
                        if best is None or sc > best[0]: best = (sc, (ex, ey, ez))
            if best and best[0] > 0.9:
                locs.append({'name': '%02d_layer_%d' % (len(locs), layer), 'title': '層：' + NAMES_JP[layer], 'eye': list(best[1]), 'look': list(target), 'lamp': True})
                placed = True
                break
    for c in raw.get('extraCams', []):   # crop_raw.py で足したカメラ（入口・大階段など）
        locs.append({'name': '%02d_%s' % (len(locs), c['name']), 'title': c['title'], 'eye': c['eye'], 'look': c['look'], 'lamp': True})
    out = {'size': raw['size'], 'names': raw['names'], 'blocks': {n: BLOCKS[n] for n in raw['names'] if n != 'air'}, 'rle': raw['rle'],
           'lights': lights, 'props': [[m, x, y, z, rot] for (m, x, y, z, rot) in raw['props']], 'spots': [], 'locations': locs, 'env': 'mine'}
    bio = int(os.environ.get('BW_BIOME', '0'))   # MineBiome.Tint と同じ色
    rock = ('stone', 'dirt', 'hardstone', 'blackrock', 'gravel')
    T = {1: dict({n: (0.62, 0.46, 0.82) for n in rock}, moss=(1, 0.45, 1), silk=(0.85, 0.7, 1)),
         2: dict({n: (0.82, 0.5, 0.42) for n in rock}, gravel=(0.55, 0.5, 0.5)),
         3: dict({n: (0.6, 0.66, 0.8) for n in rock}, dark_brick=(0.7, 0.78, 0.95))}
    if bio in T: out['tint'] = {n: c for n, c in T[bio].items() if n in raw['names']}
    if os.environ.get('BW_AMBIENT'): out['ambient'] = float(os.environ['BW_AMBIENT'])   # 形を確かめる確認画像だけ明るく
    json.dump(out, open(sys.argv[2], 'w'), ensure_ascii=False)
    print('lights', len(lights), 'locations', [l['title'] for l in locs])


if __name__ == '__main__':
    main()
