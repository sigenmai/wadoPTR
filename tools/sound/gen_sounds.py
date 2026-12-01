"""鉱山ワールドの効果音を作る（全部オリジナル。ノイズとサイン波の合成）。

python3 tools/sound/gen_sounds.py Assets/BlockWorld/Audio
44.1kHz・モノラル・16bit の WAV。ループの音（_loop）は始めと終わりがつながるように作る。
"""
import os, sys, wave
import numpy as np

SR = 44100
rng = np.random.default_rng(7)


def t(sec): return np.arange(int(SR * sec)) / SR


def env(n, a=0.005, d=0.2, curve=4.0):
    x = np.arange(n) / SR
    e = np.minimum(1.0, x / max(a, 1e-4)) * np.exp(-np.maximum(0, x - a) * curve / max(d, 1e-4))
    return e


def lowpass(x, k):
    # 1 次のローパス（k: 0..1、小さいほどこもる）
    y = np.zeros_like(x); acc = 0.0
    for i in range(len(x)):
        acc += k * (x[i] - acc); y[i] = acc
    return y


def noise(sec): return rng.uniform(-1, 1, int(SR * sec))


def tone(f, sec, kind='sin'):
    ph = 2 * np.pi * np.cumsum(np.full(int(SR * sec), f) if np.isscalar(f) else f) / SR
    if kind == 'sq': return np.sign(np.sin(ph))
    if kind == 'tri': return 2 / np.pi * np.arcsin(np.sin(ph))
    return np.sin(ph)


