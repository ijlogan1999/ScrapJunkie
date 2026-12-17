"""Shared helpers for SCRAP CIRCUIT procedural models (headless Blender / bpy module).

Conventions (see docs/ART_CONTRACT.md):
  * Blender Z up, robots face -Y, robot's own left (_L) is +X.
  * All geometry is authored in WORLD coordinates; each Part has a pivot (world).
    On finalize the mesh is shifted so the object origin sits on the pivot and the
    object gets location = pivot - parent pivot, rotation 0, scale 1.
"""
import bpy, bmesh, math, os, json, sys
from mathutils import Vector, Matrix, Euler

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
BLEND_DIR = os.path.join(ROOT, 'ArtSource', 'blend')
PREVIEW_DIR = os.path.join(ROOT, 'ArtSource', 'previews')
REPORT_DIR = os.path.join(ROOT, 'ArtSource', 'reports')
FBX_DIR = os.path.join(ROOT, 'Assets', 'Art', 'Resources', 'Models')
for _d in (BLEND_DIR, PREVIEW_DIR, REPORT_DIR, FBX_DIR):
    os.makedirs(_d, exist_ok=True)

MAT_NAMES = ['Body', 'Accent', 'Emissive']
MAT_INDEX = {n: i for i, n in enumerate(MAT_NAMES)}
B, A, E = 'Body', 'Accent', 'Emissive'

ROBOT_TREE = {
    'Root': None, 'Hips': 'Root', 'Torso': 'Hips', 'Head': 'Torso', 'Socket_Head': 'Head',
    'Socket_Back': 'Torso',
}
for _s in ('L', 'R'):
    ROBOT_TREE.update({
        'Shoulder_' + _s: 'Torso', 'UpperArm_' + _s: 'Shoulder_' + _s,
        'Forearm_' + _s: 'UpperArm_' + _s, 'Hand_' + _s: 'Forearm_' + _s,
        'Thigh_' + _s: 'Hips', 'Shin_' + _s: 'Thigh_' + _s, 'Foot_' + _s: 'Shin_' + _s,
        'Socket_Shoulder_' + _s: 'Shoulder_' + _s, 'Socket_Arm_' + _s: 'Forearm_' + _s,
    })


def hex_rgb(h):
    h = h.lstrip('#')
    c = [int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)]
    # sRGB -> linear
    return tuple(((x / 12.92) if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4) for x in c)


