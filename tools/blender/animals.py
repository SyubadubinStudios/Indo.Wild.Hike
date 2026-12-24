"""Wildlife. Bodies are fused from tapered capsules placed along the skeleton, so shape and rig always agree.

Coat patterns (rosettes, scales, eyespots) are drawn by the renderer's creature shader from the rest position,
which keeps meshes light without needing a texture per species.
"""
import math
import random

import bmesh
from mathutils import Matrix, Vector, noise


def capsule(bm, a, b, ra, rb, squash=1.0):
    a, b = Vector(a), Vector(b)
    axis = b - a
    count = max(2, int(axis.length / max(0.35 * min(ra, rb), 0.012)))
    for i in range(count + 1):
        t = i / count
        r = ra + (rb - ra) * t
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1, matrix=Matrix.Translation(a + axis * t) @ Matrix.Diagonal((r * squash, r, r, 1)))


def fuse(name, shapes, voxel, smooth, target):
    bm = bmesh.new()
    for s in shapes:
        capsule(bm, *s)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = link(bpy.data.objects.new(name, mesh))
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    remesh = obj.modifiers.new("Remesh", "REMESH")
    remesh.mode, remesh.voxel_size = "VOXEL", voxel
    soften = obj.modifiers.new("Smooth", "SMOOTH")
    soften.factor, soften.iterations = 0.5, smooth
    for m in ("Remesh", "Smooth"):
        bpy.ops.object.modifier_apply(modifier=m)
    decimate(obj, min(1, target / max(1, triangles(obj))))
    return obj


def skeleton(name, bones):
    data = bpy.data.armatures.new(name)
    rig = link(bpy.data.objects.new(name, data))
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    for bone, (head, tail, parent) in bones.items():
        b = data.edit_bones.new(bone)
        b.head, b.tail = head, tail
        if parent:
            b.parent = data.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")
    return rig


def skin_by_distance(obj, bones, sharpness=3.0):
    """Weights from distance to bone segments: predictable on small fused meshes where heat weighting can fail."""
    groups = {b: obj.vertex_groups.new(name=b) for b in bones}
    segments = {b: (Vector(h), Vector(t)) for b, (h, t, _) in bones.items()}
    for v in obj.data.vertices:
        scored = []
        for b, (h, t) in segments.items():
            axis = t - h
            k = max(0, min(1, (v.co - h).dot(axis) / axis.length_squared))
            d = (v.co - (h + axis * k)).length
            # Legs on opposite sides are close together: never let a vertex follow the other side's leg.
            if b.endswith((".L", ".R")) and v.co.x * (1 if b.endswith(".L") else -1) < -0.004:
                d += 0.5
            scored.append((d + 0.004, b))
        scored.sort()
        best = scored[0][0]
        weights = [((best / d) ** (sharpness * 2), b) for d, b in scored[:4]]
        total = sum(w for w, _ in weights)
        for w, b in weights:
            if w / total > 0.02:
                groups[b].add([v.index], w / total, "REPLACE")


