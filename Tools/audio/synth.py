"""Small procedural synthesis toolkit for SCRAP CIRCUIT sound effects.

Pure numpy/scipy. Everything is deterministic: all randomness comes from
numpy Generators seeded from the sound's name (see rng_for).
"""
import zlib
from functools import lru_cache

import numpy as np
from scipy import signal

SR = 44100
TAU = 2 * np.pi


# ----------------------------------------------------------------- basics
def rng_for(name, salt=0x5C4A9):
    return np.random.default_rng((zlib.crc32(name.encode()) ^ salt) & 0xFFFFFFFF)


def n(d):
    return max(1, int(round(d * SR)))


def tt(d):
    return np.arange(n(d)) / SR


def db(x):
    return 10 ** (x / 20.0)


def fit(x, length):
    if len(x) >= length:
        return x[:length]
    return np.concatenate([x, np.zeros(length - len(x))])


def mix(*layers):
    """Each layer is (signal, start_seconds, gain). Returns the summed signal."""
    end = max(int(round(at * SR)) + len(s) for s, at, g in layers)
    out = np.zeros(end)
    for s, at, g in layers:
        i = int(round(at * SR))
        out[i:i + len(s)] += s * g
    return out


def norm(x, peak=1.0):
    m = np.max(np.abs(x))
    return x * (peak / m) if m > 0 else x


# -------------------------------------------------------------- envelopes
def env_exp(d, tau, attack=0.0):
    t = tt(d)
    e = np.exp(-t / tau)
    if attack > 0:
        na = min(len(e), n(attack))
        e[:na] *= np.linspace(0, 1, na)
    return e


def env_bell(d, peak=0.5, sharp=2.0):
    t = np.linspace(0, 1, n(d))
    return np.where(t < peak, (t / peak) ** sharp, ((1 - t) / (1 - peak)) ** sharp)


def env_ar(d, attack, release):
    N = n(d)
    e = np.ones(N)
    na, nr = min(N, n(attack)), min(N, n(release))
    e[:na] *= 0.5 - 0.5 * np.cos(np.pi * np.arange(na) / na)
    e[N - nr:] *= 0.5 + 0.5 * np.cos(np.pi * np.arange(nr) / nr)
    return e


def sweep(d, f0, f1, curve=1.0):
    """Exponential pitch sweep f0 -> f1; curve<1 moves fast early, >1 fast late."""
    u = np.linspace(0, 1, n(d)) ** curve
    return f0 * (f1 / f0) ** u


# ------------------------------------------------------------ oscillators
def _blep(p, dt):
    out = np.zeros_like(p)
    a = p < dt
    x = p[a] / dt[a]
    out[a] = x + x - x * x - 1
    b = p > 1 - dt
    x = (p[b] - 1) / dt[b]
    out[b] = x * x + x + x + 1
    return out


def osc(freq, shape="sine", d=None, phase=0.0, duty=0.5):
    """Band-limited (polyBLEP) oscillator. freq may be a scalar (needs d) or an array."""
    if np.isscalar(freq):
        freq = np.full(n(d), float(freq))
    dt = np.clip(freq / SR, 1e-6, 0.45)
    p = (np.cumsum(dt) + phase) % 1.0
    if shape == "sine":
        return np.sin(TAU * p)
    if shape == "tri":
        return 2 * np.abs(2 * p - 1) - 1
    saw = 2 * p - 1 - _blep(p, dt)
    if shape == "saw":
        return saw
    p2 = (p + duty) % 1.0
    saw2 = 2 * p2 - 1 - _blep(p2, dt)
    return saw - saw2  # square / pulse


def fm(freq, ratio=2.0, index=2.0, d=None):
    """Two-operator FM. freq and index may be arrays."""
    if np.isscalar(freq):
        freq = np.full(n(d), float(freq))
    ph_m = TAU * np.cumsum(freq * ratio) / SR
    ph_c = TAU * np.cumsum(freq) / SR
    return np.sin(ph_c + index * np.sin(ph_m))


def noise(rng, d):
    return rng.standard_normal(n(d))


def thump(d, f0, f1, tau, sweep_tau=0.03):
    """Kick-style body: sine whose pitch falls f0 -> f1."""
    t = tt(d)
    ph = TAU * (f1 * t + (f0 - f1) * sweep_tau * (1 - np.exp(-t / sweep_tau)))
    return np.sin(ph) * np.exp(-t / tau)


