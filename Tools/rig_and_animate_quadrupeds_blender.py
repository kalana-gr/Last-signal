"""
Rig & animate ONLY the unrigged Tripo3D Wolf quadruped in Blender headless
for "LAST SIGNAL" (Phase 7), save BlenderFiles/KoraAtoll_Quadrupeds.blend,
and export Assets/_Project/Characters/Creatures/wolf/Wolf_Animated.fbx
with 7 30-FPS NLA Action strips:
  1. Idle (loop)
  2. Walk (loop)
  3. Run (loop)
  4. Jump_Bite (one-shot)
  5. Attack_Bite (one-shot)
  6. Hit_React (one-shot)
  7. Death (one-shot)

Conventions:
- 1 Blender unit = 1 meter
- Character faces Blender -Y (which exports to Unity +Z Forward under -Z Forward, Y Up)
- Bottom-center pivot at Z = 0
"""

import math
from pathlib import Path
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler


REPO_ROOT = Path(r"c:\Users\MSI\Documents\Antigravity\unity game")
WOLF_IN_FBX = REPO_ROOT / "Assets" / "_Project" / "Characters" / "Creatures" / "wolf" / "Wolf_Base.fbx"
WOLF_OUT_FBX = REPO_ROOT / "Assets" / "_Project" / "Characters" / "Creatures" / "wolf" / "Wolf_Animated.fbx"
BLEND_OUT = REPO_ROOT / "BlenderFiles" / "KoraAtoll_Quadrupeds.blend"


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    scene.render.fps = 30
    scene.render.fps_base = 1.0


def import_and_normalize_wolf():
    if not WOLF_IN_FBX.exists():
        raise FileNotFoundError(f"Missing Wolf_Base.fbx at {WOLF_IN_FBX}")

    bpy.ops.import_scene.fbx(filepath=str(WOLF_IN_FBX))

    # Remove non-mesh stray objects
    for obj in list(bpy.data.objects):
        if obj.type != "MESH":
            bpy.data.objects.remove(obj, do_unlink=True)

    mesh_objs = [o for o in bpy.data.objects if o.type == "MESH"]
    if not mesh_objs:
        raise RuntimeError("No meshes found inside Wolf_Base.fbx")

    bpy.ops.object.select_all(action="DESELECT")
    for o in mesh_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = mesh_objs[0]
    bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    if len(mesh_objs) > 1:
        bpy.ops.object.join()

    wolf = bpy.context.view_layer.objects.active
    wolf.name = "Wolf_Mesh"

    # Compute raw bounds to auto-detect nose-to-tail axis and facing direction
    verts = [v.co.copy() for v in wolf.data.vertices]
    xs = [v.x for v in verts]
    ys = [v.y for v in verts]
    span_x = max(xs) - min(xs)
    span_y = max(ys) - min(ys)

    if span_x > span_y:
        lo_x = min(xs) + span_x * 0.28
        hi_x = max(xs) - span_x * 0.28
        top_neg = max(v.z for v in verts if v.x < lo_x)
        top_pos = max(v.z for v in verts if v.x > hi_x)
        # Rotate +90 deg so -X -> -Y, or -90 deg so +X -> -Y
        rot_z = math.radians(90.0 if top_neg >= top_pos else -90.0)
        wolf.rotation_euler = (0.0, 0.0, rot_z)
        bpy.ops.object.transform_apply(rotation=True)
    else:
        lo_y = min(ys) + span_y * 0.28
        hi_y = max(ys) - span_y * 0.28
        top_neg = max(v.z for v in verts if v.y < lo_y)
        top_pos = max(v.z for v in verts if v.y > hi_y)
        if top_pos > top_neg:
            wolf.rotation_euler = (0.0, 0.0, math.radians(180.0))
            bpy.ops.object.transform_apply(rotation=True)

    # Measure aligned bounds & scale so shoulder height ~1.05m (overall head top ~1.28m)
    verts = [v.co.copy() for v in wolf.data.vertices]
    ys = [v.y for v in verts]
    y_min, y_max = min(ys), max(ys)
    y_span = y_max - y_min
    shoulder_slice = [v.z for v in verts if (y_min + 0.30 * y_span) <= v.y <= (y_min + 0.55 * y_span)]
    raw_shoulder_z = max(shoulder_slice) if shoulder_slice else max(v.z for v in verts) * 0.78
    scale_factor = 1.02 / max(0.1, raw_shoulder_z)

    wolf.scale = (scale_factor, scale_factor, scale_factor)
    bpy.ops.object.transform_apply(scale=True)

    # Bottom-center pivot at Z = 0
    verts = [v.co.copy() for v in wolf.data.vertices]
    cx = 0.5 * (min(v.x for v in verts) + max(v.x for v in verts))
    cy = 0.5 * (min(v.y for v in verts) + max(v.y for v in verts))
    min_z = min(v.z for v in verts)
    wolf.location = (-cx, -cy, -min_z)
    bpy.ops.object.transform_apply(location=True)

    # Triangulate check & decimate safely only if > 20,000 tris
    tri_count = sum(max(0, len(p.vertices) - 2) for p in wolf.data.polygons)
    if tri_count > 20000:
        ratio = 15500.0 / tri_count
        mod = wolf.modifiers.new("Decimate_LOD0", "DECIMATE")
        mod.decimate_type = "COLLAPSE"
        mod.ratio = ratio
        bpy.ops.object.modifier_apply(modifier=mod.name)
        tri_count = sum(max(0, len(p.vertices) - 2) for p in wolf.data.polygons)
        print(f"Decimated Wolf mesh safely to {tri_count} tris (UVs preserved).")

    # Normalize material slot name for Unity remapping
    if wolf.data.materials:
        mat = wolf.data.materials[0]
        if mat is not None:
            mat.name = "Mat_Creature_Wolf"
    else:
        mat = bpy.data.materials.new("Mat_Creature_Wolf")
        wolf.data.materials.append(mat)

    verts = [v.co.copy() for v in wolf.data.vertices]
    xs, ys, zs = [v.x for v in verts], [v.y for v in verts], [v.z for v in verts]
    print(
        f"Wolf normalized: verts={len(verts)}, tris={tri_count}, "
        f"X=[{min(xs):.3f},{max(xs):.3f}], Y=[{min(ys):.3f},{max(ys):.3f}], Z=[{min(zs):.3f},{max(zs):.3f}]"
    )
    return wolf


