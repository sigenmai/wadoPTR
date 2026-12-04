"""専用モデルを全部作る：.bbmodel・テクスチャ・発光マップ・確認画像、拠点で使う形のデータ（props.json）。

python3 tools/props/build_props.py <モデルの出力フォルダ> <確認画像の出力フォルダ> [名前で絞る...]
props.json：モデルごとに、面ごとの四角形（位置・UV・法線）を 1/16 → ブロック単位で。拠点（mesh_lobby.py・LobbyBuilder.cs）が置く。
"""
import json, math, os, sys
import numpy as np
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from kit import Group, build, write_bbmodel, render, box_faces
from enemy_lib import face_geo
from models import MODELS
import zfight


def quads(cubes, W, H, fix=True, name=""):
    """面ごとの四角形（ブロック単位）。透明だけの面も含める（UV で切り抜かれる）。
    fix：ちがう箱どうしの重なった面（z ファイティング）を、小さいほうの箱を 2mm ずらして直す（zfight.py）。"""
    per = [_cube_quads(c, W, H) for c in cubes]
    if fix and len(per) > 1: zfight.fix(per, name)
    return [q for qs in per for q in qs]


def _cube_quads(c, W, H):
    out = []
    if True:
        uvs = box_faces(c.uv[0], c.uv[1], *c.size)
        for face, (p0, U, V, n) in face_geo(c).items():
            u0, v0, u1, v1 = uvs[face]
            if u0 == u1 or v0 == v1: continue
            pts = [p0, p0 + U, p0 + U + V, p0 + V]
            st = [(0, 0), (1, 0), (1, 1), (0, 1)]
            if np.dot(np.cross(U, V), n) < 0: pts, st = pts[::-1], st[::-1]
            uv = [((u0 + s * (u1 - u0)) / W, 1 - (v0 + t * (v1 - v0)) / H) for s, t in st]
            out.append({'p': [[round(float(v) / 16, 5) for v in q] for q in pts], 'n': [round(float(v), 4) for v in n], 'uv': [[round(a, 6), round(b, 6)] for a, b in uv]})
    return out


def main():
    json_only = '--json-only' in sys.argv   # 形のデータ（props.json）だけ作り直す（絵・.bbmodel・確認画像はそのまま）
    args = [a for a in sys.argv[1:] if a != '--json-only']
    out, prev = args[0], args[1]
    only = args[2:]
    os.makedirs(out, exist_ok=True); os.makedirs(prev, exist_ok=True)
    data = {}
    pj = os.path.join(out, 'props.json')
    if only and os.path.exists(pj): data = json.load(open(pj))
    for i, (name, fn) in enumerate(sorted(MODELS.items())):
        if only and not any(name.startswith(o) for o in only): continue
        parts = fn()
        names = [p.name for p in parts]
        dup = {n for n in names if names.count(n) > 1}
        assert not dup, (name, dup)
        root = Group(name, (0, 0, 0), parts)
        tex, em = build(parts, 500 + i * 13)
        H, W = tex.shape[:2]
        data[name] = {'texture': name + '.png', 'emission': name + '_emission.png', 'quads': quads(parts, W, H, name=name)}
        if json_only: continue
        Image.fromarray(tex, 'RGBA').save(os.path.join(out, name + '.png'))
        Image.fromarray(em, 'RGBA').convert('RGB').save(os.path.join(out, name + '_emission.png'))
        write_bbmodel(os.path.join(out, name + '.bbmodel'), name, root, tex, [])
        big = max(max(abs(v) for v in p.frm + p.to) for p in parts)
        sc = max(2, min(9, int(230 / max(16, big))))
        a = render(parts, tex, em, yaw=-30, pitch=24, scale=sc, size=(520, 520), ref_human=False, bg=(34, 40, 52))
        b = render(parts, tex, em, yaw=150, pitch=24, scale=sc, size=(520, 520), ref_human=False, bg=(34, 40, 52))
        sheet = Image.new('RGB', (1040, 548), (20, 22, 28)); sheet.paste(a, (0, 28)); sheet.paste(b, (520, 28))
        ImageDraw.Draw(sheet).text((10, 8), f'{name}  ({len(parts)} parts, tex {W}x{H})', fill=(230, 230, 230))
        sheet.save(os.path.join(prev, name + '.png'))
        print(name, len(parts), f'{W}x{H}')
    json.dump(data, open(pj, 'w'), separators=(',', ':'))


if __name__ == '__main__':
    main()
