"""CRUSHER - huge top-heavy grappler. Red / dark steel / orange."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sc_common import *


def build():
    m = Model('Crusher', '#E3221C', '#3B4454', '#FF8C1A')

    # ---------------------------------------------------------------- hips
    hips = m.part('Hips', (0, 0, 0.88))
    hips.box((0.56, 0.42, 0.24), (0, 0, 0.86), top=(1.25, 1.15), bevel=0.06, mat=A)
    hips.cyl(0.11, 0.80, (0, 0, 0.84), axis='X', mat=A, segs=12)
    # championship belt
    hips.box((0.74, 0.52, 0.10), (0, 0, 0.95), bevel=0.03)
    hips.cyl(0.13, 0.08, (0, -0.26, 0.95), axis='Y', segs=8, mat=A)
    hips.cyl(0.09, 0.10, (0, -0.27, 0.95), axis='Y', segs=8, mat=E)

    # ---------------------------------------------------------------- torso
    torso = m.part('Torso', (0, 0, 1.00), hips)
    torso.cyl(0.26, 0.16, (0, 0, 1.05), mat=A, segs=12, scale=(1.15, 0.9, 1))
    # barrel chest: massive inverted trapezoid, hunched forward
    torso.box((0.62, 0.46, 0.80), (0, -0.02, 1.50), top=(2.0, 1.7), off=(0, -0.10), bevel=0.10)
    # belly plate
    torso.box((0.44, 0.12, 0.34), (0, -0.30, 1.30), rot=(-14, 0, 0), mat=A, bevel=0.04, top=(1.3, 1))
    for i in range(3):
        torso.box((0.36 + i * 0.05, 0.04, 0.035), (0, -0.345 - i * 0.022, 1.21 + i * 0.09), rot=(-14, 0, 0), mat=E, bevel=0.01)
    # chest slabs
    for sx in (-1, 1):
        torso.box((0.50, 0.14, 0.30), (sx * 0.29, -0.47, 1.68), rot=(-10, 0, sx * -6), bevel=0.05, top=(1.05, 1))
        torso.cyl(0.035, 0.05, (sx * 0.44, -0.545, 1.76), axis='Y', mat=A, segs=8)
        torso.cyl(0.035, 0.05, (sx * 0.14, -0.555, 1.76), axis='Y', mat=A, segs=8)
    # hump / trapezius behind the head
    torso.box((1.0, 0.50, 0.24), (0, 0.12, 1.96), top=(0.7, 0.6), bevel=0.08)
    # collar ring where the head sinks in
    torso.torus(0.20, 0.06, (0, -0.24, 1.92), mat=A, segs=12, rsegs=6, rot=(-12, 0, 0))
    # shoulder axle
    torso.cyl(0.17, 1.50, (0, -0.02, 1.80), axis='X', mat=A, segs=12)
    # twin exhaust stacks on the back
    for sx in (-1, 1):
        torso.cyl(0.075, 0.50, (sx * 0.30, 0.42, 1.92), rot=(14, 0, 0), mat=A, segs=10)
        torso.cyl(0.095, 0.12, (sx * 0.30, 0.46, 2.15), rot=(14, 0, 0), mat=A, segs=10)
        torso.cyl(0.06, 0.03, (sx * 0.30, 0.475, 2.21), rot=(14, 0, 0), mat=E, segs=10, bevel=0)
    torso.box((0.70, 0.16, 0.50), (0, 0.36, 1.62), mat=A, bevel=0.05, top=(0.85, 0.9))
    m.socket('Socket_Back', (0, 0.45, 1.65), torso)

    # ---------------------------------------------------------------- head (tiny, sunk in)
    head = m.part('Head', (0, -0.24, 1.90), torso)
    head.cyl(0.10, 0.10, (0, -0.24, 1.93), mat=A, segs=10)
    head.box((0.30, 0.30, 0.22), (0, -0.26, 2.05), top=(0.8, 0.85), off=(0, 0.02), bevel=0.06)
    head.box((0.32, 0.12, 0.10), (0, -0.39, 1.99), mat=A, bevel=0.03, top=(0.85, 0.8))   # underbite jaw
    for sx in (-1, 1):
        head.box((0.035, 0.03, 0.06), (sx * 0.07, -0.455, 2.00), mat=B, bevel=0.008)     # teeth
        head.box((0.09, 0.04, 0.04), (sx * 0.075, -0.41, 2.075), mat=E, bevel=0.01, rot=(0, sx * 14, 0))  # angry eyes
    head.box((0.30, 0.10, 0.05), (0, -0.39, 2.115), bevel=0.02, rot=(14, 0, 0), mat=A)   # brow
    head.poly([(-0.36, 2.14), (-0.26, 2.22), (-0.12, 2.19), (-0.14, 2.13)], 0.06, mat=A, bevel=0.015)  # mohawk
    m.socket('Socket_Head', (0, -0.26, 2.17), head)

    # ---------------------------------------------------------------- arms
    sh = m.part('Shoulder_L', (0.66, -0.02, 1.80), torso)
    sh.sphere(0.36, (0.84, -0.02, 1.86), scale=(1.0, 1.05, 0.92), segs=16, rings=10)
    sh.torus(0.27, 0.06, (0.88, -0.02, 1.66), mat=A, segs=16, rsegs=6)
    for a in (-40, 0, 40):   # rivets
        sh.cyl(0.04, 0.05, (0.84 + 0.33 * math.cos(math.radians(a)) * 0.0 + 0.30, -0.02 + 0.30 * math.sin(math.radians(a)), 1.93),
               axis='X', rot=(0, -25, 0), mat=A, segs=8)
    sh.poly([(-0.20, 2.12), (0.0, 2.30), (0.20, 2.12), (0.08, 2.10), (0.0, 2.18), (-0.08, 2.10)], 0.10, loc=(0.86, -0.02, 0),
            mat=A, bevel=0.02)   # shoulder spike crest
    m.socket('Socket_Shoulder_L', (0.86, -0.02, 2.20), sh)

    ua = m.part('UpperArm_L', (0.90, -0.02, 1.70), sh)
    ua.cyl(0.15, 0.46, (0.90, -0.02, 1.49), r2=0.17, mat=A, segs=12)
    # piston elbows: twin hydraulic rams behind the arm
    for sx in (-1, 1):
        ua.rod((0.90 + sx * 0.09, 0.17, 1.62), (0.90 + sx * 0.09, 0.17, 1.42), 0.05, mat=B, segs=8, bevel=0.01)
        ua.rod((0.90 + sx * 0.09, 0.17, 1.44), (0.90 + sx * 0.09, 0.15, 1.24), 0.025, mat=A, segs=8)
    ua.box((0.30, 0.10, 0.07), (0.90, 0.15, 1.63), mat=A, bevel=0.02)
    ua.cyl(0.17, 0.30, (0.90, -0.02, 1.25), axis='X', mat=A, segs=14, bevel=0.03)
    ua.cyl(0.08, 0.36, (0.90, -0.02, 1.25), axis='X', mat=E, segs=8, bevel=0.02)

    fa = m.part('Forearm_L', (0.90, -0.02, 1.25), ua)
    fa.cyl(0.30, 0.50, (0.90, -0.03, 0.98), r2=0.19, segs=12, bevel=0.05, scale=(1, 1.1, 1))
    fa.torus(0.285, 0.05, (0.90, -0.03, 0.80), mat=A, segs=12, rsegs=6, scale=(1, 1.1, 1))
    fa.box((0.20, 0.12, 0.12), (0.90, 0.18, 1.22), mat=A, bevel=0.03)   # ram anchor
    fa.box((0.04, 0.12, 0.24), (1.165, -0.03, 1.00), rot=(0, 12, 0), mat=E, bevel=0.012)
    m.socket('Socket_Arm_L', (1.20, -0.03, 1.00), fa)

    # enormous hydraulic claw
    hd = m.part('Hand_L', (0.90, -0.03, 0.74), fa)
    hd.cyl(0.20, 0.14, (0.90, -0.03, 0.70), mat=A, segs=12, bevel=0.03)
    hd.cyl(0.13, 0.50, (0.90, -0.03, 0.62), axis='X', mat=A, segs=12, bevel=0.03)
    hd.cyl(0.07, 0.54, (0.90, -0.03, 0.62), axis='X', mat=E, segs=8, bevel=0.02)
    front = [(-0.10, 0.66), (-0.30, 0.60), (-0.40, 0.42), (-0.36, 0.22), (-0.18, 0.08), (-0.22, 0.26), (-0.20, 0.40), (-0.08, 0.50)]
    back = [(0.06, 0.66), (0.26, 0.58), (0.34, 0.40), (0.28, 0.22), (0.10, 0.10), (0.15, 0.27), (0.13, 0.40), (0.02, 0.50)]
    for dx in (-0.16, 0.16):
        hd.poly(front, 0.13, loc=(0.90 + dx, -0.03, 0), bevel=0.03)
    hd.poly(back, 0.17, loc=(0.90, -0.03, 0), bevel=0.03)
    hd.rod((0.70, -0.30, 0.50), (1.10, -0.30, 0.50), 0.035, mat=A, segs=8)

    m.mirror_chain(torso, [sh, ua, fa, hd])

    # ---------------------------------------------------------------- legs (short and stubby)
    th = m.part('Thigh_L', (0.28, 0, 0.84), hips)
    th.box((0.24, 0.28, 0.34), (0.30, 0, 0.67), top=(1.15, 1.1), bevel=0.06)
    th.cyl(0.13, 0.30, (0.30, 0, 0.50), axis='X', mat=A, segs=12, bevel=0.03)

    shin = m.part('Shin_L', (0.30, 0, 0.50), th)
    shin.box((0.38, 0.42, 0.36), (0.31, 0.0, 0.33), top=(0.66, 0.68), bevel=0.06)
    shin.box((0.22, 0.10, 0.20), (0.31, -0.16, 0.50), bevel=0.04, mat=A, top=(0.8, 0.8), rot=(-10, 0, 0))
    shin.box((0.41, 0.45, 0.06), (0.31, 0, 0.20), mat=A, bevel=0.02)

    ft = m.part('Foot_L', (0.31, 0, 0.15), shin)
    ft.cyl(0.09, 0.30, (0.31, 0, 0.15), axis='X', mat=A, segs=10)
    ft.box((0.40, 0.66, 0.16), (0.32, -0.10, 0.11), top=(0.82, 0.66), off=(0, 0.08), bevel=0.05)
    ft.box((0.44, 0.70, 0.06), (0.32, -0.10, 0.03), mat=A, bevel=0.02)
    for dx in (-0.11, 0.11):
        ft.box((0.13, 0.14, 0.10), (0.32 + dx, -0.42, 0.09), mat=A, bevel=0.035)   # toe claws
    m.mirror_chain(hips, [th, shin, ft])

    return m.finish(height=2.4)


if __name__ == '__main__':
    build()