def slice_centroid(verts, y0, y1, z_frac_lo=0.0, z_frac_hi=1.0, x_sign=0):
    pts = [v for v in verts if y0 <= v.y <= y1]
    if x_sign > 0:
        pts = [v for v in pts if v.x > 0.03]
    elif x_sign < 0:
        pts = [v for v in pts if v.x < -0.03]
    if not pts:
        return None
    zmin = min(p.z for p in pts)
    zmax = max(p.z for p in pts)
    lo = zmin + (zmax - zmin) * z_frac_lo
    hi = zmin + (zmax - zmin) * z_frac_hi
    band = [p for p in pts if lo <= p.z <= hi] or pts
    avg = sum(band, Vector((0, 0, 0))) / len(band)
    return avg


def build_wolf_armature(wolf):
    verts = [v.co.copy() for v in wolf.data.vertices]
    y_min = min(v.y for v in verts)
    y_max = max(v.y for v in verts)
    y_len = y_max - y_min

    def y_at(t):
        # t=0 nose (-Y), t=1 tail tip (+Y)
        return y_min + t * y_len

    # Estimate anatomical joints directly from mesh slices
    hips_pos = slice_centroid(verts, y_at(0.56), y_at(0.66), 0.45, 0.85) or Vector((0.0, y_at(0.61), 0.78))
    hips_pos.x = 0.0

    sp1_pos = slice_centroid(verts, y_at(0.45), y_at(0.56), 0.45, 0.85) or Vector((0.0, y_at(0.50), 0.82))
    sp1_pos.x = 0.0

    sp2_pos = slice_centroid(verts, y_at(0.33), y_at(0.45), 0.45, 0.85) or Vector((0.0, y_at(0.39), 0.84))
    sp2_pos.x = 0.0

    sp3_pos = slice_centroid(verts, y_at(0.22), y_at(0.33), 0.48, 0.88) or Vector((0.0, y_at(0.27), 0.88))
    sp3_pos.x = 0.0

    neck_pos = slice_centroid(verts, y_at(0.14), y_at(0.22), 0.55, 0.90) or Vector((0.0, y_at(0.18), 0.96))
    neck_pos.x = 0.0

    head_pos = slice_centroid(verts, y_at(0.06), y_at(0.14), 0.55, 0.92) or Vector((0.0, y_at(0.10), 1.05))
    head_pos.x = 0.0

    snout_tip = Vector((0.0, y_at(0.01), head_pos.z - 0.06))
    jaw_root = Vector((0.0, head_pos.y - 0.02, head_pos.z - 0.11))
    jaw_tip = Vector((0.0, y_at(0.02), jaw_root.z - 0.05))

    tail1 = slice_centroid(verts, y_at(0.68), y_at(0.76), 0.45, 0.85) or Vector((0.0, hips_pos.y + 0.14, hips_pos.z - 0.02))
    tail2 = slice_centroid(verts, y_at(0.76), y_at(0.87), 0.35, 0.85) or Vector((0.0, tail1.y + 0.18, tail1.z - 0.12))
    tail3 = slice_centroid(verts, y_at(0.87), y_at(0.99), 0.25, 0.85) or Vector((0.0, tail2.y + 0.20, max(0.20, tail2.z - 0.14)))
    tail1.x = tail2.x = tail3.x = 0.0

    def leg_chain_pts(y0, y1, x_sign, is_front):
        low_pts = [v for v in verts if y0 <= v.y <= y1 and v.z < 0.62 and (v.x * x_sign) > 0.03]
        paw = slice_centroid(verts, y0, y1, 0.0, 0.10, x_sign)
        if paw is None:
            paw = Vector((x_sign * 0.17, 0.5 * (y0 + y1), 0.04))
        paw.z = max(0.03, paw.z)

        lower = slice_centroid(verts, y0, y1, 0.24, 0.40, x_sign)
        if lower is None:
            lower = Vector((paw.x, paw.y + (0.04 if not is_front else 0.0), 0.28))

        upper = slice_centroid(verts, y0, y1, 0.52, 0.70, x_sign)
        if upper is None:
            upper = Vector((paw.x, paw.y + (0.06 if is_front else -0.04), 0.56))

        shoulder = Vector((paw.x * 0.72, upper.y - (0.03 if is_front else 0.0), 0.78 if is_front else hips_pos.z))
        return shoulder, upper, lower, paw

    fl = leg_chain_pts(y_at(0.18), y_at(0.42), +1, True)
    fr = leg_chain_pts(y_at(0.18), y_at(0.42), -1, True)
    bl = leg_chain_pts(y_at(0.50), y_at(0.74), +1, False)
    br = leg_chain_pts(y_at(0.50), y_at(0.74), -1, False)

    # Create Armature Data & Object
    arm_data = bpy.data.armatures.new("Wolf_ArmatureData")
    arm_obj = bpy.data.objects.new("Wolf_Armature", arm_data)
    bpy.context.scene.collection.objects.link(arm_obj)
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode="EDIT")

    eb = arm_data.edit_bones

    def add_bone(name, head, tail, parent=None, connected=False):
        b = eb.new(name)
        b.head = Vector(head)
        t = Vector(tail)
        if (t - b.head).length < 0.03:
            t = b.head + Vector((0.0, -0.05, 0.0))
        b.tail = t
        b.use_deform = True
        if parent is not None:
            b.parent = parent
            b.use_connect = connected
        return b

    b_hips = add_bone("Hips", hips_pos, sp1_pos)
    b_sp1  = add_bone("Spine_01", sp1_pos, sp2_pos, b_hips, connected=True)
    b_sp2  = add_bone("Spine_02", sp2_pos, sp3_pos, b_sp1, connected=True)
    b_sp3  = add_bone("Spine_03", sp3_pos, neck_pos, b_sp2, connected=True)
    b_neck = add_bone("Neck", neck_pos, head_pos, b_sp3, connected=True)
    b_head = add_bone("Head", head_pos, snout_tip, b_neck, connected=True)
    add_bone("Jaw", jaw_root, jaw_tip, b_head, connected=False)

    b_t1 = add_bone("Tail_01", hips_pos + Vector((0, 0.04, 0.02)), tail1, b_hips, connected=False)
    b_t2 = add_bone("Tail_02", tail1, tail2, b_t1, connected=True)
    add_bone("Tail_03", tail2, tail3, b_t2, connected=True)

    for side, pts in (("FL", fl), ("FR", fr)):
        sh, up, lo, pw = pts
        b_sh = add_bone(f"{side}_Shoulder", sh, up, b_sp3, connected=False)
        b_up = add_bone(f"{side}_Upper", up, lo, b_sh, connected=True)
        b_lo = add_bone(f"{side}_Lower", lo, pw, b_up, connected=True)
        add_bone(f"{side}_Paw", pw, pw + Vector((0.0, -0.10, -0.02)), b_lo, connected=True)

    for side, pts in (("BL", bl), ("BR", br)):
        hp, up, lo, pw = pts
        b_up = add_bone(f"{side}_Upper", hp, up, b_hips, connected=False)
        b_lo = add_bone(f"{side}_Lower", up, lo, b_up, connected=True)
        b_ak = add_bone(f"{side}_Ankle", lo, pw, b_lo, connected=True)
        add_bone(f"{side}_Paw", pw, pw + Vector((0.0, -0.10, -0.02)), b_ak, connected=True)

    bpy.ops.object.mode_set(mode="OBJECT")

    # Bind mesh with Automatic Weights + guarantee zero unweighted stray vertices
    bpy.ops.object.select_all(action="DESELECT")
    wolf.select_set(True)
    arm_obj.select_set(True)
    bpy.context.view_layer.objects.active = arm_obj

    bone_heat_ok = False
    try:
        bpy.ops.object.parent_set(type="ARMATURE_AUTO")
        bone_heat_ok = True
    except Exception as exc:
        print(f"[WARN] ARMATURE_AUTO threw '{exc}'; falling back to volumetric envelope weights.")
        bpy.ops.object.parent_set(type="ARMATURE_NAME")

    fallback_verts = enforce_clean_vertex_weights(wolf, arm_obj, force_all=not bone_heat_ok)
    print(f"Wolf weighted: bones={len(arm_obj.data.bones)}, verts={len(wolf.data.vertices)}, fallback_reweighted={fallback_verts}")
    return arm_obj