def trs(loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    e = Euler([math.radians(a) for a in rot], 'XYZ')
    if isinstance(scale, (int, float)):
        scale = (scale, scale, scale)
    return Matrix.LocRotScale(Vector(loc), e, Vector(scale))


AXIS_ROT = {'Z': Matrix.Identity(4), 'X': Matrix.Rotation(math.radians(90), 4, 'Y'),
            'Y': Matrix.Rotation(math.radians(-90), 4, 'X')}


class Part:
    def __init__(self, model, name, pivot, parent=None):
        self.model, self.name, self.pivot, self.parent = model, name, Vector(pivot), parent
        self.bm = bmesh.new()
        self.obj = None

    # ------------------------------------------------------------------ core
    def _emit(self, bm, M, mat, sharp=32.0):
        bmesh.ops.transform(bm, matrix=M, verts=bm.verts[:])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        bm.normal_update()
        mi = MAT_INDEX[mat]
        lim = math.radians(sharp)
        for f in bm.faces:
            f.material_index = mi
            f.smooth = True
        for e in bm.edges:
            if len(e.link_faces) == 2:
                try:
                    if e.calc_face_angle() > lim:
                        e.smooth = False
                except ValueError:
                    e.smooth = False
        tmp = bpy.data.meshes.new('_tmp')
        bm.to_mesh(tmp)
        bm.free()
        self.bm.from_mesh(tmp)
        bpy.data.meshes.remove(tmp)
        return self

    # ------------------------------------------------------------ primitives
    def box(self, size, loc, rot=(0, 0, 0), bevel=0.03, mat=B, top=(1, 1), off=(0, 0), segs=1):
        """Beveled box. size at the bottom; `top` scales the top face in X/Y, `off` shifts it."""
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        sx, sy, sz = size
        for v in bm.verts:
            up = v.co.z > 0
            v.co.x *= sx * (top[0] if up else 1)
            v.co.y *= sy * (top[1] if up else 1)
            v.co.z *= sz
            if up:
                v.co.x += off[0]
                v.co.y += off[1]
        m = min(sx, sy, sz, sx * top[0], sy * top[1])
        b = min(bevel, 0.3 * m)
        if b > 1e-4:
            bmesh.ops.bevel(bm, geom=bm.edges[:], offset=b, segments=segs, profile=0.5, affect='EDGES')
        return self._emit(bm, trs(loc, rot), mat)

    def cyl(self, r, h, loc, rot=(0, 0, 0), r2=None, segs=16, bevel=0.015, mat=B, axis='Z', scale=(1, 1, 1)):
        """Cylinder / frustum along `axis` (r at the -axis end, r2 at the +axis end)."""
        r2 = r if r2 is None else r2
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                              radius1=max(r, 0.004), radius2=max(r2, 0.004), depth=h)
        b = min(bevel, 0.3 * min(r, r2, h))
        if b > 1e-4:
            rim = [e for e in bm.edges if abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-6]
            bmesh.ops.bevel(bm, geom=rim, offset=b, segments=1, profile=0.5, affect='EDGES')
        return self._emit(bm, trs(loc, rot, scale) @ AXIS_ROT[axis], mat)

    def sphere(self, r, loc, scale=(1, 1, 1), rot=(0, 0, 0), segs=16, rings=10, mat=B):
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=r)
        return self._emit(bm, trs(loc, rot, scale), mat)

    def lathe(self, profile, loc, rot=(0, 0, 0), segs=16, mat=B, axis='Z', scale=(1, 1, 1), closed=False, sharp=32.0):
        """Spin a (radius, height) profile around `axis`. Open ends are capped."""
        bm = bmesh.new()
        rings = []
        for (r, z) in profile:
            if r < 1e-6:
                rings.append([bm.verts.new((0, 0, z))])
            else:
                rings.append([bm.verts.new((r * math.cos(2 * math.pi * i / segs),
                                            r * math.sin(2 * math.pi * i / segs), z)) for i in range(segs)])
        pairs = list(zip(rings[:-1], rings[1:]))
        if closed:
            pairs.append((rings[-1], rings[0]))
        for a, b in pairs:
            for i in range(segs):
                j = (i + 1) % segs
                if len(a) == 1 and len(b) == 1:
                    continue
                if len(a) == 1:
                    bm.faces.new((a[0], b[i], b[j]))
                elif len(b) == 1:
                    bm.faces.new((a[i], a[j], b[0]))
                else:
                    bm.faces.new((a[i], a[j], b[j], b[i]))
        if not closed:
            for ring in (rings[0], rings[-1]):
                if len(ring) > 1:
                    bm.faces.new(ring)
        return self._emit(bm, trs(loc, rot, scale) @ AXIS_ROT[axis], mat, sharp)

    def dome(self, r, loc, rot=(0, 0, 0), scale=(1, 1, 1), segs=16, rings=5, mat=B, axis='Z', arc=90.0):
        """Half sphere (flat side at loc, bulging toward +axis)."""
        prof = [(r * math.cos(math.radians(arc) * i / rings), r * math.sin(math.radians(arc) * i / rings))
                for i in range(rings + 1)]
        if arc >= 89.9:
            prof[-1] = (0.0, r)
        return self.lathe(prof, loc, rot, segs, mat, axis, scale)

    def torus(self, R, r, loc, rot=(0, 0, 0), segs=16, rsegs=8, mat=B, axis='Z', scale=(1, 1, 1)):
        prof = [(R + r * math.cos(2 * math.pi * i / rsegs), r * math.sin(2 * math.pi * i / rsegs))
                for i in range(rsegs)]
        return self.lathe(prof, loc, rot, segs, mat, axis, scale, closed=True)

    def poly(self, pts, thick, loc=(0, 0, 0), plane='YZ', rot=(0, 0, 0), bevel=0.02, mat=B, scale=(1, 1, 1)):
        """Extrude a 2D polygon. plane 'YZ': pts are (y,z), thickness along X (side silhouette).
        plane 'XZ': pts are (x,z), thickness along Y. plane 'XY': pts (x,y), thickness along Z."""
        bm = bmesh.new()
        lo = [bm.verts.new((p[0], p[1], -thick / 2)) for p in pts]
        hi = [bm.verts.new((p[0], p[1], thick / 2)) for p in pts]
        bm.faces.new(lo)
        bm.faces.new(hi)
        n = len(pts)
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((lo[i], lo[j], hi[j], hi[i]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        b = min(bevel, thick * 0.3)
        if b > 1e-4:
            bmesh.ops.bevel(bm, geom=bm.edges[:], offset=b, segments=1, profile=0.5, affect='EDGES')
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4], ngon_method='EAR_CLIP')
        if plane == 'YZ':      # (u,v,w) -> (w,u,v)
            P = Matrix(((0, 0, 1, 0), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
        elif plane == 'XZ':    # (u,v,w) -> (u,w,v)
            P = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
        else:
            P = Matrix.Identity(4)
        return self._emit(bm, trs(loc, rot, scale) @ P, mat)

    def rod(self, p1, p2, r, r2=None, segs=10, mat=A, bevel=0.0):
        """Cylinder between two world points."""
        p1, p2 = Vector(p1), Vector(p2)
        d = p2 - p1
        r2 = r if r2 is None else r2
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                              radius1=r, radius2=max(r2, 0.003), depth=d.length)
        if bevel > 1e-4:
            rim = [e for e in bm.edges if abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-6]
            bmesh.ops.bevel(bm, geom=rim, offset=min(bevel, 0.3 * r), segments=1, profile=0.5, affect='EDGES')
        q = Vector((0, 0, 1)).rotation_difference(d.normalized())
        M = Matrix.Translation((p1 + p2) / 2) @ q.to_matrix().to_4x4()
        return self._emit(bm, M, mat)

    def ball_joint(self, r, loc, mat=A, axis='X', w=None):
        """Short axle cylinder used as a visible hinge."""
        return self.cyl(r, w or r * 1.6, loc, axis=axis, mat=mat, bevel=r * 0.25, segs=14)

    # ---------------------------------------------------------------- utility
    def mirrored(self, name, parent):
        p = Part(self.model, name, (-self.pivot.x, self.pivot.y, self.pivot.z), parent)
        p.bm = self.bm.copy()
        for v in p.bm.verts:
            v.co.x = -v.co.x
        bmesh.ops.reverse_faces(p.bm, faces=p.bm.faces[:])
        self.model.parts.append(p)
        return p

    def bounds(self):
        if not self.bm.verts:
            return None
        xs = [v.co for v in self.bm.verts]
        return (Vector((min(c.x for c in xs), min(c.y for c in xs), min(c.z for c in xs))),
                Vector((max(c.x for c in xs), max(c.y for c in xs), max(c.z for c in xs))))


class Model:
    def __init__(self, name, body, accent, emissive, robot=True):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        self.name, self.robot = name, robot
        self.parts, self.sockets = [], []
        self.mats = {}
        for n, c in zip(MAT_NAMES, (body, accent, emissive)):
            m = bpy.data.materials.new(n)
            rgb = hex_rgb(c) if isinstance(c, str) else tuple(c)
            m.use_nodes = True
            bsdf = m.node_tree.nodes.get('Principled BSDF')
            bsdf.inputs['Base Color'].default_value = (*rgb, 1.0)
            m.diffuse_color = (*rgb, 1.0)
            m.roughness = 0.6
            self.mats[n] = m
        self.root = None
        if robot:
            self.root = Part(self, 'Root', (0, 0, 0), None)
            self.root.is_empty = True

    def part(self, name, pivot, parent=None):
        if self.robot and parent is None:
            parent = self.root
        p = Part(self, name, pivot, parent)
        self.parts.append(p)
        return p

    def socket(self, name, pos, parent):
        self.sockets.append([name, Vector(pos), parent])

    def mirror_chain(self, parent, chain):
        """Mirror a list of *_L parts (each parented to the previous) to *_R, including their *_L sockets."""
        out = []
        for p in chain:
            q = p.mirrored(p.name[:-1] + 'R', parent)
            for name, pos, par in list(self.sockets):
                if par is p and name.endswith('_L'):
                    self.socket(name[:-1] + 'R', (-pos.x, pos.y, pos.z), q)
            out.append(q)
            parent = q
        return out

    # ---------------------------------------------------------------- finish
    def _scale_all(self, f):
        for p in self.parts:
            p.pivot *= f
            bmesh.ops.scale(p.bm, vec=(f, f, f), verts=p.bm.verts[:])
        for s in self.sockets:
            s[1] = s[1] * f

    def bounds(self):
        lo = Vector((1e9,) * 3)
        hi = Vector((-1e9,) * 3)
        for p in self.parts:
            b = p.bounds()
            if b:
                for i in range(3):
                    lo[i] = min(lo[i], b[0][i])
                    hi[i] = max(hi[i], b[1][i])
        return lo, hi

    def finalize(self, height=None):
        if height:
            lo, hi = self.bounds()
            self._scale_all(height / hi.z)
        col = bpy.context.scene.collection
        tris = 0
        if self.root is not None:
            o = bpy.data.objects.new('Root', None)
            o.empty_display_size = 0.2
            col.objects.link(o)
            self.root.obj = o
        for p in self.parts:
            bmesh.ops.triangulate(p.bm, faces=p.bm.faces[:], ngon_method='EAR_CLIP')
            bmesh.ops.translate(p.bm, vec=-p.pivot, verts=p.bm.verts[:])
            used = sorted({f.material_index for f in p.bm.faces})
            remap = {old: new for new, old in enumerate(used)}
            for f in p.bm.faces:
                f.material_index = remap[f.material_index]
            me = bpy.data.meshes.new(p.name)
            p.bm.to_mesh(me)
            for old in used:
                me.materials.append(self.mats[MAT_NAMES[old]])
            me.update()
            tris += len(me.polygons)
            o = bpy.data.objects.new(p.name, me)
            col.objects.link(o)
            p.obj = o
        for p in self.parts:
            if p.parent is not None:
                p.obj.parent = p.parent.obj
                p.obj.location = p.pivot - p.parent.pivot
            else:
                p.obj.location = p.pivot
        for name, pos, parent in self.sockets:
            o = bpy.data.objects.new(name, None)
            o.empty_display_type = 'ARROWS'
            o.empty_display_size = 0.08
            col.objects.link(o)
            o.parent = parent.obj
            o.location = pos - parent.pivot
        bpy.context.view_layer.update()
        self.tris = tris
        return tris

    def finish(self, height=None, side_from=-1, pose=None, asym=(), tri_budget=15000):
        """Finalize, validate, save .blend, export FBX, render previews, re-import check."""
        tris = self.finalize(height)
        report = {'name': self.name, 'tris': tris}
        lo, hi = scene_bounds()
        report['size'] = [round(hi[i] - lo[i], 4) for i in range(3)]
        report['height'] = round(hi.z, 4)
        report['min_z'] = round(lo.z, 4)
        errors = []
        if self.robot:
            errors += validate_robot(height, tri_budget, asym)
        else:
            errors += validate_generic(tri_budget)
        expected = snapshot()
        blend = os.path.join(BLEND_DIR, self.name + '.blend')
        bpy.ops.wm.save_as_mainfile(filepath=blend, check_existing=False)
        fbx = os.path.join(FBX_DIR, self.name + '.fbx')
        export_fbx(fbx)
        render_previews(self.name, side_from=side_from, pose=pose if pose is not None else (POSE if self.robot else None))
        rep2, err2 = reimport_check(fbx, expected, self.robot)
        report.update(rep2)
        errors += err2
        report['errors'] = errors
        report['ok'] = not errors
        with open(os.path.join(REPORT_DIR, self.name + '.json'), 'w') as f:
            json.dump(report, f, indent=1)
        print('=== %s: tris=%d height=%.3f size=%s %s' % (self.name, tris, report['height'], report['size'],
                                                       'OK' if not errors else 'ERRORS'))
        for e in errors:
            print('   !!', e)
        print('   fbx child rot:', report.get('fbx_file_max_child_rot'), 'reimport child rot:',
              report.get('reimport_max_child_rot_deg'), 'root:', report.get('reimport_root_rot_deg'))
        return report


POSE = {'Shoulder_R': (-75, 0, 0), 'Forearm_R': (-55, 0, 0), 'Shoulder_L': (35, 0, 0), 'Forearm_L': (-30, 0, 0),
        'Thigh_L': (-45, 0, 0), 'Shin_L': (60, 0, 0), 'Thigh_R': (20, 0, 0), 'Shin_R': (15, 0, 0),
        'Head': (0, 0, 20), 'Torso': (8, 0, 0)}


# ------------------------------------------------------------------ scene utils
def scene_bounds(objs=None):
    lo = Vector((1e9,) * 3)
    hi = Vector((-1e9,) * 3)
    for o in (objs or bpy.context.scene.objects):
        if o.type != 'MESH':
            continue
        mw = o.matrix_world
        for v in o.data.vertices:
            w = mw @ v.co
            for i in range(3):
                lo[i] = min(lo[i], w[i])
                hi[i] = max(hi[i], w[i])
    return lo, hi


def snapshot():
    bpy.context.view_layer.update()
    snap = {}
    for o in bpy.context.scene.objects:
        if o.type not in ('MESH', 'EMPTY'):
            continue
        c = None
        if o.type == 'MESH' and o.data.vertices:
            c = sum(((o.matrix_world @ v.co) for v in o.data.vertices), Vector()) / len(o.data.vertices)
        snap[o.name] = {'parent': o.parent.name if o.parent else None, 'type': o.type,
                        'world': list(o.matrix_world.translation), 'centroid': list(c) if c else None,
                        'tris': len(o.data.polygons) if o.type == 'MESH' else 0}
    return snap


def export_fbx(path):
    """Export with the contract settings.

    Blender's FBX exporter (checked on 5.3.1) computes wrong local matrices for objects nested two or
    more levels deep when bake_space_transform=True (io_scene_fbx.fbx_utils.ObjectWrapper.fbx_object_matrix
    mixes Blender-space and FBX-space parent matrices; children alternately get a 90 degree rotation and
    garbage offsets). Every object here is a MESH or EMPTY and all of them are baked, so the correct FBX
    matrix is simply G @ M @ G^-1 (M = Blender local matrix, or world matrix for roots). We patch that
    method for the duration of the export; the file is otherwise written by the stock exporter.
    """
    import addon_utils
    addon_utils.enable('io_scene_fbx')
    from io_scene_fbx import fbx_utils
    orig = fbx_utils.ObjectWrapper.fbx_object_matrix

    def fixed(self, scene_data, rest=False, local_space=False, global_space=False):
        G = scene_data.settings.global_matrix
        Gi = scene_data.settings.global_matrix_inv
        if local_space or (self.has_valid_parent(scene_data.objects) and not global_space):
            M = self.matrix_local
        else:
            M = self.matrix_global
        return G @ M @ Gi
    assert all(o.type in ('MESH', 'EMPTY') for o in bpy.context.scene.objects)
    fbx_utils.ObjectWrapper.fbx_object_matrix = fixed
    try:
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=False, axis_forward='-Z', axis_up='Y',
            apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True,
            object_types={'EMPTY', 'MESH'}, bake_anim=False, mesh_smooth_type='FACE',
            use_mesh_modifiers=True)
    finally:
        fbx_utils.ObjectWrapper.fbx_object_matrix = orig


