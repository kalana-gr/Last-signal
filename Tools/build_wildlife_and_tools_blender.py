"""
Build Phase 6.5 props & articulated wildlife for Kora Atoll ("LAST SIGNAL")
in Blender headless, save BlenderFiles/KoraAtoll_WildlifeAndTools.blend,
and export FBXs into Assets/_Project/Models/Props/ and Assets/_Project/Models/Wildlife/.

Conventions:
- 1 Blender unit = 1 meter
- FBX export: Scale 1.0, FBX_SCALE_ALL, -Z Forward, Y Up, bake_space_transform=False
  (Under this mapping Blender (bx, by, bz) -> Unity (-bx, bz, -by), so Blender -Y is Unity +Z)
"""

import math
from pathlib import Path
import bpy
import bmesh
from mathutils import Vector, Matrix


REPO_ROOT = Path(r"c:\Users\MSI\Documents\Antigravity\unity game")
BLEND_OUT = REPO_ROOT / "BlenderFiles" / "KoraAtoll_WildlifeAndTools.blend"
PROPS_DIR = REPO_ROOT / "Assets" / "_Project" / "Models" / "Props"
WILD_DIR = REPO_ROOT / "Assets" / "_Project" / "Models" / "Wildlife"

MAT_DEFS = {
    "Mat_Tool_FlashlightBody": (0.14, 0.16, 0.18, 1.0),
    "Mat_Tool_FlashlightLens": (1.00, 0.94, 0.80, 1.0),
    "Mat_Weapon_KnifeGrip": (0.20, 0.16, 0.11, 1.0),
    "Mat_Weapon_KnifeBlade": (0.72, 0.75, 0.79, 1.0),
    "Mat_Prop_Coconut": (0.34, 0.21, 0.11, 1.0),
    "Mat_Prop_WildMeat": (0.58, 0.22, 0.18, 1.0),
    "Mat_Wildlife_RabbitFur": (0.48, 0.36, 0.24, 1.0),
    "Mat_Wildlife_RabbitBelly": (0.82, 0.77, 0.68, 1.0),
    "Mat_Wildlife_BirdTeal": (0.12, 0.56, 0.54, 1.0),
    "Mat_Wildlife_BirdChest": (0.88, 0.54, 0.18, 1.0),
    "Mat_Wildlife_Beak": (0.86, 0.68, 0.16, 1.0),
    "Mat_Wildlife_EyeDark": (0.04, 0.04, 0.05, 1.0),
}


def reset_scene():
    scene = bpy.context.scene
    for col in list(scene.collection.children):
        scene.collection.children.unlink(col)
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for col in list(bpy.data.collections):
        bpy.data.collections.remove(col)
    for mesh in list(bpy.data.meshes):
        bpy.data.meshes.remove(mesh)
    for mat in list(bpy.data.materials):
        bpy.data.materials.remove(mat)
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def ensure_materials():
    mats = {}
    for name, rgba in MAT_DEFS.items():
        mat = bpy.data.materials.new(name=name)
        bsdf = mat.node_tree.nodes.get("Principled BSDF") if mat.node_tree else None
        if bsdf:
            bsdf.inputs["Base Color"].default_value = rgba
            if "Blade" in name or "FlashlightBody" in name:
                bsdf.inputs["Metallic"].default_value = 0.82
                bsdf.inputs["Roughness"].default_value = 0.35
            elif "Lens" in name:
                bsdf.inputs["Emission Color"].default_value = rgba
                bsdf.inputs["Emission Strength"].default_value = 2.5
                bsdf.inputs["Roughness"].default_value = 0.15
            else:
                bsdf.inputs["Roughness"].default_value = 0.78
        mats[name] = mat
    return mats


def make_collection(name: str):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def link_obj(obj, col, parent=None):
    col.objects.link(obj)
    if parent is not None:
        obj.parent = parent


def create_empty(name: str, col, loc=(0.0, 0.0, 0.0), parent=None):
    emp = bpy.data.objects.new(name, None)
    emp.location = Vector(loc)
    link_obj(emp, col, parent)
    return emp


