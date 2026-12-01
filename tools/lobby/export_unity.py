"""lobby.json を Unity の JsonUtility で読める形（lobby_unity.json）にする。
python3 tools/lobby/export_unity.py <lobby.json> <atlas.json> <lobby_unity.json>
ブロックの面はアトラスのタイル番号（行 × 列数 + 列）にしておく。"""
import json, sys

def main():
    lob = json.load(open(sys.argv[1])); atl = json.load(open(sys.argv[2]))
    cols = atl['cols']
    def tile(n):
        c, r = atl['tiles'][n]; return r * cols + c
    blocks, boxes = [], []
    for name in lob['names']:
        if name == 'air':
            blocks.append({'name': 'air', 'shape': -1, 'cutout': False, 'top': 0, 'side': 0, 'bottom': 0, 'topRot': False, 'boxStart': 0, 'boxCount': 0})
            continue
        b = lob['blocks'][name]
        d = {'name': name, 'cutout': bool(b['cutout']), 'topRot': bool(b.get('top_rot', False)), 'boxStart': len(boxes), 'boxCount': 0,
             'top': 0, 'side': 0, 'bottom': 0}
        if b['shape'] == 'cube':
            d.update(shape=0, top=tile(b['top']), side=tile(b['side']), bottom=tile(b['bottom']))
        elif b['shape'] == 'boxes':
            d['shape'] = 1
            for bx in b['boxes']:
                boxes.append({'min': [v / 16 for v in bx[0:3]], 'max': [v / 16 for v in bx[3:6]],
                              'top': tile(bx[6]), 'side': tile(bx[7]), 'bottom': tile(bx[8])})
            d['boxCount'] = len(b['boxes'])
        else:
            d.update(shape=2, top=tile(b['tex']), side=tile(b['tex']), bottom=tile(b['tex']))
        blocks.append(d)
    out = {'sizeX': lob['size'][0], 'sizeY': lob['size'][1], 'sizeZ': lob['size'][2], 'atlasCols': cols,
           'blocks': blocks, 'boxes': boxes, 'rle': lob['rle'],
           'lights': [{'pos': l[0:3], 'color': l[3:6], 'range': l[6], 'intensity': l[7]} for l in lob['lights']],
           'spawn': lob['spawn'], 'skyX': 44.5, 'skyZ': 38.5}
    json.dump(out, open(sys.argv[3], 'w'), separators=(',', ':'))

if __name__ == '__main__':
    main()