def point_segment_dist(p: Vector, a: Vector, b: Vector) -> float:
    ab = b - a
    len_sq = ab.length_squared
    if len_sq < 1e-8:
        return (p - a).length
    t = max(0.0, min(1.0, (p - a).dot(ab) / len_sq))
    proj = a + ab * t
    return (p - proj).length


def enforce_clean_vertex_weights(mesh_obj, arm_obj, force_all=False):
    bones = [b for b in arm_obj.data.bones if b.use_deform]
    for b in bones:
        if b.name not in mesh_obj.vertex_groups:
            mesh_obj.vertex_groups.new(name=b.name)

    bone_segs = [(b.name, b.head_local.copy(), b.tail_local.copy()) for b in bones]
    vg_by_name = {vg.name: vg for vg in mesh_obj.vertex_groups}

    fixed = 0
    for v in mesh_obj.data.vertices:
        total_w = sum(g.weight for g in v.groups)
        if not force_all and total_w >= 0.05:
            # Cap to 4 & normalize
            if len(v.groups) > 4 or abs(total_w - 1.0) > 0.02:
                pairs = sorted(((vg.group, vg.weight) for vg in v.groups), key=lambda x: -x[1])[:4]
                s = sum(w for _, w in pairs)
                if s > 1e-6:
                    for gi, _ in list((vg.group, vg.weight) for vg in v.groups):
                        mesh_obj.vertex_groups[gi].remove([v.index])
                    for gi, w in pairs:
                        mesh_obj.vertex_groups[gi].add([v.index], w / s, "REPLACE")
            continue

        # Smooth inverse-distance weight to nearest 3 bones (excluding Jaw unless very close)
        scored = []
        for bname, a, b in bone_segs:
            d = point_segment_dist(v.co, a, b)
            if bname == "Jaw" and d > 0.14:
                continue
            scored.append((d, bname))
        scored.sort(key=lambda x: x[0])
        top = scored[:3]
        weights = [(bname, 1.0 / ((d + 0.025) ** 3)) for d, bname in top]
        s = sum(w for _, w in weights)
        for bname, w in weights:
            vg_by_name[bname].add([v.index], w / s, "REPLACE")
        fixed += 1

    return fixed


