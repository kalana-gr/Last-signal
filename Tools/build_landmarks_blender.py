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
from mathutils import Vector, Matrix, noise as bnoise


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
    "Mat_Ship_SSHorizonName": (0.15, 0.20, 0.24, 1.0),
    "Mat_LifeRing_Orange": (0.86, 0.34, 0.12, 1.0),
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


def _rock_disp(p: Vector, seed: float, amp: float, freq: float = 0.28, voronoi_w: float = 0.55) -> float:
    """Multi-octave Perlin + Voronoi cellular rock displacement for volcanic basalt."""
    q = Vector((p.x + seed * 17.3, p.y - seed * 11.7, p.z + seed * 7.1))
    n1 = bnoise.noise(q * freq)
    n2 = 0.5 * bnoise.noise(q * (freq * 2.13) + Vector((5.2, -3.1, 2.7)))
    n3 = 0.25 * bnoise.noise(q * (freq * 4.37) + Vector((-2.4, 6.8, -1.9)))
    fbm = (n1 + n2 + n3) / 1.75
    dists, _ = bnoise.voronoi(q * (freq * 1.35), distance_metric="DISTANCE_SQUARED")
    edge = max(0.0, min(1.0, (dists[1] - dists[0]) * 1.45))
    vor = (1.0 - edge) * 2.0 - 0.85
    return amp * ((1.0 - voronoi_w) * fbm + voronoi_w * vor)


def _create_organic_stalactite(name: str, col, mats, top_pos: tuple[float, float, float], r_top: float, length: float, seed: float, parent=None):
    rings, segs = 6, 8
    bm = bmesh.new()
    tx, ty, tz = top_pos
    ring_verts = []
    for ir in range(rings):
        t = ir / (rings - 1)
        z = tz - t * length + (0.25 if ir == 0 else 0.0)
        rad = r_top * (1.0 - 0.88 * (t ** 0.82))
        row = []
        for iseg in range(segs):
            ang = (2.0 * math.pi * iseg) / segs
            p = Vector((tx + math.cos(ang) * rad, ty + math.sin(ang) * rad, z))
            d = _rock_disp(p, seed, amp=rad * 0.35, freq=1.6, voronoi_w=0.5)
            p.x += math.cos(ang) * d
            p.y += math.sin(ang) * d
            row.append(bm.verts.new(p))
        ring_verts.append(row)
    for ir in range(rings - 1):
        for iseg in range(segs):
            inext = (iseg + 1) % segs
            bm.faces.new((ring_verts[ir][iseg], ring_verts[ir][inext], ring_verts[ir + 1][inext], ring_verts[ir + 1][iseg]))
    bm.faces.new(ring_verts[0])
    bm.faces.new(list(reversed(ring_verts[-1])))
    for f in bm.faces:
        f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=0.45)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats["Mat_Cave_Basalt"])
    link_obj(obj, col, parent)
    return obj


def _create_organic_stalagmite(name: str, col, mats, base_pos: tuple[float, float, float], r_base: float, height: float, seed: float, parent=None):
    rings, segs = 6, 8
    bm = bmesh.new()
    bx, by, bz = base_pos
    ring_verts = []
    for ir in range(rings):
        t = ir / (rings - 1)
        z = bz + t * height - (0.20 if ir == 0 else 0.0)
        rad = r_base * (1.0 - 0.78 * (t ** 0.85))
        row = []
        for iseg in range(segs):
            ang = (2.0 * math.pi * iseg) / segs
            p = Vector((bx + math.cos(ang) * rad, by + math.sin(ang) * rad, z))
            d = _rock_disp(p, seed, amp=rad * 0.35, freq=1.5, voronoi_w=0.6)
            p.x += math.cos(ang) * d
            p.y += math.sin(ang) * d
            row.append(bm.verts.new(p))
        ring_verts.append(row)
    for ir in range(rings - 1):
        for iseg in range(segs):
            inext = (iseg + 1) % segs
            bm.faces.new((ring_verts[ir][iseg], ring_verts[ir + 1][iseg], ring_verts[ir + 1][inext], ring_verts[ir][inext]))
    bm.faces.new(ring_verts[-1])
    for f in bm.faces:
        f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=0.40)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats["Mat_Cave_Basalt"])
    link_obj(obj, col, parent)
    return obj


def _create_organic_pillar(name: str, col, mats, base_pos: tuple[float, float, float], height: float, r_mid: float, seed: float, parent=None):
    rings, segs = 12, 12
    bm = bmesh.new()
    bx, by, bz = base_pos
    ring_verts = []
    for ir in range(rings):
        t = ir / (rings - 1)
        z = -0.35 + t * (height + 0.85)
        # Hourglass basalt column flare at floor & ceiling
        flare = 1.0 + 0.55 * ((2.0 * t - 1.0) ** 2)
        rad = r_mid * flare
        row = []
        for iseg in range(segs):
            ang = (2.0 * math.pi * iseg) / segs
            p = Vector((bx + math.cos(ang) * rad, by + math.sin(ang) * rad, bz + z))
            d = _rock_disp(p, seed, amp=0.22 * flare, freq=0.65, voronoi_w=0.62)
            p.x += math.cos(ang) * d
            p.y += math.sin(ang) * d
            row.append(bm.verts.new(p))
        ring_verts.append(row)
    for ir in range(rings - 1):
        for iseg in range(segs):
            inext = (iseg + 1) % segs
            bm.faces.new((ring_verts[ir][iseg], ring_verts[ir + 1][iseg], ring_verts[ir + 1][inext], ring_verts[ir][inext]))
    bm.faces.new(list(reversed(ring_verts[0])))
    bm.faces.new(ring_verts[-1])
    for f in bm.faces:
        f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=0.28)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats["Mat_Cave_Basalt"])
    link_obj(obj, col, parent)
    return obj


def _create_fractured_cliff_boulder(name: str, col, mats, rx: float, ry: float, rz: float, seed: float, parent=None):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=20, v_segments=12, radius=1.0)
    for v in bm.verts:
        p0 = Vector((v.co.x * rx, v.co.y * ry, v.co.z * rz))
        n = v.co.normalized()
        d = _rock_disp(p0, seed, amp=min(rx, ry, rz) * 0.34, freq=0.42, voronoi_w=0.68)
        p = p0 + n * d
        # Ground bottom slightly flat at z=0 after shifting up
        if p.z < -rz * 0.42:
            p.z = -rz * 0.42 + (p.z + rz * 0.42) * 0.2
        v.co = Vector((p.x, p.y, p.z + rz * 0.42))
    for f in bm.faces:
        f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=0.24)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats["Mat_Cave_Basalt"])
    link_obj(obj, col, parent)
    return obj


def _orient_shell_normals(inner_faces: list, outer_faces: list, ref_center_fn):
    """Mathematically guarantee inner faces point INWARD toward cavern centerline and outer faces OUTWARD."""
    for f in inner_faces:
        f.normal_update()
        fc = f.calc_center_median()
        to_inside = ref_center_fn(fc) - fc
        if f.normal.dot(to_inside) < 0.0:
            f.normal_flip()
    for f in outer_faces:
        f.normal_update()
        fc = f.calc_center_median()
        to_outside = fc - ref_center_fn(fc)
        if f.normal.dot(to_outside) < 0.0:
            f.normal_flip()


def _loft_double_arch_shell(
    name: str,
    col,
    mats,
    inner_pts: list[list[Vector]],
    outer_pts: list[list[Vector]],
    ref_center_fn,
    cap_wings: bool = True,
    parent=None,
):
    """Build closed double-walled rock shell mesh with guaranteed inward/outward normals."""
    ny = len(inner_pts)
    nu = len(inner_pts[0])
    bm = bmesh.new()
    vi = [[bm.verts.new(inner_pts[iy][iu]) for iu in range(nu)] for iy in range(ny)]
    vo = [[bm.verts.new(outer_pts[iy][iu]) for iu in range(nu)] for iy in range(ny)]

    inner_faces = []
    outer_faces = []

    for iy in range(ny - 1):
        for iu in range(nu - 1):
            inner_faces.append(bm.faces.new((vi[iy][iu], vi[iy][iu + 1], vi[iy + 1][iu + 1], vi[iy + 1][iu])))
            outer_faces.append(bm.faces.new((vo[iy][iu], vo[iy + 1][iu], vo[iy + 1][iu + 1], vo[iy][iu + 1])))

    # Front & Back rims: face outward from mouth/tunnel end
    for iu in range(nu - 1):
        f_front = bm.faces.new((vi[0][iu], vo[0][iu], vo[0][iu + 1], vi[0][iu + 1]))
        f_front.normal_update()
        if f_front.normal.y < 0.0:
            f_front.normal_flip()
        f_back = bm.faces.new((vi[ny - 1][iu], vi[ny - 1][iu + 1], vo[ny - 1][iu + 1], vo[ny - 1][iu]))
        f_back.normal_update()
        if f_back.normal.y > 0.0:
            f_back.normal_flip()

    if cap_wings:
        for iy in range(ny - 1):
            f_l = bm.faces.new((vi[iy][0], vi[iy + 1][0], vo[iy + 1][0], vo[iy][0]))
            f_l.normal_update()
            if f_l.normal.z > 0.2:
                f_l.normal_flip()
            f_r = bm.faces.new((vi[iy][nu - 1], vo[iy][nu - 1], vo[iy + 1][nu - 1], vi[iy + 1][nu - 1]))
            f_r.normal_update()
            if f_r.normal.z > 0.2:
                f_r.normal_flip()

    _orient_shell_normals(inner_faces, outer_faces, ref_center_fn)
    for f in bm.faces:
        f.smooth = True
    apply_box_uv(bm, scale=0.26)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats["Mat_Cave_Basalt"])
    link_obj(obj, col, parent)
    return obj


