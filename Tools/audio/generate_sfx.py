#!/usr/bin/env python3
"""Generate every SCRAP CIRCUIT sound effect by procedural synthesis.

    python3 Tools/audio/generate_sfx.py            # regenerate everything
    python3 Tools/audio/generate_sfx.py hit parry  # only names containing these substrings

Output: Assets/Audio/Resources/SFX/<name>.wav  (44.1 kHz, 16-bit PCM)
Deterministic: every random stream is seeded from the sound's name.
Sound effects only - no music, no voices. See docs/AUDIO_CONTRACT.md.
"""
import os
import sys

import numpy as np
from scipy.io import wavfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from synth import *  # noqa: E402,F401,F403
from synth import SR, TAU  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT_DIR = os.path.join(ROOT, "Assets", "Audio", "Resources", "SFX")

# category -> peak level in dBFS (contract)
PEAK_DB = {"impact": -1.0, "ui": -6.0, "amb": -12.0}

REGISTRY = []  # (file name, category, kind, function, base name, variation index)


def sfx(name, cat="impact", variations=1, kind="oneshot", max_dur=None):
    def deco(fn):
        for v in range(variations):
            fname = f"{name}_{v + 1}" if variations > 1 else name
            REGISTRY.append(dict(file=fname, cat=cat, kind=kind, fn=fn, base=name, v=v, max_dur=max_dur))
        return fn
    return deco


