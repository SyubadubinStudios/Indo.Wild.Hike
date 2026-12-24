"""Humanoid skeleton, garment shells and the shared animation library.

Garments are cut from the body mesh itself: pick faces by region, smooth away the anatomy, push outward.
They inherit the body's skin weights, so clothes deform with the body without a separate weighting pass.
"""
import math
import random

import bmesh
import numpy as np
from mathutils import Euler, Matrix, Quaternion, Vector, noise

LANDMARKS = {
    "male": dict(hip=(.095, 0, .87), knee=(.133, .003, .47), ankle=(.176, .05, .085), ball=(.21, -.05, .025), toe=(.235, -.125, .02), clavicle=(.02, .0, 1.385),
                 shoulder=(.175, .01, 1.335), elbow=(.277, .012, 1.115), wrist=(.362, -.062, .9), knuckle=(.4, -.09, .82), tip=(.43, -.112, .745),
                 pelvis=(0, 0, .90), spine=(0, .0, 1.02), chest=(0, .005, 1.17), neck=(0, .02, 1.40), head=(0, -.005, 1.485), top=(0, -.04, 1.68)),
    "female": dict(hip=(.09, 0, .86), knee=(.108, .003, .47), ankle=(.122, .032, .085), ball=(.145, -.06, .025), toe=(.155, -.135, .02), clavicle=(.02, .0, 1.335),
                   shoulder=(.15, .015, 1.295), elbow=(.243, .02, 1.08), wrist=(.325, -.025, .875), knuckle=(.375, -.055, .79), tip=(.42, -.1, .712),
                   pelvis=(0, 0, .885), spine=(0, -.005, 1.0), chest=(0, -.01, 1.14), neck=(0, .01, 1.355), head=(0, -.015, 1.44), top=(0, -.045, 1.64)),
}


def base_mesh(kind):
    """Fetch a base body from the asset library file, once per session."""
    name = f"IWH_base_{kind}"
    if name not in bpy.data.meshes:
        source = f"GEO-body_{kind}_realistic"
        with bpy.data.libraries.load(os.path.join(ROOT, "assets", "source", "blender", "human_base.blend")) as (_, target):
            target.objects = [source]
        obj = target.objects[0]
        obj.modifiers.clear()
        obj.data.name = name
        obj.data.use_fake_user = True
    return bpy.data.meshes[name]


def armature(kind):
    p = {k: Vector(v) for k, v in LANDMARKS[kind].items()}
    data = bpy.data.armatures.new("rig")
    obj = link(bpy.data.objects.new("rig", data))
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")

    def bone(name, head, tail, parent=None, deform=True):
        b = data.edit_bones.new(name)
        b.head, b.tail, b.use_deform = head, tail, deform
        if parent:
            b.parent = data.edit_bones[parent]
        return b

    bone("root", (0, 0, 0), (0, 0.2, 0), deform=False)
    bone("hips", p["pelvis"], p["spine"], "root")
    bone("spine", p["spine"], p["chest"], "hips")
    bone("chest", p["chest"], p["neck"], "spine")
    bone("neck", p["neck"], p["head"], "chest")
    bone("head", p["head"], p["top"], "neck")
    for side, s in (("L", 1), ("R", -1)):
        m = {k: Vector((v.x * s, v.y, v.z)) for k, v in p.items()}
        bone(f"shoulder.{side}", m["clavicle"], m["shoulder"], "chest")
        bone(f"upperarm.{side}", m["shoulder"], m["elbow"], f"shoulder.{side}")
        bone(f"forearm.{side}", m["elbow"], m["wrist"], f"upperarm.{side}")
        bone(f"hand.{side}", m["wrist"], m["knuckle"], f"forearm.{side}")
        bone(f"fingers.{side}", m["knuckle"], m["tip"], f"hand.{side}")
        bone(f"thigh.{side}", m["hip"], m["knee"], "hips")
        bone(f"shin.{side}", m["knee"], m["ankle"], f"thigh.{side}")
        bone(f"foot.{side}", m["ankle"], m["ball"], f"shin.{side}")
        bone(f"toe.{side}", m["ball"], m["toe"], f"foot.{side}")
    bpy.ops.object.mode_set(mode="OBJECT")
    return obj


def weigh(mesh_obj, rig):
    """Bone-heat weights, computed on the closed body before any clothing is cut."""
    bpy.ops.object.select_all(action="DESELECT")
    mesh_obj.select_set(True)
    rig.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")


