"""Scrapyard stage props. Pivot at ground centre; fronts face Blender -Y (Unity +Z)."""
import os, sys, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sc_common import *


def junk_robot_a():
    """Giant rusted robot slumped in a sitting pose, head hanging, one arm fallen off. ~13 m tall."""
    m = Model('Prop_JunkRobotA', '#C8642B', '#3F9A93', '#FFD23F', robot=False)
    p = m.part('Prop_JunkRobotA', (0, 0, 0))
    # pelvis + splayed legs resting on the ground, pointing toward the viewer
    p.box((6.0, 4.0, 2.6), (0, 1.0, 1.5), bevel=0.4, top=(0.85, 0.85))
    for sx in (-1, 1):
        p.box((2.4, 4.6, 2.2), (sx * 2.5, -2.4, 1.2), rot=(0, 0, sx * 12), bevel=0.35, mat=A)        # thigh
        p.cyl(1.3, 2.8, (sx * 3.05, -4.9, 1.3), axis='X', rot=(0, 0, sx * 12), segs=10, bevel=0.2)     # knee
        p.box((2.0, 3.8, 1.9), (sx * 3.5, -7.0, 1.0), rot=(0, 0, sx * 12), bevel=0.35, top=(1.1, 1.0))   # shin flat on the ground
        p.box((2.6, 1.3, 3.2), (sx * 4.0, -9.3, 1.6), rot=(sx * 4 + 10, 0, sx * 18), bevel=0.3, mat=A)  # foot, toes up
    # torso slumped forward and to one side
    p.cyl(1.6, 1.6, (0, 1.0, 3.4), segs=10, mat=A, bevel=0.2)
    p.box((5.2, 3.6, 5.6), (0.3, 0.6, 6.6), rot=(-12, 5, 0), top=(1.5, 1.3), bevel=0.6)
    p.cyl(1.5, 0.6, (0.2, -1.55, 6.7), axis='Y', rot=(-12, 5, 0), segs=10, mat=A, bevel=0.15)        # chest hatch
    p.cyl(0.9, 0.8, (0.2, -1.65, 6.7), axis='Y', rot=(-12, 5, 0), segs=10, mat=E, bevel=0.1)
    for i in range(3):
        p.box((3.4, 0.4, 0.35), (0.25, -0.85, 4.6 + i * 0.5), rot=(-12, 5, 0), mat=A, bevel=0.08)
    # shoulders
    p.sphere(2.0, (-4.4, 0.2, 8.6), segs=12, rings=8, mat=A)
    p.sphere(2.0, (5.0, 0.0, 9.2), segs=12, rings=8, mat=A)
    # remaining arm (robot's right) hangs to the ground
    p.cyl(0.9, 4.2, (-5.2, -0.2, 6.2), rot=(8, 10, 0), segs=10)
    p.cyl(1.1, 1.6, (-5.6, -0.5, 4.0), axis='X', segs=10, mat=A, bevel=0.2)
    p.box((1.9, 1.9, 3.6), (-5.9, -1.4, 2.2), rot=(-35, 6, 0), bevel=0.3, top=(0.7, 0.7))
    p.box((2.2, 2.4, 1.2), (-6.1, -2.9, 0.6), rot=(0, 0, 10), bevel=0.3, mat=A)                     # hand on the ground
    # torn left shoulder: dangling cables
    for dx, dz in ((0.0, 0.0), (0.7, 0.3), (-0.5, 0.2)):
        p.rod((6.4 + dx, 0.0, 8.6 + dz), (6.9 + dx * 1.5, -0.3, 5.4 + dz * 3), 0.16, mat=E, segs=6)
    p.cyl(1.2, 0.8, (6.6, 0.0, 8.8), axis='X', rot=(0, -20, 0), segs=10, bevel=0.1)
    # head hanging forward, one dead eye and one flickering
    p.cyl(0.8, 1.2, (0.4, -0.3, 9.8), segs=8, mat=A)
    p.box((3.2, 3.0, 2.6), (0.5, -1.0, 11.3), rot=(-28, 0, 8), bevel=0.5, top=(0.8, 0.8))
    p.box((2.6, 0.5, 0.9), (0.45, -2.45, 10.6), rot=(-28, 0, 8), mat=A, bevel=0.15)                  # jaw
    p.cyl(0.55, 0.4, (-0.35, -2.5, 11.6), axis='Y', rot=(-28, 0, 8), segs=8, mat=E, bevel=0.08)
    p.cyl(0.55, 0.4, (1.25, -2.4, 11.75), axis='Y', rot=(-28, 0, 8), segs=8, mat=A, bevel=0.08)
    p.rod((1.6, -0.2, 12.2), (2.6, 0.6, 14.2), 0.12, mat=A, segs=6)                                  # bent antenna
    p.rod((2.6, 0.6, 14.2), (3.5, 0.6, 14.4), 0.10, mat=A, segs=6)
    p.sphere(0.3, (3.5, 0.6, 14.4), mat=E, segs=8, rings=6)
    return m.finish(tri_budget=8000)


