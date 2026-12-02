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


# ---- 酒場 ----
def gulp():
    """ごくごく：低い泡の音が 3 回。"""
    out = np.zeros(int(SR * 0.75))
    for k in range(3):
        st = int(SR * (0.05 + k * 0.22)); n = int(SR * 0.14)
        f = np.linspace(260, 150, n)
        x = tone(f, n / SR) * env(n, 0.01, 0.09, 5) + lowpass(noise(n / SR), 0.08) * 0.4 * env(n, 0.005, 0.06, 6)
        out[st:st + n] += x[:len(out) - st]
    return out


def clink():
    """乾杯：ジョッキがぶつかる明るい音（高い倍音が少しずれて鳴る）。"""
    n = int(SR * 0.6); x = np.zeros(n)
    for f, a in ((1840, 1.0), (2630, 0.6), (3920, 0.35), (5210, 0.2)):
        x += a * tone(f, n / SR) * env(n, 0.001, 0.35, 4)
    return x + noise(n / SR) * env(n, 0.001, 0.01, 8) * 0.3


def dart_thunk():
    """ダーツが板に刺さる：短い木の音。"""
    n = int(SR * 0.25)
    return lowpass(noise(n / SR), 0.25) * env(n, 0.001, 0.04, 6) + tone(180, n / SR) * env(n, 0.001, 0.06, 5) * 0.6


def kick_barrel():
    """樽を蹴る：鈍い木の胴鳴り。"""
    n = int(SR * 0.5)
    return tone(np.linspace(140, 90, n), n / SR) * env(n, 0.002, 0.25, 4) + lowpass(noise(n / SR), 0.12) * env(n, 0.001, 0.05, 6) * 0.6


def _pluck(f, dur, damp=0.996):
    """弦をはじく（カープラス・ストロング）。"""
    n = int(SR * dur); p = max(2, int(SR / f))
    buf = rng.uniform(-1, 1, p); out = np.zeros(n)
    for i in range(n):
        out[i] = buf[i % p]
        buf[i % p] = damp * 0.5 * (buf[i % p] + buf[(i + 1) % p])
    return out


def _squeeze(f, dur):
    """ふいご（アコーディオンのような柔らかい矩形波、少しゆれる）。"""
    n = int(SR * dur); x = np.arange(n) / SR
    ph = 2 * np.pi * np.cumsum(f * (1 + 0.004 * np.sin(2 * np.pi * 5.5 * x))) / SR
    return (0.6 * np.sign(np.sin(ph)) + 0.4 * np.sin(2 * ph)) * env(n, 0.03, dur, 1.2) * 0.35


def _drum(dur):
    n = int(SR * dur)
    return tone(np.linspace(110, 55, n), dur) * env(n, 0.002, 0.18, 5) + lowpass(noise(dur), 0.05) * env(n, 0.001, 0.05, 6) * 0.4


NOTE = {'C': -9, 'D': -7, 'E': -5, 'F': -4, 'G': -2, 'A': 0, 'B': 2}


def _hz(nm):
    """'D4' 'F#5' のような音名 → 周波数。"""
    k = NOTE[nm[0]] + (1 if '#' in nm else 0) + 12 * (int(nm[-1]) - 4)
    return 440.0 * 2 ** (k / 12)


