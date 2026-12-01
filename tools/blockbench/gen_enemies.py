"""鉱山の敵 6 種のブロック調モデルを作る（設計書「3. 敵」）。

python3 tools/blockbench/gen_enemies.py <モデルの出力フォルダ> <確認画像の出力フォルダ>
  <name>.bbmodel        … Blockbench で開ける（テクスチャ・グループ・アニメーション入り）
  <name>.png            … テクスチャ（box UV）
  <name>_emission.png   … 光る所だけ（Unity の Emission マップ用）
  確認画像 <name>.png と全員を並べた lineup.png

見た目の方向（オーナーの参考画像に寄せたオリジナル）：
  暗い青みの灰色のまだらな石の体 ＋ 頭や肩から垂れる黄緑の苔 ＋ 黒いふちの光る紫の結晶（目と胸）。
単位は 16 = 1m。前は -Z（北）。足元が y = 0。
"""
import os, sys
import numpy as np
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.dirname(__file__))
from enemy_lib import Cube as C, Group as G, all_cubes, build_texture, write_bbmodel, render


# ---------------------------------------------------------------------------
# 坑道のハンター（倒せない。背の高い苔むした石像、約 3m）
# ---------------------------------------------------------------------------
def nushi():
    leg_l = G('leg_l', (-4, 13, 0), [C('leg_l', (-7, 0, -3), (-1, 13, 4), 'stone_dark')])
    leg_r = G('leg_r', (4, 13, 0), [C('leg_r', (1, 0, -3), (7, 13, 4), 'stone_dark')])
    arm_l = G('arm_l', (-11, 29, 0), [C('arm_l', (-13, 11, -2), (-9, 30, 3), 'stone'),
                                      C('fist_l', (-14, 7, -3), (-8, 12, 4), 'stone_light')])
    arm_r = G('arm_r', (11, 29, 0), [C('arm_r', (9, 11, -2), (13, 30, 3), 'stone'),
                                     C('fist_r', (8, 7, -3), (14, 12, 4), 'stone_light')])
    head = G('head', (-2, 31, 1), [
        C('head', (-6, 30, -3), (2, 47, 5), 'stone'),
        C('head_moss', (-7, 36, -4), (3, 48, 6), 'moss'),
        C('eye_socket', (-2, 39, -5), (3, 44, -4), 'socket'),
        C('eye', (-1, 40, -6), (2, 43, -5), 'crystal'),
        C('eye_shard', (0, 43, -6), (1, 45, -5), 'crystal', ('z', -22.5, (0.5, 43, -5.5))),
    ])
    body = G('body', (0, 13, 0), [
        C('body', (-9, 12, -5), (9, 31, 6), 'stone'),
        C('shoulder_moss', (1, 19, -6), (14, 32, 7), 'moss'),
        # 胸の結晶の束：黒い台座から、高さのちがう柱が生えて左右へ傾く
        C('chest_socket', (-6, 16, -6), (0, 25, -5), 'socket'),
        C('chest_crystal', (-5, 17, -8), (-1, 26, -6), 'crystal'),
        C('chest_shard_l', (-7, 17, -8), (-5, 23, -6), 'crystal', ('z', 22.5, (-6, 17, -7))),
        C('chest_shard_r', (-1, 17, -8), (1, 22, -6), 'crystal', ('z', -22.5, (0, 17, -7))),
        C('chest_shard_f', (-4, 16, -9), (-2, 19, -8), 'crystal'),
        # 背中から突き出る結晶
        C('back_shard_a', (-7, 26, 6), (-4, 34, 8), 'crystal', ('x', -22.5, (-5.5, 26, 7))),
        C('back_shard_b', (-3, 24, 6), (-1, 29, 8), 'crystal', ('z', -22.5, (-2, 24, 7))),
        C('back_shard_c', (-9, 27, 5), (-7, 31, 7), 'crystal', ('z', 22.5, (-8, 27, 6))),
        head, arm_l, arm_r,
    ])
    root = G('nushi', (0, 0, 0), [body, leg_l, leg_r])
    walk = {'name': 'walk', 'length': 1.6, 'bones': {
        'leg_l': {'rotation': [(0, (22, 0, 0)), (0.8, (-22, 0, 0)), (1.6, (22, 0, 0))]},
        'leg_r': {'rotation': [(0, (-22, 0, 0)), (0.8, (22, 0, 0)), (1.6, (-22, 0, 0))]},
        'arm_l': {'rotation': [(0, (-15, 0, 0)), (0.8, (15, 0, 0)), (1.6, (-15, 0, 0))]},
        'arm_r': {'rotation': [(0, (15, 0, 0)), (0.8, (-15, 0, 0)), (1.6, (15, 0, 0))]},
        'body': {'position': [(0, (0, 0, 0)), (0.4, (0, -0.6, 0)), (0.8, (0, 0, 0)), (1.2, (0, -0.6, 0)), (1.6, (0, 0, 0))],
                 'rotation': [(0, (0, 4, 0)), (0.8, (0, -4, 0)), (1.6, (0, 4, 0))]},
        'head': {'rotation': [(0, (0, 0, 3)), (0.8, (0, 0, -3)), (1.6, (0, 0, 3))]},
    }}
    chase = {'name': 'chase', 'length': 0.8, 'bones': {
        'leg_l': {'rotation': [(0, (35, 0, 0)), (0.4, (-35, 0, 0)), (0.8, (35, 0, 0))]},
        'leg_r': {'rotation': [(0, (-35, 0, 0)), (0.4, (35, 0, 0)), (0.8, (-35, 0, 0))]},
        'arm_l': {'rotation': [(0, (-70, 0, -10)), (0.4, (-50, 0, -10)), (0.8, (-70, 0, -10))]},   # 腕を前へ伸ばして追う
        'arm_r': {'rotation': [(0, (-50, 0, 10)), (0.4, (-70, 0, 10)), (0.8, (-50, 0, 10))]},
        'body': {'rotation': [(0, (12, 0, 0)), (0.8, (12, 0, 0))],
                 'position': [(0, (0, 0, 0)), (0.2, (0, -1, 0)), (0.4, (0, 0, 0)), (0.6, (0, -1, 0)), (0.8, (0, 0, 0))]},
    }}
    idle = {'name': 'idle', 'length': 4.0, 'interp': 'catmullrom', 'bones': {
        'head': {'rotation': [(0, (0, 0, 0)), (1.5, (0, 25, 4)), (2.5, (0, -20, -3)), (4.0, (0, 0, 0))]},   # 音を探して首を振る
        'body': {'position': [(0, (0, 0, 0)), (2.0, (0, -0.4, 0)), (4.0, (0, 0, 0))]},
        'arm_l': {'rotation': [(0, (0, 0, 0)), (2.0, (-4, 0, -3)), (4.0, (0, 0, 0))]},
        'arm_r': {'rotation': [(0, (0, 0, 0)), (2.0, (-4, 0, 3)), (4.0, (0, 0, 0))]},
    }}
    notice = {'name': 'notice', 'length': 1.2, 'loop': 'hold', 'bones': {   # 気づいた瞬間：振り向いて両腕を広げる
        'head': {'rotation': [(0, (0, 0, 0)), (0.25, (-15, 0, 0)), (1.2, (-10, 0, 0))]},
        'arm_l': {'rotation': [(0, (0, 0, 0)), (0.35, (-40, 0, -45)), (1.2, (-35, 0, -40))]},
        'arm_r': {'rotation': [(0, (0, 0, 0)), (0.35, (-40, 0, 45)), (1.2, (-35, 0, 40))]},
        'body': {'rotation': [(0, (0, 0, 0)), (0.3, (-10, 0, 0)), (1.2, (-6, 0, 0))]},
    }}
    return root, [idle, walk, chase, notice]