def _create_rock_floor(name: str, col, mats, nx: int, ny: int, eval_xy, clear_half_w: float, seed: float, solid_skirt: bool = False, parent=None):
    """Build organic basalt cave floor with explicit +Z upward normals & optional solid underground skirt."""
    bm = bmesh.new()
    top_grid = []
    for iy in range(ny):
        ty = iy / (ny - 1)
        row = []
        for ix in range(nx):
            tx = (ix / (nx - 1)) * 2.0 - 1.0  # -1..+1
            x, y, cx, edge_raise, front_taper = eval_xy(tx, ty)
            dist_center = abs(x - cx)
            if dist_center <= clear_half_w * 0.78:
                z = 0.014 * _rock_disp(Vector((x, y, 0.0)), seed, amp=1.0, freq=0.55, voronoi_w=0.35)
            else:
                edge_t = min(1.0, (dist_center - clear_half_w * 0.78) / max(0.5, clear_half_w * 0.45))
                z = edge_raise * (edge_t ** 1.3) + 0.06 * _rock_disp(Vector((x, y, 0.0)), seed, amp=1.0, freq=0.6)
            z -= front_taper
            row.append(bm.verts.new((x, y, z)))
        top_grid.append(row)

    for iy in range(ny - 1):
        for ix in range(nx - 1):
            f = bm.faces.new((top_grid[iy][ix], top_grid[iy][ix + 1], top_grid[iy + 1][ix + 1], top_grid[iy + 1][ix]))
            f.normal_update()
            if f.normal.z < 0.0:
                f.normal_flip()

    if solid_skirt:
        bot_grid = [[bm.verts.new((top_grid[iy][ix].co.x, top_grid[iy][ix].co.y, top_grid[iy][ix].co.z - 0.65)) for ix in range(nx)] for iy in range(ny)]
        for ix in range(nx - 1):
            f1 = bm.faces.new((top_grid[0][ix], bot_grid[0][ix], bot_grid[0][ix + 1], top_grid[0][ix + 1]))
            f1.normal_update()
            if f1.normal.y < 0.0:
                f1.normal_flip()
            f2 = bm.faces.new((top_grid[ny - 1][ix], top_grid[ny - 1][ix + 1], bot_grid[ny - 1][ix + 1], bot_grid[ny - 1][ix]))
            f2.normal_update()
            if f2.normal.y > 0.0:
                f2.normal_flip()

    for f in bm.faces:
        f.smooth = True
    apply_box_uv(bm, scale=0.26)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats["Mat_Cave_Basalt"])
    link_obj(obj, col, parent)
    return obj


