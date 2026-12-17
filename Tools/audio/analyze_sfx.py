#!/usr/bin/env python3
"""Verify every delivered SFX against docs/AUDIO_CONTRACT.md and print a table.

    python3 Tools/audio/analyze_sfx.py          # table + PASS/FAIL, exit code 1 on failure
    python3 Tools/audio/analyze_sfx.py --md     # markdown table (used for the README)

Checks: file exists, 44.1 kHz, 16-bit PCM, channel count, duration limits, peak level,
RMS, DC offset, clipping, lead-in silence, tail level, spectral centroid, and for loops
the seam (sample step across the loop point and level match either side of it).
"""
import os
import re
import sys
import wave

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SFX_DIR = os.path.join(ROOT, "Assets", "Audio", "Resources", "SFX")
CONTRACT = os.path.join(ROOT, "docs", "AUDIO_CONTRACT.md")

GROUPS = {
    "Hits": "hit_light_1 hit_medium_1 hit_heavy_1 hit_special hit_super",
    "Blocks": "block_light block_heavy armor_absorb",
    "Whiffs": "whiff_light whiff_medium whiff_heavy",
    "Movement": "jump land dash airdash footstep_1 knockdown teleport",
    "Projectiles": "projectile_fire laser_fire arc_fire projectile_hit shockwave turret_place turret_fire "
                   "mine_arm mine_explode drone_deploy drone_shot drone_destroy grapple_fire emp_burst steam_vent",
    "System": "grab throw_slam throw_tech parry parry_whiff super_flash ko explosion wall_splat echo_hit meter_full",
    "UI": "ui_navigate ui_select ui_back ui_error card_hover card_reveal upgrade_pick timer_tick",
    "Stingers": "round_start fight round_win match_win match_lose perfect",
    "Ambience": "amb_scrapyard amb_arena crowd_cheer",
}
LOOPS = ("amb_scrapyard", "amb_arena")
PEAK = {"UI": -6.0, "Ambience": -12.0}


def expand(names):
    out = []
    for nm in names.split():
        out += [nm[:-1] + str(i) for i in (1, 2, 3)] if nm.endswith("_1") else [nm]
    return out


def expected():
    return [(g, nm) for g, names in GROUPS.items() for nm in expand(names)]


def contract_names():
    """Names parsed straight from the contract document, as a cross-check of GROUPS."""
    if not os.path.exists(CONTRACT):
        return None
    names = set()
    for line in open(CONTRACT, encoding="utf-8"):
        m = re.match(r"^(Hits|Blocks|Whiffs|Movement|Projectiles|System|UI|Stingers[^:]*|Ambience[^:]*):(.*)$", line)
        body = m.group(2) if m else (line if line.startswith(" ") else "")
        body = re.sub(r"\([^)]*\)?", " ", body)
        names.update(w for w in re.findall(r"\b[a-z]+(?:_[a-z0-9]+)*\b", body) if "_" in w or w in
                     ("jump", "land", "dash", "airdash", "knockdown", "teleport", "shockwave", "grab", "parry",
                      "ko", "explosion", "fight", "perfect"))
    return set(expand(" ".join(sorted(names))))


def dbfs(v):
    return 20 * np.log10(max(v, 1e-9))


def analyze(group, name):
    path = os.path.join(SFX_DIR, name + ".wav")
    r = dict(group=group, name=name, issues=[])
    if not os.path.exists(path):
        r["issues"].append("MISSING")
        return r
    with wave.open(path, "rb") as w:
        sr, ch, sw, nf = w.getframerate(), w.getnchannels(), w.getsampwidth(), w.getnframes()
        raw = np.frombuffer(w.readframes(nf), dtype="<i2") if sw == 2 else np.zeros(1, dtype="<i2")
    x = raw.astype(np.float64).reshape(-1, ch) / 32768.0
    mono = x.mean(axis=1)
    dur = nf / sr
    peak = dbfs(np.max(np.abs(x)))
    rms = dbfs(np.sqrt(np.mean(x ** 2)))
    dc = float(np.max(np.abs(x.mean(axis=0))))
    clipped = int(np.sum(np.abs(raw.astype(np.int32)) >= 32767))
    env = np.max(np.abs(x), axis=1)
    lead_ms = 1000 * np.argmax(env > 10 ** (-40 / 20) * env.max()) / sr
    atk_ms = 1000 * np.argmax(env >= 0.7 * env.max()) / sr
    spec = np.abs(np.fft.rfft(mono * np.hanning(len(mono)))) ** 2
    freqs = np.fft.rfftfreq(len(mono), 1 / sr)
    centroid = float(np.sum(freqs * spec) / max(np.sum(spec), 1e-12))
    r.update(sr=sr, ch=ch, bits=sw * 8, dur=dur, peak=peak, rms=rms, dc=dc, clipped=clipped,
             lead_ms=lead_ms, atk_ms=atk_ms, centroid=centroid, seam="")
    iss = r["issues"]
    if sr != 44100:
        iss.append(f"sr={sr}")
    if sw != 2:
        iss.append(f"bits={sw * 8}")
    is_loop = name in LOOPS
    if ch != 1 and not is_loop:
        iss.append("not mono")
    target = PEAK.get(group, -1.0)
    if abs(peak - target) > 0.15:
        iss.append(f"peak {peak:.2f} != {target}")
    if clipped:
        iss.append(f"{clipped} clipped samples")
    if dc > 0.003:
        iss.append(f"DC {dc:.4f}")
    if is_loop:
        if not 8.0 <= dur <= 12.0:
            iss.append("loop length outside 8-12 s")
        # seam: the step from the last sample back to the first must look like any other step
        step = np.max(np.abs(x[0] - x[-1]))
        typical = np.percentile(np.abs(np.diff(x, axis=0)), 99.9)
        k = int(0.25 * sr)
        lvl = dbfs(np.sqrt(np.mean(x[:k] ** 2))) - dbfs(np.sqrt(np.mean(x[-k:] ** 2)))
        # slope continuity across the seam (2nd difference) vs. typical
        d2 = np.max(np.abs((x[1] - x[0]) - (x[0] - x[-1])))
        d2typ = np.percentile(np.abs(np.diff(x, 2, axis=0)), 99.9)
        r["seam"] = f"step {step:.4f} (p99.9 {typical:.4f}), level {lvl:+.2f} dB"
        if step > typical or d2 > d2typ * 1.5:
            iss.append("loop seam discontinuity")
        if abs(lvl) > 1.5:
            iss.append("loop level jump at seam")
    else:
        if lead_ms >= 5.0:
            iss.append(f"lead-in {lead_ms:.1f} ms")
        tail = dbfs(np.max(np.abs(x[-32:])))
        if tail > -45:
            iss.append(f"tail not faded ({tail:.0f} dBFS)")
        if group == "Stingers" and dur > 1.5 + 1e-6:
            iss.append("stinger > 1.5 s")
        if name == "crowd_cheer" and abs(dur - 2.0) > 0.05:
            iss.append("cheer not 2 s")
    return r