# ---------------------------------------------------------------------------
# 苔ダニ（どこでも。平たい石の虫、約 0.9m）
# ---------------------------------------------------------------------------
def moss_tick():
    legs = []
    for side, sx in (('l', -1), ('r', 1)):
        for i, z in enumerate((-5, -1, 3)):
            x_in = 6 * sx
            up = C('leg_%s%d_up' % (side, i), (min(x_in, x_in + 5 * sx), 4, z), (max(x_in, x_in + 5 * sx), 6, z + 2), 'stone_dark')
            lo = C('leg_%s%d_lo' % (side, i), (min(x_in + 4 * sx, x_in + 6 * sx), 0, z), (max(x_in + 4 * sx, x_in + 6 * sx), 5, z + 2), 'stone_dark')
            legs.append(G('leg_%s%d' % (side, i), (x_in, 5, z + 1), [up, lo]))
    head = G('head', (0, 5, -7), [
        C('head', (-4, 2, -11), (4, 7, -7), 'stone'),
        C('eye_l', (-3, 5, -12), (-1, 7, -11), 'crystal'),
        C('eye_r', (1, 5, -12), (3, 7, -11), 'crystal'),
        C('jaw_l', (-3, 1, -13), (-2, 4, -11), 'stone_dark'),
        C('jaw_r', (2, 1, -13), (3, 4, -11), 'stone_dark'),
    ])
    body = G('body', (0, 5, 0), [
        C('body', (-6, 3, -7), (6, 8, 7), 'stone'),
        C('back_moss', (-7, 4, -6), (7, 10, 8), 'moss'),
        C('back_shard', (-1, 10, 0), (1, 14, 2), 'crystal', ('x', -22.5, (0, 10, 1))),
        head, *legs])
    root = G('moss_tick', (0, 0, 0), [body])
    walk_bones = {}
    for side in 'lr':
        for i in range(3):
            ph = (i + (0 if side == 'l' else 1)) % 2
            a, b = (15, -15) if ph == 0 else (-15, 15)
            walk_bones['leg_%s%d' % (side, i)] = {'rotation': [(0, (0, a, 0)), (0.25, (0, b, 0)), (0.5, (0, a, 0))]}
    walk_bones['body'] = {'position': [(0, (0, 0, 0)), (0.125, (0, 0.5, 0)), (0.25, (0, 0, 0)), (0.375, (0, 0.5, 0)), (0.5, (0, 0, 0))]}
    walk = {'name': 'walk', 'length': 0.5, 'bones': walk_bones}
    bite = {'name': 'bite', 'length': 0.6, 'loop': 'once', 'bones': {
        'head': {'rotation': [(0, (0, 0, 0)), (0.2, (-20, 0, 0)), (0.3, (15, 0, 0)), (0.6, (0, 0, 0))],
                 'position': [(0, (0, 0, 0)), (0.3, (0, 0, -2)), (0.6, (0, 0, 0))]},
    }}
    emerge = {'name': 'emerge', 'length': 1.0, 'loop': 'once', 'bones': {   # 壁から這い出る
        'body': {'position': [(0, (0, 0, 14)), (1.0, (0, 0, 0))], 'rotation': [(0, (0, 0, 10)), (0.5, (0, 0, -8)), (1.0, (0, 0, 0))]},
    }}
    return root, [walk, bite, emerge]


