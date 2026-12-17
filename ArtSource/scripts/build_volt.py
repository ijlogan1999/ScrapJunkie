"""VOLT - athletic all-rounder hero bot. Yellow / electric blue / cyan."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sc_common import *


def build():
    m = Model('Volt', '#FFC400', '#1557E6', '#35F0FF')

    # ---------------------------------------------------------------- hips
    hips = m.part('Hips', (0, 0, 1.00))
    hips.box((0.30, 0.26, 0.22), (0, 0, 0.98), top=(1.5, 1.1), bevel=0.05)
    hips.box((0.16, 0.30, 0.26), (0, -0.01, 0.95), mat=A, bevel=0.04, top=(1.2, 1.0))
    hips.cyl(0.085, 0.50, (0, 0, 1.0), axis='X', mat=A)
    hips.box((0.10, 0.03, 0.06), (0, -0.165, 1.0), mat=E, bevel=0.01)

    # ---------------------------------------------------------------- torso
    torso = m.part('Torso', (0, 0, 1.10), hips)
    torso.cyl(0.13, 0.16, (0, 0, 1.15), mat=A, segs=12)
    torso.torus(0.13, 0.03, (0, 0, 1.13), mat=A, segs=12, rsegs=6)
    torso.torus(0.13, 0.03, (0, 0, 1.19), mat=A, segs=12, rsegs=6)
    # chest: inverted trapezoid, proud chest leaning forward
    torso.box((0.36, 0.30, 0.46), (0, -0.01, 1.44), top=(1.95, 1.6), off=(0, -0.05), bevel=0.07)
    # pecs plate
    torso.box((0.52, 0.12, 0.20), (0, -0.265, 1.55), rot=(-12, 0, 0), bevel=0.04, top=(1.12, 1.0))
    # chest core
    torso.cyl(0.105, 0.06, (0, -0.235, 1.40), axis='Y', mat=A, segs=8, rot=(8, 0, 0))
    torso.cyl(0.07, 0.08, (0, -0.245, 1.40), axis='Y', mat=E, segs=8, rot=(8, 0, 0))
    # abs vents
    for z in (1.27, 1.31):
        torso.box((0.16, 0.03, 0.022), (0, -0.155, z), mat=A, bevel=0.005)
    # collar
    torso.box((0.44, 0.30, 0.08), (0, 0.0, 1.69), mat=A, bevel=0.03, top=(0.8, 0.85))
    # shoulder yokes
    torso.cyl(0.10, 0.80, (0, 0.0, 1.58), axis='X', mat=A, segs=12)
    # backpack battery
    torso.box((0.36, 0.18, 0.36), (0, 0.27, 1.48), bevel=0.05, mat=A, top=(0.8, 0.8))
    for sx in (-1, 1):
        torso.cyl(0.05, 0.22, (sx * 0.10, 0.32, 1.47), mat=E, segs=10, bevel=0.01)
        torso.cyl(0.058, 0.04, (sx * 0.10, 0.32, 1.585), mat=B, segs=10, bevel=0.01)
        torso.cyl(0.058, 0.04, (sx * 0.10, 0.32, 1.355), mat=B, segs=10, bevel=0.01)
    m.socket('Socket_Back', (0, 0.37, 1.50), torso)

    # ---------------------------------------------------------------- head
    head = m.part('Head', (0, 0, 1.72), torso)
    head.cyl(0.07, 0.10, (0, 0, 1.75), mat=A, segs=10)
    head.box((0.30, 0.33, 0.25), (0, -0.02, 1.90), top=(0.82, 0.80), off=(0, 0.02), bevel=0.07, segs=2)
    # jaw / chin guard juts forward
    head.box((0.24, 0.14, 0.10), (0, -0.15, 1.815), mat=A, bevel=0.03, top=(0.9, 0.7), off=(0, 0.02))
    # visor
    head.box((0.27, 0.09, 0.075), (0, -0.155, 1.915), mat=E, bevel=0.02)
    # brow
    head.box((0.31, 0.13, 0.05), (0, -0.14, 1.975), bevel=0.02, rot=(12, 0, 0))
    # ear discs
    for sx in (-1, 1):
        head.cyl(0.075, 0.05, (sx * 0.16, 0.01, 1.90), axis='X', mat=A, segs=12)
        head.cyl(0.04, 0.07, (sx * 0.16, 0.01, 1.90), axis='X', mat=E, segs=8)
    # crest fin
    head.poly([(-0.12, 1.99), (0.02, 2.07), (0.17, 2.02), (0.14, 1.93), (0.0, 2.0)], 0.05, mat=A, bevel=0.015)
    # lightning-bolt antenna (reads from the side)
    head.rod((0, 0.10, 2.0), (0, 0.13, 2.10), 0.022, mat=A)
    bolt = [(0.10, 2.08), (0.20, 2.08), (0.13, 2.20), (0.21, 2.20), (0.07, 2.40), (0.115, 2.245), (0.04, 2.245)]
    head.poly(bolt, 0.045, mat=E, bevel=0.012)
    m.socket('Socket_Head', (0, 0, 2.03), head)

    # ---------------------------------------------------------------- arms
    sh = m.part('Shoulder_L', (0.40, 0, 1.58), torso)
    sh.sphere(0.17, (0.48, 0, 1.59), scale=(1.0, 1.05, 0.95), segs=14, rings=8)
    sh.torus(0.135, 0.035, (0.50, 0, 1.50), mat=A, segs=14, rsegs=6)
    sh.box((0.07, 0.20, 0.05), (0.56, 0, 1.70), rot=(0, 35, 0), mat=A, bevel=0.015)
    m.socket('Socket_Shoulder_L', (0.48, 0, 1.75), sh)

    ua = m.part('UpperArm_L', (0.50, 0, 1.54), sh)
    ua.cyl(0.085, 0.34, (0.50, 0, 1.37), r2=0.095, mat=A, segs=12)
    ua.cyl(0.095, 0.13, (0.50, 0, 1.20), axis='X', mat=A, segs=14, bevel=0.02)

    fa = m.part('Forearm_L', (0.50, 0, 1.20), ua)
    # big gauntlet, flared toward the wrist
    fa.box((0.25, 0.28, 0.36), (0.50, -0.01, 1.00), top=(0.62, 0.62), bevel=0.05)
    fa.box((0.28, 0.31, 0.07), (0.50, -0.01, 0.85), mat=A, bevel=0.025)
    fa.box((0.03, 0.09, 0.20), (0.605, -0.01, 1.00), rot=(0, 7.5, 0), mat=E, bevel=0.01)
    # elbow fin (back of the gauntlet)
    fa.poly([(0.08, 0.95), (0.25, 1.25), (0.11, 1.17), (0.05, 1.12)], 0.05, loc=(0.50, 0, 0), mat=A, bevel=0.015)
    m.socket('Socket_Arm_L', (0.62, 0, 1.02), fa)

    hd = m.part('Hand_L', (0.50, 0, 0.82), fa)
    hd.cyl(0.07, 0.06, (0.50, 0, 0.80), mat=A, segs=10)
    hd.box((0.20, 0.23, 0.19), (0.50, -0.02, 0.70), mat=A, bevel=0.055, segs=2)
    hd.box((0.21, 0.07, 0.07), (0.50, -0.125, 0.69), bevel=0.02)       # knuckle bar
    hd.box((0.06, 0.12, 0.09), (0.40, -0.06, 0.72), mat=A, bevel=0.02)  # thumb

    sh.mirrored('Shoulder_R', torso); m.socket('Socket_Shoulder_R', (-0.48, 0, 1.75), m.parts[-1]); shr = m.parts[-1]
    uar = ua.mirrored('UpperArm_R', shr)
    far = fa.mirrored('Forearm_R', uar); m.socket('Socket_Arm_R', (-0.62, 0, 1.02), far)
    hd.mirrored('Hand_R', far)

    # ---------------------------------------------------------------- legs
    th = m.part('Thigh_L', (0.17, 0, 1.00), hips)
    th.box((0.15, 0.17, 0.38), (0.18, 0, 0.81), top=(1.3, 1.3), bevel=0.045)
    th.box((0.03, 0.10, 0.20), (0.275, 0, 0.84), rot=(0, -3, 0), mat=A, bevel=0.01)
    th.cyl(0.085, 0.21, (0.18, 0, 0.62), axis='X', mat=A, segs=14, bevel=0.02)

    shin = m.part('Shin_L', (0.18, 0, 0.62), th)
    shin.box((0.25, 0.30, 0.44), (0.18, 0.01, 0.40), top=(0.62, 0.62), off=(0, -0.01), bevel=0.05)
    shin.box((0.17, 0.09, 0.17), (0.18, -0.115, 0.62), bevel=0.035, top=(0.8, 0.8), rot=(-8, 0, 0))   # knee pad
    shin.box((0.27, 0.32, 0.06), (0.18, 0.01, 0.235), mat=A, bevel=0.02)
    shin.box((0.10, 0.03, 0.16), (0.18, -0.135, 0.40), rot=(-9, 0, 0), mat=E, bevel=0.01)

    ft = m.part('Foot_L', (0.18, 0, 0.17), shin)
    ft.cyl(0.07, 0.20, (0.18, 0, 0.17), axis='X', mat=A, segs=12)
    ft.box((0.25, 0.50, 0.15), (0.18, -0.08, 0.115), top=(0.8, 0.62), off=(0, 0.07), bevel=0.045)
    ft.box((0.28, 0.54, 0.055), (0.18, -0.08, 0.0275), mat=A, bevel=0.015)
    ft.box((0.20, 0.10, 0.07), (0.18, -0.30, 0.10), mat=A, bevel=0.025)  # toe cap

    thr = th.mirrored('Thigh_R', hips)
    shr2 = shin.mirrored('Shin_R', thr)
    ft.mirrored('Foot_R', shr2)

    return m.finish(height=2.0)


if __name__ == '__main__':
    build()
