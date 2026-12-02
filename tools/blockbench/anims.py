"""敵のアニメーション（本格版）。すぐれたアクションゲームの原則で作る：
  - 予告 → 一撃 → 戻り（Minecraft Dungeons・Dark Souls）：攻撃の前に大きく溜めて見せ、避けられるようにする。一撃は速く、少し行きすぎて止まる
  - 吼えて止まる（Monster Hunter）：大物は気づいた瞬間に吼え、その間は動かない（追跡の合図・逃げ始める間合い）
  - のけぞり（Hollow Knight・Hades）：叩かれたら後ろへはねる。倒れるときは崩れて沈む
  - 重なり・遅れ（アニメーションの 12 原則）：腕・ランタン・腹・尾は体より少し遅れて揺れる。待機でも呼吸する
  - 歩幅：歩く・走るの 1 周で進む距離を決めておき、実際の速さに合わせて再生の速さを変える（足が滑らない）
曲線は関数で書き、1 秒 15 コマでキーにして書き出す（Unity では直線でつなぐ）。

クリップの番号（EnemyManager と同じ）：0 待機・1 歩く・2 走る・3 攻撃・4 のけぞり・5 倒れる・6 吼える・7 ひるむ
"""
import math

FPS = 15
CLIP_NAMES = ['idle', 'walk', 'run', 'attack', 'hit', 'death', 'notice', 'stagger']


# ---- 曲線の道具 ----
def ease(kind, x):
    x = max(0.0, min(1.0, x))
    if kind == 'in': return x * x * x
    if kind == 'out': return 1 - (1 - x) ** 3
    if kind == 'back':   # 行きすぎて戻る（一撃の止め）
        c1 = 1.70158 * 1.4; c3 = c1 + 1
        return 1 + c3 * (x - 1) ** 3 + c1 * (x - 1) ** 2
    if kind == 'step': return 1.0 if x >= 1 else 0.0
    return x * x * (3 - 2 * x)   # smooth


def keys(*pts):
    """(時刻, 値(x,y,z), 曲線) を順に。返す関数 f(t) は区間ごとにその曲線でつなぐ。"""
    def f(t):
        if t <= pts[0][0]: return pts[0][1]
        for (t0, v0, _), (t1, v1, e) in zip(pts, pts[1:]):
            if t <= t1:
                k = ease(e, (t - t0) / max(1e-6, t1 - t0))
                return tuple(a + (b - a) * k for a, b in zip(v0, v1))
        return pts[-1][1]
    return f


def wave(amp, period, phase=0.0, axis=0, offset=(0, 0, 0)):
    """くり返しの揺れ（axis の成分だけ）。"""
    def f(t):
        v = list(offset)
        v[axis] += amp * math.sin(2 * math.pi * (t / period + phase))
        return tuple(v)
    return f


def add(*fs):
    def f(t):
        out = [0.0, 0.0, 0.0]
        for g in fs:
            v = g(t)
            for i in range(3): out[i] += v[i]
        return tuple(out)
    return f


Z = (0, 0, 0)


def clip(length, loop, tracks, hit=-1.0, stride=0.0):
    """tracks：{骨: {'rot': f(t)（度）, 'pos': f(t)（ブロック）}}。hit：一撃が当たる時刻。stride：1 周で進む距離（ブロック）。"""
    return {'length': length, 'loop': loop, 'hit': hit, 'stride': stride, 'tracks': tracks}


