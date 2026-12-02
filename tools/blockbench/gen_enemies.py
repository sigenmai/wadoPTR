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
# 坑道のハンター（倒せない。坑夫を狩る重い鎧の狩人、約 3.5m）
#   鎧の板を重ねた体・ぼろぼろの深緑の頭巾と外套・曲がった 2 本の角・兜のすき間の紫の目・胸の紫の核
#   右手に鉤の付いた長い銛（鎖を巻く）、左手に鎖で吊った獲物を誘うランタン、背中に獲物を入れる檻（中に盗んだ鉱石）
# ---------------------------------------------------------------------------
def hunter():
    def chain(prefix, x, ytop, z, n, axis='x'):
        out = []
        for i in range(n):
            y = ytop - i * 2
            if i % 2 == 0: out.append(C('%s%d' % (prefix, i), (x - 0.5, y - 2, z - 1), (x + 0.5, y, z + 1), 'chain'))
            else: out.append(C('%s%d' % (prefix, i), (x - 1, y - 2, z - 0.5), (x + 1, y, z + 0.5), 'chain'))
        return out

    legs = []
    for side, sx in (('l', -1), ('r', 1)):
        xs = sx * 4.5
        legs.append(G('leg_' + side, (xs, 21, 0), [
            C('thigh_' + side, (xs - 3, 13, -3), (xs + 3, 21, 3), 'leather'),
            C('thighplate_' + side, (xs - 3.5, 15, -4), (xs + 2.5, 21, -3), 'armor'),
            C('knee_' + side, (xs - 3.5, 11, -4.5), (xs + 3.5, 15, -2), 'armor_light'),
            C('kneespike_' + side, (xs - 1, 12, -5.5), (xs + 1, 14, -4.5), 'armor_light'),
            C('greave_' + side, (xs - 3, 3, -3), (xs + 3, 11, 3), 'armor'),
            C('greaveridge_' + side, (xs - 1, 4, -4), (xs + 1, 11, -3), 'armor_light'),
            C('greaveback_' + side, (xs - 2.5, 4, 3), (xs + 2.5, 10, 4), 'armor_dark'),
            C('boot_' + side, (xs - 3.5, 0, -6), (xs + 3.5, 3, 3.5), 'armor_dark'),
            C('toecap_' + side, (xs - 3, 0, -7), (xs + 3, 2, -6), 'armor'),
            C('spur_' + side, (xs - 0.5, 1, 3.5), (xs + 0.5, 2, 5.5), 'iron'),
        ]))
    # 背中の檻（獲物入れ）：鉄の柱と横木、中に盗んだ鉱石
    cage = []
    for i, (x, z) in enumerate(((-6, 6), (6, 6), (-6, 13), (6, 13))):
        cage.append(C('cagepost%d' % i, (x - 0.5, 26, z - 0.5), (x + 0.5, 41, z + 0.5), 'iron'))
    for j, y in enumerate((26, 33, 40)):
        cage += [C('cagebarF%d' % j, (-6, y, 5.5), (6, y + 1, 6.5), 'iron'), C('cagebarB%d' % j, (-6, y, 12.5), (6, y + 1, 13.5), 'iron'),
                 C('cagebarL%d' % j, (-6.5, y, 6), (-5.5, y + 1, 13), 'iron'), C('cagebarR%d' % j, (5.5, y, 6), (6.5, y + 1, 13), 'iron')]
    for k, x in enumerate((-3, 0, 3)):
        cage.append(C('cagebarV%d' % k, (x - 0.5, 26, 12.5), (x + 0.5, 40, 13.5), 'iron'))
    cage += [C('cagetop', (-7, 41, 5), (7, 42, 14), 'wood'), C('cagefloor', (-6, 25, 6), (6, 26, 13), 'wood'),
             C('loot1', (-4, 26, 8), (-1, 29, 11), 'crystal'), C('loot2', (1, 26, 9), (4, 28, 12), 'ember'), C('loot3', (-1, 26, 7), (1, 30, 9), 'crystal'),
             C('strapL', (-5, 28, 4), (-3, 42, 6), 'leather_dark'), C('strapR', (3, 28, 4), (5, 42, 6), 'leather_dark')]
    cage += chain('cagechain', 6.5, 40, 9.5, 5)
    # 頭（兜・頭巾・角・すき間の目）
    def horn(sx):
        sfx = 'l' if sx < 0 else 'r'
        def X(a, b): return (min(sx * a, sx * b), max(sx * a, sx * b))
        out = []
        for k, (a, b, y0, y1, zf) in enumerate(((3.5, 6, 48, 51, 1.5), (5, 7.5, 50, 53, 1.5), (6.5, 9, 52, 55, 1.2), (8, 10, 54, 57, 1), (9, 10.5, 56.5, 59.5, 0.6))):
            x0, x1 = X(a, b)
            out.append(C('horn%d%s' % (k, sfx), (x0, y0, -zf - 0.5), (x1, y1, zf - 0.5), 'bone'))
        x0, x1 = X(3.5, 6.5)
        out.append(C('hornband' + sfx, (x0, 48.5, -2.5), (x1, 49.5, 1.5), 'gold'))
        return out
    head = G('head', (0, 41, 0), [
        C('helm', (-4.5, 41, -4.5), (4.5, 50, 4.5), 'armor_dark'),
        C('faceplate', (-4, 42, -5.5), (4, 48, -4.5), 'armor'),
        C('visorslit', (-3, 46, -6), (3, 47, -5), 'eye'),
        C('visorbrow', (-4.5, 47, -6), (4.5, 48, -5), 'armor_light'),
        C('nosebar', (-0.5, 42, -6), (0.5, 46, -5), 'armor_light'),
        C('jaw', (-3.5, 41, -5.5), (3.5, 42, -4.5), 'armor_dark'),
        C('hoodtop', (-5.5, 48, -5), (5.5, 52, 6), 'cloth'),
        C('hoodL', (-6, 41, -4), (-4.5, 51, 6), 'cloth'),
        C('hoodR', (4.5, 41, -4), (6, 51, 6), 'cloth'),
        C('hoodback', (-5.5, 36, 5), (5.5, 51, 6.5), 'cloth'),
        C('hoodpoint', (-1.5, 50, 5), (1.5, 53, 8), 'cloth', ('x', -22.5, (0, 50, 5))),
    ] + horn(-1) + horn(1))
    # 腕（肩当てを重ねる・籠手）
    def arm(side, sx, extra):
        xa = sx * 11
        return G('arm_' + side, (sx * 9.5, 38, 0), [
            C('pauldron1_' + side, (xa - 4, 36, -5), (xa + 4, 41, 5), 'armor'),
            C('pauldron2_' + side, (xa - 4.5, 34, -5.5), (xa + 4.5, 37, 5.5), 'armor_light'),
            C('pauldron3_' + side, (xa - 4, 32, -5), (xa + 4, 34, 5), 'armor_dark'),
            C('pauldronspike_' + side, (xa + sx * 1 - 1, 41, -1), (xa + sx * 1 + 1, 44, 1), 'armor_light', ('z', -sx * 22.5, (xa, 41, 0))),
            C('upperarm_' + side, (xa - 2.5, 25, -2.5), (xa + 2.5, 32, 2.5), 'leather'),
            C('elbow_' + side, (xa - 3, 23, -3.5), (xa + 3, 26, 2), 'armor_light'),
            C('gauntlet_' + side, (xa - 3, 15, -3), (xa + 3, 23, 3), 'armor'),
            C('gauntletcuff_' + side, (xa - 3.5, 21, -3.5), (xa + 3.5, 23, 3.5), 'armor_dark'),
            C('fist_' + side, (xa - 2.5, 11, -3), (xa + 2.5, 15, 3), 'armor_dark'),
            C('knuckles_' + side, (xa - 2.5, 11, -4), (xa + 2.5, 13, -3), 'armor_light'),
        ] + extra)
    # 右手の銛：長い柄・巻いた鎖・鉤の刃（返し付き）
    xr = 11
    harpoon = [C('shaft', (xr - 1, 2, -4), (xr + 1, 58, -2), 'wood'),
               C('shaftring1', (xr - 1.5, 20, -4.5), (xr + 1.5, 21, -1.5), 'iron'), C('shaftring2', (xr - 1.5, 44, -4.5), (xr + 1.5, 45, -1.5), 'iron'),
               C('shaftbutt', (xr - 1.5, 1, -4.5), (xr + 1.5, 3, -1.5), 'iron'),
               C('hookbase', (xr - 1.5, 58, -4.5), (xr + 1.5, 61, -1.5), 'iron'),
               C('hookblade', (xr - 0.5, 61, -4), (xr + 0.5, 68, -2), 'armor_light'),
               C('hooktop', (xr - 0.5, 66, -9), (xr + 0.5, 68, -3), 'armor_light'),
               C('hookdown', (xr - 0.5, 61, -10), (xr + 0.5, 67, -8), 'armor_light'),
               C('hooktip', (xr - 0.5, 60, -9), (xr + 0.5, 62, -8), 'armor'),
               C('hookbarb', (xr - 0.5, 62, -8), (xr + 0.5, 63, -6), 'armor')]
    harpoon += chain('wrap', xr + 1.5, 36, -3, 4)
    # 左手のランタン（鎖で吊る。獲物を誘う光）
    xl = -11
    lantern = chain('lanchain', xl, 11, -1, 3) + [
        C('lancap', (xl - 2, 4, -3), (xl + 2, 5, 1), 'iron'),
        C('langlass', (xl - 1.5, 0.5, -2.5), (xl + 1.5, 4.5, 0.5), 'ember'),
        C('lanbase', (xl - 2, -0.5, -3), (xl + 2, 0.5, 1), 'iron'),
        C('lanring', (xl - 0.5, 5, -1.5), (xl + 0.5, 6, -0.5), 'iron')]
    body = G('body', (0, 21, 0), [
        C('pelvis', (-7, 20, -4), (7, 25, 4), 'leather'),
        C('belt', (-8, 24, -5), (8, 26, 5), 'leather_dark'),
        C('buckle', (-2, 24, -6), (2, 26, -5), 'gold'),
        C('pouchL', (-9.5, 20, -3), (-7, 25, 1), 'leather'), C('pouchR', (7, 20, -3), (9.5, 25, 1), 'leather'),
        C('tassetFL', (-6.5, 14, -5), (-1, 24, -4), 'cloth'), C('tassetFR', (1, 14, -5), (6.5, 24, -4), 'cloth'),
        C('tassetPlateL', (-6, 19, -6), (-1.5, 24, -5), 'armor'), C('tassetPlateR', (1.5, 19, -6), (6, 24, -5), 'armor'),
        C('capelow', (-7.5, 10, 4), (7.5, 26, 5), 'cloth'),
        C('abdomen', (-6.5, 25, -4), (6.5, 30, 4), 'armor_dark'),
        C('chestlow', (-7.5, 29, -5), (7.5, 33, 5), 'armor'),
        C('chestup', (-8.5, 32, -6), (8.5, 39, 5), 'armor'),
        C('chestridge', (-1, 29, -7), (1, 38, -6), 'armor_light'),
        C('coreSocket', (-2.5, 33, -7), (2.5, 37, -6), 'socket'),
        C('core', (-1.5, 34, -7.5), (1.5, 36, -6.5), 'crystal'),
        C('gorget', (-5.5, 39, -5), (5.5, 41, 4), 'armor_dark'),
        C('furL', (-11, 37, -5), (-3, 42, 6), 'fur'), C('furR', (3, 37, -5), (11, 42, 6), 'fur'),
        C('furBack', (-7, 36, 4), (7, 42, 7), 'fur'),
        C('cape', (-8, 18, 5), (8, 40, 6), 'cloth'),
    ] + chain('beltchainL', -7.5, 24, -5, 4) + cage + [head, arm('r', 1, harpoon), arm('l', -1, lantern)])
    root = G('nushi', (0, 0, 0), [body] + legs)
    walk = {'name': 'walk', 'length': 1.8, 'bones': {
        'leg_l': {'rotation': [(0, (20, 0, 0)), (0.9, (-20, 0, 0)), (1.8, (20, 0, 0))]},
        'leg_r': {'rotation': [(0, (-20, 0, 0)), (0.9, (20, 0, 0)), (1.8, (-20, 0, 0))]},
        'arm_l': {'rotation': [(0, (-10, 0, 0)), (0.9, (10, 0, 0)), (1.8, (-10, 0, 0))]},
        'body': {'position': [(0, (0, 0, 0)), (0.45, (0, -0.7, 0)), (0.9, (0, 0, 0)), (1.35, (0, -0.7, 0)), (1.8, (0, 0, 0))]},
        'head': {'rotation': [(0, (0, 8, 0)), (0.9, (0, -8, 0)), (1.8, (0, 8, 0))]},
    }}
    chase = {'name': 'chase', 'length': 0.8, 'bones': {
        'leg_l': {'rotation': [(0, (35, 0, 0)), (0.4, (-35, 0, 0)), (0.8, (35, 0, 0))]},
        'leg_r': {'rotation': [(0, (-35, 0, 0)), (0.4, (35, 0, 0)), (0.8, (-35, 0, 0))]},
        'arm_r': {'rotation': [(0, (-60, 0, 0)), (0.4, (-45, 0, 0)), (0.8, (-60, 0, 0))]},   # 銛を前へ構えて走る
        'body': {'rotation': [(0, (14, 0, 0)), (0.8, (14, 0, 0))]},
    }}
    idle = {'name': 'idle', 'length': 4.0, 'interp': 'catmullrom', 'bones': {
        'head': {'rotation': [(0, (0, 0, 0)), (1.5, (0, 30, 3)), (2.5, (0, -25, -3)), (4.0, (0, 0, 0))]},   # 獲物を探して首を振る
        'arm_l': {'rotation': [(0, (-15, 0, 0)), (2.0, (-25, 0, 0)), (4.0, (-15, 0, 0))]},                   # ランタンを掲げる
    }}
    return root, [idle, walk, chase]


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


