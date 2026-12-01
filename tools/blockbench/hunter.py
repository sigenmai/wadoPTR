"""坑道のハンター（倒せない。巨大な前かがみの狩人、約 3.5m）。

作り方（参考画像の分析から）：
  1. 比率を大げさに：頭は小さく低く前、肩と腕と拳は巨大（拳は頭より大きく、腕は地面近くまで）、脚は短く太い
  2. ポーズをつけて作る：胴を前へ 30° 倒し、膝を曲げ、右手で鉤の銛を肩に担ぎ、左手は地面近くでランタンを提げる（左右非対称）
  3. 部品は斜めに：毛皮の房・腰布・鎖・爪・牙・角はそれぞれ別の角度
  4. 見せ場を絞る：顔（骨の面・紫に光る目・牙）、拳、銛。ほかは大きく素直に
  5. 大・中・小：大きな塊（胴・腕）＋重ね物（毛皮・肩当て・帯）＋小さな飾り（爪・牙・骨・鋲）。重ね物は少しはみ出させる

部品は Pose（親の姿勢）の中に置く。部品ごとの傾きと親の姿勢をまとめて 1 つの回転（X→Y→Z、Blockbench と同じ）にする。
"""
import math
import numpy as np
from enemy_lib import Cube as C, Group as G, rot_matrix


def euler_zyx(R):
    """R = Rz·Ry·Rx の角度（度）。"""
    b = math.asin(max(-1.0, min(1.0, -R[2, 0])))
    a = math.atan2(R[2, 1], R[2, 2])
    c = math.atan2(R[1, 0], R[0, 0])
    return (math.degrees(a), math.degrees(b), math.degrees(c))


def rxyz(r):
    return rot_matrix('z', r[2]) @ rot_matrix('y', r[1]) @ rot_matrix('x', r[0])


class Pose:
    """部品を置く空間（親の回転 R・原点 o・移動 t）。child で入れ子にする。"""
    def __init__(self, R=None, t=None):
        self.R = np.eye(3) if R is None else R
        self.t = np.zeros(3) if t is None else np.array(t, float)

    def child(self, pivot, rot=(0, 0, 0)):
        """pivot（この空間の点）を中心に rot だけ回した空間。"""
        p = np.array(pivot, float)
        Rl = rxyz(rot)
        R = self.R @ Rl
        t = self.R @ (p - Rl @ p) + self.t
        return Pose(R, t)

    def point(self, p):
        return self.R @ np.array(p, float) + self.t

    def cube(self, name, frm, to, mat, rot=(0, 0, 0), pivot=None):
        """この空間の箱（frm〜to）を、pivot（既定は箱の中心）まわりに rot 回して置く。"""
        frm = np.array(frm, float); to = np.array(to, float)
        c = (frm + to) / 2
        pv = c if pivot is None else np.array(pivot, float)
        Rl = rxyz(rot)
        R = self.R @ Rl
        # 置いたあとの中心（この空間で pivot まわりに回した中心を、親の空間へ）
        c_local = Rl @ (c - pv) + pv
        cw = self.R @ c_local + self.t
        half = (to - frm) / 2
        f2, t2 = cw - half, cw + half
        ang = euler_zyx(R)
        if max(abs(v) for v in ang) < 1e-6:
            return C(name, tuple(f2), tuple(t2), mat)
        return C(name, tuple(f2), tuple(t2), mat, ('xyz', ang, tuple(cw)))


def chain_line(pose, prefix, a, b, n):
    """a から b へ鎖（輪を交互に向ける）。"""
    a = np.array(a, float); b = np.array(b, float)
    d = b - a; L = np.linalg.norm(d)
    yaw = math.degrees(math.atan2(d[0], d[2])); pitch = -math.degrees(math.asin(d[1] / L))
    out = []
    for i in range(n):
        p = a + d * (i + 0.5) / n
        seg = L / n * 1.15
        out.append(pose.cube('%s%d' % (prefix, i), (p[0] - 1, p[1] - 1, p[2] - seg / 2), (p[0] + 1, p[1] + 1, p[2] + seg / 2), 'chain',
                             rot=(pitch, yaw, 90 if i % 2 else 0)))
    return out


