"""
Build all 5 remaining walkable story landmarks for Kora Atoll ("LAST SIGNAL")
in Blender, save BlenderFiles/KoraAtoll_Landmarks.blend, and export FBXs into
Assets/_Project/Models/Landmarks/.

Conventions:
- 1 Blender unit = 1 meter
- Z = 0 at bottom-center
- FBX export: Scale 1.0, FBX_SCALE_ALL, -Z Forward, Y Up, bake_space_transform=False
"""

import math
import random
from pathlib import Path
import bpy
import bmesh
from mathutils import Vector, Matrix


REPO_ROOT = Path(r"c:\Users\MSI\Documents\Antigravity\unity game")
BLEND_OUT = REPO_ROOT / "BlenderFiles" / "KoraAtoll_Landmarks.blend"
FBX_DIR = REPO_ROOT / "Assets" / "_Project" / "Models" / "Landmarks"

MAT_DEFS = {
    "Mat_Aircraft_Aluminum": (0.64, 0.66, 0.68, 1.0),
    "Mat_Aircraft_Interior": (0.45, 0.47, 0.49, 1.0),
    "Mat_Metal_Scorched": (0.14, 0.13, 0.13, 1.0),
    "Mat_Cave_Basalt": (0.20, 0.21, 0.20, 1.0),
    "Mat_Ship_HullRusted": (0.35, 0.18, 0.13, 1.0),
    "Mat_Ship_DeckSteel": (0.22, 0.24, 0.25, 1.0),
    "Mat_Container_Teal": (0.12, 0.34, 0.36, 1.0),
    "Mat_Container_Rust": (0.46, 0.23, 0.14, 1.0),
    "Mat_Parachute_Fabric": (0.76, 0.42, 0.18, 1.0),
    "Mat_Bark_Jungle": (0.24, 0.18, 0.12, 1.0),
    "Mat_Locker_Hazmat": (0.78, 0.62, 0.12, 1.0),
    "Mat_Vehicle_Rusted": (0.28, 0.24, 0.18, 1.0),
    "Mat_Canvas_Tattered": (0.44, 0.42, 0.32, 1.0),
    "Mat_Emissive_Warning": (1.0, 0.32, 0.08, 1.0),
    "Mat_Hazard_YellowBlack": (0.82, 0.62, 0.10, 1.0),
    "Mat_Glass_Shattered": (0.52, 0.72, 0.76, 0.45),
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


def ensure_materials() -> dict[str, bpy.types.Material]:
    mats = {}
    for name, rgba in MAT_DEFS.items():
        mat = bpy.data.materials.get(name) or bpy.data.materials.new(name=name)
        bsdf = mat.node_tree.nodes.get("Principled BSDF") if mat.node_tree else None
        if bsdf:
            bsdf.inputs["Base Color"].default_value = rgba
            if "Metal" in name or "Ship" in name or "Aircraft" in name or "Vehicle" in name:
                bsdf.inputs["Metallic"].default_value = 0.75
                bsdf.inputs["Roughness"].default_value = 0.55
            elif "Glass" in name:
                bsdf.inputs["Roughness"].default_value = 0.15
                bsdf.inputs["Alpha"].default_value = 0.45
            elif "Emissive" in name:
                bsdf.inputs["Emission Color"].default_value = rgba
                bsdf.inputs["Emission Strength"].default_value = 3.0
            else:
                bsdf.inputs["Roughness"].default_value = 0.82
        mats[name] = mat
    return mats


def make_collection(name: str) -> bpy.types.Collection:
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def link_obj(obj: bpy.types.Object, col: bpy.types.Collection, parent: bpy.types.Object | None = None):
    col.objects.link(obj)
    if parent is not None:
        obj.parent = parent


def create_empty(name: str, col: bpy.types.Collection, loc=(0, 0, 0), rot_euler=(0, 0, 0), parent=None):
    emp = bpy.data.objects.new(name, None)
    emp.location = Vector(loc)
    emp.rotation_euler = rot_euler
    link_obj(emp, col, parent)
    return emp


def apply_box_uv(bm: bmesh.types.BMesh, scale: float = 0.35):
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


def create_box(
    name: str,
    col,
    mats,
    mat_name: str,
    x0: float, x1: float,
    y0: float, y1: float,
    z0: float, z1: float,
    bevel_w: float = 0.03,
    pivot: tuple[float, float, float] | None = None,
    parent=None,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
) -> bpy.types.Object:
    sx, sy, sz = abs(x1 - x0), abs(y1 - y0), abs(z1 - z0)
    cx, cy, cz = 0.5 * (x0 + x1), 0.5 * (y0 + y1), 0.5 * (z0 + z1)

    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=bm.verts)
    bw = min(bevel_w, min(sx, sy, sz) * 0.14)
    if bw >= 0.004:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bw, segments=1, affect="EDGES", clamp_overlap=True)

    if pivot is None:
        bmesh.ops.translate(bm, verts=bm.verts, vec=(cx, cy, cz))
    else:
        bmesh.ops.translate(bm, verts=bm.verts, vec=(cx - pivot[0], cy - pivot[1], cz - pivot[2]))
    apply_box_uv(bm, scale=0.35)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats[mat_name])
    if pivot is not None:
        obj.location = Vector(pivot)
    if any(abs(a) > 1e-5 for a in rot_euler):
        obj.rotation_euler = rot_euler
    link_obj(obj, col, parent)
    return obj