# ---- 人型（結晶の番人）----
def biped_clips(heavy=1.0):
    P = 1.0 * heavy
    return {
        'idle': clip(2.4, True, {
            'body': {'pos': wave(0.02, 2.4, 0, 1)},
            'head': {'rot': add(wave(10, 4.8, 0, 1), wave(3, 2.4, 0.25, 0))},
            'arm_l': {'rot': wave(3, 2.4, 0.1, 0)}, 'arm_r': {'rot': wave(3, 2.4, 0.6, 0)}}),
        'walk': clip(1.1 * P, True, {
            'leg_l': {'rot': wave(24, 1.1 * P, 0, 0)}, 'leg_r': {'rot': wave(24, 1.1 * P, 0.5, 0)},
            'arm_l': {'rot': wave(16, 1.1 * P, 0.55, 0)}, 'arm_r': {'rot': wave(16, 1.1 * P, 0.05, 0)},
            'body': {'pos': wave(0.035, 0.55 * P, 0.25, 1), 'rot': wave(3, 1.1 * P, 0, 2)},
            'head': {'rot': wave(3, 1.1 * P, 0.3, 2)}}, stride=1.1),
        'run': clip(0.65 * P, True, {
            'leg_l': {'rot': wave(42, 0.65 * P, 0, 0)}, 'leg_r': {'rot': wave(42, 0.65 * P, 0.5, 0)},
            'arm_l': {'rot': wave(36, 0.65 * P, 0.5, 0)}, 'arm_r': {'rot': wave(36, 0.65 * P, 0.0, 0)},
            'body': {'rot': add(wave(0, 1, 0, 0, (-12, 0, 0)), wave(4, 0.65 * P, 0, 2)), 'pos': wave(0.07, 0.325 * P, 0.25, 1)},
            'head': {'rot': (lambda t: (10, 0, 0))}}, stride=2.0),
        # 両腕を頭の上へ振りかぶって溜め、たたきつける
        'attack': clip(1.4, False, {
            'arm_l': {'rot': keys((0, Z, 'smooth'), (0.6, (-150, 0, -10), 'out'), (0.8, (25, 0, 0), 'back'), (1.4, Z, 'smooth'))},
            'arm_r': {'rot': keys((0, Z, 'smooth'), (0.6, (-150, 0, 10), 'out'), (0.8, (25, 0, 0), 'back'), (1.4, Z, 'smooth'))},
            'body': {'rot': keys((0, Z, 'smooth'), (0.6, (10, 0, 0), 'out'), (0.8, (-18, 0, 0), 'back'), (1.4, Z, 'smooth')),
                     'pos': keys((0, Z, 'smooth'), (0.6, (0, 0, 0.12), 'out'), (0.8, (0, -0.05, -0.2), 'back'), (1.4, Z, 'smooth'))},
            'head': {'rot': keys((0, Z, 'smooth'), (0.6, (-15, 0, 0), 'out'), (0.8, (10, 0, 0), 'back'), (1.4, Z, 'smooth'))}}, hit=0.8),
        'hit': clip(0.4, False, {
            'body': {'rot': keys((0, Z, 'out'), (0.07, (14, 0, 0), 'out'), (0.4, Z, 'smooth')), 'pos': keys((0, Z, 'out'), (0.07, (0, 0, 0.1), 'out'), (0.4, Z, 'smooth'))},
            'head': {'rot': keys((0, Z, 'out'), (0.08, (18, 0, 0), 'out'), (0.4, Z, 'smooth'))}}),
        'death': clip(1.3, False, {
            'body': {'rot': keys((0, Z, 'out'), (0.2, (20, 0, 0), 'smooth'), (1.0, (25, 0, -85), 'in'), (1.3, (25, 0, -90), 'out')),
                     'pos': keys((0, Z, 'out'), (1.0, (0, -0.4, 0), 'in'), (1.3, (0, -0.45, 0), 'out'))},
            'arm_l': {'rot': keys((0, Z, 'out'), (0.4, (-40, 0, -30), 'smooth'), (1.3, (-10, 0, -60), 'smooth'))},
            'arm_r': {'rot': keys((0, Z, 'out'), (0.4, (-30, 0, 30), 'smooth'), (1.3, (-5, 0, 20), 'smooth'))},
            'head': {'rot': keys((0, Z, 'out'), (0.3, (25, 0, 0), 'smooth'), (1.3, (-20, 0, 15), 'smooth'))}}),
    }


