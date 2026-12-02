"""町の人の道（拠点を歩く・酒場で座る・広場で立ち話）。export_unity.py が lobby_unity.json の npcs に入れる。

python3 tools/lobby/npc_routes.py <lobby.json> <props.json> <確認の絵.png>   … 上から見た道の絵
歩ける所：床（y=3 が固い）で y=4・5 が空気、小物の足もと（形の広さ + 0.3m）でない所。広場から行ける所だけ。
道：寄る所（店の前・掲示板・酒場など）を 4 つ回る輪。間は格子の最短の道を、見通せる所はまっすぐにまとめる。
"""
import json, math, os, sys
from collections import deque
import numpy as np

F0 = 4
WALKERS = ['adventurer', 'cook', 'sage', 'noble', 'kid', 'dwarf', 'wizard', 'ginger', 'brute', 'kid']
SHORT = ('dwarf', 'ginger', 'brute')   # ずんぐりしたドワーフ（少し小さく置く）


def scale_of(kind): return 0.72 if kind == 'kid' else 0.86 if kind in SHORT else 1.0
POI_MODELS = ['market_stall', 'warehouse_stall', 'smith_stall', 'workshop_bench', 'quest_board', 'price_board', 'bar_counter',
              'jukebox', 'first_aid_table', 'gate_sign', 'ranking_podium', 'backpack_stand', 'tool_rack']
FLAT = ('rug_red', 'rug_blue', 'rug_green', 'bunting')


def rot_xz(x, z, rot):
    for _ in range(rot % 4): x, z = z, -x
    return x, z


def load_grid(lob):
    X, Y, Z = lob['size']
    flat = np.zeros(X * Y * Z, np.uint8); pos = 0; r = lob['rle']
    for k in range(0, len(r), 2): flat[pos:pos + r[k + 1]] = r[k]; pos += r[k + 1]
    return flat.reshape(Y, Z, X).transpose(2, 0, 1)


