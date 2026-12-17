"""SIGNAL - tall thin radio-tower zoner. White / magenta / hot pink."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sc_common import *


def build():
    m = Model('Signal', '#F1F1F6', '#B5179E', '#FF4DB8')

    # ---------------------------------------------------------------- hips
    hips = m.part('Hips', (0, 0, 1.08))
    hips.cyl(0.15, 0.16, (0, 0, 1.08), r2=0.12, segs=8, bevel=0.03, scale=(1.15, 0.85, 1))
    hips.cyl(0.07, 0.40, (0, 0, 1.06), axis='X', mat=A, segs=10)
    hips.poly([(-0.10, 1.12), (0.10, 1.12), (0.0, 0.93)], 0.06, plane='XZ', loc=(0, -0.11, 0), mat=A, bevel=0.015)

    # ---------------------------------------------------------------- torso (slim tower)
    torso = m.part('Torso', (0, 0, 1.17), hips)
    torso.cyl(0.075, 0.12, (0, 0, 1.19), mat=A, segs=10)
    torso.torus(0.085, 0.025, (0, 0, 1.19), mat=E, segs=10, rsegs=6)
    torso.box((0.22, 0.20, 0.44), (0, 0, 1.45), top=(1.75, 1.35), off=(0, -0.02), bevel=0.05)
    torso.box((0.44, 0.30, 0.07), (0, -0.02, 1.685), top=(0.7, 0.75), bevel=0.025, mat=A)
    # chest radio panel
    torso.box((0.20, 0.05, 0.26), (0, -0.135, 1.48), rot=(-5, 0, 0), top=(1.35, 1), mat=A, bevel=0.02)
    for i, z in enumerate((1.40, 1.48, 1.56)):
        torso.cyl(0.028, 0.04, (-0.05 + 0.0, -0.165 - i * 0.007, z), axis='Y', mat=E, segs=8, bevel=0.006)
        torso.box((0.07, 0.025, 0.02), (0.06, -0.165 - i * 0.007, z), mat=B, bevel=0.005)
    # shoulder bar
    torso.cyl(0.055, 0.62, (0, 0, 1.60), axis='X', mat=A, segs=10)
    # antenna spine: fins down the back
    for i in range(4):
        z = 1.30 + i * 0.105
        torso.poly([(0.10, z - 0.03), (0.26 + i * 0.02, z + 0.05), (0.10, z + 0.03)], 0.035, mat=A, bevel=0.01)
        torso.sphere(0.022, (0, 0.265 + i * 0.02, z + 0.05), mat=E, segs=8, rings=6)
    m.socket('Socket_Back', (0, 0.16, 1.50), torso)

    mast = m.part('Extra_Antenna', (0, 0.14, 1.66), torso)
    mast.cyl(0.05, 0.08, (0, 0.14, 1.68), mat=A, segs=8)
    mast.rod((0, 0.14, 1.68), (0, 0.24, 2.30), 0.018, r2=0.010, mat=B, segs=8)
    for t, w in ((0.35, 0.26), (0.55, 0.20), (0.75, 0.14)):
        y, z = 0.14 + 0.10 * t, 1.68 + 0.62 * t
        mast.rod((-w / 2, y, z), (w / 2, y, z), 0.011, mat=A, segs=6)
    mast.sphere(0.035, (0, 0.24, 2.30), mat=E, segs=10, rings=6)

    # ---------------------------------------------------------------- head: satellite dish
    head = m.part('Head', (0, -0.02, 1.71), torso)
    head.cyl(0.04, 0.12, (0, -0.02, 1.76), mat=A, segs=8)
    head.sphere(0.075, (0, -0.02, 1.84), mat=B, segs=12, rings=8)                       # gimbal
    head.cyl(0.05, 0.22, (0, -0.02, 1.84), axis='X', mat=A, segs=8)
    dish = [(0.0, 0.0), (0.12, 0.012), (0.24, 0.06), (0.33, 0.135), (0.345, 0.16), (0.325, 0.16),
            (0.23, 0.085), (0.12, 0.04), (0.0, 0.03)]
    tilt = 22
    head.lathe(dish, (0, -0.07, 1.86), rot=(tilt, 0, 180), axis='Y', segs=20, sharp=40)
    head.torus(0.335, 0.016, (0, -0.07 - 0.16 * math.cos(math.radians(tilt)), 1.86 + 0.16 * math.sin(math.radians(tilt))),
               rot=(tilt, 0, 180), axis='Y', mat=A, segs=20, rsegs=6)
    # feed horn = the eye
    ca, sa = math.cos(math.radians(tilt)), math.sin(math.radians(tilt))

    def along(d, up=0.0):
        return (0, -0.07 - d * ca + up * sa * 0, 1.86 + d * sa + up)
    head.rod(along(0.02), along(0.24), 0.022, mat=A, segs=8)
    head.sphere(0.06, along(0.26), mat=E, segs=12, rings=8)
    head.cyl(0.065, 0.05, along(0.22), rot=(tilt, 0, 180), axis='Y', mat=A, segs=10, bevel=0.01)
    for sx in (-1, 1):   # feed struts
        head.rod((sx * 0.26, -0.07 - 0.10 * ca, 1.86 + 0.10 * sa - 0.0), along(0.23), 0.010, mat=A, segs=6)
    head.rod((0, -0.07 - 0.10 * ca + 0.26 * sa, 1.86 + 0.10 * sa + 0.26 * ca), along(0.23), 0.010, mat=A, segs=6)
    m.socket('Socket_Head', (0, -0.02, 2.15), head)

    # ---------------------------------------------------------------- arms
    sh = m.part('Shoulder_L', (0.27, 0, 1.60), torso)
    sh.sphere(0.105, (0.32, 0, 1.60), segs=12, rings=8)
    sh.cyl(0.085, 0.05, (0.40, 0, 1.60), axis='X', mat=A, segs=10)
    sh.cyl(0.04, 0.07, (0.41, 0, 1.60), axis='X', mat=E, segs=8)
    m.socket('Socket_Shoulder_L', (0.32, 0, 1.71), sh)

    ua = m.part('UpperArm_L', (0.33, 0, 1.56), sh)
    ua.cyl(0.042, 0.38, (0.33, 0, 1.36), mat=A, segs=8)
    ua.cyl(0.06, 0.14, (0.33, 0, 1.40), segs=8, bevel=0.02)
    ua.sphere(0.07, (0.33, 0, 1.16), mat=A, segs=10, rings=8)

    fa = m.part('Forearm_L', (0.33, 0, 1.16), ua)
    fa.cyl(0.085, 0.36, (0.33, 0, 0.96), r2=0.05, segs=8, bevel=0.025)
    fa.torus(0.08, 0.022, (0.33, 0, 0.83), mat=A, segs=8, rsegs=6)
    fa.rod((0.33, 0.07, 1.10), (0.33, 0.12, 1.34), 0.012, mat=A, segs=6)                 # whip aerial
    fa.sphere(0.022, (0.33, 0.12, 1.34), mat=E, segs=8, rings=6)
    m.socket('Socket_Arm_L', (0.41, 0, 0.98), fa)

    hd = m.part('Hand_L', (0.33, 0, 0.77), fa)
    hd.cyl(0.05, 0.08, (0.33, 0, 0.75), mat=A, segs=8)
    hd.box((0.12, 0.14, 0.08), (0.33, 0, 0.69), bevel=0.03, mat=A)
    for dy in (-0.05, 0.0, 0.05):
        hd.box((0.035, 0.035, 0.13), (0.35, dy, 0.60), bevel=0.012, top=(0.6, 0.6))
    hd.box((0.035, 0.035, 0.10), (0.27, -0.04, 0.63), bevel=0.012, top=(0.6, 0.6), rot=(0, -20, 0))

    shr, uar = m.mirror_chain(torso, [sh, ua])

    # right arm: long cannon forearm
    X = -0.33
    fr = m.part('Forearm_R', (X, 0, 1.16), uar)
    fr.cyl(0.115, 0.34, (X - 0.01, 0, 1.05), segs=10, bevel=0.03)                        # breech
    fr.box((0.16, 0.16, 0.16), (X - 0.01, 0.10, 1.20), bevel=0.04, mat=A)               # counterweight
    fr.cyl(0.075, 0.46, (X - 0.01, 0, 0.68), segs=10, mat=A)                             # barrel
    for z in (0.82, 0.74, 0.66, 0.58):
        fr.torus(0.085, 0.022, (X - 0.01, 0, z), segs=10, rsegs=6, mat=B)                # cooling rings
    fr.box((0.03, 0.10, 0.20), (X - 0.125, 0, 1.05), mat=E, bevel=0.01)                  # charge gauge
    fr.box((0.07, 0.10, 0.22), (X - 0.01, -0.13, 1.03), bevel=0.02, mat=A, top=(1, 0.7))  # sight block
    fr.cyl(0.03, 0.06, (X - 0.01, -0.17, 1.10), axis='Y', mat=E, segs=8, bevel=0.006)
    m.socket('Socket_Arm_R', (X - 0.135, 0, 1.00), fr)

    hr = m.part('Hand_R', (X - 0.01, 0, 0.47), fr)
    hr.cyl(0.135, 0.18, (X - 0.01, 0, 0.385), r2=0.085, segs=10, bevel=0.02)             # flared muzzle
    hr.cyl(0.10, 0.03, (X - 0.01, 0, 0.292), segs=10, mat=E, bevel=0)
    hr.torus(0.135, 0.02, (X - 0.01, 0, 0.31), segs=10, rsegs=6, mat=A)

    # ---------------------------------------------------------------- legs: long, thin, tower-like
    th = m.part('Thigh_L', (0.13, 0, 1.05), hips)
    th.sphere(0.075, (0.14, 0, 1.05), mat=A, segs=10, rings=8)
    th.cyl(0.05, 0.44, (0.14, 0, 0.83), r2=0.07, segs=8, bevel=0.02)
    th.sphere(0.075, (0.14, 0, 0.60), mat=A, segs=10, rings=8)

    shin = m.part('Shin_L', (0.14, 0, 0.60), th)
    shin.cyl(0.115, 0.46, (0.14, 0.0, 0.36), r2=0.05, segs=8, bevel=0.03)
    for z in (0.22, 0.30):
        shin.torus(0.118 - (z - 0.13) * 0.14, 0.02, (0.14, 0, z), mat=A, segs=8, rsegs=6)
    shin.box((0.03, 0.03, 0.22), (0.14, -0.085, 0.42), rot=(-8, 0, 0), mat=E, bevel=0.01)
    shin.poly([(0.03, 0.56), (0.15, 0.68), (0.06, 0.44)], 0.035, loc=(0.14, 0, 0), mat=A, bevel=0.01)   # calf fin

    ft = m.part('Foot_L', (0.14, 0, 0.11), shin)
    ft.sphere(0.06, (0.14, 0, 0.11), mat=A, segs=10, rings=8)
    ft.lathe([(0.17, 0.0), (0.17, 0.03), (0.11, 0.085), (0.0, 0.10)], (0.14, -0.02, 0), segs=10, scale=(0.9, 1.25, 1))
    ft.lathe([(0.185, 0.0), (0.185, 0.025)], (0.14, -0.02, 0), segs=10, scale=(0.9, 1.25, 1), mat=A)
    ft.box((0.09, 0.14, 0.05), (0.14, -0.24, 0.025), mat=A, bevel=0.015, top=(0.7, 0.7))
    m.mirror_chain(hips, [th, shin, ft])

    # the cannon arm is deliberately asymmetric: Hand_R is the muzzle at the end of the long barrel
    return m.finish(height=2.1, asym=('Hand_L', 'Socket_Arm_L'))


if __name__ == '__main__':
    build()