def quadruped(spec):
    """Bones and body from proportions. Faces -Y, like the people."""
    L, H = spec["length"], spec["height"]
    front, back = -L * 0.36, L * 0.38
    w = spec["width"]
    neck_top = Vector((0, front - spec["neck"] * math.cos(spec["neck_angle"]), H + spec["neck"] * math.sin(spec["neck_angle"])))
    muzzle = neck_top + Vector((0, -spec["head"], -spec["head"] * spec["head_drop"]))
    bones = {
        "hips": ((0, back * 0.55, H), (0, back, H * 0.98), None), "spine": ((0, back * 0.55, H), (0, 0, H * 1.02), "hips"), "chest": ((0, 0, H * 1.02), (0, front, H), "spine"),
        "neck": ((0, front, H), tuple(neck_top), "chest"), "head": (tuple(neck_top), tuple(muzzle), "neck"),
    }
    tail = Vector((0, back, H * 0.98))
    for i in range(3):
        nxt = tail + Vector((0, math.cos(spec["tail_angle"] + i * spec["tail_curl"]), math.sin(spec["tail_angle"] + i * spec["tail_curl"]))) * spec["tail"] / 3
        bones[f"tail{i + 1}"] = (tuple(tail), tuple(nxt), f"tail{i}" if i else "hips")
        tail = nxt
    for s, k in (("L", 1), ("R", -1)):
        for part, y, parent, bend in (("fore", front * 0.9, "chest", 1), ("hind", back * 0.85, "hips", -1)):
            hip = Vector((w * k, y, H * 0.92))
            knee = Vector((w * k, y + bend * 0.07 * H * (1 if part == "fore" else 1.6), H * 0.5))
            ankle = Vector((w * k, y - bend * 0.02 * H + (0.13 * H if part == "hind" else 0), H * (0.14 if part == "fore" else 0.22)))
            toe = Vector((w * k, y - 0.05 * H, 0.02))
            bones[f"{part}1.{s}"] = (tuple(hip), tuple(knee), parent)
            bones[f"{part}2.{s}"] = (tuple(knee), tuple(ankle), f"{part}1.{s}")
            bones[f"{part}3.{s}"] = (tuple(ankle), tuple(toe), f"{part}2.{s}")
    b = spec["bulk"]
    q = bones
    shapes = [((0, back * 0.7, H * 0.94), (0, 0, H * 0.93), b * 0.98, b * spec["belly"], 0.86), ((0, 0, H * 0.93), (0, front * 0.85, H * 0.95), b * spec["belly"], b * 1.04, 0.84),
              (q["neck"][0], q["neck"][1], b * 0.72, spec["skull"] * 0.86, 0.85), (tuple(neck_top + Vector((0, spec["skull"] * 0.1, 0))), tuple(neck_top.lerp(muzzle, 0.35)), spec["skull"], spec["skull"] * 0.8, 0.88),
              (tuple(neck_top.lerp(muzzle, 0.35)), tuple(muzzle), spec["skull"] * 0.66, spec["snout"], 0.85)]
    for i in range(3):
        t = q[f"tail{i + 1}"]
        shapes.append((t[0], t[1], spec["tail_r"] * (1 - i * spec["tail_taper"]), spec["tail_r"] * (1 - (i + 1) * spec["tail_taper"])))
    for s in "LR":
        for part, r in (("fore", spec["leg"]), ("hind", spec["leg"] * 1.15)):
            shapes += [(q[f"{part}1.{s}"][0], q[f"{part}1.{s}"][1], r * (2.3 if part == "hind" else 1.9), r * 1.15, 0.75), (q[f"{part}2.{s}"][0], q[f"{part}2.{s}"][1], r * 1.1, r * 0.72), (q[f"{part}3.{s}"][0], q[f"{part}3.{s}"][1], r * 0.72, r * spec["paw"])]
    return bones, shapes, neck_top, muzzle