from hunter import hunter as hunter2
from anims import CLIPS, CLIP_NAMES, to_bbmodel

# ---------------------------------------------------------------------------
# 火虫（浅い〜熱の層。光に集まる小さな火の虫。置いた松明に群がって食べてしまう、約 0.4m）
# ---------------------------------------------------------------------------
def ember_fly():
    wing_l = G('wing_l', (-1, 4, 0), [C('wing_l', (-8, 4, -2), (-1, 5, 3), 'wing')])
    wing_r = G('wing_r', (1, 4, 0), [C('wing_r', (1, 4, -2), (8, 5, 3), 'wing')])
    body = G('body', (0, 2, 0), [
        C('body', (-2, 1, -2), (2, 4, 3), 'stone_dark'),
        C('glow', (-2, 0, 2), (2, 3, 6), 'ember'),
        C('head', (-1, 2, -4), (1, 4, -2), 'stone'),
        C('eye_l', (-1, 3, -5), (0, 4, -4), 'ember'),
        C('eye_r', (0, 3, -5), (1, 4, -4), 'ember'),
        wing_l, wing_r])
    return G('ember_fly', (0, 0, 0), [body]), []


# ---------------------------------------------------------------------------
# ニセ鉱石（地底湖〜深淵。金の鉱石のブロックそっくり。近づくと口を開けて噛みつく、1m の箱）
# ---------------------------------------------------------------------------
def ore_mimic():
    lid = G('lid', (0, 8, 6), [
        C('lid', (-8, 8, -8), (8, 16, 8), 'stone'),
        C('ore_a', (-6, 13, -9), (-3, 15, -8), 'ember'), C('ore_b', (2, 10, -9), (5, 12, -8), 'ember'),
        C('ore_c', (-9, 11, -3), (-8, 14, 0), 'ember'), C('ore_d', (8, 9, 1), (8.5, 12, 4), 'ember'),
        C('ore_e', (-2, 16, -4), (2, 17, -1), 'ember'),
        C('teeth_t', (-7, 7, -8), (7, 8, -6), 'stone_light'),
        C('eye_l', (-5, 9, -9), (-3, 11, -8), 'crystal'), C('eye_r', (3, 9, -9), (5, 11, -8), 'crystal')])
    base = G('body', (0, 0, 0), [
        C('base', (-8, 0, -8), (8, 8, 8), 'stone'),
        C('ore_f', (-5, 3, -9), (-2, 6, -8), 'ember'), C('ore_g', (8, 2, -5), (8.5, 5, -2), 'ember'),
        C('tongue', (-3, 7, -6), (3, 8, 2), 'burnt'),
        C('teeth_b', (-7, 8, -8), (7, 9, -6), 'stone_light'),
        lid])
    return G('ore_mimic', (0, 0, 0), [base]), []


