"""Playable characters, villagers and the two supernatural beings. One skinned mesh each, one shared clip library."""
import math
import random

import bmesh
from mathutils import Matrix, Vector, noise
from mathutils.bvhtree import BVHTree

FACE = {"male": dict(eye=1.5737, y=-0.1218, collar=1.415, hair=1.640), "female": dict(eye=1.5344, y=-0.1216, collar=1.372, hair=1.602)}


def rgb(hex_, rough=0.85, k=1.0):
    """sRGB hex to the linear colour glTF expects, with roughness in alpha."""
    c = [int(hex_[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return (*[min(1, (x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4) * k) for x in c], rough)


def mix(a, b, t):
    t = max(0, min(1, t))
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def step(e0, e1, v):
    t = max(0, min(1, (v - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def skin_painter(kind, tone, age=0, stubble=0.0, brow="1a1210"):
    f = FACE[kind]
    base, lip, dark = rgb(tone, 0.55), rgb("9c5148", 0.42), rgb(brow, 0.8)

    def color(co, n):
        x, z = abs(co.x), co.z - f["eye"]
        c = mix(base, (base[0] * 1.12, base[1] * 0.86, base[2] * 0.8, 0.5), 0.5 * math.exp(-((x - 0.045) / 0.02) ** 2 - ((z + 0.035) / 0.02) ** 2))
        if co.y < -0.09 and co.z > f["collar"] + 0.03:
            c = mix(c, (*[v * 0.62 for v in base[:3]], 0.6), 0.65 * math.exp(-((x - 0.031) / 0.017) ** 2 - ((z - 0.004) / 0.010) ** 2))
            c = mix(c, dark, 0.92 * step(0.0058, 0.0025, abs(z - 0.0205 + (x - 0.03) ** 2 * 6)) * step(0.011, 0.016, x) * step(0.056, 0.049, x))
            c = mix(c, lip, 0.85 * step(0.0115, 0.006, abs(z + 0.0715)) * step(0.027, 0.019, x) * step(-0.132, -0.14, co.y))
            c = mix(c, (*[v * 0.35 for v in base[:3]], 0.7), 0.6 * step(0.0022, 0.0008, abs(z + 0.0715)) * step(0.026, 0.02, x))
            if stubble:
                c = mix(c, (*[v * 0.4 for v in base[:3]], 0.75), stubble * step(-0.045, -0.062, z) * step(0.075, 0.05, x))
        if age:
            c = mix(c, (*[v * 0.72 for v in base[:3]], 0.65), age * max(0, noise.noise(Vector((co.x * 30, co.y * 30, co.z * 130)))))
        return c
    return color


def ribbon(b, points, width, color, mat="creature", normal=None, taper=1.0):
    rows = []
    for i, p in enumerate(points):
        t = i / (len(points) - 1)
        ahead = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
        n = normal(p) if callable(normal) else (normal or ahead.orthogonal())
        side = ahead.cross(n).normalized()
        w = width * (1 - taper * t ** 1.5)
        c = color(t) if callable(color) else color
        rows.append((b.vert(p - side * w / 2, c, n), b.vert(p + side * w / 2, c, n)))
    for (a0, a1), (c0, c1) in zip(rows, rows[1:]):
        b.face([a0, a1, c1, c0], [(0, 0), (1, 0), (1, 1), (0, 1)], mat)


def soft_box(name, parts):
    """Boxes with rounded edges, for packs and pouches: (center, size, color[, bevel])."""
    objects = []
    for center, size, color, *rest in parts:
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1)
        for v in bm.verts:
            v.co = Vector(center) + Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=min(size) * (rest[0] if rest else 0.32), segments=3, profile=0.6, affect="EDGES")
        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        obj = link(bpy.data.objects.new(name, mesh))
        paint(obj, lambda co, n, c=color: c)
        objects.append(obj)
    return objects


class Figure:
    def __init__(self, name, kind, seed=1, bulk=None):
        self.name, self.kind, self.rng = name, kind, random.Random(seed)
        self.face = FACE[kind]
        self.rig = armature(kind)
        self.rig.name = name
        self.body = link(bpy.data.objects.new(name + "_body", base_mesh(kind).copy()))
        strip_attributes(self.body.data)
        self.body.data.materials.clear()
        weigh(self.body, self.rig)
        self.region = dominant(self.body)
        if bulk:
            normals = [v.normal.copy() for v in self.body.data.vertices]
            for i, v in enumerate(self.body.data.vertices):
                v.co += normals[i] * bulk(self.region[i], v.co)
            self.body.data.update()
        self.parts = []
        self.hidden = lambda i, co: False

    def is_(self, i, *names):
        return self.region[i].split(".")[0] in names

    def add(self, *objects, bone=None):
        for obj in objects:
            if bone:
                attach(obj, self.rig, bone)
            self.parts.append(obj)

    # -- clothing -------------------------------------------------------------------------------------------------

    def top(self, color, sleeve=1.0, hem=0.82, offset=0.02, accent=None, smooth=14, collar=0.0, wrinkle=0.012, panel=None, flare=0.0):
        """sleeve: 1 = to the wrist, 0.5 = elbow, 0 = none."""
        lm = LANDMARKS[self.kind]
        shoulder, wrist = Vector(lm["shoulder"]), Vector(lm["wrist"])
        axis = wrist - shoulder

        def along(co):
            return (Vector((abs(co.x), co.y, co.z)) - shoulder).dot(axis) / axis.length_squared

        def keep(i, co):
            if self.is_(i, "upperarm", "forearm", "hand"):
                return along(co) < max(0.1, sleeve * 0.985)
            return self.is_(i, "spine", "chest", "shoulder", "hips", "neck", "thigh") and hem < co.z < self.face["collar"] + collar

        def thickness(co):
            extra = 0.012 * step(1.15, 0.9, co.z) + flare * step(1.0, hem, co.z)
            return offset + extra

        def shade(co, n):
            c = color
            if panel and (co.z > 1.27 or along(co) > 0.55 and abs(co.x) > 0.2):
                c = panel
            if accent and (abs(co.x) < 0.012 and co.y < -0.03 and co.z < self.face["collar"]):
                c = accent
            if co.z < hem + 0.028 and abs(co.x) < 0.25 or along(co) > sleeve * 0.94 and abs(co.x) > 0.2:
                c = (*[v * 0.72 for v in c[:3]], c[3])
            k = 0.88 + 0.12 * noise.noise(co * 14)
            return (*[v * k for v in c[:3]], c[3])

        self.add(shell(self.body, "top", keep, thickness, smooth, shade, wrinkle))
        previous = self.hidden
        self.hidden = lambda i, co: previous(i, co) or (along(co) < sleeve * 0.93 if self.is_(i, "upperarm", "forearm", "hand") else self.is_(i, "spine", "chest", "shoulder", "hips", "thigh") or self.is_(i, "neck") and co.z < self.face["collar"] + collar - 0.03)

    def vest(self, color, offset=0.036, hem=0.86, pockets=True):
        def keep(i, co):
            return (self.is_(i, "spine", "chest", "hips", "thigh", "shoulder") or self.is_(i, "upperarm") and abs(co.x) < 0.165) and hem < co.z < self.face["collar"] - 0.03 and not (co.y < -0.02 and abs(co.x) < 0.028 + 0.10 * step(1.18, 1.38, co.z))
        self.add(shell(self.body, "vest", keep, offset, 16, lambda co, n: color, 0.008))
        if pockets:
            for x in (-0.095, 0.095):
                for z in (0.98, 1.2):
                    y = self.surface(x, z) - 0.012
                    self.add(*soft_box("pocket", [((x, y, z), (0.085, 0.03, 0.09), mix(color, (0, 0, 0, color[3]), 0.18))]), bone="spine" if z < 1.1 else "chest")

    def surface(self, x, z, front=True):
        """y of the outermost clothing surface at (x, z)."""
        best = 0
        for obj in self.parts:
            for v in obj.data.vertices:
                if abs(v.co.x - x) < 0.03 and abs(v.co.z - z) < 0.03:
                    best = min(best, v.co.y) if front else max(best, v.co.y)
        return best

    def pants(self, color, offset=0.016, cuff=0.11, knee=None, baggy=0.0):
        def keep(i, co):
            return self.is_(i, "hips", "thigh", "shin", "spine", "foot") and cuff < co.z < 1.0
        def shade(co, n):
            c = knee if knee and 0.38 < co.z < 0.56 and co.y < 0.0 else color
            return (*[v * (0.9 + 0.1 * noise.noise(co * 11)) for v in c[:3]], c[3])
        self.add(shell(self.body, "pants", keep, lambda co: offset + baggy * step(0.9, 0.3, co.z), 10, shade, 0.012, 10))
        previous = self.hidden
        self.hidden = lambda i, co: previous(i, co) or self.is_(i, "hips", "thigh", "shin") and co.z > cuff + 0.03

    def boots(self, color, sole=rgb("1b1a19", 0.9), height=0.2):
        for s, k in (("L", 1), ("R", -1)):
            lm = {n: Vector((v[0] * k, v[1], v[2])) for n, v in LANDMARKS[self.kind].items()}
            forward = (lm["toe"] - lm["ankle"]); forward.z = 0; forward.normalize()
            side = Vector((-forward.y, forward.x, 0))
            b = Builder()
            rings = []
            heel = lm["ankle"] - forward * 0.075
            # Cross-sections along the foot: (distance from heel, half width, top height)
            for d, w, h in ((-.018, .012, .05), (-.008, .034, .085), (.02, .042, .115), (.07, .044, .125), (.12, .046, .105), (.17, .051, .082), (.215, .05, .066), (.25, .04, .052), (.268, .016, .036)):
                ring = []
                for a in range(12):
                    t = a / 12 * math.tau
                    x, z = math.cos(t), math.sin(t)
                    p = heel + forward * d + side * (abs(x) ** 0.8 * math.copysign(1, x) * w)
                    p.z = max(0.0, h * 0.5 + h * 0.5 * abs(z) ** 0.75 * math.copysign(1, z))
                    c = sole if p.z < 0.022 else color
                    ring.append(b.vert(p, c))
                rings.append(ring)
            for r0, r1 in zip(rings, rings[1:]):
                for a in range(12):
                    b.face([r0[a], r0[(a + 1) % 12], r1[(a + 1) % 12], r1[a]][:: k], [(0, 0)] * 4, "creature")
            b.face(rings[0][::-k], [(0, 0)] * 12, "creature")
            b.face(rings[-1][::k], [(0, 0)] * 12, "creature")
            foot = b.build("boot")
            attach(foot, self.rig, lambda co, s=s, h=heel, f=forward: {f"foot.{s}": 1 - step(0.17, 0.22, (co - h).dot(f)), f"toe.{s}": step(0.17, 0.22, (co - h).dot(f))})
            self.parts.append(foot)
        if height:
            self.add(shell(self.body, "shaft", lambda i, co: self.is_(i, "shin", "foot") and 0.07 < co.z < height, 0.018, 8, lambda co, n: mix(color, rgb("111111", 0.8), 0.5 * step(height - 0.03, height - 0.01, co.z)), ratio=0.4))
        previous = self.hidden
        self.hidden = lambda i, co: previous(i, co) or self.is_(i, "foot", "toe") or self.is_(i, "shin") and co.z < max(height - 0.02, 0.09)

    def wrap(self, color, top=1.0, bottom=0.2, flare=0.06, pattern=None, ragged=0.0, mat_bones=True):
        """A sarong or gown: a lathe around the hips, weighted across both thighs."""
        b = Builder()
        sides, rows = 30, 16
        rings = []
        for r in range(rows + 1):
            t = r / rows
            z = top + (bottom - top) * t
            ring = []
            for s in range(sides):
                a = s / sides * math.tau
                fold = 1 + 0.045 * t * math.sin(a * 9 + 2 * math.sin(a * 2)) + 0.02 * math.sin(a * 5 + z * 6)
                rx, ry = (0.175 + flare * t + 0.045 * math.sin(math.pi * min(1, t * 1.7))) * fold, (0.135 + flare * t) * fold
                q = Vector((math.cos(a) * rx, math.sin(a) * ry - 0.012, z))
                if ragged and r == rows:
                    q.z += ragged * (0.5 + noise.noise(Vector((a * 3, 1, 0))))
                c = pattern(a, z) if pattern else color
                ring.append(b.vert(q, (*[v * (0.86 + 0.14 * fold) for v in c[:3]], c[3])))
            rings.append(ring)
        for r0, r1 in zip(rings, rings[1:]):
            for s in range(sides):
                b.face([r0[s], r1[s], r1[(s + 1) % sides], r0[(s + 1) % sides]], [(0, 0)] * 4, "creature")
        obj = b.build("wrap")

        def weights(co):
            down = step(0.95, 0.55, co.z) if mat_bones else 0
            left = 0.5 + 0.5 * max(-1, min(1, co.x / 0.09))
            low = step(0.6, 0.3, co.z) * 0.55 if mat_bones else 0
            return {"hips": 1 - down, "thigh.L": down * left * (1 - low), "thigh.R": down * (1 - left) * (1 - low), "shin.L": down * left * low, "shin.R": down * (1 - left) * low}
        attach(obj, self.rig, weights)
        self.parts.append(obj)

    # -- head -----------------------------------------------------------------------------------------------------

    def eyes(self, iris="2a1a10", glow=None):
        b = Builder()
        r = 0.0136
        for k in (1, -1):
            c = Vector((0.031 * k, self.face["y"] + 0.001, self.face["eye"]))
            rings = []
            for i, a in enumerate((0, 0.22, 0.24, 0.55, 0.58, 0.85, 1.2, 1.7)):
                ring = []
                for s in range(12):
                    t = s / 12 * math.tau
                    d = Vector((math.sin(a) * math.cos(t), -math.cos(a), math.sin(a) * math.sin(t)))
                    color = glow or (rgb("050404", 0.08) if a < 0.23 else rgb(iris, 0.08) if a < 0.56 else rgb("a99c90", 0.2))
                    ring.append(b.vert(c + d * r, color, d))
                rings.append(ring)
            for r0, r1 in zip(rings, rings[1:]):
                for s in range(12):
                    b.face([r0[s], r1[s], r1[(s + 1) % 12], r0[(s + 1) % 12]], [(0, 0)] * 4, "glow" if glow else "creature")
        self.add(b.build("eyes"), bone="head")

    def scalp(self, name, offset, smooth, color, front, back, wrinkle=0.0, sides=None, ratio=1.0, shape=None):
        """A cap over the skull. front/back: lowest z above the eye line, at the forehead and at the nape."""
        e = self.face["eye"]
        def keep(i, co):
            if not self.is_(i, "head", "neck"):
                return False
            t = step(-0.115, 0.0, co.y)
            limit = e + front + (back - front) * t
            ear = abs(co.x) > 0.074 and -0.035 < co.y < 0.02 and co.z < e + 0.012
            return co.z > limit and not (ear and sides is None)
        self.add(shell(self.body, name, keep, offset, smooth, color, wrinkle, 26, hem=0.006, ratio=ratio, shape=shape))

    def hair(self, color="14100e", front=0.064, back=-0.075, tufts=170, length=0.04, volume=0.012):
        base = rgb(color, 0.82)
        shade = lambda co, n: (*[v * (0.75 + 0.7 * abs(noise.noise(Vector((co.x * 70, co.y * 12, co.z * 12))))) for v in base[:3]], 0.82)
        self.scalp("hair", volume, 3, shade, front, back, 0.007)
        cap = self.parts[-1]
        b = Builder()
        # Pick by area, not by vertex: the mesh is dense around ears and face, which would leave the crown bald.
        faces = [p for p in cap.data.polygons if p.normal.z > -0.35]
        areas = [p.area for p in faces]
        whorl = Vector((0.008, 0.012, 0))
        for face in self.rng.choices(faces, areas, k=int(tufts * 1.7)):
            n, root = face.normal, face.center
            away = Vector((root.x - whorl.x, root.y - whorl.y, 0))
            away = away.normalized() if away.length > 0.004 else Vector((0, -1, 0))
            # Hair turns around the whorl, falls at the sides and sweeps forward over the brow.
            flow = away * 0.8 + Vector((-away.y, away.x, 0)) * 0.4 + Vector((self.rng.uniform(-.3, .3), self.rng.uniform(-.3, .3), -0.45 + self.rng.uniform(-.25, .3)))
            flow = (flow - n * flow.dot(n)).normalized()
            l = length * self.rng.uniform(0.6, 1.3)
            pts = [root + n * 0.001, root + flow * l * 0.5 + n * 0.012, root + flow * l + n * 0.004]
            k = self.rng.uniform(0.7, 1.7)
            ribbon(b, pts, 0.017, (*[c * k for c in base[:3]], 0.82), normal=n.copy())
        self.add(b.build("tufts"), bone="head")

    def long_hair(self, color, count, length, cover_face=False, width=0.03, spread=0.02):
        base = rgb(color, 0.42)
        e = self.face["eye"]
        b = Builder()
        for i in range(count):
            a = (i / count) * math.tau + self.rng.uniform(-0.05, 0.05)
            front = math.sin(a) < -0.45
            if front and not cover_face and abs(math.cos(a)) < 0.8:
                continue
            top = Vector((math.cos(a) * 0.03, -0.045 + math.sin(a) * 0.035, e + 0.108))
            brow = Vector((math.cos(a) * 0.088, -0.045 + math.sin(a) * (0.128 if front else 0.105), e + 0.035))
            jaw = Vector((math.cos(a) * (0.095 + spread), -0.04 + math.sin(a) * (0.135 if front else 0.112), e - 0.1))
            l = length * self.rng.uniform(0.75, 1.1) * (0.7 if front else 1)
            end = Vector((math.cos(a) * (0.13 + spread * 2), -0.03 + math.sin(a) * (0.19 if front else 0.15), e - 0.1 - l))
            points = [top, brow, brow.lerp(jaw, .5), jaw, jaw.lerp(end, .35) + Vector((0, 0.01, 0)), jaw.lerp(end, .7), end]
            k = self.rng.uniform(0.6, 1.8)
            ribbon(b, points, width * self.rng.uniform(0.8, 1.3), (*[c * k for c in base[:3]], 0.42), normal=Vector((math.cos(a), math.sin(a), 0.1)).normalized(), taper=0.75)
        obj = b.build("longhair")
        neck = self.face["collar"]
        attach(obj, self.rig, lambda co: {"head": step(neck - 0.05, neck + 0.05, co.z), "chest": (1 - step(neck - 0.05, neck + 0.05, co.z)) * step(1.0, 1.15, co.z), "spine": (1 - step(1.0, 1.15, co.z))})
        self.parts.append(obj)

    def ponytail(self, color):
        base = rgb(color, 0.45)
        e = self.face["eye"]
        b = Builder()
        for i in range(16):
            a = i * 2.399
            o = Vector((math.cos(a), 0.2, math.sin(a))) * 0.018 * math.sqrt(i / 16)
            p = [Vector((0, 0.062, e + 0.01)) + o, Vector((0, 0.105, e + 0.0)) + o * 1.5, Vector((0, 0.115, e - 0.07)) + o * 1.8, Vector((0, 0.105, e - 0.2)) + o]
            k = 0.7 + 0.9 * self.rng.random()
            ribbon(b, p, 0.026, (*[c * k for c in base[:3]], 0.45), normal=Vector((math.cos(a), 0.6, math.sin(a))).normalized(), taper=0.7)
        self.add(b.build("ponytail"), bone=lambda co: {"head": step(e - 0.22, e - 0.02, co.z), "chest": 1 - step(e - 0.22, e - 0.02, co.z)})

    def hijab(self, color):
        e = self.face["eye"]
        def keep(i, co):
            if self.is_(i, "head", "neck"):
                oval = (abs(co.x) / 0.062) ** 2 + ((co.z - (e - 0.03)) / 0.088) ** 2
                return not (oval < 1 and co.y < -0.055)
            return self.is_(i, "chest", "shoulder", "upperarm") and co.z > self.face["collar"] - 0.13 and abs(co.x) < 0.17
        shade = lambda co, n: (*[v * (0.82 + 0.3 * noise.noise(Vector((co.x * 9, co.y * 9, co.z * 34)))) for v in color[:3]], color[3])
        self.add(shell(self.body, "hijab", keep, lambda co: 0.019 + 0.022 * step(e - 0.06, e - 0.17, co.z), 11, shade, 0.010, 15, hem=0.01))

    def cap(self, kind, color, trim=None):
        e = self.face["eye"]
        b = Builder()
        center = Vector((0, -0.045, 0))
        if kind == "beanie":
            self.scalp("beanie", 0.017, 5, lambda co, n: (*[v * (0.85 + 0.15 * math.sin(co.x * 420)) for v in color[:3]], 0.95), 0.042, -0.045, sides=True)
            b.tube([center + Vector((math.cos(a) * 0.098, math.sin(a) * 0.118, e + 0.042 - 0.045 * (math.sin(a) * 0.5 + 0.5))) for a in (i / 20 * math.tau for i in range(21))], [0.016] * 21, "creature", 6, lambda t, p: trim or color, 1)
        elif kind == "iket":
            pattern = lambda co, n: trim if (math.sin(co.x * 160 + co.z * 90) * math.sin(co.z * 170 - co.y * 80)) > 0.45 else color
            self.scalp("iket", 0.015, 5, pattern, 0.046, -0.03, sides=True)
            for s in (-1, 1):
                ribbon(b, [Vector((0, 0.075, e + 0.0)), Vector((0.035 * s, 0.105, e - 0.01)), Vector((0.05 * s, 0.11, e - 0.075))], 0.04, color, normal=Vector((0.2 * s, 1, 0)), taper=0.7)
        elif kind == "caping":
            n = 28
            rings = [[b.vert(center + Vector((math.cos(s / n * math.tau) * r, math.sin(s / n * math.tau) * r, e + z)), mix(rgb("c9a45c", .8), rgb("7d5c2c", .85), (s % 2) * 0.7 + 0.2 * (i % 2))) for s in range(n)] for i, (r, z) in enumerate(((0.012, .205), (.07, .172), (.14, .125), (.215, .07), (.262, .034), (.255, .028), (.14, .105), (.02, .17)))]
            for r0, r1 in zip(rings, rings[1:]):
                for s in range(n):
                    b.face([r0[s], r1[s], r1[(s + 1) % n], r0[(s + 1) % n]], [(0, 0)] * 4, "creature")
        elif kind == "helmet":
            self.scalp("helmet", 0.03, 12, lambda co, n: trim if abs(co.x) < 0.014 else color, 0.05, -0.02, sides=True)
        if b.faces:
            self.add(b.build("cap"), bone="head")

    def moustache(self, color):
        e = self.face["eye"]
        b = Builder()
        for i in range(34):
            s = 1 if i % 2 else -1
            x = self.rng.uniform(0.002, 0.024)
            p = Vector((x * s, -0.153 + x * 0.5, e - 0.056 - x * 0.12))
            ribbon(b, [p, p + Vector((0.008 * s, -0.004, -0.007)), p + Vector((0.013 * s, 0.001, -0.016))], 0.006, rgb(color, 0.7, self.rng.uniform(0.7, 1.1)), normal=Vector((0, -1, 0.2)))
        self.add(b.build("moustache"), bone="head")

    def glasses(self):
        e = self.face["eye"]
        b = Builder()
        for s in (-1, 1):
            c = Vector((0.032 * s, -0.152, e - 0.002))
            b.tube([c + Vector((math.cos(a) * 0.021, abs(math.cos(a)) * 0.004, math.sin(a) * 0.02)) for a in (i / 16 * math.tau for i in range(17))], [0.0017] * 17, "creature", 5, lambda t, p: (.02, .02, .025, .3), 1)
            b.tube([c + Vector((0.02 * s, 0.004, 0.004)), Vector((0.079 * s, -0.06, e + 0.004)), Vector((0.082 * s, -0.01, e - 0.004))], [0.0016] * 3, "creature", 4, lambda t, p: (.02, .02, .025, .3), 1)
        b.tube([Vector((-0.012, -0.153, e)), Vector((0.012, -0.153, e))], [0.0016] * 2, "creature", 4, lambda t, p: (.02, .02, .025, .3), 1)
        self.add(b.build("glasses"), bone="head")

    # -- gear -----------------------------------------------------------------------------------------------------

    def backpack(self, color, trim, mat=None):
        y = self.surface(0, 1.2, front=False) + 0.115
        dark = mix(color, (0, 0, 0, color[3]), 0.35)
        self.add(*soft_box("pack", [((0, y, 1.13), (0.32, 0.21, 0.5), color, .3), ((0, y - 0.005, 1.41), (0.3, 0.23, 0.13), trim, .4), ((0, y + 0.11, 1.05), (0.22, 0.08, 0.25), dark, .4),
                                    ((-0.185, y, 1.03), (0.08, 0.14, 0.24), dark, .4), ((0.185, y, 1.03), (0.08, 0.14, 0.24), dark, .4)]), bone="chest")
        b = Builder()
        b.tube([(-0.22, y - 0.01, 0.83), (0, y - 0.01, 0.83), (0.22, y - 0.01, 0.83)], [0.066] * 3, "creature", 12, lambda t, p: mat or rgb("3a5a6a", .9), 1, cap=True)
        tree = BVHTree.FromPolygons(*self.merged())
        for s in (-1, 1):
            path = [Vector((0.075 * s, y - 0.1, 1.36)), Vector((0.085 * s, 0.03, 1.42)), Vector((0.092 * s, -0.08, 1.35)), Vector((0.105 * s, -0.16, 1.24)), Vector((0.135 * s, -0.12, 1.1)), Vector((0.165 * s, 0.0, 1.0)), Vector((0.15 * s, y - 0.1, 0.97))]
            dense = [path[i].lerp(path[i + 1], k / 3) for i in range(len(path) - 1) for k in range(3)] + [path[-1]]
            snapped = []
            for p in dense:
                hit, n, _, _ = tree.find_nearest(p)
                snapped.append((hit + n * 0.012, n) if (hit - p).length < 0.14 else (p, Vector((0, 1, 0))))
            for lift, w, c in ((0, 0.055, trim), (0.006, 0.02, dark)):
                ribbon(b, [q + n * lift for q, n in snapped], w, c, normal=snapped[len(snapped) // 2][1], taper=0)
                ribbon(b, [q + n * lift for q, n in snapped][::-1], w, c, normal=-snapped[len(snapped) // 2][1], taper=0)
        self.add(b.build("straps"), bone="chest")

    def merged(self):
        verts, faces = [], []
        for obj in self.parts:
            base = len(verts)
            verts += [v.co.copy() for v in obj.data.vertices]
            faces += [[base + i for i in p.vertices] for p in obj.data.polygons]
        return verts, faces

    def chest_camera(self):
        y = self.surface(0, 1.12) - 0.05
        black = rgb("131314", 0.4)
        self.add(*soft_box("camera", [((0, y, 1.12), (0.125, 0.06, 0.085), black, .2), ((0, y, 1.17), (0.05, 0.05, 0.03), black, .2)]), bone="chest")
        b = Builder()
        b.tube([(0, y - 0.03, 1.115), (0, y - 0.10, 1.11), (0, y - 0.105, 1.11)], [0.034, 0.037, 0.03], "creature", 14, lambda t, p: black, 1, cap=True)
        self.add(b.build("lens"), bone="chest")

    def rope_coil(self, color):
        b = Builder()
        for k in range(6):
            pts = []
            for i in range(25):
                a = i / 24 * math.tau
                x, z = 0.02 + math.sin(a) * (0.17 + k * 0.003), 1.2 + math.cos(a) * (0.21 + k * 0.004)
                front = math.cos(a - 0.6)
                pts.append(Vector((x - (z - 1.2) * 0.45, (-0.175 if front > -2 and i % 25 < 13 else 0.15) * (1 - abs(math.cos(a)) ** 6 * 0.9) + k * 0.004, z)))
            b.tube(pts, [0.009] * 25, "creature", 5, lambda t, p: color, 1)
        self.add(b.build("rope"), bone="chest")

    # -- assembly -------------------------------------------------------------------------------------------------

    def finish(self, painter, scale=1.0, lod1=0.22, body_ratio=0.6):
        body = self.body
        paint(body, painter)
        bm = bmesh.new()
        bm.from_mesh(body.data)
        bm.verts.ensure_lookup_table()
        hidden = [self.hidden(v.index, v.co) for v in bm.verts]
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if all(hidden[v.index] for v in f.verts)], context="FACES")
        bm.to_mesh(body.data)
        bm.free()
        decimate(body, body_ratio)
        for obj in [body, *self.parts]:
            for modifier in [m for m in obj.modifiers if m.type != "ARMATURE"]:
                obj.modifiers.remove(modifier)
            if not obj.data.materials:
                obj.data.materials.append(material("creature"))
            for layer in list(obj.data.uv_layers):
                obj.data.uv_layers.remove(layer)
            obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
        bpy.ops.object.select_all(action="DESELECT")
        for obj in [body, *self.parts]:
            obj.select_set(True)
        bpy.context.view_layer.objects.active = body
        bpy.ops.object.join()
        body.name = "LOD0"
        if not any(m.type == "ARMATURE" for m in body.modifiers):
            body.modifiers.new("Armature", "ARMATURE").object = self.rig
        body.parent = self.rig
        far = link(body.copy())
        far.data = body.data.copy()
        far.name = "LOD1"
        decimate(far, lod1)
        self.rig.scale = (scale,) * 3
        counts = triangles(body), triangles(far)
        size = export([self.rig, body, far], f"characters/{self.name}", export_skins=True, export_def_bones=False)
        report = f"{self.name}:{counts[0]}/{counts[1]} {size // 1024}K"
        body.name, far.name = f"{self.name}_LOD0", f"{self.name}_LOD1"
        far.hide_viewport = far.hide_render = True
        return report


def person(name):
    f = None
    if name == "arga":
        f = Figure(name, "male", 1)
        f.pants(rgb("3a3d42"), knee=rgb("26282c")); f.boots(rgb("4a3526", .7))
        f.top(rgb("56693a", .6), panel=rgb("414f2c", .6), accent=rgb("c96a1e", .6), collar=0.02, offset=0.024)
        f.backpack(rgb("c4621c", .8), rgb("2e3236", .8)); f.hair(); f.eyes()
        return f.finish(skin_painter("male", "a8714d", stubble=0.35), 1.05)
    if name == "kirana":
        f = Figure(name, "female", 2)
        f.pants(rgb("40382f"), knee=rgb("2c2620")); f.boots(rgb("5a4030", .7))
        f.top(rgb("cf9a22", .6), panel=rgb("a87815", .6), accent=rgb("2b2b2e", .6), collar=0.02, offset=0.024)
        f.backpack(rgb("2f3a45", .8), rgb("4d5a63", .8), rgb("a34d2a", .9)); f.chest_camera(); f.hair(front=0.058, back=-0.07, tufts=90, length=0.05); f.ponytail("14100e"); f.eyes()
        return f.finish(skin_painter("female", "c08a64"), 1.02)
    if name == "karta":
        f = Figure(name, "male", 3)
        f.pants(rgb("18181a"), baggy=0.03, cuff=0.2); f.boots(rgb("3b2a1c", .8), height=0)
        f.top(rgb("1c1c1f"), offset=0.028, sleeve=0.92, hem=0.78, accent=rgb("3a3a3f"), collar=-0.005, flare=0.02)
        f.cap("iket", rgb("3a2618"), rgb("b58a4a")); f.moustache("d8d4cc"); f.eyes()
        return f.finish(skin_painter("male", "94613f", age=0.8, brow="8d8880"), 0.98)
    if name == "rini":
        f = Figure(name, "female", 4)
        f.pants(rgb("4c4231")); f.boots(rgb("1f1c1a", .55), height=0.26)
        f.top(rgb("94805a"), offset=0.02, accent=rgb("6d5d3e"), hem=0.84, wrinkle=0.008); f.hijab(rgb("2c4433", .9)); f.eyes()
        f.add(*soft_box("radio", [((0.115, f.surface(0.11, 1.24) - 0.018, 1.25), (0.045, 0.03, 0.11), rgb("151515", .5), .2)]), bone="chest")
        return f.finish(skin_painter("female", "b98660"), 1.02)
    if name == "imas":
        f = Figure(name, "female", 5, bulk=lambda r, co: 0.022 * (r in ("hips", "spine", "chest")) + 0.01 * ("arm" in r or "thigh" in r))
        flower = lambda a, z: rgb("c99b4a") if math.sin(a * 11 + z * 9) * math.sin(z * 46) > 0.55 else rgb("5a2f28")
        f.wrap(rgb("5a2f28"), 1.0, 0.1, 0.05, flower); f.boots(rgb("6a4a30", .8), height=0)
        f.top(rgb("34406b"), offset=0.026, sleeve=0.72, hem=0.80, flare=0.02); f.hijab(rgb("e3d6bd", .9)); f.eyes()
        f.hidden = (lambda h: lambda i, co: h(i, co) or f.is_(i, "thigh", "hips", "shin") and co.z > 0.16)(f.hidden)
        return f.finish(skin_painter("female", "b27d58", age=0.25), 0.97)
    if name == "dadang":
        f = Figure(name, "male", 6)
        f.pants(rgb("3a4048"), cuff=0.42, offset=0.024); f.boots(rgb("20201f", .8), height=0)
        f.top(rgb("5b7693"), offset=0.016, sleeve=0.42, hem=0.86); f.cap("iket", rgb("2d3f63"), rgb("c0b48c")); f.eyes()
        sash = Builder()
        tree = BVHTree.FromPolygons(*f.merged())
        path = [Vector((0.12, 0.2, 1.08)), Vector((0.115, 0.2, 1.3)), Vector((0.11, 0.03, 1.5)), Vector((0.105, -0.2, 1.3)), Vector((0.1, -0.22, 1.08))]
        dense = [path[i].lerp(path[i + 1], k / 6) for i in range(4) for k in range(6)] + [path[-1]]
        hits = [tree.find_nearest(p) for p in dense]
        for lift, flip in ((0.016, 1), (0.012, -1)):
            ribbon(sash, [h[0] + h[1] * lift for h in hits][::flip], 0.1, lambda t: rgb("35508a") if round(t * 24) % 4 < 2 else rgb("d8d2c0"), normal=lambda p: tree.find_nearest(p)[1] * flip, taper=0)
        f.add(sash.build("sash"), bone="chest")
        return f.finish(skin_painter("male", "875535", stubble=0.15), 1.0)
    if name == "asep":
        f = Figure(name, "male", 7)
        f.pants(rgb("5a5142"), knee=rgb("40392e")); f.boots(rgb("35302b", .7))
        f.top(rgb("272c36", .6), panel=rgb("363e4c", .6), collar=0.02, offset=0.023); f.rope_coil(rgb("6f8f74")); f.hair(tufts=60); f.cap("iket", rgb("9e2b22"), rgb("e2c9a0")); f.eyes()
        return f.finish(skin_painter("male", "a0693f"), 1.02)
    if name == "togar":
        f = Figure(name, "male", 8, bulk=lambda r, co: 0.012 * (r in ("spine", "chest", "hips")))
        f.pants(rgb("22283a"), knee=rgb("181c28")); f.boots(rgb("171717", .55), height=0.26)
        f.top(rgb("2a3246"), offset=0.018, sleeve=0.75, collar=0.01); f.vest(rgb("d4581a", .75)); f.hair(front=0.066, tufts=120, length=0.025); f.eyes()
        return f.finish(skin_painter("male", "9c6846", stubble=0.4), 1.05)
    if name == "laras":
        f = Figure(name, "female", 9)
        f.pants(rgb("5e5a46")); f.boots(rgb("6b4d33", .7))
        f.top(rgb("e0dacb"), offset=0.017, sleeve=0.9); f.vest(rgb("5f6840")); f.hijab(rgb("6ba4a2", .9)); f.glasses(); f.eyes()
        return f.finish(skin_painter("female", "c79270"), 1.0)
    if name == "suhro":
        f = Figure(name, "male", 10)
        f.pants(rgb("4b3d2d"), baggy=0.02, cuff=0.25); f.boots(rgb("3b2a1c", .8), height=0)
        f.top(rgb("6e5138"), offset=0.026, sleeve=0.8, hem=0.80, flare=0.02); f.hair("b9b4aa", tufts=60, length=0.02); f.cap("caping", None); f.moustache("cfcac0"); f.eyes()
        return f.finish(skin_painter("male", "8c5a3a", age=0.8, brow="a09a90"), 0.95)
    if name == "made":
        f = Figure(name, "male", 11)
        f.pants(rgb("2b2d33")); f.boots(rgb("5d4632", .7))
        f.top(rgb("1f6a72", .5), panel=rgb("174e55", .5), offset=0.034, collar=0.03, wrinkle=0.02, accent=rgb("0f3a40", .5)); f.backpack(rgb("30343c", .8), rgb("1f6a72", .8)); f.cap("beanie", rgb("7d7f84"), rgb("5e6066")); f.eyes()
        return f.finish(skin_painter("male", "a87550"), 1.03)
    if name == "ojo":
        f = Figure(name, "male", 12)
        f.pants(rgb("38423a"), cuff=0.38, offset=0.022); f.boots(rgb("33291f", .8), height=0)
        f.top(rgb("7d8a6e"), offset=0.022, sleeve=0.7, hem=0.82, flare=0.01); f.hair("3b3835", tufts=110, length=0.03); f.moustache("4a4642"); f.eyes()
        return f.finish(skin_painter("male", "855434", age=0.45), 0.98)
    if name == "dimas":
        f = Figure(name, "male", 13)
        f.pants(rgb("3b352c"), knee=rgb("2a241c")); f.boots(rgb("3a2c20", .8))
        mud = rgb("3a2a1c", .95)
        f.top(rgb("26304a", .75), panel=rgb("1e2740", .75), offset=0.022, collar=0.02); f.hair(tufts=220, length=0.05); f.eyes()
        for obj in f.parts:
            paint(obj, lambda co, n, o=[tuple(c.color) for c in obj.data.color_attributes["Color"].data], k=[0]: mix(o[k.__setitem__(0, k[0] + 1) or k[0] - 1], mud, max(0, noise.noise(co * 7) * 1.6)))
        return f.finish(skin_painter("male", "a87552", stubble=0.6), 1.03)
    raise KeyError(name)


def kuntilanak():
    f = Figure("kuntilanak", "female", 20)
    white = rgb("cfd3cf", 0.9)
    stain = lambda a, z: mix(white, rgb("6b6a5c", .95), step(0.5, -0.1, z) * 0.7 + 0.25 * noise.noise(Vector((a * 2, z * 4, 0))))
    f.wrap(white, 1.06, -0.12, 0.16, stain, ragged=0.22, mat_bones=False)
    f.top(white, offset=0.03, sleeve=1.0, hem=0.95, flare=0.05, collar=-0.02, wrinkle=0.02)
    sleeves = f.parts[-1]
    wrist = LANDMARKS["female"]["wrist"]
    for v in sleeves.data.vertices:
        t = step(0.2, wrist[0], abs(v.co.x))
        v.co.z -= 0.10 * t * max(0, -v.normal.z + 0.3)
    f.scalp("hair", 0.012, 3, lambda co, n: rgb("0b0a0c", .4), 0.05, -0.08, 0.004, sides=True)
    f.long_hair("0c0b0d", 120, 0.72, cover_face=True, width=0.026)
    f.eyes("701010")
    f.hidden = (lambda h: lambda i, co: h(i, co) or f.is_(i, "hips", "thigh", "shin", "foot", "toe"))(f.hidden)
    pale = skin_painter("female", "a9aea9", brow="2a2627")
    e = FACE["female"]["eye"]
    painter = lambda co, n: mix(pale(co, n), rgb("1c1316", .6), 0.8 * math.exp(-((abs(co.x) - 0.031) / 0.017) ** 2 - ((co.z - e) / 0.015) ** 2) * (co.y < -0.1))
    return f.finish(painter, 1.08)


def genderuwo():
    def bulk(region, co):
        r = region.split(".")[0]
        return {"chest": 0.055, "shoulder": 0.06, "upperarm": 0.045, "forearm": 0.038, "hand": 0.014, "spine": 0.05, "neck": 0.045, "thigh": 0.03, "shin": 0.028, "hips": 0.03, "head": 0.008}.get(r, 0)
    f = Figure("genderuwo", "male", 21, bulk)
    f.wrap(rgb("2a2018"), 0.98, 0.5, 0.10, ragged=0.12)
    f.eyes(glow=(1.0, 0.42, 0.06, 0.2))
    b = Builder()
    eye = FACE["male"]["eye"]
    weights = []
    for v in f.body.data.vertices:
        region = f.region[v.index].split(".")[0]
        face = region == "head" and v.co.y < -0.075 and abs(v.co.x) < 0.055 and eye - 0.09 < v.co.z < eye + 0.03
        if face or region in ("fingers", "toe") or f.rng.random() > (0.24 if region != "head" else 0.55):
            continue
        n = v.normal
        flow = Vector((0, 0.12, -1)) - n * (-n.z)
        flow = flow.normalized() if flow.length > 0.1 else Vector((0, 1, 0))
        l = f.rng.uniform(0.07, 0.16) * (1.25 if region in ("shoulder", "forearm", "head") else 1)
        k = f.rng.uniform(0.6, 1.9)
        base = rgb("231812", .95)
        ribbon(b, [v.co + n * 0.0, v.co + n * 0.03 + flow * l * 0.45, v.co + n * 0.02 + flow * l], 0.034, lambda t, k=k: (*[c * k * (0.6 + 0.8 * t) for c in base[:3]], .95), normal=n.copy(), taper=0.9)
        weights.append(v.index)
    fur = b.build("fur")
    groups = f.body.vertex_groups
    for i, source in enumerate(weights):
        for g in f.body.data.vertices[source].groups:
            name = groups[g.group].name
            (fur.vertex_groups.get(name) or fur.vertex_groups.new(name=name)).add(list(range(i * 6, i * 6 + 6)), g.weight, "REPLACE")
    fur.parent = f.rig
    f.parts.append(fur)
    hide = rgb("2c2019", .8)
    return f.finish(lambda co, n: (*[v * (0.8 + 0.5 * noise.noise(co * 20)) for v in hide[:3]], .8), 1.52, lod1=0.35)


PEOPLE = ["arga", "kirana", "karta", "rini", "imas", "dadang", "asep", "togar", "laras", "suhro", "made", "ojo", "dimas"]


def build_people(names=None):
    for name in names or PEOPLE + ["kuntilanak", "genderuwo"]:
        reset()
        bpy.context.scene.frame_set(0)
        print({"kuntilanak": kuntilanak, "genderuwo": genderuwo}.get(name, lambda: person(name))())


def build_clips():
    reset()
    for action in [a for a in bpy.data.actions]:
        bpy.data.actions.remove(action)
    rig = armature("male")
    clips = humanoid_clips()
    for name, (seconds, fn) in clips.items():
        make_clip(rig, name, seconds, fn)
    size = export([rig], "characters/clips", animations=True, export_animation_mode="NLA_TRACKS", export_force_sampling=False, export_def_bones=False)
    print(f"{len(clips)} clips, {size // 1024} KiB")