def _ident(o, tol=1e-5):
    r = o.rotation_euler
    s = o.scale
    return all(abs(a) < tol for a in r) and all(abs(a - 1) < tol for a in s)


def validate_generic(tri_budget):
    errs = []
    names = set()
    tris = 0
    for o in bpy.context.scene.objects:
        if not _ident(o):
            errs.append('%s: non-identity rest rotation/scale' % o.name)
        if o.type == 'MESH':
            tris += len(o.data.polygons)
            for m in o.data.materials:
                names.add(m.name)
    if not names <= set(MAT_NAMES):
        errs.append('bad material names %s' % names)
    if tris > tri_budget:
        errs.append('tri budget exceeded: %d' % tris)
    return errs


def validate_robot(height, tri_budget=15000, asym=()):
    errs = []
    objs = {o.name: o for o in bpy.context.scene.objects}
    for n, par in ROBOT_TREE.items():
        o = objs.get(n)
        if o is None:
            errs.append('missing ' + n)
            continue
        if (o.parent.name if o.parent else None) != par:
            errs.append('%s parent is %s, expected %s' % (n, o.parent.name if o.parent else None, par))
        want = 'EMPTY' if (n == 'Root' or n.startswith('Socket_')) else 'MESH'
        if o.type != want:
            errs.append('%s type %s expected %s' % (n, o.type, want))
    for n, o in objs.items():
        if n not in ROBOT_TREE and not n.startswith('Extra_'):
            errs.append('unexpected object ' + n)
        if n.startswith('Extra_') and o.parent is None:
            errs.append(n + ' has no parent')
        if not _ident(o):
            errs.append('%s: non-identity rest rotation/scale' % n)
        if o.matrix_parent_inverse != Matrix.Identity(4):
            errs.append('%s: parent inverse not identity' % n)
    if 'Root' in objs and objs['Root'].location.length > 1e-6:
        errs.append('Root not at origin')
    mats = set()
    tris = 0
    for o in objs.values():
        if o.type == 'MESH':
            tris += len(o.data.polygons)
            for m in o.data.materials:
                mats.add(m.name)
            if not o.data.polygons:
                errs.append(o.name + ' has empty mesh')
    if not mats <= set(MAT_NAMES):
        errs.append('bad material names %s' % mats)
    if len(bpy.data.materials) > 3:
        errs.append('more than 3 materials')
    if tris >= tri_budget:
        errs.append('tri budget exceeded: %d' % tris)
    lo, hi = scene_bounds()
    if height and abs(hi.z - height) > 0.01 * height:
        errs.append('height %.3f != %.3f' % (hi.z, height))
    if abs(lo.z) > 0.005:
        errs.append('feet not on ground: min z %.4f' % lo.z)
    H = hi.z
    # left/right
    for n, o in objs.items():
        x = o.matrix_world.translation.x
        if n.endswith('_L') and n in ROBOT_TREE and x <= 0.0:
            errs.append('%s is not on +X (robot left)' % n)
        if n.endswith('_R') and n in ROBOT_TREE and x >= 0.0:
            errs.append('%s is not on -X (robot right)' % n)
    # mirrored pivots
    for n in ROBOT_TREE:
        if n.endswith('_L') and n in objs and n[:-1] + 'R' in objs and n not in asym:
            a = objs[n].matrix_world.translation
            b = objs[n[:-1] + 'R'].matrix_world.translation
            if abs(a.x + b.x) > 1e-4 or abs(a.y - b.y) > 1e-4 or abs(a.z - b.z) > 1e-4:
                errs.append('pivot asymmetry %s' % n)
    # pivots at joints: a part's origin must lie inside/near its own mesh bounds and its parent's mesh bounds
    def bb(o, pad):
        l, h = scene_bounds([o])
        return l - Vector((pad,) * 3), h + Vector((pad,) * 3)

    def inside(p, box):
        return all(box[0][i] <= p[i] <= box[1][i] for i in range(3))
    for n, par in ROBOT_TREE.items():
        o = objs.get(n)
        if o is None or o.type != 'MESH' or n == 'Hips':
            continue
        p = o.matrix_world.translation
        if not inside(p, bb(o, 0.02 * H)):
            errs.append('%s pivot is outside its own mesh bounds' % n)
        po = objs.get(par)
        if po is not None and po.type == 'MESH' and not inside(p, bb(po, 0.05 * H)):
            errs.append('%s pivot is far from parent %s' % (n, par))
        # the mesh must hang from the pivot: limbs extend below the pivot
        if n.split('_')[0] in ('UpperArm', 'Forearm', 'Hand', 'Thigh', 'Shin', 'Foot'):
            l, h = scene_bounds([o])
            if (p.z - l.z) < (h.z - p.z):
                errs.append('%s pivot is not at the top joint of the limb' % n)
    # chain order top to bottom
    for s in ('L', 'R'):
        for chain in (['Shoulder', 'UpperArm', 'Forearm', 'Hand'], ['Thigh', 'Shin', 'Foot']):
            zs = [objs[c + '_' + s].matrix_world.translation.z for c in chain if c + '_' + s in objs]
            if any(zs[i] < zs[i + 1] - 1e-6 for i in range(len(zs) - 1)):
                errs.append('joint chain %s_%s is not top-down' % (chain[0], s))
    return errs