# ==============================================================================
# 7 NLA CLIPS (30 FPS) FOR WOLF
# ==============================================================================
def pose_euler(arm_obj, bone_name, rx=0.0, ry=0.0, rz=0.0, world_loc=(0.0, 0.0, 0.0)):
    pb = arm_obj.pose.bones.get(bone_name)
    db = arm_obj.data.bones.get(bone_name)
    if pb is None or db is None:
        return
    rest = db.matrix_local.to_3x3()
    rest_inv = rest.inverted()
    if abs(rx) > 1e-4 or abs(ry) > 1e-4 or abs(rz) > 1e-4:
        r_world = Euler((math.radians(rx), math.radians(ry), math.radians(rz)), "XYZ").to_matrix()
        r_local = rest_inv @ r_world @ rest
        pb.rotation_mode = "XYZ"
        pb.rotation_euler = r_local.to_euler("XYZ")
    else:
        pb.rotation_mode = "XYZ"
        pb.rotation_euler = (0.0, 0.0, 0.0)

    if any(abs(c) > 1e-5 for c in world_loc):
        pb.location = rest_inv @ Vector(world_loc)
    else:
        pb.location = Vector((0.0, 0.0, 0.0))


def clear_pose(arm_obj):
    for pb in arm_obj.pose.bones:
        pb.rotation_mode = "XYZ"
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.location = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)