# ---- 坑道のハンター（右手に銛、左手にランタン。重く、遅れて揺れる物が多い）----
def hunter_clips():
    """右手の銛（harpoon・手首で振る）と左手のランタン（lantern・振り子）は別の節。体より遅れて揺らす。"""
    S = 'smooth'
    c = {}
    c['idle'] = clip(3.2, True, {
        'body': {'pos': wave(0.04, 3.2, 0, 1), 'rot': wave(2, 3.2, 0.1, 0)},                # 重い呼吸
        'head': {'rot': add(wave(28, 6.4, 0, 1), wave(4, 3.2, 0.2, 0))},                    # 獲物を探して首を振る
        'arm_l': {'rot': wave(3, 3.2, 0.35, 0)},
        'lantern': {'rot': add(wave(7, 3.2, 0.55, 0), wave(5, 6.4, 0.3, 2))},                # 呼吸より遅れて揺れる
        'arm_r': {'rot': wave(2, 3.2, 0.5, 0)},
        'harpoon': {'rot': wave(2, 3.2, 0.7, 0)}})
    c['walk'] = clip(1.8, True, {
        'leg_l': {'rot': wave(20, 1.8, 0, 0)}, 'leg_r': {'rot': wave(20, 1.8, 0.5, 0)},
        'body': {'pos': wave(0.06, 0.9, 0.25, 1), 'rot': add(wave(5, 1.8, 0, 2), wave(3, 1.8, 0.25, 1))},   # 体重の移動
        'arm_l': {'rot': wave(10, 1.8, 0.55, 0)},
        'lantern': {'rot': add(wave(16, 1.8, 0.72, 0), wave(6, 1.8, 0.8, 2))},              # 腕よりさらに遅れて大きく振れる
        'arm_r': {'rot': wave(4, 1.8, 0.1, 0)},
        'harpoon': {'rot': wave(3, 0.9, 0.3, 0)},                                            # 一歩ごとに柄が弾む
        'head': {'rot': wave(8, 1.8, 0.3, 1)}}, stride=1.6)
    c['run'] = clip(1.0, True, {
        'leg_l': {'rot': wave(34, 1.0, 0, 0)}, 'leg_r': {'rot': wave(34, 1.0, 0.5, 0)},
        'body': {'rot': add(wave(0, 1, 0, 0, (-10, 0, 0)), wave(6, 1.0, 0, 2)), 'pos': wave(0.1, 0.5, 0.25, 1)},
        'arm_l': {'rot': wave(26, 1.0, 0.55, 0)},
        'lantern': {'rot': add(wave(0, 1, 0, 0, (-15, 0, 0)), wave(30, 1.0, 0.75, 0))},     # 引きずられて後ろへ流れる
        'arm_r': {'rot': add(wave(0, 1, 0, 0, (25, 0, 0)), wave(8, 1.0, 0.1, 0))},          # 銛を前へ構えて走る
        'harpoon': {'rot': add(wave(0, 1, 0, 0, (-20, 0, 0)), wave(6, 0.5, 0.2, 0))},
        'head': {'rot': (lambda t: (12, 0, 0))}}, stride=3.4)
    # 吼える：上体を起こし、銛を振り上げ、ランタンを突き出し、頭を細かく震わせる（この間は動かない）
    c['notice'] = clip(1.7, False, {
        'body': {'rot': keys((0, Z, S), (0.35, (16, 0, 0), 'out'), (1.3, (14, 0, 0), S), (1.7, Z, S)),
                 'pos': keys((0, Z, S), (0.35, (0, 0.12, 0.1), 'out'), (1.3, (0, 0.1, 0.1), S), (1.7, Z, S))},
        'head': {'rot': add(keys((0, Z, S), (0.35, (22, 0, 0), 'out'), (1.3, (20, 0, 0), S), (1.7, Z, S)),
                            lambda t: (0, 0, 5 * math.sin(t * 40) if 0.35 < t < 1.3 else 0))},
        'arm_l': {'rot': keys((0, Z, S), (0.4, (55, 0, -20), 'out'), (1.3, (50, 0, -18), S), (1.7, Z, S))},
        'lantern': {'rot': keys((0, Z, S), (0.5, (-40, 0, 0), 'out'), (0.8, (-25, 0, 0), S), (1.3, (-30, 0, 0), S), (1.7, Z, S))},
        'arm_r': {'rot': keys((0, Z, S), (0.4, (45, 0, 10), 'out'), (1.3, (42, 0, 10), S), (1.7, Z, S))},
        'harpoon': {'rot': keys((0, Z, S), (0.4, (-30, 0, 0), 'out'), (1.3, (-28, 0, 0), S), (1.7, Z, S))}})
    # 攻撃：拳を高く上げて銛を後ろへ倒す（長い溜め＝避ける合図）→ 踏み込んでつるはしのように鉤を前へ振り下ろす
    hit = 0.95
    c['attack'] = clip(1.8, False, {
        'arm_r': {'rot': keys((0, Z, S), (0.75, (75, 0, 10), 'out'), (hit, (-5, 0, 0), 'in'), (1.35, (0, 0, 0), S), (1.8, Z, S))},
        'harpoon': {'rot': keys((0, Z, S), (0.75, (35, 0, 0), 'out'), (hit, (-55, 0, 0), 'in'), (1.35, (-52, 0, 0), S), (1.8, Z, S))},
        'arm_l': {'rot': keys((0, Z, S), (0.75, (-20, 0, -20), 'out'), (hit, (25, 0, -10), 'back'), (1.8, Z, S))},
        'lantern': {'rot': keys((0, Z, S), (0.8, (25, 0, 0), S), (hit + 0.1, (-35, 0, 0), 'out'), (1.4, (15, 0, 0), S), (1.8, Z, S))},
        'body': {'rot': keys((0, Z, S), (0.75, (14, 20, 0), 'out'), (hit, (-24, -6, 0), 'back'), (1.35, (-20, -4, 0), S), (1.8, Z, S)),
                 'pos': keys((0, Z, S), (0.75, (0, 0.05, 0.25), 'out'), (hit, (0, -0.1, -0.6), 'back'), (1.35, (0, -0.08, -0.5), S), (1.8, Z, S))},
        'leg_l': {'rot': keys((0, Z, S), (0.75, (-8, 0, 0), 'out'), (hit, (22, 0, 0), 'back'), (1.35, (20, 0, 0), S), (1.8, Z, S))},
        'leg_r': {'rot': keys((0, Z, S), (0.75, (8, 0, 0), 'out'), (hit, (-18, 0, 0), 'back'), (1.35, (-15, 0, 0), S), (1.8, Z, S))},
        'head': {'rot': keys((0, Z, S), (0.75, (10, 15, 0), 'out'), (hit, (-8, 0, 0), 'back'), (1.8, Z, S))}}, hit=hit)
    # ひるむ：のけぞって半歩下がる。ランタンが大きく振れる
    c['stagger'] = clip(1.0, False, {
        'body': {'rot': keys((0, Z, 'out'), (0.12, (20, 0, -6), 'out'), (0.6, (16, 0, -4), S), (1.0, Z, S)),
                 'pos': keys((0, Z, 'out'), (0.15, (0, 0, 0.3), 'out'), (1.0, (0, 0, 0.1), S))},
        'head': {'rot': keys((0, Z, 'out'), (0.12, (20, 0, 10), 'out'), (1.0, Z, S))},
        'arm_r': {'rot': keys((0, Z, 'out'), (0.15, (-25, 0, 20), 'out'), (1.0, Z, S))},
        'arm_l': {'rot': keys((0, Z, 'out'), (0.15, (-20, 0, -25), 'out'), (1.0, Z, S))},
        'lantern': {'rot': keys((0, Z, 'out'), (0.25, (45, 0, 10), 'out'), (0.55, (-25, 0, -5), S), (0.8, (10, 0, 0), S), (1.0, Z, S))}})
    c['hit'] = clip(0.3, False, {'body': {'rot': keys((0, Z, 'out'), (0.06, (5, 0, 0), 'out'), (0.3, Z, S))}})
    return c