# ---------------------------------------------------------------------------
# 灯り食い（浅い〜地底湖。石のかけらの羽の小さな虫、群れで飛ぶ、約 0.5m）
# ---------------------------------------------------------------------------
def lamp_eater():
    wing_l = G('wing_l', (-2, 4, 0), [C('wing_l', (-12, 3, -3), (-2, 4, 5), 'wing')])
    wing_r = G('wing_r', (2, 4, 0), [C('wing_r', (2, 3, -3), (12, 4, 5), 'wing')])
    body = G('body', (0, 2, 0), [
        C('body', (-2, 0, -3), (2, 4, 4), 'stone_light'),
        C('tail', (-1, 1, 4), (1, 3, 8), 'stone'),
        C('head', (-2, 1, -6), (2, 4, -3), 'stone'),
        C('eye_l', (-2, 2, -7), (-1, 3, -6), 'crystal'),
        C('eye_r', (1, 2, -7), (2, 3, -6), 'crystal'),
        C('tuft', (-2, 4, -2), (2, 6, 3), 'moss'),
        wing_l, wing_r])
    root = G('lamp_eater', (0, 0, 0), [body])
    flap = {'name': 'fly', 'length': 0.24, 'bones': {
        'wing_l': {'rotation': [(0, (0, 0, -35)), (0.12, (0, 0, 30)), (0.24, (0, 0, -35))]},
        'wing_r': {'rotation': [(0, (0, 0, 35)), (0.12, (0, 0, -30)), (0.24, (0, 0, 35))]},
        'body': {'position': [(0, (0, 0, 0)), (0.12, (0, 0.6, 0)), (0.24, (0, 0, 0))]},
    }}
    scatter = {'name': 'scatter', 'length': 0.5, 'loop': 'once', 'bones': {   # 光を振られて散る
        'body': {'rotation': [(0, (0, 0, 0)), (0.5, (0, 180, 25))], 'position': [(0, (0, 0, 0)), (0.5, (0, 6, 10))]},
    }}
    return root, [flap, scatter]