def key_all_bones(arm_obj, frame):
    for pb in arm_obj.pose.bones:
        pb.keyframe_insert(data_path="rotation_euler", frame=frame)
        if pb.name == "Hips":
            pb.keyframe_insert(data_path="location", frame=frame)


def build_action_clip(arm_obj, name: str, frame_end: int, pose_callback):
    if arm_obj.animation_data is None:
        arm_obj.animation_data_create()

    action = bpy.data.actions.new(name=name)
    arm_obj.animation_data.action = action

    pose_callback(arm_obj, frame_end)

    if hasattr(action, "fcurves"):
        for fcurve in action.fcurves:
            for kp in fcurve.keyframe_points:
                kp.interpolation = "BEZIER"
    elif hasattr(action, "layers"):
        for layer in action.layers:
            for st in layer.strips:
                if hasattr(st, "channelbags"):
                    for cb in st.channelbags:
                        for fcurve in cb.fcurves:
                            for kp in fcurve.keyframe_points:
                                kp.interpolation = "BEZIER"

    track = arm_obj.animation_data.nla_tracks.new()
    track.name = name
    strip = track.strips.new(name, 1, action)
    strip.action_frame_start = 1
    strip.action_frame_end = frame_end
    if hasattr(strip, "action_slot") and hasattr(action, "slots") and action.slots:
        strip.action_slot = arm_obj.animation_data.action_slot or action.slots[0]
    arm_obj.animation_data.action = None
    clear_pose(arm_obj)