# ---- 多脚（巣グモ 8 本・苔ダニ 6 本）：互い違いの 2 組で歩く ----
def legs_clips(nleg, pounce=True):
    names = ['leg_l%d' % i for i in range(nleg)] + ['leg_r%d' % i for i in range(nleg)]
    def group(n):
        side = 0 if n.startswith('leg_l') else 1
        i = int(n[-1])
        return (i + side) % 2   # 互い違い

    def gait(period, swing, lift):
        tr = {}
        for n in names:
            g = group(n); sx = -1 if n.startswith('leg_l') else 1
            tr[n] = {'rot': add(wave(swing, period, 0.5 * g, 1), lambda t, g=g, sx=sx: (0, 0, sx * lift * max(0.0, math.sin(2 * math.pi * (t / period + 0.5 * g)))))}
        return tr

    c = {}
    idle = {n: {'rot': wave(4, 2.0, 0.1 * int(n[-1]), 2)} for n in names}
    idle['body'] = {'pos': wave(0.01, 2.0, 0, 1)}
    c['idle'] = clip(2.0, True, idle)
    w = gait(0.5, 22, 18); w['body'] = {'pos': wave(0.015, 0.25, 0, 1)}
    c['walk'] = clip(0.5, True, w, stride=0.5)
    r = gait(0.3, 30, 24); r['body'] = {'pos': wave(0.02, 0.15, 0, 1), 'rot': (lambda t: (-6, 0, 0))}
    c['run'] = clip(0.3, True, r, stride=0.9)
    # 飛びかかり（クモ）／噛みつき（ダニ）：低く溜めて、前へ跳ぶ
    a = {n: {'rot': keys((0, Z, 'smooth'), (0.4, (0, 0, (-1 if n.startswith('leg_l') else 1) * -20), 'out'),
                         (0.55, (0, 0, (-1 if n.startswith('leg_l') else 1) * 25), 'back'), (0.9, Z, 'smooth'))} for n in names}
    a['body'] = {'pos': keys((0, Z, 'smooth'), (0.4, (0, -0.08, 0.1), 'out'), (0.55, (0, 0.12, -0.55 if pounce else -0.25), 'back'), (0.9, Z, 'smooth')),
                 'rot': keys((0, Z, 'smooth'), (0.4, (10, 0, 0), 'out'), (0.55, (-15, 0, 0), 'back'), (0.9, Z, 'smooth'))}
    a['head'] = {'rot': keys((0, Z, 'smooth'), (0.4, (-15, 0, 0), 'out'), (0.55, (20, 0, 0), 'back'), (0.9, Z, 'smooth'))}
    c['attack'] = clip(0.9, False, a, hit=0.55)
    c['hit'] = clip(0.35, False, {'body': {'pos': keys((0, Z, 'out'), (0.06, (0, 0.05, 0.12), 'out'), (0.35, Z, 'smooth')),
                                           'rot': keys((0, Z, 'out'), (0.06, (12, 0, 0), 'out'), (0.35, Z, 'smooth'))}})
    # 倒れる：ひっくり返って脚を縮める
    d = {n: {'rot': keys((0, Z, 'out'), (0.5, (0, 0, (-1 if n.startswith('leg_l') else 1) * -70), 'smooth'), (1.0, (0, 0, (-1 if n.startswith('leg_l') else 1) * -80), 'smooth'))} for n in names}
    d['body'] = {'rot': keys((0, Z, 'out'), (0.5, (0, 0, 170), 'out'), (1.0, (0, 0, 180), 'smooth')),
                 'pos': keys((0, Z, 'out'), (0.25, (0, 0.2, 0), 'out'), (0.6, (0, 0.05, 0), 'in'), (1.0, Z, 'smooth'))}
    c['death'] = clip(1.0, False, d)
    return c


