"""Trees, undergrowth and rocks, each with a detailed mesh (<name>) and a cheap one (<name>_lod1)."""
import math
import random

from mathutils import Matrix, Vector, noise

BROAD, FERN, BAMBOO, GRASS = (0, 0), (1, 0), (0, 1), (1, 1)


def flex(height, top, phase, ao=1.0, extra=0.0):
    return (min(1.0, (height / top) ** 1.6 * 0.6 + extra), phase, ao)


def crown_cluster(b, center, tip, size, count, rng, crown_center, top, droop=0.25, cell=BROAD, ao=1.0):
    for k in range(count):
        out = (tip - crown_center)
        out = Vector((out.x, out.y, out.z * 0.55 + 0.35)).normalized()
        spread = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.45, 0.8)))
        direction = (out + spread * 0.85).normalized()
        up = Vector((rng.uniform(-0.7, 0.7), rng.uniform(-0.7, 0.7), 1))
        phase = rng.random()
        s = size * rng.uniform(0.8, 1.25)
        # Interior and lower leaves receive less sky light.
        shade = ao * (0.62 + 0.38 * max(0, min(1, (tip.z - crown_center.z) / max(1, top - crown_center.z) * 0.6 + 0.5)))
        b.card(tip - direction * s * 0.35, direction, up, s, s, cell, lambda t: flex(tip.z, top, phase, shade * (0.7 + 0.3 * t), 0.12 + 0.28 * t),
               segments=2, droop=droop, center=crown_center - Vector((0, 0, size)), cup=0.15)


def broadleaf(name, height, trunk, crown_radius, crown_base, limbs, clusters, card, seed, buttressed, lod):
    rng = random.Random(seed)
    b = Builder()
    lean = Vector((rng.uniform(-0.03, 0.03), rng.uniform(-0.03, 0.03), 0))
    steps, sides = (9, 10) if lod == 0 else (4, 5)
    path = [Vector((0, 0, -0.6)) + (lean * height + Vector((0, 0, height * 0.86))) * (i / steps) + Vector((math.sin(i * 1.3), math.cos(i * 1.7), 0)) * trunk * 0.35 * (i / steps) for i in range(steps + 1)]
    fins = rng.randint(4, 5)
    def buttress(angle, t):
        z = t * height * 0.86
        return 1 + (1.5 * math.exp(-z / 0.9) * max(0, math.cos(angle * fins)) ** 1.5 + 0.35 * math.exp(-z / 0.5) if buttressed else 0.3 * math.exp(-z / 0.4))
    radii = [trunk * (1 - 0.72 * (i / steps) ** 0.9) for i in range(steps + 1)]
    b.tube(path, radii, "bark", sides, lambda t, p: flex(max(p.z, 0), height, 0.5, 0.55 + 0.45 * min(1, max(p.z, 0) / 2), 0), 0.45, 0.12 if lod == 0 else 0, buttress=buttress)

    center = Vector((lean.x * height, lean.y * height, crown_base + (height - crown_base) * 0.45))
    tips = []
    for i in range(limbs):
        t = 0.45 + 0.55 * i / max(1, limbs - 1)
        start = path[0].lerp(path[-1], t) if crown_base / height < 0.5 else path[0].lerp(path[-1], 0.62 + 0.38 * i / limbs)
        a = i * 2.399 + rng.uniform(-0.3, 0.3)
        reach = crown_radius * rng.uniform(0.6, 0.95) * (1 - 0.35 * i / limbs)
        end = Vector((center.x + math.cos(a) * reach, center.y + math.sin(a) * reach, start.z + rng.uniform(0.18, 0.42) * reach + 0.6))
        middle = start.lerp(end, 0.5) + Vector((0, 0, -reach * 0.08))
        if lod == 0 or i % 2 == 0:
            b.tube([start, middle, end], [trunk * 0.3, trunk * 0.18, trunk * 0.05], "bark", 5 if lod == 0 else 3, lambda s, p: flex(p.z, height, 0.5, 0.7), 0.6)
        tips += [end, middle.lerp(end, 0.45) + Vector((0, 0, 0.5))]
    count = clusters if lod == 0 else clusters // 4
    for i in range(count):
        if i < len(tips):
            tip = tips[i]
        else:
            a, u = i * 2.399, (i + 0.5) / count
            r = crown_radius * math.sqrt(1 - (2 * u - 1) ** 2) * rng.uniform(0.7, 1.0)
            tip = center + Vector((math.cos(a) * r, math.sin(a) * r, (2 * u - 1) * (height - crown_base) * 0.5 + 0.4))
        crown_cluster(b, center, tip, card * (1 if lod == 0 else 2.0), 3 if lod == 0 else 2, rng, center, height)
    return b.build(name + ("" if lod == 0 else "_lod1"))