# ==============================================================================
# 3. CAVE MODULAR KIT (ORGANIC SCULPTED VOLCANIC CAVERNS, ZERO BOXY SHAPES)
# ==============================================================================
def build_cave_modular_kit(mats):
    """
    Build all organic basalt cave pieces facing +Y (outside) and extending along -Y (into cave),
    which maps directly to Unity +Z with zero 180-degree flips under FBX (-Z Forward, Y Up).
    """
    col = make_collection("03_Cave_ModularKit")

    # A. Cave_OrganicMouth at (0, 0, 0): Broad fractured basalt cliff massif (NOT a circular arch)
    mouth_root = create_empty("Kit_Cave_OrganicMouth", col, (0, 0, 0))
    ny_m, nu_m = 16, 42
    m_in, m_out = [], []
    for iy in range(ny_m):
        ty = iy / (ny_m - 1)  # 0 at outer +2.4m -> 1 at back -3.6m
        y_base = 2.4 - ty * 6.0
        front_t = max(0.0, (y_base + 1.4) / 3.8)
        row_in, row_out = [], []
        for iu in range(nu_m):
            u = iu / (nu_m - 1)
            ang = -0.06 * math.pi + u * 1.12 * math.pi
            ca, sa = math.cos(ang), math.sin(ang)

            # Asymmetrical jagged fissure throat (clear >= 6.5m wide x 4.6m tall)
            asym_x = -0.24 + 0.28 * math.sin(u * 2.0 * math.pi)
            rx_in = (3.55 + 0.85 * (front_t ** 1.15)) * (1.0 + 0.08 * math.sin(ang * 3.0))
            rz_in = (4.85 + 0.45 * front_t) * (1.0 + 0.07 * math.cos(ang * 2.0))
            brow_jut = 1.25 * (front_t ** 1.3) * max(0.0, sa)

            p_in = Vector((asym_x + rx_in * ca, y_base + brow_jut, max(-0.45, rz_in * sa)))
            d_in = _rock_disp(p_in, seed=101.0, amp=0.40 + 0.18 * front_t, freq=0.36, voronoi_w=0.62)
            n_xz = Vector((ca, 0.0, max(0.05, sa))).normalized()
            p_in = p_in + n_xz * d_in

            dx_c = p_in.x / 3.35
            dz_c = max(0.0, p_in.z - 0.85) / 3.85
            r_norm = math.hypot(dx_c, dz_c)
            if r_norm < 1.0 and p_in.z > 0.05:
                push = 1.02 - r_norm
                p_in.x += (1.0 if p_in.x >= 0 else -1.0) * push * 1.1
                p_in.z += push * 1.2

            # Outer cliff massif flares horizontally wide into fractured cheeks (±10.5m) & slopes back into ridge
            cheek_w = (1.0 - max(0.0, sa) * 0.72) * (2.6 + 3.2 * (1.0 - front_t * 0.35))
            brow_h = max(0.0, sa) * (2.1 + 1.8 * (1.0 - front_t))
            disp_o = _rock_disp(Vector((p_in.x * 0.7, y_base, p_in.z)), seed=119.0, amp=0.55, freq=0.22, voronoi_w=0.58)
            ox = p_in.x + (1.0 if ca >= 0 else -1.0) * (1.35 + cheek_w * abs(ca) + max(-0.25, disp_o))
            oz = p_in.z + brow_h + 0.65 + max(-0.20, disp_o * 0.6)
            # Taper massif smoothly upward and back into cliff wall instead of thin rainbow ring
            oy = p_in.y - (1.85 * (1.0 - front_t * 0.45) + 1.6 * (1.0 - sa) * abs(ca))
            if sa < 0.14:
                p_in.z = min(p_in.z, -0.45)
                oz = -1.40
            p_out = Vector((ox, oy, oz))

            row_in.append(p_in)
            row_out.append(p_out)
        m_in.append(row_in)
        m_out.append(row_out)

    _loft_double_arch_shell("Cave_OrganicMouth", col, mats, m_in, m_out, lambda p: Vector((0.0, p.y, 1.8)), cap_wings=True, parent=mouth_root)
    _create_rock_floor(
        "Floor_CaveMouth", col, mats, 14, 12,
        lambda tx, ty: (tx * 4.8, 3.6 - ty * 7.2, 0.0, 0.24, max(0.0, (0.28 - ty) * 0.45)),
        clear_half_w=3.2, seed=131.0, solid_skirt=True, parent=mouth_root,
    )
    for si, (sx, sy, sz, slen) in enumerate((
        (-2.1, 2.2, 4.65, 0.85), (-0.9, 2.7, 5.00, 0.95), (0.6, 2.6, 4.95, 0.90),
        (2.0, 2.0, 4.60, 0.80), (0.0, 0.2, 4.80, 0.72),
    )):
        _create_organic_stalactite(f"Stalactite_Mouth_0{si+1}", col, mats, (sx, sy, sz), 0.26, slen, 210 + si, parent=mouth_root)

    # B. Cave_OrganicTunnel at (30, 0, 0): Deeply curved 14m irregular lava-tube passage (bend = 2.55m)
    tun_root = create_empty("Kit_Cave_OrganicTunnel", col, (30, 0, 0))
    ny_t, nu_t = 26, 34
    t_in, t_out = [], []
    def _tun_cx(y_val: float) -> float:
        tc = max(0.0, min(1.0, -y_val / 14.0))
        return 2.55 * math.sin(math.pi * tc)

    for iy in range(ny_t):
        u_y = iy / (ny_t - 1)
        y = 1.0 - u_y * 16.0  # +1.0 -> -15.0 (14m active span 0..-14, 1m overlap each end)
        cx = _tun_cx(y)
        rx_base = 3.30 + 0.35 * math.sin(y * 0.48)
        rz_base = 4.92 + 0.36 * math.cos(y * 0.39 + 0.4)
        row_in, row_out = [], []
        for iu in range(nu_t):
            u = iu / (nu_t - 1)
            ang = -0.05 * math.pi + u * 1.10 * math.pi
            ca, sa = math.cos(ang), math.sin(ang)

            shelf = 0.32 * math.exp(-((sa - 0.22) / 0.14) ** 2)
            p_base = Vector((cx + (rx_base - shelf * 0.5) * ca, y, max(-0.40, rz_base * sa)))
            d_in = _rock_disp(p_base, seed=203.0, amp=0.44, freq=0.34, voronoi_w=0.60)
            n_xz = Vector((ca, 0.0, max(0.05, sa))).normalized()
            p_in = p_base + n_xz * d_in

            dx_c = (p_in.x - cx) / 2.82
            dz_c = max(0.0, p_in.z - 0.78) / 3.88
            r_norm = math.hypot(dx_c, dz_c)
            if r_norm < 1.0 and p_in.z > 0.05:
                push = 1.02 - r_norm
                p_in.x += (1.0 if p_in.x >= cx else -1.0) * push * 1.05
                p_in.z += push * 1.15

            thick = 1.78 + 0.35 * abs(ca)
            d_out = _rock_disp(p_in + n_xz * thick, seed=227.0, amp=0.65, freq=0.25, voronoi_w=0.55)
            p_out = p_in + n_xz * (thick + max(-0.25, d_out))
            if sa < 0.06:
                p_in.z = min(p_in.z, -0.40)
                p_out.z = min(p_out.z, -0.80)

            row_in.append(p_in)
            row_out.append(p_out)
        t_in.append(row_in)
        t_out.append(row_out)

    _loft_double_arch_shell("Cave_OrganicTunnel", col, mats, t_in, t_out, lambda p: Vector((_tun_cx(p.y), p.y, 1.8)), cap_wings=True, parent=tun_root)
    _create_rock_floor(
        "Floor_CaveTunnel", col, mats, 12, 22,
        lambda tx, ty: (_tun_cx(1.0 - ty * 16.0) + tx * 3.7, 1.0 - ty * 16.0, _tun_cx(1.0 - ty * 16.0), 0.26, 0.0),
        clear_half_w=2.7, seed=241.0, solid_skirt=False, parent=tun_root,
    )
    for si in range(10):
        sy = -0.5 - si * 1.38
        scx = _tun_cx(sy) + (-1.35 if si % 2 == 0 else 1.45)
        _create_organic_stalactite(f"Stalactite_Tun_{si+1:02d}", col, mats, (scx, sy, 4.42), 0.22, 0.72 + (si % 3) * 0.14, 310 + si, parent=tun_root)

    # C. Cave_OrganicChamber at (75, 0, 0): 20m x 16m x 7m vaulted subterranean cavern dome
    cham_root = create_empty("Kit_Cave_OrganicChamber", col, (75, 0, 0))
    cy_center = -8.9
    rx_d, ry_d, rz_d = 11.4, 10.2, 7.65
    nu_c, nv_c = 46, 15  # nv from base floor (-0.04*pi) to apex (0.5*pi)
    d_in = [[None] * nu_c for _ in range(nv_c)]
    d_out = [[None] * nu_c for _ in range(nv_c)]
    for iv in range(nv_c):
        v_t = iv / (nv_c - 1)
        elev = -0.04 * math.pi + v_t * (0.535 * math.pi)
        ce, se = math.cos(elev), math.sin(elev)
        for iu in range(nu_c):
            phi = (2.0 * math.pi * iu) / nu_c
            cp, sp = math.cos(phi), math.sin(phi)
            # Organic asymmetrical lobe modulation
            lobe = 1.0 + 0.07 * math.sin(phi * 3.0 + 0.5) + 0.05 * math.cos(phi * 5.0 - 0.8)
            p_base = Vector((rx_d * lobe * ce * cp, cy_center + ry_d * lobe * ce * sp, max(-0.45, rz_d * se)))
            n_out = Vector((ce * cp, ce * sp, max(0.08, se))).normalized()
            disp = _rock_disp(p_base, seed=401.0, amp=0.58 * (0.65 + 0.35 * math.sin(elev)), freq=0.26, voronoi_w=0.60)
            p_in = p_base + n_out * disp

            # Keep front entry throat clear (y > -3.5, |x| < 3.6, z < 5.0)
            if p_in.y > -3.8 and abs(p_in.x) < 4.2 and p_in.z < 5.3 and p_in.z > 0.05:
                dx_p = p_in.x / 3.38
                dz_p = max(0.0, p_in.z - 0.75) / 4.05
                rn = math.hypot(dx_p, dz_p)
                if rn < 1.0:
                    p_in.x += (1.0 if p_in.x >= 0 else -1.0) * (1.02 - rn) * 1.1
                    p_in.z += (1.02 - rn) * 1.2

            thick = 2.15 + 0.45 * ce
            d2 = _rock_disp(p_in + n_out * thick, seed=419.0, amp=0.85, freq=0.20, voronoi_w=0.55)
            p_out = p_in + n_out * (thick + max(-0.25, d2))
            if iv == 0:
                p_in.z = -0.42
                p_out.z = -0.75
            d_in[iv][iu] = p_in
            d_out[iv][iu] = p_out

    kept = [[False] * nu_c for _ in range(nv_c - 1)]
    for iv in range(nv_c - 1):
        for iu in range(nu_c):
            inext = (iu + 1) % nu_c
            c = (d_in[iv][iu] + d_in[iv][inext] + d_in[iv + 1][inext] + d_in[iv + 1][iu]) * 0.25
            # Open doorway facing +Y into tunnel
            if c.y > -2.3 and abs(c.x) < 3.45 and c.z < 4.75:
                kept[iv][iu] = False
            else:
                kept[iv][iu] = True

    bm_c = bmesh.new()
    vc_in = [[bm_c.verts.new(d_in[iv][iu]) for iu in range(nu_c)] for iv in range(nv_c)]
    vc_out = [[bm_c.verts.new(d_out[iv][iu]) for iu in range(nu_c)] for iv in range(nv_c)]

    ch_inner_faces = []
    ch_outer_faces = []
    for iv in range(nv_c - 1):
        for iu in range(nu_c):
            if not kept[iv][iu]:
                continue
            inext = (iu + 1) % nu_c
            # Inner dome ceiling/walls
            ch_inner_faces.append(bm_c.faces.new((vc_in[iv][iu], vc_in[iv + 1][iu], vc_in[iv + 1][inext], vc_in[iv][inext])))
            # Outer hillside cap
            ch_outer_faces.append(bm_c.faces.new((vc_out[iv][iu], vc_out[iv][inext], vc_out[iv + 1][inext], vc_out[iv + 1][iu])))

            # Stitch portal & floor rim transitions watertightly
            if iv == 0 or not kept[iv - 1][iu]:
                bm_c.faces.new((vc_in[iv][iu], vc_in[iv][inext], vc_out[iv][inext], vc_out[iv][iu]))
            if iv < nv_c - 2 and not kept[iv + 1][iu]:
                bm_c.faces.new((vc_in[iv + 1][inext], vc_in[iv + 1][iu], vc_out[iv + 1][iu], vc_out[iv + 1][inext]))
            iprev = (iu - 1) % nu_c
            if not kept[iv][iprev]:
                bm_c.faces.new((vc_in[iv + 1][iu], vc_in[iv][iu], vc_out[iv][iu], vc_out[iv + 1][iu]))
            if not kept[iv][inext]:
                bm_c.faces.new((vc_in[iv][inext], vc_in[iv + 1][inext], vc_out[iv + 1][inext], vc_out[iv][inext]))

    # Apex cap if top ring wasn't portal-cut
    ch_inner_faces.append(bm_c.faces.new([vc_in[-1][iu] for iu in range(nu_c)]))
    ch_outer_faces.append(bm_c.faces.new(list(reversed([vc_out[-1][iu] for iu in range(nu_c)]))))

    _orient_shell_normals(ch_inner_faces, ch_outer_faces, lambda p: Vector((0.0, cy_center, 2.2)))
    for f in bm_c.faces:
        f.smooth = True
    apply_box_uv(bm_c, scale=0.25)

    m_ch = bpy.data.meshes.new("Cave_OrganicChamber")
    bm_c.to_mesh(m_ch)
    bm_c.free()
    o_ch = bpy.data.objects.new("Cave_OrganicChamber", m_ch)
    o_ch.data.materials.append(mats["Mat_Cave_Basalt"])
    link_obj(o_ch, col, cham_root)

    # Throat connector collar bridging Tunnel exit (y=+1.2) -> Chamber entry (y=-1.4) cleanly
    c_in, c_out = [], []
    for iy in range(6):
        ty = iy / 5.0
        y = 1.4 - ty * 2.8
        row_i, row_o = [], []
        for iu in range(20):
            ang = -0.05 * math.pi + (iu / 19.0) * 1.10 * math.pi
            ca, sa = math.cos(ang), math.sin(ang)
            pb = Vector((3.48 * ca, y, max(-0.40, 4.95 * sa)))
            di = _rock_disp(pb, seed=457.0, amp=0.25, freq=0.45, voronoi_w=0.5)
            n_xz = Vector((ca, 0.0, max(0.05, sa))).normalized()
            pi_v = pb + n_xz * max(-0.08, di)
            po_v = pi_v + n_xz * 1.9
            row_i.append(pi_v)
            row_o.append(po_v)
        c_in.append(row_i)
        c_out.append(row_o)
    _loft_double_arch_shell("Cave_ChamberThroatCollar", col, mats, c_in, c_out, lambda p: Vector((0.0, p.y, 1.8)), cap_wings=True, parent=cham_root)

    # Flat navigable basalt chamber floor + entry threshold apron
    _create_rock_floor(
        "Floor_CaveChamber", col, mats, 22, 20,
        lambda tx, ty: (tx * 11.4, 1.4 - ty * 20.6, 0.0, 0.30 if (1.4 - ty * 20.6) < -1.5 else 0.22, 0.0),
        clear_half_w=(9.2), seed=463.0, parent=cham_root,
    )

    # 2 sculpted volcanic basalt cover pillars inside chamber (leaving wide combat lanes)
    _create_organic_pillar("Pillar_Cave_01", col, mats, (-4.8, -7.8, 0.0), 7.2, 0.88, seed=501.0, parent=cham_root)
    _create_organic_pillar("Pillar_Cave_02", col, mats, (5.0, -11.5, 0.0), 7.2, 0.92, seed=509.0, parent=cham_root)

    # 16 ceiling stalactites (z >= 5.25m)
    stal_pts = [
        (-7.0, -5.0, 6.2), (6.8, -4.8, 6.1), (-8.2, -9.2, 6.0), (8.0, -8.5, 6.2),
        (-6.2, -13.5, 6.1), (6.5, -13.8, 6.0), (-3.0, -15.5, 6.4), (3.2, -15.2, 6.4),
        (0.0, -12.0, 7.1), (-2.5, -8.5, 7.0), (2.8, -7.0, 6.9), (-4.0, -3.5, 6.0),
        (4.2, -3.4, 6.0), (0.0, -5.5, 6.7), (-1.5, -17.0, 5.7), (1.8, -16.8, 5.8),
    ]
    for si, (sx, sy, sz) in enumerate(stal_pts):
        _create_organic_stalactite(f"Stalactite_Cham_{si+1:02d}", col, mats, (sx, sy, sz), 0.30, 1.05 + (si % 4) * 0.22, 600 + si, parent=cham_root)

    # 8 peripheral stalagmite clusters along outer cavern walls (well clear of central arena)
    stag_pts = [
        (-9.2, -5.8, 1.8), (9.1, -6.0, 1.7), (-9.8, -9.5, 2.2), (9.6, -9.8, 2.0),
        (-8.6, -13.8, 1.9), (8.5, -14.0, 2.1), (-5.2, -16.8, 1.6), (5.0, -16.9, 1.8),
    ]
    for si, (sx, sy, sh) in enumerate(stag_pts):
        _create_organic_stalagmite(f"Stalagmite_Cham_{si+1:02d}", col, mats, (sx, sy, 0.0), 0.52, sh, 700 + si, parent=cham_root)

    # D. CliffBoulders_Large_01..04 (massive fractured volcanic cliff-face boulders, 4m–9m wide)
    for bi, (rx, ry, rz, seed) in enumerate(
        ((2.5, 2.0, 1.8, 811.0), (3.4, 2.7, 2.3, 823.0), (4.2, 3.1, 2.7, 839.0), (4.6, 3.5, 2.9, 857.0)),
        start=1,
    ):
        b_emp = create_empty(f"Kit_CliffBoulders_Large_0{bi}", col, (115 + (bi - 1) * 15, 0, 0))
        _create_fractured_cliff_boulder(f"CliffBoulders_Large_0{bi}", col, mats, rx, ry, rz, seed, parent=b_emp)


