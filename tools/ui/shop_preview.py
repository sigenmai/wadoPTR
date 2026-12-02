"""店の看板が拠点のどこに出るかの確認画像（GameSceneBuilder.Counter と ShopUIBuilder と同じ置き方を、拠点のデータの座標で）。

python3 tools/ui/shop_preview.py <lobby.json> <gen_shop の確認フォルダ（shop_<KEY>.png）> <出力の lobby.json>
  出力の lobby.json には看板（panels）と、窓口の前に立った目線のカメラ（locations）を入れる。
  そのあと mesh_lobby.py → PANELS_DIR=<確認フォルダ> render.js で撮る。
"""
import json, math, sys

# GameSceneBuilder の Counter(...) と同じ：モデル, 前へ, 高さ, 横, 看板
COUNTERS = [('market_stall', 1.4, 1.1, 0.0, 'SELL'), ('warehouse_stall', 1.6, 1.1, 0.0, 'DEPOSIT'),
            ('smith_stall', 1.6, 1.1, -0.9, 'PICKAXE'), ('smith_stall', 1.6, 1.1, 0.9, 'WEAPON'),
            ('workshop_bench', 1.6, 1.1, 0.0, 'BACKPACK')]
SIZE = {'SELL': (1.6, 1.12), 'DEPOSIT': (1.6, 1.12), 'PICKAXE': (1.6, 1.12), 'WEAPON': (1.6, 1.12),
        'BACKPACK': (1.6, 1.12), 'RETURN': (1.6, 0.88), 'GADGETS': (1.2, 1.12)}
RACK = (7.0, 4.0, 12.0)   # WorkshopBuilder.RACK


def main():
    lob = json.load(open(sys.argv[1])); out = sys.argv[3]
    panels, locs = [], []
    for model, front, height, side, key in COUNTERS:
        pi = next((p for p in lob['props'] if p[0] == model), None)
        if pi is None: continue
        _, px, py, pz, rot = pi
        fx, fz = 0.0, -1.0
        for _ in range(rot % 4): fx, fz = fz, -fx
        cx, cy, cz = px + fx * front - fz * side, py + height, pz + fz * front + fx * side
        c = [cx - fx * 0.1, cy + 2.65 - height, cz - fz * 0.1]
        w, h = SIZE[key]
        panels.append({'img': 'shop_%s.png' % key, 'c': c, 'n': [fx, 0, fz], 'w': w, 'h': h, 'tilt': 12})
        eye = [cx + fx * 2.4, py + 1.6, cz + fz * 2.4]
        locs.append({'name': 'shop_%s' % key, 'eye': eye, 'look': c})
        eye2 = [cx + fx * 5.0 + fz * 2.0, py + 2.2, cz + fz * 5.0 - fx * 2.0]
        locs.append({'name': 'shop_%s_far' % key, 'eye': eye2, 'look': [cx, py + 1.6, cz]})
    # 道具棚の上の黒板（部屋の中 +x を向く）
    c = [RACK[0] - 0.05, RACK[1] + 2.85, RACK[2] - 0.4]
    w, h = SIZE['GADGETS']
    panels.append({'img': 'shop_GADGETS.png', 'c': c, 'n': [1, 0, 0], 'w': w, 'h': h, 'tilt': 0})
    locs.append({'name': 'shop_GADGETS', 'eye': [RACK[0] + 3.2, RACK[1] + 1.6, RACK[2] - 0.4], 'look': [c[0], c[1] - 0.6, c[2]]})
    lob['panels'] = panels; lob['locations'] = locs
    json.dump(lob, open(out, 'w'), ensure_ascii=False)
    print(len(panels), 'panels')


if __name__ == '__main__':
    main()
