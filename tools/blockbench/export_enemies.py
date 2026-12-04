"""敵のモデルを Unity 用に書き出す（部品ごとのメッシュと、アニメーションのキー）。

python3 tools/blockbench/export_enemies.py Assets/BlockWorld/Models/Enemies
  enemies.json … JsonUtility で読める形 {"enemies":[{name, texture, emission, groups:[{name, parent, pivot, v, n, uv, t}]}]}
  pivot はブロック単位の絶対位置、v はその部品の pivot からの位置（ブロック単位）。テクスチャは gen_enemies.py と同じ種で同じ物。
  clips … anims.py のクリップを 1 秒 15 コマで：{name, length, loop, hit, stride, curves:[{path（体の下の節の道）, kind 0 回転(度)・1 位置のずれ(ブロック), t, v(x,y,z…)}]}
  EnemyBuilder が AnimationClip と AnimatorController にする。
"""
import json, os, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'props'))
from enemy_lib import Cube, Group, all_cubes, build_texture, box_faces, face_geo
from gen_enemies import ENEMIES
from anims import CLIPS, CLIP_NAMES, sample
import zfight


def cube_quads(c, W, H, pivot, shift=None):
    v, n, uv, t = [], [], [], []
    uvs = box_faces(c.uv[0], c.uv[1], *c.size)
    for face, (p0, U, V, nn) in face_geo(c).items():
        u0, v0, u1, v1 = uvs[face]
        if u0 == u1 or v0 == v1: continue
        pts = [p0, p0 + U, p0 + U + V, p0 + V]
        st = [(0, 0), (1, 0), (1, 1), (0, 1)]
        if np.dot(np.cross(U, V), nn) < 0: pts, st = pts[::-1], st[::-1]
        b0 = len(v) // 3
        sh = shift.get(face, (0.0, 0.0, 0.0)) if shift else (0.0, 0.0, 0.0)   # 重なりを直したずれ（面ごと：箱を動かす・ひと回り大きくする）
        for q in pts: v += [round((float(q[i]) - pivot[i]) / 16 + sh[i], 5) for i in range(3)]
        for _ in range(4): n += [round(float(x), 4) for x in nn]
        for s_, t_ in st: uv += [round((u0 + s_ * (u1 - u0)) / W, 6), round(1 - (v0 + t_ * (v1 - v0)) / H, 6)]
        t += [b0, b0 + 1, b0 + 2, b0, b0 + 2, b0 + 3]
    return v, n, uv, t


def main():
    out = sys.argv[1]
    data = []
    for key, jp, fn, seed in ENEMIES:
        root, anims = fn()
        cubes = list(all_cubes(root))
        tex, em = build_texture(cubes, seed)        # UV を詰める（gen_enemies と同じ）
        H, W = tex.shape[:2]
        # 重なった面（z ファイティング）：立った姿で、小さいほうの箱を 2mm ずらす（tools/props/zfight.py）
        per, keys = [], []
        for c in cubes:
            qs, ks = [], []
            for face, (p0, U, V, nn) in face_geo(c).items():
                pts = [p0, p0 + U, p0 + U + V, p0 + V]
                qs.append({'p': [[float(x) / 16 for x in q] for q in pts], 'n': [float(x) for x in nn]}); ks.append(face)
            per.append(qs); keys.append(ks)
        before = [[list(q['p'][0]) for q in qs] for qs in per]
        zfight.fix(per, key)
        shift = {}
        for c, qs, ks, b in zip(cubes, per, keys, before):
            shift[id(c)] = {f: tuple(q['p'][0][i] - b0[i] for i in range(3)) for f, q, b0 in zip(ks, qs, b)}
        groups = []
        def walk(g, parent):
            idx = len(groups)
            gv, gn, guv, gt = [], [], [], []
            for c in g.children:
                if isinstance(c, Cube):
                    v, n, uv, t = cube_quads(c, W, H, g.origin, shift.get(id(c)))
                    base = len(gv) // 3
                    gv += v; gn += n; guv += uv; gt += [i + base for i in t]
            groups.append({'name': g.name, 'parent': parent, 'pivot': [round(x / 16, 5) for x in g.origin], 'v': gv, 'n': gn, 'uv': guv, 't': gt})
            for c in g.children:
                if isinstance(c, Group): walk(c, idx)
        walk(root, -1)
        # 壁越しに透ける光の場所（胸の核。無ければ体の真ん中）
        core = [c for c in cubes if c.name == 'core']
        if core:
            gp = [0.0, 0.0, 0.0]
            for c in core:
                for f, (p0, U, V, nn) in face_geo(c).items():
                    q = p0 + U * 0.5 + V * 0.5
                    gp = [gp[i] + q[i] / (6 * len(core)) for i in range(3)]
            glow = [round(v / 16, 4) for v in gp]
        else:
            glow = [0, 1.2, 0]
        paths = {}
        for g in groups:
            paths[g['name']] = '' if g['parent'] < 0 else (paths[groups[g['parent']]['name']] + '/' + g['name']).lstrip('/')
        clips = []
        for cn in CLIP_NAMES:
            c = CLIPS[key].get(cn)
            if c is None: continue
            curves = []
            for bone, kind, ts, vs in sample(c):
                assert bone in paths, key + ': 節が無い ' + bone
                curves.append({'path': paths[bone], 'kind': 0 if kind == 'rot' else 1, 't': ts, 'v': vs})
            clips.append({'name': cn, 'length': c['length'], 'loop': 1 if c['loop'] else 0, 'hit': c['hit'], 'stride': c['stride'], 'curves': curves})
        data.append({'name': key, 'title': jp, 'texture': key + '.png', 'emission': key + '_emission.png', 'glow': glow, 'groups': groups, 'clips': clips})
        print(key, len(groups), 'groups', sum(len(g['t']) // 6 for g in groups), 'quads')
    json.dump({'enemies': data}, open(os.path.join(out, 'enemies.json'), 'w'), ensure_ascii=False, separators=(',', ':'))


if __name__ == '__main__':
    main()