def junk_robot_b():
    """Giant robot buried to the waist, one arm raised to the sky, patchwork plating. ~17 m tall."""
    m = Model('Prop_JunkRobotB', '#4C7BD0', '#B8562A', '#FF5A3C', robot=False)
    p = m.part('Prop_JunkRobotB', (0, 0, 0))
    # scrap mound it is buried in
    p.lathe([(6.5, 0.0), (5.2, 1.2), (3.2, 2.0), (0.0, 2.3)], (0, 0, 0), segs=9, mat=A, scale=(1.15, 0.85, 1))
    random.seed(11)
    for i in range(9):
        a = random.uniform(0, 6.28)
        r = random.uniform(3.0, 5.6)
        s = random.uniform(0.7, 1.4)
        p.box((s * 1.4, s, s * 0.8), (r * math.cos(a) * 1.1, r * math.sin(a) * 0.8, 1.0 + (6 - r) * 0.25),
              rot=(random.uniform(-30, 30), random.uniform(-30, 30), random.uniform(0, 90)), bevel=0.12, mat=(B if i % 3 else A))
    # barrel torso leaning back slightly
    p.cyl(2.2, 3.0, (0, 0, 3.2), segs=12, mat=A, bevel=0.3, rot=(4, 3, 0))
    p.cyl(3.4, 5.6, (0.2, 0.2, 7.2), r2=3.9, segs=12, bevel=0.5, rot=(4, 3, 0))
    for z in (5.4, 9.0):
        p.torus(3.75, 0.3, (0.2, 0.25, z), segs=12, rsegs=6, mat=A, rot=(4, 3, 0))
    p.box((2.6, 0.5, 2.0), (0.2, -3.45, 7.4), rot=(4, 3, 0), mat=A, bevel=0.15)                      # chest gauge panel
    for i in range(3):
        p.cyl(0.32, 0.3, (-0.6 + i * 0.8, -3.75, 7.8), axis='Y', mat=E, segs=8, bevel=0.06)
    p.box((2.0, 0.3, 0.3), (0.2, -3.75, 6.9), mat=B, bevel=0.06)
    # dome head with a cracked visor band
    p.cyl(1.5, 0.9, (0.3, 0.3, 10.4), segs=10, mat=A)
    p.dome(2.4, (0.3, 0.3, 10.7), segs=12, rings=5, scale=(1, 1, 0.9))
    p.box((3.4, 0.8, 0.7), (0.3, -1.75, 11.5), mat=E, bevel=0.15)
    p.box((0.6, 0.9, 0.8), (0.9, -1.8, 11.5), rot=(0, 25, 0), mat=A, bevel=0.1)                      # crack/patch
    p.cyl(0.5, 1.0, (0.3, 0.3, 13.1), mat=A, segs=8)
    # raised left arm reaching for the sky
    p.sphere(1.7, (4.6, 0.3, 9.4), segs=12, rings=8, mat=A)
    p.cyl(1.0, 4.0, (5.7, 0.3, 11.4), rot=(0, 28, 0), segs=10)
    p.cyl(1.2, 1.6, (6.7, 0.3, 13.2), axis='Y', segs=10, mat=A, bevel=0.2)
    p.cyl(0.85, 3.2, (6.4, 0.2, 14.9), r2=1.15, rot=(0, -10, 0), segs=10)
    for i, (dx, tilt) in enumerate(((-0.8, -25), (0.0, 0), (0.8, 25))):                               # three fingers
        p.box((0.5, 0.6, 1.5), (6.1 + dx, 0.2, 17.1 - abs(dx) * 0.4), rot=(0, tilt, 0), bevel=0.12, mat=A)
    p.cyl(1.2, 0.8, (6.15, 0.2, 16.3), segs=10, mat=A, bevel=0.15)
    # right arm broken off at the elbow, hanging
    p.sphere(1.7, (-4.3, 0.2, 9.2), segs=12, rings=8, mat=A)
    p.cyl(1.0, 3.6, (-5.2, 0.0, 7.2), rot=(0, 16, 0), segs=10)
    p.cyl(1.15, 0.5, (-5.72, 0.0, 5.3), rot=(0, 16, 0), segs=10, mat=A, bevel=0.1)
    for dx in (-0.3, 0.3):
        p.rod((-5.75 + dx, 0, 5.2), (-5.6 + dx * 2.5, -0.3, 3.6), 0.14, mat=E, segs=6)
    return m.finish(tri_budget=8000)