def create_cylinder(
    name: str,
    col,
    mats,
    mat_name: str,
    center: tuple[float, float, float],
    r1: float,
    r2: float,
    height: float,
    segments: int = 16,
    bevel_w: float = 0.02,
    parent=None,
    rot_euler=(0.0, 0.0, 0.0),
) -> bpy.types.Object:
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=r1, radius2=r2, depth=height)
    if bevel_w >= 0.005 and min(r1, r2) > 0.08:
        cap_edges = [e for e in bm.edges if abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-4]
        if cap_edges:
            bmesh.ops.bevel(bm, geom=cap_edges, offset=min(bevel_w, min(r1, r2) * 0.18), segments=1, affect="EDGES", clamp_overlap=True)
    bmesh.ops.translate(bm, verts=bm.verts, vec=Vector(center))
    apply_box_uv(bm, scale=0.4)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats[mat_name])
    if any(abs(a) > 1e-5 for a in rot_euler):
        obj.rotation_euler = rot_euler
    link_obj(obj, col, parent)
    return obj


def create_displaced_rock_box(
    name: str,
    col,
    mats,
    mat_name: str,
    x0: float, x1: float,
    y0: float, y1: float,
    z0: float, z1: float,
    subdiv: int = 3,
    disp_amp: float = 0.12,
    seed: int = 1,
    parent=None,
    rot_euler=(0.0, 0.0, 0.0),
) -> bpy.types.Object:
    """Subdivided, organically displaced rock slab with tight bounding profile."""
    sx, sy, sz = abs(x1 - x0), abs(y1 - y0), abs(z1 - z0)
    cx, cy, cz = 0.5 * (x0 + x1), 0.5 * (y0 + y1), 0.5 * (z0 + z1)

    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=bm.verts)
    bmesh.ops.subdivide_edges(bm, edges=list(bm.edges), cuts=subdiv, use_grid_fill=True)

    rng = random.Random(seed)
    for v in bm.verts:
        # Keep bottom vertices grounded and limit inward protrusion
        dx = rng.uniform(-disp_amp, disp_amp)
        dy = rng.uniform(-disp_amp, disp_amp)
        dz = rng.uniform(-disp_amp * 0.6, disp_amp * 0.8) if v.co.z > -sz * 0.45 else 0.0
        v.co.x += dx
        v.co.y += dy
        v.co.z += dz

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.translate(bm, verts=bm.verts, vec=(cx, cy, cz))
    apply_box_uv(bm, scale=0.25)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats[mat_name])
    if any(abs(a) > 1e-5 for a in rot_euler):
        obj.rotation_euler = rot_euler
    link_obj(obj, col, parent)
    return obj


def create_boulder(name: str, col, mats, mat_name: str, rx: float, ry: float, rz: float, seed: int, parent=None):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
    rng = random.Random(seed)
    for v in bm.verts:
        noise = 0.78 + 0.34 * rng.random()
        v.co.x *= rx * noise
        v.co.y *= ry * noise
        v.co.z *= rz * noise
        if v.co.z < -rz * 0.35:
            v.co.z = -rz * 0.35
    bmesh.ops.translate(bm, verts=bm.verts, vec=(0.0, 0.0, rz * 0.35))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=0.35)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats[mat_name])
    link_obj(obj, col, parent)
    return obj


def create_strut(name: str, col, mats, mat_name: str, p0, p1, thickness: float = 0.08, parent=None):
    v0, v1 = Vector(p0), Vector(p1)
    diff = v1 - v0
    length = diff.length
    mid = (v0 + v1) * 0.5
    rot = diff.normalized().to_track_quat("Z", "Y").to_matrix().to_4x4()

    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(thickness, thickness, length), verts=bm.verts)
    bmesh.ops.transform(bm, matrix=Matrix.Translation(mid) @ rot, verts=bm.verts)
    apply_box_uv(bm, scale=0.5)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats[mat_name])
    link_obj(obj, col, parent)
    return obj