# ------------------------------------------------------------------ rendering
def _setup_render(res=640):
    s = bpy.context.scene
    s.render.engine = 'BLENDER_WORKBENCH'
    s.render.resolution_x = s.render.resolution_y = res
    s.render.resolution_percentage = 100
    s.render.film_transparent = False
    s.render.image_settings.file_format = 'PNG'
    sh = s.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'MATERIAL'
    sh.show_object_outline = True
    sh.object_outline_color = (0.02, 0.02, 0.03)
    sh.show_cavity = True
    try:
        sh.cavity_type = 'BOTH'
        sh.curvature_ridge_factor = 1.2
        sh.curvature_valley_factor = 1.6
    except Exception:
        pass
    sh.show_shadows = True
    sh.shadow_intensity = 0.25
    sh.show_specular_highlight = False
    try:
        s.display.render_aa = '8'
    except Exception:
        pass
    try:
        s.view_settings.view_transform = 'Standard'
    except Exception:
        pass
    w = bpy.data.worlds.new('W')
    w.color = (0.16, 0.2, 0.27)
    s.world = w


def render_previews(name, side_from=-1, pose=None, res=640, sheet=True):
    s = bpy.context.scene
    _setup_render(res)
    lo, hi = scene_bounds()
    c = (lo + hi) / 2
    ext = max(hi.x - lo.x, hi.y - lo.y, hi.z - lo.z)
    cam = bpy.data.cameras.new('PreviewCam')
    cam.type = 'ORTHO'
    cam.ortho_scale = ext * 1.15
    cam.clip_end = 1000
    co = bpy.data.objects.new('PreviewCam', cam)
    s.collection.objects.link(co)
    s.camera = co
    views = {'front': Vector((0, -1, 0)), 'side': Vector((side_from, 0, 0)),
             '34': Vector((0.75 * (-side_from), -1, 0.45)).normalized()}
    paths = []

    def shoot(tag, d, center, scale):
        cam.ortho_scale = scale
        co.location = center + d * (ext * 4 + 10)
        co.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        p = os.path.join(PREVIEW_DIR, '%s_%s.png' % (name, tag))
        s.render.filepath = p
        bpy.ops.render.render(write_still=True)
        paths.append(p)
    for tag, d in views.items():
        shoot(tag, d, c, ext * 1.15)
    if pose:
        objs = bpy.data.objects
        for n, r in pose.items():
            if n in objs:
                objs[n].rotation_euler = [math.radians(a) for a in r]
        bpy.context.view_layer.update()
        lo2, hi2 = scene_bounds()
        c2 = (lo2 + hi2) / 2
        e2 = max(hi2.x - lo2.x, hi2.y - lo2.y, hi2.z - lo2.z)
        shoot('pose', Vector((side_from * 0.9, -0.45, 0.15)).normalized(), c2, e2 * 1.2)
        for n in pose:
            if n in objs:
                objs[n].rotation_euler = (0, 0, 0)
    bpy.data.objects.remove(co)
    if sheet:
        try:
            from PIL import Image
            ims = [Image.open(p).convert('RGB') for p in paths]
            sh = Image.new('RGB', (res * len(ims), res))
            for i, im in enumerate(ims):
                sh.paste(im, (i * res, 0))
            os.makedirs(os.path.join(PREVIEW_DIR, 'sheets'), exist_ok=True)
            sh.save(os.path.join(PREVIEW_DIR, 'sheets', name + '_sheet.png'))
        except Exception as ex:
            print('sheet failed', ex)
    return paths