# ==============================================================================
# 4. ABANDONED SHIP SS HORIZON (HIGH-DETAIL 50m FREIGHTER + LEVEL CARGO HOLD)
# ==============================================================================
def _ship_half_beam(x: float, z: float) -> float:
    """Naval half-beam envelope across X in [-25, +25] and Z in [-1.5, 8.6]."""
    if x > 10.0:
        t = (x - 10.0) / 15.0  # 0 at midbody -> 1 at stem (X=+25)
        w_top = 7.75 * max(0.03, (1.0 - t ** 1.75))
        sheer_factor = max(0.18, 1.0 - 0.52 * max(0.0, (6.5 - z) / 8.0))
        # Subtle bow flare above Z=4m
        flare = 1.0 + 0.18 * t * max(0.0, (z - 3.0) / 5.0)
        return max(0.22, w_top * sheer_factor * flare)
    elif x < -12.0:
        t = (-12.0 - x) / 13.0  # 0 -> 1 at stern (X=-25)
        w_top = 7.75 * max(0.26, math.sqrt(max(0.04, 1.0 - 0.85 * t * t)))
        tumble = 1.0 - 0.25 * max(0.0, (3.2 - z) / 4.8)
        return max(0.8, w_top * tumble)
    else:
        bilge = 1.0 - 0.24 * max(0.0, (1.2 - z) / 2.7)
        return 7.75 * bilge


def _ship_sheer_z(x: float) -> float:
    """Deck sheer profile rising smoothly toward bow forecastle and slightly at stern."""
    if x > 11.0:
        t = (x - 11.0) / 14.0
        return 6.45 + 1.95 * (t * t)
    elif x < -14.0:
        t = (-14.0 - x) / 11.0
        return 6.45 + 0.55 * (t * t)
    return 6.45