# ==============================================================================
# 1. PARACHUTE LANDING (PROLOGUE)
# ==============================================================================
def build_parachute_landing(mats):
    col = make_collection("01_Parachute_Landing")

    # Broken gnarled jungle stump + snapped branch (Z = 0 grounded)
    create_cylinder("Prop_SnagStump", col, mats, "Mat_Bark_Jungle", (0.0, 0.0, 1.8), 0.55, 0.38, 3.6, segments=12, bevel_w=0.04)
    create_strut("Trim_SnagBranchA", col, mats, "Mat_Bark_Jungle", (0.0, 0.0, 3.1), (1.8, 0.9, 4.4), thickness=0.28)
    create_strut("Trim_SnagBranchB", col, mats, "Mat_Bark_Jungle", (0.0, 0.0, 2.8), (-1.5, -0.7, 3.9), thickness=0.24)

    # Draped undulating parachute canopy snagged across branches
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=14, y_segments=12, size=2.6)
    for v in bm.verts:
        r = math.hypot(v.co.x, v.co.y)
        fold = 0.28 * math.sin(v.co.x * 2.8) + 0.18 * math.cos(v.co.y * 2.4)
        drape = max(0.0, 3.6 - 0.35 * (r * r))
        v.co.z = drape + fold + 0.85
        v.co.x += 0.25 * math.sin(v.co.y)
    bmesh.ops.solidify(bm, geom=list(bm.faces), thickness=0.04)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=0.5)
    mesh = bpy.data.meshes.new("Fabric_ParachuteCanopy")
    bm.to_mesh(mesh)
    bm.free()
    canopy = bpy.data.objects.new("Fabric_ParachuteCanopy", mesh)
    canopy.data.materials.append(mats["Mat_Parachute_Fabric"])
    link_obj(canopy, col)

    # Suspension cords & dropped tactical harness + survival pack
    pack_pos = (1.6, -1.5, 0.24)
    create_box("Prop_TacticalPack", col, mats, "Mat_Canvas_Tattered", 1.15, 2.05, -1.85, -1.15, 0.0, 0.48, bevel_w=0.04)
    create_box("Prop_HarnessBuckle", col, mats, "Mat_Vehicle_Rusted", 1.35, 1.85, -1.35, -1.05, 0.46, 0.56, bevel_w=0.01)
    for ci, ang in enumerate(range(0, 360, 45)):
        rad = math.radians(ang)
        top_pt = (1.9 * math.cos(rad), 1.9 * math.sin(rad), 2.3)
        create_strut(f"Trim_Cord_{ci}", col, mats, "Mat_Canvas_Tattered", top_pt, pack_pos, thickness=0.025)