def anim_idle(arm, end):
    # Alert breathing + subtle head scan
    for f, s, h_yaw, tail in (
        (1,   0.0,  0.0,  0.0),
        (16,  1.0,  7.0,  9.0),
        (31,  0.0,  2.0,  0.0),
        (46,  1.0, -7.0, -9.0),
        (end, 0.0,  0.0,  0.0),
    ):
        clear_pose(arm)
        pose_euler(arm, "Hips", world_loc=(0.0, 0.0, 0.012 * s))
        pose_euler(arm, "Spine_02", rx=2.5 * s)
        pose_euler(arm, "Spine_03", rx=-2.0 * s)
        pose_euler(arm, "Neck", rx=-3.0 * s, rz=h_yaw * 0.45)
        pose_euler(arm, "Head", rx=2.5 * s, rz=h_yaw * 0.55)
        pose_euler(arm, "Jaw", rx=4.0 * s)
        pose_euler(arm, "Tail_01", rx=-4.0, rz=tail)
        pose_euler(arm, "Tail_02", rz=tail * 0.7)
        key_all_bones(arm, f)


def anim_walk(arm, end):
    # Smooth 4-beat prowling walk (clear 32deg leg swing & grounded bob)
    steps = 8
    for i in range(steps + 1):
        u = i / float(steps)
        f = 1 + int(round(u * (end - 1)))
        ang = u * 2.0 * math.pi
        s1 = math.sin(ang)
        c1 = math.cos(ang)

        clear_pose(arm)
        pose_euler(arm, "Hips", rx=3.0 * math.sin(ang * 2.0), rz=3.5 * c1, world_loc=(0.0, 0.0, -0.022 * abs(s1)))
        pose_euler(arm, "Spine_01", rz=-2.5 * c1)
        pose_euler(arm, "Spine_03", rx=2.5 * s1, rz=2.5 * c1)
        pose_euler(arm, "Neck", rx=4.0 + 3.0 * c1)
        pose_euler(arm, "Head", rx=-4.5 - 2.0 * c1)
        pose_euler(arm, "Tail_01", rx=-6.0, rz=-8.0 * s1)

        # Diagonal pairs (FL + BR vs FR + BL)
        for side, phase in (("FL", ang), ("FR", ang + math.pi)):
            sw = math.sin(phase)
            lift = max(0.0, math.cos(phase))
            pose_euler(arm, f"{side}_Shoulder", rx=16.0 * sw)
            pose_euler(arm, f"{side}_Upper", rx=32.0 * sw - 16.0 * lift)
            pose_euler(arm, f"{side}_Lower", rx=-16.0 * sw + 34.0 * lift)
            pose_euler(arm, f"{side}_Paw", rx=-12.0 * lift)

        for side, phase in (("BL", ang + math.pi * 0.85), ("BR", ang - math.pi * 0.15)):
            sw = math.sin(phase)
            lift = max(0.0, math.cos(phase))
            pose_euler(arm, f"{side}_Upper", rx=30.0 * sw - 12.0 * lift)
            pose_euler(arm, f"{side}_Lower", rx=-20.0 * sw + 30.0 * lift)
            pose_euler(arm, f"{side}_Ankle", rx=12.0 * lift)
            pose_euler(arm, f"{side}_Paw", rx=-10.0 * lift)

        key_all_bones(arm, f)


def anim_run(arm, end):
    # Fast predatory gallop/bound (48deg stride swing + spine flexion)
    steps = 8
    for i in range(steps + 1):
        u = i / float(steps)
        f = 1 + int(round(u * (end - 1)))
        ang = u * 2.0 * math.pi
        sf = math.sin(ang)
        sb = math.sin(ang + 1.1)

        clear_pose(arm)
        pose_euler(arm, "Hips", rx=13.0 * sb, world_loc=(0.0, 0.0, 0.055 * max(-0.5, math.cos(ang))))
        pose_euler(arm, "Spine_01", rx=-12.0 * sf)
        pose_euler(arm, "Spine_02", rx=-13.0 * sf)
        pose_euler(arm, "Spine_03", rx=9.0 * sf)
        pose_euler(arm, "Neck", rx=11.0 - 7.0 * sf)
        pose_euler(arm, "Head", rx=-13.0 + 6.0 * sf)
        pose_euler(arm, "Jaw", rx=14.0)
        pose_euler(arm, "Tail_01", rx=-12.0 + 10.0 * sb)
        pose_euler(arm, "Tail_02", rx=-8.0)

        for side, phase in (("FL", ang), ("FR", ang + 0.45)):
            s = math.sin(phase)
            pose_euler(arm, f"{side}_Shoulder", rx=28.0 * s)
            pose_euler(arm, f"{side}_Upper", rx=48.0 * s - 12.0 * max(0.0, s))
            pose_euler(arm, f"{side}_Lower", rx=-34.0 * max(0.0, -s) + 28.0 * max(0.0, s))
            pose_euler(arm, f"{side}_Paw", rx=-20.0 * s)

        for side, phase in (("BL", ang + math.pi), ("BR", ang + math.pi + 0.42)):
            s = math.sin(phase)
            pose_euler(arm, f"{side}_Upper", rx=46.0 * s)
            pose_euler(arm, f"{side}_Lower", rx=-36.0 * max(0.0, -s) + 28.0 * max(0.0, s))
            pose_euler(arm, f"{side}_Ankle", rx=20.0 * s)

        key_all_bones(arm, f)