def slug_clips():
    return {
        'idle': clip(2.0, True, {'body': {'pos': wave(0.015, 2.0, 0, 1)}, 'head': {'rot': wave(8, 4.0, 0, 1)}, 'tail': {'rot': wave(10, 2.0, 0.3, 1)}}),
        # 伸びて縮む（尺取り）：頭が先、尾が遅れて付いてくる
        'walk': clip(1.2, True, {'head': {'pos': wave(0.08, 1.2, 0, 2), 'rot': wave(6, 1.2, 0.1, 0)}, 'tail': {'pos': wave(0.08, 1.2, 0.35, 2), 'rot': wave(14, 1.2, 0.2, 1)},
                                 'body': {'pos': wave(0.02, 0.6, 0, 1)}}, stride=0.5),
        'run': clip(0.8, True, {'head': {'pos': wave(0.1, 0.8, 0, 2)}, 'tail': {'pos': wave(0.1, 0.8, 0.35, 2), 'rot': wave(18, 0.8, 0.2, 1)}}, stride=0.6),
        'attack': clip(1.1, False, {'head': {'rot': keys((0, Z, 'smooth'), (0.55, (40, 0, 0), 'out'), (0.7, (-25, 0, 0), 'back'), (1.1, Z, 'smooth')),
                                             'pos': keys((0, Z, 'smooth'), (0.55, (0, 0.1, 0.05), 'out'), (0.7, (0, -0.05, -0.2), 'back'), (1.1, Z, 'smooth'))}}, hit=0.7),
        'hit': clip(0.35, False, {'body': {'pos': keys((0, Z, 'out'), (0.06, (0, 0, 0.1), 'out'), (0.35, Z, 'smooth'))}}),
        'death': clip(1.0, False, {'body': {'pos': keys((0, Z, 'out'), (1.0, (0, -0.18, 0), 'in'))}, 'head': {'rot': keys((0, Z, 'out'), (1.0, (20, 0, 10), 'smooth'))},
                                   'tail': {'rot': keys((0, Z, 'out'), (1.0, (0, 25, 0), 'smooth'))}}),
    }