# ==============================================================================
# 2. CRASHED PLANE AEGIS-4 (WALKABLE 22m TWIN-ENGINE WRECK)
# ==============================================================================
def build_crashed_plane(mats):
    col = make_collection("02_CrashedPlane_Aegis4")
    z_fl = 0.35
    z_ceil = 2.95  # 2.60m clear interior height!

    # Main Cabin Floor (level & walkable: X in [-11, 11], Y in [-2.0, 2.0])
    create_box("Floor_Plane_Cabin", col, mats, "Mat_Aircraft_Interior", -11.0, 10.8, -2.05, 2.05, 0.0, z_fl, bevel_w=0.02)

    # Gentle walkable rear boarding ramp (X in [-12.7, -10.8], sloping 0.0 -> 0.35m)
    create_box("Ramp_Plane_Rear", col, mats, "Mat_Aircraft_Aluminum", -12.70, -10.80, -1.65, 1.65, 0.11, 0.23, bevel_w=0.02, pivot=(-11.75, 0.0, 0.17), rot_euler=(0.0, math.radians(-10.5), 0.0))

    # Port Side Breach Ramp (X in [-7.0, -3.6], Y in [-3.20, -1.90])
    create_box("Ramp_Plane_Breach", col, mats, "Mat_Aircraft_Aluminum", -7.00, -3.60, -3.20, -1.90, 0.11, 0.23, bevel_w=0.02, pivot=(-5.3, -2.55, 0.17), rot_euler=(math.radians(15.0), 0.0, 0.0))

    # Outer Fuselage Walls (Port Y=-2.05 has wide torn breach X in [-7.2, -3.4])
    create_box("Wall_Plane_Port_Aft", col, mats, "Mat_Aircraft_Aluminum", -11.0, -7.2, -2.20, -1.90, z_fl, z_ceil, bevel_w=0.03)
    create_box("Wall_Plane_Port_Fwd", col, mats, "Mat_Aircraft_Aluminum", -3.4, 10.5, -2.20, -1.90, z_fl, z_ceil, bevel_w=0.03)
    create_box("Wall_Plane_Stbd", col, mats, "Mat_Aircraft_Aluminum", -11.0, 10.5, 1.90, 2.20, z_fl, z_ceil, bevel_w=0.03)
    create_box("Wall_Plane_Nose", col, mats, "Mat_Metal_Scorched", 10.5, 11.2, -1.85, 1.85, 0.0, 2.25, bevel_w=0.06)

    # Cockpit Bulkhead (X = 6.5) with 2.0m wide open doorway Y in [-1.0, 1.0]
    create_box("Wall_Plane_CockpitL", col, mats, "Mat_Aircraft_Interior", 6.38, 6.62, -1.90, -1.00, z_fl, z_ceil, bevel_w=0.02)
    create_box("Wall_Plane_CockpitR", col, mats, "Mat_Aircraft_Interior", 6.38, 6.62, 1.00, 1.90, z_fl, z_ceil, bevel_w=0.02)
    create_box("Lintel_Plane_Cockpit", col, mats, "Mat_Aircraft_Interior", 6.38, 6.62, -1.00, 1.00, 2.65, z_ceil, bevel_w=0.02)

    # Roof Fuselage Panels (split open above breach X in [-7.2, -3.4])
    create_box("Roof_Plane_Aft", col, mats, "Mat_Aircraft_Aluminum", -11.0, -7.2, -2.15, 2.15, z_ceil, z_ceil + 0.25, bevel_w=0.04)
    create_box("Roof_Plane_Fwd", col, mats, "Mat_Aircraft_Aluminum", -3.4, 10.6, -2.15, 2.15, z_ceil, z_ceil + 0.25, bevel_w=0.04)
    create_box("Trim_Plane_TailFin", col, mats, "Mat_Hazard_YellowBlack", -10.8, -8.5, -0.15, 0.15, z_ceil + 0.25, 6.2, bevel_w=0.04)

    # Shattered Cockpit Windshield & Cracked Instrument Console
    create_box("Glass_Plane_Windshield", col, mats, "Mat_Glass_Shattered", 10.2, 10.8, -1.5, 1.5, 1.65, 2.85, bevel_w=0.01, rot_euler=(0.0, math.radians(-22.0), 0.0))
    create_box("Prop_Plane_CockpitConsole", col, mats, "Mat_Metal_Scorched", 9.4, 10.4, -1.55, 1.55, z_fl, 1.45, bevel_w=0.03)

    # Detached Left Wing (well clear of Port breach ramp!) & Scorched Right Wing + Turbine
    create_box("Wing_Plane_LeftDetached", col, mats, "Mat_Aircraft_Aluminum", -2.5, 2.8, -10.8, -3.5, 0.0, 0.35, bevel_w=0.04, rot_euler=(0.0, math.radians(4.0), math.radians(-18.0)))
    create_box("Wing_Plane_Right", col, mats, "Mat_Metal_Scorched", -1.5, 3.8, 2.2, 11.2, 1.55, 1.92, bevel_w=0.04, rot_euler=(math.radians(-6.0), 0.0, math.radians(8.0)))
    create_cylinder("Prop_Plane_TurbineR", col, mats, "Mat_Metal_Scorched", (1.6, 5.4, 1.35), 0.72, 0.65, 3.4, rot_euler=(0.0, math.radians(90.0), 0.0))

    # Overturned Passenger Seats tucked along outer walls (|Y| >= 1.52 -> 2.8m aisle open!)
    for idx, sx in enumerate((-5.2, -2.0, 0.8, 3.4)):
        create_box(f"Seat_Plane_S_{idx}", col, mats, "Mat_Aircraft_Interior", sx - 0.35, sx + 0.35, 1.50, 1.88, z_fl, 1.25, bevel_w=0.02, rot_euler=(math.radians(15.0), 0.0, 0.0))
    for idx, sx in enumerate((-1.8, 1.6)):
        create_box(f"Seat_Plane_P_{idx}", col, mats, "Mat_Aircraft_Interior", sx - 0.35, sx + 0.35, -1.88, -1.50, z_fl, 1.25, bevel_w=0.02, rot_euler=(math.radians(-18.0), 0.0, 0.0))

    # Cargo Crates & Interactive Captain's Locker (mounted along Starboard wall)
    create_box("Crate_Plane_01", col, mats, "Mat_Hazard_YellowBlack", -9.5, -8.3, 1.45, 1.88, z_fl, 1.15, bevel_w=0.02)
    create_box("Crate_Plane_02", col, mats, "Mat_Hazard_YellowBlack", -9.6, -8.4, -1.88, -1.45, z_fl, 1.05, bevel_w=0.02)
    create_box("Plane_CaptainLocker", col, mats, "Mat_Locker_Hazmat", 4.8, 6.1, 1.48, 1.88, z_fl, 2.25, bevel_w=0.02)
    create_box("Plane_CaptainLocker_Door", col, mats, "Mat_Aircraft_Aluminum", 4.84, 6.06, 1.44, 1.50, z_fl + 0.05, 2.20, bevel_w=0.015, pivot=(4.84, 1.47, 1.30))
    create_box("Plane_Locker_Keypad", col, mats, "Mat_Emissive_Warning", 4.55, 4.78, 1.46, 1.56, 1.35, 1.65, bevel_w=0.01)

    # 4 Crew Body Marker Slots
    create_empty("CrewBody_Slot_01", col, (-8.4, 0.0, z_fl))
    create_empty("CrewBody_Slot_02", col, (-0.5, -0.4, z_fl))
    create_empty("CrewBody_Slot_03", col, (8.0, 0.0, z_fl))
    create_empty("CrewBody_Slot_04", col, (-5.4, -5.2, 0.05))