# ------------------------------------------------------------------ FBX checks
def fbx_file_transforms(path):
    """Read Lcl Translation/Rotation/Scaling of every Model node straight from the FBX file."""
    try:
        from io_scene_fbx import parse_fbx
    except Exception:
        import addon_utils
        addon_utils.enable('io_scene_fbx')
        from io_scene_fbx import parse_fbx
    root, _ver = parse_fbx.parse(path)
    out = {}
    unit = None
    for e in root.elems:
        if e.id == b'GlobalSettings':
            for p70 in e.elems:
                for p in p70.elems:
                    if p.props and p.props[0] == b'UnitScaleFactor':
                        unit = p.props[4]
        if e.id != b'Objects':
            continue
        for m in e.elems:
            if m.id != b'Model':
                continue
            nm = m.props[1].split(b'\x00')[0].decode()
            d = {'Lcl Translation': (0, 0, 0), 'Lcl Rotation': (0, 0, 0), 'Lcl Scaling': (1, 1, 1),
                 'PreRotation': (0, 0, 0)}
            for sub in m.elems:
                if sub.id == b'Properties70':
                    for p in sub.elems:
                        k = p.props[0].decode()
                        if k in d:
                            d[k] = tuple(p.props[4:7])
            out[nm] = d
    return out, unit