def scrap_pile():
    m = Model('Prop_ScrapPile', '#D9902F', '#5B6577', '#39D5C9', robot=False)
    p = m.part('Prop_ScrapPile', (0, 0, 0))
    p.lathe([(2.4, 0.0), (2.0, 0.5), (1.2, 1.1), (0.0, 1.5)], (0, 0, 0), segs=8, mat=A, scale=(1.2, 0.8, 1))
    random.seed(4)
    for i in range(30):
        a = random.uniform(0, 6.28)
        r = random.uniform(0.3, 2.3)
        z = max(0.5, 0.25 + (2.4 - r) * 0.55 + random.uniform(-0.1, 0.15))
        s = random.uniform(0.45, 0.9)
        rot = (random.uniform(-40, 40), random.uniform(-40, 40), random.uniform(0, 180))
        loc = (r * math.cos(a) * 1.2, r * math.sin(a) * 0.8, z)
        k = i % 5
        if k == 0:
            p.box((s * 1.5, s, s * 0.7), loc, rot=rot, bevel=0.06)
        elif k == 1:
            p.cyl(s * 0.5, s * 1.4, loc, rot=rot, segs=8, bevel=0.04, mat=A)             # barrel / pipe
        elif k == 2:
            p.torus(s * 0.5, s * 0.2, loc, rot=rot, segs=10, rsegs=6, mat=A)             # tyre
        elif k == 3:
            p.cyl(s * 0.6, s * 0.2, loc, rot=rot, segs=8, bevel=0.03, mat=(E if i % 2 else B))  # gear / plate
        else:
            p.box((s * 2.0, s * 0.25, s * 0.25), loc, rot=rot, bevel=0.03, mat=B)        # girder
    # hero bits: a discarded robot head and a bent sign
    p.box((0.8, 0.75, 0.7), (-0.5, -0.9, 1.25), rot=(-15, 10, 25), bevel=0.15, top=(0.85, 0.85))
    p.box((0.55, 0.1, 0.16), (-0.42, -1.25, 1.33), rot=(-15, 10, 25), mat=E, bevel=0.03)
    p.rod((1.5, 0.2, 0.9), (2.0, 0.1, 2.6), 0.05, mat=A, segs=6)
    p.box((0.9, 0.06, 0.6), (2.02, 0.1, 2.55), rot=(0, -16, 12), mat=E, bevel=0.02)
    return m.finish()