# ==============================================================================
# 3. CAVE MODULAR KIT (JAGGED VOLCANIC BASALT)
# ==============================================================================
def build_cave_modular_kit(mats):
    col = make_collection("03_Cave_ModularKit")

    # A. Cave Entrance Arch at (0, 0, 0): 6.0m wide x 4.5m tall clear opening
    arch_root = create_empty("Kit_Cave_EntranceArch", col, (0, 0, 0))
    create_displaced_rock_box("Rock_Arch_L", col, mats, "Mat_Cave_Basalt", -5.6, -3.1, -1.6, 1.6, 0.0, 6.8, subdiv=3, disp_amp=0.14, seed=11, parent=arch_root)
    create_displaced_rock_box("Rock_Arch_R", col, mats, "Mat_Cave_Basalt", 3.1, 5.6, -1.6, 1.6, 0.0, 6.8, subdiv=3, disp_amp=0.14, seed=12, parent=arch_root)
    create_displaced_rock_box("Rock_Arch_Top", col, mats, "Mat_Cave_Basalt", -5.6, 5.6, -1.7, 1.7, 4.5, 7.6, subdiv=3, disp_amp=0.16, seed=13, parent=arch_root)

    # B. Tunnel Straight at (20, 0, 0): 10m long, 5.8m wide x 4.4m tall clear
    tun_s = create_empty("Kit_Cave_Tunnel_Straight", col, (20, 0, 0))
    create_box("Floor_Tunnel_S", col, mats, "Mat_Cave_Basalt", -3.4, 3.4, -5.0, 5.0, -0.45, 0.02, bevel_w=0.03, parent=tun_s)
    create_displaced_rock_box("Wall_Tunnel_SL", col, mats, "Mat_Cave_Basalt", -4.6, -3.0, -5.0, 5.0, 0.0, 4.8, subdiv=3, disp_amp=0.12, seed=21, parent=tun_s)
    create_displaced_rock_box("Wall_Tunnel_SR", col, mats, "Mat_Cave_Basalt", 3.0, 4.6, -5.0, 5.0, 0.0, 4.8, subdiv=3, disp_amp=0.12, seed=22, parent=tun_s)
    create_displaced_rock_box("Roof_Tunnel_S", col, mats, "Mat_Cave_Basalt", -4.6, 4.6, -5.0, 5.0, 4.4, 6.2, subdiv=3, disp_amp=0.14, seed=23, parent=tun_s)
    for si, sy in enumerate((-3.0, 0.5, 3.2)):
        sx = -1.8 if si % 2 == 0 else 1.9
        create_cylinder(f"Trim_Stalactite_S{si}", col, mats, "Mat_Cave_Basalt", (sx, sy, 4.05), 0.04, 0.24, 0.85, segments=8, bevel_w=0.0, parent=tun_s)

    # C. Tunnel Curve at (40, 0, 0): 9m gentle curved basalt tunnel
    tun_c = create_empty("Kit_Cave_Tunnel_Curve", col, (40, 0, 0))
    for seg_i, (cx, cy, yaw) in enumerate(((0.0, -3.0, 0.0), (0.6, 0.0, -14.0), (1.8, 3.0, -28.0))):
        sub = create_empty(f"CurveSeg_{seg_i}", col, (cx, cy, 0.0), rot_euler=(0.0, 0.0, math.radians(yaw)), parent=tun_c)
        create_box(f"Floor_Tunnel_C{seg_i}", col, mats, "Mat_Cave_Basalt", -3.4, 3.4, -1.8, 1.8, -0.45, 0.02, bevel_w=0.03, parent=sub)
        create_displaced_rock_box(f"Wall_Tunnel_CL{seg_i}", col, mats, "Mat_Cave_Basalt", -4.6, -3.0, -1.8, 1.8, 0.0, 4.8, subdiv=2, disp_amp=0.10, seed=30 + seg_i, parent=sub)
        create_displaced_rock_box(f"Wall_Tunnel_CR{seg_i}", col, mats, "Mat_Cave_Basalt", 3.0, 4.6, -1.8, 1.8, 0.0, 4.8, subdiv=2, disp_amp=0.10, seed=40 + seg_i, parent=sub)
        create_displaced_rock_box(f"Roof_Tunnel_C{seg_i}", col, mats, "Mat_Cave_Basalt", -4.6, 4.6, -1.8, 1.8, 4.4, 6.2, subdiv=2, disp_amp=0.12, seed=50 + seg_i, parent=sub)

    # D. Cave Chamber Arena at (70, 0, 0): 18m x 14m x 6.0m clear interior
    cham = create_empty("Kit_Cave_Chamber_Arena", col, (70, 0, 0))
    create_box("Floor_Cave_Chamber", col, mats, "Mat_Cave_Basalt", -10.5, 10.5, -8.5, 8.5, -0.60, 0.02, bevel_w=0.04, parent=cham)
    # South wall with 6m wide x 4.5m tall entry mouth (X in [-3.0, 3.0])
    create_displaced_rock_box("Wall_Chamber_SL", col, mats, "Mat_Cave_Basalt", -10.5, -3.1, -8.5, -6.8, 0.0, 6.6, subdiv=3, disp_amp=0.14, seed=61, parent=cham)
    create_displaced_rock_box("Wall_Chamber_SR", col, mats, "Mat_Cave_Basalt", 3.1, 10.5, -8.5, -6.8, 0.0, 6.6, subdiv=3, disp_amp=0.14, seed=62, parent=cham)
    create_displaced_rock_box("Lintel_Chamber_S", col, mats, "Mat_Cave_Basalt", -3.2, 3.2, -8.5, -6.8, 4.5, 6.8, subdiv=2, disp_amp=0.12, seed=63, parent=cham)
    # North, West, East, Vaulted Ceiling
    create_displaced_rock_box("Wall_Chamber_N", col, mats, "Mat_Cave_Basalt", -10.5, 10.5, 6.8, 8.8, 0.0, 6.8, subdiv=3, disp_amp=0.16, seed=64, parent=cham)
    create_displaced_rock_box("Wall_Chamber_W", col, mats, "Mat_Cave_Basalt", -10.8, -8.8, -8.5, 8.5, 0.0, 6.8, subdiv=3, disp_amp=0.16, seed=65, parent=cham)
    create_displaced_rock_box("Wall_Chamber_E", col, mats, "Mat_Cave_Basalt", 8.8, 10.8, -8.5, 8.5, 0.0, 6.8, subdiv=3, disp_amp=0.16, seed=66, parent=cham)
    create_displaced_rock_box("Roof_Chamber_Vault", col, mats, "Mat_Cave_Basalt", -10.8, 10.8, -8.8, 8.8, 6.0, 8.4, subdiv=4, disp_amp=0.22, seed=67, parent=cham)
    for si, (sx, sy) in enumerate(((-6.2, -3.5), (6.0, -3.2), (-5.5, 4.2), (5.8, 4.0), (0.0, 4.8))):
        create_cylinder(f"Trim_Stalactite_C{si}", col, mats, "Mat_Cave_Basalt", (sx, sy, 5.2), 0.05, 0.34, 1.6, segments=8, bevel_w=0.0, parent=cham)

    # E. 4 Mossy Volcanic Boulder Variants
    for bi, (rx, ry, rz, seed) in enumerate(((1.8, 1.5, 1.4, 71), (2.8, 2.2, 1.9, 72), (3.4, 2.6, 2.4, 73), (2.2, 3.0, 1.7, 74)), start=1):
        b_emp = create_empty(f"Kit_Rock_Volcanic_0{bi}", col, (95 + bi * 12, 0, 0))
        create_boulder(f"Rock_Volcanic_0{bi}", col, mats, "Mat_Cave_Basalt", rx, ry, rz, seed, parent=b_emp)