def lamp_clips():
    flap = lambda period, amp: {'wing_l': {'rot': wave(amp, period, 0, 2)}, 'wing_r': {'rot': wave(-amp, period, 0, 2)}}
    idle = flap(0.28, 40); idle['body'] = {'pos': wave(0.06, 1.4, 0, 1)}
    walk = flap(0.22, 45); walk['body'] = {'pos': wave(0.05, 0.9, 0, 1), 'rot': (lambda t: (-8, 0, 0))}
    run = flap(0.16, 50); run['body'] = {'rot': (lambda t: (-18, 0, 0))}
    att = flap(0.12, 50)
    att['body'] = {'rot': keys((0, Z, 'smooth'), (0.4, (25, 0, 0), 'out'), (0.6, (-55, 0, 0), 'back'), (1.0, Z, 'smooth')),
                   'pos': keys((0, Z, 'smooth'), (0.4, (0, 0.25, 0.2), 'out'), (0.6, (0, -0.3, -0.6), 'back'), (1.0, Z, 'smooth'))}
    death = {'wing_l': {'rot': keys((0, Z, 'out'), (1.0, (0, 0, 70), 'smooth'))}, 'wing_r': {'rot': keys((0, Z, 'out'), (1.0, (0, 0, -70), 'smooth'))},
             'body': {'rot': keys((0, Z, 'out'), (1.0, (0, 720, 40), 'in')), 'pos': keys((0, Z, 'out'), (1.0, (0, -1.2, 0), 'in'))}}
    return {'idle': clip(1.4, True, idle), 'walk': clip(0.9, True, walk, stride=1.2), 'run': clip(0.48, True, run, stride=1.6),
            'attack': clip(1.0, False, att, hit=0.6),
            'hit': clip(0.3, False, {'body': {'pos': keys((0, Z, 'out'), (0.06, (0, 0.1, 0.15), 'out'), (0.3, Z, 'smooth'))}}),
            'death': clip(1.0, False, death)}


def fly_clips():
    """火虫：速い羽ばたき。攻撃は体当たり。"""
    c = lamp_clips()
    flap = lambda period, amp: {'wing_l': {'rot': wave(amp, period, 0, 2)}, 'wing_r': {'rot': wave(-amp, period, 0, 2)}}
    idle = flap(0.12, 45); idle['body'] = {'pos': wave(0.08, 0.8, 0, 1)}
    c['idle'] = clip(0.8, True, idle)
    return c


def mimic_clips():
    """ニセ鉱石：待つ間は完全に止まる（ブロックのふり）。跳ねて追い、ふたの口で噛む。"""
    lid = lambda f: {'lid': {'rot': f}}
    walk = {'body': {'pos': keys((0, Z, 'out'), (0.2, (0, 0.35, 0), 'in'), (0.4, Z, 'out'), (0.5, Z, 'smooth'))}, 'lid': {'rot': keys((0, Z, 'out'), (0.2, (-25, 0, 0), 'in'), (0.4, Z, 'smooth'), (0.5, Z, 'smooth'))}}
    att = {'lid': {'rot': keys((0, Z, 'smooth'), (0.45, (-70, 0, 0), 'out'), (0.6, (5, 0, 0), 'back'), (1.0, Z, 'smooth'))},
           'body': {'pos': keys((0, Z, 'smooth'), (0.45, (0, 0, 0.15), 'out'), (0.6, (0, 0.15, -0.5), 'back'), (1.0, Z, 'smooth'))}}
    notice = {'lid': {'rot': keys((0, Z, 'out'), (0.3, (-60, 0, 0), 'back'), (0.9, (-60, 0, 0), 'smooth'), (1.2, Z, 'smooth'))},
              'body': {'rot': add(wave(6, 0.12, 0, 2), lambda t: (0, 0, 0))}}
    death = {'lid': {'rot': keys((0, Z, 'out'), (0.6, (-100, 0, 0), 'smooth'), (1.0, (-100, 0, 0), 'smooth'))},
             'body': {'pos': keys((0, Z, 'out'), (1.0, (0, -0.2, 0), 'in')), 'rot': keys((0, Z, 'out'), (1.0, (0, 0, 15), 'smooth'))}}
    return {'idle': clip(2.0, True, {'body': {'pos': lambda t: (0, 0, 0)}}),
            'walk': clip(0.5, True, walk, stride=0.8), 'run': clip(0.5, True, walk, stride=1.0),
            'attack': clip(1.0, False, att, hit=0.6),
            'hit': clip(0.3, False, {'body': {'pos': keys((0, Z, 'out'), (0.06, (0, 0.05, 0.12), 'out'), (0.3, Z, 'smooth'))}, 'lid': {'rot': keys((0, Z, 'out'), (0.06, (-20, 0, 0), 'out'), (0.3, Z, 'smooth'))}}),
            'death': clip(1.0, False, death), 'notice': clip(1.2, False, notice)}