def bamboo(lod):
    rng = random.Random(41)
    b = Builder()
    culms = 17 if lod == 0 else 8
    for i in range(culms):
        a, r = i * 2.399, 0.16 * math.sqrt(i + 0.6)
        base = Vector((math.cos(a) * r, math.sin(a) * r, -0.3))
        height, lean = rng.uniform(8.5, 12.5), rng.uniform(0.9, 2.9)
        out = Vector((math.cos(a), math.sin(a), 0))
        steps = 7 if lod == 0 else 4
        points = [base + Vector((0, 0, height * t)) + out * lean * t ** 2.4 - Vector((0, 0, lean * 0.35 * t ** 4)) for t in (k / steps for k in range(steps + 1))]
        phase = rng.random()
        b.tube(points, [0.055 * (1 - 0.75 * k / steps) for k in range(steps + 1)], "bamboo", 6 if lod == 0 else 3,
               lambda t, p, phase=phase: (min(1, max(0, p.z) / 12) ** 2 * 0.9, phase, 0.45 + 0.55 * min(1, max(0, p.z) / 5)), 1.0)
        leaves = 9 if lod == 0 else 4
        for k in range(leaves):
            t = 0.38 + 0.62 * k / leaves
            j = min(steps - 1, int(t * steps))
            p = points[j].lerp(points[j + 1], t * steps - j)
            d = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.1, 0.5))) + out * 0.5
            s = rng.uniform(1.1, 1.7) * (1 if lod == 0 else 1.7)
            b.card(p, d, Vector((rng.uniform(-.5, .5), rng.uniform(-.5, .5), 1)), s, s, BAMBOO,
                   lambda u, p=p, phase=phase: (min(1, (p.z / 12) ** 2 * 0.9 + 0.35 * u), phase, 0.55 + 0.45 * p.z / 12), 2, 0.45, base + Vector((0, 0, height * 0.55)))
    return b.build("bamboo" + ("" if lod == 0 else "_lod1"))


def tree_fern(lod):
    rng = random.Random(5)
    b = Builder()
    points = [Vector((math.sin(t * 2) * 0.12, t * 0.15, -0.3 + 4.1 * t)) for t in (0, .25, .5, .75, 1)]
    b.tube(points, [0.17, 0.13, 0.115, 0.11, 0.13], "bark", 8 if lod == 0 else 4, lambda t, p: (0.1 * t * t, 0.3, 0.5 + 0.4 * t), 0.7, 0.3)
    top = points[-1]
    for i in range(18 if lod == 0 else 9):
        a = i * 2.399
        lift = 0.75 - 0.75 * (i / 18)
        d = Vector((math.cos(a), math.sin(a), lift))
        phase = rng.random()
        length = rng.uniform(1.9, 2.5)
        b.card(top, d, (0, 0, 1), length * 0.62, length, FERN, lambda t, phase=phase: (0.12 + 0.55 * t * t, phase, 0.55 + 0.45 * t), 4 if lod == 0 else 2, 0.42, cup=0.12)
    return b.build("treefern" + ("" if lod == 0 else "_lod1"))


def banana(lod):
    rng = random.Random(9)
    b = Builder()
    for stem in range(3 if lod == 0 else 2):
        a = stem * 2.1
        base = Vector((math.cos(a) * 0.4, math.sin(a) * 0.4, -0.2)) * (1 if stem else 0.2)
        height = rng.uniform(1.6, 2.5)
        b.tube([base, base + Vector((0, 0, height * 0.6)), base + Vector((0, 0, height))], [0.14, 0.11, 0.07], "bananastem", 7, lambda t, p: (0.1 * t, 0.5, 0.6 + 0.4 * t), 0.5)
        top = base + Vector((0, 0, height))
        for i in range(8 if lod == 0 else 5):
            t0, phase = i / 8, rng.random()
            angle = i * 2.399 + a
            d = Vector((math.cos(angle), math.sin(angle), 1.5 - 1.3 * t0)).normalized()
            side = d.cross(Vector((0, 0, 1))).normalized()
            length, width, segments = rng.uniform(1.7, 2.3), 0.27, 5 if lod == 0 else 3
            rows = []
            for k in range(segments + 1):
                t = k / segments
                p = top + d * length * t - Vector((0, 0, 1)) * length * 0.55 * t * t
                w = width * math.sin(math.pi * min(1, 0.12 + t * 0.9)) ** 0.6
                c = (0.1 + 0.5 * t * t, phase, 0.65 + 0.35 * t)
                fold = Vector((0, 0, 0.07))
                rows.append([b.vert(p - side * w + fold, c), b.vert(p, c), b.vert(p + side * w + fold, c)])
            for k, (r0, r1) in enumerate(zip(rows, rows[1:])):
                for s in range(2):
                    b.face([r0[s], r0[s + 1], r1[s + 1], r1[s]], [(s / 2, k / segments), ((s + 1) / 2, k / segments), ((s + 1) / 2, (k + 1) / segments), (s / 2, (k + 1) / segments)], "bananaleaf")
    return b.build("banana" + ("" if lod == 0 else "_lod1"))


