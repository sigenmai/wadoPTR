"""鉱山ワールドの効果音と酒場の曲を作る（全部オリジナル）。

python3 tools/sound/gen_sounds.py Assets/BlockWorld/Audio [確認画像のフォルダ]
44.1kHz・モノラル・16bit の WAV。ループの音（_loop）は始めと終わりがつながるように作る。

作り方（「ピー」「ブー」という機械の音にしない）：
  - 物が鳴る仕組みから作る（モード合成）：叩くと、その物の固有の響き（いくつかの減衰する正弦波）が鳴る。
    石＝低くて短い・ずれた響き、木＝こもった胴鳴り、金属と結晶＝高くて長い・倍音がずれた響き。
  - 叩く瞬間は、ばちの硬さに合わせて色をつけたノイズ（硬いほど明るい）でその響きを鳴らす。
  - 砕ける・崩れる音は、小さな石の粒の音を何十個もばらまく（粒の合成）。
  - 洞窟の響き（残響）を少し足して、空間の中で鳴っているように。
  - 耳に痛い 3〜6kHz を出しすぎない。最後に高い所を少し丸め、やわらかく頭打ち（tanh）。
"""
import os, sys, wave
import numpy as np
from scipy import signal

SR = 44100
rng = np.random.default_rng(11)


# ---------------------------------------------------------------------------
# 道具
# ---------------------------------------------------------------------------
def n_(sec): return int(SR * sec)
def t(sec): return np.arange(n_(sec)) / SR


def white(sec): return rng.standard_normal(n_(sec))


def pink(sec):
    """1/f のノイズ（やわらかいシャー）。"""
    n = n_(sec); f = np.fft.rfft(rng.standard_normal(n)); k = np.arange(len(f)); k[0] = 1
    x = np.fft.irfft(f / np.sqrt(k), n); return x / (np.std(x) + 1e-9)


def brown(sec):
    """低いゴー（積分したノイズ）。"""
    x = np.cumsum(rng.standard_normal(n_(sec))); x = signal.detrend(x)
    return x / (np.std(x) + 1e-9)


def lp(x, fc, q=0.707):
    b, a = signal.iirfilter(2, fc / (SR / 2), btype='low', ftype='butter'); return signal.lfilter(b, a, x)


def hp(x, fc):
    b, a = signal.iirfilter(2, fc / (SR / 2), btype='high', ftype='butter'); return signal.lfilter(b, a, x)


def bp(x, lo, hi):
    b, a = signal.iirfilter(2, [lo / (SR / 2), hi / (SR / 2)], btype='band', ftype='butter'); return signal.lfilter(b, a, x)


def adsr(n, a=0.005, d=0.2, s=0.0, r=0.1, hold=0.0):
    """立ち上がり a・減衰 d（s まで）・保持 hold・余韻 r（秒）。指数的に減る。"""
    e = np.zeros(n); i = 0
    na = max(1, n_(a)); e[:na] = np.linspace(0, 1, na) ** 2; i = na
    nd = n_(d); seg = np.arange(min(nd, n - i)) / max(nd, 1)
    e[i:i + len(seg)] = s + (1 - s) * np.exp(-5 * seg); i += len(seg)
    nh = min(n_(hold), n - i); e[i:i + nh] = s; i += nh
    if i < n:
        rest = np.arange(n - i) / max(n_(r), 1); e[i:] = s * np.exp(-5 * rest)
    return e


def decay(n, tau):
    return np.exp(-np.arange(n) / SR / max(tau, 1e-4))


def place(out, x, at, gain=1.0):
    i = int(SR * at)
    if i >= len(out): return out
    m = min(len(x), len(out) - i); out[i:i + m] += x[:m] * gain
    return out