def quadruped_clips(kind):
    lift = {"kijang": 1.0, "macan": 0.95, "babi": 0.8, "luwak": 0.85, "trenggiling": 0.6}[kind]

    def legs(p, amp, fold, offsets):
        pose = {}
        for leg, shift in offsets.items():
            q = (p + shift) % 1
            swing = math.cos(q * math.tau)
            up = bell(q, 0.75, 0.16)
            part, s = leg.split(".")
            sign = 1 if part == "fore" else -1
            pose[f"{part}1.{s}"] = (-amp * swing - 6 * up, 0, 0)
            pose[f"{part}2.{s}"] = (sign * -fold * up * (1 if part == "fore" else 1), 0, 0)
            pose[f"{part}3.{s}"] = (sign * fold * 0.8 * up + amp * 0.35 * swing, 0, 0)
        return pose

    walk_order = {"fore.L": 0, "hind.R": 0.22, "fore.R": 0.5, "hind.L": 0.72}
    run_order = {"fore.L": 0, "fore.R": 0.12, "hind.L": 0.5, "hind.R": 0.6}

    def tail(p, a):
        return {f"tail{i}": (0, 0, a * math.sin((p - i * 0.12) * math.tau)) for i in (1, 2, 3)}

    def idle(p):
        return {"neck": (2 * math.sin(p * math.tau), 0, 0), "head": (2 * math.sin(p * math.tau + 1), 0, 14 * math.sin(p * math.tau))} | tail(p, 9), (0, 0, 0)

    def walk(p):
        return legs(p, 23 * lift, 38 * lift, walk_order) | {"neck": (3 * math.sin(p * 2 * math.tau), 0, 0), "spine": (0, 0, 3 * math.sin(p * math.tau))} | tail(p, 8), (0, 0, 0.008 * math.cos(p * 2 * math.tau))

    def run(p):
        flex = math.sin(p * math.tau)
        return legs(p, 46 * lift, 62 * lift, run_order) | {"spine": (10 * flex, 0, 0), "chest": (-8 * flex, 0, 0), "neck": (8 * flex, 0, 0)} | tail(p, 5), (0, 0, 0.07 * lift * flex)

    def eat(p):
        nod = 4 * math.sin(p * 3 * math.tau)
        return {"neck": (62 + nod, 0, 0), "head": (6 - nod, 0, 6 * math.sin(p * math.tau)), "chest": (7, 0, 0), "fore1.L": (-10, 0, 0), "fore1.R": (4, 0, 0)} | tail(p, 12), (0, 0, 0)

    def alert(p):
        return {"neck": (-16, 0, 0), "head": (10, 0, 5 * math.sin(p * 2 * math.tau))} | tail(p, 3), (0, 0, 0)

    return {"idle": (4, idle), "walk": (1.0, walk), "run": (0.5, run), "eat": (3, eat), "alert": (2, alert)}


def extras(kind, neck_top, muzzle, spec):
    """Ears, eyes, antlers, tusks and nose: the parts that make a silhouette read as a species."""
    b = Builder()
    skull = spec["skull"]
    forward = (muzzle - neck_top).normalized()
    up = Vector((1, 0, 0)).cross(forward) * -1
    if up.z < 0:
        up = -up
    eye_at = neck_top.lerp(muzzle, 0.36) + up * skull * 0.42
    for s in (-1, 1):
        e = eye_at + Vector((skull * 0.68 * s, 0, 0))
        for lat in range(4):
            for lon in range(8):
                a0, a1, o0, o1 = lat / 4 * math.pi, (lat + 1) / 4 * math.pi, lon / 8 * math.tau, (lon + 1) / 8 * math.tau
                p = lambda a, o: e + Vector((math.cos(a), math.sin(a) * math.cos(o), math.sin(a) * math.sin(o))) * spec.get("eye", skull * 0.17)
                pts = [p(a0, o0), p(a1, o0), p(a1, o1), p(a0, o1)]
                b.face([b.vert(q, (.012, .008, .006, .06), (q - e).normalized()) for q in pts], [(0, 0)] * 4, "creature")
        size, ear_color = spec["ear"], spec["ear_color"]
        root = neck_top + up * skull * 0.55 + Vector((skull * 0.55 * s, skull * 0.25, 0))
        tip = root + (up * 1.0 + Vector((0.55 * s, 0.25, 0))).normalized() * size
        side = Vector((0.4 * s, -0.9, 0.1)).normalized().cross(tip - root).normalized() * size * spec.get("ear_w", 0.32)
        mid = root.lerp(tip, 0.45)
        for flip in (1, -1):
            ring = [root - side * 0.5, mid - side, tip, mid + side, root + side * 0.5]
            c = ear_color if flip > 0 else tuple(v * 0.6 for v in ear_color[:3]) + (.9,)
            b.face([b.vert(q + Vector((0, 0.003 * flip, 0)), c) for q in ring[::flip]], [(0, 0)] * 5, "creature")
        if kind == "kijang":
            horn = root + Vector((-0.012 * s, -0.02, 0))
            b.tube([horn, horn + up * 0.05 + Vector((0.01 * s, .02, 0)), horn + up * 0.12 + Vector((0.035 * s, .045, 0)), horn + up * 0.17 + Vector((0.015 * s, .035, 0))], [.011, .01, .007, .002], "creature", 6, lambda t, p: (.35, .24, .14), 1)
            b.tube([horn + up * 0.055 + Vector((0.01 * s, .02, 0)), horn + up * 0.09 + Vector((0.012 * s, -0.012, 0))], [.007, .002], "creature", 5, lambda t, p: (.35, .24, .14), 1)
        if kind == "babi":
            root = muzzle + Vector((spec["snout"] * 0.8 * s, 0.05, -0.012))
            b.tube([root, root + Vector((0.02 * s, -0.01, 0.025)), root + Vector((0.016 * s, 0.0, 0.055))], [.009, .007, .001], "creature", 5, lambda t, p: (.8, .76, .62), 1)
    nose = muzzle + forward * spec["snout"] * 0.75
    b.box(nose, (spec["snout"] * 1.1, spec["snout"] * 0.6, spec["snout"] * 0.8), "creature", (.02, .015, .015, .25), taper=0.8)
    return b.build("extras")