# ---------------------------------------------------------------------------
# 溶岩ナメクジ（熱の層。焦げた苔と橙の結晶、通った跡が熱い、約 1.5m）
# ---------------------------------------------------------------------------
def lava_slug():
    head = G('head', (0, 4, -8), [
        C('head', (-4, 1, -13), (4, 9, -7), 'lavarock'),
        C('stalk_l', (-3, 9, -12), (-2, 14, -11), 'lavarock'),
        C('stalk_r', (2, 9, -12), (3, 14, -11), 'lavarock'),
        C('eye_l', (-4, 13, -13), (-1, 16, -10), 'ember'),
        C('eye_r', (1, 13, -13), (4, 16, -10), 'ember'),
    ])
    tail = G('tail', (0, 0, 4), [
        C('tail', (-4, 0, 4), (4, 5, 15), 'lavarock'),
        C('tail_moss', (-5, 4, 5), (5, 7, 14), 'burnt'),
    ])
    body = G('body', (0, 0, 0), [
        C('body', (-5, 0, -8), (5, 7, 5), 'lavarock'),
        C('back_moss', (-6, 5, -7), (6, 9, 5), 'burnt'),
        C('back_ember', (-2, 9, -3), (1, 14, 0), 'ember'),
        C('back_ember_r', (1, 9, -1), (3, 12, 1), 'ember', ('z', -22.5, (2, 9, 0))),
        C('back_ember_l', (-4, 8, 1), (-2, 11, 3), 'ember', ('z', 22.5, (-3, 8, 2))),
        head, tail])
    root = G('lava_slug', (0, 0, 0), [body])
    crawl = {'name': 'crawl', 'length': 1.4, 'interp': 'catmullrom', 'bones': {
        'tail': {'rotation': [(0, (0, 0, 0)), (0.7, (6, 8, 0)), (1.4, (0, 0, 0))]},
        'head': {'rotation': [(0, (0, 0, 0)), (0.7, (-6, -6, 0)), (1.4, (0, 0, 0))]},
        'body': {'position': [(0, (0, 0, 0)), (0.7, (0, 0.5, -0.5)), (1.4, (0, 0, 0))]},
    }}
    return root, [crawl]


# ---------------------------------------------------------------------------
# 巣グモ（巨大クモの巣窟・クモの巣だまり。石の胴に苔、紫の目が 6 つ、約 1.3m 幅）
# ---------------------------------------------------------------------------
def nest_spider():
    legs = []
    for side, sx in (('l', -1), ('r', 1)):
        for i, z in enumerate((-6, -3, 0, 3)):
            x_in = 4 * sx
            up = C('leg_%s%d_up' % (side, i), (min(x_in, x_in + 9 * sx), 9, z), (max(x_in, x_in + 9 * sx), 11, z + 2), 'stone_dark')
            lo = C('leg_%s%d_lo' % (side, i), (min(x_in + 8 * sx, x_in + 10 * sx), 0, z), (max(x_in + 8 * sx, x_in + 10 * sx), 10, z + 2), 'stone_dark')
            legs.append(G('leg_%s%d' % (side, i), (x_in, 10, z + 1), [up, lo]))
    head = G('head', (0, 6, -7), [
        C('thorax', (-4, 3, -7), (4, 9, 2), 'stone'),
        C('eye_1', (-4, 7, -8), (-2, 9, -7), 'crystal'),
        C('eye_2', (-1, 7, -8), (1, 9, -7), 'crystal'),
        C('eye_3', (2, 7, -8), (4, 9, -7), 'crystal'),
        C('eye_4', (-3, 5, -8), (-2, 6, -7), 'crystal'),
        C('eye_5', (2, 5, -8), (3, 6, -7), 'crystal'),
        C('eye_6', (-1, 5, -8), (1, 6, -7), 'crystal'),
        C('fang_l', (-2, 1, -8), (-1, 4, -7), 'stone_light'),
        C('fang_r', (1, 1, -8), (2, 4, -7), 'stone_light'),
    ])
    abdomen = G('abdomen', (0, 8, 2), [
        C('abdomen', (-6, 4, 2), (6, 13, 14), 'stone'),
        C('abdomen_moss', (-7, 7, 1), (7, 14, 15), 'moss'),
        C('spinneret', (-1, 6, 14), (1, 8, 15), 'crystal'),
        C('abd_shard_a', (-2, 13, 6), (0, 17, 8), 'crystal', ('z', 22.5, (-1, 13, 7))),
        C('abd_shard_b', (1, 13, 9), (3, 16, 11), 'crystal', ('x', -22.5, (2, 13, 10))),
    ])
    root = G('nest_spider', (0, 0, 0), [G('body', (0, 6, 0), [head, abdomen, *legs])])
    wb = {}
    for side in 'lr':
        for i in range(4):
            ph = (i + (0 if side == 'l' else 1)) % 2
            a, b = (12, -12) if ph == 0 else (-12, 12)
            lift = (0, 0, 8 if side == 'l' else -8)
            wb['leg_%s%d' % (side, i)] = {'rotation': [(0, (0, a, 0)), (0.2, (lift[0], (a + b) / 2, lift[2])), (0.4, (0, b, 0)), (0.8, (0, a, 0))]}
    wb['abdomen'] = {'rotation': [(0, (0, 0, 0)), (0.4, (4, 0, 0)), (0.8, (0, 0, 0))]}
    walk = {'name': 'walk', 'length': 0.8, 'bones': wb}
    spit = {'name': 'spit', 'length': 0.8, 'loop': 'once', 'bones': {   # 糸を吐く：お尻を前へ向ける
        'abdomen': {'rotation': [(0, (0, 0, 0)), (0.3, (-55, 0, 0)), (0.8, (0, 0, 0))]},
        'head': {'rotation': [(0, (0, 0, 0)), (0.3, (10, 0, 0)), (0.8, (0, 0, 0))]},
    }}
    return root, [walk, spit]