def compute(lob, pdata, seed=7):
    a = load_grid(lob)
    X, Y, Z = a.shape
    walk = np.zeros((X, Z), bool)
    for x in range(X):
        for z in range(Z):
            walk[x, z] = a[x, F0 - 1, z] != 0 and a[x, F0, z] == 0 and a[x, F0 + 1, z] == 0
    # 小物の足もとはふさぐ（細かく 0.25 刻みで調べて、マスの真ん中 0.6 の範囲にかかればふさぐ）
    for model, px, py, pz, rot in lob['props']:
        if model in FLAT or model not in pdata: continue
        P = np.array([p for q in pdata[model]['quads'] for p in q['p']])
        if P[:, 1].min() > 1.8 or P[:, 1].max() < 0.25: continue   # 頭の上の物・床の薄い物
        lo, hi = P.min(0), P.max(0)
        corners = [rot_xz(x, z, rot) for x in (lo[0], hi[0]) for z in (lo[2], hi[2])]
        x0 = px + min(c[0] for c in corners) - 0.3; x1 = px + max(c[0] for c in corners) + 0.3
        z0 = pz + min(c[1] for c in corners) - 0.3; z1 = pz + max(c[1] for c in corners) + 0.3
        for x in range(max(0, int(math.floor(x0))), min(X, int(math.ceil(x1)))):
            for z in range(max(0, int(math.floor(z0))), min(Z, int(math.ceil(z1)))):
                if x + 0.8 > x0 and x + 0.2 < x1 and z + 0.8 > z0 and z + 0.2 < z1: walk[x, z] = False
    # 広場（出てくる所）から行ける所だけ
    sx, sz = int(lob['spawn'][0]), int(lob['spawn'][2])
    reach = np.zeros_like(walk); q = deque()
    if walk[sx, sz]: reach[sx, sz] = True; q.append((sx, sz))
    while q:
        x, z = q.popleft()
        for dx, dz in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            u, v = x + dx, z + dz
            if 0 <= u < X and 0 <= v < Z and walk[u, v] and not reach[u, v]: reach[u, v] = True; q.append((u, v))
    walk = reach

    def nearest(x, z):
        best, bd = None, 1e9
        for u in range(max(0, int(x) - 6), min(X, int(x) + 7)):
            for v in range(max(0, int(z) - 6), min(Z, int(z) + 7)):
                if walk[u, v]:
                    d = (u + 0.5 - x) ** 2 + (v + 0.5 - z) ** 2
                    if d < bd: best, bd = (u, v), d
        return best

    pois = []
    for model, px, py, pz, rot in lob['props']:
        if model not in POI_MODELS: continue
        P = np.array([p for q in pdata[model]['quads'] for p in q['p']])
        depth = -P[:, 2].min()
        fx, fz = rot_xz(0, -1, rot)
        c = nearest(px + fx * (depth + 1.0), pz + fz * (depth + 1.0))
        if c: pois.append((c, (-fx, -fz)))   # 寄ったら小物のほうを向く
    pc = nearest(lob['spawn'][0], lob['spawn'][2])
    if pc: pois.append((pc, None))

    def bfs(s, t):
        prev = {s: None}; q = deque([s])
        while q:
            c = q.popleft()
            if c == t: break
            for dx, dz in ((1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)):
                u, v = c[0] + dx, c[1] + dz
                if not (0 <= u < X and 0 <= v < Z) or not walk[u, v] or (u, v) in prev: continue
                if dx and dz and not (walk[c[0] + dx, c[1]] and walk[c[0], c[1] + dz]): continue   # 角を斜めに抜けない
                prev[(u, v)] = c; q.append((u, v))
        if t not in prev: return None
        path = []; c = t
        while c is not None: path.append(c); c = prev[c]
        return path[::-1]

    def los(p, q):
        n = int(max(abs(q[0] - p[0]), abs(q[1] - p[1])) * 3) + 1
        for i in range(n + 1):
            t = i / n; x = p[0] + (q[0] - p[0]) * t; z = p[1] + (q[1] - p[1]) * t
            for ox in (-0.3, 0.3):
                for oz in (-0.3, 0.3):
                    u, v = int(math.floor(x + 0.5 + ox)), int(math.floor(z + 0.5 + oz))
                    if not (0 <= u < X and 0 <= v < Z) or not walk[u, v]: return False
        return True

    def simplify(path):
        out = [path[0]]; i = 0
        while i < len(path) - 1:
            j = len(path) - 1
            while j > i + 1 and not los(path[i], path[j]): j -= 1
            out.append(path[j]); i = j
        return out

    rng = np.random.default_rng(seed)
    npcs = []
    for n, kind in enumerate(WALKERS):
        idx = rng.choice(len(pois), size=min(4, len(pois)), replace=False)
        stops = [pois[i] for i in idx]
        pts, waits = [], []
        ok = True
        for k in range(len(stops)):
            s, t = stops[k][0], stops[(k + 1) % len(stops)][0]
            path = bfs(s, t)
            if path is None: ok = False; break
            sp = simplify(path)
            for j, c in enumerate(sp[:-1]):
                pts.append([c[0] + 0.5, F0, c[1] + 0.5]); waits.append(float(rng.uniform(2.5, 7.0)) if j == 0 else 0.0)
        if not ok or len(pts) < 2: continue
        npcs.append({'kind': kind, 'mode': 0, 'scale': scale_of(kind), 'speed': 0.85 if kind in ('sage', 'dwarf') else 1.25 if kind == 'kid' else 1.1,
                     'phase': float(rng.uniform(0, 200)), 'pts': [v for p in pts for v in p], 'waits': waits, 'dir': [0.0, 0.0]})
    # 酒場の客：机やカウンターのそばのいす
    tables = [(p[1], p[3]) for p in lob['props'] if p[0] in ('bar_table', 'bar_counter', 'tavern_table')]
    seated = 0
    for model, px, py, pz, rot in lob['props']:
        if model != 'stool' or seated >= 4: continue
        near = [t for t in tables if (t[0] - px) ** 2 + (t[1] - pz) ** 2 < 2.2 ** 2]
        if not near: continue
        t = min(near, key=lambda t: (t[0] - px) ** 2 + (t[1] - pz) ** 2)
        d = np.array([t[0] - px, t[1] - pz]); d = d / (np.linalg.norm(d) + 1e-6)
        top = max(p[1] for q in pdata['stool']['quads'] for p in q['p'])
        kind = ['ginger', 'noble', 'adventurer', 'dwarf'][seated]
        npcs.append({'kind': kind, 'mode': 1, 'scale': scale_of(kind), 'speed': 0.0, 'phase': float(seated * 1.7), 'pts': [px, py + top, pz], 'waits': [0.0], 'dir': [float(d[0]), float(d[1])]})
        seated += 1
    # 広場の立ち話（2 人ずつ向き合う）
    for k, (ox, oz) in enumerate(((-4.0, 3.0), (5.0, -3.0))):
        c = nearest(lob['spawn'][0] + ox, lob['spawn'][2] + oz)
        if not c: continue
        for s in (-1, 1):
            kd = ['sage', 'wizard', 'cook', 'kid'][k * 2 + (s > 0)]
            npcs.append({'kind': kd, 'mode': 2, 'scale': scale_of(kd), 'speed': 0.0,
                         'phase': float(k * 2 + s), 'pts': [c[0] + 0.5 + s * 0.55, F0, c[1] + 0.5], 'waits': [0.0], 'dir': [-float(s), 0.0]})
    return npcs, walk, pois


def main():
    lob = json.load(open(sys.argv[1])); pdata = json.load(open(sys.argv[2]))
    npcs, walk, pois = compute(lob, pdata)
    print(len(npcs), 'npcs', sum(1 for n in npcs if n['mode'] == 0), 'walking', len(pois), 'stops')
    if len(sys.argv) > 3:
        from PIL import Image, ImageDraw
        X, Z = walk.shape; S = 8
        img = Image.new('RGB', (X * S, Z * S), (30, 30, 36)); d = ImageDraw.Draw(img)
        for x in range(X):
            for z in range(Z):
                if walk[x, z]: d.rectangle((x * S, z * S, x * S + S - 1, z * S + S - 1), fill=(70, 74, 82))
        cols = [(255, 120, 80), (120, 200, 255), (160, 255, 120), (255, 220, 90), (230, 120, 255), (255, 160, 160), (120, 255, 220), (200, 200, 255), (255, 255, 255)]
        for i, n in enumerate(npcs):
            p = np.array(n['pts']).reshape(-1, 3)
            if n['mode'] == 0:
                pts = [(x * S, z * S) for x, y, z in p] + [(p[0][0] * S, p[0][2] * S)]
                d.line(pts, fill=cols[i % len(cols)], width=2)
            else:
                x, y, z = p[0]; d.ellipse((x * S - 4, z * S - 4, x * S + 4, z * S + 4), fill=(255, 80, 80) if n['mode'] == 1 else (80, 255, 80))
        for (c, f) in pois: d.rectangle((c[0] * S + 2, c[1] * S + 2, c[0] * S + S - 2, c[1] * S + S - 2), outline=(255, 255, 0))
        img.save(sys.argv[3])


if __name__ == '__main__':
    main()