def _song(melody, bass, beat, lead='pluck', drum_every=2):
    """melody・bass：[(音名 or None, 拍)]。beat：1 拍の秒。ループの曲（始めと終わりがつながる）。"""
    total = sum(d for _, d in melody) * beat
    out = np.zeros(int(SR * total) + SR)
    tpos = 0.0
    for nm, d in melody:
        if nm:
            x = _pluck(_hz(nm), d * beat + 0.3) * 0.5 if lead == 'pluck' else _squeeze(_hz(nm), d * beat)
            st = int(SR * tpos); out[st:st + len(x)] += x[:len(out) - st]
        tpos += d * beat
    tpos = 0.0
    for nm, d in bass:
        if nm:
            x = _pluck(_hz(nm), d * beat + 0.2, 0.993) * 0.45
            st = int(SR * tpos); out[st:st + len(x)] += x[:len(out) - st]
        tpos += d * beat
    nb = int(total / beat)
    for b in range(nb):
        if b % drum_every == 0:
            x = _drum(0.3) * (0.6 if b % (drum_every * 2) == 0 else 0.35)
            st = int(SR * b * beat); out[st:st + len(x)] += x[:len(out) - st]
    n = int(SR * total)
    tail = out[n:]; out = out[:n]; out[:len(tail)] += tail           # はみ出しを頭へ
    f = int(SR * 0.03)                                                # つなぎ目で音が飛ばないよう、端を 30ms で 0 へ
    out[:f] *= np.linspace(0, 1, f); out[-f:] *= np.linspace(1, 0, f)
    return out


def music_jig():
    """はずむ 6/8 の踊りの曲（D の長調）。"""
    m = [('D5', 1), ('F#5', .5), ('A5', .5), ('F#5', 1), ('E5', .5), ('D5', .5), ('E5', 1), ('A4', 1),
         ('B4', .5), ('C#5', .5), ('D5', 1), ('F#5', 1), ('E5', .5), ('D5', .5), ('C#5', 1), ('A4', 1),
         ('D5', 1), ('F#5', .5), ('A5', .5), ('B5', 1), ('A5', .5), ('F#5', .5), ('G5', 1), ('E5', 1),
         ('F#5', .5), ('E5', .5), ('D5', 1), ('C#5', 1), ('E5', .5), ('C#5', .5), ('D5', 2)] * 2
    b = [('D3', 2), ('A2', 2), ('G2', 2), ('A2', 2), ('D3', 2), ('B2', 2), ('G2', 2), ('A2', 2),
         ('D3', 2), ('A2', 2), ('G2', 2), ('E3', 2), ('D3', 2), ('A2', 2), ('D3', 2), ('D3', 2)]
    return _song(m, b, 0.24, 'pluck', 2)


def music_ballad():
    """ゆっくりの酒場の歌（A の短調、ふいごの音）。"""
    m = [('A4', 2), ('C5', 1), ('E5', 1), ('D5', 2), ('C5', 1), ('B4', 1), ('C5', 2), ('A4', 2), ('G4', 2), ('B4', 2),
         ('A4', 2), ('C5', 1), ('E5', 1), ('G5', 2), ('F5', 1), ('E5', 1), ('D5', 2), ('B4', 2), ('A4', 4)]
    b = [('A2', 4), ('F2', 4), ('C3', 4), ('G2', 4), ('A2', 4), ('C3', 4), ('G2', 4), ('A2', 4)]
    return _song(m, b, 0.42, 'squeeze', 4)


def music_drink():
    """みんなで歌う酒の歌（G の長調、2 拍子）。"""
    m = [('G4', 1), ('G4', .5), ('B4', .5), ('D5', 1), ('B4', 1), ('C5', 1), ('A4', 1), ('B4', 1), ('G4', 1),
         ('G4', 1), ('B4', .5), ('D5', .5), ('G5', 1), ('E5', 1), ('D5', 1), ('C5', 1), ('B4', 2),
         ('C5', 1), ('E5', .5), ('C5', .5), ('B4', 1), ('D5', 1), ('A4', 1), ('B4', .5), ('A4', .5), ('G4', 2)] * 2
    b = [('G2', 2), ('D3', 2), ('C3', 2), ('G2', 2), ('G2', 2), ('E3', 2), ('D3', 2), ('G2', 2), ('C3', 2), ('G2', 2), ('D3', 2), ('G2', 2)]
    return _song(m, b, 0.3, 'pluck', 1)


# ---- 足音（地面ごと）と、鉱石が割れる「キン」 ----
def step_stone():
    n = noise(0.09); x = lowpass(n, 0.5) * env(len(n), 0.001, 0.03, 6)
    return x + tone(120, 0.09) * env(len(n), 0.001, 0.02, 8) * 0.4

