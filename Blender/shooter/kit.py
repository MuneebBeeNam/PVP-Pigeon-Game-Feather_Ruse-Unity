"""Shared helpers: tiling textures made with numpy, and a small mesh builder."""
import json
import math
import os

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

OUT = None  # set by the caller
MATERIALS = {}
SPECS = []     # the same materials in a form the Unity project builder reads


# ---------------------------------------------------------------- textures (all of them tile)

def noise(n, scale, seed, stretch=(1, 1), rough=2.0):
    """Smooth periodic noise, about 0..1. scale is the feature size as a share of the tile."""
    rng = np.random.default_rng(seed)
    fy, fx = np.meshgrid(np.fft.fftfreq(n) * n * stretch[1], np.fft.fftfreq(n) * n * stretch[0], indexing="ij")
    k = np.hypot(fx, fy) * scale
    a = np.fft.ifft2(np.fft.fft2(rng.standard_normal((n, n))) / (1 + k ** rough)).real
    a = (a - a.mean()) / a.std()
    return np.clip(0.5 + a * 0.22, 0, 1)


def hexcol(h):
    return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)])


def mix(a, b, t):
    return a + (b - a) * np.clip(t, 0, 1)[..., None]


def flat(n, color):
    return np.ones((n, n, 3)) * hexcol(color)


def grid(n, count, width):
    """1 on the joints of a count x count grid."""
    p = (np.arange(n) + 0.5) / n * count
    d = np.minimum(p % 1, 1 - p % 1) / count * n
    g = np.clip(1.5 - d / width, 0, 1)
    return np.maximum(g[None, :], g[:, None])


def save(name, rgb, emission=False):
    n, w = rgb.shape[0], rgb.shape[1]
    img = bpy.data.images.new(name, w, n, alpha=False)
    data = np.ones((n, w, 4), np.float32)
    data[..., :3] = np.clip(rgb, 0, 1)
    img.pixels.foreach_set(data[::-1].ravel())
    img.filepath_raw = os.path.join(OUT, name + ".png")
    img.file_format = "PNG"
    img.save()
    return img


def material(name, img=None, tile=1.0, rough=0.85, metal=0.0, glow=None, glow_strength=1.0, color=None):
    """tile is how many metres one texture repeat covers."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if img:
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = img
        nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    elif color:
        b.inputs["Base Color"].default_value = (*hexcol(color) ** 2.2, 1)
    if glow is not None:
        if isinstance(glow, str):
            b.inputs["Emission Color"].default_value = (*hexcol(glow) ** 2.2, 1)
        else:
            t = nt.nodes.new("ShaderNodeTexImage")
            t.image = glow
            nt.links.new(t.outputs["Color"], b.inputs["Emission Color"])
        b.inputs["Emission Strength"].default_value = glow_strength
    MATERIALS[name] = (m, tile)
    SPECS.append({"name": name, "texture": img.name if img else "", "color": color or "", "smooth": round(1 - rough, 3), "metal": metal,
                  "glowTexture": glow.name if glow is not None and not isinstance(glow, str) else "",
                  "glowColor": glow if isinstance(glow, str) else "", "glow": glow_strength if glow is not None else 0})
    return m


def unity(points):
    """Blender points as one flat x, y, z list in Unity's axes."""
    return [round(c, 3) for x, y, z in points for c in (-x, z, -y)]


def describe(name, **more):
    """Write what Unity needs to know besides the mesh."""
    with open(os.path.join(OUT, name + ".json"), "w") as f:
        json.dump({"materials": SPECS, **more}, f, indent=1)


# ---------------------------------------------------------------- meshes