def modal(freqs, amps, taus, sec, exc=None, detune=0.0):
    """固有の響き：周波数 freqs・大きさ amps・減衰 taus（秒）の正弦波の和を、exc（叩いた力）で鳴らす。"""
    n = n_(sec); tt = np.arange(n) / SR; y = np.zeros(n)
    for f, a, tau in zip(freqs, amps, taus):
        f = f * (1 + detune * rng.uniform(-1, 1))
        if f >= SR / 2 - 200: continue
        y += a * np.sin(2 * np.pi * f * tt + rng.uniform(0, 6.28)) * np.exp(-tt / tau)
    k = max(1, n // 5)                                   # 終わりの 2 割でなめらかに 0 へ（響きの途中でぷつっと切れない）
    y[-k:] *= 0.5 + 0.5 * np.cos(np.linspace(0, np.pi, k))
    return y


def mallet(hard=0.5, sec=0.004):
    """ばちの当たり：硬いほど短く明るい小さなノイズ。"""
    n = max(8, n_(sec * (1.4 - hard)))
    x = rng.standard_normal(n) * np.hanning(n)
    return lp(x, 1500 + 9000 * hard)


def strike(freqs, amps, taus, sec, hard=0.5, click=0.15):
    """叩いた音：固有の響き ＋ 当たりの瞬間の小さなノイズ。"""
    y = modal(freqs, amps, taus, sec)
    att = np.minimum(1, np.arange(len(y)) / (SR * 0.0015))   # 1.5ms で立ち上がる（ぷつっと言わない）
    y *= att
    m = mallet(hard); y[:len(m)] += m * click
    return y


# 物ごとの響き（倍率）。f0 を掛けて使う
STONE = ([1.0, 1.62, 2.33, 3.05, 4.1], [1.0, 0.55, 0.35, 0.22, 0.12], [0.05, 0.035, 0.025, 0.018, 0.012])
WOOD = ([1.0, 2.15, 3.6, 5.2], [1.0, 0.45, 0.22, 0.1], [0.09, 0.05, 0.03, 0.02])
METAL = ([1.0, 2.76, 5.40, 8.93], [1.0, 0.5, 0.25, 0.12], [0.6, 0.35, 0.2, 0.12])       # 自由な棒（鉄琴・結晶）
GLASS = ([1.0, 2.32, 4.25, 6.63], [1.0, 0.42, 0.2, 0.09], [0.45, 0.28, 0.15, 0.08])
BELL = ([0.5, 1.0, 1.19, 1.5, 2.0, 2.52, 3.0], [0.6, 1.0, 0.5, 0.45, 0.35, 0.2, 0.12], [2.4, 1.8, 1.4, 1.1, 0.9, 0.6, 0.45])


def material(kind, f0, sec, hard=0.5, gain=1.0, tau_mul=1.0, click=0.15):
    r, a, tau = kind
    return strike([f0 * k for k in r], a, [x * tau_mul for x in tau], sec, hard, click) * gain


def pebbles(sec, count, f_lo, f_hi, start=0.0, spread=None, gain=1.0, kind=STONE, tau_mul=0.5):
    """小さな石の粒をばらまく（砕ける・崩れる音）。粒は後ろほど小さく、まばらに。"""
    out = np.zeros(n_(sec))
    spread = spread if spread is not None else sec * 0.8
    for k in range(count):
        at = start + spread * (rng.random() ** 1.6)
        f0 = np.exp(rng.uniform(np.log(f_lo), np.log(f_hi)))
        g = rng.uniform(0.25, 1.0) * (1 - 0.6 * (at - start) / max(spread, 1e-3))
        place(out, material(kind, f0, 0.12, hard=rng.uniform(0.2, 0.6), tau_mul=tau_mul, click=0.12), at, g)
    return lp(out, 5000) * gain


def cave_ir(sec=1.4, damp=2500, pre=0.012):
    """洞窟の響き（減衰するノイズ。高い所は早く消える）。"""
    n = n_(sec); x = rng.standard_normal(n) * decay(n, sec / 6)
    lo = lp(x, damp) ; hi = x - lo
    ir = lo + hi * decay(n, sec / 25)
    ir[:n_(pre)] = 0; ir[0] = 0
    early = np.zeros(n)
    for d, g in ((0.017, 0.5), (0.029, 0.35), (0.041, 0.3), (0.063, 0.22)):
        early[n_(d)] += g * rng.choice([-1, 1])
    ir = ir / (np.sqrt(np.sum(ir ** 2)) + 1e-9) + early
    return ir


def reverb(x, wet=0.2, sec=1.4, damp=2500, tail=True):
    ir = cave_ir(sec, damp)
    w = signal.fftconvolve(x, ir)
    if not tail: w = w[:len(x)]
    out = np.zeros(len(w)); out[:len(x)] += x
    return out + w * wet * (np.std(x) / (np.std(w[:len(x)]) + 1e-9) if np.std(x) > 0 else 1) * 0.6


def reverb_loop(x, wet=0.2, sec=1.4, damp=2500):
    """ループの音の残響：はみ出した分を頭へ回す（つなぎ目で途切れない）。"""
    y = reverb(x, wet, sec, damp)
    n = len(x); out = y[:n].copy(); tail = y[n:]
    while len(tail) > 0:
        m = min(n, len(tail)); out[:m] += tail[:m]; tail = tail[m:]
    return out


def master(x, peak=0.8, tame=7000, fade_in=0.002, fade_out=0.03, loop=False):
    x = np.asarray(x, float)
    n0 = len(x)
    if loop: x = np.concatenate([x, x, x])            # ループ：輪のままフィルターをかける（つなぎ目に段差を作らない）
    x = hp(x, 28)                                     # 直流と聞こえない低音を取る
    x = lp(x, tame)                                   # 耳に痛い高い所を丸める
    if loop: x = x[n0:2 * n0]
    m = np.max(np.abs(x)) or 1.0
    x = np.tanh(x / m * 1.15) / np.tanh(1.15)         # やわらかく頭打ち
    if not loop:
        fi, fo = n_(fade_in), n_(fade_out)
        if fi > 0: x[:fi] *= np.linspace(0, 1, fi)
        if fo > 0: x[-fo:] *= np.linspace(1, 0, fo) ** 2
    return x * peak


def loopify(x, xfade=0.25):
    """ループ：終わりの xfade 秒を頭に重ねて、つなぎ目を消す。"""
    k = n_(xfade); a = x[:-k].copy(); tail = x[-k:]
    w = np.linspace(0, 1, k)
    a[:k] = a[:k] * np.sqrt(w) + tail * np.sqrt(1 - w)
    return a


def save(path, x):
    x = np.clip(np.asarray(x, float), -1, 1)
    with wave.open(path, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((x * 32767).astype(np.int16).tobytes())


# ---------------------------------------------------------------------------
# 掘る
# ---------------------------------------------------------------------------
def dig_hit():
    """つるはしが岩に当たる「コッ」：岩の低い響き ＋ 刃先の小さな金属音 ＋ 細かい粒。"""
    s = 0.35; out = np.zeros(n_(s))
    place(out, material(STONE, 190, 0.25, hard=0.75, click=0.5), 0)
    place(out, material(METAL, 1650, 0.2, hard=0.9, gain=0.10, tau_mul=0.12), 0)
    place(out, pebbles(0.25, 5, 900, 2600, start=0.01, spread=0.08, gain=0.35), 0)
    return master(reverb(out, 0.18, 0.9)[:n_(0.5)], 0.75, fade_out=0.08)


def block_break():
    """ブロックが崩れる：重い「ゴトッ」と、ぱらぱら落ちる石。"""
    s = 0.7; out = np.zeros(n_(s))
    place(out, material(STONE, 110, 0.4, hard=0.6, click=0.6, tau_mul=1.6), 0)
    place(out, material(STONE, 165, 0.3, hard=0.5, gain=0.6), 0.012)
    place(out, pebbles(0.6, 22, 500, 2200, start=0.02, spread=0.4, gain=0.55), 0)
    place(out, lp(brown(0.3), 400) * adsr(n_(0.3), 0.003, 0.15) * 0.25, 0)
    return master(reverb(out, 0.22, 1.1)[:n_(1.0)], 0.8, fade_out=0.15)


def ore_crack():
    """鉱石が割れる「キン」：結晶の澄んだ響き（ホ長調の 5 度）＋ 小さなかけら。"""
    s = 0.9; out = np.zeros(n_(s))
    place(out, material(GLASS, 1318.5, 0.8, hard=0.8, gain=0.8, tau_mul=0.8), 0)     # E6
    place(out, material(GLASS, 1975.5, 0.6, hard=0.8, gain=0.35, tau_mul=0.6), 0.006) # B6
    place(out, pebbles(0.3, 8, 1500, 3500, start=0.0, spread=0.12, gain=0.3, kind=GLASS, tau_mul=0.15), 0)
    return master(reverb(out, 0.25, 1.2, 4000)[:n_(1.3)], 0.6, fade_out=0.3)


def ore_get():
    """鉱石を手に入れた：木琴の 3 音（ド・ミ・ソ、やわらかいばち）。"""
    s = 0.9; out = np.zeros(n_(s))
    for k, f in enumerate((523.25, 659.25, 783.99)):
        place(out, material(WOOD, f, 0.6, hard=0.35, gain=0.8 - 0.12 * k, tau_mul=2.5, click=0.05)
              + material(METAL, f * 2, 0.6, hard=0.35, gain=0.12, tau_mul=0.5, click=0), 0.055 * k)
    return master(reverb(out, 0.22, 1.0, 4000)[:n_(1.2)], 0.6, fade_out=0.3)


def coin():
    """お金：小さな金貨が 2 枚ふれ合う（金属の響き、短め）。"""
    s = 0.8; out = np.zeros(n_(s))
    place(out, material(METAL, 2093, 0.7, hard=0.6, gain=0.6, tau_mul=0.35, click=0.05), 0)
    place(out, material(METAL, 2637, 0.7, hard=0.6, gain=0.45, tau_mul=0.35, click=0.05), 0.07)
    place(out, material(METAL, 1568, 0.5, hard=0.4, gain=0.25, tau_mul=0.25, click=0.0), 0.0)
    return master(reverb(out, 0.2, 0.9, 5000)[:n_(1.0)], 0.5, fade_out=0.3)


def chest_open():
    """宝箱：木のふたがきしんで開き、留め金が「カタン」、中が光る（木琴の上り）。"""
    s = 1.6; out = np.zeros(n_(s))
    # きしみ：こすれる（細かくつっかかるノイズを木の胴で鳴らす）
    n = n_(0.45); tt = np.arange(n) / SR
    stick = (np.sin(2 * np.pi * (38 + 25 * tt) * tt) > 0.6).astype(float) * rng.uniform(0.5, 1, n)
    creak = bp(stick * rng.standard_normal(n), 300, 1400) * adsr(n, 0.05, 0.3, 0.6, 0.1, 0.1)
    place(out, creak * 0.35, 0)
    place(out, material(WOOD, 180, 0.35, hard=0.6, gain=0.9, click=0.4), 0.45)
    place(out, material(METAL, 980, 0.3, hard=0.7, gain=0.12, tau_mul=0.2), 0.45)
    for k, f in enumerate((783.99, 987.77, 1174.66, 1567.98)):
        place(out, material(METAL, f, 0.8, hard=0.3, gain=0.22, tau_mul=1.0, click=0.0), 0.62 + 0.07 * k)
    return master(reverb(out, 0.25, 1.3)[:n_(2.0)], 0.7, fade_out=0.4)


def bell():
    """出発の鐘：教会の鐘のような響き（低い唸り音と短 3 度を含む）。"""
    s = 3.0
    y = material(BELL, 440, s, hard=0.7, gain=1.0, click=0.1)
    y += material(BELL, 440 * 1.003, s, hard=0.7, gain=0.4, click=0.0)   # 少しずれた響きがゆっくり揺れる
    return master(reverb(y, 0.3, 2.0, 3500)[:n_(3.5)], 0.6, fade_out=0.8)


def click():
    """手元の操作：小さな木の「コト」。"""
    s = 0.15; y = material(WOOD, 900, s, hard=0.7, click=0.3, tau_mul=0.4)
    return master(y, 0.4, fade_out=0.03)


def knock():
    """仲間への合図：岩をこぶしで 2 回「コン、コン」（遠くまで届く）。"""
    s = 0.7; out = np.zeros(n_(s))
    for k, at in enumerate((0.0, 0.17)):
        place(out, material(STONE, 260 - 15 * k, 0.3, hard=0.3, click=0.12, tau_mul=1.3), at)
        place(out, material(WOOD, 520 - 30 * k, 0.2, hard=0.35, gain=0.35, click=0), at)
    return master(reverb(out, 0.35, 1.6)[:n_(1.4)], 0.8, fade_out=0.3)


def together():
    """仲間と同じ所を叩いた：やわらかい鉄琴の 5 度（すぐ消える）。"""
    s = 0.6; out = np.zeros(n_(s))
    place(out, material(METAL, 880, 0.5, hard=0.3, gain=0.5, tau_mul=0.5, click=0), 0)
    place(out, material(METAL, 1318.5, 0.5, hard=0.3, gain=0.35, tau_mul=0.45, click=0), 0.02)
    return master(reverb(out, 0.2, 0.9, 4000)[:n_(0.8)], 0.45, fade_out=0.2)


def collapse():
    """天井が崩れる：低い地鳴りと、たくさんの岩が落ちる音。"""
    s = 2.8; out = np.zeros(n_(s))
    place(out, lp(brown(2.4), 180) * adsr(n_(2.4), 0.08, 1.6, 0.0) * 1.2, 0)
    place(out, pebbles(2.6, 70, 120, 1400, start=0.05, spread=1.8, gain=0.9, tau_mul=1.0), 0)
    for k in range(5):
        place(out, material(STONE, rng.uniform(70, 120), 0.5, hard=0.6, click=0.6, tau_mul=2.0), 0.1 + rng.uniform(0, 1.2), rng.uniform(0.5, 1))
    return master(reverb(out, 0.3, 2.0, 1800)[:n_(3.6)], 0.9, fade_out=0.8)


def blast():
    """爆薬：低い「ドン」（空気が押される）と、飛び散る岩、洞窟いっぱいの響き。"""
    s = 2.4; out = np.zeros(n_(s)); tt = t(1.2)
    boom = np.sin(2 * np.pi * np.cumsum(30 + 60 * np.exp(-tt * 9)) / SR) * adsr(len(tt), 0.002, 0.6)
    place(out, boom * 1.2, 0)
    place(out, lp(white(1.5), 900) * adsr(n_(1.5), 0.001, 0.35) * 0.9, 0)
    place(out, lp(brown(2.0), 200) * adsr(n_(2.0), 0.01, 1.0) * 0.8, 0)
    place(out, pebbles(2.2, 45, 200, 1800, start=0.08, spread=1.4, gain=0.6), 0)
    return master(reverb(out, 0.35, 2.2, 1500)[:n_(3.2)], 0.9, fade_out=0.8)


# ---------------------------------------------------------------------------
# 敵・体
# ---------------------------------------------------------------------------
def hurt():
    """ダメージ：体に当たる鈍い「ドッ」と、布の擦れ。"""
    s = 0.4; out = np.zeros(n_(s))
    place(out, material(WOOD, 95, 0.3, hard=0.3, click=0.5, tau_mul=0.8), 0)
    place(out, bp(white(0.12), 400, 2000) * adsr(n_(0.12), 0.002, 0.06) * 0.25, 0)
    return master(reverb(out, 0.12, 0.7)[:n_(0.6)], 0.7, fade_out=0.1)


def hit_enemy():
    """敵を叩いた：石の体に当たる「ガッ」（岩と、中の結晶が少し鳴る）。"""
    s = 0.4; out = np.zeros(n_(s))
    place(out, material(STONE, 150, 0.3, hard=0.8, click=0.7), 0)
    place(out, material(GLASS, 1046.5, 0.3, hard=0.8, gain=0.12, tau_mul=0.3), 0.003)
    place(out, pebbles(0.25, 6, 600, 2000, spread=0.1, gain=0.3), 0)
    return master(reverb(out, 0.15, 0.8)[:n_(0.6)], 0.75, fade_out=0.1)


def enemy_die():
    """敵が崩れる：石の体が崩れ、結晶が澄んだ音で砕ける。"""
    s = 1.6; out = np.zeros(n_(s))
    place(out, block_break()[:n_(1.0)] * 0.9, 0)
    for k, f in enumerate((1046.5, 1318.5, 1568.0, 2093.0)):
        place(out, material(GLASS, f, 0.9, hard=0.6, gain=0.25, tau_mul=0.8, click=0), 0.08 + 0.05 * k)
    return master(reverb(out, 0.25, 1.4, 4000)[:n_(2.0)], 0.75, fade_out=0.4)


def nushi_roar():
    """坑道のハンターの吠え声：石がこすれるようなうなり（声の通り道のこもり ＋ 震え）。"""
    s = 2.4; tt = t(s)
    f0 = 58 + 22 * np.exp(-tt * 1.5) + 4 * np.sin(2 * np.pi * 6.5 * tt)
    ph = 2 * np.pi * np.cumsum(f0) / SR
    src = sum(np.sin(k * ph) / k for k in range(1, 18))                       # のこぎり波に近い声の源（倍音はなめらかに減る）
    src += lp(white(s), 1200) * 0.8 * (0.6 + 0.4 * np.sin(2 * np.pi * 13 * tt))   # ざらざら
    y = bp(src, 240, 520) * 0.8 + bp(src, 600, 1100) * 0.45 + lp(src, 160) * 0.7   # 口の中のこもり（声の形）
    y *= adsr(len(y), 0.15, 1.6, 0.2, 0.5, 0.4)
    y += lp(brown(s), 90) * adsr(len(y), 0.1, 2.0) * 0.6
    return master(reverb(y, 0.35, 2.4, 1600)[:n_(3.4)], 0.85, tame=4500, fade_out=0.8)


def nushi_hum_loop():
    """ハンターが近い：遠い地鳴りのような低いうなり（ゆっくり強弱）。"""
    s = 6.0; tt = t(s)
    y = lp(brown(s), 110) * 1.2
    y += 0.35 * np.sin(2 * np.pi * 41 * tt) + 0.2 * np.sin(2 * np.pi * 61.5 * tt + 1)   # 41Hz と 5 度上（6 秒でちょうど回る）
    y *= 0.7 + 0.3 * np.sin(2 * np.pi * tt / 3.0)
    y = reverb_loop(loopify(y, 0.8), 0.3, 2.0, 600)
    return master(y, 0.7, tame=900, loop=True)


def pad_boing():
    """跳ねる板：ばねが「ぼよん」と伸びる（上がる響きがゆれて消える）。"""
    s = 0.7; tt = t(s)
    f = 150 + 260 * (1 - np.exp(-tt * 14)) + 18 * np.sin(2 * np.pi * 11 * tt) * np.exp(-tt * 5)
    y = (np.sin(2 * np.pi * np.cumsum(f) / SR) + 0.3 * np.sin(4 * np.pi * np.cumsum(f) / SR)) * adsr(len(tt), 0.004, 0.45)
    y += material(WOOD, 140, s, hard=0.5, gain=0.5, click=0.3)
    return master(reverb(y, 0.15, 0.8)[:n_(0.9)], 0.6, fade_out=0.2)


def whoosh():
    """振る音：空気を切る「ヒュッ」（中心が動く、やわらかい風）。"""
    s = 0.45; n = n_(s); tt = np.arange(n) / SR
    x = pink(s); y = np.zeros(n)
    env_ = np.sin(np.pi * tt / s) ** 2
    for i0 in range(0, n, 512):                                  # 小さな区間ごとに帯域を動かす
        c = 500 + 1400 * np.sin(np.pi * min(1, i0 / n))
        seg = bp(x[max(0, i0 - 2048):i0 + 512], c * 0.6, c * 1.6)[-min(512, n - i0):]
        y[i0:i0 + len(seg)] = seg
    return master(y * env_, 0.5, tame=4000, fade_out=0.05)


def level_up():
    """強くなった：鉄琴と木琴の上りの和音（ド・ミ・ソ・ド）。"""
    s = 2.0; out = np.zeros(n_(s))
    for k, f in enumerate((523.25, 659.25, 783.99, 1046.5)):
        place(out, material(METAL, f, 1.4, hard=0.35, gain=0.45, tau_mul=1.2, click=0.0)
              + material(WOOD, f, 1.4, hard=0.4, gain=0.6, tau_mul=2.5, click=0.05), 0.09 * k)
    place(out, sum(material(METAL, f, 1.6, hard=0.2, gain=0.15, tau_mul=2.0, click=0) for f in (523.25, 659.25, 783.99)), 0.4)
    return master(reverb(out, 0.3, 1.6, 4500)[:n_(2.6)], 0.6, fade_out=0.6)


# ---------------------------------------------------------------------------
# 鉱山の環境・トロッコ
# ---------------------------------------------------------------------------
def cave_loop():
    """洞窟：遠い風（ゆっくり動く）と、ときどき落ちるしずく（水面の泡の「ぽちゃん」）。"""
    s = 12.0; tt = t(s)
    wind = np.zeros(n_(s)); src = pink(s)
    for i0 in range(0, len(wind), 4096):
        c = 220 + 120 * np.sin(2 * np.pi * i0 / SR / 6.0) + 60 * np.sin(2 * np.pi * i0 / SR / 4.0 + 1)
        seg = bp(src[max(0, i0 - 8192):i0 + 4096], c * 0.5, c * 1.8)[-min(4096, len(wind) - i0):]
        wind[i0:i0 + len(seg)] = seg
    wind *= 0.6 + 0.4 * np.sin(2 * np.pi * tt / 6.0) ** 2
    y = wind * 0.8 + lp(brown(s), 70) * 0.25
    for k in range(7):                                         # しずく：泡が鳴る（上がっていく短い音）
        at = rng.uniform(0.4, s - 0.6); f = rng.uniform(900, 1600); dur = 0.09
        d = np.sin(2 * np.pi * np.cumsum(f * (1 + 1.2 * t(dur) / dur)) / SR) * decay(n_(dur), 0.025)
        place(y, d * rng.uniform(0.15, 0.3), at)
    y = reverb_loop(y, 0.4, 2.5, 2000)
    return master(loopify(y, 0.5), 0.5, tame=3500, loop=True)


def rumble_loop():
    """トロッコが走る：車輪の低いゴロゴロと、レールの継ぎ目の「カタン、カタン」。"""
    s = 4.0; tt = t(s)
    y = lp(brown(s), 160) * 0.9 * (0.85 + 0.15 * np.sin(2 * np.pi * 3 * tt))
    for k in range(8):
        at = k * 0.5
        place(y, material(METAL, 420, 0.2, hard=0.6, gain=0.25, tau_mul=0.12, click=0.3) + material(WOOD, 110, 0.2, hard=0.5, gain=0.7), at)
        place(y, material(METAL, 400, 0.2, hard=0.6, gain=0.18, tau_mul=0.12, click=0.2) + material(WOOD, 105, 0.2, hard=0.5, gain=0.5), at + 0.11)
    y = reverb_loop(y, 0.2, 1.2, 1500)
    return master(y, 0.6, tame=3000, loop=True)


# ---------------------------------------------------------------------------
# 酒場
# ---------------------------------------------------------------------------
def gulp():
    """ごくごく：のどを通る低い泡の音が 3 回。"""
    s = 0.9; out = np.zeros(n_(s))
    for k in range(3):
        dur = 0.16; tt = t(dur)
        f = 180 * (1 + 0.6 * tt / dur)
        g = np.sin(2 * np.pi * np.cumsum(f) / SR) * adsr(len(tt), 0.01, 0.1) + lp(white(dur), 500) * adsr(len(tt), 0.005, 0.06) * 0.3
        place(out, g, 0.05 + k * 0.24)
    return master(out, 0.55, tame=3000, fade_out=0.08)


def clink():
    """乾杯：ガラスのジョッキがふれ合う（澄んだ響きが 2 つ、少しずれて）。"""
    s = 1.0; out = np.zeros(n_(s))
    place(out, material(GLASS, 1760, 0.9, hard=0.8, gain=0.6, tau_mul=0.7), 0)
    place(out, material(GLASS, 1975.5, 0.9, hard=0.8, gain=0.45, tau_mul=0.7), 0.004)
    return master(reverb(out, 0.25, 1.2, 5000)[:n_(1.4)], 0.5, fade_out=0.3)


def dart_thunk():
    """ダーツが板に刺さる：短い木の「トッ」。"""
    return master(material(WOOD, 260, 0.3, hard=0.8, click=0.6, tau_mul=0.8), 0.6, fade_out=0.05)


def kick_barrel():
    """樽を蹴る：中が空の木の胴が鳴る「ボン」。"""
    s = 0.8
    y = material(WOOD, 95, s, hard=0.4, click=0.4, tau_mul=3.0) + material(WOOD, 190, s, hard=0.4, gain=0.35, tau_mul=2.0, click=0)
    return master(reverb(y, 0.15, 0.9)[:n_(1.0)], 0.7, fade_out=0.15)


# ---- 曲（はじく弦・ふいご・枠の太鼓。少し人の手のゆれをつける）----
def pluck(f, dur, bright=0.5, body=True):
    """弦をはじく（カープラス・ストロング。指の腹で弾いたやわらかい音 ＋ 木の胴の響き）。"""
    n = n_(dur); D = SR / f - 0.5; N = int(D); fr = D - N      # 平均のフィルターで 0.5 サンプル遅れる分を引く
    damp = 0.997 - 0.002 * min(1.0, f / 880)
    y = np.zeros(n + N + 3)
    y[2:N + 2] = lp(lp(rng.standard_normal(N), 800 + 2500 * bright), 800 + 2500 * bright)   # 弾いた瞬間の弦の形
    y[2:N + 2] /= (np.max(np.abs(y[2:N + 2])) + 1e-9)
    for i in range(N + 2, len(y)):
        a = y[i - N]; b = y[i - N - 1]; c = y[i - N - 2]
        y[i] = damp * 0.5 * ((1 - fr) * (a + b) + fr * (b + c))
    out = lp(y[2:n + 2], 3200)
    if body: out = out + 0.3 * lp(bp(out, 180, 900), 1200)
    k = max(1, n // 6); out[-k:] *= np.linspace(1, 0, k)
    return out


def reed(f, dur):
    """ふいご（リードの音：奇数・偶数の倍音がなめらかに減る。ゆっくり息を入れる）。"""
    n = n_(dur); tt = np.arange(n) / SR
    ph = 2 * np.pi * np.cumsum(f * (1 + 0.003 * np.sin(2 * np.pi * 5.2 * tt))) / SR
    x = sum(np.sin(k * ph) * (0.75 ** k) for k in range(1, 9))
    x2 = sum(np.sin(k * ph * 1.0025) * (0.75 ** k) for k in range(1, 9))   # 2 枚のリードが少しずれる（ふいごの揺れ）
    y = lp((x + x2) * 0.5, 2200)
    return y * adsr(n, 0.06, 0.3, 0.75, 0.15, max(0.0, dur - 0.5)) * 0.5


def frame_drum(dur=0.35, f0=95):
    """枠の太鼓（皮の響き：ずれた倍音）。"""
    return material(([1.0, 1.59, 2.14, 2.30], [1.0, 0.5, 0.3, 0.2], [0.12, 0.08, 0.05, 0.04]), f0, dur, hard=0.4, click=0.3)


NOTE = {'C': -9, 'D': -7, 'E': -5, 'F': -4, 'G': -2, 'A': 0, 'B': 2}


def hz(nm):
    k = NOTE[nm[0]] + (1 if '#' in nm else 0) + 12 * (int(nm[-1]) - 4)
    return 440.0 * 2 ** (k / 12)


def song(melody, bass, beat, lead='pluck', drum_every=2):
    total = sum(d for _, d in melody) * beat
    out = np.zeros(n_(total) + SR * 2)
    pos = 0.0
    for nm, d in melody:
        if nm:
            sw = rng.normal(0, 0.006)                                    # 人の手の小さなずれ
            vel = rng.uniform(0.85, 1.0)
            x = pluck(hz(nm), d * beat + 0.5, 0.45) * 0.5 if lead == 'pluck' else reed(hz(nm), d * beat + 0.05)
            place(out, x * vel, max(0, pos + sw))
        pos += d * beat
    pos = 0.0
    for nm, d in bass:
        if nm:
            place(out, pluck(hz(nm), d * beat + 0.3, 0.2) * 0.55, pos)
        pos += d * beat
    nb = int(round(total / beat))
    for b in range(nb):
        if b % drum_every == 0:
            place(out, frame_drum(0.4, 95 if b % (drum_every * 2) == 0 else 120) * (0.5 if b % (drum_every * 2) == 0 else 0.3), b * beat)
    n = n_(total)
    body = out[:n].copy(); tail = out[n:]
    body[:len(tail)] += tail[:n]
    body = reverb_loop(body, 0.25, 1.4, 3500)
    return master(body, 0.6, tame=6000, loop=True)


def music_jig():
    m = [('D5', 1), ('F#5', .5), ('A5', .5), ('F#5', 1), ('E5', .5), ('D5', .5), ('E5', 1), ('A4', 1),
         ('B4', .5), ('C#5', .5), ('D5', 1), ('F#5', 1), ('E5', .5), ('D5', .5), ('C#5', 1), ('A4', 1),
         ('D5', 1), ('F#5', .5), ('A5', .5), ('B5', 1), ('A5', .5), ('F#5', .5), ('G5', 1), ('E5', 1),
         ('F#5', .5), ('E5', .5), ('D5', 1), ('C#5', 1), ('E5', .5), ('C#5', .5), ('D5', 2)] * 2
    b = [('D3', 2), ('A2', 2), ('G2', 2), ('A2', 2), ('D3', 2), ('B2', 2), ('G2', 2), ('A2', 2),
         ('D3', 2), ('A2', 2), ('G2', 2), ('E3', 2), ('D3', 2), ('A2', 2), ('D3', 2), ('D3', 2)]
    return song(m, b, 0.26, 'pluck', 2)


def music_ballad():
    m = [('A4', 2), ('C5', 1), ('E5', 1), ('D5', 2), ('C5', 1), ('B4', 1), ('C5', 2), ('A4', 2), ('G4', 2), ('B4', 2),
         ('A4', 2), ('C5', 1), ('E5', 1), ('G5', 2), ('F5', 1), ('E5', 1), ('D5', 2), ('B4', 2), ('A4', 4)]
    b = [('A2', 4), ('F2', 4), ('C3', 4), ('G2', 4), ('A2', 4), ('C3', 4), ('G2', 4), ('A2', 4)]
    return song(m, b, 0.45, 'reed', 4)


def music_drink():
    m = [('G4', 1), ('G4', .5), ('B4', .5), ('D5', 1), ('B4', 1), ('C5', 1), ('A4', 1), ('B4', 1), ('G4', 1),
         ('G4', 1), ('B4', .5), ('D5', .5), ('G5', 1), ('E5', 1), ('D5', 1), ('C5', 1), ('B4', 2),
         ('C5', 1), ('E5', .5), ('C5', .5), ('B4', 1), ('D5', 1), ('A4', 1), ('B4', .5), ('A4', .5), ('G4', 2)] * 2
    b = [('G2', 2), ('D3', 2), ('C3', 2), ('G2', 2), ('G2', 2), ('E3', 2), ('D3', 2), ('G2', 2), ('C3', 2), ('G2', 2), ('D3', 2), ('G2', 2)]
    return song(m, b, 0.32, 'pluck', 2)


SOUNDS = {
    'dig_hit': dig_hit, 'block_break': block_break, 'ore_get': ore_get, 'coin': coin, 'chest_open': chest_open, 'bell': bell,
    'rumble_loop': rumble_loop, 'nushi_roar': nushi_roar, 'nushi_hum_loop': nushi_hum_loop, 'click': click, 'blast': blast,
    'hurt': hurt, 'pad_boing': pad_boing, 'hit_enemy': hit_enemy, 'enemy_die': enemy_die, 'cave_loop': cave_loop,
    'level_up': level_up, 'whoosh': whoosh,
    'gulp': gulp, 'clink': clink, 'dart_thunk': dart_thunk, 'kick_barrel': kick_barrel,
    'music_jig_loop': music_jig, 'music_ballad_loop': music_ballad, 'music_drink_loop': music_drink,
    'ore_crack': ore_crack, 'knock': knock, 'together': together, 'collapse': collapse,
}


def main():
    out = sys.argv[1]; prev = sys.argv[2] if len(sys.argv) > 2 else None
    os.makedirs(out, exist_ok=True)
    made = {}
    for name, fn in SOUNDS.items():
        x = fn(); save(os.path.join(out, name + '.wav'), x); made[name] = x
        print('%-18s %5.2fs  peak %.2f  rms %.3f' % (name, len(x) / SR, np.max(np.abs(x)), np.sqrt(np.mean(x ** 2))))
    if prev: preview(made, prev)


def preview(made, folder):
    """確認画像：音ごとの波形とスペクトログラム（耳に痛い高い音・ぷつっという音・頭打ちが無いか見る）。"""
    from PIL import Image, ImageDraw
    os.makedirs(folder, exist_ok=True)
    W, H = 420, 150; cols = 3; names = list(made)
    sheet = Image.new('RGB', (W * cols, (H + 18) * ((len(names) + cols - 1) // cols)), (16, 16, 20))
    d = ImageDraw.Draw(sheet)
    for i, nm in enumerate(names):
        x = made[nm]; ox, oy = (i % cols) * W, (i // cols) * (H + 18)
        f, tt, S = signal.spectrogram(x, SR, nperseg=1024, noverlap=768)
        S = 10 * np.log10(S + 1e-12); S = np.clip((S + 100) / 70, 0, 1)
        keep = f < 10000; S = S[keep][::-1]
        img = Image.fromarray((np.stack([S * 255, S ** 2 * 200, (1 - S) * S * 300], -1)).clip(0, 255).astype(np.uint8)).resize((W, H - 40))
        sheet.paste(img, (ox, oy + 18 + 40))
        wv = np.abs(x); step = max(1, len(wv) // W)
        for px in range(W):
            v = wv[px * step:(px + 1) * step].max() if px * step < len(wv) else 0
            d.line([(ox + px, oy + 18 + 20 - v * 20), (ox + px, oy + 18 + 20 + v * 20)], fill=(120, 200, 255))
        d.text((ox + 4, oy + 2), '%s  %.1fs' % (nm, len(x) / SR), fill=(230, 230, 230))
    sheet.save(os.path.join(folder, 'sounds.png'))


if __name__ == '__main__':
    main()