def scale_all(node, k):
    """部品も節の原点もまとめて k 倍（テクスチャは 1 単位 1 ピクセルのまま＝細かさが増える）。"""
    from enemy_lib import Cube as _C
    if isinstance(node, _C):
        node.frm = [v * k for v in node.frm]; node.to = [v * k for v in node.to]
        node.size = [max(1, int(round(node.to[i] - node.frm[i]))) for i in range(3)]
        if node.rot: node.rot = (node.rot[0], node.rot[1], tuple(v * k for v in node.rot[2]))
        return
    node.origin = [v * k for v in node.origin]
    for c in node.children: scale_all(c, k)


def hunter():
    W = Pose()
    # ---- 脚（短く太い。膝を曲げ、少し外へ開く）----
    legs = []
    for side, sx in (('l', -1), ('r', 1)):
        hip = (sx * 7, 22, 3)
        P = W.child(hip, (0, 0, sx * 6))
        knee = (sx * 7, 13, -2)
        K = P.child(knee, (-10, 0, 0))
        parts = [P.cube('thigh_' + side, (sx * 7 - 5, 12, -3), (sx * 7 + 5, 24, 8), 'skin', rot=(25, 0, 0), pivot=hip),
                 P.cube('thighfur_' + side, (sx * 7 - 5.5, 18, -4), (sx * 7 + 5.5, 24, 8.5), 'fur', rot=(25, 0, 0), pivot=hip),
                 K.cube('shin_' + side, (sx * 7 - 4, 3, -5), (sx * 7 + 4, 14, 2), 'skin'),
                 K.cube('shinwrap_' + side, (sx * 7 - 4.5, 6, -5.5), (sx * 7 + 4.5, 10, 2.5), 'leather'),
                 K.cube('kneeplate_' + side, (sx * 7 - 3.5, 11, -6.5), (sx * 7 + 3.5, 16, -4.5), 'armor', rot=(-15, 0, 0)),
                 K.cube('foot_' + side, (sx * 7 - 5, 0, -9), (sx * 7 + 5, 4, 3), 'skin')]
        for k, dx in enumerate((-3, 0, 3)):
            parts.append(K.cube('claw%d_%s' % (k, side), (sx * 7 + dx - 1, 0, -12), (sx * 7 + dx + 1, 3, -9), 'bone', rot=(25, sx * dx * 3, 0)))
        legs.append(G('leg_' + side, hip, parts))

    # ---- 胴（前へ 30° 倒す）----
    B = W.child((0, 22, 3), (-30, 0, 0))   # 前（-Z）へ 30° 倒す
    body = [B.cube('pelvis', (-9, 20, -5), (9, 28, 8), 'skin'),
            B.cube('belt', (-10, 26, -6), (10, 29, 9), 'leather_dark'),
            B.cube('beltskull', (-2.5, 25, -8), (2.5, 30, -6), 'bone'),
            B.cube('beltskulleyes', (-1.5, 27, -8.5), (1.5, 28, -7.5), 'iron'),
            B.cube('belly', (-10, 28, -6), (10, 36, 8), 'skin'),
            B.cube('chest', (-14, 35, -8), (14, 48, 10), 'skin'),
            B.cube('pec', (-12, 40, -9), (12, 47, -7), 'skin_light'),
            B.cube('hump', (-11, 46, -2), (11, 52, 11), 'skin_dark'),
            B.cube('core', (-1.5, 41, -10), (1.5, 44, -8.5), 'crystal'),
            B.cube('coreSocket', (-2.5, 40, -9.5), (2.5, 45, -8.5), 'socket')]
    # 腰布（前後に裂けた帯、それぞれ違う角度）
    for k, (x, ang, ln) in enumerate(((-6, 6, 11), (-2, -4, 13), (2, 5, 12), (6, -7, 10))):
        body.append(B.cube('loin%d' % k, (x - 2, 20 - ln, -7), (x + 2, 26, -6), 'cloth', rot=(28 + k * 3, 0, ang), pivot=(x, 26, -6.5)))
    for k, (x, ang, ln) in enumerate(((-7, -5, 12), (0, 3, 14), (7, 6, 11))):
        body.append(B.cube('loinB%d' % k, (x - 3, 20 - ln, 8), (x + 3, 26, 9), 'cloth', rot=(18, 0, ang), pivot=(x, 26, 8.5)))
    # 毛皮の外套（肩から背中へ、房を斜めに重ねる）
    tufts = [(-13, 47, 0, -25, 10, 12), (-8, 50, 4, -10, 12, 10), (0, 51, 5, 0, 14, 10), (8, 50, 4, 10, 12, 10), (13, 47, 0, 25, 10, 12),
             (-11, 44, 9, -15, 10, 14), (0, 46, 11, 0, 12, 16), (11, 44, 9, 15, 10, 14)]
    for k, (x, y, z, ang, w, h) in enumerate(tufts):
        body.append(B.cube('tuft%d' % k, (x - w / 2, y - h, z - 3), (x + w / 2, y, z + 3), 'fur', rot=(-20 if z > 6 else -5, 0, ang), pivot=(x, y, z)))
    # 胸の鎖（左肩から右の腰へ斜め）
    body += chain_line(B, 'chestchain', (-12, 47, -9), (10, 29, -7.5), 9)
    # 背中の小さな檻（獲物入れ、少し傾く）
    K = B.child((0, 46, 11), (-15, 0, 0))
    for i, (x, z) in enumerate(((-5, 11), (5, 11), (-5, 19), (5, 19))):
        body.append(K.cube('cagepost%d' % i, (x - 0.5, 36, z - 0.5), (x + 0.5, 50, z + 0.5), 'iron'))
    for j, y in enumerate((36, 43, 49)):
        body += [K.cube('cageF%d' % j, (-5, y, 10.5), (5, y + 1, 11.5), 'iron'), K.cube('cageB%d' % j, (-5, y, 18.5), (5, y + 1, 19.5), 'iron'),
                 K.cube('cageL%d' % j, (-5.5, y, 11), (-4.5, y + 1, 19), 'iron'), K.cube('cageR%d' % j, (4.5, y, 11), (5.5, y + 1, 19), 'iron')]
    body += [K.cube('cagetop', (-6, 50, 10), (6, 51, 20), 'wood'), K.cube('loot1', (-3, 37, 13), (0, 41, 16), 'crystal'), K.cube('loot2', (1, 37, 14), (4, 40, 17), 'ember')]

    # ---- 頭（小さく、低く、前へ。骨の面・紫の目・牙・角）----
    neck = B.point((0, 46, -6))
    H = B.child((0, 46, -6), (22, 0, 0))   # 胴の傾きをほぼ戻して、少し下を睨む
    head = [H.cube('skull', (-5, 44, -15), (5, 53, -5), 'skin_dark'),
            H.cube('mask', (-5.5, 44, -16.5), (5.5, 53, -15), 'bone'),
            H.cube('maskbrow', (-6, 50, -17), (6, 52, -15.5), 'bone_light'),
            H.cube('eyeL', (-4, 48, -17), (-1.5, 49.5, -16), 'eye'), H.cube('eyeR', (1.5, 48, -17), (4, 49.5, -16), 'eye'),
            H.cube('maskcrack', (0, 45, -16.8), (0.6, 50, -16.4), 'iron'),
            H.cube('jaw', (-4.5, 41, -15), (4.5, 44, -6), 'skin'),
            H.cube('teeth', (-3.5, 43, -15.6), (3.5, 44, -14.8), 'bone_light'),
            H.cube('tuskL', (-4.5, 42, -16), (-3, 46, -14.5), 'bone', rot=(0, 0, -25), pivot=(-3.7, 42, -15)),
            H.cube('tuskR', (3, 42, -16), (4.5, 46, -14.5), 'bone', rot=(0, 0, 25), pivot=(3.7, 42, -15)),
            H.cube('mane', (-6.5, 46, -8), (6.5, 55, -2), 'fur', rot=(-15, 0, 0))]
    for sx in (-1, 1):
        sfx = 'l' if sx < 0 else 'r'
        # 角：根元から外・上・前へ曲がる 4 節
        base = (sx * 5, 52, -10)
        Hn = H.child(base, (0, 0, sx * -30))
        cur = np.array(base, float)
        ang = 0
        for k, (ln, wd, bend) in enumerate(((4, 3, 0), (4, 2.6, 20), (4, 2.2, 25), (3.5, 1.6, 30))):
            head.append(Hn.cube('horn%d%s' % (k, sfx), (cur[0] - wd / 2, cur[1], cur[2] - wd / 2), (cur[0] + wd / 2, cur[1] + ln, cur[2] + wd / 2), 'bone',
                                rot=(-ang, 0, 0), pivot=tuple(cur)))
            ang += bend
            cur = cur + np.array([0, ln * math.cos(math.radians(ang - bend)), -ln * math.sin(math.radians(ang - bend))])
    hp = H.point((0, 46, -6))

    # ---- 腕（巨大。右は銛を担ぎ、左は地面近くまで垂らしてランタン）----
    def arm(side, sx, shoulder_rot, elbow_rot, extra_fn):
        sh = B.point((sx * 16, 45, -2))
        A = W.child(tuple(sh), shoulder_rot)
        parts = [A.cube('pauldron_' + side, (sh[0] - 7, sh[1] - 3, sh[2] - 7), (sh[0] + 7, sh[1] + 5, sh[2] + 7), 'armor', rot=(0, 0, sx * -18)),
                 A.cube('pauldronrim_' + side, (sh[0] - 7.5, sh[1] - 4, sh[2] - 7.5), (sh[0] + 7.5, sh[1] - 2, sh[2] + 7.5), 'armor_light', rot=(0, 0, sx * -18)),
                 A.cube('pspike1_' + side, (sh[0] + sx * 3 - 1, sh[1] + 4, sh[2] - 4), (sh[0] + sx * 3 + 1, sh[1] + 9, sh[2] - 2), 'iron', rot=(-15, 0, sx * -30)),
                 A.cube('pspike2_' + side, (sh[0] + sx * 3 - 1, sh[1] + 4, sh[2] + 2), (sh[0] + sx * 3 + 1, sh[1] + 8, sh[2] + 4), 'iron', rot=(15, 0, sx * -30)),
                 A.cube('upper_' + side, (sh[0] - 5, sh[1] - 16, sh[2] - 5), (sh[0] + 5, sh[1], sh[2] + 5), 'skin')]
        el = (sh[0], sh[1] - 15, sh[2])
        E = A.child(el, elbow_rot)
        parts += [E.cube('fore_' + side, (el[0] - 6, el[1] - 16, el[2] - 6), (el[0] + 6, el[1] + 1, el[2] + 6), 'skin'),
                  E.cube('bracer_' + side, (el[0] - 6.5, el[1] - 12, el[2] - 6.5), (el[0] + 6.5, el[1] - 4, el[2] + 6.5), 'leather'),
                  E.cube('bracerband_' + side, (el[0] - 7, el[1] - 9, el[2] - 7), (el[0] + 7, el[1] - 7, el[2] + 7), 'iron'),
                  E.cube('fist_' + side, (el[0] - 7, el[1] - 27, el[2] - 7), (el[0] + 7, el[1] - 15, el[2] + 7), 'skin_light'),
                  E.cube('knuckle_' + side, (el[0] - 7.5, el[1] - 23, el[2] - 8), (el[0] + 7.5, el[1] - 19, el[2] - 6.5), 'skin_dark')]
        for k, dx in enumerate((-5, -1.5, 2, 5.5)):
            parts.append(E.cube('nail%d_%s' % (k, side), (el[0] + dx - 1, el[1] - 28, el[2] - 8), (el[0] + dx + 1, el[1] - 25, el[2] - 6), 'bone'))
        gname, gpiv, gparts = extra_fn(E, el)
        parts.append(G(gname, tuple(E.point(gpiv)), gparts))   # 持ち物は別の節（手首で振る・振り子で揺れる）
        return G('arm_' + side, tuple(sh), parts)

    def harpoon(E, el):
        # 拳を通り、肩の後ろへ斜めに抜ける長い柄。先に J の鉤と返し。柄に鎖を巻く
        g = (el[0], el[1] - 21, el[2])
        S = E.child(g, (-84, 0, 0))   # 肩・肘の 70° を戻して、先を少し前へ
        out = [S.cube('shaft', (g[0] - 1.5, g[1] - 20, g[2] - 1.5), (g[0] + 1.5, g[1] + 62, g[2] + 1.5), 'wood'),
               S.cube('shaftbutt', (g[0] - 2, g[1] - 23, g[2] - 2), (g[0] + 2, g[1] - 19, g[2] + 2), 'iron'),
               S.cube('collar', (g[0] - 2.5, g[1] + 60, g[2] - 2.5), (g[0] + 2.5, g[1] + 64, g[2] + 2.5), 'iron'),
               S.cube('hookstem', (g[0] - 1, g[1] + 64, g[2] - 1.5), (g[0] + 1, g[1] + 75, g[2] + 1.5), 'armor_light'),
               S.cube('hookarc', (g[0] - 1, g[1] + 73, g[2] - 10), (g[0] + 1, g[1] + 76, g[2] + 1), 'armor_light', rot=(-10, 0, 0)),
               S.cube('hookdrop', (g[0] - 1, g[1] + 64, g[2] - 12), (g[0] + 1, g[1] + 74, g[2] - 9), 'armor_light', rot=(15, 0, 0)),
               S.cube('hooktip', (g[0] - 0.5, g[1] + 62, g[2] - 11), (g[0] + 0.5, g[1] + 66, g[2] - 9), 'armor'),
               S.cube('hookbarb', (g[0] - 0.5, g[1] + 66, g[2] - 9), (g[0] + 0.5, g[1] + 68, g[2] - 5), 'armor', rot=(30, 0, 0)),
               S.cube('grip1', (g[0] - 2, g[1] + 28, g[2] - 2), (g[0] + 2, g[1] + 31, g[2] + 2), 'leather'),
               S.cube('grip2', (g[0] - 2, g[1] + 46, g[2] - 2), (g[0] + 2, g[1] + 49, g[2] + 2), 'leather')]
        out += chain_line(S, 'wrap', (g[0] + 2, g[1] + 34, g[2]), (g[0] + 2, g[1] + 44, g[2]), 4)
        return 'harpoon', g, out

    def lantern(E, el):
        g = (el[0], el[1] - 28, el[2] - 2)
        out = chain_line(E, 'lanchain', g, (g[0], g[1] - 8, g[2] - 1), 4)
        L = (g[0], g[1] - 8, g[2] - 1)
        out += [E.cube('lancap', (L[0] - 3, L[1] - 2, L[2] - 3), (L[0] + 3, L[1], L[2] + 3), 'iron'),
                E.cube('langlass', (L[0] - 2.5, L[1] - 7, L[2] - 2.5), (L[0] + 2.5, L[1] - 2, L[2] + 2.5), 'ember'),
                E.cube('lanframe1', (L[0] - 3, L[1] - 7, L[2] - 3), (L[0] - 2, L[1] - 2, L[2] - 2), 'iron'),
                E.cube('lanframe2', (L[0] + 2, L[1] - 7, L[2] + 2), (L[0] + 3, L[1] - 2, L[2] + 3), 'iron'),
                E.cube('lanbase', (L[0] - 3, L[1] - 8, L[2] - 3), (L[0] + 3, L[1] - 7, L[2] + 3), 'iron')]
        return 'lantern', g, out

    arm_r = arm('r', 1, (32, 0, 16), (38, 0, 0), harpoon)
    arm_l = arm('l', -1, (14, 0, -20), (6, 0, 0), lantern)
    head_g = G('head', tuple(hp), head)
    body_g = G('body', (0, 22, 3), body + [head_g, arm_r, arm_l])
    root = G('nushi', (0, 0, 0), [body_g] + legs)
    scale_all(root, 1.3)   # 巨人らしく（約 3.6m。人の 2 倍）
    walk = {'name': 'walk', 'length': 1.8, 'bones': {
        'leg_l': {'rotation': [(0, (18, 0, 0)), (0.9, (-18, 0, 0)), (1.8, (18, 0, 0))]},
        'leg_r': {'rotation': [(0, (-18, 0, 0)), (0.9, (18, 0, 0)), (1.8, (-18, 0, 0))]},
        'arm_l': {'rotation': [(0, (-8, 0, 0)), (0.9, (8, 0, 0)), (1.8, (-8, 0, 0))]},
        'head': {'rotation': [(0, (0, 10, 0)), (0.9, (0, -10, 0)), (1.8, (0, 10, 0))]},
    }}
    chase = {'name': 'chase', 'length': 0.8, 'bones': {
        'leg_l': {'rotation': [(0, (32, 0, 0)), (0.4, (-32, 0, 0)), (0.8, (32, 0, 0))]},
        'leg_r': {'rotation': [(0, (-32, 0, 0)), (0.4, (32, 0, 0)), (0.8, (-32, 0, 0))]},
        'arm_l': {'rotation': [(0, (-35, 0, 0)), (0.4, (10, 0, 0)), (0.8, (-35, 0, 0))]},
    }}
    idle = {'name': 'idle', 'length': 4.0, 'interp': 'catmullrom', 'bones': {
        'head': {'rotation': [(0, (0, 0, 0)), (1.5, (0, 30, 4)), (2.5, (0, -25, -4)), (4.0, (0, 0, 0))]},
    }}
    return root, [idle, walk, chase]