# ==============================================================================
# 4. ABANDONED SHIP SS HORIZON (48m FREIGHTER + LEVEL CARGO HOLD)
# ==============================================================================
def build_ss_horizon(mats):
    col = make_collection("04_AbandonedShip_SSHorizon")

    # Outer listing hull (12 deg around X) — lower keel kept strictly below Cargo Hold floor (Z=2.20m)
    hull_tilt = create_empty("Hull_Listing_12deg", col, (0.0, 0.0, 0.45), rot_euler=(math.radians(12.0), 0.0, 0.0))
    # Lower keel / outer shell split around the -Y breach (X in [-2.6, 2.6])
    create_box("Hull_Ship_LowerKeel", col, mats, "Mat_Ship_HullRusted", -21.0, 21.0, -7.8, 7.8, -1.6, 0.10, bevel_w=0.12, parent=hull_tilt)
    create_box("Hull_Ship_Bow", col, mats, "Mat_Ship_HullRusted", 18.0, 25.0, -6.2, 6.2, -1.2, 6.5, bevel_w=0.15, parent=hull_tilt, rot_euler=(0.0, math.radians(-14.0), 0.0))
    create_box("Hull_Ship_Stern", col, mats, "Mat_Ship_HullRusted", -24.5, -18.0, -7.4, 7.4, -1.2, 6.2, bevel_w=0.12, parent=hull_tilt)
    create_box("Hull_Ship_StbdWall", col, mats, "Mat_Ship_HullRusted", -19.0, 19.0, 7.1, 8.0, 0.65, 6.4, bevel_w=0.06, parent=hull_tilt)
    create_box("Hull_Ship_PortAft", col, mats, "Mat_Ship_HullRusted", -19.0, -2.8, -8.0, -7.1, 0.65, 6.4, bevel_w=0.06, parent=hull_tilt)
    create_box("Hull_Ship_PortFwd", col, mats, "Mat_Ship_HullRusted", 2.8, 19.0, -8.0, -7.1, 0.65, 6.4, bevel_w=0.06, parent=hull_tilt)
    create_box("Hull_Ship_PortLintel", col, mats, "Mat_Ship_HullRusted", -2.9, 2.9, -8.0, -7.1, 5.2, 6.4, bevel_w=0.04, parent=hull_tilt)

    # Stern Superstructure / Bridge Tower & Cargo Crane
    create_box("Prop_Ship_BridgeBase", col, mats, "Mat_Ship_DeckSteel", -23.5, -13.5, -6.2, 6.2, 6.2, 11.2, bevel_w=0.06, parent=hull_tilt)
    create_box("Prop_Ship_BridgeDeck", col, mats, "Mat_Ship_HullRusted", -22.5, -14.5, -6.8, 6.8, 11.2, 14.5, bevel_w=0.05, parent=hull_tilt)
    create_box("Glass_Ship_Bridge", col, mats, "Mat_Glass_Shattered", -14.6, -14.4, -5.2, 5.2, 12.2, 13.8, bevel_w=0.01, parent=hull_tilt)
    create_cylinder("Trim_Ship_Funnel", col, mats, "Mat_Hazard_YellowBlack", (-20.0, 0.0, 16.5), 1.3, 1.0, 4.2, parent=hull_tilt)
    create_cylinder("Prop_Ship_CraneBase", col, mats, "Mat_Hazard_YellowBlack", (14.5, 0.0, 8.5), 0.9, 0.8, 4.5, parent=hull_tilt)
    create_strut("Trim_Ship_CraneBoom", col, mats, "Mat_Ship_HullRusted", (14.5, 0.0, 10.6), (4.0, -3.5, 16.5), thickness=0.45, parent=hull_tilt)

    # Deck Shipping Containers
    create_box("Prop_Ship_Container1", col, mats, "Mat_Container_Teal", 11.0, 17.5, -4.5, -1.8, 6.5, 9.2, bevel_w=0.04, parent=hull_tilt)
    create_box("Prop_Ship_Container2", col, mats, "Mat_Container_Rust", 11.2, 17.7, 1.5, 4.2, 6.5, 9.2, bevel_w=0.04, parent=hull_tilt)

    # LEVEL WALKABLE CARGO HOLD ARENA (20m x 12m x 4.8m clear: X in [-10, 10], Y in [-6, 6], floor Z = 2.20m)
    z_hold = 2.20
    z_hceil = 7.00
    create_box("Floor_Ship_CargoHold", col, mats, "Mat_Ship_DeckSteel", -10.5, 10.5, -6.4, 6.4, z_hold - 0.30, z_hold, bevel_w=0.03)
    # Hold perimeter bulkheads (open -Y breach X in [-2.3, 2.3])
    create_box("Wall_Hold_S_L", col, mats, "Mat_Ship_DeckSteel", -10.5, -2.4, -6.4, -6.0, z_hold, z_hceil, bevel_w=0.03)
    create_box("Wall_Hold_S_R", col, mats, "Mat_Ship_DeckSteel", 2.4, 10.5, -6.4, -6.0, z_hold, z_hceil, bevel_w=0.03)
    create_box("Lintel_Hold_S", col, mats, "Mat_Ship_DeckSteel", -2.5, 2.5, -6.4, -6.0, 6.0, z_hceil, bevel_w=0.03)
    create_box("Wall_Hold_N", col, mats, "Mat_Ship_DeckSteel", -10.5, 10.5, 6.0, 6.4, z_hold, z_hceil, bevel_w=0.03)
    create_box("Wall_Hold_W", col, mats, "Mat_Ship_DeckSteel", -10.5, -10.0, -6.2, 6.2, z_hold, z_hceil, bevel_w=0.03)
    create_box("Wall_Hold_E", col, mats, "Mat_Ship_DeckSteel", 10.0, 10.5, -6.2, 6.2, z_hold, z_hceil, bevel_w=0.03)
    create_box("Roof_Hold", col, mats, "Mat_Ship_DeckSteel", -10.6, 10.6, -6.5, 6.5, z_hceil, z_hceil + 0.35, bevel_w=0.04)

    # Structural hull ribs & high catwalk ledges (Z = 5.0m, leaves arena floor completely clear)
    for rx in (-6.5, 0.0, 6.5):
        create_box(f"Trim_HoldRib_{rx}", col, mats, "Mat_Ship_HullRusted", rx - 0.18, rx + 0.18, 5.75, 6.0, z_hold, z_hceil)
    create_box("Catwalk_Hold_N", col, mats, "Mat_Ship_DeckSteel", -9.8, 9.8, 4.5, 5.95, 4.95, 5.15, bevel_w=0.02)

    # Walkable Steel Boarding Ramp (3.8m wide, slope ~13.6 deg, descending from breach (0, -5.8, 2.20) to (0, -17.0, -0.45))
    create_box("Ramp_Ship_Boarding", col, mats, "Mat_Ship_DeckSteel", -1.9, 1.9, -17.05, -5.75, 0.72, 1.02, bevel_w=0.03, pivot=(0.0, -11.4, 0.87), rot_euler=(math.radians(-13.6), 0.0, 0.0))

    # Stacked Cover Crates inside Cargo Hold (well spaced for >= 3.2m combat lanes)
    create_box("Crate_Hold_01", col, mats, "Mat_Container_Teal", -6.8, -4.6, -2.5, -0.7, z_hold, z_hold + 1.45, bevel_w=0.03)
    create_box("Crate_Hold_02", col, mats, "Mat_Container_Rust", 4.5, 6.8, -2.2, -0.4, z_hold, z_hold + 1.45, bevel_w=0.03)
    create_box("Crate_Hold_03", col, mats, "Mat_Container_Teal", -6.5, -4.5, 2.8, 4.6, z_hold, z_hold + 1.35, bevel_w=0.03)

    # Rear Bulkhead Hazmat Containment Locker + SEPARATE hinged door
    create_box("Ship_HazmatLocker", col, mats, "Mat_Locker_Hazmat", 4.2, 6.2, 5.2, 5.95, z_hold, z_hold + 2.15, bevel_w=0.02)
    create_box("Ship_HazmatLocker_Door", col, mats, "Mat_Hazard_YellowBlack", 4.25, 6.15, 5.14, 5.20, z_hold + 0.05, z_hold + 2.10, bevel_w=0.015, pivot=(4.25, 5.17, z_hold + 1.08))


