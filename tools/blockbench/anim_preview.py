"""敵のアニメーションの確認用の絵（Unity と同じ回転の決まり：Euler は Z→X→Y、Ry·Rx·Rz）。

python3 tools/blockbench/anim_preview.py Assets/BlockWorld/Models/Enemies docs/preview/blockworld/enemies/anim
  <敵>.gif         … 全部のクリップを順に再生
  <敵>_attack.png  … 攻撃の溜め・一撃・戻りのコマ
"""
import json, math, os, sys
import numpy as np
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from anims import CLIPS, CLIP_NAMES


def R(e):
    x, y, z = [math.radians(a) for a in e]
    cx, sx, cy, sy, cz, sz = math.cos(x), math.sin(x), math.cos(y), math.sin(y), math.cos(z), math.sin(z)
    Rx = np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]])
    Ry = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    Rz = np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])
    return Ry @ Rx @ Rz


class Model:
    def __init__(self, em, d):
        self.em = em
        self.tex = np.asarray(Image.open(os.path.join(d, em['texture'])).convert('RGBA')).astype(float)
        self.emi = np.asarray(Image.open(os.path.join(d, em['emission'])).convert('RGB')).astype(float)
        self.quads = []   # (群, 4 点, 法線, 色)
        H, W = self.tex.shape[:2]
        for gi, g in enumerate(em['groups']):
            v = np.array(g['v']).reshape(-1, 3); n = np.array(g['n']).reshape(-1, 3); uv = np.array(g['uv']).reshape(-1, 2)
            for q in range(len(v) // 4):
                c = uv[q * 4:q * 4 + 4].mean(0)
                px = min(W - 1, max(0, int(c[0] * W))); py = min(H - 1, max(0, int((1 - c[1]) * H)))
                col = self.tex[py, px]
                if col[3] < 128: continue
                e = self.emi[py, px]
                self.quads.append((gi, v[q * 4:q * 4 + 4], n[q * 4], col[:3], e))

    def pose(self, clip, t):
        """各群の（回転, 位置）を世界（体の空間）で。"""
        tracks = clip['tracks'] if clip else {}
        out = []
        for g in self.em['groups']:
            pv = np.array(g['pivot']); ppv = np.array(self.em['groups'][g['parent']]['pivot']) if g['parent'] >= 0 else np.zeros(3)
            lp = pv - ppv; rot = (0, 0, 0)
            tr = tracks.get(g['name'])
            if tr:
                if 'pos' in tr: lp = lp + np.array(tr['pos'](t))
                if 'rot' in tr: rot = tr['rot'](t)
            Rl = R(rot)
            if g['parent'] < 0: out.append((Rl, lp))
            else:
                PR, Pt = out[g['parent']]
                out.append((PR @ Rl, PR @ lp + Pt))
        return out

    def fit(self, size, yaw, pitch):
        """立っている姿が絵の 6 割に収まる倍率と中心。"""
        P = self.pose(None, 0); V = R((pitch, yaw, 0)).T
        pts = np.array([(V @ ((P[gi][0] @ q.T).T + P[gi][1]).T).T for gi, q, n, c, e in self.quads]).reshape(-1, 3)
        lo, hi = pts.min(0), pts.max(0)
        sc = size * 0.6 / max(hi[0] - lo[0], hi[1] - lo[1])
        return sc, ((lo[0] + hi[0]) / 2, lo[1])

    def draw(self, clip, t, size=360, yaw=-35, pitch=18, fit=None):
        P = self.pose(clip, t)
        V = R((pitch, yaw, 0)).T   # 見る向き
        scale, (cx, cy) = fit
        polys = []
        for gi, q, n, col, e in self.quads:
            Rg, tg = P[gi]
            w = (Rg @ q.T).T + tg
            nw = Rg @ n
            cam = (V @ w.T).T
            nc = V @ nw
            if nc[2] > 0.05: continue      # 裏（カメラは -z を向いて +z から見る）
            light = 0.55 + 0.45 * max(0.0, float(np.dot(nw, np.array([0.3, 0.8, -0.5]) / 1.0)))
            c = np.clip(col * light + e * 0.8, 0, 255)
            polys.append((cam[:, 2].mean(), cam[:, :2], tuple(int(x) for x in c)))
        img = Image.new('RGB', (size, size), (22, 23, 30))
        d = ImageDraw.Draw(img)
        d.line([(0, size * 0.82), (size, size * 0.82)], fill=(45, 46, 58))
        polys.sort(key=lambda p: -p[0])
        for _, pts, c in polys:
            d.polygon([(size / 2 + (p[0] - cx) * scale, size * 0.82 - (p[1] - cy) * scale) for p in pts], fill=c)
        return img


def main():
    d, out = sys.argv[1], sys.argv[2]
    os.makedirs(out, exist_ok=True)
    data = json.load(open(os.path.join(d, 'enemies.json')))
    for em in data['enemies']:
        key = em['name']
        m = Model(em, d)
        clips = CLIPS[key]
        f1 = m.fit(360, -35, 18); f2 = m.fit(300, -90, 8)
        frames = []
        for cn in CLIP_NAMES:
            c = clips.get(cn)
            if c is None: continue
            reps = 2 if c['loop'] and c['length'] < 1.2 else 1
            n = int(c['length'] * 15 * reps)
            for i in range(n + 1):
                t = (i / 15.0) % c['length'] if c['loop'] else min(c['length'], i / 15.0)
                im = m.draw(c, t, fit=f1)
                ImageDraw.Draw(im).text((8, 8), '%s  %s  %.2fs' % (key, cn, t), fill=(220, 220, 230))
                frames.append(im)
            frames += [frames[-1]] * 4
        frames[0].save(os.path.join(out, key + '.gif'), save_all=True, append_images=frames[1:], duration=67, loop=0)
        a = clips['attack']
        ts = [0, a['hit'] * 0.5, a['hit'] - 0.15, a['hit'], min(a['length'], a['hit'] + 0.2), a['length']]
        labels = ['構え', '溜め', '溜め切り', '一撃', '行きすぎ', '戻り']
        sheet = Image.new('RGB', (300 * len(ts), 320), (22, 23, 30))
        for k, t in enumerate(ts):
            im = m.draw(a, t, size=300, yaw=-90, pitch=8, fit=f2)
            ImageDraw.Draw(im).text((8, 8), '%.2fs' % t, fill=(220, 220, 230))
            sheet.paste(im, (k * 300, 20))
        sheet.save(os.path.join(out, key + '_attack.png'))
        print(key, len(frames), 'frames')


if __name__ == '__main__':
    main()