# ---------------------------------------------------------------------------
# 結晶の番人（深淵。胸の結晶が弱点の大きな石像、約 3m）
# ---------------------------------------------------------------------------
def crystal_guardian():
    arm_l = G('arm_l', (-13, 33, 0), [C('arm_l', (-16, 13, -3), (-11, 34, 3), 'stone'),
                                      C('fist_l', (-17, 7, -4), (-10, 14, 4), 'stone_light'),
                                      C('shard_l1', (-15, 34, -2), (-12, 43, 1), 'crystal'),
                                      C('shard_l2', (-17, 34, -1), (-15, 40, 1), 'crystal', ('z', 22.5, (-16, 34, 0))),
                                      C('shard_l3', (-12, 34, 0), (-10, 38, 2), 'crystal', ('z', -22.5, (-11, 34, 1)))])
    arm_r = G('arm_r', (13, 33, 0), [C('arm_r', (11, 13, -3), (16, 34, 3), 'stone'),
                                     C('fist_r', (10, 7, -4), (17, 14, 4), 'stone_light'),
                                     C('shard_r1', (12, 34, -2), (15, 43, 1), 'crystal'),
                                     C('shard_r2', (15, 34, -1), (17, 40, 1), 'crystal', ('z', -22.5, (16, 34, 0))),
                                     C('shard_r3', (10, 34, 0), (12, 38, 2), 'crystal', ('z', 22.5, (11, 34, 1)))])
    head = G('head', (0, 36, 0), [
        C('head', (-5, 36, -5), (5, 46, 5), 'stone'),
        C('visor_socket', (-5, 39, -6), (5, 43, -5), 'socket'),
        C('visor', (-4, 40, -7), (4, 42, -6), 'crystal'),
        C('head_moss', (-6, 43, -6), (6, 47, 6), 'moss'),
    ])
    body = G('body', (0, 16, 0), [
        C('waist', (-8, 14, -4), (8, 18, 5), 'stone_dark'),
        C('torso', (-11, 18, -6), (11, 36, 7), 'stone'),
        C('core_socket', (-5, 22, -7), (5, 32, -6), 'socket'),
        C('core', (-3, 23, -9), (3, 33, -7), 'crystal'),
        C('core_l', (-6, 23, -9), (-3, 30, -7), 'crystal', ('z', 22.5, (-4.5, 23, -8))),
        C('core_r', (3, 23, -9), (6, 29, -7), 'crystal', ('z', -22.5, (4.5, 23, -8))),
        C('core_f', (-1, 22, -10), (1, 26, -9), 'crystal'),
        C('back_shard', (-3, 26, 7), (3, 36, 9), 'crystal', ('x', -22.5, (0, 26, 8))),
        C('back_shard_l', (-6, 27, 7), (-4, 32, 9), 'crystal', ('z', 22.5, (-5, 27, 8))),
        head, arm_l, arm_r])
    leg_l = G('leg_l', (-5, 14, 0), [C('leg_l', (-8, 0, -4), (-2, 14, 4), 'stone_dark')])
    leg_r = G('leg_r', (5, 14, 0), [C('leg_r', (2, 0, -4), (8, 14, 4), 'stone_dark')])
    root = G('crystal_guardian', (0, 0, 0), [body, leg_l, leg_r])
    walk = {'name': 'walk', 'length': 2.0, 'bones': {
        'leg_l': {'rotation': [(0, (18, 0, 0)), (1.0, (-18, 0, 0)), (2.0, (18, 0, 0))]},
        'leg_r': {'rotation': [(0, (-18, 0, 0)), (1.0, (18, 0, 0)), (2.0, (-18, 0, 0))]},
        'arm_l': {'rotation': [(0, (-10, 0, 0)), (1.0, (10, 0, 0)), (2.0, (-10, 0, 0))]},
        'arm_r': {'rotation': [(0, (10, 0, 0)), (1.0, (-10, 0, 0)), (2.0, (10, 0, 0))]},
        'body': {'position': [(0, (0, 0, 0)), (0.5, (0, -1, 0)), (1.0, (0, 0, 0)), (1.5, (0, -1, 0)), (2.0, (0, 0, 0))]},
    }}
    slam = {'name': 'slam', 'length': 1.6, 'loop': 'once', 'bones': {   # 両腕を振り上げて地面を叩く（胸が開いて弱点が見える）
        'arm_l': {'rotation': [(0, (0, 0, 0)), (0.7, (-160, 0, -10)), (0.9, (-20, 0, 0)), (1.6, (0, 0, 0))]},
        'arm_r': {'rotation': [(0, (0, 0, 0)), (0.7, (-160, 0, 10)), (0.9, (-20, 0, 0)), (1.6, (0, 0, 0))]},
        'body': {'rotation': [(0, (0, 0, 0)), (0.7, (-12, 0, 0)), (0.9, (18, 0, 0)), (1.6, (0, 0, 0))]},
    }}
    return root, [walk, slam]