def crane():
    m = Model('Prop_Crane', '#F2B705', '#39414F', '#FF4D3A', robot=False)
    p = m.part('Prop_Crane', (0, 0, 0))
    p.box((3.4, 3.4, 0.6), (0, 0, 0.3), mat=A, bevel=0.12)                               # concrete foot
    # lattice mast: four legs + cross braces
    H = 9.0
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.rod((sx * 0.8, sy * 0.8, 0.6), (sx * 0.8, sy * 0.8, H), 0.11, mat=B, segs=6)
    n = 5
    for i in range(n):
        z0 = 0.6 + (H - 0.6) * i / n
        z1 = 0.6 + (H - 0.6) * (i + 1) / n
        for sy in (-1, 1):
            a, b = (-0.8, 0.8) if i % 2 else (0.8, -0.8)
            p.rod((a, sy * 0.8, z0), (b, sy * 0.8, z1), 0.06, mat=B, segs=5)
            p.rod((sy * 0.8, a, z0), (sy * 0.8, b, z1), 0.06, mat=B, segs=5)
        p.box((1.8, 1.8, 0.12), (0, 0, z1), mat=A, bevel=0.03)
    p.cyl(1.1, 0.5, (0, 0, H + 0.25), segs=12, mat=A, bevel=0.08)                         # slewing ring
    arm = m.part('Crane_Arm', (0, 0, H + 0.5), p)                                          # swings around Z (Unity Y)
    Z = H + 0.5
    arm.box((1.8, 2.2, 1.7), (0, -0.2, Z + 0.85), bevel=0.2, top=(0.9, 0.8))               # operator cab
    arm.box((1.5, 0.12, 0.8), (0, -1.22, Z + 1.0), mat=E, bevel=0.03, rot=(-6, 0, 0))      # cab window (glows)
    arm.box((1.6, 2.6, 1.2), (0, 0.0, Z + 0.6), mat=A, bevel=0.12)
    # jib along +X, counter-jib along -X
    for sy in (-1, 1):
        arm.rod((0.6, sy * 0.45, Z + 1.3), (9.5, sy * 0.25, Z + 1.3), 0.09, mat=B, segs=6)
        arm.rod((-0.6, sy * 0.45, Z + 1.3), (-3.6, sy * 0.45, Z + 1.3), 0.09, mat=B, segs=6)
    arm.rod((0.6, 0, Z + 2.5), (9.5, 0, Z + 1.55), 0.09, mat=B, segs=6)
    k = 8
    for i in range(k):
        x0 = 0.6 + 8.9 * i / k
        x1 = 0.6 + 8.9 * (i + 1) / k
        zt0 = Z + 2.5 - 0.95 * i / k
        zt1 = Z + 2.5 - 0.95 * (i + 1) / k
        for sy in (-1, 1):
            arm.rod((x0, sy * 0.42, Z + 1.3), (x1, 0, zt1), 0.045, mat=B, segs=5)
        arm.rod((x0, 0, zt0), (x0, 0.0, Z + 1.3), 0.04, mat=B, segs=5)
    arm.rod((0, 0, Z + 1.7), (0, 0, Z + 3.4), 0.12, mat=B, segs=6)                         # tower peak
    arm.rod((0, 0, Z + 3.4), (6.5, 0, Z + 1.9), 0.035, mat=A, segs=5)                      # tie cables
    arm.rod((0, 0, Z + 3.4), (-3.4, 0, Z + 1.35), 0.035, mat=A, segs=5)
    arm.sphere(0.16, (0, 0, Z + 3.45), mat=E, segs=8, rings=6)                             # beacon
    arm.box((1.6, 1.5, 1.3), (-3.2, 0, Z + 0.95), mat=A, bevel=0.15)                       # counterweight
    # trolley, cable and electromagnet with a caught car door
    arm.box((0.9, 0.8, 0.3), (7.2, 0, Z + 1.1), mat=A, bevel=0.06)
    arm.rod((7.2, 0, Z + 1.0), (7.2, 0, Z - 3.6), 0.04, mat=A, segs=5)
    arm.cyl(0.25, 0.4, (7.2, 0, Z - 3.7), mat=A, segs=8, bevel=0.05)
    arm.cyl(0.95, 0.4, (7.2, 0, Z - 4.1), segs=12, bevel=0.08, mat=E)
    arm.cyl(1.0, 0.12, (7.2, 0, Z - 4.3), segs=12, bevel=0.03, mat=A)
    arm.box((1.4, 1.0, 0.14), (7.3, 0.1, Z - 4.45), rot=(8, -6, 20), bevel=0.04)
    return m.finish()