def save(path, x, gain=0.8):
    x = np.asarray(x, float)
    m = np.max(np.abs(x)) or 1.0
    x = x / m * gain
    with wave.open(path, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((x * 32767).astype(np.int16).tobytes())


def dig_hit():
    n = noise(0.12); x = lowpass(n, 0.35) * env(len(n), 0.001, 0.05, 5)
    x += tone(180 * np.exp(-t(0.12) * 18), 0.12) * env(len(n), 0.001, 0.06, 6) * 0.6
    return x


def block_break():
    n = noise(0.35); x = lowpass(n, 0.25) * env(len(n), 0.002, 0.18, 4)
    for k in range(5):   # かけらの落ちる粒
        i = int(SR * (0.05 + 0.05 * k + rng.uniform(0, 0.03)))
        g = noise(0.04) * env(int(SR * 0.04), 0.001, 0.02, 6) * 0.5
        x[i:i + len(g)] += lowpass(g, 0.5)[:len(x) - i]
    return x


def ore_get():
    x = np.zeros(int(SR * 0.45))
    for k, f in enumerate((880, 1320, 1760)):
        s = tone(f, 0.3) * env(int(SR * 0.3), 0.003, 0.25, 5)
        i = int(SR * 0.06 * k); x[i:i + len(s)] += s * (0.8 - 0.15 * k)
    return x


def coin():
    x = np.zeros(int(SR * 0.6))
    for k, f in enumerate((1568, 2093)):
        s = (tone(f, 0.45) + 0.3 * tone(f * 2.01, 0.45)) * env(int(SR * 0.45), 0.002, 0.35, 5)
        i = int(SR * 0.08 * k); x[i:i + len(s)] += s
    return x


def chest_open():
    c = lowpass(noise(0.5), 0.08) * env(int(SR * 0.5), 0.05, 0.3, 3) * 0.6      # きしみ
    c += tone(140 + 60 * np.sin(t(0.5) * 30), 0.5, 'tri') * env(int(SR * 0.5), 0.05, 0.3, 4) * 0.4
    x = np.concatenate([c, np.zeros(int(SR * 0.6))])
    sh = ore_get(); i = int(SR * 0.35); x[i:i + len(sh)] += sh * 0.8
    return x


def bell():
    x = np.zeros(int(SR * 2.0))
    for f, a in ((660, 1.0), (1320 * 1.01, 0.5), (1980 * 0.99, 0.3), (2640 * 1.02, 0.15)):
        x += tone(f, 2.0) * a
    return x * env(len(x), 0.002, 1.2, 3)


def rumble_loop():
    sec = 4.0; n = noise(sec)
    x = lowpass(lowpass(n, 0.02), 0.05)
    x += 0.3 * tone(48, sec) + 0.2 * tone(96 + 2 * np.sin(t(sec) * 2 * np.pi * 0.5), sec)
    # がたがた（レールの継ぎ目、4 秒で 8 回）
    for k in range(8):
        i = int(SR * k * 0.5); g = lowpass(noise(0.06), 0.3) * env(int(SR * 0.06), 0.001, 0.03, 5)
        x[i:i + len(g)] += g * 1.5
    fade = int(SR * 0.05); x[:fade] *= np.linspace(0, 1, fade); x[-fade:] *= np.linspace(1, 0, fade)
    return x


def nushi_roar():
    sec = 1.8; tt = t(sec)
    f = 70 + 40 * np.exp(-tt * 2) + 8 * np.sin(tt * 2 * np.pi * 7)
    x = tone(f, sec, 'sq') * 0.5 + tone(f * 1.5, sec, 'tri') * 0.4
    x += lowpass(noise(sec), 0.08) * 1.2
    x = lowpass(x, 0.12) * env(len(x), 0.08, 1.2, 2.5)
    return x


def nushi_hum_loop():
    sec = 4.0; tt = t(sec)
    x = tone(42, sec) + 0.6 * tone(63, sec) + 0.3 * tone(84 + np.sin(tt * 2 * np.pi * 0.25) * 2, sec)
    x *= 0.75 + 0.25 * np.sin(tt * 2 * np.pi * 0.5)        # ゆっくりうなる（4 秒で 2 回）
    x += lowpass(noise(sec), 0.01) * 0.6
    return x


def click():
    x = tone(2400, 0.03) * env(int(SR * 0.03), 0.0005, 0.01, 6)
    x2 = lowpass(noise(0.05), 0.6) * env(int(SR * 0.05), 0.0005, 0.02, 6)
    y = np.zeros(int(SR * 0.15)); y[:len(x)] += x; y[int(SR * 0.04):int(SR * 0.04) + len(x2)] += x2 * 0.8
    return y


def blast():
    n = noise(1.6)
    x = lowpass(n, 0.06) * env(len(n), 0.002, 0.9, 3) * 2 + lowpass(n, 0.4) * env(len(n), 0.001, 0.08, 6)
    x += tone(55 * np.exp(-t(1.6) * 1.5) + 20, 1.6) * env(len(n), 0.002, 0.6, 3)
    return x


def hurt():
    x = tone(320 * np.exp(-t(0.25) * 3), 0.25, 'sq') * env(int(SR * 0.25), 0.002, 0.15, 5) * 0.5
    x += lowpass(noise(0.25), 0.3) * env(int(SR * 0.25), 0.001, 0.05, 6)
    return x


def pad_boing():
    tt = t(0.5); f = 180 + 500 * (1 - np.exp(-tt * 10))
    return tone(f, 0.5, 'tri') * env(len(tt), 0.002, 0.35, 4) * (1 + 0.3 * np.sin(tt * 2 * np.pi * 18))


def hit_enemy():
    n = noise(0.15)
    return lowpass(n, 0.5) * env(len(n), 0.001, 0.06, 6) + tone(240 * np.exp(-t(0.15) * 10), 0.15, 'sq') * env(len(n), 0.001, 0.05, 6) * 0.4


def enemy_die():
    x = block_break() * 0.8
    sp = tone(900 + 300 * np.sin(t(0.6) * 40), 0.6) * env(int(SR * 0.6), 0.01, 0.4, 4) * 0.4   # 結晶の砕ける光
    y = np.zeros(max(len(x), len(sp) + int(SR * 0.1))); y[:len(x)] += x; y[int(SR * 0.1):int(SR * 0.1) + len(sp)] += sp
    return y


def cave_loop():
    sec = 8.0; tt = t(sec)
    x = lowpass(lowpass(noise(sec), 0.01), 0.02) * 2          # 遠い風
    for k in range(5):                                        # しずく
        i = int(SR * rng.uniform(0.3, sec - 0.5)); f = rng.uniform(1200, 2200)
        d = tone(f * np.exp(-t(0.12) * 6), 0.12) * env(int(SR * 0.12), 0.001, 0.08, 5) * 0.25
        x[i:i + len(d)] += d
    fade = int(SR * 0.3); x[:fade] *= np.linspace(0, 1, fade); x[-fade:] *= np.linspace(1, 0, fade)
    return x


def level_up():
    x = np.zeros(int(SR * 1.2))
    for k, f in enumerate((523, 659, 784, 1047)):
        s = (tone(f, 0.6) + 0.25 * tone(f * 2, 0.6)) * env(int(SR * 0.6), 0.004, 0.4, 4)
        i = int(SR * 0.1 * k); x[i:i + len(s)] += s
    return x


def whoosh():
    n = noise(0.6); tt = t(0.6)
    k = 0.05 + 0.4 * np.sin(np.pi * tt / 0.6) ** 2
    y = np.zeros_like(n); acc = 0.0
    for i in range(len(n)): acc += k[i] * (n[i] - acc); y[i] = acc
    return y * np.sin(np.pi * tt / 0.6)


SOUNDS = {
    'dig_hit': dig_hit, 'block_break': block_break, 'ore_get': ore_get, 'coin': coin, 'chest_open': chest_open, 'bell': bell,
    'rumble_loop': rumble_loop, 'nushi_roar': nushi_roar, 'nushi_hum_loop': nushi_hum_loop, 'click': click, 'blast': blast,
    'hurt': hurt, 'pad_boing': pad_boing, 'hit_enemy': hit_enemy, 'enemy_die': enemy_die, 'cave_loop': cave_loop,
    'level_up': level_up, 'whoosh': whoosh,
}


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    for name, fn in SOUNDS.items():
        save(os.path.join(out, name + '.wav'), fn(), 0.85 if 'loop' not in name else 0.6)
        print(name)


if __name__ == '__main__':
    main()