# ==============================================================================
# 5. EXPLORATION PROPS (OVERLOOK BEACON, SUPPLY TRUCK, SCOUT CAMP)
# ==============================================================================
def build_exploration_props(mats):
    col = make_collection("05_Exploration_Props")

    # Kit A: Mountain Overlook Survey Beacon at (0, 0, 0)
    b_root = create_empty("Kit_Overlook_Beacon", col, (0, 0, 0))
    create_boulder("Prop_Beacon_Cairn", col, mats, "Mat_Cave_Basalt", 1.1, 1.0, 0.65, 81, parent=b_root)
    for leg_i, ang in enumerate((0, 120, 240)):
        rad = math.radians(ang)
        create_strut(f"Trim_Beacon_Leg{leg_i}", col, mats, "Mat_Vehicle_Rusted", (0.85 * math.cos(rad), 0.85 * math.sin(rad), 0.35), (0.0, 0.0, 3.2), thickness=0.08, parent=b_root)
    create_box("Prop_Beacon_Box", col, mats, "Mat_Hazard_YellowBlack", -0.32, 0.32, -0.25, 0.25, 1.85, 2.45, bevel_w=0.02, parent=b_root)
    create_cylinder("Trim_Beacon_Light", col, mats, "Mat_Emissive_Warning", (0.0, 0.0, 3.35), 0.14, 0.14, 0.24, parent=b_root)

    # Kit B: Wrecked 4x4 Supply Truck at (16, 0, 0)
    t_root = create_empty("Kit_Wrecked_SupplyTruck", col, (16, 0, 0))
    create_box("Prop_Truck_Chassis", col, mats, "Mat_Vehicle_Rusted", -2.8, 2.8, -1.05, 1.05, 0.45, 0.85, bevel_w=0.03, parent=t_root, rot_euler=(math.radians(8.0), 0.0, 0.0))
    create_box("Prop_Truck_Cab", col, mats, "Mat_Vehicle_Rusted", 0.6, 2.7, -1.10, 1.10, 0.85, 2.25, bevel_w=0.06, parent=t_root, rot_euler=(math.radians(8.0), math.radians(4.0), 0.0))
    create_box("Prop_Truck_Bed", col, mats, "Mat_Metal_Scorched", -2.7, 0.5, -1.12, 1.12, 0.85, 1.45, bevel_w=0.03, parent=t_root, rot_euler=(math.radians(8.0), 0.0, 0.0))
    for wx in (-1.9, 1.8):
        for wy in (-1.15, 1.15):
            create_cylinder(f"Prop_Truck_Wheel_{wx}_{wy}", col, mats, "Mat_Metal_Scorched", (wx, wy, 0.48), 0.48, 0.48, 0.34, parent=t_root, rot_euler=(math.radians(90.0), 0.0, 0.0))

    # Kit C: Hidden Scout Camp at (32, 0, 0)
    c_root = create_empty("Kit_Scout_Camp", col, (32, 0, 0))
    create_box("Prop_Camp_TentL", col, mats, "Mat_Canvas_Tattered", -1.6, 1.6, -1.3, 0.05, 0.0, 1.65, bevel_w=0.02, parent=c_root, rot_euler=(math.radians(-38.0), 0.0, 0.0))
    create_box("Prop_Camp_TentR", col, mats, "Mat_Canvas_Tattered", -1.6, 1.6, -0.05, 1.3, 0.0, 1.65, bevel_w=0.02, parent=c_root, rot_euler=(math.radians(38.0), 0.0, 0.0))
    create_boulder("Prop_Camp_FireRing", col, mats, "Mat_Cave_Basalt", 0.75, 0.75, 0.22, 91, parent=c_root)
    create_box("Crate_Camp_Supply", col, mats, "Mat_Hazard_YellowBlack", 2.2, 3.1, -0.6, 0.4, 0.0, 0.65, bevel_w=0.02, parent=c_root)