QUADRUPEDS = {
    "kijang": dict(length=.92, height=.52, width=.075, bulk=.128, belly=1.0, neck=.27, neck_angle=1.12, head=.18, head_drop=.28, skull=.058, snout=.024, leg=.024, paw=.85, tail=.16, tail_r=.026, tail_angle=-.7, tail_curl=-.2, tail_taper=.2, ear=.105, ear_color=(.30, .13, .06, .9),
                   coat=lambda c, n: mix(mix((.24, .075, .022, .85), (.07, .03, .015, .85), step(.30, .12, c.z)), (.40, .30, .21, .9), .85 * step(-.35, -.8, n.z) * step(.30, .36, c.z))),
    "macan": dict(length=1.35, height=.60, width=.095, bulk=.165, belly=.92, neck=.24, neck_angle=.35, head=.20, head_drop=.22, skull=.095, snout=.045, leg=.038, paw=1.35, tail=.85, tail_r=.036, tail_angle=-.75, tail_curl=.38, tail_taper=.12, ear=.07, ear_w=.6, ear_color=(.10, .07, .05, .9),
                  coat=lambda c, n: mix((.36, .175, .055, .8), (.52, .45, .34, .85), .9 * step(-.3, -.75, n.z) + .35 * step(.35, .1, c.z))),
    "babi": dict(length=1.10, height=.52, width=.10, bulk=.205, belly=1.06, neck=.17, neck_angle=.05, head=.33, head_drop=.42, skull=.115, snout=.046, leg=.034, paw=.8, tail=.2, tail_r=.012, tail_angle=-1.1, tail_curl=.1, tail_taper=.2, ear=.10, ear_color=(.05, .04, .035, .95),
                 coat=lambda c, n: mix((.018, .014, .012, .95), (.075, .055, .04, .95), .5 + .5 * noise.noise(Vector((c.x * 6, c.y * 5, c.z * 24))))),
    "luwak": dict(length=.56, height=.215, width=.05, bulk=.078, belly=1.05, neck=.11, neck_angle=.45, head=.12, head_drop=.22, skull=.046, snout=.017, leg=.018, paw=1.2, tail=.52, tail_r=.026, tail_angle=-.4, tail_curl=.15, tail_taper=.1, ear=.038, ear_w=.6, ear_color=(.06, .05, .045, .9),
                  coat=lambda c, n: mix((.095, .073, .052, .92), (.015, .012, .011, .9), max(step(.42, .75, c.y), step(.12, .05, c.z), step(-.40, -.43, c.y)))),
    "trenggiling": dict(length=.62, height=.20, width=.062, bulk=.108, belly=1.15, neck=.09, neck_angle=.0, head=.15, head_drop=.45, skull=.038, snout=.013, leg=.024, paw=1.0, tail=.55, tail_r=.072, tail_angle=-.35, tail_curl=.12, tail_taper=.24, ear=.014, ear_color=(.3, .2, .14, .8),
                        coat=lambda c, n: mix((.135, .075, .034, .5), (.27, .19, .14, .8), step(-.3, -.75, n.z) + step(-.37, -.42, c.y))),
}


