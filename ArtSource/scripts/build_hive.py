"""HIVE - rounded beekeeper puppet master. Orange / black / amber."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sc_common import *


def egg(part, cx, cy, cz, rx, rz, bands, segs=16, sy=1.0, steps=3):
    """Striped ellipsoid built from lathe bands. bands = [(t0, t1, mat)] with t in -1..1 (bottom..top)."""
    for t0, t1, mat in bands:
        prof = []
        for i in range(steps + 1):
            t = t0 + (t1 - t0) * i / steps
            r = rx * math.sqrt(max(0.0, 1 - t * t))
            prof.append((r, t * rz))
        part.lathe(prof, (cx, cy, cz), segs=segs, mat=mat, scale=(1, sy, 1), sharp=50)


def build():
    m = Model('Hive', '#FF8A00', '#1C1C24', '#FFC93C')

    # ---------------------------------------------------------------- hips (bee abdomen)
    hips = m.part('Hips', (0, 0, 0.84))
    egg(hips, 0, 0.02, 0.90, 0.30, 0.20, [(-1, -0.45, A), (-0.45, 0.2, B), (0.2, 0.9, A)], sy=1.0)
    hips.cyl(0.07, 0.44, (0, 0, 0.80), axis='X', mat=A, segs=10)
    hips.lathe([(0.10, 0.0), (0.07, 0.10), (0.0, 0.26)], (0, 0.22, 0.84), rot=(35, 0, 0), axis='Y', segs=8, mat=A)  # stinger

    # ---------------------------------------------------------------- torso (round striped barrel)
    torso = m.part('Torso', (0, 0, 0.98), hips)
    egg(torso, 0, 0, 1.28, 0.38, 0.36, [(-0.95, -0.55, B), (-0.55, -0.2, A), (-0.2, 0.25, B), (0.25, 0.55, A), (0.55, 0.97, B)])
    # honey gauge on the belly
    torso.cyl(0.13, 0.08, (0, -0.345, 1.30), axis='Y', mat=A, segs=6, rot=(0, 0, 0))
    torso.cyl(0.095, 0.10, (0, -0.35, 1.30), axis='Y', mat=E, segs=6)
    torso.cyl(0.14, 0.06, (0, 0, 1.63), mat=A, segs=12)       # collar
    for sx in (-1, 1):   # smoker puff pipes on the chest sides
        torso.cyl(0.035, 0.12, (sx * 0.20, -0.30, 1.50), axis='Y', mat=A, segs=8, rot=(-20, 0, sx * -20))
    torso.cyl(0.07, 0.86, (0, 0, 1.44), axis='X', mat=A, segs=10)
    m.socket('Socket_Back', (0, 0.70, 1.30), torso)

    # ---------------------------------------------------------------- backpack hive
    hive = m.part('Extra_Hive', (0, 0.30, 1.30), torso)
    hive.box((0.40, 0.14, 0.44), (0, 0.33, 1.30), mat=A, bevel=0.05)
    R = 0.125
    d = R * math.sqrt(3) * 0.98
    cells = [(0, 0, 0.36)] + [(d * math.cos(math.radians(a)), d * math.sin(math.radians(a)), L)
                              for a, L in zip((30, 90, 150, 210, 270, 330), (0.26, 0.30, 0.22, 0.28, 0.20, 0.24))]
    for i, (cx, cz, L) in enumerate(cells):
        y0 = 0.36
        hive.cyl(R, L, (cx, y0 + L / 2, 1.30 + cz), axis='Y', segs=6, bevel=0.02)
        hive.cyl(R * 0.84, 0.02, (cx, y0 + L + 0.002, 1.30 + cz), axis='Y', segs=6, bevel=0, mat=A)
        if i not in (2, 5):
            hive.cyl(R * 0.62, 0.02, (cx, y0 + L + 0.012, 1.30 + cz), axis='Y', segs=6, bevel=0, mat=E)
    hive.rod((0, 0.42, 1.60), (0, 0.50, 1.76), 0.03, mat=A, segs=8)     # smoker chimney
    hive.cyl(0.05, 0.06, (0, 0.51, 1.78), rot=(-25, 0, 0), mat=B, segs=8)

    # ---------------------------------------------------------------- head: dome with brim and one lens
    head = m.part('Head', (0, 0, 1.64), torso)
    head.cyl(0.20, 0.10, (0, 0, 1.69), mat=B, segs=16, bevel=0.02)
    head.dome(0.235, (0, 0, 1.73), segs=16, rings=5, scale=(1, 1, 0.95))
    head.lathe([(0.20, 0.0), (0.42, -0.035), (0.44, -0.015), (0.42, 0.01), (0.20, 0.03)], (0, 0, 1.745), segs=16, mat=A, sharp=50,
               rot=(5, 0, 0))                                              # beekeeper hat brim
    head.cyl(0.125, 0.10, (0, -0.205, 1.80), axis='Y', rot=(-8, 0, 180), mat=A, segs=12, bevel=0.02)
    head.sphere(0.092, (0, -0.25, 1.807), mat=E, segs=12, rings=8, scale=(1, 0.6, 1))
    head.cyl(0.05, 0.035, (0, 0, 1.965), mat=A, segs=8)
    head.sphere(0.035, (0, 0, 1.995), mat=E, segs=8, rings=6)
    for sx in (-1, 1):  # veil clasps
        head.cyl(0.045, 0.04, (sx * 0.215, 0, 1.80), axis='X', mat=A, segs=8)
    m.socket('Socket_Head', (0, 0, 2.0), head)

    # ---------------------------------------------------------------- arms (slim, mitten hands)
    sh = m.part('Shoulder_L', (0.36, 0, 1.44), torso)
    sh.sphere(0.12, (0.42, 0, 1.44), segs=12, rings=8)
    sh.torus(0.09, 0.03, (0.44, 0, 1.38), mat=A, segs=10, rsegs=6)
    m.socket('Socket_Shoulder_L', (0.42, 0, 1.56), sh)

    ua = m.part('UpperArm_L', (0.44, 0, 1.40), sh)
    ua.cyl(0.045, 0.32, (0.44, 0, 1.25), mat=A, segs=8)
    ua.sphere(0.065, (0.44, 0, 1.08), mat=A, segs=10, rings=8)

    fa = m.part('Forearm_L', (0.44, 0, 1.08), ua)
    fa.cyl(0.04, 0.16, (0.44, 0, 1.01), mat=A, segs=8)
    fa.lathe([(0.0, 0.14), (0.06, 0.14), (0.10, 0.07), (0.125, 0.0), (0.11, -0.03), (0.0, -0.03)], (0.44, 0, 0.83), segs=12)  # bell glove cuff
    fa.torus(0.118, 0.022, (0.44, 0, 0.825), mat=A, segs=12, rsegs=6)
    fa.box((0.03, 0.06, 0.07), (0.535, 0, 0.90), mat=E, bevel=0.01, rot=(0, 20, 0))
    m.socket('Socket_Arm_L', (0.55, 0, 0.90), fa)

    hd = m.part('Hand_L', (0.44, 0, 0.80), fa)
    hd.sphere(0.115, (0.44, -0.01, 0.71), scale=(0.85, 1.0, 1.05), segs=12, rings=8)
    hd.sphere(0.05, (0.36, -0.07, 0.73), scale=(1, 1, 1.3), segs=8, rings=6)      # thumb
    hd.box((0.03, 0.10, 0.012), (0.44, -0.075, 0.665), mat=A, bevel=0.004, rot=(-30, 0, 0))
    m.mirror_chain(torso, [sh, ua, fa, hd])

    # ---------------------------------------------------------------- legs (slim, round boots)
    th = m.part('Thigh_L', (0.15, 0, 0.80), hips)
    th.sphere(0.07, (0.16, 0, 0.80), mat=A, segs=10, rings=8)
    th.cyl(0.045, 0.30, (0.16, 0, 0.64), mat=A, segs=8)
    th.sphere(0.065, (0.16, 0, 0.47), segs=10, rings=8)

    shin = m.part('Shin_L', (0.16, 0, 0.47), th)
    shin.cyl(0.04, 0.20, (0.16, 0, 0.38), mat=A, segs=8)
    shin.lathe([(0.0, 0.17), (0.065, 0.17), (0.11, 0.08), (0.135, 0.0), (0.12, -0.03), (0.0, -0.03)], (0.16, 0, 0.17), segs=12)  # bell boot top
    shin.torus(0.128, 0.022, (0.16, 0, 0.165), mat=A, segs=12, rsegs=6)

    ft = m.part('Foot_L', (0.16, 0, 0.13), shin)
    ft.dome(0.135, (0.16, -0.05, 0.03), scale=(1.0, 1.5, 1.0), segs=12, rings=4)
    ft.lathe([(0.145, 0.0), (0.145, 0.035)], (0.16, -0.05, 0), segs=12, scale=(1.0, 1.5, 1), mat=A)
    m.mirror_chain(hips, [th, shin, ft])

    return m.finish(height=1.9)


if __name__ == '__main__':
    build()
