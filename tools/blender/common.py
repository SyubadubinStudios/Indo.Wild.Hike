"""Shared helpers for the asset scripts. Blender is Z-up here; the glTF exporter converts to Y-up.

Conventions the renderer relies on:
  * material names ("bark", "leaves", "bilik", ...) select shared textures; GLBs carry no images
  * vertex colour on plants: R = wind flex, G = wind phase, B = ambient occlusion
  * vertex colour on creatures: RGB = albedo, A = roughness
"""
import contextlib
import io
import math
import os
import random

import bpy
from mathutils import Matrix, Vector, noise

ROOT = globals().get("IWH_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
MODELS = os.path.join(ROOT, "src", "IndoWildHike.Renderer", "wwwroot", "assets", "models")
COLLECTION = "IWH_Build"


def reset():
    """Clear only what these scripts created; anything else in the file is left alone."""
    collection = bpy.data.collections.get(COLLECTION)
    if collection:
        for obj in list(collection.objects):
            data = obj.data
            bpy.data.objects.remove(obj)
            if data and data.users == 0 and isinstance(data, bpy.types.Mesh):
                bpy.data.meshes.remove(data)
    else:
        collection = bpy.data.collections.new(COLLECTION)
        bpy.context.scene.collection.children.link(collection)
    return collection


def link(obj):
    (bpy.data.collections.get(COLLECTION) or reset()).objects.link(obj)
    return obj


def material(name):
    return bpy.data.materials.get(name) or bpy.data.materials.new(name)


class Builder:
    """Accumulates geometry with per-corner UVs, vertex colours and optional normals, then emits one object."""

    def __init__(self):
        self.verts, self.colors, self.normals = [], [], []
        self.faces, self.uvs, self.mats = [], [], []
        self.materials = []

    def slot(self, name):
        if name not in self.materials:
            self.materials.append(name)
        return self.materials.index(name)

    def vert(self, co, color=(1, 1, 1, 1), normal=None):
        self.verts.append(Vector(co))
        self.colors.append(color if len(color) == 4 else (*color, 1))
        self.normals.append(normal)
        return len(self.verts) - 1

    def face(self, indices, uvs, mat):
        self.faces.append(indices)
        self.uvs.append(uvs)
        self.mats.append(self.slot(mat))

    def tube(self, points, radii, mat, sides=8, color=lambda t, p: (0, 0, 1), v_scale=0.5, wobble=0.0, cap=False, buttress=None):
        """Sweep a ring along points. `buttress(angle, t)` may scale the radius for roots."""
        rings, travelled = [], 0
        frame = None
        for i, p in enumerate(points):
            p = Vector(p)
            ahead = Vector(points[min(i + 1, len(points) - 1)]) - Vector(points[max(i - 1, 0)])
            axis = ahead.normalized() if ahead.length > 1e-6 else Vector((0, 0, 1))
            if frame is None:
                side = axis.orthogonal().normalized()
            else:
                side = (frame - axis * frame.dot(axis)).normalized()
            frame = side
            up = axis.cross(side)
            t = i / max(1, len(points) - 1)
            if i:
                travelled += (p - Vector(points[i - 1])).length
            ring = []
            for s in range(sides + 1):
                a = s / sides * math.tau
                r = radii[i]
                if buttress:
                    r *= buttress(a, t)
                if wobble and s < sides:
                    r *= 1 + wobble * noise.noise(Vector((math.cos(a) * 1.3, math.sin(a) * 1.3, travelled * 0.6)))
                elif wobble:
                    r = (self.verts[ring[0]] - p).length
                direction = side * math.cos(a) + up * math.sin(a)
                ring.append(self.vert(p + direction * r, color(t, p), direction))
            rings.append((ring, travelled))
        repeat = max(1, round(radii[0] * math.tau * v_scale))
        for (a, va), (b, vb) in zip(rings, rings[1:]):
            for s in range(sides):
                u0, u1 = s / sides * repeat, (s + 1) / sides * repeat
                self.face([a[s], a[s + 1], b[s + 1], b[s]], [(u0, va * v_scale), (u1, va * v_scale), (u1, vb * v_scale), (u0, vb * v_scale)], mat)
        if cap:
            for ring, flip in ((rings[0][0], True), (rings[-1][0], False)):
                loop = ring[:-1][::-1] if flip else ring[:-1]
                self.face(loop, [(0.5 + 0.4 * math.cos(k), 0.5 + 0.4 * math.sin(k)) for k in range(len(loop))], mat)

    def card(self, origin, direction, up, width, length, cell, color, segments=2, droop=0.0, center=None, cup=0.0, mat="leaves"):
        """A leaf card from the atlas, stem at the origin. Normals point away from `center` for soft crown shading."""
        direction, up = Vector(direction).normalized(), Vector(up)
        side = direction.cross(up)
        side = side.normalized() if side.length > 1e-4 else direction.orthogonal().normalized()
        lift = side.cross(direction)
        cx, cy = cell
        rows = []
        for i in range(segments + 1):
            t = i / segments
            p = Vector(origin) + direction * length * t - Vector((0, 0, 1)) * droop * length * t * t
            row = []
            for s in (-1, 1):
                q = p + side * s * width * 0.5 + lift * cup * width * 0.5 * t
                n = (q - Vector(center)).normalized() if center is not None else lift
                r, g, b = color(t)
                row.append(self.vert(q, (r, g, b), n))
            rows.append((row, t))
        pad = 0.012
        for (a, ta), (b, tb) in zip(rows, rows[1:]):
            u0, u1 = (cx + pad) / 2, (cx + 1 - pad) / 2
            va, vb = 1 - (cy + 1 - pad - ta * (1 - 2 * pad)) / 2, 1 - (cy + 1 - pad - tb * (1 - 2 * pad)) / 2
            self.face([a[0], a[1], b[1], b[0]], [(u0, va), (u1, va), (u1, vb), (u0, vb)], mat)

    def box(self, center, size, mat, color=(1, 1, 1, 1), rotation=None, uv=1.0, taper=1.0, jitter=0.0):
        """Box with world-scaled UVs. `taper` narrows the top."""
        c, h = Vector(center), Vector(size) * 0.5
        m = rotation or Matrix.Identity(3)
        corner = {}
        for x in (-1, 1):
            for y in (-1, 1):
                for z in (-1, 1):
                    k = taper if z > 0 else 1
                    p = Vector((x * h.x * k, y * h.y * k, z * h.z))
                    if jitter:
                        p += Vector((random.uniform(-1, 1), random.uniform(-1, 1), random.uniform(-1, 1))) * jitter
                    corner[(x, y, z)] = p
        quads = [((1, 0, 0), [(1, -1, -1), (1, 1, -1), (1, 1, 1), (1, -1, 1)], 1, 2), ((-1, 0, 0), [(-1, 1, -1), (-1, -1, -1), (-1, -1, 1), (-1, 1, 1)], 1, 2),
                 ((0, 1, 0), [(1, 1, -1), (-1, 1, -1), (-1, 1, 1), (1, 1, 1)], 0, 2), ((0, -1, 0), [(-1, -1, -1), (1, -1, -1), (1, -1, 1), (-1, -1, 1)], 0, 2),
                 ((0, 0, 1), [(-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)], 0, 1), ((0, 0, -1), [(-1, 1, -1), (1, 1, -1), (1, -1, -1), (-1, -1, -1)], 0, 1)]
        # Boards run along their longest side, so swap axes when the face is taller than it is wide.
        shift = random.random()
        for _, keys, ua, va in quads:
            swap = size[ua] < size[va] and mat == "planks"
            ids = [self.vert(c + m @ corner[k], color) for k in keys]
            uvs = [((corner[k][ua] + 5) * uv, (corner[k][va] + 5) * uv + shift) for k in keys]
            self.face(ids, [(b, a) for a, b in uvs] if swap else uvs, mat)

    def quad(self, points, uvs, mat, color=(1, 1, 1, 1)):
        self.face([self.vert(p, color) for p in points], uvs, mat)

    def build(self, name, smooth=True):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([v[:] for v in self.verts], [], self.faces)
        layer = mesh.uv_layers.new(name="UVMap")
        layer.data.foreach_set("uv", [c for face in self.uvs for uv in face for c in uv])
        attribute = mesh.color_attributes.new("Color", "FLOAT_COLOR", "POINT")
        attribute.data.foreach_set("color", [c for color in self.colors for c in color])
        mesh.color_attributes.active_color = attribute
        for name_ in self.materials:
            mesh.materials.append(material(name_))
        mesh.polygons.foreach_set("material_index", self.mats)
        mesh.polygons.foreach_set("use_smooth", [smooth] * len(self.faces))
        mesh.validate(clean_customdata=False)
        if any(n is not None for n in self.normals):
            mesh.update()
            fallback = [v.normal.copy() for v in mesh.vertices]
            mesh.normals_split_custom_set_from_vertices([(n if n is not None else fallback[i])[:] for i, n in enumerate(self.normals)])
        return link(bpy.data.objects.new(name, mesh))


def triangles(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def export(objects, name, animations=False, **options):
    os.makedirs(MODELS, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    path = os.path.join(MODELS, f"{name}.glb")
    with contextlib.redirect_stdout(io.StringIO()):  # the exporter logs every primitive
        bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_apply=not animations, export_yup=True,
                                  export_vertex_color="ACTIVE", export_all_vertex_colors=False, export_animations=animations,
                                  export_image_format="NONE", **options)
    return os.path.getsize(path)