def create_lofted_ship_hull(col, mats, parent):
    """Build smooth flared hull shell, bulwarks, hull strakes, and jagged breach opening."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()

    x_stations = [-25.0 + i * (50.0 / 40.0) for i in range(41)]
    # Ensure exact stations around breach [-2.85, +2.85]
    x_stations = sorted(set([round(x, 3) for x in x_stations] + [-2.85, 2.85]))
    # Smooth 7-point cross-section profile per side (keel -> bilge -> sheer -> gunwale)
    z_fracs = [0.0, 0.10, 0.24, 0.42, 0.62, 0.82, 1.0]

    rings_outer = []
    for xi, x in enumerate(x_stations):
        z_top = _ship_sheer_z(x)
        z_bot = -1.45 if -21.0 <= x <= 21.0 else -0.55
        if x > 22.0:
            z_bot = -0.35 + (x - 22.0) * 0.65  # raked bow forefoot
        elif x < -22.5:
            z_bot = 0.85 + (-22.5 - x) * 0.55  # stern counter cutaway

        pts = []
        # Starboard/Port full perimeter ring (2 * 5 + 2 gunwale inner lip steps = 12 verts per station)
        # Port/North (+Y) side down to keel, then Starboard/South (-Y) side up to sheer
        for f in reversed(z_fracs):
            z = z_bot + f * (z_top - z_bot)
            hb = _ship_half_beam(x, z)
            pts.append(bm.verts.new((x, hb, z)))
        # Centerline keel vertex
        pts.append(bm.verts.new((x, 0.0, z_bot - 0.18)))
        for f in z_fracs:
            z = z_bot + f * (z_top - z_bot)
            hb = _ship_half_beam(x, z)
            pts.append(bm.verts.new((x, -hb, z)))
        rings_outer.append((x, pts, z_top))

    # Connect hull outer skin quads, leaving the -Y breach doorway open (X in [-2.85, +2.85], lower-to-mid -Y indices 9..14)
    n_ring = len(z_fracs) * 2 + 1
    for i in range(len(rings_outer) - 1):
        x0, r0, _ = rings_outer[i]
        x1, r1, _ = rings_outer[i + 1]
        xc = 0.5 * (x0 + x1)
        in_breach_x = (-2.85 <= xc <= 2.85)
        for j in range(n_ring - 1):
            # -Y breach opening is above lower bilge on -Y side
            if in_breach_x and j >= len(z_fracs) + 3:
                continue
            f = bm.faces.new((r0[j], r1[j], r1[j + 1], r0[j + 1]))
            for lp in f.loops:
                lp[uv_layer].uv = (lp.vert.co.x * 0.18, lp.vert.co.z * 0.22)

    # Cap transom stern & stem knife-edge cleanly
    for end_idx, rev in ((0, True), (-1, False)):
        _, ring_end, _ = rings_outer[end_idx]
        verts = list(reversed(ring_end)) if rev else ring_end
        f = bm.faces.new(verts)
        for lp in f.loops:
            lp[uv_layer].uv = (lp.vert.co.y * 0.25, lp.vert.co.z * 0.25)

    # Solidify hull shell thickness slightly inward/outward using deck flange plates
    # Fore & Aft main deck plating (leaving Cargo Hold center X in [-10.4, +10.4], Y in [-6.3, +6.3] open)
    for i in range(len(rings_outer) - 1):
        x0, r0, _ = rings_outer[i]
        x1, r1, _ = rings_outer[i + 1]
        xc = 0.5 * (x0 + x1)
        if abs(xc) >= 10.6:
            f = bm.faces.new((r0[0], r0[-1], r1[-1], r1[0]))
            for lp in f.loops:
                lp[uv_layer].uv = (lp.vert.co.x * 0.2, lp.vert.co.y * 0.2)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("Shell_Ship_LoftedHull")
    bm.to_mesh(mesh)
    bm.free()

    hull_obj = bpy.data.objects.new("Shell_Ship_LoftedHull", mesh)
    hull_obj.data.materials.append(mats["Mat_Ship_HullRusted"])
    link_obj(hull_obj, col, parent)

    # Welded Horizontal Hull Strakes & Gunwale Bulwark Coamings
    for sz in (2.2, 4.4, 6.25):
        bm_s = bmesh.new()
        for side_s in (-1.0, 1.0):
            pts_strip = []
            for xi in range(0, 29, 2):
                x = -24.5 + xi * (49.0 / 28.0)
                if side_s < 0 and (-3.2 <= x <= 3.2) and sz > 1.0:
                    continue
                hb = _ship_half_beam(x, sz) + 0.08
                pts_strip.append((x, side_s * hb))
            for k in range(len(pts_strip) - 1):
                xa, ya = pts_strip[k]
                xb, yb = pts_strip[k + 1]
                if abs(xb - xa) > 4.2:
                    continue
                v0 = bm_s.verts.new((xa, ya, sz - 0.10))
                v1 = bm_s.verts.new((xb, yb, sz - 0.10))
                v2 = bm_s.verts.new((xb, yb, sz + 0.10))
                v3 = bm_s.verts.new((xa, ya, sz + 0.10))
                bm_s.faces.new((v0, v1, v2, v3))
        bmesh.ops.solidify(bm_s, geom=list(bm_s.faces), thickness=0.12)
        bmesh.ops.recalc_face_normals(bm_s, faces=bm_s.faces)
        apply_box_uv(bm_s, scale=0.35)
        m_str = bpy.data.meshes.new(f"Trim_HullStrake_{sz:.1f}")
        bm_s.to_mesh(m_str)
        bm_s.free()
        o_str = bpy.data.objects.new(f"Trim_HullStrake_{sz:.1f}", m_str)
        o_str.data.materials.append(mats["Mat_Ship_DeckSteel"])
        link_obj(o_str, col, parent)

    # Torn jagged steel shards framing the -Y breach (strictly outside X in [-2.35, +2.35])
    shard_specs = [
        ("Trim_BreachShard_L1", -3.4, -2.55, -7.75, -7.25, 2.0, 4.3, 18.0),
        ("Trim_BreachShard_L2", -3.2, -2.50, -7.70, -7.20, 4.1, 6.2, -14.0),
        ("Trim_BreachShard_R1", 2.55, 3.4, -7.75, -7.25, 2.0, 4.5, -16.0),
        ("Trim_BreachShard_R2", 2.50, 3.2, -7.70, -7.20, 4.3, 6.2, 12.0),
        ("Trim_BreachShard_Top", -2.9, 2.9, -7.80, -7.25, 5.4, 6.45, 0.0),
    ]
    for sname, x0, x1, y0, y1, z0, z1, tilt_deg in shard_specs:
        create_box(sname, col, mats, "Mat_Ship_HullRusted", x0, x1, y0, y1, z0, z1, bevel_w=0.02, parent=parent, rot_euler=(0.0, math.radians(tilt_deg), 0.0))


def create_corrugated_container(name: str, col, mats, mat_name: str, center, yaw_deg: float, roll_deg: float, parent, breached: bool = False):
    """6.2m x 2.5m x 2.6m weathered corrugated steel shipping container."""
    c_root = create_empty(name, col, center, rot_euler=(math.radians(roll_deg), 0.0, math.radians(yaw_deg)), parent=parent)
    hx, hy, hz = 3.1, 1.25, 2.6
    # Corner posts & structural frame
    for sx in (-hx + 0.09, hx - 0.09):
        for sy in (-hy + 0.09, hy - 0.09):
            create_box(f"{name}_Post_{sx:.1f}_{sy:.1f}", col, mats, mat_name, sx - 0.09, sx + 0.09, sy - 0.09, sy + 0.09, 0.0, hz, bevel_w=0.015, parent=c_root)
    create_box(f"{name}_Roof", col, mats, mat_name, -hx, hx, -hy, hy, hz - 0.12, hz, bevel_w=0.02, parent=c_root)
    create_box(f"{name}_Floor", col, mats, "Mat_Ship_DeckSteel", -hx, hx, -hy, hy, 0.0, 0.14, bevel_w=0.02, parent=c_root)
    if not breached:
        create_box(f"{name}_EndA", col, mats, mat_name, -hx, -hx + 0.14, -hy + 0.12, hy - 0.12, 0.14, hz - 0.12, bevel_w=0.015, parent=c_root)
        create_box(f"{name}_EndB", col, mats, mat_name, hx - 0.14, hx, -hy + 0.12, hy - 0.12, 0.14, hz - 0.12, bevel_w=0.015, parent=c_root)
    else:
        create_box(f"{name}_EndA", col, mats, mat_name, -hx, -hx + 0.14, -hy + 0.12, hy - 0.12, 0.14, hz - 0.12, bevel_w=0.015, parent=c_root)
        # Half-open cargo doors on +X end
        create_box(f"{name}_DoorL", col, mats, mat_name, hx - 0.08, hx + 0.08, -hy + 0.14, -0.05, 0.14, hz - 0.14, bevel_w=0.01, pivot=(hx, -hy + 0.14, hz * 0.5), parent=c_root, rot_euler=(0.0, 0.0, math.radians(-105.0)))
        create_box(f"{name}_DoorR", col, mats, mat_name, hx - 0.08, hx + 0.08, 0.05, hy - 0.14, 0.14, hz - 0.14, bevel_w=0.01, pivot=(hx, hy - 0.14, hz * 0.5), parent=c_root, rot_euler=(0.0, 0.0, math.radians(48.0)))

    # Real sinusoidal corrugated side walls (14 ribs each side)
    bm = bmesh.new()
    ribs = 28
    for side_y in (-hy + 0.06, hy - 0.06):
        pts_bot, pts_top = [], []
        for k in range(ribs + 1):
            t = k / ribs
            px = -hx + 0.16 + t * (2.0 * hx - 0.32)
            ripple = (0.045 if side_y < 0 else -0.045) * (1.0 if k % 2 == 0 else -1.0)
            pts_bot.append(bm.verts.new((px, side_y + ripple, 0.14)))
            pts_top.append(bm.verts.new((px, side_y + ripple, hz - 0.12)))
        for k in range(ribs):
            bm.faces.new((pts_bot[k], pts_bot[k + 1], pts_top[k + 1], pts_top[k]))
    bmesh.ops.solidify(bm, geom=list(bm.faces), thickness=0.04)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=0.4)
    m_cor = bpy.data.meshes.new(f"{name}_Corrugated")
    bm.to_mesh(m_cor)
    bm.free()
    o_cor = bpy.data.objects.new(f"{name}_Corrugated", m_cor)
    o_cor.data.materials.append(mats[mat_name])
    link_obj(o_cor, col, c_root)


def add_anchor_chain(name: str, col, mats, start_pt, end_pt, link_count: int, parent):
    """Build hanging rusted stud-link anchor chain with alternating rotated beveled link rings."""
    bm = bmesh.new()
    v0, v1 = Vector(start_pt), Vector(end_pt)
    for k in range(link_count):
        t = k / max(1, link_count - 1)
        pos = v0.lerp(v1, t) + Vector((0.0, -0.35 * math.sin(t * math.pi), -0.45 * math.sin(t * math.pi)))
        rot_ang = (math.pi * 0.5) if (k % 2 == 0) else 0.0
        rot_m = Matrix.Translation(pos) @ Matrix.Rotation(rot_ang, 4, "Z") @ Matrix.Rotation(math.radians(18.0), 4, "X")
        # Octagonal torus-like link formed cleanly from 12 segments around an oval
        segs = 12
        rx, rz = 0.14, 0.22
        tube_r = 0.044
        rings = []
        for s in range(segs):
            a = (2.0 * math.pi * s) / segs
            p = Vector((rx * math.cos(a), 0.0, rz * math.sin(a)))
            tangent = Vector((-rx * math.sin(a), 0.0, rz * math.cos(a))).normalized()
            normal = Vector((math.cos(a), 0.0, math.sin(a))).normalized()
            binorm = Vector((0.0, 1.0, 0.0))
            sub_ring = []
            for ts in range(6):
                ta = (2.0 * math.pi * ts) / 6.0
                off = normal * (tube_r * math.cos(ta)) + binorm * (tube_r * math.sin(ta))
                sub_ring.append(bm.verts.new(rot_m @ (p + off)))
            rings.append(sub_ring)
        for s in range(segs):
            r_a, r_b = rings[s], rings[(s + 1) % segs]
            for ts in range(6):
                nts = (ts + 1) % 6
                bm.faces.new((r_a[ts], r_b[ts], r_b[nts], r_a[nts]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=0.8)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats["Mat_Ship_HullRusted"])
    link_obj(obj, col, parent)


def add_deck_railing_span(name: str, col, mats, p0, p1, posts: int, broken_mask: set[int], parent):
    """Multi-bar industrial deck stanchion railing along gunwale or catwalk."""
    v0, v1 = Vector(p0), Vector(p1)
    bm = bmesh.new()
    valid_pts = []
    for i in range(posts):
        if i in broken_mask:
            continue
        t = i / max(1, posts - 1)
        pt = v0.lerp(v1, t)
        lean = 0.14 if (i % 4 == 3) else 0.0
        top = pt + Vector((0.0, lean, 1.08))
        valid_pts.append((pt, top, i))
        # Post column
        bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation((pt + top) * 0.5) @ Matrix.Diagonal((0.055, 0.055, 1.08, 1.0)))

    for k in range(len(valid_pts) - 1):
        pt_a, top_a, idx_a = valid_pts[k]
        pt_b, top_b, idx_b = valid_pts[k + 1]
        if idx_b - idx_a > 1:
            continue  # broken gap!
        for rail_h in (0.52, 1.04):
            ra = pt_a + Vector((0.0, (top_a.y - pt_a.y) * rail_h, rail_h))
            rb = pt_b + Vector((0.0, (top_b.y - pt_b.y) * rail_h, rail_h))
            diff = rb - ra
            length = diff.length
            if length > 0.05:
                rot = diff.normalized().to_track_quat("Z", "Y").to_matrix().to_4x4()
                bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation((ra + rb) * 0.5) @ rot @ Matrix.Diagonal((0.045, 0.045, length, 1.0)))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=0.8)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats["Mat_Ship_DeckSteel"])
    link_obj(obj, col, parent)


def add_ship_nameplate(name: str, col, mats, center, yaw_deg: float, pitch_deg: float, parent):
    """UV-mapped hull nameplate quad (0..1 UVs -> Mat_Ship_SSHorizonName)."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()
    hw, hh = 2.6, 0.65
    v0 = bm.verts.new((-hw, 0.0, -hh))
    v1 = bm.verts.new((hw, 0.0, -hh))
    v2 = bm.verts.new((hw, 0.0, hh))
    v3 = bm.verts.new((-hw, 0.0, hh))
    f = bm.faces.new((v0, v1, v2, v3))
    for lp, uv in zip(f.loops, [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]):
        lp[uv_layer].uv = uv
    bmesh.ops.solidify(bm, geom=[f], thickness=0.06)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats["Mat_Ship_SSHorizonName"])
    obj.location = Vector(center)
    obj.rotation_euler = (math.radians(pitch_deg), 0.0, math.radians(yaw_deg))
    link_obj(obj, col, parent)