def step_gravel():
    n = noise(0.16); x = np.zeros_like(n)
    for k in range(6):
        i = int(rng.integers(0, len(n) - 400)); x[i:i + 400] += lowpass(noise(400 / SR), 0.7) * env(400, 0.0005, 0.006, 5) * rng.uniform(0.4, 1)
    return x + lowpass(n, 0.2) * env(len(n), 0.002, 0.06, 4) * 0.3

def step_wood():
    n = noise(0.12); x = lowpass(n, 0.25) * env(len(n), 0.001, 0.04, 5) * 0.6
    return x + tone(210 * np.exp(-t(0.12) * 6), 0.12) * env(len(n), 0.001, 0.05, 5)

def step_water():
    n = noise(0.22); x = lowpass(n, 0.3) * env(len(n), 0.01, 0.12, 3)
    return x + tone(600 + 900 * t(0.22), 0.22) * env(len(n), 0.005, 0.05, 6) * 0.25

def ore_crack():
    x = tone(1900, 0.35) * env(int(SR * 0.35), 0.001, 0.12, 4) + tone(2850, 0.35) * env(int(SR * 0.35), 0.001, 0.08, 5) * 0.5
    n = noise(0.35); x += lowpass(n, 0.6) * env(len(n), 0.001, 0.03, 6) * 0.6
    return x


def knock():
    """仲間への合図：岩を 2 回叩く「コン、コン」（遠くまで届く高めの音）。"""
    x = np.zeros(int(SR * 0.5))
    for k, at in enumerate((0.0, 0.18)):
        n = noise(0.09); g = lowpass(n, 0.3) * env(len(n), 0.001, 0.04, 6)
        g += tone(620 - 40 * k, 0.09) * env(len(n), 0.001, 0.05, 5) * 0.9
        i = int(SR * at); x[i:i + len(g)] += g
    return x


def together():
    """仲間と同じ所を叩いた：明るい和音のきらめき。"""
    x = sum(tone(f, 0.4) * env(int(SR * 0.4), 0.002, 0.2, 4) for f in (880, 1320, 1760)) / 3
    return x


def collapse():
    """天井が崩れる：低いうなりと、たくさんの岩の落ちる音。"""
    n = noise(2.2); x = lowpass(n, 0.04) * env(len(n), 0.05, 1.6, 2) * 1.4
    for k in range(26):
        i = int(SR * rng.uniform(0.1, 1.8))
        g = noise(0.08) * env(int(SR * 0.08), 0.001, 0.05, 5) * rng.uniform(0.3, 0.8)
        x[i:i + len(g)] += lowpass(g, 0.3)[:len(x) - i]
    return x


SOUNDS = {
    'dig_hit': dig_hit, 'block_break': block_break, 'ore_get': ore_get, 'coin': coin, 'chest_open': chest_open, 'bell': bell,
    'rumble_loop': rumble_loop, 'nushi_roar': nushi_roar, 'nushi_hum_loop': nushi_hum_loop, 'click': click, 'blast': blast,
    'hurt': hurt, 'pad_boing': pad_boing, 'hit_enemy': hit_enemy, 'enemy_die': enemy_die, 'cave_loop': cave_loop,
    'level_up': level_up, 'whoosh': whoosh,
    # 酒場（あとに足す：前の音の乱数の並びを変えないように）
    'gulp': gulp, 'clink': clink, 'dart_thunk': dart_thunk, 'kick_barrel': kick_barrel,
    'music_jig_loop': music_jig, 'music_ballad_loop': music_ballad, 'music_drink_loop': music_drink,
    # 足音と鉱石の割れる音（あとに足す）
    'step_stone': step_stone, 'step_gravel': step_gravel, 'step_wood': step_wood, 'step_water': step_water, 'ore_crack': ore_crack,
    # 協力・崩落（あとに足す）
    'knock': knock, 'together': together, 'collapse': collapse,
}


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    for name, fn in SOUNDS.items():
        save(os.path.join(out, name + '.wav'), fn(), 0.85 if 'loop' not in name else 0.6)
        print(name)


if __name__ == '__main__':
    main()