def apply_box_uv(bm: bmesh.types.BMesh, scale: float = 2.5):
    uv_layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x * scale, co.y * scale
            elif ax >= ay and ax >= az:
                u, v = co.y * scale, co.z * scale
            else:
                u, v = co.x * scale, co.z * scale
            loop[uv_layer].uv = (u, v)


def finalize_bm(bm: bmesh.types.BMesh, name: str, col, mat, pivot=(0.0, 0.0, 0.0), rot_euler=(0.0, 0.0, 0.0), parent=None, uv_scale=2.5):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=uv_scale)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mat)
    obj.location = Vector(pivot)
    if any(abs(a) > 1e-5 for a in rot_euler):
        obj.rotation_euler = rot_euler
    link_obj(obj, col, parent)
    return obj


def add_ellipsoid(bm: bmesh.types.BMesh, center, radii, u_segs=14, v_segs=10, mat_index=0, distort_fn=None):
    cx, cy, cz = center
    rx, ry, rz = radii
    # Use icosphere or grid sphere
    res = bmesh.ops.create_uvsphere(bm, u_segments=u_segs, v_segments=v_segs, radius=1.0)
    verts = res["verts"]
    for v in verts:
        p = v.co.copy()
        if distort_fn is not None:
            p = distort_fn(p)
        v.co = Vector((cx + p.x * rx, cy + p.y * ry, cz + p.z * rz))
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_index
    return verts


# ==============================================================================
# 1. TOOL_FLASHLIGHT.FBX (barrel points Blender -Y == Unity +Z, pivot at grip)
# ==============================================================================
def build_flashlight(mats):
    col = make_collection("01_Tool_Flashlight")

    bm = bmesh.new()
    # Main grip cylinder along Blender Y (rotated 90 deg around X -> cylinder height along Y)
    body_verts = bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=16, radius1=0.022, radius2=0.022, depth=0.17
    )["verts"]
    bmesh.ops.rotate(bm, verts=body_verts, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90.0), 3, "X"))
    bmesh.ops.translate(bm, verts=body_verts, vec=(0.0, 0.01, 0.0))

    # Knurled grip collar + tail cap
    for y_ring, r_ring, d_ring in ((0.095, 0.025, 0.024), (-0.068, 0.027, 0.018), (-0.115, 0.036, 0.065)):
        rv = bmesh.ops.create_cone(
            bm, cap_ends=True, cap_tris=False, segments=16,
            radius1=(0.026 if y_ring < -0.10 else r_ring),
            radius2=r_ring,
            depth=d_ring,
        )["verts"]
        bmesh.ops.rotate(bm, verts=rv, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90.0), 3, "X"))
        bmesh.ops.translate(bm, verts=rv, vec=(0.0, y_ring, 0.0))

    # Tactical power switch button on top (+Z)
    sw = bmesh.ops.create_cube(bm, size=1.0)["verts"]
    bmesh.ops.scale(bm, vec=(0.014, 0.024, 0.012), verts=sw)
    bmesh.ops.translate(bm, verts=sw, vec=(0.0, -0.055, 0.025))

    finalize_bm(bm, "Flashlight_Body", col, mats["Mat_Tool_FlashlightBody"], uv_scale=4.0)

    # Glowing glass lens disc at barrel front (Blender Y = -0.145 -> Unity Z = +0.145)
    bm_lens = bmesh.new()
    lv = bmesh.ops.create_cone(bm_lens, cap_ends=True, cap_tris=False, segments=16, radius1=0.031, radius2=0.031, depth=0.008)["verts"]
    bmesh.ops.rotate(bm_lens, verts=lv, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90.0), 3, "X"))
    bmesh.ops.translate(bm_lens, verts=lv, vec=(0.0, -0.146, 0.0))
    finalize_bm(bm_lens, "Flashlight_Lens", col, mats["Mat_Tool_FlashlightLens"], uv_scale=4.0)

    create_empty("Torch_LensTip", col, loc=(0.0, -0.16, 0.0))