def dead_tree(lod):
    rng = random.Random(77)
    b = Builder()
    def limb(start, direction, length, radius, depth):
        steps = 4 if lod == 0 else 2
        points = [start]
        d = direction.normalized()
        for _ in range(steps):
            d = (d + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.3, 0.5))) * 0.24).normalized()
            points.append(points[-1] + d * length / steps)
        b.tube(points, [radius * (1 - 0.8 * i / steps) for i in range(steps + 1)], "bark", max(3, (8 if lod == 0 else 5) - depth * 2), lambda t, p: (min(1, max(0, p.z) / 9) ** 2 * 0.3, 0.4, 0.75), 0.5, 0.2)
        if depth < (3 if lod == 0 else 2):
            for i in range(3 if depth else 5):
                at = points[1 + i % steps] if depth else points[0].lerp(points[-1], 0.35 + 0.13 * i)
                a = rng.uniform(0, math.tau)
                limb(at, d * 0.5 + Vector((math.cos(a), math.sin(a), rng.uniform(0, 0.8))), length * rng.uniform(0.35, 0.55), radius * 0.42, depth + 1)
    limb(Vector((0, 0, -0.4)), Vector((0.08, 0, 1)), 8.5, 0.34, 0)
    return b.build("deadtree" + ("" if lod == 0 else "_lod1"))


def ground_cards(name, cell, count, length, width, lift, seed, lod, droop, crossed=False):
    rng = random.Random(seed)
    b = Builder()
    n = count if lod == 0 else max(3, count // 3)
    for i in range(n):
        a, phase = i * 2.399, rng.random()
        s = rng.uniform(0.8, 1.2) * (1 if lod == 0 else 1.35)
        if crossed:
            origin = Vector((rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), -0.06))
            d, up = Vector((rng.uniform(-0.18, 0.18), rng.uniform(-0.18, 0.18), 1)), Vector((math.cos(a), math.sin(a), 0))
        else:
            origin, d, up = Vector((0, 0, 0.02)), Vector((math.cos(a), math.sin(a), lift * rng.uniform(0.6, 1.3))), Vector((0, 0, 1))
        b.card(origin, d, up, width * s, length * s, cell, lambda t, phase=phase: (0.05 + 0.5 * t * t, phase, 0.45 + 0.55 * t), 3 if lod == 0 and not crossed else 1 if crossed else 2, droop, center=Vector((0, 0, -0.8)))
    return b.build(name + ("" if lod == 0 else "_lod1"))


def rock(name, radius, squash, detail, seed, lod):
    """Icosphere displaced by layered noise and flattened by random planes, so faces look fractured."""
    import bmesh
    import bpy
    rng = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=(detail if lod == 0 else detail - 2), radius=1)
    planes = [(Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 0.7))).normalized(), rng.uniform(0.62, 0.88)) for _ in range(9)]
    offset = Vector((seed * 3.1, seed, 0))
    for v in bm.verts:
        p = v.co.copy()
        for n, d in planes:
            over = p.dot(n) - d
            if over > 0:
                p -= n * over * 0.88
        p *= 1 + 0.16 * noise.fractal(p * 1.6 + offset, 1.0, 2.0, 4) + 0.05 * noise.noise(p * 7 + offset)
        v.co = Vector((p.x, p.y * 0.85, p.z * squash)) * radius
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    attribute = mesh.color_attributes.new("Color", "FLOAT_COLOR", "POINT")
    low = min(v.co.z for v in mesh.vertices)
    for i, v in enumerate(mesh.vertices):
        attribute.data[i].color = (0, 0, 0.5 + 0.5 * min(1, (v.co.z - low) / (radius * 0.7)), 1)
    mesh.color_attributes.active_color = attribute
    mesh.materials.append(material("rock"))
    mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    return link(bpy.data.objects.new(name + ("" if lod == 0 else "_lod1"), mesh))