def anim_jump_bite(arm, end):
    # Crouch coil -> leap forward stretch -> wide jaw chomp -> settle
    frames = (
        (1,    0.00,   0.0,  0.0,   0.0,   0.0,  4.0,   0.0,   0.0),
        (8,   -0.16,  14.0,  9.0,  16.0, -14.0, 14.0, -34.0,  36.0),
        (16,   0.18, -14.0,-14.0,  12.0,  -8.0, 44.0,  50.0, -48.0),
        (22,   0.04,  -4.0, -4.0,   8.0,   6.0,  4.0,  36.0, -26.0),
        (29,  -0.06,   6.0,  4.0,   4.0,  -4.0,  8.0, -12.0,  12.0),
        (end,  0.00,   0.0,  0.0,   0.0,   0.0,  2.0,   0.0,   0.0),
    )
    for f, hz, hrx, srx, nrx, hdrx, jrx, fup, bup in frames:
        clear_pose(arm)
        pose_euler(arm, "Hips", rx=hrx, world_loc=(0.0, 0.0, hz))
        pose_euler(arm, "Spine_01", rx=srx)
        pose_euler(arm, "Spine_02", rx=srx)
        pose_euler(arm, "Spine_03", rx=srx * 0.5)
        pose_euler(arm, "Neck", rx=nrx)
        pose_euler(arm, "Head", rx=hdrx)
        pose_euler(arm, "Jaw", rx=jrx)
        pose_euler(arm, "Tail_01", rx=-15.0)
        for side in ("FL", "FR"):
            pose_euler(arm, f"{side}_Upper", rx=fup)
            pose_euler(arm, f"{side}_Lower", rx=-fup * 0.65)
        for side in ("BL", "BR"):
            pose_euler(arm, f"{side}_Upper", rx=bup)
            pose_euler(arm, f"{side}_Lower", rx=-bup * 0.65)
        key_all_bones(arm, f)


def anim_attack_bite(arm, end):
    # Fast lunge & snap bite
    frames = (
        (1,   0.00,  0.0,  0.0,  0.0,  4.0,   0.0),
        (6,  -0.06,  6.0, -8.0, -6.0, 38.0, -18.0),
        (12,  0.02, -8.0, 18.0, 10.0, 42.0,  28.0),
        (16,  0.00, -4.0, 12.0,  4.0,  2.0,  18.0),
        (end, 0.00,  0.0,  0.0,  0.0,  2.0,   0.0),
    )
    for f, hz, srx, nrx, hdrx, jrx, fup in frames:
        clear_pose(arm)
        pose_euler(arm, "Hips", world_loc=(0.0, 0.0, hz))
        pose_euler(arm, "Spine_02", rx=srx)
        pose_euler(arm, "Spine_03", rx=srx)
        pose_euler(arm, "Neck", rx=nrx)
        pose_euler(arm, "Head", rx=hdrx)
        pose_euler(arm, "Jaw", rx=jrx)
        for side in ("FL", "FR"):
            pose_euler(arm, f"{side}_Upper", rx=fup)
        key_all_bones(arm, f)