# ==============================================================================
# 2. WEAPON_SURVIVALKNIFE.FBX (blade points Blender -Y == Unity +Z)
# ==============================================================================
def build_survival_knife(mats):
    col = make_collection("02_Weapon_SurvivalKnife")

    bm_grip = bmesh.new()
    # Wrapped cylindrical grip (Y from -0.05 to +0.075)
    gv = bmesh.ops.create_cone(bm_grip, cap_ends=True, cap_tris=False, segments=12, radius1=0.017, radius2=0.019, depth=0.125)["verts"]
    bmesh.ops.rotate(bm_grip, verts=gv, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90.0), 3, "X"))
    bmesh.ops.translate(bm_grip, verts=gv, vec=(0.0, 0.015, 0.0))

    # Pommel cap & crossguard
    pv = bmesh.ops.create_cube(bm_grip, size=1.0)["verts"]
    bmesh.ops.scale(bm_grip, vec=(0.028, 0.018, 0.040), verts=pv)
    bmesh.ops.translate(bm_grip, verts=pv, vec=(0.0, 0.080, 0.0))

    cv = bmesh.ops.create_cube(bm_grip, size=1.0)["verts"]
    bmesh.ops.scale(bm_grip, vec=(0.026, 0.014, 0.078), verts=cv)
    bmesh.ops.translate(bm_grip, verts=cv, vec=(0.0, -0.052, 0.0))
    bmesh.ops.bevel(bm_grip, geom=list(bm_grip.edges), offset=0.0025, segments=1, affect="EDGES", clamp_overlap=True)
    finalize_bm(bm_grip, "Knife_Grip", col, mats["Mat_Weapon_KnifeGrip"], uv_scale=5.0)

    # Clip-point beveled steel blade extending from -0.058 to -0.255 along Blender -Y
    bm_blade = bmesh.new()
    # Spine + edge profile verts (x = thickness, y = forward, z = blade width)
    p = [
        bm_blade.verts.new((-0.004, -0.058, -0.016)),
        bm_blade.verts.new(( 0.004, -0.058, -0.016)),
        bm_blade.verts.new(( 0.004, -0.058,  0.018)),
        bm_blade.verts.new((-0.004, -0.058,  0.018)),
        bm_blade.verts.new((-0.003, -0.195, -0.014)),
        bm_blade.verts.new(( 0.003, -0.195, -0.014)),
        bm_blade.verts.new(( 0.003, -0.195,  0.016)),
        bm_blade.verts.new((-0.003, -0.195,  0.016)),
        bm_blade.verts.new(( 0.000, -0.258,  0.004)),
    ]
    bm_blade.faces.new((p[0], p[1], p[2], p[3]))
    bm_blade.faces.new((p[0], p[4], p[5], p[1]))
    bm_blade.faces.new((p[1], p[5], p[6], p[2]))
    bm_blade.faces.new((p[2], p[6], p[7], p[3]))
    bm_blade.faces.new((p[3], p[7], p[4], p[0]))
    bm_blade.faces.new((p[4], p[8], p[5]))
    bm_blade.faces.new((p[5], p[8], p[6]))
    bm_blade.faces.new((p[6], p[8], p[7]))
    bm_blade.faces.new((p[7], p[8], p[4]))
    finalize_bm(bm_blade, "Knife_Blade", col, mats["Mat_Weapon_KnifeBlade"], uv_scale=4.0)


# ==============================================================================
# 3. PROP_COCONUT.FBX (0.22m oval brown coconut, bottom Z = 0)
# ==============================================================================
def build_coconut(mats):
    col = make_collection("03_Prop_Coconut")
    bm = bmesh.new()

    def ridge(p: Vector) -> Vector:
        ang = math.atan2(p.y, p.x)
        rib = 1.0 + 0.06 * math.cos(ang * 3.0) + 0.025 * math.sin(p.z * 8.0)
        return Vector((p.x * rib, p.y * rib, p.z))

    add_ellipsoid(bm, (0.0, 0.0, 0.11), (0.095, 0.092, 0.11), u_segs=14, v_segs=10, distort_fn=ridge)
    finalize_bm(bm, "Coconut_Mesh", col, mats["Mat_Prop_Coconut"], uv_scale=3.0)