def click(rng, d=0.003, hp_f=2500):
    x = noise(rng, d) * env_exp(d, d / 4)
    x[0] = 2.0
    return hp(x, hp_f) if len(x) > 30 else x


# ---------------------------------------------------------------- filters
def _sos(kind, f, order):
    f = np.clip(np.asarray(f, float), 15, SR * 0.49)
    return signal.butter(order, f, kind, fs=SR, output="sos")


def lp(x, f, order=2):
    return signal.sosfilt(_sos("low", f, order), x)


def hp(x, f, order=2):
    return signal.sosfilt(_sos("high", f, order), x)


def bp(x, lo, hi, order=2):
    return signal.sosfilt(_sos("band", [lo, hi], order), x)


def svf(x, fc, q=1.0, mode="bp"):
    """Time-varying state variable filter (TPT form). fc may be an array."""
    N = len(x)
    fc = np.broadcast_to(np.asarray(fc, float), (N,))
    g = np.tan(np.pi * np.clip(fc, 20, SR * 0.45) / SR)
    k = 1.0 / q
    a1 = 1.0 / (1.0 + g * (g + k))
    a2 = g * a1
    a3 = g * a2
    xl, a1, a2, a3 = x.tolist(), a1.tolist(), a2.tolist(), a3.tolist()
    lo = [0.0] * N
    band = [0.0] * N
    ic1 = ic2 = 0.0
    for i in range(N):
        v3 = xl[i] - ic2
        v1 = a1[i] * ic1 + a2[i] * v3
        v2 = ic2 + a2[i] * ic1 + a3[i] * v3
        ic1 = 2 * v1 - ic1
        ic2 = 2 * v2 - ic2
        band[i] = v1
        lo[i] = v2
    lo, band = np.array(lo), np.array(band)
    if mode == "lp":
        return lo
    if mode == "bp":
        return band * k if q < 1 else band
    return x - k * band - lo  # hp


# ------------------------------------------------------- shaping / effects
def shape(x, drive=2.0):
    """tanh waveshaper, input normalised first so drive is predictable."""
    return np.tanh(norm(x) * drive) / np.tanh(drive)


