"""HiveDrone (Hive's minion) and Fx_Mine (Signal's proximity mine)."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sc_common import *
from build_hive import egg


def build_hivedrone():
    m = Model('HiveDrone', '#FF8A00', '#1C1C24', '#FFC93C', robot=False)
    d = m.part('HiveDrone', (0, 0, 0))
    # striped bee body, long axis front(-Y) to back(+Y); built upright then laid down via lathe axis
    bands = [(-1, -0.55, A), (-0.55, -0.15, B), (-0.15, 0.25, A), (0.25, 0.62, B), (0.62, 1.0, A)]
    for t0, t1, mat in bands:
        prof = [(0.15 * math.sqrt(max(0, 1 - t * t)), t * 0.21) for t in [t0 + (t1 - t0) * i / 3 for i in range(4)]]
        d.lathe(prof, (0, 0.02, 0), axis='Y', segs=12, mat=mat, sharp=50)
    d.lathe([(0.05, 0.0), (0.035, 0.05), (0.0, 0.12)], (0, 0.20, -0.01), axis='Y', rot=(-12, 0, 0), segs=8, mat=A)     # stinger
    d.cyl(0.085, 0.05, (0, -0.165, 0.01), axis='Y', mat=A, segs=10, bevel=0.012)                                       # eye bezel
    d.sphere(0.065, (0, -0.185, 0.01), scale=(1, 0.55, 1), mat=E, segs=10, rings=8)                                    # single lens
    for sx in (-1, 1):
        d.rod((sx * 0.05, -0.12, 0.10), (sx * 0.09, -0.20, 0.19), 0.01, mat=A, segs=6)                                 # antennae
        d.sphere(0.022, (sx * 0.09, -0.20, 0.19), mat=E, segs=8, rings=6)
        d.box((0.035, 0.07, 0.05), (sx * 0.085, 0.0, -0.13), mat=A, bevel=0.012)                                       # landing feet
        d.cyl(0.025, 0.06, (sx * 0.10, 0.02, 0.13), mat=A, segs=8)                                                     # rotor hub
    for sx, nm in ((1, 'Wing_L'), (-1, 'Wing_R')):
        w = m.part(nm, (sx * 0.10, 0.02, 0.16), d)
        w.lathe([(0.0, 0.0), (0.145, 0.0), (0.15, 0.008), (0.0, 0.014)], (sx * 0.10, 0.02, 0.16), segs=12, mat=E,
                scale=(1.0, 0.75, 1), rot=(0, sx * 8, 0))
        w.cyl(0.03, 0.03, (sx * 0.10, 0.02, 0.165), mat=A, segs=8, bevel=0.006)
    # centre the pivot on the body and size to 0.5 m
    return m.finish()


def build_mine():
    m = Model('Fx_Mine', '#F1F1F6', '#B5179E', '#FF4DB8', robot=False)
    d = m.part('Fx_Mine', (0, 0, 0))
    d.lathe([(0.11, 0.0), (0.165, 0.035), (0.165, 0.085), (0.11, 0.125), (0.0, 0.125)], (0, 0, 0.02), segs=12, sharp=30)
    d.torus(0.165, 0.022, (0, 0, 0.08), mat=A, segs=12, rsegs=6)
    d.dome(0.075, (0, 0, 0.135), mat=E, segs=12, rings=4)
    d.torus(0.08, 0.016, (0, 0, 0.142), mat=A, segs=12, rsegs=6)
    for i in range(6):
        a = math.radians(i * 60)
        c, s = math.cos(a), math.sin(a)
        d.rod((0.15 * c, 0.15 * s, 0.08), (0.20 * c, 0.20 * s, 0.08), 0.028, r2=0.012, mat=A, segs=6)                 # contact horns
        d.sphere(0.016, (0.20 * c, 0.20 * s, 0.08), mat=E, segs=6, rings=4)
    for i in range(3):
        a = math.radians(i * 120 + 30)
        d.rod((0.09 * math.cos(a), 0.09 * math.sin(a), 0.05), (0.16 * math.cos(a), 0.16 * math.sin(a), 0.0), 0.02, mat=A, segs=6)  # feet
    d.rod((0.05, 0.05, 0.14), (0.07, 0.07, 0.25), 0.007, mat=A, segs=6)                                               # aerial
    d.sphere(0.014, (0.07, 0.07, 0.25), mat=E, segs=6, rings=4)
    return m.finish()


if __name__ == '__main__':
    which = sys.argv[1:] or ['hivedrone', 'mine']
    if 'hivedrone' in which:
        build_hivedrone()
    if 'mine' in which:
        build_mine()