def grabber_clips():
    """天井つかみ：逆さに揺れて待ち、落ちて腕で抱え込む。"""
    sway = {'arm%d' % i: {'rot': wave(6, 2.4, i * 0.25, 0)} for i in range(4)}
    sway['body'] = {'rot': wave(3, 3.0, 0, 2)}
    grab = {'arm%d' % i: {'rot': keys((0, Z, 'smooth'), (0.4, ((-1 if i < 2 else 1) * -35, 0, 0), 'out'), (0.6, ((-1 if i < 2 else 1) * 40, 0, 0), 'back'), (1.0, ((-1 if i < 2 else 1) * 30, 0, 0), 'smooth'))} for i in range(4)}
    crawl = {'arm%d' % i: {'rot': wave(25, 0.6, i * 0.5, 0)} for i in range(4)}
    death = {'body': {'pos': keys((0, Z, 'in'), (0.6, (0, -0.8, 0), 'in'), (1.0, (0, -0.9, 0), 'out')), 'rot': keys((0, Z, 'out'), (1.0, (0, 90, 160), 'smooth'))}}
    return {'idle': clip(3.0, True, sway), 'walk': clip(0.6, True, crawl, stride=0.8), 'run': clip(0.6, True, crawl, stride=1.2),
            'attack': clip(1.0, False, grab, hit=0.6),
            'hit': clip(0.3, False, {'body': {'pos': keys((0, Z, 'out'), (0.06, (0, 0.1, 0), 'out'), (0.3, Z, 'smooth'))}}),
            'death': clip(1.0, False, death)}


CLIPS = {
    'nushi': hunter_clips(),
    'crystal_guardian': biped_clips(1.25),
    'nest_spider': legs_clips(4, pounce=True),
    'moss_tick': legs_clips(3, pounce=False),
    'lava_slug': slug_clips(),
    'lamp_eater': lamp_clips(),
    'ember_fly': fly_clips(),
    'ore_mimic': mimic_clips(),
    'ceiling_grabber': grabber_clips(),
    'corrupt_behemoth': legs_clips(2, pounce=False),
    'corrupt_maw': biped_clips(0.8),
}


def sample(c):
    """クリップを 1 秒 15 コマのキーにする：[(骨, 'rot'|'pos', [時刻...], [x,y,z,...])]。"""
    n = max(2, int(round(c['length'] * FPS)) + 1)
    out = []
    for bone, ch in c['tracks'].items():
        for kind in ('rot', 'pos'):
            f = ch.get(kind)
            if f is None: continue
            ts, vs = [], []
            for i in range(n):
                t = c['length'] * i / (n - 1)
                v = f(t)
                ts.append(round(t, 4)); vs += [round(float(x), 4) for x in v]
            out.append((bone, kind, ts, vs))
    return out


def to_bbmodel(c, name):
    """Blockbench のアニメーションの形（gen_enemies の write_bbmodel が読む）。"""
    bones = {}
    for bone, kind, ts, vs in sample(c):
        key = 'rotation' if kind == 'rot' else 'position'
        bones.setdefault(bone, {})[key] = [(t, tuple(v * (16 if kind == 'pos' else 1) for v in vs[i * 3:i * 3 + 3])) for i, t in enumerate(ts)]
    return {'name': name, 'length': c['length'], 'loop': 'loop' if c['loop'] else 'hold', 'bones': bones}