def add_cargo_crane(name: str, col, mats, base_pos, boom_yaw_deg: float, parent):
    crane = create_empty(name, col, base_pos, rot_euler=(0.0, 0.0, math.radians(boom_yaw_deg)), parent=parent)
    create_cylinder(f"{name}_Pedestal", col, mats, "Mat_Hazard_YellowBlack", (0.0, 0.0, 2.2), 0.92, 0.78, 4.4, segments=14, parent=crane)
    create_box(f"{name}_MachineryHouse", col, mats, "Mat_Hazard_YellowBlack", -1.35, 1.25, -1.05, 1.05, 4.4, 6.4, bevel_w=0.05, parent=crane)
    create_box(f"{name}_OperatorCab", col, mats, "Mat_Ship_DeckSteel", 0.3, 1.55, -1.55, -0.75, 4.5, 6.3, bevel_w=0.03, parent=crane)
    create_box(f"{name}_CabGlass", col, mats, "Mat_Glass_Shattered", 1.48, 1.60, -1.45, -0.85, 5.0, 6.1, bevel_w=0.01, parent=crane)
    create_strut(f"{name}_MastPost", col, mats, "Mat_Ship_HullRusted", (-0.6, 0.0, 6.4), (-0.9, 0.0, 8.8), thickness=0.28, parent=crane)
    create_strut(f"{name}_MainBoom", col, mats, "Mat_Ship_HullRusted", (0.7, 0.0, 5.2), (10.5, 0.0, 12.6), thickness=0.42, parent=crane)
    create_strut(f"{name}_LuffPiston", col, mats, "Mat_Ship_DeckSteel", (-0.8, 0.0, 8.6), (9.8, 0.0, 12.3), thickness=0.09, parent=crane)
    create_strut(f"{name}_HoistCable", col, mats, "Mat_Metal_Scorched", (10.3, 0.0, 12.4), (10.3, 0.0, 6.8), thickness=0.06, parent=crane)
    create_box(f"{name}_HookBlock", col, mats, "Mat_Hazard_YellowBlack", 9.95, 10.65, -0.25, 0.25, 6.2, 6.9, bevel_w=0.02, parent=crane)