# ==============================================================================
# 4. PROP_WILDMEAT.FBX (0.32m wild game meat cut, bottom Z = 0)
# ==============================================================================
def build_wild_meat(mats):
    col = make_collection("04_Prop_WildMeat")
    bm = bmesh.new()
    add_ellipsoid(bm, (0.0, 0.0, 0.068), (0.105, 0.160, 0.068), u_segs=14, v_segs=10)
    # Bone end protruding slightly
    bv = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=8, radius1=0.018, radius2=0.022, depth=0.08)["verts"]
    bmesh.ops.rotate(bm, verts=bv, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90.0), 3, "X"))
    bmesh.ops.translate(bm, verts=bv, vec=(0.0, -0.155, 0.068))
    finalize_bm(bm, "WildMeat_Mesh", col, mats["Mat_Prop_WildMeat"], uv_scale=3.0)


# ==============================================================================
# 5. WILDLIFE_JUNGLERABBIT.FBX (~900 tris, 0.42m long, bottom Z = 0)
# ==============================================================================
def build_jungle_rabbit(mats):
    col = make_collection("05_Wildlife_JungleRabbit")

    # Body (centered at 0, +0.02, 0.145)
    bm_body = bmesh.new()
    add_ellipsoid(bm_body, (0.0, 0.02, 0.145), (0.105, 0.165, 0.095), u_segs=14, v_segs=10, mat_index=0)
    add_ellipsoid(bm_body, (0.0, 0.02, 0.095), (0.082, 0.132, 0.048), u_segs=10, v_segs=8, mat_index=1)
    bmesh.ops.recalc_face_normals(bm_body, faces=bm_body.faces)
    apply_box_uv(bm_body, scale=3.0)
    m_body = bpy.data.meshes.new("Rabbit_Body")
    bm_body.to_mesh(m_body)
    bm_body.free()
    body_obj = bpy.data.objects.new("Rabbit_Body", m_body)
    body_obj.data.materials.append(mats["Mat_Wildlife_RabbitFur"])
    body_obj.data.materials.append(mats["Mat_Wildlife_RabbitBelly"])
    link_obj(body_obj, col)

    # Tail (cotton puff)
    bm_tail = bmesh.new()
    add_ellipsoid(bm_tail, (0.0, 0.035, 0.0), (0.042, 0.048, 0.042), u_segs=10, v_segs=8)
    finalize_bm(bm_tail, "Rabbit_Tail", col, mats["Mat_Wildlife_RabbitBelly"], pivot=(0.0, 0.175, 0.145))

    # Head + Nose + Eyes pivoted at neck (0, -0.125, 0.20)
    bm_head = bmesh.new()
    add_ellipsoid(bm_head, (0.0, -0.055, 0.025), (0.068, 0.082, 0.062), u_segs=12, v_segs=8, mat_index=0)
    add_ellipsoid(bm_head, (0.0, -0.130, 0.012), (0.022, 0.018, 0.016), u_segs=8, v_segs=6, mat_index=1)
    for sx in (-0.052, 0.052):
        add_ellipsoid(bm_head, (sx, -0.075, 0.042), (0.014, 0.014, 0.014), u_segs=8, v_segs=6, mat_index=2)
    bmesh.ops.recalc_face_normals(bm_head, faces=bm_head.faces)
    apply_box_uv(bm_head, scale=3.0)
    m_head = bpy.data.meshes.new("Rabbit_Head")
    bm_head.to_mesh(m_head)
    bm_head.free()
    head_obj = bpy.data.objects.new("Rabbit_Head", m_head)
    head_obj.data.materials.append(mats["Mat_Wildlife_RabbitFur"])
    head_obj.data.materials.append(mats["Mat_Wildlife_RabbitBelly"])
    head_obj.data.materials.append(mats["Mat_Wildlife_EyeDark"])
    head_obj.location = Vector((0.0, -0.125, 0.20))
    link_obj(head_obj, col)

    # Tall Ears L/R pivoted on Head
    for name, sx, yaw in (("Rabbit_EarL", 0.036, -0.14), ("Rabbit_EarR", -0.036, 0.14)):
        bm_ear = bmesh.new()
        add_ellipsoid(bm_ear, (0.0, 0.0, 0.072), (0.022, 0.016, 0.078), u_segs=10, v_segs=8)
        finalize_bm(bm_ear, name, col, mats["Mat_Wildlife_RabbitFur"], pivot=(sx, -0.025, 0.075), rot_euler=(math.radians(-16.0), yaw, 0.0), parent=head_obj)

    # 4 Articulated Legs touching Z = 0
    leg_specs = [
        ("Rabbit_LegFL", ( 0.058, -0.085, 0.11), (0.024, 0.026, 0.058), (0.0, -0.01, -0.055)),
        ("Rabbit_LegFR", (-0.058, -0.085, 0.11), (0.024, 0.026, 0.058), (0.0, -0.01, -0.055)),
        ("Rabbit_LegBL", ( 0.072,  0.105, 0.115), (0.034, 0.062, 0.060), (0.0, -0.02, -0.058)),
        ("Rabbit_LegBR", (-0.072,  0.105, 0.115), (0.034, 0.062, 0.060), (0.0, -0.02, -0.058)),
    ]
    for lname, piv, rad, off in leg_specs:
        bm_l = bmesh.new()
        add_ellipsoid(bm_l, off, rad, u_segs=10, v_segs=8)
        if "B" in lname:
            add_ellipsoid(bm_l, (0.0, -0.055, -0.095), (0.026, 0.055, 0.020), u_segs=8, v_segs=6)
        finalize_bm(bm_l, lname, col, mats["Mat_Wildlife_RabbitFur"], pivot=piv)