ENEMIES = [
    ('nushi', '坑道のハンター', nushi, 101),
    ('crystal_guardian', '結晶の番人', crystal_guardian, 102),
    ('nest_spider', '巣グモ', nest_spider, 103),
    ('lava_slug', '溶岩ナメクジ', lava_slug, 104),
    ('moss_tick', '苔ダニ', moss_tick, 105),
    ('lamp_eater', '灯り食い', lamp_eater, 106),
]


def main():
    out, prev = sys.argv[1], sys.argv[2]
    os.makedirs(out, exist_ok=True); os.makedirs(prev, exist_ok=True)
    shots = []
    for key, jp, fn, seed in ENEMIES:
        root, anims = fn()
        cubes = list(all_cubes(root))
        names = [c.name for c in cubes]
        assert len(names) == len(set(names)), key + ': 立方体の名前が重なっている'
        tex, em = build_texture(cubes, seed)
        Image.fromarray(tex, 'RGBA').save(os.path.join(out, key + '.png'))
        Image.fromarray(em, 'RGBA').convert('RGB').save(os.path.join(out, key + '_emission.png'))
        write_bbmodel(os.path.join(out, key + '.bbmodel'), key, root, tex, anims)
        small = max(c.to[1] for c in cubes) < 20
        sc = 14 if small else 7
        a = render(cubes, tex, em, yaw=-35, pitch=22, scale=sc, size=(560, 560))
        b = render(cubes, tex, em, yaw=145, pitch=22, scale=sc, size=(560, 560), ref_human=False)
        sheet = Image.new('RGB', (1120, 600), (16, 17, 22))
        sheet.paste(a, (0, 40)); sheet.paste(b, (560, 40))
        d = ImageDraw.Draw(sheet)
        d.text((12, 10), f'{key}  ({len(cubes)} cubes, tex {tex.shape[1]}x{tex.shape[0]}, anims: {", ".join(x["name"] for x in anims)})  '
                         f'scale {"x2 " if small else ""}- grey figure = 1.8m', fill=(220, 220, 230))
        sheet.save(os.path.join(prev, key + '.png'))
        shots.append((key, render(cubes, tex, em, yaw=-30, pitch=18, scale=5, size=(300, 340), ref_human=False)))
    lineup = Image.new('RGB', (300 * len(shots), 360), (16, 17, 22))
    d = ImageDraw.Draw(lineup)
    for i, (key, im) in enumerate(shots):
        lineup.paste(im, (i * 300, 20)); d.text((i * 300 + 10, 4), key, fill=(220, 220, 230))
    lineup.save(os.path.join(prev, 'lineup.png'))


if __name__ == '__main__':
    main()