def finish_animal(name, rig, body, others, clips, lod1=0.3):
    bpy.ops.object.select_all(action="DESELECT")
    for obj in [body, *others]:
        obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
        for layer in list(obj.data.uv_layers):
            obj.data.uv_layers.remove(layer)
        if not obj.data.materials:
            obj.data.materials.append(material("creature"))
        obj.select_set(True)
    bpy.context.view_layer.objects.active = body
    if others:
        bpy.ops.object.join()
    body.name = "LOD0"
    body.modifiers.new("Armature", "ARMATURE").object = rig
    body.parent = rig
    far = link(body.copy())
    far.data = body.data.copy()
    far.name = "LOD1"
    decimate(far, lod1)
    for clip, (seconds, fn) in clips.items():
        make_clip(rig, clip, seconds, fn, step=2)
    apply_pose(rig, {})
    counts = triangles(body), triangles(far)
    size = export([rig, body, far], f"animals/{name}", animations=True, export_skins=True, export_animation_mode="NLA_TRACKS", export_force_sampling=False)
    for action in list(bpy.data.actions):
        bpy.data.actions.remove(action)
    body.name, far.name = name + "_LOD0", name + "_LOD1"
    far.hide_viewport = far.hide_render = True
    return f"{name}:{counts[0]}/{counts[1]} {size // 1024}K"


def build_quadruped(name):
    spec = QUADRUPEDS[name]
    bones, shapes, neck_top, muzzle = quadruped(spec)
    if name == "trenggiling":
        shapes.append(((0, 0.12, .22), (0, -0.1, .22), .105, .1, .85))
    body = fuse(name, shapes, spec["bulk"] * 0.085, 5, 3600)
    rig = skeleton(name + "_rig", bones)
    paint(body, spec["coat"])
    skin_by_distance(body, bones)
    face = extras(name, neck_top, muzzle, spec)
    attach(face, rig, "head")
    return finish_animal(name, rig, body, [face], quadruped_clips(name))


def feathers(b, root, tip, chord, count, color, back=(0, 1, 0), flip=False):
    """A fan of flight feathers trailing behind a wing bone."""
    root, tip, back = Vector(root), Vector(tip), Vector(back)
    for i in range(count):
        t = i / (count - 1)
        p = root.lerp(tip, t)
        d = (back + (tip - root).normalized() * (0.15 + 0.9 * t * t)).normalized()
        l = chord * (0.75 + 0.5 * t)
        c = color(t)
        side = (tip - root).normalized() * chord * 0.15
        lift = Vector((0, 0, 0.004 * i))
        pts = [p - side + lift, p + side + lift, p + d * l * 0.7 + side + lift, p + d * l + lift, p + d * l * 0.7 - side + lift]
        for order in (1, -1):
            b.face([b.vert(q, c if k < 2 else tuple(v * (0.55 if k == 3 else 0.8) for v in c[:3]) + (.85,)) for k, q in enumerate(pts[::order])], [(0, 0)] * 5, "creature")


