"""Buildings, landmarks and camp props. Colliders are separate nodes named col_* (boxes the physics side reads)."""
import math
import random

from mathutils import Matrix, Vector

WOOD, BAMBOO_C, STONE = (0.62, 0.55, 0.48, 1), (0.80, 0.74, 0.52, 1), (0.8, 0.8, 0.78, 1)


def rot(x=0, y=0, z=0):
    return Matrix.Rotation(z, 3, "Z") @ Matrix.Rotation(y, 3, "Y") @ Matrix.Rotation(x, 3, "X")


def post(b, a, c, r, mat="planks", color=WOOD, sides=6):
    b.tube([a, Vector(a).lerp(Vector(c), 0.5), c], [r, r * 0.95, r * 0.9], mat, sides, lambda t, p: color[:3], 0.8, 0.0, cap=True)


def collider(name, center, size, z=0.0):
    b = Builder()
    b.box(center, size, "collider", rotation=rot(z=z))
    return b.build("col_" + name, smooth=False)


def ijuk_roof(b, length, width, base, ridge, eave, ruined=0.0, rng=None, wing=0.55):
    """Julang ngapak: a steep saddle roof whose lower courses flatten outward like the wings of a hornbill."""
    knee_y, knee_z = width * 0.5, base
    for side in (-1, 1):
        courses = [(0.05, ridge), (knee_y * 0.5, base + (ridge - base) * 0.48), (knee_y, knee_z), (knee_y + eave, knee_z - eave * wing)]
        for (y0, z0), (y1, z1) in zip(courses, courses[1:]):
            segments = 8
            for i in range(segments):
                if ruined and rng.random() < ruined:
                    continue
                x0, x1 = -length / 2 + length * i / segments, -length / 2 + length * (i + 1) / segments
                sag = -0.22 * ruined
                p = [Vector((x0, side * y0, z0)), Vector((x1, side * y0, z0)), Vector((x1, side * y1, z1 + sag)), Vector((x0, side * y1, z1 + sag))]
                shade = (0.9, 0.9, 0.9, 1) if not ruined else (0.75, 0.85, 0.68, 1)
                run = math.hypot(y1 - y0, z1 - z0)
                uv = [(x0 * 0.5, run * 0.5), (x1 * 0.5, run * 0.5), (x1 * 0.5, 0), (x0 * 0.5, 0)]
                order = [3, 2, 1, 0] if side > 0 else [0, 1, 2, 3]
                order = order if side < 0 else order
                b.quad([p[k] for k in order], [uv[k] for k in order], "ijuk", shade)
                thick = Vector((0, 0, -0.16))
                b.quad([p[k] + thick for k in reversed(order)], [uv[k] for k in reversed(order)], "ijuk", (0.45, 0.42, 0.4, 1))
                if z1 < base:
                    b.quad([p[3], p[2], p[2] + thick, p[3] + thick] if side < 0 else [p[2], p[3], p[3] + thick, p[2] + thick], [(x0, .1), (x1, .1), (x1, 0), (x0, 0)], "ijuk", shade)
    b.tube([Vector((-length / 2 - 0.1, 0, ridge + 0.02)), Vector((0, 0, ridge + 0.06)), Vector((length / 2 + 0.1, 0, ridge + 0.02))], [0.14, 0.15, 0.14], "ijuk", 6, lambda t, p: (0.7, 0.7, 0.7), 1, 0.2)
    for x in (-length / 2, length / 2):
        for s in (-1, 1):
            post(b, (x, 0, ridge - 0.1), (x + math.copysign(0.18, x), s * 0.42, ridge + 0.62), 0.045)


