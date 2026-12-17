"""Arena stage props. Pivot at ground centre; fronts face Blender -Y (Unity +Z)."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sc_common import *


def crowd_bot():
    """1.5 m cheering spectator. Children Arm_L / Arm_R pivot at the shoulders (hang down at rest)."""
    m = Model('Prop_CrowdBot', '#2EC4FF', '#22263A', '#FFE14D', robot=False)
    p = m.part('Prop_CrowdBot', (0, 0, 0))
    p.lathe([(0.26, 0.0), (0.26, 0.06), (0.14, 0.22), (0.10, 0.40)], (0, 0, 0), segs=10, mat=A)          # cone base
    p.lathe([(0.0, 0.36), (0.20, 0.38), (0.30, 0.56), (0.32, 0.80), (0.26, 0.98), (0.0, 1.0)], (0, 0, 0), segs=12, sharp=40)   # barrel body
    p.torus(0.315, 0.03, (0, 0, 0.70), segs=12, rsegs=6, mat=A)
    p.box((0.26, 0.05, 0.14), (0, -0.30, 0.84), mat=A, bevel=0.02, rot=(8, 0, 0))                        # chest speaker
    for dx in (-0.07, 0, 0.07):
        p.box((0.03, 0.02, 0.09), (dx, -0.325, 0.84), mat=E, bevel=0.005, rot=(8, 0, 0))
    p.cyl(0.07, 0.72, (0, 0, 0.90), axis='X', mat=A, segs=8)                                             # shoulder bar
    p.cyl(0.08, 0.10, (0, 0, 1.03), mat=A, segs=8)
    p.dome(0.24, (0, 0, 1.08), segs=12, rings=4, scale=(1, 1, 1.05))                                     # dome head
    p.cyl(0.245, 0.05, (0, 0, 1.085), segs=12, mat=A, bevel=0.012)
    for sx in (-1, 1):
        p.cyl(0.06, 0.05, (sx * 0.09, -0.205, 1.19), axis='Y', mat=E, segs=8, bevel=0.01)                # eyes
    p.box((0.16, 0.03, 0.03), (0, -0.235, 1.12), mat=E, bevel=0.008)                                     # smile
    p.rod((0, 0, 1.32), (0.03, 0, 1.47), 0.012, mat=A, segs=6)
    p.sphere(0.035, (0.03, 0, 1.47), mat=E, segs=8, rings=6)
    for sx, nm in ((1, 'Arm_L'), (-1, 'Arm_R')):
        a = m.part(nm, (sx * 0.38, 0, 0.90), p)
        a.sphere(0.085, (sx * 0.39, 0, 0.90), mat=B, segs=8, rings=6)
        a.cyl(0.04, 0.34, (sx * 0.40, 0, 0.72), mat=A, segs=8)
        a.box((0.13, 0.15, 0.15), (sx * 0.40, 0, 0.50), bevel=0.04)                                      # mitt
        a.box((0.14, 0.04, 0.10), (sx * 0.40, -0.09, 0.47), mat=E, bevel=0.012)                          # glow-stick palm
    return m.finish()


def pylon():
    """Neon light tower, 9 m."""
    m = Model('Prop_ArenaPylon', '#2B2F45', '#C9D1E8', '#FF2BD6', robot=False)
    p = m.part('Prop_ArenaPylon', (0, 0, 0))
    p.cyl(1.0, 0.5, (0, 0, 0.25), r2=0.8, segs=8, bevel=0.08, mat=A)
    p.cyl(0.55, 7.2, (0, 0, 4.1), r2=0.32, segs=8, bevel=0.05)
    for i, z in enumerate((1.2, 2.4, 3.6, 4.8, 6.0, 7.2)):
        r = 0.55 - 0.23 * (z - 0.5) / 7.2
        p.torus(r + 0.10, 0.07, (0, 0, z), segs=8, rsegs=6, mat=E)                                        # neon rings
    for k in range(4):                                                                                    # vertical neon fins
        a = math.radians(45 + k * 90)
        p.box((0.06, 0.26, 5.6), (0.62 * math.cos(a) * 0.72, 0.62 * math.sin(a) * 0.72, 4.0), rot=(0, 0, 45 + k * 90 + 90), mat=A, bevel=0.02)
    p.cyl(0.6, 0.35, (0, 0, 7.85), segs=8, bevel=0.06, mat=A)
    p.lathe([(0.0, 0.0), (0.5, 0.15), (0.75, 0.55), (0.0, 0.9)], (0, 0, 8.0), segs=8, mat=E, sharp=30)    # beacon crystal
    for sx in (-1, 1):                                                                                    # spotlights
        p.rod((sx * 0.4, 0, 7.8), (sx * 1.2, -0.2, 7.9), 0.06, mat=A, segs=6)
        p.cyl(0.32, 0.5, (sx * 1.3, -0.4, 7.75), r2=0.2, axis='Y', rot=(25, 0, sx * -15), segs=8, bevel=0.04)
        p.cyl(0.26, 0.04, (sx * 1.36, -0.63, 7.64), axis='Y', rot=(25, 0, sx * -15), segs=8, bevel=0, mat=E)
    return m.finish()


def jumbotron():
    m = Model('Prop_Jumbotron', '#30344C', '#F2545B', '#42E8FF', robot=False)
    p = m.part('Prop_Jumbotron', (0, 0, 0))
    for sx in (-1, 1):                                                                                    # truss legs
        p.box((1.2, 1.2, 0.4), (sx * 3.4, 0.2, 0.2), bevel=0.08)
        for dx in (-0.3, 0.3):
            for dy in (-0.3, 0.3):
                p.rod((sx * 3.4 + dx, 0.2 + dy, 0.4), (sx * 3.4 + dx, 0.2 + dy, 4.6), 0.07, mat=A, segs=6)
        for i in range(4):
            z0, z1 = 0.4 + i * 1.05, 0.4 + (i + 1) * 1.05
            a, b = (-0.3, 0.3) if i % 2 else (0.3, -0.3)
            p.rod((sx * 3.4 + a, -0.1, z0), (sx * 3.4 + b, -0.1, z1), 0.045, mat=A, segs=5)
    p.box((9.2, 1.0, 5.2), (0, 0.2, 7.0), bevel=0.2)                                                      # housing
    p.box((8.4, 0.2, 4.4), (0, -0.33, 7.0), mat=E, bevel=0.06)                                            # screen
    # "VS" style graphic blocks on the screen (in accent colour, slightly proud)
    p.poly([(-3.6, 5.3), (-0.5, 5.3), (-1.4, 8.7), (-3.6, 8.7)], 0.08, plane='XZ', loc=(0, -0.45, 0), mat=A, bevel=0.02)
    p.poly([(0.6, 5.3), (3.6, 5.3), (3.6, 8.7), (-0.3, 8.7)], 0.08, plane='XZ', loc=(0, -0.45, 0), mat=B, bevel=0.02)
    p.poly([(-0.9, 6.1), (-0.2, 6.1), (0.5, 7.9), (-0.2, 7.9)], 0.10, plane='XZ', loc=(0, -0.48, 0), mat=E, bevel=0.02)
    p.box((9.5, 1.1, 0.35), (0, 0.2, 9.7), mat=A, bevel=0.08)                                             # marquee
    for i in range(9):
        p.sphere(0.14, (-4.0 + i * 1.0, -0.38, 9.7), mat=E, segs=6, rings=4)                              # bulbs
    for sx in (-1, 1):                                                                                    # speaker stacks
        p.box((1.0, 0.9, 2.6), (sx * 5.2, 0.2, 7.0), bevel=0.1)
        for z in (6.3, 7.6):
            p.cyl(0.36, 0.14, (sx * 5.2, -0.27, z), axis='Y', mat=A, segs=10, bevel=0.03)
            p.cyl(0.14, 0.18, (sx * 5.2, -0.27, z), axis='Y', mat=E, segs=8, bevel=0.03)
    return m.finish()


def arena_stand():
    """10 m wide tiered bleacher segment; tiers rise toward the back (+Y). Tiles along X."""
    m = Model('Prop_ArenaStand', '#3A3F5C', '#F2545B', '#FFD23F', robot=False)
    p = m.part('Prop_ArenaStand', (0, 0, 0))
    tiers, depth, rise = 5, 1.1, 0.75
    p.box((10.0, 0.3, 1.5), (0, -0.15, 0.75), bevel=0.05)                                                 # front wall
    p.box((10.0, 0.12, 0.18), (0, -0.33, 1.2), mat=E, bevel=0.03)                                         # neon strip
    for k in range(5):                                                                                    # hazard chevrons
        p.poly([(-0.6, 0.25), (-0.2, 0.25), (0.2, 0.85), (-0.2, 0.85)], 0.05, plane='XZ', loc=(-4.0 + k * 2.0, -0.31, 0), mat=A, bevel=0.01)
    for i in range(tiers):
        y = i * depth + depth / 2
        h = 1.0 + (i + 1) * rise
        p.box((10.0, depth, h), (0, y, h / 2), bevel=0.04)
        p.box((10.0, 0.08, 0.10), (0, y - depth / 2 + 0.02, h + 0.0), mat=E if i % 2 == 0 else A, bevel=0.02)  # step edge trim
        for j in range(8):                                                                                # seats
            x = -4.5 + j * 1.0 + (0.5 if j >= 4 else 0)
            p.box((0.7, 0.5, 0.12), (x, y + 0.05, h + 0.36), mat=A, bevel=0.03)
            p.box((0.7, 0.12, 0.55), (x, y + 0.34, h + 0.62), mat=A, bevel=0.03, rot=(-8, 0, 0))
            p.box((0.08, 0.08, 0.32), (x, y + 0.05, h + 0.16), bevel=0.01)
    top = 1.0 + tiers * rise
    p.box((10.0, 0.25, top + 1.4), (0, tiers * depth + 0.125, (top + 1.4) / 2), bevel=0.05)               # back wall
    p.box((10.0, 0.12, 0.2), (0, tiers * depth - 0.02, top + 1.2), mat=E, bevel=0.03)
    for sx in (-1, 1):                                                                                    # side rails
        p.rod((sx * 4.95, 0.0, 1.9), (sx * 4.95, tiers * depth, top + 1.0), 0.05, mat=A, segs=6)
        for i in range(tiers + 1):
            y = i * depth
            p.rod((sx * 4.95, y, 1.0 + i * rise), (sx * 4.95, y, 1.9 + i * rise * (top - 0.9) / (tiers * rise)), 0.04, mat=A, segs=5)
    return m.finish()


ALL = {'crowdbot': crowd_bot, 'pylon': pylon, 'jumbotron': jumbotron, 'stand': arena_stand}

if __name__ == '__main__':
    for k in (sys.argv[1:] or ALL):
        ALL[k]()