def dominant(obj):
    names = [g.name for g in obj.vertex_groups]
    result = []
    for v in obj.data.vertices:
        best = max(v.groups, key=lambda g: g.weight, default=None)
        result.append(names[best.group] if best else "")
    return result


def paint(obj, color):
    """color(co, normal) -> RGBA with alpha as roughness."""
    mesh = obj.data
    attribute = mesh.color_attributes.get("Color") or mesh.color_attributes.new("Color", "FLOAT_COLOR", "POINT")
    for i, v in enumerate(mesh.vertices):
        attribute.data[i].color = color(v.co, v.normal)
    mesh.color_attributes.active_color = attribute


def strip_attributes(mesh):
    for name in [a.name for a in mesh.attributes if a.name in (".sculpt_mask", ".sculpt_face_set", "custom_normal", "sharp_face")]:
        mesh.attributes.remove(mesh.attributes[name])


def shell(body, name, keep, offset, smooth, color, wrinkle=0.0, wrinkle_scale=9, hem=0.012, shape=None, ratio=1.0):
    """Cut faces whose vertices satisfy keep(index, co) from the body and turn them into a garment."""
    obj = link(body.copy())
    obj.data = body.data.copy()
    obj.name = name
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    drop = [f for f in bm.faces if not all(keep(v.index, v.co) for v in f.verts)]
    bmesh.ops.delete(bm, geom=drop, context="FACES")
    for _ in range(smooth):
        bmesh.ops.smooth_vert(bm, verts=[v for v in bm.verts if not v.is_boundary], factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    bm.normal_update()
    moves = []
    for v in bm.verts:
        d = offset(v.co) if callable(offset) else offset
        if wrinkle:
            q = v.co * wrinkle_scale
            d += wrinkle * (noise.noise(Vector((q.x, q.y, q.z * 0.55))) + 0.5 * noise.noise(q * 2.3))
        moves.append(v.co + v.normal * d)
    for v, co in zip(bm.verts, moves):
        v.co = shape(co) if shape else co
    # Fold the open edges inward so cloth has visible thickness.
    if hem:
        bm.normal_update()
        edges = [e for e in bm.edges if e.is_boundary]
        if edges:
            normals = {v: v.normal.copy() for e in edges for v in e.verts}
            out = bmesh.ops.extrude_edge_only(bm, edges=edges)
            for v in (g for g in out["geom"] if isinstance(g, bmesh.types.BMVert)):
                source = min((e.other_vert(v) for e in v.link_edges if e.other_vert(v) in normals), key=lambda w: (w.co - v.co).length, default=None)
                if source:
                    v.co -= normals[source] * hem
    bm.to_mesh(obj.data)
    bm.free()
    if ratio < 1:
        decimate(obj, ratio)
    obj.data.update()
    paint(obj, color)
    return obj


def decimate(obj, ratio):
    modifier = obj.modifiers.new("Decimate", "DECIMATE")
    modifier.ratio = ratio
    bpy.context.view_layer.objects.active = obj
    while obj.modifiers[0] != modifier:
        bpy.ops.object.modifier_move_up(modifier="Decimate")
    bpy.ops.object.modifier_apply(modifier="Decimate")


def attach(obj, rig, bone):
    """Rigidly bind a prop mesh to one bone, or to several with a weight function."""
    if callable(bone):
        for i, v in enumerate(obj.data.vertices):
            for name, weight in bone(v.co).items():
                (obj.vertex_groups.get(name) or obj.vertex_groups.new(name=name)).add([i], weight, "REPLACE")
    else:
        obj.vertex_groups.new(name=bone).add(list(range(len(obj.data.vertices))), 1, "REPLACE")
    obj.parent = rig
    return obj


# ---------------------------------------------------------------------------------------------------------------------
# Animation: poses are Euler angles about the armature's own axes, so "x: -30" always means "swing forward",
# whatever the bone's roll. L is the character's left (+X); the character faces -Y.
# ---------------------------------------------------------------------------------------------------------------------

def apply_pose(rig, pose, offset=(0, 0, 0)):
    for bone in rig.pose.bones:
        x, y, z = pose.get(bone.name, (0, 0, 0))
        rest = bone.bone.matrix_local.to_3x3()
        turn = Euler((math.radians(x), math.radians(y), math.radians(z)), "XYZ").to_matrix()
        bone.rotation_mode = "QUATERNION"
        bone.rotation_quaternion = (rest.inverted() @ turn @ rest).to_quaternion()
        bone.location = (0, 0, 0)
    if "hips" in rig.pose.bones:
        hips = rig.pose.bones["hips"]
        hips.location = hips.bone.matrix_local.to_3x3().inverted() @ Vector(offset)


def make_clip(rig, name, seconds, fn, fps=30, step=2):
    """Sample fn(phase 0..1) -> (pose, hip offset) into an action. Looping clips end on their first pose."""
    action = bpy.data.actions.new(name)
    rig.animation_data_create()
    rig.animation_data.action = action
    frames = max(2, round(seconds * fps))
    last = {}
    for frame in list(range(0, frames, step)) + [frames]:
        pose, offset = fn(frame / frames)
        apply_pose(rig, pose, offset)
        for bone in rig.pose.bones:
            q = bone.rotation_quaternion
            if bone.name in last and last[bone.name].dot(q) < 0:
                bone.rotation_quaternion = -q
            last[bone.name] = bone.rotation_quaternion.copy()
            bone.keyframe_insert("rotation_quaternion", frame=frame)
        if "hips" in rig.pose.bones:
            rig.pose.bones["hips"].keyframe_insert("location", frame=frame)
    track = rig.animation_data.nla_tracks.new()
    track.name = name
    track.strips.new(name, 0, action)
    rig.animation_data.action = None
    return action


def bell(phase, center, width):
    """Smooth periodic bump: 1 at center, falling to 0 over width (phases in turns)."""
    d = abs((phase - center + 0.5) % 1 - 0.5)
    return math.exp(-(d / width) ** 2)


def gait(p, stride, knee, arm, lean, bob, twist, crouch=0.0, arm_bend=18):
    s, c = math.sin(p * math.tau), math.cos(p * math.tau)
    pose = {"spine": (lean * 0.5 + crouch * 0.35, 0, -twist * c * 0.5), "chest": (lean * 0.5 + crouch * 0.15, 0, -twist * c * 0.6), "neck": (-lean * 0.45 - crouch * 0.25, 0, twist * c * 0.6), "head": (-lean * 0.3 - crouch * 0.2, 0, twist * c * 0.4),
            "hips": (lean * 0.2, 2.2 * s, twist * c * 0.8)}
    for side, phase, sign in (("L", p, 1), ("R", (p + 0.5) % 1, -1)):
        swing = math.cos(phase * math.tau)
        flex = 6 + knee * bell(phase, 0.76, 0.15) + knee * 0.18 * bell(phase, 0.14, 0.1)
        thigh = -stride * swing - 4 - knee * 0.28 * bell(phase, 0.82, 0.16) - crouch * 1.25
        pose[f"thigh.{side}"] = (thigh, -3 * sign, 0)
        pose[f"shin.{side}"] = (flex + crouch * 1.9, 0, 0)
        pose[f"foot.{side}"] = (-(thigh + flex + crouch * 1.9) * 0.62 + 24 * bell(phase, 0.55, 0.1) - 10 * bell(phase, 0.0, 0.08), 0, 0)
        pose[f"toe.{side}"] = (-22 * bell(phase, 0.55, 0.09), 0, 0)
        pose[f"upperarm.{side}"] = (arm * swing + crouch * -0.4, 21 * sign, 0)
        pose[f"forearm.{side}"] = (-arm_bend - arm * 0.45 * max(0, -swing) - crouch * 0.6, 0, 0)
        pose[f"fingers.{side}"] = (-12, 14 * sign, 0)
    drop = -crouch * 0.0062
    return pose, (0, 0, bob * math.cos(p * 2 * math.tau) - bob + drop)


def rest_arms(bend=12, out=22):
    return {f"upperarm.{s}": (0, out * k, 0) for s, k in (("L", 1), ("R", -1))} | {f"forearm.{s}": (-bend, 0, 0) for s in "LR"} | {f"fingers.{s}": (-14, 16 * k, 0) for s, k in (("L", 1), ("R", -1))}


def humanoid_clips():
    def wave(p, amount, shift=0.0):
        return amount * math.sin((p + shift) * math.tau)

    def idle(p):
        pose = rest_arms()
        pose |= {"chest": (1 + wave(p, 1.3), 0, 0), "spine": (1, wave(p, 0.6, .2), 0), "head": (wave(p, 1.0, .3), 0, wave(p, 3.5, .1)), "thigh.L": (0, -2, 0), "thigh.R": (-3, 3, 0), "shin.R": (5, 0, 0), "foot.R": (-2, 0, 0)}
        pose["upperarm.L"] = (wave(p, 1.2), 21, 0)
        return pose, (0, 0, -0.004 + wave(p, 0.002))

    def crouch_idle(p):
        pose, offset = gait(0.25, 0, 0, 0, 14, 0, 0, crouch=36)
        pose["chest"] = (14 + wave(p, 1.2), 0, 0)
        return pose, offset

    def air(p):
        pose = rest_arms(35, 5)
        return pose | {"thigh.L": (-38, 0, 0), "shin.L": (55, 0, 0), "thigh.R": (-8, 0, 0), "shin.R": (32, 0, 0), "upperarm.L": (-22 + wave(p, 4), -12, 0), "upperarm.R": (18, 12, 0), "chest": (8, 0, 0)}, (0, 0, 0)

    def swim(p):
        pose = {"hips": (72, 0, 0), "spine": (4, 0, wave(p, 7)), "neck": (-28, 0, 0), "head": (-30, 0, 0)}
        for s, k, shift in (("L", 1, 0), ("R", -1, .5)):
            q = (p + shift) % 1
            pose[f"upperarm.{s}"] = (-95 - 75 * math.cos(q * math.tau), 20 * k, 0)
            pose[f"forearm.{s}"] = (-20 - 45 * bell(q, .75, .2), 0, 0)
            pose[f"thigh.{s}"] = (wave(p * 2, 15, shift), 0, 0)
            pose[f"shin.{s}"] = (14 + wave(p * 2, 11, shift + .2), 0, 0)
            pose[f"foot.{s}"] = (38, 0, 0)
        return pose, (0, 0, -0.05 + wave(p * 2, .015))

    def climb(p):
        pose = {"hips": (-2, wave(p, 5), 0), "spine": (4, wave(p, -4), 0), "neck": (-16, 0, 0), "head": (-18, 0, 0)}
        for s, k, shift in (("L", 1, 0), ("R", -1, .5)):
            up = 0.5 + 0.5 * math.cos((p + shift) * math.tau)
            pose[f"upperarm.{s}"] = (-118 - 42 * up, -8 * k, 0)
            pose[f"forearm.{s}"] = (-62 + 50 * up, 0, 0)
            pose[f"fingers.{s}"] = (-40, 0, 0)
            pose[f"thigh.{s}"] = (-28 - 52 * (1 - up), -18 * k, 0)
            pose[f"shin.{s}"] = (42 + 50 * (1 - up), 0, 0)
            pose[f"foot.{s}"] = (-26, 0, 0)
        return pose, (0, 0, 0)

    def sit(p):
        pose = rest_arms(48, 14) | {"spine": (14 + wave(p, .8), 0, 0), "chest": (10 + wave(p, 1.2, .1), 0, 0), "head": (-8, 0, wave(p, 5))}
        for s, k in (("L", 1), ("R", -1)):
            pose |= {f"thigh.{s}": (-98, -22 * k, 0), f"shin.{s}": (112, 0, 0), f"foot.{s}": (-12, 0, 0), f"upperarm.{s}": (-38, 14 * k, 0)}
        return pose, (0, 0.05, -0.70)

    def sleep(p):
        return rest_arms(14, 10) | {"hips": (-90, 0, 0), "chest": (wave(p, 1.6), 0, 0), "thigh.L": (-6, 0, 0), "shin.L": (10, 0, 0)}, (0, 0, -0.76)

    def slump(p):
        pose = rest_arms(30, 26) | {"hips": (-24, 0, 0), "spine": (18, 6, 0), "chest": (14 + wave(p, 2.2), 0, 0), "neck": (16, 0, 0), "head": (14, 10, wave(p, 2))}
        return pose | {"thigh.L": (-66, -8, 0), "shin.L": (16, 0, 0), "thigh.R": (-88, 6, 0), "shin.R": (74, 0, 0), "forearm.R": (-70, 0, 40)}, (0, 0.12, -0.75)

    def talk(p):
        pose, offset = idle(p)
        pose |= {"upperarm.R": (-24 + wave(p, 9), -20, 0), "forearm.R": (-72 + wave(p * 2, 14), 0, 18), "hand.R": (wave(p * 2, 12, .2), 0, 0), "head": (wave(p * 2, 3), 0, wave(p, 7)), "chest": (2, 0, wave(p, 3))}
        return pose, offset

    def wave_hand(p):
        pose, offset = idle(p)
        return pose | {"upperarm.R": (-20, 92, 0), "forearm.R": (-30, 48 + wave(p * 3, 22), 0), "fingers.R": (0, 0, 0)}, offset

    def photo(p):
        pose, offset = idle(p)
        for s, k in (("L", 1), ("R", -1)):
            pose |= {f"upperarm.{s}": (-68, 12 * k, -16 * k), f"forearm.{s}": (-98, 0, -26 * k), f"hand.{s}": (-8, 0, 0), f"fingers.{s}": (-34, 0, 0)}
        return pose | {"head": (7, 0, 0), "chest": (5 + wave(p, .8), 0, 0)}, offset

    def fish(p):
        pose, offset = idle(p)
        return pose | {"upperarm.R": (-32, -14, 0), "forearm.R": (-64 + wave(p, 3), 0, 8), "fingers.R": (-60, 0, 0), "upperarm.L": (-40, 6, -12), "forearm.L": (-74, 0, -30), "fingers.L": (-60, 0, 0), "spine": (4, 0, 0)}, offset

    def lantern(p):
        pose, offset = idle(p)
        return pose | {"upperarm.L": (-42 + wave(p, 1.5), 8, 0), "forearm.L": (-58, 0, 0), "fingers.L": (-60, 0, 0)}, offset

    def work(p):
        pose, offset = sit(p)
        return pose | {"spine": (26, 0, 0), "upperarm.R": (-52 + wave(p * 2, 10), -8, 0), "forearm.R": (-44 + wave(p * 2, 14, .25), 0, 10), "upperarm.L": (-48, 10, 0), "forearm.L": (-52, 0, -14)}, offset

    def hover(p):
        pose = rest_arms(24, 8) | {"spine": (6 + wave(p, 2), 0, 0), "neck": (12, 0, 0), "head": (14, 12 + wave(p, 6), wave(p, 4))}
        return pose | {"upperarm.L": (-14 + wave(p, 6), 12, 0), "upperarm.R": (-14 + wave(p, 6, .3), -12, 0), "hand.L": (28, 0, 0), "hand.R": (28, 0, 0), "foot.L": (40, 0, 0), "foot.R": (40, 0, 0)}, (0, 0, wave(p, .05))

    def reach(p):
        pose, offset = hover(p)
        return pose | {"upperarm.L": (-86 + wave(p * 3, 4), 4, 0), "upperarm.R": (-84 + wave(p * 3, 4, .4), -4, 0), "forearm.L": (-10, 0, 0), "forearm.R": (-10, 0, 0), "spine": (16, 0, 0), "head": (-12, -18, 0)}, offset

    def brute_idle(p):
        pose = rest_arms(28, 4) | {"spine": (20, 0, 0), "chest": (18 + wave(p, 3.2), 0, 0), "neck": (-18, 0, 0), "head": (-14, 0, wave(p, 7)), "shoulder.L": (0, wave(p, 3), 0), "shoulder.R": (0, wave(p, -3), 0)}
        for s, k in (("L", 1), ("R", -1)):
            pose |= {f"thigh.{s}": (-24, -12 * k, 0), f"shin.{s}": (34, 0, 0), f"foot.{s}": (-12, 0, 0)}
        return pose, (0, 0, -0.06)

    def brute_walk(p):
        pose, offset = gait(p, 24, 40, 26, 30, .02, 14, crouch=10, arm_bend=26)
        return pose | {"neck": (-22, 0, 0), "head": (-14, 0, 0)}, offset

    def roar(p):
        up = bell(p, .5, .28)
        pose, offset = brute_idle(p)
        return pose | {"spine": (20 - 34 * up, 0, 0), "chest": (18 - 28 * up, 0, 0), "head": (-14 - 20 * up, 0, wave(p * 6, 4 * up)), "upperarm.L": (-20 * up, 4 - 62 * up, 0), "upperarm.R": (-20 * up, -4 + 62 * up, 0), "forearm.L": (-28 - 40 * up, 0, 0), "forearm.R": (-28 - 40 * up, 0, 0)}, offset

    return {
        "idle": (4, idle), "walk": (1.06, lambda p: gait(p, 25, 48, 20, 3, .018, 6)), "run": (0.68, lambda p: gait(p, 41, 88, 38, 13, .035, 11, arm_bend=72)),
        "crouch_idle": (3, crouch_idle), "crouch_walk": (1.3, lambda p: gait(p, 19, 26, 8, 14, .01, 5, crouch=36)), "air": (1, air), "swim": (1.5, swim), "climb": (1.5, climb),
        "sit": (5, sit), "sleep": (5, sleep), "slump": (4, slump), "talk": (3.2, talk), "wave": (2.4, wave_hand), "photo": (4, photo), "fish": (4, fish), "lantern": (4, lantern),
        "work": (2, work), "hover": (4, hover), "reach": (2, reach), "brute_idle": (3.4, brute_idle), "brute_walk": (1.5, brute_walk), "roar": (2.6, roar),
    }