# ---------------------------------------------------------------------------
# 天井つかみ（地底湖〜深淵。高い天井に逆さにはりつき、真下を通った人に落ちてつかむ、約 1.2m）
# ---------------------------------------------------------------------------
def ceiling_grabber():
    arms = []
    for i, (ax, az) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1))):
        x0, z0 = ax * 4, az * 4
        up = C('arm%d_up' % i, (min(x0, x0 + ax * 6), 10, min(z0, z0 + az * 6)), (max(x0, x0 + ax * 6) + 0, 12, max(z0, z0 + az * 6)), 'stone_dark')
        lo = C('arm%d_lo' % i, (min(x0 + ax * 5, x0 + ax * 7), 1, min(z0 + az * 5, z0 + az * 7)), (max(x0 + ax * 5, x0 + ax * 7), 11, max(z0 + az * 5, z0 + az * 7)), 'stone')
        claw = C('arm%d_claw' % i, (min(x0 + ax * 4, x0 + ax * 6), 0, min(z0 + az * 4, z0 + az * 6)), (max(x0 + ax * 4, x0 + ax * 6), 2, max(z0 + az * 4, z0 + az * 6)), 'crystal')
        arms.append(G('arm%d' % i, (x0, 11, z0), [up, lo, claw]))
    body = G('body', (0, 12, 0), [
        C('body', (-5, 8, -5), (5, 16, 5), 'stone_dark'),
        C('moss', (-6, 14, -6), (6, 16, 6), 'moss'),
        C('eye', (-2, 7, -2), (2, 8, 2), 'crystal'),
        C('maw', (-3, 6, -3), (3, 8, 3), 'burnt'),
        *arms])
    return G('ceiling_grabber', (0, 0, 0), [body]), []