def _car(p, loc, rot_z, mat, squash=1.0, tilt=(0, 0)):
    """Chunky cartoon car wreck, about 4.2 x 1.8 x 1.3 m, built around loc (bottom centre)."""
    M = trs(loc, (tilt[0], tilt[1], rot_z))

    def T(v):
        return tuple(M @ Vector(v))
    r = (tilt[0], tilt[1], rot_z)
    p.box((4.2, 1.8, 0.62 * squash), T((0, 0, 0.50 * squash)), rot=r, bevel=0.14, mat=mat)
    p.box((2.3, 1.6, 0.55 * squash), T((-0.2, 0, 1.03 * squash)), rot=r, bevel=0.14, mat=mat, top=(0.72, 0.85))
    p.box((1.75, 1.64, 0.30 * squash), T((-0.2, 0, 1.03 * squash)), rot=r, bevel=0.05, mat=A)             # windows band
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.cyl(0.36, 0.26, T((sx * 1.35, sy * 0.82, 0.34 * squash)), rot=(tilt[0], tilt[1], rot_z + 90), axis='X', segs=10, mat=A, bevel=0.06)
        p.box((0.12, 0.42, 0.16), T((2.08, sx * 0.55, 0.56 * squash)), rot=r, mat=E, bevel=0.03)          # headlights
    p.box((0.16, 1.9, 0.18), T((2.1, 0, 0.30 * squash)), rot=r, mat=A, bevel=0.04)                        # bumpers
    p.box((0.16, 1.9, 0.18), T((-2.1, 0, 0.30 * squash)), rot=r, mat=A, bevel=0.04)


def car_stack():
    m = Model('Prop_CarStack', '#E84A5F', '#2E3440', '#FFD86B', robot=False)
    p = m.part('Prop_CarStack', (0, 0, 0))
    _car(p, (0, 0, 0.0), 0, B, 0.8)
    _car(p, (0.25, 0.05, 1.02), 187, A, 0.75, tilt=(0, 3))
    _car(p, (-0.2, -0.05, 1.98), 8, B, 0.7, tilt=(4, -4))
    _car(p, (0.5, 0.1, 2.9), 196, B, 0.8, tilt=(-5, 9))
    p.box((0.5, 0.5, 0.5), (2.6, 0.5, 0.25), rot=(0, 0, 30), bevel=0.06, mat=A)          # loose crushed cube
    p.torus(0.34, 0.14, (-2.6, -0.5, 0.14), segs=10, rsegs=6, mat=A)                     # loose tyre
    return m.finish()


def fence():
    """4 m wide scrap fence segment that tiles along X."""
    m = Model('Prop_Fence', '#7FB069', '#4A4E5A', '#FFB52E', robot=False)
    p = m.part('Prop_Fence', (0, 0, 0))
    random.seed(7)
    for x in (-2.0, 0.0, 2.0):
        p.box((0.16, 0.16, 2.9), (x, 0, 1.45), mat=A, bevel=0.03)
        p.box((0.24, 0.24, 0.12), (x, 0, 2.9), mat=A, bevel=0.03)
    for z in (0.5, 2.1):
        p.box((4.0, 0.08, 0.12), (0, 0.05, z), mat=A, bevel=0.02)
    # corrugated sheets of uneven height, a couple of them recoloured patches
    x = -1.96
    i = 0
    while x < 1.94:
        w = 0.28
        h = random.uniform(2.2, 2.75)
        tilt = random.uniform(-2.5, 2.5)
        mat = B if (i % 5 not in (2,)) else A
        p.box((w, 0.07 if i % 2 else 0.11, h), (x + w / 2, -0.05, h / 2 + 0.04), rot=(0, tilt, 0), bevel=0.02, mat=mat)
        x += w
        i += 1
    # barbed coil on top
    n = 16
    for k in range(n):
        x0 = -2.0 + 4.0 * k / n
        p.torus(0.17, 0.018, (x0 + 0.125, 0.0, 2.95), axis='X', rot=(0, 0, 20), segs=8, rsegs=4, mat=A)
    # hazard sign
    p.box((0.8, 0.05, 0.6), (0.9, -0.13, 1.5), rot=(0, -6, 0), mat=E, bevel=0.03)
    p.poly([(-0.2, -0.17), (0.0, 0.2), (0.2, -0.17)], 0.04, plane='XZ', loc=(0.9, -0.16, 1.5), rot=(0, -6, 0), mat=A, bevel=0.01)
    return m.finish()


ALL = {'junkrobota': junk_robot_a, 'junkrobotb': junk_robot_b, 'scrappile': scrap_pile, 'crane': crane,
       'carstack': car_stack, 'fence': fence}

if __name__ == '__main__':
    for k in (sys.argv[1:] or ALL):
        ALL[k]()