def reimport_check(path, expected, robot):
    errs = []
    rep = {}
    ft, unit = fbx_file_transforms(path)
    rep['fbx_unit_scale_factor'] = unit
    mr = 0.0
    ms = 0.0
    for n, d in ft.items():
        mr = max(mr, max(abs(a) for a in d['Lcl Rotation']), max(abs(a) for a in d['PreRotation']))
        ms = max(ms, max(abs(a - 1) for a in d['Lcl Scaling']))
    rep['fbx_file_max_child_rot'] = round(mr, 5)
    rep['fbx_file_max_scale_dev'] = round(ms, 5)
    if mr > 1e-3:
        errs.append('FBX file has non-zero Lcl Rotation/PreRotation (max %.4f deg)' % mr)
    if ms > 1e-4:
        errs.append('FBX file has non-unit Lcl Scaling (max dev %.5f)' % ms)
    if set(ft) != set(expected):
        errs.append('FBX node names differ: %s' % (set(ft) ^ set(expected)))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    bpy.context.view_layer.update()
    objs = {o.name: o for o in bpy.context.scene.objects}
    if set(objs) != set(expected):
        errs.append('reimport names differ: %s' % (set(objs) ^ set(expected)))
    maxrot = 0.0
    rootrot = None
    maxpos = 0.0
    tris = 0
    for n, ex in expected.items():
        o = objs.get(n)
        if o is None:
            continue
        if (o.parent.name if o.parent else None) != ex['parent']:
            errs.append('reimport parent mismatch ' + n)
        q = o.matrix_local.to_quaternion()
        ang = math.degrees(q.angle)
        ang = min(ang, 360 - ang)
        if o.parent is None:
            rootrot = round(ang, 4)
        else:
            maxrot = max(maxrot, ang)
        sc = o.matrix_local.to_scale()
        if o.parent is not None and max(abs(a - 1) for a in sc) > 1e-4:
            errs.append('reimport scale not 1 on ' + n)
        maxpos = max(maxpos, (o.matrix_world.translation - Vector(ex['world'])).length)
        if o.type == 'MESH':
            o.data.calc_loop_triangles()
            tris += len(o.data.loop_triangles)
            c = sum(((o.matrix_world @ v.co) for v in o.data.vertices), Vector()) / len(o.data.vertices)
            if (c - Vector(ex['centroid'])).length > 2e-3:
                errs.append('reimport mesh centroid moved on %s by %.4f' % (n, (c - Vector(ex['centroid'])).length))
            if robot and n in ROBOT_TREE and n.endswith('_L') and o.matrix_world.translation.x <= 0:
                errs.append('reimport: %s not on robot left (+X)' % n)
    rep['reimport_max_child_rot_deg'] = round(maxrot, 5)
    rep['reimport_root_rot_deg'] = rootrot
    rep['reimport_root_scale'] = [round(a, 5) for a in
                                  next(o for o in objs.values() if o.parent is None).matrix_local.to_scale()]
    rep['reimport_max_pivot_error_m'] = round(maxpos, 6)
    rep['reimport_tris'] = tris
    if maxrot > 1e-2:
        errs.append('reimport child rotation not identity (max %.4f deg)' % maxrot)
    if maxpos > 2e-3:
        errs.append('reimport pivot positions moved (max %.4f m)' % maxpos)
    return rep, errs