def weight_checks(res):
    """Light / medium / heavy must be clearly ordered in length, brightness and low-end."""
    by = {r["name"]: r for r in res if "dur" in r}
    out = []
    for fam in ("hit", "whiff"):
        for v in ((1, 2, 3) if fam == "hit" else ("",)):
            sfx = f"_{v}" if v else ""
            l, m, h = (by.get(f"{fam}_{w}{sfx}") for w in ("light", "medium", "heavy"))
            if not (l and m and h):
                continue
            if not (l["dur"] * 1.3 < m["dur"] and m["dur"] * 1.3 < h["dur"]):
                out.append(f"{fam}{sfx}: durations not clearly ordered")
            if not (l["centroid"] > m["centroid"] > h["centroid"]):
                out.append(f"{fam}{sfx}: brightness not ordered light>medium>heavy")
    return out


def main(argv):
    md = "--md" in argv
    res = [analyze(g, nm) for g, nm in expected()]
    if md:
        print("| File | Group | Dur (s) | Ch | Peak dBFS | RMS dBFS | Centroid Hz |")
        print("|---|---|---:|---:|---:|---:|---:|")
        for r in res:
            if "dur" in r:
                print(f"| `{r['name']}.wav` | {r['group']} | {r['dur']:.3f} | {r['ch']} | {r['peak']:.1f} | "
                      f"{r['rms']:.1f} | {r['centroid']:.0f} |")
        return 0
    print(f"{'name':<18}{'sr':>6}{'bit':>4}{'ch':>3}{'dur s':>8}{'peak':>7}{'rms':>7}{'DC':>8}{'clip':>5}"
          f"{'lead ms':>8}{'atk ms':>8}{'centr Hz':>9}  status")
    for r in res:
        if "dur" not in r:
            print(f"{r['name']:<18} MISSING")
            continue
        st = "ok" if not r["issues"] else "FAIL: " + "; ".join(r["issues"])
        print(f"{r['name']:<18}{r['sr']:>6}{r['bits']:>4}{r['ch']:>3}{r['dur']:>8.3f}{r['peak']:>7.2f}{r['rms']:>7.1f}"
              f"{r['dc']:>8.4f}{r['clipped']:>5}{r['lead_ms']:>8.2f}{r['atk_ms']:>8.2f}{r['centroid']:>9.0f}  {st}")
        if r["seam"]:
            print(f"{'':<18}loop seam: {r['seam']}")
    problems = [f"{r['name']}: {i}" for r in res for i in r["issues"]]
    problems += weight_checks(res)
    want = {nm for _, nm in expected()}
    doc = contract_names()
    if doc is not None and doc != want:
        problems.append(f"contract doc/name list mismatch: {sorted(doc ^ want)}")
    have = {f[:-4] for f in os.listdir(SFX_DIR) if f.endswith(".wav")} if os.path.isdir(SFX_DIR) else set()
    if have - want:
        problems.append(f"files not in contract: {sorted(have - want)}")
    total = sum(r.get("dur", 0) for r in res)
    print(f"\n{len(want & have)}/{len(want)} contract files present, total {total:.1f} s")
    if problems:
        print("PROBLEMS:")
        for p in problems:
            print("  -", p)
        return 1
    print("ALL CHECKS PASSED")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
