"""
Build Phase 7 firearm hand props & thrown boss debris for Kora Atoll ("LAST SIGNAL")
in Blender headless, save BlenderFiles/KoraAtoll_Combat.blend,
and export FBXs into Assets/_Project/Models/Props/.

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
BLEND_OUT = REPO_ROOT / "BlenderFiles" / "KoraAtoll_Combat.blend"
PROPS_DIR = REPO_ROOT / "Assets" / "_Project" / "Models" / "Props"

MAT_DEFS = {
    "Mat_Weapon_Gunmetal":  (0.16, 0.17, 0.19, 1.0, 0.85, 0.34),
    "Mat_Weapon_Polymer":   (0.08, 0.08, 0.09, 1.0, 0.05, 0.58),
    "Mat_Weapon_RifleWood": (0.29, 0.15, 0.07, 1.0, 0.00, 0.42),
    "Mat_Weapon_ScopeLens": (0.05, 0.12, 0.16, 1.0, 0.15, 0.12),
    "Mat_Prop_LabDebris":   (0.32, 0.34, 0.33, 1.0, 0.15, 0.82),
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
    for name, (r, g, b, a, met, rough) in MAT_DEFS.items():
        mat = bpy.data.materials.new(name=name)
        bsdf = mat.node_tree.nodes.get("Principled BSDF") if mat.node_tree else None
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (r, g, b, a)
            bsdf.inputs["Metallic"].default_value = met
            bsdf.inputs["Roughness"].default_value = rough
        mats[name] = mat
    return mats


def make_collection(name: str):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def apply_box_uv(bm: bmesh.types.BMesh, scale: float = 3.0):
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


def finalize_bm(bm: bmesh.types.BMesh, name: str, col, mat, pivot=(0.0, 0.0, 0.0), rot_euler=(0.0, 0.0, 0.0), uv_scale=4.0):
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
    col.objects.link(obj)
    return obj


def add_box(bm: bmesh.types.BMesh, center, size, rot_x_deg=0.0, bevel=0.0):
    v = bmesh.ops.create_cube(bm, size=1.0)["verts"]
    bmesh.ops.scale(bm, vec=size, verts=v)
    if abs(rot_x_deg) > 1e-4:
        bmesh.ops.rotate(bm, verts=v, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(rot_x_deg), 3, "X"))
    bmesh.ops.translate(bm, verts=v, vec=center)
    if bevel > 0.0:
        edges = list({e for vt in v for e in vt.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=1, affect="EDGES", clamp_overlap=True)
    return v


def add_cyl_y(bm: bmesh.types.BMesh, center, radius, length, segs=14, radius2=None):
    r2 = radius if radius2 is None else radius2
    v = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=radius, radius2=r2, depth=length)["verts"]
    bmesh.ops.rotate(bm, verts=v, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90.0), 3, "X"))
    bmesh.ops.translate(bm, verts=v, vec=center)
    return v


def create_empty(name: str, col, loc=(0.0, 0.0, 0.0)):
    emp = bpy.data.objects.new(name, None)
    emp.location = Vector(loc)
    col.objects.link(emp)
    return emp


# ==============================================================================
# 1. WEAPON_PISTOL9MM.FBX (0.22m long, grip at (0,0,0), barrel points Blender -Y == Unity +Z)
# ==============================================================================
def build_pistol_9mm(mats):
    col = make_collection("01_Weapon_Pistol9mm")

    # Polymer grip, lower frame & trigger guard (~0.24m crisp visible service pistol)
    bm_poly = bmesh.new()
    # Grip angled 15 deg backward (+Y down to +Z) centered near hand palm
    add_box(bm_poly, (0.0, 0.010, 0.012), (0.036, 0.050, 0.120), rot_x_deg=-15.0, bevel=0.003)
    # Magazine baseplate
    add_box(bm_poly, (0.0, 0.026, -0.048), (0.039, 0.056, 0.014), rot_x_deg=-15.0, bevel=0.002)
    # Lower dust-cover rail frame
    add_box(bm_poly, (0.0, -0.082, 0.072), (0.034, 0.195, 0.024), bevel=0.0025)
    # Trigger guard (front, bottom, trigger)
    add_box(bm_poly, (0.0, -0.082, 0.046), (0.014, 0.008, 0.038), rot_x_deg=12.0, bevel=0.001)
    add_box(bm_poly, (0.0, -0.052, 0.031), (0.014, 0.064, 0.008), bevel=0.001)
    finalize_bm(bm_poly, "Pistol_Frame", col, mats["Mat_Weapon_Polymer"], uv_scale=6.0)

    # Gunmetal slide, barrel, sights & trigger
    bm_metal = bmesh.new()
    # Slide (~0.235m total pistol length)
    add_box(bm_metal, (0.0, -0.078, 0.100), (0.036, 0.235, 0.035), bevel=0.003)
    # Exposed barrel tip
    add_cyl_y(bm_metal, (0.0, -0.198, 0.098), 0.010, 0.026, segs=12)
    # Front & rear iron sights
    add_box(bm_metal, (0.0, -0.182, 0.121), (0.007, 0.014, 0.010), bevel=0.001)
    add_box(bm_metal, (-0.011, 0.026, 0.121), (0.007, 0.012, 0.010), bevel=0.001)
    add_box(bm_metal, ( 0.011, 0.026, 0.121), (0.007, 0.012, 0.010), bevel=0.001)
    # Trigger
    add_box(bm_metal, (0.0, -0.052, 0.050), (0.007, 0.010, 0.025), rot_x_deg=-22.0, bevel=0.001)
    finalize_bm(bm_metal, "Pistol_Slide", col, mats["Mat_Weapon_Gunmetal"], uv_scale=6.0)

    create_empty("MuzzlePoint", col, loc=(0.0, -0.205, 0.098))


# ==============================================================================
# 2. WEAPON_HUNTINGRIFLE.FBX (~1.05m long, grip at (0,0,0), barrel points Blender -Y)
# ==============================================================================
def build_hunting_rifle(mats):
    col = make_collection("02_Weapon_HuntingRifle")

    # Walnut stock & forend
    bm_wood = bmesh.new()
    # Buttstock extending +Y behind hand
    add_box(bm_wood, (0.0, 0.180, 0.018), (0.042, 0.240, 0.116), rot_x_deg=6.0, bevel=0.004)
    # Pistol-style stock wrist / grip at (0,0,0)
    add_box(bm_wood, (0.0, 0.016, 0.012), (0.040, 0.072, 0.092), rot_x_deg=-26.0, bevel=0.004)
    # Receiver bed & slender forend extending forward (-Y)
    add_box(bm_wood, (0.0, -0.210, 0.048), (0.044, 0.415, 0.054), bevel=0.004)
    finalize_bm(bm_wood, "Rifle_WoodStock", col, mats["Mat_Weapon_RifleWood"], uv_scale=3.0)

    # Gunmetal receiver, long tapered barrel, bolt handle, trigger guard, scope body
    bm_metal = bmesh.new()
    # Cylindrical action receiver
    add_cyl_y(bm_metal, (0.0, -0.105, 0.086), 0.024, 0.220, segs=14)
    # Long tapered barrel (-Y from -0.215 to -0.735 -> ~1.05m total rifle length)
    add_cyl_y(bm_metal, (0.0, -0.475, 0.088), 0.015, 0.520, segs=12, radius2=0.012)
    # Front sight blade
    add_box(bm_metal, (0.0, -0.715, 0.108), (0.006, 0.016, 0.018), bevel=0.001)
    # Bolt handle sticking right
    add_box(bm_metal, (-0.038, -0.055, 0.084), (0.044, 0.013, 0.013), bevel=0.002)
    # Trigger guard + trigger
    add_box(bm_metal, (0.0, -0.058, 0.018), (0.016, 0.066, 0.007), bevel=0.001)
    add_box(bm_metal, (0.0, -0.088, 0.034), (0.016, 0.008, 0.030), bevel=0.001)
    add_box(bm_metal, (0.0, -0.056, 0.038), (0.007, 0.009, 0.026), rot_x_deg=-20.0, bevel=0.001)
    # Scope mounts
    add_box(bm_metal, (0.0, -0.062, 0.118), (0.024, 0.024, 0.030), bevel=0.002)
    add_box(bm_metal, (0.0, -0.172, 0.118), (0.024, 0.024, 0.030), bevel=0.002)
    # Scope main tube + ocular bell + objective bell
    add_cyl_y(bm_metal, (0.0, -0.118, 0.140), 0.018, 0.250, segs=14)
    add_cyl_y(bm_metal, (0.0, -0.258, 0.140), 0.027, 0.062, segs=14)
    add_cyl_y(bm_metal, (0.0,  0.014, 0.140), 0.023, 0.048, segs=14)
    finalize_bm(bm_metal, "Rifle_MetalAndScope", col, mats["Mat_Weapon_Gunmetal"], uv_scale=4.0)

    # Scope tinted lenses
    bm_lens = bmesh.new()
    add_cyl_y(bm_lens, (0.0, -0.289, 0.140), 0.022, 0.006, segs=12)
    add_cyl_y(bm_lens, (0.0,  0.038, 0.140), 0.019, 0.006, segs=12)
    finalize_bm(bm_lens, "Rifle_ScopeLenses", col, mats["Mat_Weapon_ScopeLens"], uv_scale=4.0)

    create_empty("MuzzlePoint", col, loc=(0.0, -0.740, 0.088))


# ==============================================================================
# 3. PROP_LABDEBRISCHUNK.FBX (~0.42m faceted concrete chunk for Subject Zero)
# ==============================================================================
def build_lab_debris_chunk(mats):
    col = make_collection("03_Prop_LabDebrisChunk")
    bm = bmesh.new()
    verts = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.22)["verts"]
    for i, v in enumerate(verts):
        p = v.co.copy()
        n = 1.0 + 0.22 * math.sin(p.x * 13.0 + p.y * 9.0) + 0.16 * math.cos(p.z * 11.0 - p.x * 7.0)
        v.co = Vector((p.x * n * 1.15, p.y * n * 0.92, p.z * n * 0.85))
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.006, segments=1, affect="EDGES", clamp_overlap=True)
    finalize_bm(bm, "LabDebris_Chunk", col, mats["Mat_Prop_LabDebris"], uv_scale=3.0)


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
    print(f"Exported {col_name:24s} -> {out_fbx.name:28s} | Meshes={mesh_objs:2d}, Tris={total_tris:4d}, Size={out_fbx.stat().st_size:6d} bytes")


def main():
    reset_scene()
    mats = ensure_materials()

    build_pistol_9mm(mats)
    build_hunting_rifle(mats)
    build_lab_debris_chunk(mats)

    BLEND_OUT.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))
    print(f"Saved blend file: {BLEND_OUT} ({BLEND_OUT.stat().st_size} bytes)")

    exports = [
        ("01_Weapon_Pistol9mm",    PROPS_DIR / "Weapon_Pistol9mm.fbx"),
        ("02_Weapon_HuntingRifle", PROPS_DIR / "Weapon_HuntingRifle.fbx"),
        ("03_Prop_LabDebrisChunk", PROPS_DIR / "Prop_LabDebrisChunk.fbx"),
    ]
    for cname, fpath in exports:
        export_collection_fbx(cname, fpath)

    print("ALL PHASE 7 FIREARM & DEBRIS PROPS BUILT AND EXPORTED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
