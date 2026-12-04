"""鉱山の書き出し（mine_raw.json）の一部だけを切り出す（全体 128³ は確認画像の描画に重すぎるので）。

python3 tools/mine/crop_raw.py <mine_raw.json> <out.json> x0 y0 z0 x1 y1 z1 [cams.json]
  切り出した範囲の外は捨て、座標は (x0, y0, z0) を原点にずらす。生成物の場所（centers）も中にある物だけ。
  cams.json（任意）：[{name, title, eye:[x,y,z], look:[x,y,z]}]（元の座標）を prep_preview の後で足すため、out の 'extraCams' に入れる。
"""
import json, sys
import numpy as np


def main():
    raw = json.load(open(sys.argv[1])); out = sys.argv[2]
    x0, y0, z0, x1, y1, z1 = [int(v) for v in sys.argv[3:9]]
    X, Y, Z = raw['size']
    flat = np.zeros(X * Y * Z, np.uint8); pos = 0; r = raw['rle']
    for k in range(0, len(r), 2): flat[pos:pos + r[k + 1]] = r[k]; pos += r[k + 1]
    a = flat.reshape(Y, Z, X)[y0:y1, z0:z1, x0:x1].copy()
    # 切り口を石でふさぐ（外から光が入らないように）
    a[0, :, :] = np.where(a[0] == 0, 2, a[0])
    f = a.reshape(-1); rle = []
    i = 0
    while i < len(f):
        j = i
        while j < len(f) and f[j] == f[i] and j - i < 65535: j += 1
        rle += [int(f[i]), j - i]; i = j
    inside = lambda x, y, z: x0 <= x < x1 and y0 <= y < y1 and z0 <= z < z1
    res = dict(raw)
    res['size'] = [x1 - x0, y1 - y0, z1 - z0]; res['rle'] = rle
    res['props'] = [[m, x - x0, y - y0, z - z0, rot] for (m, x, y, z, rot) in raw['props'] if inside(x, y, z)]
    res['centers'] = [[st, cx - x0, fy - y0, cz - z0] for (st, cx, fy, cz) in raw['centers'] if inside(cx, fy, cz)]
    if len(sys.argv) > 9:
        cams = json.load(open(sys.argv[9]))
        res['extraCams'] = [{**c, 'eye': [c['eye'][0] - x0, c['eye'][1] - y0, c['eye'][2] - z0], 'look': [c['look'][0] - x0, c['look'][1] - y0, c['look'][2] - z0]} for c in cams]
    json.dump(res, open(out, 'w'), ensure_ascii=False)
    print('cropped', res['size'], len(res['props']), 'props', len(res['centers']), 'structures')


if __name__ == '__main__':
    main()