class Mesh:
    """Collects primitives into one object. Faces get box-projected UVs in metres."""

    def __init__(self, name):
        self.name, self.bm, self.mats = name, bmesh.new(), []
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.place = Matrix()

    def slot(self, mat):
        if mat not in self.mats:
            self.mats.append(mat)
        return self.mats.index(mat)

    def add(self, tmp, mat, m=None, smooth=None, uv="box"):
        m = self.place @ (m or Matrix())
        bmesh.ops.transform(tmp, matrix=m, verts=tmp.verts)
        if m.determinant() < 0:
            bmesh.ops.reverse_faces(tmp, faces=tmp.faces)
        tmp.normal_update()
        slot, tile = self.slot(mat), MATERIALS[mat][1]
        made = {v: self.bm.verts.new(v.co) for v in tmp.verts}
        src = tmp.loops.layers.uv.active
        for f in tmp.faces:
            try:
                g = self.bm.faces.new([made[v] for v in f.verts])
            except ValueError:
                continue
            g.material_index = slot
            g.smooth = f.smooth if smooth is None else smooth
            n = f.normal
            for l, s in zip(g.loops, f.loops):
                c = l.vert.co
                if uv == "keep" and src:
                    l[self.uv].uv = s[src].uv
                elif abs(n.z) > 0.7:
                    l[self.uv].uv = (c.x / tile, c.y / tile)
                elif abs(n.x) > abs(n.y):
                    l[self.uv].uv = (c.y / tile, c.z / tile)
                else:
                    l[self.uv].uv = (c.x / tile, c.z / tile)
        tmp.free()

    def box(self, lo, hi, mat, bevel=0.0, rot=None, segments=1):
        lo, hi = Vector(lo), Vector(hi)
        t = bmesh.new()
        bmesh.ops.create_cube(t, size=1)
        size = hi - lo
        bmesh.ops.transform(t, matrix=Matrix.Diagonal((*size, 1)), verts=t.verts)
        if bevel:
            bmesh.ops.bevel(t, geom=t.edges[:], offset=bevel, segments=segments, affect="EDGES", profile=0.6)
        self.add(t, mat, Matrix.Translation((lo + hi) / 2) @ (rot or Matrix()))

    def rod(self, a, b, r, mat, sides=8, r2=None, caps=True, smooth=True, bevel=0.0):
        a, b = Vector(a), Vector(b)
        d = b - a
        t = bmesh.new()
        bmesh.ops.create_cone(t, cap_ends=caps, segments=sides, radius1=r, radius2=r if r2 is None else r2, depth=d.length)
        if bevel:
            rim = [e for e in t.edges if len(e.link_faces) == 2 and any(len(f.verts) > 4 for f in e.link_faces)]
            bmesh.ops.bevel(t, geom=rim, offset=bevel, segments=1, affect="EDGES")
        for f in t.faces:
            f.smooth = smooth and len(f.verts) == 4
        self.add(t, mat, Matrix.Translation((a + b) / 2) @ d.to_track_quat("Z", "Y").to_matrix().to_4x4())

    def tube(self, points, r, mat, sides=4):
        """An open tube along a line of points."""
        pts = [Vector(p) for p in points]
        t = bmesh.new()
        rings = []
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            side = d.cross(Vector((0, 0, 1)))
            side = side.normalized() if side.length > 1e-3 else Vector((1, 0, 0))
            up = side.cross(d)
            rings.append([t.verts.new(p + (side * math.cos(k * math.tau / sides) + up * math.sin(k * math.tau / sides)) * r) for k in range(sides)])
        for a, b in zip(rings, rings[1:]):
            for k in range(sides):
                f = t.faces.new((a[k], a[(k + 1) % sides], b[(k + 1) % sides], b[k]))
                f.smooth = True
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        self.add(t, mat)

    def ball(self, at, r, mat, squash=1.0, detail=1, wobble=0.0, seed=0):
        t = bmesh.new()
        bmesh.ops.create_icosphere(t, subdivisions=detail, radius=r)
        if wobble:
            rng = np.random.default_rng(seed)
            for v in t.verts:
                v.co *= 1 + wobble * rng.uniform(-1, 1)
        for f in t.faces:
            f.smooth = True
        self.add(t, mat, Matrix.Translation(at) @ Matrix.Diagonal((1, 1, squash, 1)))

    def poly(self, points, mat, uvs=None):
        t = bmesh.new()
        f = t.faces.new([t.verts.new(p) for p in points])
        if uvs:
            l = t.loops.layers.uv.new("u")
            for loop, u in zip(f.loops, uvs):
                loop[l].uv = u
        self.add(t, mat, uv="keep" if uvs else "box")

    def extrude(self, outline, width, mat, bevel=0.0, axis="X"):
        """A side profile, given as (y, z) points, given thickness along X."""
        t = bmesh.new()
        base = t.faces.new([t.verts.new((-width / 2, y, z)) for y, z in outline])
        geo = bmesh.ops.extrude_face_region(t, geom=[base])["geom"]
        bmesh.ops.translate(t, vec=(width, 0, 0), verts=[g for g in geo if isinstance(g, bmesh.types.BMVert)])
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        if bevel:
            bmesh.ops.bevel(t, geom=[e for e in t.edges], offset=bevel, segments=1, affect="EDGES")
        self.add(t, mat)

    def finish(self, collection=None):
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        for m in self.mats:
            me.materials.append(MATERIALS[m][0])
        o = bpy.data.objects.new(self.name, me)
        (collection or bpy.context.scene.collection).objects.link(o)
        return o


def triangles(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def export(path, objects):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH", "EMPTY"}, bake_anim=False,
                             axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL", mesh_smooth_type="FACE")
