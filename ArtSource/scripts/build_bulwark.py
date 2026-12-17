"""BULWARK - walking fortress tank. Teal / cream / lime."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sc_common import *


def build():
    m = Model('Bulwark', '#0FA3A0', '#F3E3B5', '#B4FF2B')

    # ---------------------------------------------------------------- hips (armoured skirt)
    hips = m.part('Hips', (0, 0, 1.00))
    hips.box((1.00, 0.62, 0.28), (0, 0, 1.00), top=(0.78, 0.85), bevel=0.06)
    hips.box((1.04, 0.66, 0.07), (0, 0, 0.87), mat=A, bevel=0.025)
    hips.cyl(0.12, 0.86, (0, 0, 0.96), axis='X', mat=A, segs=10)
    hips.poly([(-0.16, 1.10), (0.16, 1.10), (0.16, 0.86), (0.0, 0.72), (-0.16, 0.86)], 0.07, plane='XZ', loc=(0, -0.31, 0), mat=A, bevel=0.02)
    hips.cyl(0.06, 0.03, (0, -0.35, 0.96), axis='Y', mat=E, segs=8, bevel=0.005)

    # ---------------------------------------------------------------- torso: the keep
    torso = m.part('Torso', (0, 0, 1.14), hips)
    torso.cyl(0.30, 0.14, (0, 0, 1.17), mat=A, segs=12, scale=(1.2, 0.85, 1))
    torso.box((0.84, 0.60, 0.70), (0, 0, 1.56), top=(1.28, 1.22), off=(0, -0.03), bevel=0.07)
    torso.box((1.12, 0.78, 0.08), (0, -0.03, 1.90), mat=A, bevel=0.03)                 # parapet band
    # crenellations
    for x in (-0.46, -0.155, 0.155, 0.46):
        torso.box((0.17, 0.12, 0.13), (x, -0.36, 1.985), mat=A, bevel=0.025)
        torso.box((0.17, 0.12, 0.13), (x, 0.30, 1.985), mat=A, bevel=0.025)
    for y in (-0.14, 0.08):
        for sx in (-1, 1):
            torso.box((0.12, 0.15, 0.13), (sx * 0.50, y, 1.985), mat=A, bevel=0.025)
    # furnace door on the belly
    torso.cyl(0.25, 0.10, (0, -0.335, 1.50), axis='Y', mat=A, segs=12, rot=(6, 0, 0), bevel=0.03)
    torso.cyl(0.16, 0.12, (0, -0.35, 1.50), axis='Y', mat=E, segs=12, rot=(6, 0, 0), bevel=0.02)
    for a in (-1, 0, 1):   # grate bars
        torso.box((0.035, 0.03, 0.34), (a * 0.09, -0.415, 1.50), mat=A, bevel=0.01, rot=(6, 0, 0))
    torso.box((0.10, 0.06, 0.10), (0.27, -0.37, 1.50), bevel=0.02)                      # hinge
    for sx in (-1, 1):     # rivets + arrow slits
        for z in (1.30, 1.74):
            torso.cyl(0.035, 0.04, (sx * 0.38, -0.33 - (z - 1.2) * 0.12, z), axis='Y', mat=A, segs=8)
        torso.box((0.05, 0.04, 0.16), (sx * 0.40, -0.385, 1.70), mat=E, bevel=0.012)
    torso.cyl(0.14, 1.34, (0, 0, 1.74), axis='X', mat=A, segs=10)                       # shoulder axle
    # boiler on the back with chimney stacks
    torso.cyl(0.27, 0.80, (0, 0.44, 1.50), axis='X', segs=14, bevel=0.06)
    for x in (-0.33, 0.33):
        torso.torus(0.275, 0.03, (x, 0.44, 1.50), axis='X', mat=A, segs=14, rsegs=6)
    torso.cyl(0.07, 0.04, (0, 0.715, 1.50), axis='Y', mat=E, segs=8, bevel=0.01)       # pressure gauge
    for sx, top in ((-1, 2.42), (1, 2.26)):
        x = sx * 0.22
        torso.cyl(0.10, top - 1.60, (x, 0.50, (top + 1.60) / 2), segs=10)
        torso.lathe([(0.10, 0.0), (0.15, 0.06), (0.15, 0.13), (0.11, 0.13)], (x, 0.50, top - 0.13), segs=10, mat=A)
        torso.cyl(0.11, 0.02, (x, 0.50, top - 0.012), segs=10, mat=E, bevel=0)
        torso.torus(0.105, 0.025, (x, 0.50, 1.95), segs=10, rsegs=6, mat=A)
    m.socket('Socket_Back', (0, 0.72, 1.60), torso)

    # ---------------------------------------------------------------- head: little turret helm
    head = m.part('Head', (0, -0.06, 1.92), torso)
    head.cyl(0.21, 0.20, (0, -0.06, 2.02), segs=12, bevel=0.03)
    head.dome(0.21, (0, -0.06, 2.12), segs=12, rings=3, scale=(1, 1, 0.45))
    head.box((0.34, 0.10, 0.055), (0, -0.23, 2.07), mat=E, bevel=0.015)                # visor slit
    head.box((0.38, 0.14, 0.05), (0, -0.23, 2.125), mat=A, bevel=0.02, rot=(10, 0, 0))  # brow
    head.box((0.26, 0.10, 0.09), (0, -0.23, 1.99), mat=A, bevel=0.02, top=(0.8, 1))      # mouth guard
    for dx in (-0.07, 0, 0.07):
        head.box((0.02, 0.02, 0.07), (dx, -0.285, 1.99), mat=B, bevel=0.005)
    head.cyl(0.03, 0.06, (0, -0.06, 2.24), mat=A, segs=8)
    head.poly([(-0.06, 2.26), (-0.06, 2.36), (0.16, 2.31)], 0.02, mat=E, bevel=0.006)   # pennant
    m.socket('Socket_Head', (0, -0.06, 2.22), head)

    # ---------------------------------------------------------------- arms
    sh = m.part('Shoulder_L', (0.62, 0, 1.74), torso)
    sh.box((0.44, 0.50, 0.40), (0.82, 0, 1.78), top=(0.85, 0.85), bevel=0.07)
    sh.box((0.40, 0.46, 0.06), (0.82, 0, 2.00), mat=A, bevel=0.02)
    for dy in (-0.16, 0.16):
        sh.box((0.34, 0.11, 0.10), (0.82, dy, 2.07), mat=A, bevel=0.02)
    sh.cyl(0.07, 0.04, (1.035, 0, 1.78), axis='X', mat=E, segs=8, bevel=0.01)
    m.socket('Socket_Shoulder_L', (0.82, 0, 2.12), sh)

    ua = m.part('UpperArm_L', (0.84, 0, 1.62), sh)
    ua.cyl(0.13, 0.40, (0.84, 0, 1.44), mat=A, segs=10)
    ua.cyl(0.16, 0.30, (0.84, 0, 1.22), axis='X', mat=A, segs=12, bevel=0.03)

    fa = m.part('Forearm_L', (0.84, 0, 1.22), ua)
    fa.box((0.36, 0.40, 0.42), (0.84, 0, 1.03), top=(0.72, 0.72), bevel=0.06)
    fa.box((0.40, 0.44, 0.08), (0.84, 0, 0.86), mat=A, bevel=0.025)
    m.socket('Socket_Arm_L', (1.03, 0, 1.03), fa)

    hd = m.part('Hand_L', (0.84, 0, 0.80), fa)
    hd.cyl(0.10, 0.06, (0.84, 0, 0.79), mat=A, segs=10)
    hd.box((0.28, 0.32, 0.25), (0.84, -0.02, 0.65), mat=A, bevel=0.07, segs=2)
    hd.box((0.29, 0.08, 0.09), (0.84, -0.17, 0.64), bevel=0.025)
    hd.box((0.08, 0.16, 0.12), (0.70, -0.07, 0.68), mat=A, bevel=0.03)

    shr, uar, far, hdr = m.mirror_chain(torso, [sh, ua, fa, hd])
    # right forearm gets a lime power strip instead of the shield
    far.box((0.04, 0.12, 0.24), (-1.015, 0, 1.03), rot=(0, -8, 0), mat=E, bevel=0.012)

    # massive tower shield on the left forearm
    sd = m.part('Extra_Shield', (1.04, 0, 1.05), fa)
    sd.box((0.20, 0.20, 0.20), (1.03, 0, 1.05), mat=A, bevel=0.03)                      # bracket
    sd.box((0.18, 0.14, 0.10), (1.03, 0, 0.90), mat=A, bevel=0.03)
    outline = [(-0.50, 2.00), (0.50, 2.00), (0.50, 0.78), (0.0, 0.34), (-0.50, 0.78)]
    sd.poly(outline, 0.09, loc=(1.15, 0, 0), bevel=0.03)
    inner = [(-0.40, 1.88), (0.40, 1.88), (0.40, 0.84), (0.0, 0.50), (-0.40, 0.84)]
    sd.poly(inner, 0.05, loc=(1.20, 0, 0), bevel=0.02, mat=A)
    panel = [(-0.30, 1.76), (0.30, 1.76), (0.30, 0.90), (0.0, 0.66), (-0.30, 0.90)]
    sd.poly(panel, 0.04, loc=(1.225, 0, 0), bevel=0.015)
    sd.cyl(0.17, 0.05, (1.245, 0, 1.42), axis='X', segs=6, mat=E, bevel=0.012)          # glowing hex boss
    sd.cyl(0.09, 0.07, (1.25, 0, 1.42), axis='X', segs=6, mat=A, bevel=0.012)
    sd.poly([(-0.20, 1.12), (0.0, 0.96), (0.20, 1.12), (0.20, 1.02), (0.0, 0.84), (-0.20, 1.02)], 0.05, loc=(1.245, 0, 0), mat=E, bevel=0.012)
    for y in (-0.36, 0.0, 0.36):                                                         # merlons on top
        sd.box((0.10, 0.20, 0.14), (1.15, y, 2.05), mat=A, bevel=0.025)
    for y, z in ((-0.44, 1.90), (0.44, 1.90), (-0.44, 0.86), (0.44, 0.86)):
        sd.cyl(0.035, 0.04, (1.20, y * 0.99, z), axis='X', segs=8, mat=A)

    # ---------------------------------------------------------------- legs (pillars, wide feet)
    th = m.part('Thigh_L', (0.30, 0, 0.96), hips)
    th.box((0.28, 0.32, 0.38), (0.32, 0, 0.79), top=(1.1, 1.05), bevel=0.06, mat=A)
    th.cyl(0.15, 0.34, (0.32, 0, 0.60), axis='X', mat=A, segs=12, bevel=0.03)

    shin = m.part('Shin_L', (0.32, 0, 0.60), th)
    shin.box((0.42, 0.46, 0.42), (0.33, 0.0, 0.40), top=(0.74, 0.74), bevel=0.06)
    shin.poly([(-0.25, 0.78), (-0.14, 0.80), (-0.12, 0.50), (-0.22, 0.44), (-0.30, 0.56)], 0.26, loc=(0.33, 0, 0), mat=A, bevel=0.03)  # knee shield
    shin.box((0.45, 0.49, 0.07), (0.33, 0, 0.245), mat=A, bevel=0.02)
    shin.cyl(0.04, 0.04, (0.33, -0.275, 0.60), axis='Y', mat=E, segs=8, bevel=0.008)

    ft = m.part('Foot_L', (0.33, 0, 0.18), shin)
    ft.cyl(0.10, 0.34, (0.33, 0, 0.18), axis='X', mat=A, segs=10)
    ft.box((0.50, 0.72, 0.18), (0.35, -0.08, 0.13), top=(0.80, 0.70), off=(0, 0.06), bevel=0.06)
    ft.box((0.54, 0.76, 0.07), (0.35, -0.08, 0.035), mat=A, bevel=0.02)
    for dx in (-0.15, 0, 0.15):
        ft.box((0.12, 0.10, 0.11), (0.35 + dx, -0.45, 0.09), mat=A, bevel=0.03)
    m.mirror_chain(hips, [th, shin, ft])

    return m.finish(height=2.4)


if __name__ == '__main__':
    build()
