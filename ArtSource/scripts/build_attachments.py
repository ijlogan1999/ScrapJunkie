"""Upgrade attachments. Origin = mount point; Blender Z up (Unity Y up) when mounted.
Back-mounted items extend toward +Y (robot's back); arm items are symmetric in X so they fit either arm."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sc_common import *

STEEL, DARK = '#9AA6BC', '#2A2F3C'


def boosters():
    m = Model('Att_Boosters', STEEL, DARK, '#FF7A1A', robot=False)
    p = m.part('Att_Boosters', (0, 0, 0))
    p.box((0.40, 0.08, 0.34), (0, 0.04, 0.0), mat=A, bevel=0.025)                       # mount plate
    p.box((0.16, 0.14, 0.22), (0, 0.13, 0.02), bevel=0.03)                               # fuel block
    p.cyl(0.035, 0.04, (0, 0.21, 0.04), axis='Y', mat=E, segs=8, bevel=0.008)
    for sx in (-1, 1):
        x = sx * 0.17
        p.cyl(0.095, 0.40, (x, 0.17, 0.0), segs=12, bevel=0.02)
        p.lathe([(0.095, 0.0), (0.07, 0.08), (0.0, 0.17)], (x, 0.17, 0.20), segs=12, mat=A)        # nose cone
        p.torus(0.097, 0.018, (x, 0.17, 0.08), mat=A, segs=12, rsegs=6)
        p.lathe([(0.06, 0.0), (0.115, -0.13), (0.10, -0.13), (0.05, -0.02)], (x, 0.17, -0.20), segs=12, mat=A, sharp=40)  # nozzle bell
        p.cyl(0.085, 0.02, (x, 0.17, -0.325), mat=E, segs=12, bevel=0)                  # exhaust glow
        p.poly([(0.24, 0.06), (0.38, -0.20), (0.24, -0.16)], 0.025, loc=(x, 0, 0), mat=A, bevel=0.008)    # back fin
        p.poly([(sx * 0.09, 0.02), (sx * 0.20, -0.20), (sx * 0.09, -0.16)], 0.025, plane='XZ', loc=(x, 0.17, 0), mat=A, bevel=0.008)
    return m.finish()


def grapple_claw():
    m = Model('Att_GrappleClaw', STEEL, DARK, '#B4FF2B', robot=False)
    p = m.part('Att_GrappleClaw', (0, 0, 0))
    p.box((0.10, 0.22, 0.34), (0, 0, -0.02), mat=A, bevel=0.03)                          # mount saddle
    p.cyl(0.11, 0.12, (0, 0, 0.12), axis='X', segs=12, bevel=0.02)                       # cable drum
    for sx in (-1, 1):
        p.cyl(0.13, 0.02, (sx * 0.065, 0, 0.12), axis='X', segs=12, mat=A, bevel=0.005)
    p.cyl(0.05, 0.15, (0, 0, 0.12), axis='X', segs=8, mat=E, bevel=0.01)
    p.cyl(0.075, 0.30, (0, 0, -0.10), segs=10, bevel=0.02)                               # launch tube
    p.torus(0.078, 0.016, (0, 0, -0.20), mat=A, segs=10, rsegs=6)
    p.torus(0.078, 0.016, (0, 0, -0.02), mat=E, segs=10, rsegs=6)
    c = m.part('Claw', (0, 0, -0.25), p)                                                 # the part that fires
    c.cyl(0.06, 0.08, (0, 0, -0.28), mat=A, segs=10, bevel=0.015)
    for i in range(3):
        prong = [(0.03, -0.30), (0.13, -0.36), (0.15, -0.46), (0.06, -0.58), (0.085, -0.46), (0.07, -0.40), (0.0, -0.36)]
        c.poly(prong, 0.05, rot=(0, 0, i * 120), bevel=0.012)
        c.poly([(0.085, -0.50), (0.06, -0.58), (0.105, -0.52)], 0.055, rot=(0, 0, i * 120), mat=E, bevel=0.005)
    return m.finish()


def turret():
    m = Model('Att_Turret', STEEL, DARK, '#FF3B3B', robot=False)
    p = m.part('Att_Turret', (0, 0, 0))
    for i in range(3):                                                                    # tripod
        a = math.radians(90 + i * 120)
        c, s = math.cos(a), math.sin(a)
        p.rod((0.05 * c, 0.05 * s, 0.30), (0.30 * c, 0.30 * s, 0.03), 0.03, mat=A, segs=8)
        p.cyl(0.07, 0.04, (0.31 * c, 0.31 * s, 0.02), segs=8, bevel=0.01)
    p.cyl(0.08, 0.22, (0, 0, 0.30), segs=10, bevel=0.02, mat=A)
    p.cyl(0.13, 0.05, (0, 0, 0.42), segs=12, bevel=0.015)
    h = m.part('Turret_Head', (0, 0, 0.45), p)                                           # swivels around Z (Unity Y)
    h.box((0.30, 0.34, 0.20), (0, 0.0, 0.56), top=(0.8, 0.75), off=(0, 0.03), bevel=0.05)
    h.cyl(0.06, 0.05, (0, -0.17, 0.60), axis='Y', mat=A, segs=10, bevel=0.01)
    h.cyl(0.04, 0.07, (0, -0.17, 0.60), axis='Y', mat=E, segs=8, bevel=0.01)             # eye
    for sx in (-1, 1):
        h.cyl(0.07, 0.16, (sx * 0.19, -0.02, 0.54), axis='Y', mat=A, segs=10, bevel=0.015)  # gun pods
        h.cyl(0.035, 0.30, (sx * 0.19, -0.24, 0.54), axis='Y', mat=A, segs=8, bevel=0.008)
        h.cyl(0.048, 0.06, (sx * 0.19, -0.38, 0.54), axis='Y', segs=8, bevel=0.01)
        h.cyl(0.028, 0.02, (sx * 0.19, -0.412, 0.54), axis='Y', mat=E, segs=8, bevel=0)
    h.rod((0.08, 0.12, 0.64), (0.10, 0.16, 0.82), 0.008, mat=A, segs=6)
    h.sphere(0.018, (0.10, 0.16, 0.82), mat=E, segs=6, rings=4)
    return m.finish()


def magnet_arms():
    m = Model('Att_MagnetArms', '#E23B3B', STEEL, '#35F0FF', robot=False)
    p = m.part('Att_MagnetArms', (0, 0, 0))
    p.box((0.10, 0.24, 0.16), (0, 0, 0.04), mat=A, bevel=0.03)                           # mount saddle
    # horseshoe: arc + two legs pointing down the forearm
    n = 10
    outer = [(0.17 * math.cos(math.pi * i / n), 0.10 + 0.17 * math.sin(math.pi * i / n)) for i in range(n + 1)]
    inner = [(0.08 * math.cos(math.pi * i / n), 0.10 + 0.08 * math.sin(math.pi * i / n)) for i in range(n, -1, -1)]
    shape = [(0.17, -0.16)] + outer + [(-0.17, -0.16), (-0.08, -0.16)] + inner + [(0.08, -0.16)]
    p.poly(shape, 0.12, bevel=0.007)
    for sy in (-1, 1):
        p.box((0.13, 0.10, 0.10), (0, sy * 0.125, -0.20), mat=A, bevel=0.02)             # steel pole tips
        p.box((0.135, 0.105, 0.02), (0, sy * 0.125, -0.145), mat=E, bevel=0.004)
    bolt = [(-0.075, -0.20), (-0.03, -0.17), (0.0, -0.215), (0.03, -0.175), (0.075, -0.205), (0.03, -0.20), (0.0, -0.24), (-0.03, -0.195)]
    p.poly(bolt, 0.02, mat=E, bevel=0.0)                                                 # arc between the poles
    return m.finish()


def armor_plating():
    m = Model('Att_ArmorPlating', STEEL, DARK, '#FFD23F', robot=False)
    p = m.part('Att_ArmorPlating', (0, 0, 0))
    # layered pauldron shells that drop over the shoulder (mount point = top of the shoulder)
    for i, (r, z, mat) in enumerate(((0.30, -0.16, A), (0.26, -0.09, B), (0.20, -0.02, A))):
        prof = [(r * math.cos(math.radians(a)), r * 0.75 * math.sin(math.radians(a))) for a in (10, 30, 50, 70)] + [(0.0, r * 0.75)]
        prof = [(r * 0.97, 0.0)] + prof
        p.lathe(prof, (0, 0, z), segs=12, mat=mat, scale=(1.0, 1.1, 1), sharp=40)
    p.lathe([(0.07, 0.0), (0.05, 0.05), (0.0, 0.20)], (0, 0, 0.12), segs=8, mat=B)        # spike
    p.torus(0.07, 0.02, (0, 0, 0.125), mat=E, segs=8, rsegs=6)
    for i in range(6):
        a = math.radians(i * 60 + 30)
        p.sphere(0.028, (0.275 * math.cos(a), 0.30 * math.sin(a), -0.10), mat=E, segs=6, rings=4)   # rivets
    return m.finish()


def emp_emitter():
    m = Model('Att_EmpEmitter', STEEL, DARK, '#5AA9FF', robot=False)
    p = m.part('Att_EmpEmitter', (0, 0, 0))
    p.cyl(0.13, 0.05, (0, 0, 0.025), r2=0.10, segs=12, mat=A, bevel=0.012)
    p.cyl(0.045, 0.24, (0, 0, 0.16), segs=8, mat=A)
    for i in range(4):                                                                    # coil
        p.torus(0.085 - i * 0.008, 0.02, (0, 0, 0.08 + i * 0.05), segs=12, rsegs=6)
    p.sphere(0.075, (0, 0, 0.33), mat=E, segs=12, rings=8)
    p.torus(0.11, 0.014, (0, 0, 0.33), mat=A, segs=12, rsegs=6, rot=(20, 0, 0))
    for i in range(3):
        a = math.radians(i * 120 + 90)
        c, s = math.cos(a), math.sin(a)
        p.rod((0.10 * c, 0.10 * s, 0.04), (0.16 * c, 0.16 * s, 0.20), 0.012, mat=A, segs=6)
        p.rod((0.16 * c, 0.16 * s, 0.20), (0.11 * c, 0.11 * s, 0.30), 0.012, r2=0.004, mat=B, segs=6)
        p.sphere(0.02, (0.16 * c, 0.16 * s, 0.20), mat=E, segs=6, rings=4)
    return m.finish()


ALL = {'boosters': boosters, 'grappleclaw': grapple_claw, 'turret': turret, 'magnetarms': magnet_arms,
       'armorplating': armor_plating, 'empemitter': emp_emitter}

if __name__ == '__main__':
    for k in (sys.argv[1:] or ALL):
        ALL[k]()