def eagle():
    bones = {"hips": ((0, .08, 0), (0, .2, 0), None), "chest": ((0, .08, 0), (0, -.13, .01), "hips"), "head": ((0, -.13, .01), (0, -.27, .03), "chest"), "tail1": ((0, .2, 0), (0, .46, 0), "hips")}
    for s, k in (("L", 1), ("R", -1)):
        bones[f"wing1.{s}"] = ((.05 * k, -.06, .03), (.32 * k, -.12, .05), "chest")
        bones[f"wing2.{s}"] = ((.32 * k, -.12, .05), (.66 * k, -.03, .05), f"wing1.{s}")
    shapes = [((0, .17, 0), (0, -.08, .0), .055, .085), ((0, -.08, 0), (0, -.17, .02), .08, .05), ((0, -.17, .02), (0, -.225, .028), .05, .042), ((0, -.24, .024), (0, -.285, .006), .016, .006)]
    body = fuse("elang", shapes, .012, 4, 900)
    barred = lambda c, n: (.55, .42, .05, .4) if c.y < -.262 else (.24, .10, .04, .85) if c.y < -.14 else mix((.12, .06, .03, .85), (.62, .48, .34, .85), step(.0, -.5, n.z) * (.5 + .5 * math.copysign(1, math.sin(c.y * 150))))
    paint(body, barred)
    skin_by_distance(body, bones)
    parts = []
    for s, k in (("L", 1), ("R", -1)):
        for bone, root, tip, chord, n in ((f"wing1.{s}", (.04 * k, -.08, .035), (.32 * k, -.12, .05), .26, 7), (f"wing2.{s}", (.32 * k, -.12, .05), (.66 * k, -.03, .05), .27, 9)):
            b = Builder()
            feathers(b, root, tip, chord, n, lambda t, i=[0]: (.17, .10, .055, .85))
            b.tube([root, Vector(root).lerp(Vector(tip), .5), tip], [.03, .024, .012], "creature", 6, lambda t, p: (.15, .07, .035), 1)
            parts.append((b.build("wing"), bone))
    b = Builder()
    feathers(b, (-.05, .17, 0), (.05, .17, 0), .30, 6, lambda t: (.20, .13, .08, .85))
    parts.append((b.build("tail"), "tail1"))
    b = Builder()
    for i in range(3):
        b.tube([(0.006 * (i - 1), -.19, .065), (0.008 * (i - 1), -.15, .12), (0.01 * (i - 1), -.10, .15 + .01 * i)], [.006, .005, .001], "creature", 4, lambda t, p: (.05, .03, .02), 1)
    for s in (-1, 1):
        b.box((.036 * s, -.215, .04), (.012, .016, .014), "creature", (.6, .4, .02, .1))
    parts.append((b.build("crest"), "head"))
    rig = skeleton("elang_rig", bones)
    objs = [attach(o, rig, bone) for o, bone in parts]

    def fly(p):
        a = math.sin(p * math.tau)
        b_ = math.sin(p * math.tau - 0.9)
        return {"wing1.L": (0, -26 * a, 0), "wing1.R": (0, 26 * a, 0), "wing2.L": (0, -24 * b_, 0), "wing2.R": (0, 24 * b_, 0)}, (0, 0, -.03 * a)

    def glide(p):
        a = math.sin(p * math.tau)
        return {"wing1.L": (0, -9 + 2 * a, 0), "wing1.R": (0, 9 - 2 * a, 0), "wing2.L": (0, 4, -8), "wing2.R": (0, -4, 8), "head": (12, 0, 14 * a), "tail1": (0, 5 * a, 0)}, (0, 0, 0)

    return finish_animal("elang", rig, body, objs, {"fly": (.7, fly), "glide": (4, glide)}, .5)