def export_collection_fbx(col_name: str, out_fbx: Path):
    out_fbx.parent.mkdir(parents=True, exist_ok=True)
    col = bpy.data.collections[col_name]
    bpy.ops.object.select_all(action="DESELECT")

    mesh_objs, total_verts, total_tris = 0, 0, 0
    for obj in col.all_objects:
        obj.select_set(True)
        if obj.type == "MESH":
            mesh_objs += 1
            total_verts += len(obj.data.vertices)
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
    print(
        f"Exported {col_name:24s} -> {out_fbx.name:36s} | "
        f"Meshes={mesh_objs:3d}, Verts={total_verts:6d}, Tris={total_tris:6d}, Size={out_fbx.stat().st_size:7d} bytes"
    )


def main():
    reset_scene()
    mats = ensure_materials()

    build_parachute_landing(mats)
    build_crashed_plane(mats)
    build_cave_modular_kit(mats)
    build_ss_horizon(mats)
    build_exploration_props(mats)

    BLEND_OUT.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))
    print(f"Saved blend file: {BLEND_OUT} ({BLEND_OUT.stat().st_size} bytes)")

    exports = [
        ("01_Parachute_Landing", FBX_DIR / "Landmark_Parachute_Landing.fbx"),
        ("02_CrashedPlane_Aegis4", FBX_DIR / "Landmark_CrashedPlane_Aegis4.fbx"),
        ("03_Cave_ModularKit", FBX_DIR / "Landmark_Cave_ModularKit.fbx"),
        ("04_AbandonedShip_SSHorizon", FBX_DIR / "Landmark_AbandonedShip_SSHorizon.fbx"),
        ("05_Exploration_Props", FBX_DIR / "Landmark_Exploration_Props.fbx"),
    ]
    for cname, fpath in exports:
        export_collection_fbx(cname, fpath)

    print("ALL 5 LANDMARK FBX MODELS BUILT AND EXPORTED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