# ---------------------------------------------------------------------------
# 侵食の巨獣（★6 侵食だけ。深い青緑の巨体、光る枝分かれの角と尾、色あせた毛の脚。約 3m。遅いが一撃が重い）
# ---------------------------------------------------------------------------
def corrupt_behemoth():
    legs = []
    for side, sx in (('l', -1), ('r', 1)):
        for i, z in enumerate((-9, 9)):
            x0 = sx * 7
            legs.append(G('leg_%s%d' % (side, i), (x0, 16, z), [
                C('leg_%s%d' % (side, i), (x0 - 4, 0, z - 4), (x0 + 4, 16, z + 4), 'abyss'),
                C('fur_%s%d' % (side, i), (x0 - 4.5, 2, z - 4.5), (x0 + 4.5, 10, z + 4.5), 'pale'),
                C('hoof_%s%d' % (side, i), (x0 - 4, 0, z - 4), (x0 + 4, 2, z + 4), 'abyss_dark')]))
    antlers = []
    def branch(name, x, y, z, segs):
        out = []
        for k, (dx, dy, dz) in enumerate(segs):
            nx, ny, nz = x + dx, y + dy, z + dz
            out.append(C('%s%d' % (name, k), (min(x, nx) - 0.5, min(y, ny) - 0.5, min(z, nz) - 0.5), (max(x, nx) + 0.5, max(y, ny) + 0.5, max(z, nz) + 0.5), 'vein'))
            x, y, z = nx, ny, nz
        return out
    for sx in (-1, 1):
        antlers += branch('antA%d' % (sx + 1), sx * 3, 40, -14, [(sx * 2, 6, 0), (sx * 3, 5, 1), (sx * 4, 3, 0), (sx * 1, 5, 0)])
        antlers += branch('antB%d' % (sx + 1), sx * 5, 46, -14, [(sx * 6, 1, 0), (sx * 2, 4, 0)])
        antlers += branch('antC%d' % (sx + 1), sx * 8, 51, -13, [(sx * 5, -1, 0), (sx * 1, 3, 0)])
    head = G('head', (0, 30, -14), [
        C('head', (-6, 24, -22), (6, 38, -12), 'abyss'),
        C('brow', (-6.5, 34, -22.5), (6.5, 38, -21), 'abyss_dark'),
        C('eye_l', (-5, 31, -22.6), (-3, 33, -22), 'vein'), C('eye_r', (3, 31, -22.6), (5, 33, -22), 'vein'),
        C('trunk1', (-2, 14, -24), (2, 26, -20), 'abyss'), C('trunk2', (-1.5, 8, -25), (1.5, 14, -22), 'abyss_dark'),
        C('trunkglow', (-0.5, 9, -25.5), (0.5, 24, -25), 'vein'),
        C('tuskL', (-5, 18, -26), (-3, 26, -23), 'bone'), C('tuskR', (3, 18, -26), (5, 26, -23), 'bone'),
        *antlers])
    tail = G('tail', (0, 28, 14), [C('tail1', (-1, 26, 14), (1, 28, 20), 'vein'), C('tail2', (-1, 22, 19), (1, 27, 21), 'vein'),
                                  C('tail3', (-3, 19, 20), (1, 22, 22), 'vein')])
    spots = [C('spot%d' % k, (x - 1, y - 1, -12.6 if k % 2 else 13), (x + 1, y + 1, -12 if k % 2 else 13.6), 'vein')
             for k, (x, y) in enumerate(((-5, 22), (4, 27), (6, 19), (-7, 28)))]
    body = G('body', (0, 24, 0), [
        C('body', (-10, 14, -13), (10, 32, 14), 'abyss'),
        C('hump', (-8, 32, -11), (8, 36, 6), 'abyss_dark'),
        C('mane', (-10.5, 18, -13.5), (10.5, 30, -10), 'pale'),
        C('belly', (-9, 12, -10), (9, 14, 11), 'pale'),
        *spots, head, tail, *legs])
    return G('corrupt_behemoth', (0, 0, 0), [body]), []