# ------------------------------------------------------------ mastering
def finalize(x, peak_db, fade_out=0.02, max_dur=None, lead=0.001):
    x = hp(np.concatenate([x, np.zeros(n(0.05))]), 22, 1)  # DC / sub-sonic removal
    x = norm(x)
    above = np.flatnonzero(np.abs(x) > db(-40))
    x = x[max(0, above[0] - n(lead)):]
    loud = np.flatnonzero(np.abs(x) > db(-58))
    x = x[:min(len(x), loud[-1] + n(0.012))]
    if max_dur and len(x) > n(max_dur):
        x = x[:n(max_dur)]
        fade_out = max(fade_out, 0.08)
    fi = min(12, len(x))
    x[:fi] *= np.linspace(0, 1, fi)
    fo = min(len(x) // 2, n(fade_out))
    x[-fo:] *= 0.5 + 0.5 * np.cos(np.pi * np.arange(fo) / fo)
    x -= np.mean(x) * np.hanning(len(x)) * 2 if abs(np.mean(x)) > 1e-4 else 0
    return norm(x, db(peak_db))


def finalize_loop(x, peak_db):
    """Loop-safe mastering: circular (FFT) high-pass so the seam stays intact."""
    X = np.fft.rfft(x, axis=0)
    f = np.fft.rfftfreq(len(x), 1 / SR)
    X[f < 25] = 0
    x = np.fft.irfft(X, len(x), axis=0)
    return norm(x, db(peak_db))


def write_wav(name, x):
    os.makedirs(OUT_DIR, exist_ok=True)
    pcm = np.clip(np.round(x * 32767.0), -32768, 32767).astype("<i2")
    wavfile.write(os.path.join(OUT_DIR, name + ".wav"), SR, pcm)


# ------------------------------------------------------- shared recipes
def metal_hit(base, var, f0, d, decay, th, nz, nm=12, drive=2.0, ring=1.0, tilt=0.6,
              ratios=None, rumble=0.0, room=0.0, detune=0.05):
    """Punchy metallic clank = click transient + crunch noise + modal ring + low thump.

    base rng fixes the 'object' (partial ratios); var rng gives subtle per-take changes.
    th = (f_start, f_end, tau, gain)   nz = (lo, hi, tau, gain)
    """
    ratios = ratios or rand_ratios(base, nm)
    k = 1 + var.uniform(-detune, detune)
    body = modal(var, d, f0 * k, ratios, decay * var.uniform(0.9, 1.1), tilt)
    layers = [
        (body, 0.0, ring),
        (click(var, 0.004), 0.0, 0.9),
        (shape(nburst(var, d, nz[0], nz[1], nz[2] * var.uniform(0.9, 1.1)), 2.5), 0.0, nz[3]),
        (thump(d, th[0] * k, th[1] * k, th[2], th[2] * 0.3), 0.0, th[3]),
    ]
    if rumble:
        layers.append((lp(noise(var, d), 260) * env_exp(d, decay * 1.2, 0.004) * 3, 0.0, rumble))
    x = shape(mix(*layers), drive)
    if room:
        x = reverb(x, 0.25 + room, room * 0.5, 0.45, 0.8, seed=7)
    return x


LIGHT = dict(f0=640, d=0.16, decay=0.032, th=(210, 110, 0.030, 0.30), nz=(2200, 11000, 0.010, 0.85),
             nm=9, drive=1.6, tilt=0.3, ring=1.2)
MEDIUM = dict(f0=395, d=0.30, decay=0.065, th=(165, 68, 0.06, 0.5), nz=(1200, 9000, 0.022, 1.0),
              nm=12, drive=2.2, tilt=0.35, ring=1.2, room=0.08)
HEAVY = dict(f0=205, d=0.50, decay=0.11, th=(125, 44, 0.12, 0.75), nz=(450, 7000, 0.045, 1.1),
             nm=14, drive=3.0, tilt=0.4, ring=1.2, rumble=0.3, room=0.12)


# ================================================================== HITS
@sfx("hit_light", variations=3)
def hit_light(base, var, v):
    return metal_hit(base, var, **LIGHT)


@sfx("hit_medium", variations=3)
def hit_medium(base, var, v):
    return metal_hit(base, var, **MEDIUM)


@sfx("hit_heavy", variations=3)
def hit_heavy(base, var, v):
    x = metal_hit(base, var, **HEAVY)
    crunch = shape(nburst(var, 0.2, 180, 2200, 0.05, 0.002), 3) * 0.35   # sheet-metal buckle
    return shape(mix((x, 0, 1), (crunch, 0.012, 1)), 1.5)


@sfx("hit_special")
def hit_special(base, var, v):
    hit = metal_hit(base, var, **dict(MEDIUM, f0=330, d=0.4, decay=0.09, drive=2.6))
    z = zap(var, 0.34, 3200, 380, 0.5, 110) * env_exp(0.34, 0.10, 0.002)
    ring = modal(var, 0.5, 1650, BAR, 0.16, 0.3) * 0.5
    air = nburst(var, 0.3, 5000, 14000, 0.07)
    x = mix((hit, 0, 1.0), (z, 0.004, 0.55), (ring, 0.0, 0.35), (air, 0.01, 0.25))
    return reverb(shape(x, 1.8), 0.45, 0.14, 0.35, seed=3)


@sfx("hit_super")
def hit_super(base, var, v):
    hit = metal_hit(base, var, **dict(HEAVY, f0=150, d=0.8, decay=0.2, drive=3.5, room=0))
    hit2 = metal_hit(base, var, **dict(MEDIUM, f0=520, d=0.35, room=0))
    boom = explosion(var, 0.9, 1.1)
    z = zap(var, 0.55, 4200, 160, 0.7, 75, 500) * env_exp(0.55, 0.16, 0.002)
    sub = thump(0.9, 140, 30, 0.3, 0.12)
    x = mix((hit, 0, 1.0), (hit2, 0.0, 0.6), (boom, 0.006, 0.7), (z, 0.01, 0.5), (sub, 0, 0.4))
    return reverb(shape(x, 2.4), 0.7, 0.18, 0.4, 1.2, seed=5)


# ================================================================ BLOCKS
@sfx("block_light")
def block_light(base, var, v):
    ting = modal(var, 0.16, 1180, BAR[:5], 0.03, 0.35, drop=0.0)
    tock = thump(0.08, 420, 260, 0.016, 0.01)
    x = mix((ting, 0, 1.0), (click(var, 0.002, 4000), 0, 0.6), (tock, 0, 0.7),
            (nburst(var, 0.05, 3000, 9000, 0.006), 0, 0.3))
    return hp(shape(x, 1.3), 300)


@sfx("block_heavy")
def block_heavy(base, var, v):
    shield = modal(var, 0.34, 520, PLATE[:10], 0.075, 0.4, drop=0.01)
    dong = modal(var, 0.34, 185, BAR[:3], 0.09, 0.8, beat=False)
    x = mix((shield, 0, 1.0), (dong, 0, 0.7), (click(var, 0.003), 0, 0.7),
            (thump(0.2, 170, 80, 0.05), 0, 0.8), (nburst(var, 0.1, 1500, 7000, 0.012), 0, 0.4))
    return reverb(shape(x, 1.8), 0.3, 0.1, 0.5, 0.8, seed=7)


@sfx("armor_absorb")
def armor_absorb(base, var, v):
    d = 0.38
    thud = lp(noise(var, d), 700, 4) * env_exp(d, 0.035, 0.001) * 3
    hull = modal(var, d, 150, PLATE[:6], 0.07, 1.0, drop=0.0)
    wub_f = sweep(d, 260, 95, 0.7)
    wub = lp(osc(wub_f, "saw"), 900) * (0.6 + 0.4 * osc(38, "sine", d=d)) * env_exp(d, 0.11, 0.006)
    hiss = nburst(var, d, 2500, 7000, 0.06, 0.02)
    x = mix((thud, 0, 1.0), (hull, 0, 0.8), (wub, 0.01, 0.7), (hiss, 0.02, 0.12), (thump(d, 110, 55, 0.06), 0, 0.9))
    return shape(x, 1.6)


# ================================================================ WHIFFS
def _whiff(var, d, lo, hi, q, low=0.0):
    a = whoosh(var, d, lo, hi, q, 0.42, 2.2, arc=True)
    b = whoosh(var, d, lo * 1.9, hi * 1.6, q * 2.5, 0.38, 3.0, arc=True) * 0.5   # thin "blade" edge
    layers = [(a, 0, 1.0), (b, 0, 1.0)]
    if low:
        layers.append((lp(noise(var, d), lo, 2) * env_bell(d, 0.45, 2.0) * 2.5, 0, low))
    return mix(*layers)


@sfx("whiff_light")
def whiff_light(base, var, v):
    return _whiff(var, 0.15, 1500, 5200, 1.6)


@sfx("whiff_medium")
def whiff_medium(base, var, v):
    return _whiff(var, 0.22, 850, 3300, 1.8, 0.25)


@sfx("whiff_heavy")
def whiff_heavy(base, var, v):
    return _whiff(var, 0.34, 320, 1700, 2.0, 0.6)


# ============================================================== MOVEMENT
@sfx("jump")
def jump(base, var, v):
    d = 0.22
    whir = servo(var, d, 170, 560, 0.7) * env_bell(d, 0.3, 1.2)
    puff = steam(var, 0.14, 0.035, 0.003, 6000, 2500)
    kick = thump(0.06, 190, 90, 0.02)
    return mix((whir, 0, 0.8), (puff, 0.005, 0.55), (kick, 0, 0.6), (click(var, 0.002), 0, 0.4))


@sfx("land")
def land(base, var, v):
    d = 0.26
    x = mix((thump(d, 135, 52, 0.06), 0, 0.7),
            (modal(var, d, 310, rand_ratios(base, 8), 0.035, 0.4), 0, 0.8),
            (shape(nburst(var, d, 200, 2600, 0.03), 2), 0, 0.7),
            (click(var, 0.003), 0, 0.5),
            (servo(var, 0.12, 320, 150) * env_bell(0.12, 0.2, 1.5), 0.05, 0.22))
    return shape(x, 1.8)


@sfx("dash")
def dash(base, var, v):
    d = 0.3
    jet = shape(svf(noise(var, d), sweep(d, 2600, 300, 0.6), 1.0, "lp") * env_exp(d, 0.08, 0.004), 2.5)
    x = mix((whoosh(var, d, 380, 2800, 2.0, 0.3, 1.6), 0, 1.0), (jet, 0, 0.6),
            (servo(var, 0.16, 420, 900, 0.6) * env_bell(0.16, 0.25, 1.4), 0, 0.3),
            (thump(0.07, 160, 70, 0.025), 0, 0.5))
    return x


@sfx("airdash")
def airdash(base, var, v):
    d = 0.28
    hiss = steam(var, d, 0.07, 0.003, 9000, 4000)
    chirp = fm(sweep(d, 850, 2100, 0.6), 1.5, 1.2) * env_exp(d, 0.05, 0.003)
    x = mix((whoosh(var, d, 1100, 5600, 2.2, 0.28, 1.6), 0, 1.0), (hiss, 0, 0.6), (chirp, 0, 0.22),
            (click(var, 0.002, 5000), 0, 0.3))
    return hp(x, 250)


@sfx("footstep", variations=3)
def footstep(base, var, v):
    d = 0.11
    k = 1 + var.uniform(-0.07, 0.07)
    x = mix((thump(d, 165 * k, 78 * k, 0.025), 0, 0.6),
            (modal(var, d, 820 * k, rand_ratios(base, 7), 0.014, 0.35), 0, 0.75),
            (nburst(var, d, 900, 6000, 0.008), 0, 0.45),
            (click(var, 0.002), 0, 0.4),
            (servo(var, 0.05, 500 * k, 380 * k) * env_bell(0.05, 0.3, 1.5), 0.025, 0.12))
    return shape(x, 1.5)


@sfx("knockdown")
def knockdown(base, var, v):
    body = metal_hit(base, var, **dict(HEAVY, f0=165, d=0.5, decay=0.12, drive=2.6, room=0))
    layers = [(body, 0, 1.0), (nburst(var, 0.2, 1800, 5500, 0.06, 0.03), 0.04, 0.25)]  # scrape
    for at, f, g in ((0.13, 520, 0.5), (0.23, 760, 0.36), (0.31, 610, 0.25), (0.42, 930, 0.15)):  # loose parts rattle
        rat = metal_hit(base, var, **dict(LIGHT, f0=f, d=0.12, detune=0.1))
        layers.append((rat, at + var.uniform(-0.01, 0.01), g))
    return reverb(shape(mix(*layers), 1.5), 0.35, 0.12, 0.5, 0.9, seed=7)


@sfx("teleport")
def teleport(base, var, v):
    up, dn = 0.2, 0.32
    a = fm(sweep(up, 280, 3400, 1.4), 2.41, 3.0) * np.linspace(0, 1, n(up)) ** 2
    a += sparkle(var, up, 2500, 9000, 180, 0.012) * np.linspace(0, 1, n(up)) ** 2 * 0.8
    b = fm(sweep(dn, 3600, 180, 0.5), 1.83, 2.5) * env_exp(dn, 0.07)
    b = bitcrush(b, 3, 6) * 0.7 + sparkle(var, dn, 3000, 11000, 220, 0.015) * env_exp(dn, 0.1) * 0.9
    snap = nburst(var, 0.05, 2000, 14000, 0.008)
    x = mix((a, 0, 0.8), (snap, up, 1.2), (click(var, 0.002), up, 1.0), (b, up, 1.0),
            (thump(0.12, 220, 60, 0.04), up, 0.7))
    return reverb(x, 0.4, 0.18, 0.2, seed=11)


# =========================================================== PROJECTILES
@sfx("projectile_fire")
def projectile_fire(base, var, v):
    d = 0.2
    pew = lp(osc(sweep(d, 1500, 240, 0.55), "square", duty=0.35), 5500) * env_exp(d, 0.06, 0.001)
    pew += fm(sweep(d, 1500, 240, 0.55), 2.0, 1.5) * env_exp(d, 0.04) * 0.5
    x = mix((pew, 0, 1.0), (shape(nburst(var, 0.08, 900, 7000, 0.014), 2), 0, 0.8),
            (thump(0.1, 230, 80, 0.035), 0, 0.8), (click(var, 0.002), 0, 0.5))
    return reverb(shape(x, 1.6), 0.25, 0.1, 0.4, 0.7, seed=3)


@sfx("laser_fire")
def laser_fire(base, var, v):
    d = 0.36
    f = sweep(d, 3400, 420, 0.5)
    beam = fm(f, 1.41, np.linspace(6, 1, n(d))) * 0.7 + osc(f * 1.007, "saw") * 0.4
    beam = comb(beam, 0.0011, 0.72, 0.5) * env_exp(d, 0.11, 0.001)
    sizzle = hp(noise(var, d), 6500) * env_exp(d, 0.06, 0.002) * (0.6 + 0.4 * osc(140, "square", d=d))
    x = mix((beam, 0, 1.0), (sizzle, 0, 0.3), (click(var, 0.002, 5000), 0, 0.5), (thump(0.06, 300, 120, 0.02), 0, 0.4))
    return reverb(hp(shape(x, 1.8), 200), 0.3, 0.12, 0.25, seed=13)


@sfx("arc_fire")
def arc_fire(base, var, v):
    d = 0.5
    e = env_ar(d, 0.003, 0.2) * (0.55 + 0.45 * env_exp(d, 0.12))
    z = zap(var, d, 1100, 330, 0.9, 62, 700) * e
    hum = lp(osc(124, "saw", d=d), 700) * e * 0.4
    snap = nburst(var, 0.04, 2500, 15000, 0.006)
    x = mix((z, 0, 1.0), (hum, 0, 1.0), (snap, 0, 1.0), (click(var, 0.002), 0, 0.8))
    return reverb(shape(x, 2.0), 0.3, 0.1, 0.3, seed=17)


@sfx("projectile_hit")
def projectile_hit(base, var, v):
    z = zap(var, 0.1, 2400, 500, 0.5, 130) * env_exp(0.1, 0.03)
    x = mix((shape(nburst(var, 0.2, 1400, 10000, 0.02), 2.5), 0, 1.0),
            (modal(var, 0.2, 930, rand_ratios(base, 8), 0.03, 0.4), 0, 0.6),
            (z, 0.002, 0.45), (thump(0.1, 200, 80, 0.03), 0, 0.7), (click(var, 0.002), 0, 0.6))
    return reverb(shape(x, 1.6), 0.25, 0.1, 0.4, 0.7, seed=3)


@sfx("shockwave")
def shockwave(base, var, v):
    d = 0.85
    sub = shape(thump(d, 150, 34, 0.22, 0.12), 2.5)
    wave = svf(noise(var, d), sweep(d, 4500, 180, 0.55), 1.4, "lp") * env_exp(d, 0.2, 0.01)
    rumble = lp(noise(var, d), 140, 4) * env_bell(d, 0.25, 1.5) * 4
    crack = nburst(var, 0.05, 1200, 9000, 0.01)
    x = mix((sub, 0, 0.55), (shape(wave, 2), 0, 1.0), (rumble, 0, 0.3), (crack, 0, 0.8),
            (whoosh(var, 0.5, 300, 2400, 1.5, 0.2, 1.5), 0.02, 0.35))
    return reverb(x, 0.6, 0.15, 0.5, 1.2, seed=5)


@sfx("turret_place")
def turret_place(base, var, v):
    clunk = metal_hit(base, var, **dict(MEDIUM, f0=265, d=0.2, decay=0.045, room=0))
    whir = servo(var, 0.2, 280, 640, 0.8) * env_ar(0.2, 0.02, 0.03)
    rat = ratchet(var, 0.16, 28, 40, 3400)
    lock = metal_hit(base, var, **dict(LIGHT, f0=760, d=0.14))
    x = mix((clunk, 0, 1.0), (whir, 0.07, 0.4), (rat, 0.1, 0.35), (lock, 0.31, 0.7))
    return reverb(x, 0.25, 0.08, 0.5, 0.7, seed=7)


@sfx("turret_fire")
def turret_fire(base, var, v):
    pop = shape(nburst(var, 0.12, 700, 8000, 0.012), 4)
    x = mix((pop, 0, 1.0), (thump(0.1, 280, 85, 0.03), 0, 0.9),
            (modal(var, 0.12, 1450, BAR[:4], 0.025, 0.4), 0, 0.35), (click(var, 0.002), 0, 0.7))
    return reverb(shape(x, 2.0), 0.2, 0.08, 0.5, 0.6, seed=3)


@sfx("mine_arm")
def mine_arm(base, var, v):
    tick = modal(var, 0.06, 1300, BAR[:4], 0.012, 0.4) + fit(click(var, 0.002), n(0.06))
    twist = servo(var, 0.09, 600, 780) * env_ar(0.09, 0.01, 0.02)
    b1 = beep(0.045, 1560, "square", 6000) + beep(0.045, 1560 * 2.01, "sine") * 0.3
    b2 = beep(0.075, 2090, "square", 7000) + beep(0.075, 2090 * 2.01, "sine") * 0.3
    x = mix((tick, 0, 1.0), (twist, 0.01, 0.25), (b1, 0.1, 0.55), (b2, 0.19, 0.6))
    return reverb(x, 0.2, 0.06, 0.3, 0.6, seed=13)


@sfx("mine_explode")
def mine_explode(base, var, v):
    boom = explosion(var, 0.9, 0.85)
    layers = [(boom, 0, 1.0), (zap(var, 0.15, 3000, 600, 0.6) * env_exp(0.15, 0.04), 0, 0.3)]
    for i in range(6):  # shrapnel pings
        f = var.uniform(1400, 3400)
        layers.append((modal(var, 0.12, f, BAR[:3], 0.03, 0.4), var.uniform(0.04, 0.4), var.uniform(0.08, 0.2)))
    return reverb(shape(mix(*layers), 2.0), 0.6, 0.16, 0.45, 1.1, seed=5)


def _rotor(var, d, f, chop=0.5):
    blade = 0.5 + 0.5 * osc(f, "tri")
    x = lp(osc(f * 2, "saw") * 0.6 + osc(f * 3.02, "square", duty=0.25) * 0.3, 2600)
    return x * (1 - chop + chop * blade) + bp(noise(var, d), 800, 5000) * blade ** 3 * 0.5


@sfx("drone_deploy")
def drone_deploy(base, var, v):
    d = 0.6
    rot = _rotor(var, d, sweep(d, 28, 135, 0.6)) * env_ar(d, 0.05, 0.22) * np.linspace(0.5, 1, n(d))
    pop = steam(var, 0.1, 0.02, 0.002)
    x = mix((rot, 0.02, 1.0), (pop, 0, 0.7), (metal_hit(base, var, **dict(LIGHT, f0=980, d=0.1)), 0, 0.6),
            (beep(0.04, 2400, "sine"), 0.4, 0.15))
    return hp(x, 90)


@sfx("drone_shot")
def drone_shot(base, var, v):
    d = 0.09
    pew = lp(osc(sweep(d, 2900, 950, 0.6), "square", duty=0.3), 8000) * env_exp(d, 0.025, 0.0005)
    pew += fm(sweep(d, 2900, 950, 0.6), 3.0, 1.0) * env_exp(d, 0.02) * 0.4
    return mix((pew, 0, 1.0), (nburst(var, 0.04, 2500, 12000, 0.006), 0, 0.5), (click(var, 0.002, 5000), 0, 0.4))


@sfx("drone_destroy")
def drone_destroy(base, var, v):
    d = 0.55
    sput = 0.5 + 0.5 * np.sign(osc(sweep(d, 34, 9), "sine"))
    rot = _rotor(var, d, sweep(d, 140, 22, 0.7)) * env_exp(d, 0.22, 0.004) * (0.4 + 0.6 * sput)
    pop = shape(nburst(var, 0.2, 500, 8000, 0.03), 3)
    fizz = zap(var, 0.3, 2600, 300, 0.8, 70, 500) * env_exp(0.3, 0.08)
    x = mix((pop, 0, 1.0), (thump(0.2, 210, 60, 0.06), 0, 0.9), (rot, 0.02, 0.6), (fizz, 0.01, 0.4),
            (crackle(var, 0.45, 60, 1500, 8000) * env_exp(0.45, 0.2), 0.1, 0.5), (click(var), 0, 0.6))
    return reverb(shape(x, 1.8), 0.35, 0.12, 0.45, 0.8, seed=7)


@sfx("grapple_fire")
def grapple_fire(base, var, v):
    d = 0.4
    thunk = mix((thump(0.12, 190, 72, 0.04), 0, 1.0), (shape(nburst(var, 0.08, 1500, 9000, 0.012), 2), 0, 0.7),
                (modal(var, 0.12, 700, rand_ratios(base, 6), 0.03), 0, 0.4), (click(var, 0.002), 0, 0.6))
    zipc = ratchet(var, d, 420, 130, 4200, 0.0025) * env_exp(d, 0.18, 0.01)
    zipc += svf(noise(var, d), sweep(d, 5200, 1800), 6.0) * env_exp(d, 0.14, 0.01) * 0.5
    x = mix((thunk, 0, 1.0), (zipc, 0.015, 0.4), (whoosh(var, 0.25, 900, 4200, 2.0, 0.3), 0.01, 0.35))
    return shape(x, 1.5)


@sfx("emp_burst")
def emp_burst(base, var, v):
    d = 0.85
    sub = shape(thump(d, 210, 30, 0.2, 0.1), 2)
    wash = svf(noise(var, d), sweep(d, 9500, 280, 0.5), 2.0) * env_exp(d, 0.2, 0.004)
    dn = bitcrush(fm(sweep(d, 3200, 70, 0.45), 0.5, 5.0), 5, 5) * env_exp(d, 0.18, 0.002)
    trem = 0.6 + 0.4 * osc(sweep(d, 55, 18), "square")
    arc = zap(var, d, 900, 200, 1.0, 55, 900) * env_exp(d, 0.25, 0.01)
    x = mix((sub, 0, 1.0), (wash * trem, 0, 0.8), (dn * trem, 0, 0.5), (arc, 0.02, 0.4),
            (nburst(var, 0.05, 2000, 15000, 0.008), 0, 1.0))
    return reverb(shape(x, 1.8), 0.6, 0.18, 0.3, 1.1, seed=11)


@sfx("steam_vent")
def steam_vent(base, var, v):
    d = 0.75
    s = steam(var, d, 0.2, 0.012, 8500, 2600)
    whistle = svf(noise(var, d), sweep(d, 5200, 3800), 14.0) * env_exp(d, 0.12, 0.02) * 0.25   # nozzle resonance
    valve = mix((modal(var, 0.06, 900, BAR[:4], 0.015), 0, 1.0), (thump(0.06, 200, 100, 0.02), 0, 0.8))
    return mix((s, 0.008, 1.0), (whistle, 0.008, 1.0), (valve, 0, 0.6), (click(var, 0.002), 0, 0.5))


# ================================================================ SYSTEM
@sfx("grab")
def grab(base, var, v):
    whir = servo(var, 0.09, 560, 250, 0.7) * env_ar(0.09, 0.005, 0.02)
    clamp = metal_hit(base, var, **dict(MEDIUM, f0=480, d=0.18, decay=0.035, room=0, drive=1.8))
    rat = ratchet(var, 0.07, 45, 60, 2800)
    return mix((whir, 0, 0.45), (clamp, 0.07, 1.0), (rat, 0.12, 0.3))


@sfx("throw_slam")
def throw_slam(base, var, v):
    hit = metal_hit(base, var, **dict(HEAVY, f0=175, d=0.6, decay=0.15, drive=3.2, room=0))
    ground = shape(thump(0.7, 100, 31, 0.24, 0.1), 2.5)
    dust = lp(noise(var, 0.6), 1800) * env_exp(0.6, 0.14, 0.02) * 2
    debris = crackle(var, 0.6, 90, 900, 6000) * env_exp(0.6, 0.2, 0.05)
    x = mix((hit, 0, 1.0), (ground, 0, 0.45), (dust, 0.01, 0.4), (debris, 0.06, 0.5))
    return reverb(shape(x, 2.0), 0.5, 0.15, 0.5, 1.1, seed=5)


@sfx("throw_tech")
def throw_tech(base, var, v):
    c1 = modal(var, 0.14, 1320, BAR[:5], 0.03, 0.3) + fit(click(var, 0.002), n(0.14))
    c2 = modal(var, 0.2, 1790, BAR[:5], 0.045, 0.3) + fit(click(var, 0.002), n(0.2))
    air = steam(var, 0.16, 0.035, 0.003, 7000, 3000)
    x = mix((c1, 0, 0.9), (c2, 0.05, 1.0), (air, 0.05, 0.5), (whoosh(var, 0.2, 800, 3600, 1.8, 0.3), 0.04, 0.4),
            (thump(0.08, 260, 120, 0.02), 0, 0.5))
    return hp(shape(x, 1.4), 200)


@sfx("parry")
def parry(base, var, v):
    d = 0.5
    ting = modal(var, d, 2140, BAR, 0.24, 0.25, drop=0.0)
    ting2 = modal(var, d, 3270, BAR[:4], 0.12, 0.3, drop=0.0)
    spark = zap(var, 0.04, 6000, 2600, 0.3, 300, 900) * env_exp(0.04, 0.012)
    glint = nburst(var, 0.15, 7000, 16000, 0.035)
    x = mix((ting, 0, 1.0), (ting2, 0, 0.5), (spark, 0, 0.5), (glint, 0, 0.4), (click(var, 0.002, 4000), 0, 1.0),
            (thump(0.08, 500, 220, 0.015), 0, 0.5))
    return reverb(hp(shape(x, 1.3), 350), 0.5, 0.2, 0.15, seed=13)


@sfx("parry_whiff")
def parry_whiff(base, var, v):
    d = 0.24
    f = sweep(d, 310, 105, 0.7)
    buzz = lp(osc(f, "saw") + osc(f * 1.51, "square") * 0.4, 1300) * (0.5 + 0.5 * np.sign(osc(44, "sine", d=d)))
    x = mix((buzz * env_exp(d, 0.09, 0.004), 0, 1.0), (lp(noise(var, d), 900) * env_exp(d, 0.05, 0.01) * 2, 0, 0.5),
            (thump(0.08, 180, 90, 0.025), 0, 0.5))
    return shape(x, 1.6)


@sfx("super_flash")
def super_flash(base, var, v):
    up = 0.5
    r = riser(var, up, 350, 7500, 4.0, 2.5)
    charge = fm(sweep(up, 90, 1300, 1.5), 2.0, np.linspace(1, 6, n(up))) * np.linspace(0, 1, n(up)) ** 2
    flash = nburst(var, 0.4, 3500, 16000, 0.09)
    shim = modal(var, 0.55, 2550, BAR, 0.2, 0.25, drop=0.0)
    boom = shape(thump(0.5, 130, 38, 0.16, 0.08), 2)
    z = zap(var, 0.3, 5000, 900, 0.5, 120, 600) * env_exp(0.3, 0.09)
    x = mix((r, 0, 0.7), (charge, 0, 0.35), (flash, up, 0.8), (shim, up, 0.6), (boom, up, 1.0), (z, up, 0.4),
            (click(var, 0.003), up, 1.2))
    return reverb(shape(x, 1.6), 0.6, 0.2, 0.2, 1.1, seed=11)


@sfx("ko")
def ko(base, var, v):
    slam = metal_hit(base, var, **dict(HEAVY, f0=140, d=0.9, decay=0.24, drive=3.5, room=0))
    boom = explosion(var, 1.3, 1.3)
    d = 1.1
    sput = 0.45 + 0.55 * np.sign(osc(sweep(d, 48, 7), "sine"))
    pdown = lp(osc(sweep(d, 820, 38, 0.6), "saw"), 2400) * sput * env_exp(d, 0.45, 0.01)   # power failing
    z = zap(var, 0.7, 2500, 150, 0.9, 60, 600) * env_exp(0.7, 0.22)
    sub = shape(thump(1.3, 85, 27, 0.42, 0.2), 2)
    x = mix((slam, 0, 1.0), (boom, 0.005, 0.85), (pdown, 0.05, 0.35), (z, 0.02, 0.35), (sub, 0, 0.4))
    return reverb(shape(x, 2.4), 0.9, 0.2, 0.45, 1.3, seed=5)


@sfx("explosion")
def explosion_sfx(base, var, v):
    x = mix((explosion(var, 1.0, 1.0), 0, 1.0), (modal(var, 0.4, 240, rand_ratios(base, 10), 0.1), 0, 0.3))
    return reverb(shape(x, 2.2), 0.7, 0.18, 0.45, 1.2, seed=5)


@sfx("wall_splat")
def wall_splat(base, var, v):
    d = 0.5
    slap = shape(nburst(var, 0.2, 280, 4500, 0.028), 3.5)
    plate = modal(var, d, 182, PLATE, 0.13, 0.5)
    rattle = plate * (0.55 + 0.45 * np.sign(osc(sweep(d, 85, 60), "sine")))   # sheet-metal buzz
    x = mix((slap, 0, 1.0), (rattle, 0, 0.8), (thump(0.3, 135, 46, 0.09), 0, 1.1), (click(var, 0.003), 0, 0.7),
            (crackle(var, 0.35, 70, 1200, 7000) * env_exp(0.35, 0.12), 0.06, 0.4))
    return reverb(shape(x, 2.2), 0.3, 0.12, 0.5, 0.8, seed=7)


@sfx("echo_hit")
def echo_hit(base, var, v):
    hit = metal_hit(base, var, **dict(MEDIUM, f0=450, d=0.25, decay=0.055, room=0))
    hit = mix((hit, 0, 1.0), (fm(sweep(0.2, 1900, 700), 1.5, 2.0) * env_exp(0.2, 0.04), 0, 0.25))
    layers = [(hit, 0, 1.0)]
    cur = hit
    for i, g in enumerate((0.5, 0.27, 0.13), 1):   # ghost repeats: darker, slightly lower each time
        idx = np.arange(0, len(cur) - 1, 1 / 0.94)
        cur = lp(np.interp(idx, np.arange(len(cur)), cur), 5200 / i)
        layers.append((cur, 0.105 * i, g))
    return reverb(mix(*layers), 0.4, 0.14, 0.3, seed=13)


@sfx("meter_full")
def meter_full(base, var, v):
    up = 0.3
    f = sweep(up, 320, 1900, 1.4)
    charge = (fm(f, 1.5, 2.5) * 0.6 + lp(osc(f * 0.5, "saw"), 4000) * 0.4)
    charge *= np.linspace(0.15, 1, n(up)) * (0.6 + 0.4 * osc(sweep(up, 14, 60), "sine"))
    ding = modal(var, 0.35, 1830, BAR, 0.14, 0.3, drop=0.0)
    z = zap(var, 0.12, 5200, 1800, 0.4, 180, 700) * env_exp(0.12, 0.035)
    x = mix((charge, 0, 0.6), (ding, up, 1.0), (z, up, 0.4), (click(var, 0.002, 4000), up, 0.8),
            (sparkle(var, 0.3, 3500, 11000, 150, 0.014) * env_exp(0.3, 0.1), up, 0.5),
            (thump(0.1, 300, 120, 0.03), up, 0.5))
    return reverb(shape(x, 1.4), 0.4, 0.16, 0.2, seed=13)


# ==================================================================== UI
@sfx("ui_navigate", "ui")
def ui_navigate(base, var, v):
    d = 0.045
    blip = beep(d, sweep(d, 1320, 1180), "square", 5500, 0.001, 0.02)
    tick = modal(var, d, 2900, BAR[:3], 0.006, 0.4, beat=False)
    return mix((blip, 0, 0.8), (tick, 0, 0.5), (click(var, 0.0015, 5000), 0, 0.4))


@sfx("ui_select", "ui")
def ui_select(base, var, v):
    d = 0.1
    f = sweep(d, 880, 1850, 0.6)
    chirp = (lp(osc(f, "square", duty=0.4), 6000) * 0.6 + fm(f, 2.0, 1.0) * 0.5) * env_ar(d, 0.002, 0.04)
    ping = modal(var, 0.12, 2450, BAR[:4], 0.04, 0.3, drop=0.0)
    return mix((chirp, 0, 0.8), (ping, 0.06, 0.6), (click(var, 0.002, 4000), 0, 0.6), (thump(0.04, 400, 200, 0.01), 0, 0.4))


@sfx("ui_back", "ui")
def ui_back(base, var, v):
    d = 0.1
    f = sweep(d, 1150, 480, 0.7)
    chirp = (lp(osc(f, "square", duty=0.4), 4500) * 0.6 + fm(f, 2.0, 0.8) * 0.5) * env_ar(d, 0.002, 0.05)
    return mix((chirp, 0, 0.8), (thump(0.08, 260, 110, 0.025), 0.03, 0.6), (click(var, 0.002, 3000), 0, 0.4))


@sfx("ui_error", "ui")
def ui_error(base, var, v):
    def bz(d):
        x = osc(158, "saw", d=d) + osc(163, "square", d=d, duty=0.3) * 0.7 + osc(79, "square", d=d) * 0.4
        return shape(lp(x, 1900), 2.0) * env_ar(d, 0.003, 0.012)
    return mix((bz(0.07), 0, 1.0), (bz(0.1), 0.105, 1.0), (click(var, 0.002, 2000), 0, 0.3), (click(var, 0.002, 2000), 0.105, 0.3))


@sfx("card_hover", "ui")
def card_hover(base, var, v):
    d = 0.05
    tick = nburst(var, d, 3000, 9000, 0.004)
    tone = osc(sweep(d, 2200, 2700), "sine") * env_ar(d, 0.003, 0.03)
    return mix((tick, 0, 1.0), (tone, 0.003, 0.5), (modal(var, d, 4100, BAR[:2], 0.008, beat=False), 0, 0.3))


@sfx("card_reveal", "ui")
def card_reveal(base, var, v):
    wh = whoosh(var, 0.2, 700, 5200, 2.0, 0.7, 1.6)
    snap = nburst(var, 0.04, 1800, 10000, 0.006) + fit(click(var, 0.002), n(0.04))
    shim = sparkle(var, 0.3, 3000, 10000, 170, 0.016) * env_exp(0.3, 0.09)
    ping = modal(var, 0.3, 1930, BAR[:5], 0.1, 0.3, drop=0.0)
    x = mix((wh, 0, 1.3), (snap, 0.17, 1.0), (shim, 0.17, 0.8), (ping, 0.17, 0.8), (thump(0.06, 240, 110, 0.02), 0.17, 0.5))
    return reverb(x, 0.35, 0.14, 0.2, seed=13)


@sfx("upgrade_pick", "ui")
def upgrade_pick(base, var, v):
    rat = ratchet(var, 0.12, 30, 50, 3000)
    whir = servo(var, 0.2, 300, 920, 0.8) * env_ar(0.2, 0.01, 0.03)
    lock = metal_hit(base, var, **dict(LIGHT, f0=900, d=0.16, decay=0.04))
    f = sweep(0.22, 520, 2100, 1.3)
    pw = fm(f, 1.5, 2.0) * np.linspace(0.2, 1, n(0.22)) * env_ar(0.22, 0.01, 0.05)
    shim = sparkle(var, 0.25, 3500, 10000, 160, 0.015) * env_exp(0.25, 0.08)
    x = mix((rat, 0, 0.4), (whir, 0.03, 0.4), (pw, 0.05, 0.35), (lock, 0.25, 1.0), (shim, 0.26, 0.45))
    return reverb(x, 0.35, 0.12, 0.25, seed=13)


@sfx("timer_tick", "ui")
def timer_tick(base, var, v):
    d = 0.06
    tick = modal(var, d, 1950, BAR[:4], 0.011, 0.35, drop=0.0, beat=False)
    tock = osc(410, "sine", d=d) * env_exp(d, 0.008)
    return mix((tick, 0, 1.0), (tock, 0, 0.7), (click(var, 0.0015, 3500), 0, 0.6))


# ============================================================== STINGERS
# Non-musical: slams, risers, steam, sparks. All capped at 1.5 s.
@sfx("round_start", max_dur=1.5)
def round_start(base, var, v):
    up = 0.62
    r = riser(var, up, 260, 5200, 3.0, 2.2)
    whir = servo(var, up, 90, 520, 1.4) * np.linspace(0, 1, n(up)) ** 1.5
    slam = metal_hit(base, var, **dict(HEAVY, f0=230, d=0.55, decay=0.14, room=0))
    lock = metal_hit(base, var, **dict(LIGHT, f0=1150, d=0.2, decay=0.06))
    hiss = steam(var, 0.5, 0.13, 0.01)
    x = mix((r, 0, 0.6), (whir, 0, 0.3), (slam, up, 1.0), (lock, up, 0.4), (hiss, up + 0.03, 0.3))
    return reverb(shape(x, 1.6), 0.45, 0.14, 0.4, seed=5)


@sfx("fight", max_dur=1.5)
def fight(base, var, v):
    s1 = metal_hit(base, var, **dict(HEAVY, f0=172, d=0.6, decay=0.15, drive=3.4, room=0))
    s2 = metal_hit(base, var, **dict(HEAVY, f0=262, d=0.6, decay=0.17, drive=3.0, room=0))
    z = zap(var, 0.35, 3800, 500, 0.6, 100, 600) * env_exp(0.35, 0.1)
    sub = shape(thump(0.6, 120, 36, 0.2, 0.08), 2)
    x = mix((s1, 0, 0.9), (s2, 0.085, 1.0), (z, 0.09, 0.45), (sub, 0.085, 0.4),
            (nburst(var, 0.3, 4000, 15000, 0.07), 0.085, 0.3))
    return reverb(shape(x, 2.2), 0.6, 0.18, 0.4, 1.1, seed=5)


@sfx("round_win", max_dur=1.5)
def round_win(base, var, v):
    slam = metal_hit(base, var, **dict(HEAVY, f0=222, d=0.6, decay=0.16, room=0))
    ring = modal(var, 1.1, 1310, BAR, 0.42, 0.3, drop=0.0)
    hiss = steam(var, 0.9, 0.25, 0.03)
    shim = sparkle(var, 0.9, 2500, 11000, 140, 0.018) * env_bell(0.9, 0.25, 1.5)
    x = mix((slam, 0, 1.0), (ring, 0, 0.35), (hiss, 0.04, 0.22), (shim, 0.03, 0.3),
            (zap(var, 0.2, 4500, 1500, 0.4, 150) * env_exp(0.2, 0.06), 0.0, 0.25))
    return reverb(shape(x, 1.5), 0.6, 0.18, 0.3, 1.1, seed=11)


@sfx("match_win", max_dur=1.5)
def match_win(base, var, v):
    up = 0.42
    r = riser(var, up, 300, 8000, 3.5, 2.5)
    slam = metal_hit(base, var, **dict(HEAVY, f0=190, d=0.7, decay=0.18, drive=3.3, room=0))
    boom = explosion(var, 0.9, 1.0)
    ring = modal(var, 0.9, 1480, BAR, 0.35, 0.3, drop=0.0)
    layers = [(r, 0, 0.6), (slam, up, 1.0), (boom, up, 0.6), (ring, up, 0.3)]
    for i in range(9):   # firework-style spark pops (noise, unpitched)
        at = up + 0.12 + 0.085 * i + var.uniform(-0.02, 0.02)
        pop = nburst(var, 0.12, var.uniform(2500, 5000), 14000, 0.02) + crackle(var, 0.12, 900) * env_exp(0.12, 0.04) * 0.5
        layers.append((pop, at, 0.32 * (1 - i / 12)))
    return reverb(shape(mix(*layers), 1.9), 0.7, 0.2, 0.35, 1.2, seed=5)


@sfx("match_lose", max_dur=1.5)
def match_lose(base, var, v):
    d = 1.0
    sput = 0.4 + 0.6 * np.sign(osc(sweep(d, 42, 5, 0.8), "sine"))
    pdown = lp(osc(sweep(d, 520, 34, 0.75), "saw") + osc(sweep(d, 262, 17, 0.75), "square") * 0.5, 2200)
    pdown *= sput * env_ar(d, 0.01, 0.3)
    whir = servo(var, d, 700, 60, 0.8) * env_ar(d, 0.02, 0.4)
    thud = metal_hit(base, var, **dict(HEAVY, f0=130, d=0.5, decay=0.1, drive=2.4, room=0, tilt=0.9))
    x = mix((pdown, 0, 0.8), (whir, 0, 0.3), (thud, 0.86, 1.0),
            (crackle(var, 1.0, 40, 800, 5000) * env_ar(1.0, 0.2, 0.3), 0.1, 0.4),
            (steam(var, 0.4, 0.12, 0.02, 4000, 1500), 0.9, 0.25),
            (metal_hit(base, var, **dict(LIGHT, f0=420, d=0.12)), 0, 0.5))
    return reverb(shape(lp(x, 7000), 1.6), 0.5, 0.15, 0.55, seed=7)


@sfx("perfect", max_dur=1.5)
def perfect(base, var, v):
    hitp = 0.62
    ting = modal(var, 0.6, 2420, BAR, 0.2, 0.25, drop=0.0)
    r = riser(var, hitp - 0.08, 900, 9000, 5.0, 2.0)
    shim = sparkle(var, hitp, 3000, 12000, 200, 0.014) * np.linspace(0.1, 1, n(hitp)) ** 2
    slam = metal_hit(base, var, **dict(HEAVY, f0=250, d=0.6, decay=0.15, room=0))
    ring = modal(var, 0.8, 1760, BAR, 0.3, 0.25, drop=0.0)
    z = zap(var, 0.25, 6000, 1200, 0.4, 160, 800) * env_exp(0.25, 0.07)
    x = mix((ting, 0, 0.6), (click(var, 0.002, 4000), 0, 0.6), (r, 0.08, 0.45), (shim, 0, 0.3),
            (slam, hitp, 1.0), (ring, hitp, 0.45), (z, hitp, 0.35),
            (nburst(var, 0.3, 6000, 16000, 0.08), hitp, 0.35))
    return reverb(shape(x, 1.6), 0.6, 0.2, 0.2, 1.1, seed=11)


# ============================================================== AMBIENCE
LOOP_S = 10.0
XF_S = 1.5


def _clap(var):
    d = 0.03
    x = nburst(var, d, var.uniform(900, 1500), var.uniform(2600, 4200), var.uniform(0.004, 0.009))
    return x + fit(nburst(var, 0.012, 1500, 5000, 0.002), n(d)) * 0.6   # double-slap smear


def _robot_beep(var):
    kind = var.integers(0, 3)
    d = var.uniform(0.04, 0.16)
    f = var.uniform(500, 2600)            # continuous random pitch: never lands on a scale
    if kind == 0:
        return beep(d, f, "square", 4500)
    if kind == 1:
        return beep(d, sweep(d, f, f * var.uniform(0.6, 1.7)), "sine", 6000)
    b = beep(d, f, "square", 4000)
    return b * (0.5 + 0.5 * np.sign(osc(var.uniform(25, 50), "sine", d=d)))    # stuttered chatter


@sfx("amb_scrapyard", "amb", kind="loop")
def amb_scrapyard(base, var, v):
    L, d = n(LOOP_S), LOOP_S + XF_S
    chans = []
    for c in range(2):   # decorrelated wind beds per channel
        nz = noise(var, d)
        gust = periodic_lfo(var, LOOP_S, d, (1, 2, 3, 5, 8))
        wind = svf(nz, 430 * 2 ** (0.7 * gust), 1.1) * (0.6 + 0.35 * gust)
        whistle = svf(nz, 1500 * 2 ** (0.35 * periodic_lfo(var, LOOP_S, d, (2, 3, 7))), 9.0)
        whistle *= np.clip(periodic_lfo(var, LOOP_S, d, (1, 3, 4)), 0, 1) ** 2 * 0.1
        rumble = lp(noise(var, d), 110, 4) * 2.2
        air = hp(noise(var, d), 5000) * 0.012
        chans.append(loop_xfade(wind + whistle + rumble + air, L))
    bed = np.stack(chans, axis=1)
    ev = np.zeros((L, 2))
    for i in range(7):   # distant clanks, irregular spacing
        hit = metal_hit(base, var, **dict(MEDIUM, f0=var.uniform(180, 700), d=0.5, decay=var.uniform(0.06, 0.2), room=0))
        hit = lp(hit, var.uniform(1200, 2600))
        cplace(ev, pan(hit, var.uniform(-0.8, 0.8)), (i + var.uniform(0.1, 0.9)) * LOOP_S / 7, var.uniform(0.05, 0.14))
    for i in range(2):   # slow metal groan / creak
        dg = var.uniform(0.9, 1.4)
        fg = var.uniform(70, 110) * (1 + 0.08 * lp(noise(var, dg), 6) * 10)
        groan = bp(osc(np.abs(fg), "saw"), 180, 900) * env_bell(dg, 0.5, 2.0)
        cplace(ev, pan(groan, var.uniform(-0.6, 0.6)), var.uniform(0, LOOP_S), 0.05)
    for i in range(3):   # faint loose-sheet rattle
        dr = 0.4
        rat = ratchet(var, dr, var.uniform(14, 22), var.uniform(8, 12), var.uniform(900, 1600), 0.01) * env_bell(dr, 0.3)
        cplace(ev, pan(lp(rat, 2500), var.uniform(-0.9, 0.9)), var.uniform(0, LOOP_S), 0.03)
    ev = np.stack([reverb_loop(ev[:, c], 1.8, 0.6, 0.5, 1.6, seed=21 + c) for c in range(2)], axis=1)
    return bed * 0.5 + ev


@sfx("amb_arena", "amb", kind="loop")
def amb_arena(base, var, v):
    L, d = n(LOOP_S), LOOP_S + XF_S
    chans = []
    for c in range(2):
        murmur = np.zeros(n(d))
        for lo, hi, g in ((180, 420, 1.0), (380, 800, 0.9), (750, 1500, 0.55), (1400, 2800, 0.28), (2600, 5200, 0.1)):
            # crowd bed from band noise; each band swells independently (no formants, no voices)
            am = 0.7 + 0.3 * periodic_lfo(var, LOOP_S, d, tuple(var.integers(3, 40, 6)))
            murmur += bp(noise(var, d), lo, hi) * am * g
        hall = lp(noise(var, d), 120, 4) * 1.6
        t = tt(d)
        hum = (np.sin(TAU * 100 * t) + 0.4 * np.sin(TAU * 200 * t + 1) + 0.2 * np.sin(TAU * 300 * t + 2)) * 0.02
        chans.append(loop_xfade(murmur + hall, L) + hum[:L])
    bed = np.stack(chans, axis=1)
    ev = np.zeros((L, 2))
    for i in range(150):   # scattered claps
        cplace(ev, pan(_clap(var), var.uniform(-1, 1)), var.uniform(0, LOOP_S), var.uniform(0.02, 0.09))
    for i in range(26):    # robot spectator chatter: sparse, random time and pitch
        cplace(ev, pan(_robot_beep(var), var.uniform(-0.9, 0.9)), var.uniform(0, LOOP_S), var.uniform(0.012, 0.04))
    for i in range(4):     # servo fidgets in the stands
        ds = var.uniform(0.15, 0.3)
        f0 = var.uniform(200, 500)
        sv = servo(var, ds, f0, f0 * var.uniform(0.6, 1.6)) * env_bell(ds, 0.4, 1.5)
        cplace(ev, pan(sv, var.uniform(-0.9, 0.9)), var.uniform(0, LOOP_S), 0.02)
    ev = np.stack([reverb_loop(ev[:, c], 1.4, 0.8, 0.45, 1.5, seed=31 + c) for c in range(2)], axis=1)
    return bed * 0.42 + ev


@sfx("crowd_cheer", "amb", kind="fixed")
def crowd_cheer(base, var, v):
    d = 2.0
    N = n(d)
    swell = 0.2 + 0.8 * env_bell(d, 0.2, 1.3) ** 0.8
    roar = np.zeros(N)
    for lo, hi, g in ((300, 700, 0.8), (650, 1500, 1.0), (1400, 3200, 0.7), (3000, 7000, 0.3)):
        roar += bp(noise(var, d), lo, hi) * (0.7 + 0.3 * lp(noise(var, d), 9) * 6) * g
    ev = np.zeros(N + n(0.3))
    t_pick = np.cumsum(swell) / np.sum(swell)
    for i in range(520):   # applause: clap density follows the swell
        at = np.searchsorted(t_pick, var.random()) / SR
        c = _clap(var)
        i0 = int(at * SR)
        ev[i0:i0 + len(c)] += c * var.uniform(0.3, 1.0)
    for i in range(22):    # excited robot beeps and chirps
        at = np.searchsorted(t_pick, var.random()) / SR * 0.85
        b = _robot_beep(var)
        i0 = int(at * SR)
        ev[i0:i0 + len(b)] += b * var.uniform(0.25, 0.6)
    x = roar * swell * 0.55 + ev[:N] * 0.5
    x = reverb(x, 0.9, 0.25, 0.4, 1.4, seed=31, tail=False)
    x = shape(x, 2.0)      # dense: this plays at -12 dBFS, keep the crest factor low
    return x * env_ar(d, 0.004, 0.55)


# ================================================================== main
def render(entry):
    base = rng_for(entry["base"])                 # shared by all variations (same "object")
    var = rng_for(entry["file"], salt=0xA11CE)    # per-file stream
    x = entry["fn"](base, var, entry["v"])
    peak = PEAK_DB[entry["cat"]]
    if entry["kind"] == "loop":
        return finalize_loop(x, peak)
    if entry["kind"] == "fixed":
        return norm(hp(x, 25, 1) * env_ar(len(x) / SR, 0.002, 0.05), db(peak))
    return finalize(x, peak, max_dur=entry["max_dur"])


def main(argv):
    todo = [e for e in REGISTRY if not argv or any(a in e["file"] for a in argv)]
    for e in todo:
        x = render(e)
        write_wav(e["file"], x)
        print(f"{e['file']:<18} {len(x) / SR:6.3f} s  {'stereo' if x.ndim == 2 else 'mono'}")
    print(f"wrote {len(todo)} files to {os.path.relpath(OUT_DIR, ROOT)}")


if __name__ == "__main__":
    main(sys.argv[1:])