def anim_hit_react(arm, end):
    frames = (
        (1,   0.00,   0.0,   0.0,  0.0),
        (5,  -0.08, -14.0, -18.0, 18.0),
        (10, -0.04,  -8.0, -10.0,  8.0),
        (end, 0.00,   0.0,   0.0,  0.0),
    )
    for f, hz, srx, hdrx, jrx in frames:
        clear_pose(arm)
        pose_euler(arm, "Hips", rz=srx * 0.5, world_loc=(0.0, 0.0, hz))
        pose_euler(arm, "Spine_02", rx=srx, rz=-srx * 0.6)
        pose_euler(arm, "Neck", rx=srx * 0.7)
        pose_euler(arm, "Head", rx=hdrx, rz=srx * 0.8)
        pose_euler(arm, "Jaw", rx=jrx)
        key_all_bones(arm, f)


def anim_death(arm, end):
    # Stagger then drop straight down in WORLD Z onto side resting flush on ground (Z = 0)
    frames = (
        # f, worldDz, hipsRy, spRx, neckRx, legRoll
        (1,    0.00,   0.0,  0.0,   0.0,   0.0),
        (9,   -0.12,  18.0,  8.0, -12.0,  12.0),
        (20,  -0.36,  70.0, 14.0,  10.0,  36.0),
        (29,  -0.52,  88.0, 18.0,  18.0,  52.0),
        (end, -0.54,  90.0, 18.0,  20.0,  54.0),
    )
    for f, hz, hry, srx, nrx, lroll in frames:
        clear_pose(arm)
        pose_euler(arm, "Hips", ry=hry, world_loc=(0.0, 0.0, hz))
        pose_euler(arm, "Spine_01", rx=srx * 0.4)
        pose_euler(arm, "Spine_02", rx=srx * 0.4)
        pose_euler(arm, "Neck", rx=nrx)
        pose_euler(arm, "Head", rx=nrx * 0.5, ry=14.0 * (lroll / 54.0))
        pose_euler(arm, "Jaw", rx=16.0 * (lroll / 54.0))
        pose_euler(arm, "Tail_01", rx=14.0 * (lroll / 54.0))
        for side in ("FL", "FR"):
            pose_euler(arm, f"{side}_Upper", rx=lroll * 0.55, ry=lroll * 0.35)
            pose_euler(arm, f"{side}_Lower", rx=-lroll * 0.5)
        for side in ("BL", "BR"):
            pose_euler(arm, f"{side}_Upper", rx=lroll * 0.45, ry=lroll * 0.35)
            pose_euler(arm, f"{side}_Lower", rx=-lroll * 0.45)
        key_all_bones(arm, f)


def main():
    reset_scene()
    wolf = import_and_normalize_wolf()
    arm = build_wolf_armature(wolf)

    clips = [
        ("Idle",        60, anim_idle),
        ("Walk",        36, anim_walk),
        ("Run",         20, anim_run),
        ("Jump_Bite",   36, anim_jump_bite),
        ("Attack_Bite", 24, anim_attack_bite),
        ("Hit_React",   16, anim_hit_react),
        ("Death",       36, anim_death),
    ]
    for cname, fend, fn in clips:
        build_action_clip(arm, cname, fend, fn)
        print(f"Authored Wolf NLA clip: {cname:14s} (frames=1..{fend} @ 30fps)")

    BLEND_OUT.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))
    print(f"Saved source blend: {BLEND_OUT} ({BLEND_OUT.stat().st_size} bytes)")

    WOLF_OUT_FBX.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    wolf.select_set(True)
    bpy.context.view_layer.objects.active = arm

    bpy.ops.export_scene.fbx(
        filepath=str(WOLF_OUT_FBX),
        use_selection=True,
        object_types={"ARMATURE", "MESH"},
        global_scale=1.0,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        bake_anim=True,
        bake_anim_use_all_actions=False,
        bake_anim_use_nla_strips=True,
        bake_anim_force_startend_keying=True,
        bake_space_transform=False,
    )
    print(f"Exported Wolf_Animated.fbx ({WOLF_OUT_FBX.stat().st_size} bytes) with {len(arm.animation_data.nla_tracks)} NLA tracks.")


if __name__ == "__main__":
    main()
