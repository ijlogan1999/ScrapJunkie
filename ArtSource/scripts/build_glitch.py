"""GLITCH - lean hooded trickster. Purple / black / acid green. Deliberately asymmetric."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sc_common import *


def build():
    m = Model('Glitch', '#7A2CF5', '#17151F', '#9DFF00')

    # ---------------------------------------------------------------- hips
    hips = m.part('Hips', (0, 0, 0.92))
    hips.box((0.22, 0.18, 0.18), (0, 0, 0.92), top=(1.3, 1.1), bevel=0.04, mat=A)
    hips.cyl(0.055, 0.36, (0, 0, 0.91), axis='X', mat=A, segs=8)
    hips.poly([(-0.11, 1.00), (0.11, 1.00), (0.07, 0.80), (0.0, 0.66), (-0.03, 0.78)], 0.04, plane='XZ', loc=(0, -0.11, 0), bevel=0.012)  # ragged loincloth
    hips.poly([(0.06, 1.00), (0.14, 0.98), (0.20, 0.74), (0.12, 0.80), (0.10, 0.70)], 0.20, bevel=0.012)                               # back tail flap
    hips.box((0.07, 0.02, 0.04), (0.0, -0.135, 0.94), mat=E, bevel=0.006, rot=(0, 20, 0))

    # ---------------------------------------------------------------- torso (lean, hunched forward)
    torso = m.part('Torso', (0, 0, 1.00), hips)
    torso.cyl(0.075, 0.14, (0, -0.01, 1.05), mat=A, segs=8)
    torso.box((0.20, 0.17, 0.36), (0, -0.03, 1.27), top=(2.2, 1.6), off=(0, -0.05), bevel=0.05)
    # jagged chest glyph
    torso.poly([(-0.12, 1.37), (-0.03, 1.37), (-0.06, 1.30), (0.12, 1.33), (0.02, 1.22), (0.05, 1.29), (-0.10, 1.27)], 0.03,
               plane='XZ', loc=(0, -0.185, 0), rot=(-9, 0, 0), mat=E, bevel=0.006)
    # ribs
    for z in (1.14, 1.19):
        torso.box((0.20, 0.03, 0.02), (0, -0.125 - (z - 1.1) * 0.25, z), mat=A, bevel=0.005)
    # mantle of the hood over the shoulders
    torso.box((0.56, 0.38, 0.09), (0, -0.05, 1.46), top=(0.55, 0.6), bevel=0.03)
    torso.poly([(-0.27, 1.44), (-0.18, 1.33), (-0.10, 1.42), (0.0, 1.30), (0.10, 1.42), (0.19, 1.34), (0.27, 1.44)], 0.04,
               plane='XZ', loc=(0, -0.235, 0), bevel=0.01)                                # zig-zag hem front
    torso.cyl(0.05, 0.60, (0, -0.04, 1.39), axis='X', mat=A, segs=8)
    # spine vents
    for z in (1.16, 1.25, 1.34):
        torso.box((0.07, 0.05, 0.05), (0, 0.10 + (z - 1.1) * 0.12, z), mat=A, bevel=0.012)
    m.socket('Socket_Back', (0, 0.16, 1.32), torso)

    # tattered half-cape: asymmetric, hangs off the left side of the back
    cape = m.part('Extra_Cape', (0.06, 0.13, 1.44), torso)
    cape.poly([(0.10, 1.46), (0.20, 1.44), (0.34, 1.10), (0.27, 1.14), (0.30, 0.92), (0.21, 1.02), (0.19, 0.86), (0.13, 1.06)], 0.34,
              loc=(0.07, 0, 0), bevel=0.012, rot=(0, 0, -8))

    # ---------------------------------------------------------------- head: pointed hood, void face
    head = m.part('Head', (0, -0.06, 1.48), torso)
    head.cyl(0.05, 0.08, (0, -0.06, 1.50), mat=A, segs=8)
    head.box((0.34, 0.36, 0.30), (0, -0.05, 1.65), top=(0.42, 0.62), off=(0, 0.03), bevel=0.06)    # hood: pointed from the front
    head.poly([(-0.30, 1.70), (-0.12, 1.80), (0.10, 1.84), (0.46, 1.78), (0.22, 1.68), (0.12, 1.56), (-0.05, 1.70), (-0.24, 1.64)],
              0.13, bevel=0.04)                                                          # peak + swept-back tail
    head.box((0.25, 0.10, 0.19), (0, -0.205, 1.60), mat=A, bevel=0.03, rot=(-8, 0, 0), top=(0.75, 1))   # the void inside the hood
    head.box((0.095, 0.03, 0.04), (0.055, -0.262, 1.625), mat=E, bevel=0.008, rot=(-8, 22, 0))    # big left eye
    head.box((0.06, 0.03, 0.024), (-0.06, -0.262, 1.62), mat=E, bevel=0.006, rot=(-8, -22, 0))  # squinting right eye
    head.poly([(-0.07, 1.555), (-0.04, 1.535), (-0.01, 1.555), (0.02, 1.535), (0.05, 1.555), (0.08, 1.535), (0.08, 1.545),
               (0.05, 1.565), (0.02, 1.545), (-0.01, 1.565), (-0.04, 1.545), (-0.07, 1.565)], 0.02, plane='XZ', loc=(0, -0.258, 0),
              mat=E, bevel=0.0)                                                         # zig-zag grin
    m.socket('Socket_Head', (0, -0.04, 1.80), head)

    # floating jagged head fins (not attached on purpose)
    finL = m.part('Extra_Fin_L', (0.20, 0.08, 1.74), head)
    finL.poly([(0.00, 1.68), (0.10, 1.86), (0.14, 1.76), (0.30, 1.97), (0.26, 1.78), (0.40, 1.80), (0.20, 1.64)], 0.04,
              loc=(0.21, 0, 0), rot=(0, 0, 12), mat=A, bevel=0.012)
    finL.poly([(0.10, 1.74), (0.27, 1.93), (0.22, 1.76)], 0.05, loc=(0.21, 0, 0), rot=(0, 0, 12), mat=E, bevel=0.008)
    finR = m.part('Extra_Fin_R', (-0.20, 0.08, 1.70), head)
    finR.poly([(0.02, 1.62), (0.16, 1.80), (0.18, 1.70), (0.36, 1.74), (0.22, 1.60)], 0.04, loc=(-0.21, 0, 0), rot=(0, 0, -12),
              mat=A, bevel=0.012)
    finR.poly([(0.12, 1.66), (0.30, 1.725), (0.20, 1.64)], 0.05, loc=(-0.21, 0, 0), rot=(0, 0, -12), mat=E, bevel=0.008)
    finR.box((0.05, 0.05, 0.05), (-0.25, 0.47, 1.84), rot=(20, 30, 10), mat=E, bevel=0.008)   # stray glitch pixels
    finR.box((0.035, 0.035, 0.035), (-0.22, 0.55, 1.76), rot=(40, 10, 30), mat=A, bevel=0.006)

    # ---------------------------------------------------------------- arms
    sh = m.part('Shoulder_L', (0.24, -0.04, 1.39), torso)
    sh.box((0.15, 0.17, 0.14), (0.31, -0.04, 1.39), top=(0.6, 0.7), bevel=0.04)
    m.socket('Socket_Shoulder_L', (0.31, -0.04, 1.47), sh)

    ua = m.part('UpperArm_L', (0.32, -0.04, 1.36), sh)
    ua.cyl(0.04, 0.32, (0.32, -0.04, 1.20), r2=0.05, mat=A, segs=8)
    ua.sphere(0.055, (0.32, -0.04, 1.03), mat=A, segs=8, rings=6)

    fa = m.part('Forearm_L', (0.32, -0.04, 1.03), ua)
    fa.box((0.13, 0.15, 0.30), (0.32, -0.04, 0.87), top=(0.6, 0.6), bevel=0.035)
    fa.poly([(0.03, 0.80), (0.14, 1.10), (0.06, 1.00), (0.02, 0.98)], 0.035, loc=(0.32, -0.04, 0), mat=A, bevel=0.01)   # elbow barb
    fa.box((0.02, 0.05, 0.16), (0.385, -0.04, 0.87), rot=(0, 8, 0), mat=E, bevel=0.006)
    m.socket('Socket_Arm_L', (0.395, -0.04, 0.88), fa)

    hd = m.part('Hand_L', (0.32, -0.04, 0.72), fa)
    hd.box((0.11, 0.12, 0.08), (0.32, -0.04, 0.685), mat=A, bevel=0.025)
    for i, dy in enumerate((-0.05, 0.0, 0.05)):                                           # long claw fingers
        hd.poly([(-0.02, 0.66), (0.02, 0.66), (0.015, 0.54), (-0.04, 0.44)], 0.03, loc=(0.34, -0.04 + dy, 0), mat=A, bevel=0.008)
        hd.poly([(-0.005, 0.52), (0.012, 0.535), (-0.04, 0.44)], 0.034, loc=(0.34, -0.04 + dy, 0), mat=E, bevel=0.004)
    hd.poly([(-0.02, 0.68), (0.02, 0.68), (0.0, 0.52)], 0.03, loc=(0.265, -0.09, 0), mat=A, bevel=0.008)

    shr, uar, far, hdr = m.mirror_chain(torso, [sh, ua, fa, hd])
    # asymmetry: spiked pauldron + long blade on the right arm, clenched fist instead of claws
    shr.poly([(-0.10, 1.44), (0.0, 1.62), (0.04, 1.50), (0.14, 1.56), (0.10, 1.42)], 0.07, loc=(-0.33, -0.04, 0), mat=A, bevel=0.015)
    shr.box((0.20, 0.22, 0.10), (-0.33, -0.04, 1.42), top=(0.7, 0.8), bevel=0.03)
    X = -0.385
    blade = [(-0.02, 1.02), (0.06, 1.12), (0.16, 1.36), (0.13, 1.00), (0.10, 0.62), (0.03, 0.28), (-0.03, 0.18), (-0.045, 0.60), (-0.05, 0.92)]
    core = [(0.00, 1.02), (0.06, 1.10), (0.14, 1.30), (0.115, 1.00), (0.09, 0.62), (0.035, 0.32), (0.00, 0.60), (-0.01, 0.92)]
    far.poly(blade, 0.022, loc=(X - 0.03, -0.04, 0), mat=E, bevel=0.006)
    far.poly(core, 0.045, loc=(X - 0.03, -0.04, 0), mat=A, bevel=0.012)
    far.box((0.06, 0.10, 0.07), (X - 0.01, -0.03, 0.98), mat=A, bevel=0.015)
    far.box((0.06, 0.10, 0.07), (X - 0.01, -0.03, 0.80), mat=A, bevel=0.015)
    hdr.bm.clear()
    hdr.box((0.11, 0.12, 0.06), (-0.32, -0.04, 0.695), mat=A, bevel=0.02)
    hdr.box((0.13, 0.15, 0.13), (-0.32, -0.05, 0.61), bevel=0.04, segs=2)
    hdr.box((0.135, 0.04, 0.04), (-0.32, -0.125, 0.60), mat=E, bevel=0.01)

    # ---------------------------------------------------------------- legs (digitigrade-looking)
    th = m.part('Thigh_L', (0.12, 0, 0.91), hips)
    th.poly([(-0.07, 0.96), (0.08, 0.96), (0.07, 0.62), (0.02, 0.52), (-0.07, 0.52), (-0.10, 0.70)], 0.12, loc=(0.13, 0, 0), bevel=0.035)
    th.cyl(0.06, 0.15, (0.13, -0.02, 0.56), axis='X', mat=A, segs=10, bevel=0.015)

    shin = m.part('Shin_L', (0.13, -0.02, 0.56), th)
    hock = [(-0.07, 0.62), (0.04, 0.62), (0.21, 0.36), (0.20, 0.28), (0.10, 0.12), (0.01, 0.12), (0.09, 0.31), (-0.07, 0.48)]
    shin.poly(hock, 0.10, loc=(0.13, 0, 0), mat=A, bevel=0.025)
    shin.poly([(-0.09, 0.64), (-0.03, 0.64), (0.0, 0.50), (-0.02, 0.38), (-0.11, 0.50)], 0.13, loc=(0.13, 0, 0), bevel=0.03)   # shin guard
    shin.poly([(0.14, 0.40), (0.29, 0.46), (0.20, 0.31)], 0.05, loc=(0.13, 0, 0), bevel=0.012, mat=E)                        # hock spur
    shin.cyl(0.045, 0.13, (0.13, 0.055, 0.14), axis='X', mat=B, segs=8, bevel=0.012)

    ft = m.part('Foot_L', (0.13, 0.055, 0.14), shin)
    ft.poly([(0.11, 0.17), (0.02, 0.19), (-0.20, 0.09), (-0.33, 0.0), (-0.06, 0.0), (0.06, 0.07)], 0.13, loc=(0.13, 0, 0), bevel=0.03)
    ft.poly([(-0.20, 0.06), (-0.37, 0.0), (-0.22, 0.0)], 0.14, loc=(0.13, 0, 0), bevel=0.01, mat=E)                           # toe claw
    ft.poly([(0.04, 0.12), (0.19, 0.0), (0.10, 0.0), (0.0, 0.05)], 0.07, loc=(0.13, 0, 0), bevel=0.015, mat=A)                # heel spur
    m.mirror_chain(hips, [th, shin, ft])

    return m.finish(height=1.8)


if __name__ == '__main__':
    build()
