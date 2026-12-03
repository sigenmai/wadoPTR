"""拠点のブロックの種類（形・面のテクスチャ）。gen_lobby.py と書き出し（Unity・確認画像）で共通。

形（shape）：
  cube … 1 マスの立方体（となりが不透明な立方体なら面を省く）
  boxes … 1/16 単位の箱の組（いつも全部の面を出す）。手すり・階段・ランタン・金床など
  cross … 斜めに交わる 2 枚の板（鎖）
テクスチャ名は tools/blocktex/gen_blocks.py のタイル名。
"""

def cube(top, side=None, bottom=None, cutout=False):
    side = side or top; bottom = bottom or top
    return {'shape': 'cube', 'top': top, 'side': side, 'bottom': bottom, 'cutout': cutout}

def boxes(*bx, cutout=False, top_rot=False):
    """bx: (x0,y0,z0,x1,y1,z1, top, side, bottom)"""
    return {'shape': 'boxes', 'boxes': [list(b) for b in bx], 'cutout': cutout, 'top_rot': top_rot}

PD = 'planks_dark'; LG = 'log_dark_side'; LGT = 'log_dark_top'; AN = 'anvil'

def stairs(d, t=PD):
    """d：上る向き（n = -Z へ上る）。下半分の板 ＋ 上る側の上半分。"""
    hi = {'n': (0, 8, 0, 16, 16, 8), 's': (0, 8, 8, 16, 16, 16), 'w': (0, 8, 0, 8, 16, 16), 'e': (8, 8, 0, 16, 16, 16)}[d]
    return boxes((0, 0, 0, 16, 8, 16, t, t, t), (*hi, t, t, t))

def fence(ax):
    post = (6, 0, 6, 10, 16, 10, LGT, LG, LGT)
    if ax == 'x':
        return boxes(post, (0, 6, 7, 16, 8, 9, PD, PD, PD), (0, 12, 7, 16, 14, 9, PD, PD, PD))
    return boxes(post, (7, 6, 0, 9, 8, 16, PD, PD, PD), (7, 12, 0, 9, 14, 16, PD, PD, PD))

def minecart(fill):
    w = (AN, AN, AN)
    b = [(1, 1, 1, 15, 3, 15, *w), (1, 3, 1, 15, 10, 2, *w), (1, 3, 14, 15, 10, 15, *w),
         (1, 3, 2, 2, 10, 14, *w), (14, 3, 2, 15, 10, 14, *w), (3, 0, 2, 5, 2, 5, *w), (11, 0, 2, 13, 2, 5, *w),
         (3, 0, 11, 5, 2, 14, *w), (11, 0, 11, 13, 2, 14, *w)]
    if fill: b.append((2, 3, 2, 14, 9, 14, fill, fill, fill))
    return boxes(*b)