def build_ss_horizon(mats):
    col = make_collection("04_AbandonedShip_SSHorizon")

    # Outer listing hull (12 deg around X) — lower keel kept strictly below Cargo Hold floor (Z=2.20m)
    hull_tilt = create_empty("Hull_Listing_12deg", col, (0.0, 0.0, 0.35), rot_euler=(math.radians(12.0), 0.0, 0.0))

    # 1. Curved Flared Lofted Hull, Strakes, Rudder, Propeller & Torn Breach Shards
    create_lofted_ship_hull(col, mats, hull_tilt)
    create_box("Trim_Ship_Rudder", col, mats, "Mat_Ship_HullRusted", -24.8, -22.8, -0.22, 0.22, -0.8, 2.2, bevel_w=0.03, parent=hull_tilt, rot_euler=(0.0, 0.0, math.radians(-18.0)))
    create_cylinder("Trim_Ship_PropHub", col, mats, "Mat_Ship_HullRusted", (-22.2, 0.0, 0.6), 0.45, 0.28, 1.3, segments=12, parent=hull_tilt, rot_euler=(0.0, math.radians(90.0), 0.0))
    for b_idx in range(4):
        ang = b_idx * 90.0 + 25.0
        create_box(f"Trim_Ship_PropBlade_{b_idx}", col, mats, "Mat_Ship_HullRusted", -22.5, -22.2, -0.22, 0.22, 0.0, 1.15, bevel_w=0.02, parent=hull_tilt, rot_euler=(math.radians(ang), 0.0, math.radians(18.0)))

    # Non-blocking outer collision blocks well outside the [-10, +10] x [-6, +6] Cargo Hold arena
    create_box("Hull_Ship_BowBlock", col, mats, "Mat_Ship_HullRusted", 11.2, 23.8, -4.2, 4.2, -0.6, 6.3, bevel_w=0.08, parent=hull_tilt)
    create_box("Hull_Ship_SternBlock", col, mats, "Mat_Ship_HullRusted", -24.2, -11.2, -5.6, 5.6, -0.6, 6.2, bevel_w=0.08, parent=hull_tilt)

    # 2. Forecastle, Hawsepipes, Hanging Anchor Chains, Windlass, Bollards & Nameplates
    create_box("Prop_Ship_Forecastle", col, mats, "Mat_Ship_DeckSteel", 14.5, 24.4, -3.8, 3.8, 6.45, 8.2, bevel_w=0.06, parent=hull_tilt)
    for side_s, tag in ((-1.0, "Stbd"), (1.0, "Port")):
        create_cylinder(f"Trim_Hawsepipe_{tag}", col, mats, "Mat_Ship_DeckSteel", (20.8, side_s * 3.1, 6.8), 0.34, 0.34, 0.7, segments=12, parent=hull_tilt, rot_euler=(math.radians(side_s * 55.0), math.radians(25.0), 0.0))
        add_anchor_chain(f"Trim_AnchorChain_{tag}", col, mats, (20.9, side_s * 3.25, 6.7), (21.3, side_s * 3.65, -0.4), 19, hull_tilt)
        create_box(f"Trim_AnchorFluke_{tag}", col, mats, "Mat_Metal_Scorched", 20.6, 22.0, side_s * 3.55 - 0.3, side_s * 3.55 + 0.3, -0.5, 0.5, bevel_w=0.03, parent=hull_tilt, rot_euler=(0.0, math.radians(15.0), 0.0))
        create_cylinder(f"Trim_BowBollard_{tag}", col, mats, "Mat_Ship_DeckSteel", (19.5, side_s * 2.4, 8.5), 0.20, 0.20, 0.65, segments=10, parent=hull_tilt)
    create_cylinder("Trim_ForecastleWindlass", col, mats, "Mat_Ship_DeckSteel", (18.4, 0.0, 8.65), 0.55, 0.55, 2.2, segments=12, parent=hull_tilt, rot_euler=(math.radians(90.0), 0.0, 0.0))

    # Readable hull nameplates on both sides of the flared bow ("SS HORIZON - IMO 784291")
    hb_np = _ship_half_beam(15.5, 6.1) + 0.16
    add_ship_nameplate("Prop_Ship_Nameplate_Stbd", col, mats, (15.5, -hb_np, 6.15), yaw_deg=24.0, pitch_deg=-6.0, parent=hull_tilt)
    add_ship_nameplate("Prop_Ship_Nameplate_Port", col, mats, (15.5, hb_np, 6.15), yaw_deg=156.0, pitch_deg=-6.0, parent=hull_tilt)

    # 3. Tall 22m Rusted Forward Mast + Crow's Nest + Radar Cross-Arm + Stay Cables + Distress Beacon Slot
    create_cylinder("Prop_Ship_ForwardMast", col, mats, "Mat_Ship_HullRusted", (16.2, 0.0, 19.0), 0.42, 0.14, 22.0, segments=12, parent=hull_tilt)
    create_cylinder("Trim_MastCrowsNest", col, mats, "Mat_Ship_DeckSteel", (16.2, 0.0, 19.8), 1.05, 0.90, 1.15, segments=12, parent=hull_tilt)
    create_box("Trim_MastYardarm", col, mats, "Mat_Ship_DeckSteel", 16.05, 16.35, -3.6, 3.6, 25.2, 25.45, bevel_w=0.02, parent=hull_tilt)
    create_box("Trim_MastRadarArm", col, mats, "Mat_Hazard_YellowBlack", 15.95, 16.45, -1.8, 1.8, 28.4, 28.68, bevel_w=0.02, parent=hull_tilt)
    create_cylinder("Trim_MastBeaconHousing", col, mats, "Mat_Emissive_Warning", (16.2, 0.0, 30.05), 0.22, 0.18, 0.42, segments=10, parent=hull_tilt)
    create_empty("Ship_Masthead_BeaconPos", col, (16.2, 0.0, 30.4), parent=hull_tilt)
    for stay_pt in ((22.8, 0.0, 8.2), (14.6, -4.8, 6.6), (14.6, 4.8, 6.6), (11.2, -6.2, 6.6), (11.2, 6.2, 6.6)):
        create_strut(f"Trim_MastStay_{stay_pt[1]:.1f}_{stay_pt[0]:.0f}", col, mats, "Mat_Metal_Scorched", (16.2, 0.0, 27.6), stay_pt, thickness=0.045, parent=hull_tilt)

    # 4. Multi-Tier Weathered Aft Superstructure / Bridge (X = -23.5..-12.5)
    create_box("Prop_Ship_DeckhouseT1", col, mats, "Mat_Ship_DeckSteel", -23.4, -12.6, -5.8, 5.8, 6.45, 9.4, bevel_w=0.05, parent=hull_tilt)
    create_box("Prop_Ship_DeckhouseT2", col, mats, "Mat_Ship_HullRusted", -22.4, -13.4, -5.2, 5.2, 9.4, 12.2, bevel_w=0.05, parent=hull_tilt)
    create_box("Prop_Ship_BridgeCabin", col, mats, "Mat_Ship_DeckSteel", -21.2, -13.6, -4.8, 4.8, 12.2, 14.9, bevel_w=0.04, parent=hull_tilt)
    # Bridge wings extending past superstructure + eyebrow visor + roof
    create_box("Prop_Ship_BridgeWings", col, mats, "Mat_Ship_HullRusted", -17.4, -13.8, -7.8, 7.8, 12.15, 12.55, bevel_w=0.03, parent=hull_tilt)
    create_box("Roof_Ship_Bridge", col, mats, "Mat_Ship_DeckSteel", -21.6, -13.0, -5.2, 5.2, 14.9, 15.35, bevel_w=0.04, parent=hull_tilt)
    # Recessed Shattered Bridge Windows & Vertical Mullions
    create_box("Glass_Ship_Bridge", col, mats, "Mat_Glass_Shattered", -13.68, -13.52, -4.3, 4.3, 13.0, 14.4, bevel_w=0.01, parent=hull_tilt)
    for my in (-4.4, -2.2, 0.0, 2.2, 4.4):
        create_box(f"Trim_BridgeMullion_{my:.1f}", col, mats, "Mat_Ship_DeckSteel", -13.72, -13.42, my - 0.12, my + 0.12, 12.8, 14.6, bevel_w=0.01, parent=hull_tilt)
    # Bridge Roof Radar Mast & Floodlight Housings
    create_cylinder("Trim_BridgeRadarMast", col, mats, "Mat_Ship_DeckSteel", (-17.5, 0.0, 17.2), 0.30, 0.14, 3.8, segments=10, parent=hull_tilt)
    create_box("Trim_BridgeRadarBar", col, mats, "Mat_Hazard_YellowBlack", -17.7, -17.3, -1.6, 1.6, 18.8, 19.1, bevel_w=0.02, parent=hull_tilt, rot_euler=(0.0, 0.0, math.radians(32.0)))
    # Portholes along accommodation tiers
    for side_y in (-5.85, 5.85):
        for px in (-21.0, -18.5, -16.0, -14.0):
            create_cylinder(f"Trim_Porthole_{side_y:.0f}_{px:.0f}", col, mats, "Mat_Metal_Scorched", (px, side_y, 8.1), 0.28, 0.28, 0.18, segments=10, parent=hull_tilt, rot_euler=(math.radians(90.0), 0.0, 0.0))
    # Tilted Smokestack Funnel + Dual Exhaust Uptake Pipes
    create_cylinder("Trim_Ship_Funnel", col, mats, "Mat_Hazard_YellowBlack", (-20.2, 0.0, 17.4), 1.45, 1.08, 4.6, segments=16, parent=hull_tilt, rot_euler=(0.0, math.radians(-10.0), 0.0))
    create_cylinder("Trim_FunnelExhaust1", col, mats, "Mat_Metal_Scorched", (-20.5, -0.45, 19.8), 0.26, 0.24, 1.1, segments=10, parent=hull_tilt, rot_euler=(0.0, math.radians(-10.0), 0.0))
    create_cylinder("Trim_FunnelExhaust2", col, mats, "Mat_Metal_Scorched", (-20.5, 0.45, 19.8), 0.26, 0.24, 1.1, segments=10, parent=hull_tilt, rot_euler=(0.0, math.radians(-10.0), 0.0))
    # Exterior Companionway Stairs & Lifeboat Davits
    create_strut("Trim_AftStair1", col, mats, "Mat_Ship_DeckSteel", (-12.5, -4.8, 6.45), (-14.8, -4.8, 9.4), thickness=0.35, parent=hull_tilt)
    create_strut("Trim_AftStair2", col, mats, "Mat_Ship_DeckSteel", (-13.3, 4.8, 9.4), (-15.5, 4.8, 12.2), thickness=0.35, parent=hull_tilt)
    for side_s, tag in ((-1.0, "Stbd"), (1.0, "Port")):
        for dx in (-20.5, -17.5):
            create_strut(f"Trim_DavitArm_{tag}_{dx:.0f}", col, mats, "Mat_Ship_HullRusted", (dx, side_s * 5.2, 9.5), (dx, side_s * 6.8, 12.0), thickness=0.22, parent=hull_tilt)
            create_strut(f"Trim_DavitCable_{tag}_{dx:.0f}", col, mats, "Mat_Metal_Scorched", (dx, side_s * 6.75, 12.0), (dx, side_s * 6.75, 8.2), thickness=0.05, parent=hull_tilt)

    # 5. Main Deck: 2 Detailed Cranes, 4 Corrugated Shipping Containers, Stanchion Railings, Winches & Bollards
    add_cargo_crane("Prop_Ship_Crane_Fwd", col, mats, (12.4, 0.0, 6.45), boom_yaw_deg=-138.0, parent=hull_tilt)
    add_cargo_crane("Prop_Ship_Crane_Aft", col, mats, (-10.8, -3.8, 6.45), boom_yaw_deg=35.0, parent=hull_tilt)

    create_corrugated_container("Prop_Ship_Container1", col, mats, "Mat_Container_Teal", (14.4, -3.2, 6.45), yaw_deg=4.0, roll_deg=0.0, parent=hull_tilt, breached=True)
    create_corrugated_container("Prop_Ship_Container2", col, mats, "Mat_Container_Rust", (14.6, 2.2, 6.45), yaw_deg=-2.0, roll_deg=0.0, parent=hull_tilt, breached=False)
    create_corrugated_container("Prop_Ship_Container3", col, mats, "Mat_Container_Rust", (14.5, 2.3, 9.05), yaw_deg=7.0, roll_deg=4.0, parent=hull_tilt, breached=False)
    create_corrugated_container("Prop_Ship_Container4", col, mats, "Mat_Container_Teal", (-11.2, 3.2, 6.45), yaw_deg=86.0, roll_deg=-6.0, parent=hull_tilt, breached=True)

    # Deck Stanchion Railings (with broken/damaged gaps)
    add_deck_railing_span("Trim_Rail_Port", col, mats, (-12.5, 7.25, 6.45), (14.5, 6.95, 6.65), 14, {5, 6, 11}, hull_tilt)
    add_deck_railing_span("Trim_Rail_StbdAft", col, mats, (-12.5, -7.25, 6.45), (-3.5, -7.25, 6.45), 6, {3}, hull_tilt)
    add_deck_railing_span("Trim_Rail_StbdFwd", col, mats, (3.5, -7.25, 6.45), (14.5, -6.95, 6.65), 7, {2}, hull_tilt)
    add_deck_railing_span("Trim_Rail_BridgeWingS", col, mats, (-13.9, -7.6, 12.55), (-13.9, -4.8, 12.55), 4, set(), hull_tilt)
    add_deck_railing_span("Trim_Rail_BridgeWingN", col, mats, (-13.9, 4.8, 12.55), (-13.9, 7.6, 12.55), 4, set(), hull_tilt)
    add_deck_railing_span("Trim_Rail_ForecastleS", col, mats, (14.6, -3.7, 8.2), (24.0, -0.9, 8.2), 7, {4}, hull_tilt)
    add_deck_railing_span("Trim_Rail_ForecastleN", col, mats, (14.6, 3.7, 8.2), (24.0, 0.9, 8.2), 7, {2}, hull_tilt)

    # Slung battered Lifeboat on Port davits
    create_cylinder("Trim_Lifeboat_Hull", col, mats, "Mat_LifeRing_Orange", (-19.0, 6.75, 8.45), 0.75, 0.45, 4.2, segments=14, parent=hull_tilt, rot_euler=(0.0, math.radians(90.0), 0.0))

    # Deck Cargo Hatch Coamings, Winches & Mooring Bollards
    create_box("Prop_Ship_FwdHatch", col, mats, "Mat_Ship_DeckSteel", 4.0, 9.2, -3.5, 3.5, 6.45, 7.35, bevel_w=0.04, parent=hull_tilt)
    create_cylinder("Trim_DeckWinch_1", col, mats, "Mat_Metal_Scorched", (10.5, -5.2, 6.85), 0.42, 0.42, 1.4, segments=10, parent=hull_tilt, rot_euler=(math.radians(90.0), 0.0, 0.0))
    create_cylinder("Trim_DeckWinch_2", col, mats, "Mat_Metal_Scorched", (-12.2, 5.2, 6.85), 0.42, 0.42, 1.4, segments=10, parent=hull_tilt, rot_euler=(math.radians(90.0), 0.0, 0.0))

    # 6. LEVEL WALKABLE CARGO HOLD ARENA (20m x 12m x 4.8m clear: X in [-10, 10], Y in [-6, 6], floor Z = 2.20m)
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
    # Split hold ceiling with recessed skylight grate frame (center gap lets moonlight/sunbeams hit hold floor)
    create_box("Roof_Hold_W", col, mats, "Mat_Ship_DeckSteel", -10.6, -2.2, -6.5, 6.5, z_hceil, z_hceil + 0.35, bevel_w=0.04)
    create_box("Roof_Hold_E", col, mats, "Mat_Ship_DeckSteel", 2.2, 10.6, -6.5, 6.5, z_hceil, z_hceil + 0.35, bevel_w=0.04)
    create_box("Roof_Hold_S", col, mats, "Mat_Ship_DeckSteel", -2.3, 2.3, -6.5, -2.0, z_hceil, z_hceil + 0.35, bevel_w=0.04)
    create_box("Roof_Hold_N", col, mats, "Mat_Ship_DeckSteel", -2.3, 2.3, 2.0, 6.5, z_hceil, z_hceil + 0.35, bevel_w=0.04)
    for gx in (-1.4, -0.5, 0.5, 1.4):
        create_box(f"Trim_HoldSkylightBar_{gx:.1f}", col, mats, "Mat_Ship_HullRusted", gx - 0.06, gx + 0.06, -2.1, 2.1, z_hceil + 0.08, z_hceil + 0.24, bevel_w=0.01)

    # Structural hull ribs, overhead pipes, catwalk + safety railing (Z = 5.0m, leaves arena floor completely clear)
    for rx in (-6.5, -3.25, 0.0, 3.25, 6.5):
        create_box(f"Trim_HoldRib_{rx:.2f}", col, mats, "Mat_Ship_HullRusted", rx - 0.16, rx + 0.16, 5.75, 6.0, z_hold, z_hceil)
        create_box(f"Trim_HoldRibW_{rx:.2f}", col, mats, "Mat_Ship_HullRusted", rx - 0.14, rx + 0.14, -6.0, -5.8, z_hold, z_hceil)
    create_box("Catwalk_Hold_N", col, mats, "Mat_Ship_DeckSteel", -9.8, 9.8, 4.5, 5.95, 4.95, 5.15, bevel_w=0.02)
    add_deck_railing_span("Trim_CatwalkRail", col, mats, (-9.7, 4.55, 5.15), (9.7, 4.55, 5.15), 11, {4}, None)
    create_cylinder("Trim_HoldPipe_1", col, mats, "Mat_Ship_HullRusted", (0.0, 5.65, 6.4), 0.14, 0.14, 19.4, segments=10, rot_euler=(0.0, math.radians(90.0), 0.0))
    create_cylinder("Trim_HoldPipe_2", col, mats, "Mat_Metal_Scorched", (0.0, -5.65, 6.4), 0.11, 0.11, 19.4, segments=10, rot_euler=(0.0, math.radians(90.0), 0.0))

    # Walkable Steel Boarding Ramp (3.8m wide, gentle +6.87 deg upward toward breach (-5.8, Z=2.20) from dry beach (-17.0, Z=0.85))
    create_box("Ramp_Ship_Boarding", col, mats, "Mat_Ship_DeckSteel", -1.9, 1.9, -17.05, -5.75, 1.225, 1.525, bevel_w=0.03, pivot=(0.0, -11.4, 1.375), rot_euler=(math.radians(6.87), 0.0, 0.0))
    for cx_curb in (-1.98, 1.98):
        create_box(f"Trim_RampCurb_{cx_curb:.1f}", col, mats, "Mat_Hazard_YellowBlack", cx_curb - 0.07, cx_curb + 0.07, -17.05, -5.75, 1.485, 1.745, bevel_w=0.01, pivot=(cx_curb, -11.4, 1.615), rot_euler=(math.radians(6.87), 0.0, 0.0))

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