# ==============================================================================
# 6. WILDLIFE_TROPICALBIRD.FBX (~850 tris, 0.38m body, bottom Z = 0)
# ==============================================================================
def build_tropical_bird(mats):
    col = make_collection("06_Wildlife_TropicalBird")

    # Body + Chest
    bm_body = bmesh.new()
    add_ellipsoid(bm_body, (0.0, 0.01, 0.155), (0.072, 0.125, 0.068), u_segs=14, v_segs=10, mat_index=0)
    add_ellipsoid(bm_body, (0.0, -0.035, 0.128), (0.058, 0.082, 0.048), u_segs=12, v_segs=8, mat_index=1)
    bmesh.ops.recalc_face_normals(bm_body, faces=bm_body.faces)
    apply_box_uv(bm_body, scale=3.0)
    m_body = bpy.data.meshes.new("Bird_Body")
    bm_body.to_mesh(m_body)
    bm_body.free()
    body_obj = bpy.data.objects.new("Bird_Body", m_body)
    body_obj.data.materials.append(mats["Mat_Wildlife_BirdTeal"])
    body_obj.data.materials.append(mats["Mat_Wildlife_BirdChest"])
    link_obj(body_obj, col)

    # Head + Cone Beak + Eyes
    bm_head = bmesh.new()
    add_ellipsoid(bm_head, (0.0, -0.028, 0.032), (0.046, 0.052, 0.044), u_segs=12, v_segs=8, mat_index=0)
    bv = bmesh.ops.create_cone(bm_head, cap_ends=True, cap_tris=False, segments=8, radius1=0.018, radius2=0.002, depth=0.065)["verts"]
    bmesh.ops.rotate(bm_head, verts=bv, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(-90.0), 3, "X"))
    bmesh.ops.translate(bm_head, verts=bv, vec=(0.0, -0.088, 0.028))
    for f in bm_head.faces:
        if all(v in bv for v in f.verts):
            f.material_index = 1
    for sx in (-0.036, 0.036):
        add_ellipsoid(bm_head, (sx, -0.050, 0.042), (0.011, 0.011, 0.011), u_segs=8, v_segs=6, mat_index=2)
    bmesh.ops.recalc_face_normals(bm_head, faces=bm_head.faces)
    apply_box_uv(bm_head, scale=3.0)
    m_head = bpy.data.meshes.new("Bird_Head")
    bm_head.to_mesh(m_head)
    bm_head.free()
    head_obj = bpy.data.objects.new("Bird_Head", m_head)
    head_obj.data.materials.append(mats["Mat_Wildlife_BirdTeal"])
    head_obj.data.materials.append(mats["Mat_Wildlife_Beak"])
    head_obj.data.materials.append(mats["Mat_Wildlife_EyeDark"])
    head_obj.location = Vector((0.0, -0.095, 0.195))
    link_obj(head_obj, col)

    # Wings L/R (hinged at shoulders for flapping animation!)
    for name, sx, sign in (("Bird_WingL", 0.068, 1.0), ("Bird_WingR", -0.068, -1.0)):
        bm_w = bmesh.new()
        add_ellipsoid(bm_w, (sign * 0.085, 0.035, 0.0), (0.095, 0.058, 0.014), u_segs=10, v_segs=8)
        finalize_bm(bm_w, name, col, mats["Mat_Wildlife_BirdTeal"], pivot=(sx, -0.01, 0.175))

    # Tail feathers
    bm_t = bmesh.new()
    tv = bmesh.ops.create_cube(bm_t, size=1.0)["verts"]
    bmesh.ops.scale(bm_t, vec=(0.068, 0.145, 0.014), verts=tv)
    bmesh.ops.translate(bm_t, verts=tv, vec=(0.0, 0.072, 0.008))
    bmesh.ops.bevel(bm_t, geom=list(bm_t.edges), offset=0.004, segments=1, affect="EDGES", clamp_overlap=True)
    finalize_bm(bm_t, "Bird_Tail", col, mats["Mat_Wildlife_BirdChest"], pivot=(0.0, 0.125, 0.155), rot_euler=(math.radians(14.0), 0.0, 0.0))

    # Slender Legs grounded to Z = 0
    bm_legs = bmesh.new()
    for sx in (-0.028, 0.028):
        lv = bmesh.ops.create_cone(bm_legs, cap_ends=True, cap_tris=False, segments=8, radius1=0.007, radius2=0.009, depth=0.105)["verts"]
        bmesh.ops.translate(bm_legs, verts=lv, vec=(sx, 0.0, 0.0525))
        fv = bmesh.ops.create_cube(bm_legs, size=1.0)["verts"]
        bmesh.ops.scale(bm_legs, vec=(0.024, 0.044, 0.008), verts=fv)
        bmesh.ops.translate(bm_legs, verts=fv, vec=(sx, -0.014, 0.004))
    finalize_bm(bm_legs, "Bird_Legs", col, mats["Mat_Wildlife_Beak"], pivot=(0.0, 0.0, 0.0))