# ---------------------------------------------------------------------------
# 侵食の顎（★6 侵食だけ。光る青緑の大きな頭と骨の牙、骨の脚の細い体で走ってくる。約 2.2m。速い）
# ---------------------------------------------------------------------------
def corrupt_maw():
    teeth = []
    for k in range(5):
        x = -6 + k * 3
        teeth.append(C('ttop%d' % k, (x, 24, -17), (x + 1, 28, -16), 'bone'))
        teeth.append(C('tbot%d' % k, (x + 1, 18, -16), (x + 2, 21, -15), 'bone'))
    jaw = G('jaw', (0, 22, -6), [C('jaw', (-7, 17, -17), (7, 21, -6), 'abyss'), C('jawglow', (-6, 20, -16), (6, 21, -7), 'vein'), *[t for t in teeth if t.name.startswith('tbot')]])
    head = G('head', (0, 26, -4), [
        C('skull', (-8, 22, -18), (8, 34, -4), 'abyss'),
        C('snout', (-7, 21, -20), (7, 28, -16), 'abyss_light'),
        C('crest1', (-7, 34, -12), (-4, 39, -8), 'vein'), C('crest2', (4, 34, -12), (7, 39, -8), 'vein'),
        C('crest3', (-2, 34, -7), (2, 37, -4), 'vein'),
        C('eye_l', (-7, 29, -18.6), (-4, 31, -18), 'vein'), C('eye_r', (4, 29, -18.6), (7, 31, -18), 'vein'),
        C('cheekbone_l', (-8.5, 23, -14), (-7.5, 30, -6), 'bone'), C('cheekbone_r', (7.5, 23, -14), (8.5, 30, -6), 'bone'),
        *[t for t in teeth if t.name.startswith('ttop')], jaw])
    ribs = [C('rib%d' % k, (-6, 14 - k * 3, -5), (6, 15 - k * 3, 6), 'bone') for k in range(3)]
    spine = [C('spine%d' % k, (-1, 25, -2 + k * 4), (1, 28, 0 + k * 4), 'bone') for k in range(4)]
    arm_l = G('arm_l', (-7, 22, -3), [C('arm_l', (-9, 8, -5), (-6, 22, -1), 'bone'), C('claw_l', (-10, 5, -7), (-5, 8, -1), 'bone')])
    arm_r = G('arm_r', (7, 22, -3), [C('arm_r', (6, 8, -5), (9, 22, -1), 'bone'), C('claw_r', (5, 5, -7), (10, 8, -1), 'bone')])
    leg_l = G('leg_l', (-4, 12, 4), [C('leg_l', (-6, 0, 2), (-2, 12, 6), 'bone'), C('foot_l', (-7, 0, -1), (-1, 2, 6), 'bone')])
    leg_r = G('leg_r', (4, 12, 4), [C('leg_r', (2, 0, 2), (6, 12, 6), 'bone'), C('foot_r', (1, 0, -1), (7, 2, 6), 'bone')])
    body = G('body', (0, 16, 0), [
        C('torso', (-7, 15, -6), (7, 26, 12), 'abyss'),
        C('glow1', (-3, 20, -6.6), (-1, 22, -6), 'vein'), C('glow2', (2, 17, -6.6), (4, 19, -6), 'vein'), C('glow3', (-5, 23, 12), (-3, 25, 12.6), 'vein'),
        C('tail', (-2, 18, 12), (2, 22, 22), 'abyss_dark'),
        *ribs, *spine, head, arm_l, arm_r, leg_l, leg_r])
    return G('corrupt_maw', (0, 0, 0), [body]), []


ENEMIES = [
    ('nushi', '坑道のハンター', hunter2, 101),
    ('crystal_guardian', '結晶の番人', crystal_guardian, 102),
    ('nest_spider', '巣グモ', nest_spider, 103),
    ('lava_slug', '溶岩ナメクジ', lava_slug, 104),
    ('moss_tick', '苔ダニ', moss_tick, 105),
    ('lamp_eater', '灯り食い', lamp_eater, 106),
    ('ember_fly', '火虫', ember_fly, 107),
    ('ore_mimic', 'ニセ鉱石', ore_mimic, 108),
    ('ceiling_grabber', '天井つかみ', ceiling_grabber, 109),
    ('corrupt_behemoth', '侵食の巨獣', corrupt_behemoth, 110),
    ('corrupt_maw', '侵食の顎', corrupt_maw, 111),
]


def main():
    out, prev = sys.argv[1], sys.argv[2]
    os.makedirs(out, exist_ok=True); os.makedirs(prev, exist_ok=True)
    shots = []
    for key, jp, fn, seed in ENEMIES:
        root, _ = fn()
        anims = [to_bbmodel(CLIPS[key][cn], cn) for cn in CLIP_NAMES if cn in CLIPS[key]]   # 本番の動き（anims.py）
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