def peafowl():
    bones = {"hips": ((0, .12, .42), (0, .24, .42), None), "chest": ((0, .12, .42), (0, -.12, .48), "hips"), "neck": ((0, -.12, .48), (0, -.20, .72), "chest"), "head": ((0, -.20, .72), (0, -.27, .78), "neck"),
             "tail1": ((0, .24, .42), (0, .8, .30), "hips"), "tail2": ((0, .8, .30), (0, 1.45, .12), "tail1")}
    for s, k in (("L", 1), ("R", -1)):
        bones[f"hind1.{s}"] = ((.05 * k, .06, .36), (.055 * k, .03, .2), "hips")
        bones[f"hind2.{s}"] = ((.055 * k, .03, .2), (.055 * k, .07, .02), f"hind1.{s}")
    shapes = [((0, .2, .43), (0, -.08, .45), .075, .11), ((0, -.08, .46), (0, -.16, .6), .085, .04), ((0, -.16, .6), (0, -.2, .73), .038, .028), ((0, -.2, .73), (0, -.225, .755), .034, .03), ((0, -.235, .752), (0, -.285, .742), .012, .005)]
    for k in (1, -1):
        shapes += [((.05 * k, .06, .37), (.055 * k, .03, .22), .045, .018), ((.055 * k, .03, .2), (.055 * k, .07, .02), .010, .009), ((.055 * k, .07, .015), (.055 * k, -.02, .008), .009, .006)]
    body = fuse("merak", shapes, .0105, 3, 2200)
    coat = lambda c, n: (.16, .13, .10, .7) if c.z < .24 else (.5, .42, .2, .5) if c.y < -.235 else mix((.02, .16, .07, .35), (.14, .20, .03, .35), .5 + .5 * noise.noise(c * 34)) if c.y < 0 or c.z > .5 else mix((.03, .11, .07, .4), (.17, .11, .04, .5), .5 + .5 * noise.noise(c * 22))
    paint(body, coat)
    skin_by_distance(body, bones)
    rng = random.Random(6)
    train = Builder()
    for i in range(44):
        spread, depth = rng.uniform(-1, 1), rng.uniform(0, 1)
        l = rng.uniform(.75, 1.32)
        base = Vector((spread * .06, .2 + rng.uniform(0, .05), .47 + .03 * (1 - spread * spread)))
        pts = [base + Vector((spread * .13 * t, l * t, -.36 * t ** 1.5 - .02 * depth + .03 * (1 - spread * spread))) for t in (0, .3, .6, .88, .94, 1)]
        green = (.03, .17 + .08 * rng.random(), .05, .35)
        def color(t, g=green):
            return (.01, .04, .22, .2) if .85 < t < .95 else (.34, .22, .03, .3) if t >= .75 else g
        for order in (1, -1):
            ribbon(train, pts[::order], .062, (lambda t, o=order, c=color: c(t if o > 0 else 1 - t)), normal=Vector((0, .25 * order, order)), taper=0)
    crest = Builder()
    for i in range(6):
        crest.tube([(0.003 * (i - 2.5), -.205, .785), (0.006 * (i - 2.5), -.19 + .006 * i, .87)], [.0025, .006], "creature", 4, lambda t, p: (.03, .15 * t + .03, .08), 1)
    for s in (-1, 1):
        crest.box((.026 * s, -.232, .765), (.008, .012, .011), "creature", (.01, .01, .01, .1))
    rig = skeleton("merak_rig", bones)
    objs = [attach(train.build("train"), rig, lambda co: {"tail1": 1 - step(.6, 1.0, co.y), "tail2": step(.6, 1.0, co.y)}), attach(crest.build("crest"), rig, "head")]

    def walk(p):
        s = math.sin(p * math.tau)
        c = math.cos(p * math.tau)
        return {"hind1.L": (-26 * c, 0, 0), "hind1.R": (26 * c, 0, 0), "hind2.L": (34 * max(0, -s), 0, 0), "hind2.R": (34 * max(0, s), 0, 0), "neck": (9 * math.sin(p * 2 * math.tau), 0, 0), "head": (-9 * math.sin(p * 2 * math.tau), 0, 0), "tail1": (0, 0, 2 * s)}, (0, 0, 0)

    def idle(p):
        return {"neck": (3 * math.sin(p * math.tau), 0, 10 * math.sin(p * math.tau)), "head": (0, 0, 22 * math.sin(p * math.tau + .5))}, (0, 0, 0)

    def eat(p):
        peck = max(0, math.sin(p * 4 * math.tau))
        return {"chest": (30, 0, 0), "neck": (74 + 16 * peck, 0, 0), "head": (-14, 0, 0), "tail1": (-26, 0, 0)}, (0, 0, -.02)

    return finish_animal("merak", rig, body, objs, {"idle": (4, idle), "walk": (.9, walk), "run": (.42, walk), "eat": (2.5, eat), "alert": (2, idle)}, .45)


