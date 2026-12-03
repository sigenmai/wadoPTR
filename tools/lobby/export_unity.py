"""lobby.json を Unity の JsonUtility で読める形（lobby_unity.json）にする。
python3 tools/lobby/export_unity.py <lobby.json> <atlas.json> <lobby_unity.json>
ブロックの面はアトラスのタイル番号（行 × 列数 + 列）にしておく。"""
import json, os, sys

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
    # 専用モデル（tools/props/build_props.py の props.json）：使うモデルの形と、置き場所
    pdir = os.path.join(os.path.dirname(os.path.abspath(sys.argv[1])), '..', 'Models', 'Props')
    pdata = json.load(open(os.path.join(pdir, 'props.json')))
    # 置いた物 ＋ 出動トロッコで動かす物（遮断の棒・信号の黄と緑のランプ）
    used = sorted({p[0] for p in lob.get('props', [])} | ({'gate_arm', 'signal_lamp_yellow', 'signal_lamp_green'} if lob.get('train') else set()))
    # 鉱山の小物（MineDeco.cs の ModelName。ゲームのシーンで鉱山の中のプールに使う）
    import re
    deco = open(os.path.join(os.path.dirname(os.path.abspath(sys.argv[1])), '..', 'Scripts', 'Logic', 'MineDeco.cs')).read()
    body = deco[deco.index('string ModelName('):deco.index('string StructureName(')]
    mine_models = re.findall(r'case \d+: return "([a-z_0-9]+)";', body)
    assert mine_models, 'MineDeco.ModelName が読めない'
    # 道具・モジュール・背中のバックパック（WorkshopBuilder が使う）
    extra = [m for m in pdata if m.startswith(('module_', 'marker_', 'sword_', 'toy_', 'pickaxe_', 'part_', 'folk_', 'gold_bat', 'ore_item_', 'artifact_', 'elevator_'))] + ['worn_backpack', 'gadget_rack', 'module_table', 'ore_nugget', 'hook_gun', 'jump_pad',
             'zip_post', 'ladder', 'torch_stick', 'bomb', 'smoke_ball', 'whistle', 'bento', 'fuel_can', 'support_timber']
    used = sorted(set(used) | set(mine_models) | set(extra))
    models = []
    for m in used:
        v, n, uv, t = [], [], [], []
        for q in pdata[m]['quads']:
            b0 = len(v) // 3
            for pt in q['p']: v += pt
            for _ in range(4): n += q['n']
            for c in q['uv']: uv += c
            t += [b0, b0 + 1, b0 + 2, b0, b0 + 2, b0 + 3]
        models.append({'name': m, 'texture': pdata[m]['texture'], 'emission': pdata[m]['emission'], 'v': v, 'n': n, 'uv': uv, 't': t})
    # 重なった面（z ファイティング）：壁の面やほかの小物と同じ平面で重なる置き場所を 2mm ずらす（tools/props/zfight_lobby.py）
    sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'props'))
    import zfight_lobby
    zfight_lobby.nudge(lob, pdata)
    instances = [{'model': p[0], 'pos': p[1:4], 'rot': p[4]} for p in lob.get('props', [])]
    tr = lob.get('train')
    train = None if not tr else {'pos': tr['pos'], 'path': [c for p in tr['path'] for c in p], 'seats': [c for p in tr['seats'] for c in p],
                                 'lever': tr['lever'], 'crystal': tr['crystal'], 'gate': tr['gate'], 'lamps': [c for p in tr['lamps'] for c in p],
                                 'selector': tr['selector'], 'board': tr['board']}
    # 町の人（歩く道・座る・立ち話。tools/lobby/npc_routes.py）
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import npc_routes
    npcs, _, _ = npc_routes.compute(lob, pdata)
    out = {'npcs': npcs, 'propModels': models, 'propInstances': instances, 'train': train,
           'sizeX': lob['size'][0], 'sizeY': lob['size'][1], 'sizeZ': lob['size'][2], 'atlasCols': cols,
           'blocks': blocks, 'boxes': boxes, 'rle': lob['rle'],
           'lights': [{'pos': l[0:3], 'color': l[3:6], 'range': l[6], 'intensity': l[7]} for l in lob['lights']],
           'spots': [{'pos': p[0:3], 'target': p[3:6], 'color': p[6:9], 'intensity': p[9], 'angle': p[10], 'range': p[11]} for p in lob.get('spots', [])],
           'spawn': lob['spawn'], 'skyX': 44.5, 'skyZ': 38.5,
           # 煙・火の粉・炎（LobbyBuilder が粒子にする）：種類 0 煙・1 火の粉・2 炎、位置
           'fxKind': [{'smoke': 0, 'sparks': 1, 'fire': 2}[f[0]] for f in lob.get('fx', [])], 'fxPos': [c for f in lob.get('fx', []) for c in f[1:4]]}
    json.dump(out, open(sys.argv[3], 'w'), separators=(',', ':'))

if __name__ == '__main__':
    main()