def stilt_house(name, length=6.4, width=4.6, floor=0.65, wall=2.35, seed=1, ruined=0.0, veranda=True):
    rng = random.Random(seed)
    b = Builder()
    tint = lambda k=1.0: tuple(c * k * rng.uniform(0.92, 1.06) * (0.62 if ruined else 1) for c in (1, 1, 1)) + (1,)
    lx, ly = length / 2, width / 2
    for x in (-lx, -lx / 3, lx / 3, lx):
        for y in (-ly, 0, ly):
            b.box((x, y, 0.08), (0.42, 0.42, 0.34), "rock", STONE, jitter=0.03, uv=0.6)
            lean = rng.uniform(-0.12, 0.12) * bool(ruined)
            post(b, (x, y, 0.15), (x + lean, y + lean, floor + (wall if y else 0)), 0.08)
    b.box((0, 0, floor), (length + 0.2, width + 0.2, 0.12), "planks", tint(), uv=0.45)
    z = floor + wall / 2 + 0.05
    door, thick = 0.95, 0.06

    def panel(center, size):
        if ruined and rng.random() < ruined * 0.75:
            return
        r = rot(x=rng.uniform(-0.14, 0.14), z=rng.uniform(-0.05, 0.05)) if ruined else None
        b.box(center, size, "bilik", tint(), r, uv=0.55)

    front = -ly
    panel((-(door / 2 + (lx - door / 2) / 2), front, z), (lx - door / 2, thick, wall))
    window = lx - door / 2
    cx = door / 2 + window / 2
    panel((cx, front, floor + 0.5), (window, thick, 0.95))
    panel((cx, front, floor + wall - 0.2), (window, thick, 0.5))
    for i in range(6):
        post(b, (door / 2 + 0.15 + i * (window - 0.3) / 5, front, floor + 0.95), (door / 2 + 0.15 + i * (window - 0.3) / 5, front, floor + wall - 0.4), 0.022, "bamboo", BAMBOO_C, 5)
    if not ruined:
        b.box((door * 0.42, front - 0.32, floor + wall * 0.45), (0.06, 0.75, wall * 0.82), "planks", tint(0.9), uv=0.7)
    for side in (-1, 1):
        for y in (-ly / 2, ly / 2):
            panel((side * lx, y, z), (thick, ly, wall))
    for x in (-lx / 2, lx / 2):
        panel((x, ly, z), (lx, thick, wall))
    for a, c in (((-lx, -ly), (lx, -ly)), ((-lx, ly), (lx, ly)), ((-lx, -ly), (-lx, ly)), ((lx, -ly), (lx, ly))):
        for h in (floor + 0.08, floor + wall - 0.12):
            post(b, (*a, h), (*c, h), 0.06)
    if veranda:
        b.box((0, -ly - 0.65, floor - 0.12), (length * 0.7, 1.2, 0.09), "planks", tint(0.95), uv=0.45)
        for x in (-length * 0.33, length * 0.33):
            post(b, (x, -ly - 1.15, 0), (x, -ly - 1.15, floor + wall - 0.72), 0.055)
        for i in range(3):
            b.box((0, -ly - 1.42 - i * 0.26, floor - 0.3 - i * 0.2), (1.1, 0.27, 0.07), "planks", tint(0.9), uv=0.6)
    ridge = floor + wall + width * 0.46
    for side in (-1, 1):
        # Gable infill
        x = side * lx
        if not ruined or rng.random() > 0.4:
            pts = [(x, -ly, floor + wall), (x, ly, floor + wall), (x, 0, ridge - 0.12)]
            uvs = [(-ly * .55, 0), (ly * .55, 0), (0, (ridge - floor - wall) * .55)]
            for order in ((0, 1, 2), (2, 1, 0)):
                b.quad([pts[k] for k in order], [uvs[k] for k in order], "bilik", tint(0.85))
    ijuk_roof(b, length + 1.3, width, floor + wall, ridge, 1.35, ruined, rng)
    obj = b.build(name, smooth=False)
    if ruined:
        return [obj, collider(name + "_a", (-lx * 0.5, ly, z), (lx, 0.3, wall)), collider(name + "_f", (0, 0, floor / 2), (length, width, floor + 0.12))]
    return [obj, collider(name + "_f", (0, 0, floor / 2), (length, width, floor + 0.12)),
            collider(name + "_l", (-(door / 2 + (lx - door / 2) / 2), front, z), (lx - door / 2, 0.2, wall)), collider(name + "_r", (cx, front, z), (window, 0.2, wall)),
            collider(name + "_b", (0, ly, z), (length, 0.2, wall)), collider(name + "_w", (-lx, 0, z), (0.2, width, wall)), collider(name + "_e", (lx, 0, z), (0.2, width, wall)),
            collider(name + "_s", (0, -ly - 1.0, floor / 2 - 0.12), (length * 0.7, 1.7, floor))]


def leuit(name, seed, ruined=0.0):
    """Rice barn on tapered legs, wider at the top than the bottom."""
    rng = random.Random(seed)
    b = Builder()
    for x in (-0.8, 0.8):
        for y in (-0.7, 0.7):
            post(b, (x * 0.85, y * 0.85, -0.2), (x, y, 1.5), 0.09)
            b.tube([(x, y, 1.34), (x, y, 1.4)], [0.3, 0.3], "planks", 10, lambda t, p: WOOD[:3], 1, cap=True)
    b.box((0, 0, 2.45), (2.0, 1.8, 1.9), "bilik", (0.7, 0.72, 0.6, 1) if ruined else (1, 1, 1, 1), uv=0.55, taper=1.25)
    ijuk_roof(b, 3.4, 2.5, 3.4, 4.7, 0.7, ruined, rng, 0.8)
    return [b.build(name, smooth=False), collider(name, (0, 0, 1.8), (2.0, 1.8, 3.6))]