def export_collection_fbx(col_name: str, out_fbx: Path):
    out_fbx.parent.mkdir(parents=True, exist_ok=True)
    col = bpy.data.collections[col_name]
    bpy.ops.object.select_all(action="DESELECT")

    mesh_objs = 0
    total_tris = 0
    for obj in col.all_objects:
        obj.select_set(True)
        if obj.type == "MESH":
            mesh_objs += 1
            total_tris += sum(max(0, len(p.vertices) - 2) for p in obj.data.polygons)

    bpy.ops.export_scene.fbx(
        filepath=str(out_fbx),
        use_selection=True,
        object_types={"MESH", "EMPTY"},
        global_scale=1.0,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        use_mesh_modifiers=True,
        mesh_smooth_type="OFF",
        bake_space_transform=False,
    )
    print(f"Exported {col_name:28s} -> {out_fbx.name:30s} | Meshes={mesh_objs:2d}, Tris={total_tris:4d}, Size={out_fbx.stat().st_size:6d} bytes")


def main():
    reset_scene()
    mats = ensure_materials()

    build_flashlight(mats)
    build_survival_knife(mats)
    build_coconut(mats)
    build_wild_meat(mats)
    build_jungle_rabbit(mats)
    build_tropical_bird(mats)

    BLEND_OUT.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))
    print(f"Saved blend file: {BLEND_OUT} ({BLEND_OUT.stat().st_size} bytes)")

    exports = [
        ("01_Tool_Flashlight",       PROPS_DIR / "Tool_Flashlight.fbx"),
        ("02_Weapon_SurvivalKnife",  PROPS_DIR / "Weapon_SurvivalKnife.fbx"),
        ("03_Prop_Coconut",          PROPS_DIR / "Prop_Coconut.fbx"),
        ("04_Prop_WildMeat",         PROPS_DIR / "Prop_WildMeat.fbx"),
        ("05_Wildlife_JungleRabbit", WILD_DIR / "Wildlife_JungleRabbit.fbx"),
        ("06_Wildlife_TropicalBird", WILD_DIR / "Wildlife_TropicalBird.fbx"),
    ]
    for cname, fpath in exports:
        export_collection_fbx(cname, fpath)

    print("ALL 6 PHASE 6.5 PROPS & WILDLIFE ASSETS BUILT AND EXPORTED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