def log(lod):
    b = Builder()
    steps = 6 if lod == 0 else 2
    points = [Vector((-1.7 + 3.4 * i / steps, math.sin(i) * 0.06, 0.2 + 0.03 * math.sin(i * 2.2))) for i in range(steps + 1)]
    b.tube(points, [0.27, 0.25, 0.26, 0.24, 0.23, 0.22, 0.2][:steps + 1], "bark", 9 if lod == 0 else 5, lambda t, p: (0, 0, 0.45 + 0.9 * max(0, p.z)), 0.6, 0.15, cap=True)
    if lod == 0:
        rng = random.Random(3)
        for i in range(7):
            p = Vector((rng.uniform(-1.4, 1.4), rng.uniform(-0.1, 0.1), 0.42))
            for k in range(4):
                a = k * 1.7 + i
                b.card(p, (math.cos(a), math.sin(a), 0.9), (0, 0, 1), 0.2, 0.36, FERN, lambda t: (0.3 * t, 0.2 * i, 0.6 + 0.4 * t), 2, 0.4)
    return b.build("log" + ("" if lod == 0 else "_lod1"))


def banyan():
    """The Old Banyan, the guardian's tree: a braided trunk, a wide crown and a curtain of aerial roots."""
    rng = random.Random(1979)
    b = Builder()
    for i in range(15):
        a = i / 15 * math.tau
        r0 = rng.uniform(1.6, 2.7)
        foot = Vector((math.cos(a) * r0 * 1.6, math.sin(a) * r0 * 1.6, -0.6))
        waist = Vector((math.cos(a + 0.7) * r0 * 0.45, math.sin(a + 0.7) * r0 * 0.45, 3.4))
        top = Vector((math.cos(a + 1.3) * 1.3, math.sin(a + 1.3) * 1.3, 8.5))
        b.tube([foot, foot.lerp(waist, 0.45) + Vector((0, 0, -0.4)), waist, waist.lerp(top, 0.5), top], [0.62, 0.52, 0.62, 0.55, 0.42], "bark", 9, lambda t, p: (0, 0, 0.35 + 0.55 * min(1, max(0, p.z) / 6)), 0.4, 0.25)
    center = Vector((0, 0, 11.5))
    for i in range(16):
        a = i * 2.399
        reach = rng.uniform(6.5, 11)
        start = Vector((math.cos(a) * 1.1, math.sin(a) * 1.1, rng.uniform(6, 8.8)))
        end = Vector((math.cos(a) * reach, math.sin(a) * reach, rng.uniform(9.5, 13.5)))
        middle = start.lerp(end, 0.5) + Vector((0, 0, 0.6))
        b.tube([start, middle, end], [0.42, 0.27, 0.09], "bark", 7, lambda t, p: (0.05 * t, 0.5, 0.6), 0.5, 0.2)
        for k in range(5):
            t = rng.uniform(0.35, 0.95)
            p = start.lerp(end, t) + Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), 0))
            bottom = rng.uniform(-0.3, 4.5) if k > 1 else -0.3
            phase = rng.random()
            b.tube([p, Vector((p.x + 0.12, p.y, (p.z + bottom) / 2)), Vector((p.x, p.y + 0.1, bottom))], [0.05, 0.035, 0.055 if bottom < 0 else 0.012], "bark", 4,
                   lambda s, q, phase=phase, bottom=bottom: (0.25 * s if bottom > 0 else 0.0, phase, 0.6), 0.8)
        for k in range(9):
            tip = start.lerp(end, rng.uniform(0.45, 1.1)) + Vector((rng.uniform(-2.2, 2.2), rng.uniform(-2.2, 2.2), rng.uniform(0, 2.6)))
            crown_cluster(b, center, tip, 2.5, 3, rng, center, 16)
    return b.build("banyan")


def build_plants():
    reset()
    report = []
    for lod in (0, 1):
        broadleaf("rasamala", 25, 0.52, 6.2, 13.5, 11, 104, 2.25, 11, True, lod)
        broadleaf("puspa", 13, 0.27, 4.0, 4.6, 9, 78, 1.6, 23, False, lod)
        bamboo(lod)
        tree_fern(lod)
        banana(lod)
        dead_tree(lod)
        ground_cards("fernbush", FERN, 11, 0.95, 0.55, 0.75, 31, lod, 0.45)
        ground_cards("shrub", BROAD, 14, 0.95, 0.9, 1.1, 32, lod, 0.2)
        ground_cards("alangalang", GRASS, 6, 1.25, 1.15, 1, 33, lod, 0.05, crossed=True)
        rock("boulder", 1.15, 0.78, 4, 4, lod)
        rock("stone", 0.34, 0.62, 3, 8, lod)
        log(lod)
    banyan()
    objects = list(bpy.data.collections[COLLECTION].objects)
    for obj in objects:
        report.append(f"{obj.name}:{triangles(obj)}")
    size = export(objects, "plants")
    print(" ".join(report), f"| {size / 1024:.0f} KiB")