def warung():
    b = Builder()
    rng = random.Random(12)
    for x in (-2.2, 2.2):
        for y in (-1.5, 1.5):
            post(b, (x, y, -0.1), (x, y, 2.5), 0.06, "bamboo", BAMBOO_C)
    b.box((0, 1.5, 1.25), (4.4, 0.05, 2.4), "bilik", uv=0.55)
    b.box((-2.2, 0.4, 1.25), (0.05, 2.2, 2.4), "bilik", uv=0.55)
    b.box((0, -1.1, 0.52), (4.2, 0.62, 1.0), "bilik", (0.9, 0.85, 0.8, 1), uv=0.55)
    b.box((0, -1.15, 1.05), (4.5, 0.85, 0.07), "planks", uv=0.5)
    b.box((0, 1.25, 1.55), (3.8, 0.38, 0.05), "planks", uv=0.5)
    b.box((0, -2.15, 0.42), (3.6, 0.32, 0.07), "planks", uv=0.5)
    for x in (-1.6, 1.6):
        b.box((x, -2.15, 0.2), (0.08, 0.26, 0.42), "planks", uv=0.6)
    # Jars, thermos, hanging sachets and bananas: what makes it a warung and not a shed.
    for i in range(6):
        x = -1.7 + i * 0.36
        b.tube([(x, -1.15, 1.08), (x, -1.15, 1.3), (x, -1.15, 1.35)], [0.085, 0.085, 0.06], "ceramic", 10, lambda t, p, i=i: [(.75, .28, .12), (.85, .7, .3), (.3, .45, .2), (.8, .8, .75), (.5, .25, .15), (.9, .55, .15)][i], 1, cap=True)
    for i in range(9):
        b.box((-1.7 + i * 0.42, 1.25, 1.55 + 0.16), (0.24, 0.2, 0.28), "ceramic", rng.choice([(.8, .2, .12, 1), (.15, .35, .6, 1), (.9, .75, .2, 1), (.2, .5, .3, 1)]))
    for i in range(14):
        b.box((0.5 + (i % 7) * 0.2, -1.45, 2.15 - (i // 7) * 0.2), (0.13, 0.015, 0.17), "ceramic", rng.choice([(.85, .15, .1, 1), (.1, .4, .25, 1), (.95, .8, .2, 1)]))
    for i in range(12):
        a = i * 0.52
        b.tube([(-1.5 + 0.09 * math.cos(a), -1.4 + 0.09 * math.sin(a), 2.1 - i * 0.015), (-1.5 + 0.2 * math.cos(a), -1.4 + 0.2 * math.sin(a), 1.93 - i * 0.015)], [0.028, 0.018], "ceramic", 5, lambda t, p: (.92, .78, .2), 1, cap=True)
    ijuk_roof(b, 5.4, 3.4, 2.5, 3.5, 0.9)
    return [b.build("warung", smooth=False), collider("warung_c", (0, -1.1, 0.55), (4.4, 0.8, 1.1)), collider("warung_b", (0, 1.5, 1.25), (4.4, 0.2, 2.5)), collider("warung_w", (-2.2, 0.4, 1.25), (0.2, 2.2, 2.5))]


def bridge(name, broken):
    """Bamboo truss bridge spanning 22 m along X. The broken one has lost its middle deck."""
    rng = random.Random(8)
    b = Builder()
    half = 11
    for side in (-0.85, 0.85):
        for r in range(3):
            points = [Vector((-half + 22 * t, side + r * 0.07 - 0.07, 0.10 * r - 0.1 + 0.55 * math.sin(math.pi * t))) for t in (i / 8 for i in range(9))]
            if broken and r:
                points = points[:3]
            b.tube(points, [0.065] * len(points), "bamboo", 6, lambda t, p: BAMBOO_C[:3], 1, 0.05, cap=True)
        for i in range(12):
            x = -half + 1 + i * 20 / 11
            if broken and 3 < i < 8:
                continue
            z = 0.55 * math.sin(math.pi * (x + half) / 22)
            post(b, (x, side, z - 0.1), (x, side * 1.12, z + 1.05), 0.035, "bamboo", BAMBOO_C, 5)
        rail = [Vector((-half + 22 * t, side * 1.12, 1.0 + 0.55 * math.sin(math.pi * t))) for t in (i / 8 for i in range(9))]
        if broken:
            b.tube(rail[:4], [0.04] * 4, "bamboo", 5, lambda t, p: BAMBOO_C[:3], 1, cap=True)
            b.tube(rail[-3:], [0.04] * 3, "bamboo", 5, lambda t, p: BAMBOO_C[:3], 1, cap=True)
        else:
            b.tube(rail, [0.04] * 9, "bamboo", 5, lambda t, p: BAMBOO_C[:3], 1, cap=True)
    for i in range(96):
        x = -half + 0.1 + i * 21.8 / 95
        if broken and (-3.6 < x < 4.2 or rng.random() < 0.18):
            continue
        z = 0.14 + 0.55 * math.sin(math.pi * (x + half) / 22)
        shade = rng.uniform(0.75, 1.05)
        b.tube([(x, -0.98 + rng.uniform(-.06, .06), z), (x + rng.uniform(-.03, .03), 0.98 + rng.uniform(-.06, .06), z)], [0.058, 0.052], "bamboo", 5, lambda t, p, s=shade: tuple(c * s for c in BAMBOO_C[:3]), 1, cap=False)
    parts = [b.build(name)]
    if broken:
        parts += [collider(name + "_a", (-7.4, 0, 0.12), (7.2, 2, 0.24)), collider(name + "_b", (7.7, 0, 0.12), (6.8, 2, 0.24))]
    else:
        for i in range(4):
            x = -8.25 + i * 5.5
            parts.append(collider(f"{name}_{i}", (x, 0, 0.55 * math.sin(math.pi * (x + half) / 22) + 0.06), (5.6, 2, 0.24)))
        for side in (-1, 1):
            parts.append(collider(f"{name}_r{side}", (0, side * 0.98, 1.1), (22, 0.1, 1.4)))
    return parts


def cave():
    """Rock arch leading into a dead-end chamber, built as an inward-displaced half tunnel."""
    from mathutils import noise
    b = Builder()
    n, m = 22, 18
    for inside in (True, False):
        grid = []
        for i in range(n + 1):
            y = -2.5 + 19 * i / n
            row = []
            for k in range(m + 1):
                a = math.pi * k / m
                r = 3.1 + 1.7 * math.sin(math.pi * min(1, max(0, (y - 2) / 14))) if y < 15 else 3.1 * max(0.02, (16.5 - y) / 1.5)
                if not inside:
                    r = max(r, 3.1) + 2.9
                q = Vector((math.cos(a) * r, y, math.sin(a) * r * (0.95 if inside else 0.86) - 0.25))
                d = noise.fractal(q * 0.42, 1, 2, 4) * (0.7 if inside else 1.1)
                q += Vector((math.cos(a), 0, math.sin(a))) * d
                light = 0.30 + 0.7 * max(0, 1 - (y + 2.5) / 9) if inside else 1
                row.append(b.vert(q, (light, light, light, 1)))
            grid.append(row)
        for i in range(n):
            for k in range(m):
                f = [grid[i][k], grid[i][k + 1], grid[i + 1][k + 1], grid[i + 1][k]]
                uv = [(k * 0.4, i * 0.4), ((k + 1) * 0.4, i * 0.4), ((k + 1) * 0.4, (i + 1) * 0.4), (k * 0.4, (i + 1) * 0.4)]
                b.face(f if inside else f[::-1], uv if inside else uv[::-1], "rock")
        rim = grid[0]
        if inside:
            inner = rim
        else:
            for k in range(m):
                b.face([rim[k], rim[k + 1], inner[k + 1], inner[k]], [(k * .4, .8), ((k + 1) * .4, .8), ((k + 1) * .4, 0), (k * .4, 0)], "rock")
    rng = random.Random(5)
    for i in range(16):
        x, y = rng.uniform(-2.4, 2.4), rng.uniform(3, 13)
        drop = rng.uniform(0.5, 1.6)
        top = 4.0 - abs(x) * 0.55
        b.tube([(x, y, top + 0.6), (x, y, top - drop * 0.4), (x, y, top - drop)], [0.2, 0.09, 0.01], "rock", 6, lambda t, p: (0.4, 0.4, 0.42), 1, 0.2)
    return [b.build("cave"), collider("cave_l", (-4.4, 6, 1.6), (2.2, 17, 4)), collider("cave_r", (4.4, 6, 1.6), (2.2, 17, 4)), collider("cave_b", (0, 15.8, 1.6), (9, 2, 4))]


def cliff():
    """Climbable wall with a ledge on top. col_climb is the surface the climbing controller recognises."""
    from mathutils import noise
    b = Builder()
    n, m = 26, 20
    grid = []
    for i in range(n + 1):
        row = []
        for k in range(m + 1):
            x, z = -9 + 18 * i / n, -1.5 + 13.5 * k / m
            q = Vector((x, 0, z))
            strata = 0.35 * math.sin(z * 2.3 + noise.noise(q * 0.3) * 3)
            depth = noise.fractal(q * 0.33, 1, 2, 5) * 0.8 + strata * 0.35 - 0.11 * z + (abs(x) / 9) ** 4 * -7
            row.append(b.vert((x, -depth, z), (1, 1, 1, 1)))
        row.append(b.vert((x * 0.97, 8, 12.2), (1, 1, 1, 1)))
        row.append(b.vert((x * 0.9, 13, 7), (0.9, 0.9, 0.9, 1)))
        grid.append(row)
    for i in range(n):
        for k in range(m + 2):
            b.face([grid[i][k], grid[i + 1][k], grid[i + 1][k + 1], grid[i][k + 1]], [(i * .3, k * .3), ((i + 1) * .3, k * .3), ((i + 1) * .3, (k + 1) * .3), (i * .3, (k + 1) * .3)], "rock")
    return [b.build("cliff"), collider("climb", (0, 1.9, 5.3), (15, 2.2, 13.4)), collider("cliff_top", (0, 6, 6), (17, 7, 12.2))]


def gong_shrine():
    b = Builder()
    for i in range(3):
        b.box((0, 0, 0.12 + i * 0.24), (3.6 - i * 0.7, 2.8 - i * 0.6, 0.26), "rock", (0.72, 0.78, 0.68, 1), jitter=0.05, uv=0.4)
    for x in (-0.85, 0.85):
        post(b, (x, 0.1, 0.7), (x, 0.1, 2.35), 0.075, color=(0.42, 0.3, 0.22, 1))
        b.box((x, 0.1, 0.78), (0.3, 0.7, 0.14), "planks", (0.42, 0.3, 0.22, 1))
    b.tube([(-1.15, 0.1, 2.3), (-0.5, 0.1, 2.38), (0.5, 0.1, 2.38), (1.15, 0.1, 2.3)], [0.05, 0.09, 0.09, 0.05], "planks", 8, lambda t, p: (.42, .3, .22), 1, cap=True)
    for i, (x, y) in enumerate(((-1.2, -0.9), (1.25, -0.8), (0.2, -1.1))):
        b.tube([(x, y, 0.38), (x, y, 0.5), (x, y, 0.53)], [0.09, 0.14, 0.12], "ceramic", 9, lambda t, p: (.55, .32, .2), 1, cap=True)
    return [b.build("shrine", smooth=False), collider("shrine", (0, 0, 0.35), (3.4, 2.6, 0.7))]


def gong():
    b = Builder()
    profile = [(0, 0.15), (0.07, 0.145), (0.11, 0.1), (0.14, 0.05), (0.33, 0.035), (0.41, 0.0), (0.42, -0.12), (0.39, -0.13), (0.38, -0.02), (0.1, 0.01)]
    sides, rings = 28, []
    for r, d in profile:
        rings.append([b.vert((math.cos(s / sides * math.tau) * r, -d, math.sin(s / sides * math.tau) * r), (0.78, 0.56, 0.25, 1)) for s in range(sides + 1)])
    for i, (a, c) in enumerate(zip(rings, rings[1:])):
        for s in range(sides):
            b.face([a[s], c[s], c[s + 1], a[s + 1]], [(s / sides, i / 9), (s / sides, (i + 1) / 9), ((s + 1) / sides, (i + 1) / 9), ((s + 1) / sides, i / 9)], "bronze")
    for x in (-0.25, 0.25):
        b.tube([(x, 0.05, 0.33), (x, 0.05, 0.62)], [0.012, 0.012], "rope", 4, lambda t, p: (.6, .5, .35), 1)
    return [b.build("gong")]


def tent():
    b = Builder()
    canvas, trim = (0.86, 0.60, 0.16, 1), (0.16, 0.22, 0.40, 1)
    n, m = 14, 12
    def dome(x, a, k=1.0):
        w = (1 - abs(x) ** 2.6) ** 0.5 if abs(x) < 1 else 0
        return Vector((x * 1.55, math.cos(a) * 1.05 * w * k, max(0, math.sin(a)) ** 0.85 * 1.22 * w * k))
    for i in range(n):
        for k in range(m):
            x0, x1, a0, a1 = -1 + 2 * i / n, -1 + 2 * (i + 1) / n, math.pi * k / m, math.pi * (k + 1) / m
            door = i >= n - 4 and 3 <= k <= 8
            if door and i >= n - 3:
                continue
            c = trim if k in (0, m - 1) or i in (4, 9) else canvas
            b.quad([dome(x0, a0), dome(x1, a0), dome(x1, a1), dome(x0, a1)][::-1], [(x0, a0), (x1, a0), (x1, a1), (x0, a1)][::-1], "canvas", c)
            b.quad([dome(x0, a0, .985), dome(x1, a0, .985), dome(x1, a1, .985), dome(x0, a1, .985)], [(x0, a0), (x1, a0), (x1, a1), (x0, a1)], "canvas", tuple(v * 0.55 for v in c[:3]) + (1,))
    b.box((0, 0, 0.03), (2.9, 1.9, 0.05), "canvas", trim)
    b.box((-0.25, 0.3, 0.11), (1.8, 0.62, 0.1), "canvas", (0.55, 0.2, 0.14, 1))
    for x, y in ((-1.7, -1.3), (-1.7, 1.3), (1.7, -1.3), (1.7, 1.3)):
        b.tube([(x * 0.55, y * 0.6, 0.85), (x, y, 0.02)], [0.008, 0.008], "rope", 3, lambda t, p: (.85, .85, .8), 1)
    return [b.build("tent"), collider("tent", (-0.2, 0, 0.55), (2.6, 1.8, 1.1))]


def campfire():
    b = Builder()
    rng = random.Random(4)
    for i in range(10):
        a = i / 10 * math.tau
        b.box((math.cos(a) * 0.52, math.sin(a) * 0.52, 0.07), (0.24, 0.19, 0.2), "rock", (.6, .6, .6, 1), rot(z=a, x=rng.uniform(-.3, .3)), jitter=0.035, uv=0.8)
    for i in range(6):
        a = i / 6 * math.tau + 0.2
        b.tube([(math.cos(a) * 0.42, math.sin(a) * 0.42, 0.05), (math.cos(a) * 0.04, math.sin(a) * 0.04, 0.4)], [0.05, 0.035], "bark", 6, lambda t, p: tuple([0.7 - 0.6 * t] * 3), 1, 0.2, cap=True)
    return [b.build("campfire", smooth=False)]


def cookpot():
    b = Builder()
    for a in (0, 2.09, 4.19):
        post(b, (math.cos(a) * 0.55, math.sin(a) * 0.55, 0), (0, 0, 1.15), 0.018, "bamboo", BAMBOO_C, 5)
    b.tube([(0, 0, 1.1), (0, 0, 0.72)], [0.006, 0.006], "rope", 3, lambda t, p: (.4, .4, .4), 1)
    b.tube([(0, 0, 0.42), (0, 0, 0.45), (0, 0, 0.66), (0, 0, 0.68), (0, 0, 0.6)], [0.1, 0.17, 0.19, 0.2, 0.17], "metal", 14, lambda t, p: (.35, .35, .37), 1, cap=True)
    return [b.build("cookpot")]


def lantern():
    b = Builder()
    b.tube([(0, 0, 0), (0, 0, 0.05), (0, 0, 0.07)], [0.075, 0.075, 0.05], "metal", 12, lambda t, p: (.25, .3, .38), 1, cap=True)
    b.tube([(0, 0, 0.07), (0, 0, 0.13), (0, 0, 0.2)], [0.045, 0.062, 0.04], "lampglass", 12, lambda t, p: (1, .78, .4), 1)
    b.tube([(0, 0, 0.2), (0, 0, 0.23), (0, 0, 0.27)], [0.055, 0.05, 0.015], "metal", 12, lambda t, p: (.25, .3, .38), 1, cap=True)
    b.tube([(math.cos(a) * 0.07, 0, 0.16 + math.sin(a) * 0.17) for a in (i / 8 * math.pi for i in range(9))], [0.005] * 9, "metal", 4, lambda t, p: (.25, .3, .38), 1)
    return [b.build("lantern")]


def signpost():
    b = Builder()
    post(b, (0, 0, -0.3), (0, 0, 2.1), 0.07)
    for z, r, w in ((1.8, 0.12, 1.1), (1.45, -0.3, 0.95)):
        b.box((0.32 if r > 0 else -0.25, -0.08, z), (w, 0.05, 0.26), "planks", (0.42, 0.28, 0.17, 1), rot(z=r), uv=0.9)
        for i in range(5):
            b.box(((0.32 if r > 0 else -0.25) + (i - 2) * w * 0.15, -0.115 + (i - 2) * w * 0.15 * r, z), (w * 0.08, 0.012, 0.09), "paint", (0.93, 0.74, 0.22, 1), rot(z=r))
    return [b.build("signpost", smooth=False), collider("signpost", (0, 0, 1), (0.2, 0.2, 2.2))]


def small_props():
    out = []
    b = Builder()  # camera lying on the ground
    b.box((0, 0, 0.05), (0.15, 0.08, 0.1), "metal", (.07, .07, .08, 1))
    b.box((0, 0, 0.115), (0.06, 0.06, 0.035), "metal", (.07, .07, .08, 1), taper=0.7)
    b.tube([(0, -0.04, 0.05), (0, -0.12, 0.05), (0, -0.13, 0.05)], [0.036, 0.04, 0.036], "metal", 14, lambda t, p: (.05, .05, .06), 1, cap=True)
    b.tube([(0.07, 0, 0.08), (0.2, 0.08, 0.01), (0.1, 0.25, 0.01), (-0.12, 0.2, 0.01), (-0.07, 0, 0.08)], [0.007] * 5, "canvas", 4, lambda t, p: (.75, .3, .12), 1)
    out.append(b.build("camera"))
    b = Builder()
    b.tube([(0, 0, 0), (0, 0, 0.012), (0, 0, 0.014)], [0.05, 0.05, 0.035], "metal", 18, lambda t, p: (.08, .08, .09), 1, cap=True)
    out.append(b.build("lenscap"))
    b = Builder()
    for a in (0, 2.09, 4.19):
        post(b, (math.cos(a) * 0.5, math.sin(a) * 0.5, 0), (0, 0, 1.2), 0.018, "metal", (.1, .1, .11, 1), 5)
    b.box((0, 0, 1.26), (0.09, 0.09, 0.1), "metal", (.1, .1, .11, 1))
    out.append(b.build("tripod"))
    b = Builder()
    rng = random.Random(2)
    for i in range(12):
        x, y = rng.uniform(-0.35, 0.35), rng.uniform(-0.25, 0.25)
        b.tube([(-1.8 + x, y, 0.07 + (i // 5) * 0.11), (1.8 + x, y + rng.uniform(-.1, .1), 0.07 + (i // 5) * 0.11)], [0.055, 0.05], "bamboo", 6, lambda t, p: BAMBOO_C[:3], 1, cap=True)
    out.append(b.build("bamboopile"))
    b = Builder()
    b.box((0, 0, 0.3), (0.8, 0.55, 0.6), "planks", uv=0.9)
    for z in (0.08, 0.52):
        b.box((0, 0, z), (0.84, 0.59, 0.07), "planks", (.7, .6, .5, 1), uv=0.9)
    out.append(b.build("crate", smooth=False))
    b = Builder()
    for i in range(26):
        a = i * 2.399
        r = 0.012 * i
        b.tube([(math.cos(a) * r, math.sin(a) * r, 0), (math.cos(a) * (r + .03), math.sin(a) * (r + .03), 0.12 + 0.1 * math.sin(i)), ], [0.006, 0.004], "ceramic", 4, lambda t, p: (.3, .5, .15), 1)
        b.tube([(math.cos(a) * (r + .03), math.sin(a) * (r + .03), 0.12 + 0.1 * math.sin(i)), (math.cos(a) * (r + .03), math.sin(a) * (r + .03), 0.16 + 0.1 * math.sin(i))], [0.022, 0.004], "ceramic", 6, lambda t, p: (.9, .45, .12), 1, cap=True)
    out.append(b.build("herb"))
    b = Builder()
    post(b, (0, 0, -0.4), (0, 0, 1.25), 0.2, "rock", (.95, .95, .92, 1), 4)
    b.box((0, -0.17, 0.85), (0.22, 0.03, 0.16), "bronze", (.7, .5, .22, 1))
    out.append(b.build("triangulation", smooth=False))
    b = Builder()  # bamboo rod, grip at origin, pointing along +Y after the hand rotates it
    b.tube([(0, 0, -0.35), (0, 0, 0.6), (0, -0.05, 1.7), (0, -0.2, 2.5)], [0.016, 0.014, 0.009, 0.004], "bamboo", 6, lambda t, p: BAMBOO_C[:3], 1, cap=True)
    out.append(b.build("fishingrod"))
    b = Builder()
    b.box((0, 0, 0.36), (2.0, 0.8, 0.06), "planks", uv=0.6)
    for x in (-0.85, 0.85):
        for y in (-0.3, 0.3):
            post(b, (x, y, 0), (x, y, 0.36), 0.035)
    out.append(b.build("bench", smooth=False))
    b = Builder()
    b.box((0, 0, 0.02), (0.3, 0.21, 0.035), "canvas", (0.32, 0.18, 0.1, 1))
    b.box((0, 0, 0.022), (0.28, 0.2, 0.034), "canvas", (0.86, 0.82, 0.7, 1))
    out.append(b.build("ledger", smooth=False))
    b = Builder()  # a troop of small field mushrooms
    rng = random.Random(5)
    for i in range(9):
        x, y, h = rng.uniform(-.16, .16), rng.uniform(-.16, .16), rng.uniform(.06, .13)
        b.tube([(x, y, 0), (x + .008, y, h)], [0.011, 0.008], "ceramic", 6, lambda t, p: (.86, .80, .68), 1)
        r = h * .42
        b.tube([(x + .008, y, h - .012), (x + .008, y, h), (x + .008, y, h + r * .35), (x + .008, y, h + r * .55)], [r * .95, r, r * .62, r * .08], "ceramic", 10, lambda t, p: (.62 - .2 * t, .50 - .2 * t, .36 - .16 * t), 1, cap=True)
    out.append(b.build("mushroom"))
    b = Builder()  # crumpled noodle wrapper and a flattened bottle
    b.box((0, 0, 0.02), (0.17, 0.12, 0.03), "paint", (.95, .75, .1, 1), taper=0.8)
    b.box((0.02, 0.01, 0.035), (0.1, 0.13, 0.012), "paint", (.8, .1, .08, 1), taper=0.7)
    b.tube([(-.12, .1, .03), (-.02, .2, .03), (.02, .24, .03), (.04, .26, .03)], [.032, .03, .012, .012], "ceramic", 8, lambda t, p: (.45, .62, .75), 1, cap=True)
    out.append(b.build("trash"))
    b = Builder()  # fallen branches
    for i in range(6):
        a, o = rng.uniform(-.5, .5), rng.uniform(-.16, .16)
        c, s = math.cos(a), math.sin(a)
        l = rng.uniform(.35, .6)
        b.tube([(-c * l, -s * l + o, .03 + i * .018), (0, o + .02, .045 + i * .018), (c * l, s * l + o, .03 + i * .018)], [.024, .021, .012], "bark", 6, lambda t, p: (.62, .55, .48), 1, .3, cap=True)
    out.append(b.build("branches"))
    b = Builder()  # curled fern tips
    for i in range(7):
        a, r = i * 2.4, .03 + .018 * i
        x, y, h = math.cos(a) * r, math.sin(a) * r, rng.uniform(.16, .3)
        d = Vector((math.cos(a), math.sin(a), 0))
        curl = [Vector((x, y, 0)), Vector((x, y, h * .7)), Vector((x, y, h))] + [Vector((x, y, h)) + d * (.028 - .028 * math.cos(q)) + Vector((0, 0, .028 * math.sin(q))) for q in (1, 2, 3, 4, 5)]
        b.tube(curl, [.009, .008, .008, .008, .007, .007, .006, .006], "ceramic", 6, lambda t, p: (.30, .48, .12), 1, cap=True)
    out.append(b.build("fernshoot"))
    return out


def build_structures():
    reset()
    random.seed(1)
    parts = []
    parts += stilt_house("house_a", seed=1)
    parts += stilt_house("house_b", 5.2, 4.2, 0.55, 2.2, seed=7)
    parts += stilt_house("ruin_a", 6.4, 4.6, 0.65, 2.35, seed=3, ruined=0.38)
    parts += stilt_house("ruin_b", 5.2, 4.2, 0.5, 2.2, seed=19, ruined=0.55, veranda=False)
    parts += leuit("leuit", 2) + leuit("leuit_ruin", 5, 0.4)
    parts += warung() + bridge("bridge_broken", True) + bridge("bridge_fixed", False)
    parts += cave() + cliff() + gong_shrine() + gong() + tent() + campfire() + cookpot() + lantern() + signpost() + small_props()
    size = export(parts, "structures")
    print(" ".join(f"{o.name}:{triangles(o)}" for o in parts if not o.name.startswith("col_")), f"| {size / 1024:.0f} KiB")