# ==============================================================================
# 6. COASTAL BREADCRUMBS (CAVE 2 -> SHIP COVE)
# ==============================================================================
def build_coastal_breadcrumbs(mats):
    col = make_collection("06_Coastal_Breadcrumbs")

    # Kit A: Splintered Washed-Up Cargo Crate at (0, 0, 0)
    crate_root = create_empty("Kit_WashedCrate", col, (0, 0, 0))
    create_box("Crate_Washed_Body", col, mats, "Mat_Bark_Jungle", -0.68, 0.68, -0.52, 0.52, 0.0, 0.92, bevel_w=0.025, parent=crate_root)
    create_box("Trim_Crate_LidBroken", col, mats, "Mat_Bark_Jungle", -0.72, 0.55, -0.56, 0.56, 0.90, 1.02, bevel_w=0.02, parent=crate_root, rot_euler=(math.radians(-14.0), math.radians(8.0), 0.0))
    create_box("Trim_Crate_Splinter1", col, mats, "Mat_Bark_Jungle", 0.5, 1.3, 0.2, 0.42, 0.0, 0.08, bevel_w=0.01, parent=crate_root, rot_euler=(0.0, 0.0, math.radians(34.0)))

    # Kit B: Rusted Oil Drum at (6, 0, 0)
    drum_root = create_empty("Kit_RustedOilDrum", col, (6, 0, 0))
    create_cylinder("Prop_OilDrum_Body", col, mats, "Mat_Container_Rust", (0.0, 0.0, 0.46), 0.30, 0.30, 0.92, segments=14, bevel_w=0.015, parent=drum_root)
    for rz in (0.30, 0.62):
        create_cylinder(f"Trim_OilDrum_Rib_{rz:.2f}", col, mats, "Mat_Ship_HullRusted", (0.0, 0.0, rz), 0.32, 0.32, 0.05, segments=14, bevel_w=0.005, parent=drum_root)

    # Kit C: Faded Orange Life Ring at (12, 0, 0)
    ring_root = create_empty("Kit_LifeRing", col, (12, 0, 0))
    bm_lr = bmesh.new()
    segs, t_segs = 18, 8
    R, r_t = 0.36, 0.095
    rings = []
    for s in range(segs):
        a = (2.0 * math.pi * s) / segs
        center_pt = Vector((R * math.cos(a), R * math.sin(a), r_t))
        n_v = Vector((math.cos(a), math.sin(a), 0.0))
        b_v = Vector((0.0, 0.0, 1.0))
        sub = [bm_lr.verts.new(center_pt + n_v * (r_t * math.cos(2 * math.pi * ts / t_segs)) + b_v * (r_t * math.sin(2 * math.pi * ts / t_segs))) for ts in range(t_segs)]
        rings.append(sub)
    for s in range(segs):
        ra, rb = rings[s], rings[(s + 1) % segs]
        for ts in range(t_segs):
            nts = (ts + 1) % t_segs
            bm_lr.faces.new((ra[ts], rb[ts], rb[nts], ra[nts]))
    bmesh.ops.recalc_face_normals(bm_lr, faces=bm_lr.faces)
    apply_box_uv(bm_lr, scale=0.8)
    m_lr = bpy.data.meshes.new("Prop_LifeRing_Torus")
    bm_lr.to_mesh(m_lr)
    bm_lr.free()
    o_lr = bpy.data.objects.new("Prop_LifeRing_Torus", m_lr)
    o_lr.data.materials.append(mats["Mat_LifeRing_Orange"])
    link_obj(o_lr, col, ring_root)
    for band_deg in (0, 90):
        create_box(f"Trim_LifeRingStrap_{band_deg}", col, mats, "Mat_Canvas_Tattered", -0.47, 0.47, -0.05, 0.05, 0.0, 0.21, bevel_w=0.01, parent=ring_root, rot_euler=(0.0, 0.0, math.radians(band_deg)))

    # Kit D: Rotted Timber Pier Piling at (18, 0, 0)
    pile_root = create_empty("Kit_PierPiling", col, (18, 0, 0))
    create_cylinder("Prop_Pier_PostL", col, mats, "Mat_Bark_Jungle", (-1.1, 0.0, 1.6), 0.22, 0.17, 3.2, segments=10, bevel_w=0.02, parent=pile_root, rot_euler=(math.radians(4.0), math.radians(-3.0), 0.0))
    create_cylinder("Prop_Pier_PostR", col, mats, "Mat_Bark_Jungle", (1.1, 0.0, 1.4), 0.21, 0.16, 2.8, segments=10, bevel_w=0.02, parent=pile_root, rot_euler=(math.radians(-5.0), math.radians(4.0), 0.0))
    create_box("Trim_Pier_CrossBeam", col, mats, "Mat_Bark_Jungle", -1.4, 1.4, -0.14, 0.14, 1.95, 2.22, bevel_w=0.02, parent=pile_root)
    create_box("Trim_Pier_BrokenPlank1", col, mats, "Mat_Bark_Jungle", -1.2, 0.2, -0.6, 0.5, 2.22, 2.30, bevel_w=0.01, parent=pile_root, rot_euler=(0.0, 0.0, math.radians(-8.0)))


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
        mesh_smooth_type="FACE",
        bake_space_transform=False,
    )
    print(
        f"Exported {col_name:26s} -> {out_fbx.name:36s} | "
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
    build_coastal_breadcrumbs(mats)

    BLEND_OUT.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))
    print(f"Saved blend file: {BLEND_OUT} ({BLEND_OUT.stat().st_size} bytes)")

    exports = [
        ("01_Parachute_Landing", FBX_DIR / "Landmark_Parachute_Landing.fbx"),
        ("02_CrashedPlane_Aegis4", FBX_DIR / "Landmark_CrashedPlane_Aegis4.fbx"),
        ("03_Cave_ModularKit", FBX_DIR / "Landmark_Cave_ModularKit.fbx"),
        ("04_AbandonedShip_SSHorizon", FBX_DIR / "Landmark_AbandonedShip_SSHorizon.fbx"),
        ("05_Exploration_Props", FBX_DIR / "Landmark_Exploration_Props.fbx"),
        ("06_Coastal_Breadcrumbs", FBX_DIR / "Landmark_Coastal_Breadcrumbs.fbx"),
    ]
    for cname, fpath in exports:
        export_collection_fbx(cname, fpath)

    print("ALL 6 LANDMARK & COASTAL BREADCRUMB FBX MODELS BUILT AND EXPORTED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