def gibbon():
    """Silvery gibbon: long arms, no tail. Reuses the human bone names so its poses read the same way."""
    bones = {"hips": ((0, .02, .40), (0, .01, .50), None), "chest": ((0, .01, .50), (0, 0, .74), "hips"), "head": ((0, 0, .76), (0, -.03, .90), "chest")}
    shapes = [((0, .02, .41), (0, .01, .55), .078, .082, .95), ((0, .01, .55), (0, 0, .70), .085, .10, 1.05), ((0, 0, .72), (0, -.01, .82), .06, .075), ((0, -.02, .84), (0, -.045, .83), .078, .05)]
    for s, k in (("L", 1), ("R", -1)):
        pts = dict(sh=(.095 * k, 0, .71), el=(.17 * k, .01, .42), wr=(.20 * k, -.05, .13), fi=(.205 * k, -.09, .0), hi=(.055 * k, .02, .41), kn=(.085 * k, -.05, .22), an=(.075 * k, .02, .05), to=(.08 * k, -.08, .015))
        bones |= {f"upperarm.{s}": (pts["sh"], pts["el"], "chest"), f"forearm.{s}": (pts["el"], pts["wr"], f"upperarm.{s}"), f"hand.{s}": (pts["wr"], pts["fi"], f"forearm.{s}"),
                  f"thigh.{s}": (pts["hi"], pts["kn"], "hips"), f"shin.{s}": (pts["kn"], pts["an"], f"thigh.{s}"), f"foot.{s}": (pts["an"], pts["to"], f"shin.{s}")}
        shapes += [(pts["sh"], pts["el"], .042, .03), (pts["el"], pts["wr"], .031, .02), (pts["wr"], pts["fi"], .02, .012), (pts["hi"], pts["kn"], .05, .032), (pts["kn"], pts["an"], .031, .02), (pts["an"], pts["to"], .021, .014)]
    body = fuse("owa", shapes, .0125, 4, 3000)
    silver, dark = (.21, .215, .235, .95), (.018, .015, .017, .6)
    def coat(c, n):
        face = c.z > .78 and c.y < -.068 and abs(c.x) < .05
        cap_ = c.z > .895
        limb = step(.10, .03, c.z) if abs(c.x) > .12 or c.z < .06 else 0
        shade = .85 + .3 * noise.noise(Vector((c.x * 40, c.y * 40, c.z * 12)))
        return dark if face else mix(tuple(v * shade for v in silver[:3]) + (.95,), dark, max(limb, .75 * cap_))
    paint(body, coat)
    skin_by_distance(body, bones)
    b = Builder()
    for s in (-1, 1):
        b.box((.027 * s, -.096, .845), (.017, .012, .015), "creature", (.05, .025, .01, .06))
    b.box((0, -.09, .872), (.085, .02, .013), "creature", (.75, .75, .74, .95))
    rig = skeleton("owa_rig", bones)
    face = attach(b.build("face"), rig, "head")

    def swing(p):
        s = math.sin(p * math.tau)
        pose = {"hips": (-24 * s, 0, 0), "chest": (-6 * s, 8 * math.cos(p * math.tau), 0), "head": (14 + 12 * s, 0, 0)}
        for side, k, on in (("L", 1, math.cos(p * math.tau)), ("R", -1, -math.cos(p * math.tau))):
            hold = .5 + .5 * on
            pose |= {f"upperarm.{side}": (-150 - 25 * hold + 20 * s, -8 * k, 0), f"forearm.{side}": (-34 * (1 - hold), 0, 0), f"thigh.{side}": (-62 - 14 * s, -8 * k, 0), f"shin.{side}": (86, 0, 0)}
        return pose, (0, 0, .05 * abs(s))

    def sit(p):
        w = math.sin(p * math.tau)
        pose = {"chest": (10 + w, 0, 0), "head": (-6, 0, 20 * w)}
        for side, k in (("L", 1), ("R", -1)):
            pose |= {f"thigh.{side}": (-84, -16 * k, 0), f"shin.{side}": (118, 0, 0), f"upperarm.{side}": (-46, 8 * k, 0), f"forearm.{side}": (-22, 0, 0)}
        return pose, (0, 0, -.30)

    def call(p):
        pose, offset = sit(p)
        puff = max(0, math.sin(p * 3 * math.tau))
        return pose | {"head": (-34 - 8 * puff, 0, 0), "chest": (-4 - 4 * puff, 0, 0), "upperarm.R": (-150, -10, 0)}, offset

    return finish_animal("owa", rig, body, [face], {"swing": (1.3, swing), "sit": (5, sit), "call": (2.4, call)}, .3)


def build_animals(names=None):
    makers = {"elang": eagle, "merak": peafowl, "owa": gibbon}
    for name in names or [*QUADRUPEDS, *makers]:
        reset()
        for action in list(bpy.data.actions):
            bpy.data.actions.remove(action)
        print(makers[name]() if name in makers else build_quadruped(name))