def bitcrush(x, hold=4, bits=8):
    idx = (np.arange(len(x)) // hold) * hold
    q = 2 ** (bits - 1)
    return np.round(x[idx] * q) / q


def comb(x, delay_s, fb=0.6, mixw=0.5):
    D = n(delay_s)
    a = np.zeros(D + 1)
    a[0] = 1
    a[D] = -fb
    return x * (1 - mixw) + signal.lfilter([1.0], a, x) * mixw


def echo(x, delay_s, fb=0.45, taps=3, damp=2500):
    layers = [(x, 0, 1.0)]
    cur = x
    for i in range(1, taps + 1):
        cur = lp(cur, damp)
        layers.append((cur, delay_s * i, fb ** i))
    return mix(*layers)


@lru_cache(maxsize=None)
def reverb_ir(rt, damp, size, seed):
    """Schroeder reverb (6 damped combs -> 2 allpasses) rendered to an impulse response."""
    r = np.random.default_rng(seed)
    N = n(rt * 1.4 + 0.05)
    imp = np.zeros(N)
    imp[0] = 1.0
    out = np.zeros(N)
    for ms in (29.7, 37.1, 41.1, 43.7, 31.3, 35.9):
        D = n(ms * size * r.uniform(0.94, 1.06) / 1000)
        g = 10 ** (-3 * D / SR / rt)
        a = np.zeros(D + 2)
        a[0] = 1
        a[1] -= damp
        a[D] -= g * (1 - damp)
        b = np.zeros(D + 2)
        b[D] = 1
        b[D + 1] = -damp
        out += signal.lfilter(b, a, imp)
    for ms, g in ((5.0, 0.7), (1.7, 0.7)):
        D = n(ms * r.uniform(0.9, 1.1) / 1000)
        b = np.zeros(D + 1)
        a = np.zeros(D + 1)
        b[0], b[D] = -g, 1
        a[0], a[D] = 1, -g
        out = signal.lfilter(b, a, out)
    out *= np.exp(-tt(N / SR) * 0.5)
    return out / np.sqrt(np.sum(out ** 2))


def reverb(x, rt=0.4, wet=0.2, damp=0.3, size=1.0, seed=1, tail=True):
    ir = reverb_ir(rt, damp, size, seed)
    w = signal.fftconvolve(x, ir)
    if not tail:
        return x + wet * w[:len(x)]
    return fit(x, len(w)) + wet * w


def reverb_loop(x, rt=1.2, wet=0.3, damp=0.4, size=1.3, seed=1):
    """Reverb for periodic (loop) material: the tail wraps around the loop point."""
    ir = reverb_ir(rt, damp, size, seed)
    L = len(x)
    w = signal.fftconvolve(np.tile(x, 3), ir)[2 * L:3 * L]
    return x + wet * w


# ----------------------------------------------------- designed components
BAR = (1.0, 2.756, 5.404, 8.933, 13.344, 18.64)
PLATE = (1.0, 1.59, 2.14, 2.30, 2.65, 2.92, 3.16, 3.50, 3.60, 4.06, 4.6, 5.3, 6.1, 7.4)


def rand_ratios(rng, count, lo=0.3, hi=0.95):
    return tuple(np.concatenate([[1.0], 1.0 + np.cumsum(rng.uniform(lo, hi, count - 1))]))


def modal(rng, d, f0, ratios, decay, tilt=0.6, drop=0.03, beat=True, dexp=0.6):
    """Struck-metal body: inharmonic decaying partials, each doubled for beating."""
    t = tt(d)
    out = np.zeros(len(t))
    bend = t + drop * 0.012 * (1 - np.exp(-t / 0.012))
    for r in ratios:
        f = f0 * r * (1 + rng.normal(0, 0.004))
        if f > 17000:
            continue
        a = r ** (-tilt) * rng.uniform(0.6, 1.0)
        e = np.exp(-t / (decay * r ** (-dexp) * rng.uniform(0.8, 1.2)))
        out += a * e * np.sin(TAU * f * bend + rng.uniform(0, TAU))
        if beat:
            f2 = f * (1 + rng.uniform(0.004, 0.015))
            out += 0.5 * a * e * np.sin(TAU * f2 * bend + rng.uniform(0, TAU))
    return out


def nburst(rng, d, lo, hi, tau, attack=0.0):
    return bp(noise(rng, d), lo, hi) * env_exp(d, tau, attack)


def whoosh(rng, d, f0, f1, q=1.5, peak=0.45, sharp=2.0, arc=False):
    if arc:  # rise then fall
        f = f0 * (f1 / f0) ** env_bell(d, peak, 1.0)
    else:
        f = sweep(d, f0, f1)
    return svf(noise(rng, d), f, q) * env_bell(d, peak, sharp)


def crackle(rng, d, density=200, lo=1500, hi=12000):
    """Sparse random sparks (per-second density) through a band-pass."""
    N = n(d)
    imp = (rng.random(N) < density / SR) * rng.uniform(-1, 1, N)
    return bp(imp, lo, hi) * 6


def zap(rng, d, f0, f1, rough=0.5, buzz=90.0, sparks=250):
    """Electric arc: jittered saw + FM, mains-rate gating, sparks and hiss. No envelope."""
    f = sweep(d, f0, f1)
    jit = lp(noise(rng, d), 700) * rough * f * 2.0
    car = osc(np.abs(f + jit) + 30, "saw")
    side = fm(f * 0.5, 3.71, 4.0 + 3.0 * lp(noise(rng, d), 40))
    gate = 0.55 + 0.45 * np.sign(osc(buzz * (1 + 0.2 * lp(noise(rng, d), 20)), "sine"))
    x = hp((car * 0.6 + side * 0.4) * gate, 350)
    return x + crackle(rng, d, sparks) * 0.7 + hp(noise(rng, d), 6000) * 0.12


def servo(rng, d, f0, f1, curve=1.0, gear=7.3):
    """Motor whir: saw + pulse + gear whine, ripple AM and a little brush noise."""
    f = sweep(d, f0, f1, curve)
    x = osc(f, "saw") * 0.5 + osc(f * 2.01, "square", duty=0.3) * 0.22 + osc(f * gear, "sine") * 0.18
    ripple = 1 + 0.35 * osc(f * 0.25, "tri")
    x = lp(x * ripple, 4200) + hp(noise(rng, d), 3500) * 0.06 * ripple
    return hp(x, 120)


def steam(rng, d, tau, attack=0.008, f0=7000, f1=2800):
    x = noise(rng, d)
    body = hp(x, 1800) * 0.6 + svf(x, sweep(d, f0, f1), 1.2) * 0.9
    flutter = 1 + 0.25 * lp(noise(rng, d), 35) * 8
    return body * flutter * env_exp(d, tau, attack)


def sparkle(rng, d, lo, hi, density=60, grain=0.02):
    """Granular shimmer: short windowed sine grains at random (non-scale) pitches."""
    N = n(d)
    out = np.zeros(N + n(grain))
    g = n(grain)
    win = np.hanning(g)
    tg = np.arange(g) / SR
    for _ in range(int(density * d)):
        i = rng.integers(0, N)
        f = lo * (hi / lo) ** rng.random()
        out[i:i + g] += win * np.sin(TAU * f * tg) * rng.uniform(0.4, 1.0)
    return out[:N]


def ratchet(rng, d, rate0, rate1, f_res=3200, tick_decay=0.004):
    """Gear/cable clicks: impulse train with sweeping rate exciting a small metal tick."""
    rate = sweep(d, rate0, rate1)
    ph = np.cumsum(rate) / SR
    imp = np.zeros(n(d))
    imp[np.flatnonzero(np.diff(np.floor(ph), prepend=-1) > 0)] = 1
    imp *= rng.uniform(0.7, 1.0, len(imp))
    kern = modal(rng, tick_decay * 8, f_res, BAR[:4], tick_decay, beat=False)
    kern += fit(click(rng, 0.002), len(kern)) * 0.5
    return signal.fftconvolve(imp, kern)[:len(imp)]


def explosion(rng, d, size=1.0):
    """Layered blast: crack, filtered-noise boom with falling cutoff, sub, debris."""
    x = noise(rng, d)
    boom = svf(x, sweep(d, 3500 / size, 110, 0.6), 0.8, "lp") * env_exp(d, d * 0.24, 0.002)
    boom = shape(boom, 3.5)
    sub = thump(d, 95 / size, 34, d * 0.22, 0.08)
    crack = nburst(rng, 0.06, 1500, 12000, 0.012) + fit(click(rng), n(0.06))
    debris = crackle(rng, d, 500, 700, 7000) * env_exp(d, d * 0.3, 0.03)
    return mix((boom, 0, 1.0), (sub, 0, 0.9), (crack, 0, 0.9), (debris, 0.03, 0.45))


def beep(d, f, shp="square", lpf=5000, attack=0.002, release=0.006):
    return lp(osc(f, shp, d=d if np.isscalar(f) else None), lpf) * env_ar(d, attack, release)


def riser(rng, d, f0, f1, q=3.0, power=2.0):
    """Non-musical tension riser: resonant noise sweep + rough saw glide, swelling."""
    f = sweep(d, f0, f1, 1.3)
    a = np.linspace(0, 1, n(d)) ** power
    x = svf(noise(rng, d), f, q) * 1.2
    g = lp(osc(f * 0.25 * (1 + 0.02 * lp(noise(rng, d), 30) * 10), "saw"), 5000) * 0.35
    trem = 1 + 0.3 * osc(sweep(d, 9, 34), "sine")
    return (x + g) * a * trem


def pan(x, p):
    """Equal-power pan, p in [-1, 1]. Returns (N, 2)."""
    th = (p + 1) * np.pi / 4
    return np.stack([x * np.cos(th), x * np.sin(th)], axis=1)


def cplace(buf, x, at_s, gain=1.0):
    """Mix x into buf with wrap-around (for seamless loops). Works for mono or (N,2)."""
    L = len(buf)
    idx = (int(round(at_s * SR)) + np.arange(len(x))) % L
    np.add.at(buf, idx, x * gain)


def loop_xfade(x, loop_len, equal_power=True):
    """Fold the overhang of x (longer than loop_len) into its head -> seamless loop."""
    X = len(x) - loop_len
    u = np.linspace(0, 1, X)
    fi, fo = (np.sin(u * np.pi / 2), np.cos(u * np.pi / 2)) if equal_power else (u, 1 - u)
    out = x[:loop_len].copy()
    if x.ndim == 2:
        fi, fo = fi[:, None], fo[:, None]
    out[:X] = out[:X] * fi + x[loop_len:] * fo
    return out


def periodic_lfo(rng, loop_s, d=None, harmonics=(1, 2, 3, 5), depth=1.0):
    """Smooth random LFO in [-depth, depth], exactly periodic over loop_s, rendered for d seconds."""
    t = tt(d or loop_s)
    y = sum(rng.uniform(0.4, 1.0) * np.sin(TAU * h * t / loop_s + rng.uniform(0, TAU)) for h in harmonics)
    return depth * y / np.max(np.abs(y))