BLOCKS = {
    # ---- 地の石・洞窟 ----
    'stone': cube('stone'), 'hardstone': cube('hardstone'), 'cobble': cube('cobble'), 'gravel': cube('gravel'),
    'dirt': cube('dirt'), 'coal_ore': cube('coal_ore'), 'copper_ore': cube('copper_ore'), 'iron_ore': cube('iron_ore'),
    'gold_ore': cube('gold_ore'), 'skylight_stone': cube('skylight_stone'), 'blackrock': cube('blackrock'),
    # 鉱山（tools/mine の確認画像用。MineGen のブロック番号 → この名前）
    'silver_ore': cube('silver_ore'), 'teal_ore': cube('ore'), 'red_ore': cube('red_ore'), 'diamond_ore': cube('diamond_ore'),
    'rainbow_ore': cube('rainbow_ore'), 'planks_light': cube('planks'), 'water': cube('water'), 'moss_stone': cube('moss_stone'), 'bone': cube('bone'), 'silk': cube('silk'), 'star_iron': cube('star_iron'),
    'magma': cube('magma'),
    # ---- 建物 ----
    'stone_bricks': cube('stone_bricks'), 'stone_bricks_dark': cube('stone_bricks_dark'),
    'dark_tiles': cube('dark_tiles'), 'polished_stone': cube('polished_stone'), 'stone_trim': cube('stone_trim'),
    'planks_dark': cube(PD), 'log_dark': cube(LGT, LG, LGT),
    'crate': cube('crate'), 'barrel': cube('barrel_top', 'barrel_side', 'barrel_top'),
    'chest': cube('chest_top', 'chest_side', PD), 'furnace': cube('furnace_side', 'furnace_front', 'furnace_side'),
    'furnace_back': cube('furnace_side'),
    'gold_block': cube('gold_block'), 'copper_block': cube('copper_block'), 'iron_block': cube('iron_block'),
    'lava': cube('lava'), 'notice_board': cube(PD, 'notice_board', PD), 'market_board': cube(PD, 'market_board', PD),
    'cloth_red': cube('cloth_red'), 'cloth_orange': cube('cloth_orange'), 'crystal_lamp': cube('crystal_lamp'),
    'plaster': cube('plaster'), 'roof_tiles': cube('roof_tiles'), 'window_lit': cube(PD, 'window_lit', PD),
    # ---- 形のあるもの ----
    'slab_stone': boxes((0, 0, 0, 16, 8, 16, 'polished_stone', 'polished_stone', 'polished_stone')),
    'slab_planks': boxes((0, 0, 0, 16, 8, 16, PD, PD, PD)),
    'stairs_n': stairs('n'), 'stairs_s': stairs('s'), 'stairs_e': stairs('e'), 'stairs_w': stairs('w'),
    # 屋根（瓦の段）：roof_n は -Z へ上る（= 軒が +Z 側）
    'roof_n': stairs('n', 'roof_tiles'), 'roof_s': stairs('s', 'roof_tiles'), 'roof_e': stairs('e', 'roof_tiles'), 'roof_w': stairs('w', 'roof_tiles'),
    'roof_slab': boxes((0, 0, 0, 16, 8, 16, 'roof_tiles', 'roof_tiles', 'roof_tiles')),
    'fence_x': fence('x'), 'fence_z': fence('z'),
    'post': boxes((5, 0, 5, 11, 16, 11, LGT, LG, LGT)),
    'rail_x': boxes((0, 0, 0, 16, 1, 16, 'rail', 'rail', 'rail'), cutout=True, top_rot=True),
    'rail_z': boxes((0, 0, 0, 16, 1, 16, 'rail', 'rail', 'rail'), cutout=True),
    'chain': {'shape': 'cross', 'tex': 'chain', 'cutout': True},
    'lantern': boxes((4, 0, 4, 12, 9, 12, AN, 'lantern', AN), (6, 9, 6, 10, 11, 10, AN, AN, AN), cutout=True),
    'anvil': boxes((2, 0, 2, 14, 4, 14, AN, AN, AN), (5, 4, 4, 11, 9, 12, AN, AN, AN), (1, 9, 3, 15, 16, 13, AN, AN, AN)),
    'table': boxes((0, 12, 0, 16, 16, 16, PD, PD, PD), (1, 0, 1, 4, 12, 4, LGT, LG, LGT), (12, 0, 1, 15, 12, 4, LGT, LG, LGT),
                   (1, 0, 12, 4, 12, 15, LGT, LG, LGT), (12, 0, 12, 15, 12, 15, LGT, LG, LGT)),
    'bed': boxes((0, 0, 0, 16, 6, 16, PD, PD, PD), (0, 6, 0, 16, 9, 16, 'cloth_red', 'cloth_red', PD)),
    # 鉱山の建築（MineGen 26〜52。確認画像用）
    'cracked_bricks': cube('cracked_bricks'), 'vein_stone': cube('vein_stone'), 'mossy_bricks': cube('mossy_bricks'), 'carved_stone': cube('carved_stone'),
    'slab_dark': boxes((0, 0, 0, 16, 8, 16, 'stone_bricks_dark', 'stone_bricks_dark', 'stone_bricks_dark')),
    'stairs_dark_n': stairs('n', 'stone_bricks_dark'), 'stairs_dark_s': stairs('s', 'stone_bricks_dark'),
    'stairs_dark_e': stairs('e', 'stone_bricks_dark'), 'stairs_dark_w': stairs('w', 'stone_bricks_dark'),
    'beam_x': boxes((0, 5, 5, 16, 11, 11, LG, LG, LG)), 'beam_z': boxes((5, 5, 0, 11, 11, 16, LG, LG, LG)),
    'post_log': boxes((5, 0, 5, 11, 16, 11, LGT, LG, LGT)),
    'chain_post': boxes((6, 0, 6, 10, 16, 10, 'chain', 'chain', 'chain'), cutout=True),
    'deep_water': cube('deep_water'), 'hot_ore': cube('hot_ore'), 'deep_bricks': cube('deep_bricks'), 'deep_tiles': cube('deep_tiles'), 'deep_cracked': cube('deep_cracked'), 'deep_chiseled': cube('deep_chiseled'), 'sculk': cube('sculk'),
    'soul_lantern': boxes((4, 2, 4, 12, 11, 12, AN, 'soul_lantern', AN), (7, 11, 7, 9, 16, 9, 'chain', 'chain', 'chain'), cutout=True),
    'deep_slab': boxes((0, 0, 0, 16, 8, 16, 'deep_tiles', 'deep_bricks', 'deep_tiles')),
    'deep_stairs_n': stairs('n', 'deep_bricks'), 'deep_stairs_s': stairs('s', 'deep_bricks'), 'deep_stairs_e': stairs('e', 'deep_bricks'), 'deep_stairs_w': stairs('w', 'deep_bricks'),
    'deep_column': boxes((3, 0, 3, 13, 16, 13, 'deep_tiles', 'deep_chiseled', 'deep_tiles')),
    'minecart': minecart(None), 'minecart_gold': minecart('gold_ore'), 'minecart_copper': minecart('copper_ore'),
}

def is_full_opaque(b):
    return b['shape'] == 'cube' and not b['cutout']
