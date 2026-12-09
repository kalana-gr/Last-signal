"""
Build all 5 large multi-room Outpost-09 structures in Blender with rich
architectural realism, apply Box UV projections and beveled edges, save
BlenderFiles/KoraAtoll_Assets.blend, and export each collection as FBX to
Assets/_Project/Models/Buildings/.

Conventions:
- 1 Blender unit = 1 meter
- Z = 0 at bottom-center of every building
- Static architectural parts are separate axis-aligned solid meshes so Unity
  can add tight BoxColliders without ever obstructing doorways or hallways.
- Interactive parts (doors, sliding blast doors, vent flaps, dish pivot, etc.)
  have their object origin placed directly at their hinge/slide/rotation pivot.
- FBX export: Scale 1.0, Apply Scalings = FBX_SCALE_ALL, -Z Forward, Y Up.
"""

import math
from pathlib import Path
import bpy
import bmesh
from mathutils import Vector, Matrix


REPO_ROOT = Path(r"c:\Users\MSI\Documents\Antigravity\unity game")
BLEND_OUT = REPO_ROOT / "BlenderFiles" / "KoraAtoll_Assets.blend"
FBX_DIR = REPO_ROOT / "Assets" / "_Project" / "Models" / "Buildings"
POSTER_TEX = REPO_ROOT / "Assets" / "_Project" / "Textures" / "Buildings" / "Poster_Outpost1987.png"


MAT_DEFS = {
    "Mat_Concrete_Weathered": (0.44, 0.43, 0.40, 1.0),
    "Mat_Concrete_Interior": (0.56, 0.55, 0.51, 1.0),
    "Mat_Metal_Rusted": (0.36, 0.22, 0.16, 1.0),
    "Mat_Steel_Dark": (0.16, 0.18, 0.20, 1.0),
    "Mat_Hazard_YellowBlack": (0.82, 0.62, 0.10, 1.0),
    "Mat_Glass_Shattered": (0.52, 0.72, 0.76, 0.45),
    "Mat_Wood_Weathered": (0.34, 0.24, 0.15, 1.0),
    "Mat_Emissive_Status": (0.15, 0.95, 0.35, 1.0),
    "Mat_Poster_Outpost1987": (0.82, 0.80, 0.72, 1.0),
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
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = rgba
            if "Metal" in name or "Steel" in name:
                bsdf.inputs["Metallic"].default_value = 0.85
                bsdf.inputs["Roughness"].default_value = 0.55
            elif "Glass" in name:
                bsdf.inputs["Roughness"].default_value = 0.15
                bsdf.inputs["Alpha"].default_value = 0.45
            elif "Emissive" in name:
                bsdf.inputs["Emission Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
                bsdf.inputs["Emission Strength"].default_value = 3.0
            else:
                bsdf.inputs["Roughness"].default_value = 0.78
        if name == "Mat_Poster_Outpost1987" and POSTER_TEX.exists():
            nt = mat.node_tree
            tex_node = nt.nodes.new("ShaderNodeTexImage")
            tex_node.image = bpy.data.images.load(str(POSTER_TEX), check_existing=True)
            if bsdf:
                nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])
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


def apply_planar_front_uv(bm: bmesh.types.BMesh, width: float, height: float):
    uv_layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            u = (co.x / max(width, 1e-4)) + 0.5
            v = (co.z / max(height, 1e-4)) + 0.5
            loop[uv_layer].uv = (u, v)


def create_box(
    name: str,
    col: bpy.types.Collection,
    mats: dict[str, bpy.types.Material],
    mat_name: str,
    x0: float,
    x1: float,
    y0: float,
    y1: float,
    z0: float,
    z1: float,
    bevel_w: float = 0.03,
    pivot: tuple[float, float, float] | None = None,
    parent: bpy.types.Object | None = None,
    planar_uv: bool = False,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
) -> bpy.types.Object:
    sx = abs(x1 - x0)
    sy = abs(y1 - y0)
    sz = abs(z1 - z0)
    cx = 0.5 * (x0 + x1)
    cy = 0.5 * (y0 + y1)
    cz = 0.5 * (z0 + z1)

    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=bm.verts)

    max_bev = min(sx, sy, sz) * 0.14
    bw = min(bevel_w, max_bev)
    if bw >= 0.004:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=bw,
            segments=1,
            affect="EDGES",
            clamp_overlap=True,
        )

    if planar_uv:
        apply_planar_front_uv(bm, sx, sz)
        if pivot is None:
            bmesh.ops.translate(bm, verts=bm.verts, vec=(cx, cy, cz))
        else:
            bmesh.ops.translate(bm, verts=bm.verts, vec=(cx - pivot[0], cy - pivot[1], cz - pivot[2]))
    else:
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
    col: bpy.types.Collection,
    mats: dict[str, bpy.types.Material],
    mat_name: str,
    center: tuple[float, float, float],
    radius: float,
    height: float,
    segments: int = 16,
    bevel_w: float = 0.02,
    pivot: tuple[float, float, float] | None = None,
    parent: bpy.types.Object | None = None,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
) -> bpy.types.Object:
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=radius,
        radius2=radius,
        depth=height,
    )
    if bevel_w >= 0.005 and radius > 0.08:
        cap_edges = [e for e in bm.edges if abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-4]
        if cap_edges:
            bmesh.ops.bevel(bm, geom=cap_edges, offset=min(bevel_w, radius * 0.2), segments=1, affect="EDGES", clamp_overlap=True)

    if pivot is None:
        bmesh.ops.translate(bm, verts=bm.verts, vec=Vector(center))
    else:
        bmesh.ops.translate(bm, verts=bm.verts, vec=Vector(center) - Vector(pivot))
    apply_box_uv(bm, scale=0.4)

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


def create_strut(
    name: str,
    col: bpy.types.Collection,
    mats: dict[str, bpy.types.Material],
    mat_name: str,
    p0: tuple[float, float, float],
    p1: tuple[float, float, float],
    thickness: float = 0.14,
    parent: bpy.types.Object | None = None,
) -> bpy.types.Object:
    v0 = Vector(p0)
    v1 = Vector(p1)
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


def create_empty(name: str, col: bpy.types.Collection, loc: tuple[float, float, float] = (0, 0, 0), parent=None):
    emp = bpy.data.objects.new(name, None)
    emp.location = Vector(loc)
    link_obj(emp, col, parent)
    return emp


def create_parabolic_dish(
    name: str,
    col: bpy.types.Collection,
    mats: dict[str, bpy.types.Material],
    mat_name: str,
    diameter: float = 3.5,
    depth: float = 0.62,
    rings: int = 7,
    segs: int = 24,
    parent: bpy.types.Object | None = None,
    local_offset: tuple[float, float, float] = (0.0, 0.0, 0.0),
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
) -> bpy.types.Object:
    """Build a solid thin-walled concave parabolic radar reflector dish facing -Y."""
    r_max = diameter * 0.5
    bm = bmesh.new()

    def build_shell(z_offset: float, flip: bool):
        center_v = bm.verts.new((0.0, 0.0, z_offset))
        ring_verts = []
        for ri in range(1, rings + 1):
            frac = ri / rings
            r = r_max * frac
            z = depth * (frac * frac) + z_offset
            rv = []
            for si in range(segs):
                ang = (2.0 * math.pi * si) / segs
                rv.append(bm.verts.new((r * math.cos(ang), r * math.sin(ang), z)))
            ring_verts.append(rv)

        for si in range(segs):
            ns = (si + 1) % segs
            verts = (center_v, ring_verts[0][ns], ring_verts[0][si]) if flip else (center_v, ring_verts[0][si], ring_verts[0][ns])
            bm.faces.new(verts)
        for ri in range(1, rings):
            for si in range(segs):
                ns = (si + 1) % segs
                a, b, c, d = ring_verts[ri - 1][si], ring_verts[ri - 1][ns], ring_verts[ri][ns], ring_verts[ri][si]
                bm.faces.new((a, d, c, b) if flip else (a, b, c, d))
        return ring_verts[-1]

    front_rim = build_shell(0.0, flip=False)
    back_rim = build_shell(-0.08, flip=True)
    for si in range(segs):
        ns = (si + 1) % segs
        bm.faces.new((front_rim[si], back_rim[si], back_rim[ns], front_rim[ns]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=0.4)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mats[mat_name])
    obj.location = Vector(local_offset)
    obj.rotation_euler = rot_euler
    link_obj(obj, col, parent)
    return obj


# ==============================================================================
# ARCHITECTURAL REALISM HELPERS
# ==============================================================================
def add_wall_with_openings(
    prefix: str,
    col: bpy.types.Collection,
    mats: dict[str, bpy.types.Material],
    mat_wall: str,
    axis: str,  # "X" or "Y"
    fixed_coord: float,
    thickness: float,
    start: float,
    end: float,
    z_floor: float,
    z_top: float,
    openings: list[dict],
    parent: bpy.types.Object | None = None,
    is_exterior: bool = False,
    outward_sign: float = 1.0,
):
    ops = sorted(openings, key=lambda o: o["a"])
    cursor = start
    half_t = thickness * 0.5

    def emit_box(name, s0, s1, c0, c1, zb, zt, mat=mat_wall, bev=0.03):
        if s1 - s0 < 0.02 or zt - zb < 0.02:
            return
        if axis == "X":
            create_box(name, col, mats, mat, s0, s1, c0, c1, zb, zt, bevel_w=bev, parent=parent)
        else:
            create_box(name, col, mats, mat, c0, c1, s0, s1, zb, zt, bevel_w=bev, parent=parent)

    idx = 0
    for op in ops:
        oa, ob, oz0, oz1 = op["a"], op["b"], op["z0"], op["z1"]
        if oa > cursor + 0.02:
            emit_box(f"Wall_{prefix}_Seg{idx}", cursor, oa, fixed_coord - half_t, fixed_coord + half_t, z_floor, z_top)
            idx += 1

        if oz0 > z_floor + 0.02:
            emit_box(f"Sill_{prefix}_Op{idx}", oa, ob, fixed_coord - half_t, fixed_coord + half_t, z_floor, oz0)
            emit_box(
                f"Trim_Sill_{prefix}_{idx}", oa - 0.08, ob + 0.08,
                fixed_coord - half_t - 0.08, fixed_coord + half_t + 0.08,
                oz0 - 0.07, oz0 + 0.03, mat="Mat_Steel_Dark", bev=0.015,
            )

        if z_top > oz1 + 0.02:
            emit_box(f"Lintel_{prefix}_Op{idx}", oa, ob, fixed_coord - half_t, fixed_coord + half_t, oz1, z_top)

        if is_exterior:
            # Recessed concrete window/door surround jambs & header
            ext_a = fixed_coord + outward_sign * (half_t + 0.04)
            ext_b = fixed_coord + outward_sign * (half_t + 0.14)
            c_min, c_max = min(ext_a, ext_b), max(ext_a, ext_b)
            emit_box(f"Trim_Header_{prefix}_{idx}", oa - 0.12, ob + 0.12, c_min, c_max, oz1, min(z_top, oz1 + 0.14), mat="Mat_Steel_Dark", bev=0.015)
            emit_box(f"Trim_JambL_{prefix}_{idx}", oa - 0.12, oa + 0.02, c_min, c_max, oz0, oz1, mat="Mat_Steel_Dark", bev=0.01)
            emit_box(f"Trim_JambR_{prefix}_{idx}", ob - 0.02, ob + 0.12, c_min, c_max, oz0, oz1, mat="Mat_Steel_Dark", bev=0.01)

            if op.get("kind") == "door":
                # Overhanging steel rain canopy + 45 deg diagonal support struts
                can_c0 = fixed_coord + outward_sign * half_t
                can_c1 = fixed_coord + outward_sign * (half_t + 1.55)
                cc_min, cc_max = min(can_c0, can_c1), max(can_c0, can_c1)
                can_z = min(z_top - 0.15, oz1 + 0.25)
                emit_box(f"Trim_Canopy_{prefix}_{idx}", oa - 0.45, ob + 0.45, cc_min, cc_max, can_z, can_z + 0.10, mat="Mat_Steel_Dark", bev=0.02)
                for s_name, s_pos in (("L", oa - 0.30), ("R", ob + 0.30)):
                    p_wall = (s_pos, fixed_coord + outward_sign * half_t, can_z - 0.85) if axis == "X" else (fixed_coord + outward_sign * half_t, s_pos, can_z - 0.85)
                    p_tip = (s_pos, fixed_coord + outward_sign * (half_t + 1.30), can_z) if axis == "X" else (fixed_coord + outward_sign * (half_t + 1.30), s_pos, can_z)
                    create_strut(f"Brace_Canopy_{prefix}_{idx}_{s_name}", col, mats, "Mat_Metal_Rusted", p_wall, p_tip, thickness=0.08, parent=parent)

        if op.get("kind") == "window":
            emit_box(f"Glass_{prefix}_{idx}", oa + 0.06, oa + (ob - oa) * 0.48, fixed_coord - 0.02, fixed_coord + 0.02, oz0 + 0.06, oz1 - 0.10, mat="Mat_Glass_Shattered", bev=0.005)
            # Metal louvers or security bars
            bars = max(2, int((ob - oa) / 0.38))
            for bi in range(1, bars):
                bp = oa + (ob - oa) * (bi / bars)
                emit_box(f"Trim_Bar_{prefix}_{idx}_{bi}", bp - 0.025, bp + 0.025, fixed_coord - 0.04, fixed_coord + 0.04, oz0 + 0.02, oz1 - 0.02, mat="Mat_Metal_Rusted", bev=0.005)
            # Horizontal louver slats on upper third
            emit_box(f"Trim_Louver_{prefix}_{idx}", oa + 0.04, ob - 0.04, fixed_coord - 0.05, fixed_coord + 0.05, oz1 - 0.32, oz1 - 0.25, mat="Mat_Steel_Dark", bev=0.005)

        cursor = ob
        idx += 1

    if end > cursor + 0.02:
        emit_box(f"Wall_{prefix}_Seg{idx}", cursor, end, fixed_coord - half_t, fixed_coord + half_t, z_floor, z_top)

    # Vertical concrete pilasters every 4.0m along exterior walls (skipping openings)
    if is_exterior:
        span_pos = start + 2.0
        p_idx = 0
        while span_pos < end - 1.5:
            blocked = any((op["a"] - 0.55) <= span_pos <= (op["b"] + 0.55) for op in ops)
            if not blocked:
                pa = fixed_coord + outward_sign * (half_t - 0.02)
                pb = fixed_coord + outward_sign * (half_t + 0.24)
                c_min, c_max = min(pa, pb), max(pa, pb)
                emit_box(f"Trim_Pilaster_{prefix}_{p_idx}", span_pos - 0.18, span_pos + 0.18, c_min, c_max, z_floor, z_top, mat=mat_wall, bev=0.025)
            span_pos += 4.0
            p_idx += 1


def add_exterior_ac_and_conduits(
    prefix: str,
    col: bpy.types.Collection,
    mats: dict[str, bpy.types.Material],
    axis: str,
    wall_face: float,
    outward_sign: float,
    coords: list[float],
    z_floor: float,
    z_top: float,
):
    """Mount exterior AC condenser boxes, junction boxes, and vertical/horizontal steel conduit runs."""
    for i, s in enumerate(coords):
        c0 = wall_face + outward_sign * 0.02
        c1 = wall_face + outward_sign * 0.52
        c_min, c_max = min(c0, c1), max(c0, c1)
        if axis == "X":
            create_box(f"Trim_Ext_AC_{prefix}_{i}", col, mats, "Mat_Steel_Dark", s - 0.42, s + 0.42, c_min, c_max, z_floor + 1.85, z_floor + 2.55, bevel_w=0.02)
            create_box(f"Trim_Ext_ACFan_{prefix}_{i}", col, mats, "Mat_Metal_Rusted", s - 0.24, s + 0.24, c_max - 0.02 if outward_sign > 0 else c_min - 0.03, c_max + 0.03 if outward_sign > 0 else c_min + 0.02, z_floor + 1.98, z_floor + 2.42, bevel_w=0.01)
            create_box(f"Trim_ConduitV_{prefix}_{i}", col, mats, "Mat_Metal_Rusted", s + 0.52, s + 0.58, min(wall_face, wall_face + outward_sign * 0.08), max(wall_face, wall_face + outward_sign * 0.08), z_floor + 0.15, z_top - 0.15, bevel_w=0.01)
            create_box(f"Trim_Ext_JBox_{prefix}_{i}", col, mats, "Mat_Hazard_YellowBlack", s + 0.45, s + 0.72, min(wall_face, wall_face + outward_sign * 0.16), max(wall_face, wall_face + outward_sign * 0.16), z_floor + 1.25, z_floor + 1.65, bevel_w=0.01)
        else:
            create_box(f"Trim_Ext_AC_{prefix}_{i}", col, mats, "Mat_Steel_Dark", c_min, c_max, s - 0.42, s + 0.42, z_floor + 1.85, z_floor + 2.55, bevel_w=0.02)
            create_box(f"Trim_Ext_ACFan_{prefix}_{i}", col, mats, "Mat_Metal_Rusted", c_max - 0.02 if outward_sign > 0 else c_min - 0.03, c_max + 0.03 if outward_sign > 0 else c_min + 0.02, s - 0.24, s + 0.24, z_floor + 1.98, z_floor + 2.42, bevel_w=0.01)
            create_box(f"Trim_ConduitV_{prefix}_{i}", col, mats, "Mat_Metal_Rusted", min(wall_face, wall_face + outward_sign * 0.08), max(wall_face, wall_face + outward_sign * 0.08), s + 0.52, s + 0.58, z_floor + 0.15, z_top - 0.15, bevel_w=0.01)
            create_box(f"Trim_Ext_JBox_{prefix}_{i}", col, mats, "Mat_Hazard_YellowBlack", min(wall_face, wall_face + outward_sign * 0.16), max(wall_face, wall_face + outward_sign * 0.16), s + 0.45, s + 0.72, z_floor + 1.25, z_floor + 1.65, bevel_w=0.01)


def add_roof_parapet_and_machinery(
    prefix: str,
    col: bpy.types.Collection,
    mats: dict[str, bpy.types.Material],
    x0: float,
    x1: float,
    y0: float,
    y1: float,
    z_ceil: float,
    roof_h: float = 0.35,
    overhang: float = 0.55,
    ibeam_count: int = 4,
    ladder_side: str = "N",  # "N", "S", "E", "W"
    ladder_coord: float = 0.0,
    chiller_count: int = 2,
):
    z_roof_top = z_ceil + roof_h
    parapet_h = 0.48

    # Main Roof Slab
    create_box(
        f"Roof_{prefix}", col, mats, "Mat_Concrete_Weathered",
        x0 - overhang, x1 + overhang, y0 - overhang, y1 + overhang, z_ceil, z_roof_top,
        bevel_w=0.04,
    )
    create_box(
        f"Trim_Fascia_{prefix}", col, mats, "Mat_Steel_Dark",
        x0 - overhang - 0.05, x1 + overhang + 0.05, y0 - overhang - 0.05, y1 + overhang + 0.05,
        z_roof_top - 0.12, z_roof_top + 0.04, bevel_w=0.02,
    )

    # Raised Concrete Parapet Walls (0.45m+) + Metal Coping Trim
    pt = 0.24
    create_box(f"Parapet_{prefix}_N", col, mats, "Mat_Concrete_Weathered", x0 - 0.15, x1 + 0.15, y1 - pt, y1 + 0.05, z_roof_top, z_roof_top + parapet_h, bevel_w=0.025)
    create_box(f"Parapet_{prefix}_S", col, mats, "Mat_Concrete_Weathered", x0 - 0.15, x1 + 0.15, y0 - 0.05, y0 + pt, z_roof_top, z_roof_top + parapet_h, bevel_w=0.025)
    create_box(f"Parapet_{prefix}_W", col, mats, "Mat_Concrete_Weathered", x0 - 0.05, x0 + pt, y0 + pt, y1 - pt, z_roof_top, z_roof_top + parapet_h, bevel_w=0.025)
    create_box(f"Parapet_{prefix}_E", col, mats, "Mat_Concrete_Weathered", x1 - pt, x1 + 0.05, y0 + pt, y1 - pt, z_roof_top, z_roof_top + parapet_h, bevel_w=0.025)

    # Metal Coping Caps on parapets
    create_box(f"Trim_ParapetCap_{prefix}_N", col, mats, "Mat_Steel_Dark", x0 - 0.18, x1 + 0.18, y1 - pt - 0.03, y1 + 0.08, z_roof_top + parapet_h, z_roof_top + parapet_h + 0.06, bevel_w=0.01)
    create_box(f"Trim_ParapetCap_{prefix}_S", col, mats, "Mat_Steel_Dark", x0 - 0.18, x1 + 0.18, y0 - 0.08, y0 + pt + 0.03, z_roof_top + parapet_h, z_roof_top + parapet_h + 0.06, bevel_w=0.01)
    create_box(f"Trim_ParapetCap_{prefix}_W", col, mats, "Mat_Steel_Dark", x0 - 0.08, x0 + pt + 0.03, y0 + pt, y1 - pt, z_roof_top + parapet_h, z_roof_top + parapet_h + 0.06, bevel_w=0.01)
    create_box(f"Trim_ParapetCap_{prefix}_E", col, mats, "Mat_Steel_Dark", x1 - pt - 0.03, x1 + 0.08, y0 + pt, y1 - pt, z_roof_top + parapet_h, z_roof_top + parapet_h + 0.06, bevel_w=0.01)

    # Rooftop HVAC Chiller Boxes, Cooling Fans & External Ducting Runs
    cx_mid = 0.5 * (x0 + x1)
    cy_mid = 0.5 * (y0 + y1)
    for ci in range(chiller_count):
        hx = x0 + (x1 - x0) * (0.28 + 0.44 * (ci / max(1, chiller_count - 1))) if chiller_count > 1 else cx_mid - 2.0
        hy = cy_mid + (2.5 if ci % 2 == 0 else -2.5)
        create_box(f"Prop_Roof_HVAC_{prefix}_{ci}", col, mats, "Mat_Steel_Dark", hx - 1.35, hx + 1.35, hy - 0.95, hy + 0.95, z_roof_top, z_roof_top + 1.15, bevel_w=0.03)
        create_cylinder(f"Trim_Roof_FanShroud_{prefix}_{ci}", col, mats, "Mat_Metal_Rusted", (hx, hy, z_roof_top + 1.24), 0.56, 0.18, bevel_w=0.015)
        create_box(f"Trim_Roof_FanBladeA_{prefix}_{ci}", col, mats, "Mat_Hazard_YellowBlack", hx - 0.45, hx + 0.45, hy - 0.06, hy + 0.06, z_roof_top + 1.28, z_roof_top + 1.34, bevel_w=0.005)
        create_box(f"Trim_Roof_FanBladeB_{prefix}_{ci}", col, mats, "Mat_Hazard_YellowBlack", hx - 0.06, hx + 0.06, hy - 0.45, hy + 0.45, z_roof_top + 1.28, z_roof_top + 1.34, bevel_w=0.005)
        # External ventilation duct run connecting HVAC unit toward roof center
        create_box(f"Duct_Roof_{prefix}_{ci}", col, mats, "Mat_Metal_Rusted", min(hx, cx_mid) - 0.3, max(hx, cx_mid) + 0.3, hy - 0.28, hy + 0.28, z_roof_top + 0.25, z_roof_top + 0.75, bevel_w=0.02)

    # Rooftop Solar / Antenna Mast Frame
    ax = x1 - 3.2
    ay = y1 - 3.0
    create_box(f"Trim_Roof_SolarBase_{prefix}", col, mats, "Mat_Steel_Dark", ax - 1.4, ax + 1.4, ay - 0.9, ay + 0.9, z_roof_top, z_roof_top + 0.25)
    create_box(f"Trim_Roof_SolarPanel_{prefix}", col, mats, "Mat_Glass_Shattered", ax - 1.3, ax + 1.3, ay - 0.8, ay + 0.8, z_roof_top + 0.45, z_roof_top + 0.55, bevel_w=0.01, rot_euler=(math.radians(24.0), 0.0, 0.0))
    create_cylinder(f"Trim_Roof_AntennaMast_{prefix}", col, mats, "Mat_Steel_Dark", (x0 + 2.6, y1 - 2.4, z_roof_top + 2.2), 0.07, 4.4)
    create_box(f"Trim_Roof_AntennaCross_{prefix}", col, mats, "Mat_Hazard_YellowBlack", x0 + 1.8, x0 + 3.4, y1 - 2.45, y1 - 2.35, z_roof_top + 3.8, z_roof_top + 3.9, bevel_w=0.01)

    # Caged Roof-Access Ladder on exterior side
    z_top_lad = z_roof_top + parapet_h + 0.95
    if ladder_side in ("N", "S"):
        ly = (y1 + overhang + 0.18) if ladder_side == "N" else (y0 - overhang - 0.18)
        create_box(f"Ladder_RailL_{prefix}", col, mats, "Mat_Steel_Dark", ladder_coord - 0.32, ladder_coord - 0.25, ly - 0.04, ly + 0.04, 0.40, z_top_lad, bevel_w=0.01)
        create_box(f"Ladder_RailR_{prefix}", col, mats, "Mat_Steel_Dark", ladder_coord + 0.25, ladder_coord + 0.32, ly - 0.04, ly + 0.04, 0.40, z_top_lad, bevel_w=0.01)
        zr = 0.75
        ri = 0
        while zr < z_top_lad - 0.2:
            create_box(f"Ladder_Rung_{prefix}_{ri}", col, mats, "Mat_Metal_Rusted", ladder_coord - 0.26, ladder_coord + 0.26, ly - 0.025, ly + 0.025, zr - 0.02, zr + 0.02, bevel_w=0.005)
            if zr >= 2.2 and ri % 3 == 0:
                cy_off = 0.36 if ladder_side == "N" else -0.36
                create_box(f"Ladder_Cage_{prefix}_{ri}", col, mats, "Mat_Steel_Dark", ladder_coord - 0.42, ladder_coord + 0.42, min(ly, ly + cy_off * 1.4), max(ly, ly + cy_off * 1.4), zr - 0.03, zr + 0.03, bevel_w=0.005)
            zr += 0.36
            ri += 1
    else:
        lx = (x1 + overhang + 0.18) if ladder_side == "E" else (x0 - overhang - 0.18)
        create_box(f"Ladder_RailL_{prefix}", col, mats, "Mat_Steel_Dark", lx - 0.04, lx + 0.04, ladder_coord - 0.32, ladder_coord - 0.25, 0.40, z_top_lad, bevel_w=0.01)
        create_box(f"Ladder_RailR_{prefix}", col, mats, "Mat_Steel_Dark", lx - 0.04, lx + 0.04, ladder_coord + 0.25, ladder_coord + 0.32, 0.40, z_top_lad, bevel_w=0.01)
        zr = 0.75
        ri = 0
        while zr < z_top_lad - 0.2:
            create_box(f"Ladder_Rung_{prefix}_{ri}", col, mats, "Mat_Metal_Rusted", lx - 0.025, lx + 0.025, ladder_coord - 0.26, ladder_coord + 0.26, zr - 0.02, zr + 0.02, bevel_w=0.005)
            if zr >= 2.2 and ri % 3 == 0:
                cx_off = 0.36 if ladder_side == "E" else -0.36
                create_box(f"Ladder_Cage_{prefix}_{ri}", col, mats, "Mat_Steel_Dark", min(lx, lx + cx_off * 1.4), max(lx, lx + cx_off * 1.4), ladder_coord - 0.42, ladder_coord + 0.42, zr - 0.03, zr + 0.03, bevel_w=0.005)
            zr += 0.36
            ri += 1

    # Interior Ceiling Realism: Flanged Steel I-Beams, Cable Trays, Recessed Fluorescent Lights
    for i in range(ibeam_count):
        ty = y0 + (y1 - y0) * ((i + 0.5) / ibeam_count)
        # Top flange, vertical web, bottom flange
        create_box(f"Truss_IBeamWeb_{prefix}_{i}", col, mats, "Mat_Steel_Dark", x0 + 0.25, x1 - 0.25, ty - 0.04, ty + 0.04, z_ceil - 0.34, z_ceil - 0.06, bevel_w=0.008)
        create_box(f"Truss_IBeamBot_{prefix}_{i}", col, mats, "Mat_Steel_Dark", x0 + 0.25, x1 - 0.25, ty - 0.14, ty + 0.14, z_ceil - 0.38, z_ceil - 0.32, bevel_w=0.01)
        # Recessed fluorescent light fixture along alternating beams
        if i % 2 == 0:
            lx_mid = cx_mid
            create_box(f"Trim_LightHousing_{prefix}_{i}", col, mats, "Mat_Steel_Dark", lx_mid - 1.35, lx_mid + 1.35, ty + 0.35, ty + 0.65, z_ceil - 0.12, z_ceil, bevel_w=0.01)
            create_box(f"Trim_LightTube_{prefix}_{i}", col, mats, "Mat_Emissive_Status", lx_mid - 1.20, lx_mid + 1.20, ty + 0.42, ty + 0.58, z_ceil - 0.15, z_ceil - 0.11, bevel_w=0.005)

    # Overhead Cable Tray running N-S
    create_box(f"Trim_CableTray_{prefix}", col, mats, "Mat_Metal_Rusted", cx_mid - 0.42, cx_mid + 0.42, y0 + 0.5, y1 - 0.5, z_ceil - 0.52, z_ceil - 0.42, bevel_w=0.01)


def add_industrial_desk(name: str, col, mats, cx: float, cy: float, z_fl: float, w: float = 2.0, d: float = 0.95, h: float = 0.80, rot_z: float = 0.0, rot_x: float = 0.0):
    desk_root = create_empty(f"Desk_{name}", col, (cx, cy, z_fl))
    if abs(rot_z) > 1e-4 or abs(rot_x) > 1e-4:
        desk_root.rotation_euler = (rot_x, 0.0, rot_z)
    # Desktop
    create_box(f"Desk_{name}_Top", col, mats, "Mat_Wood_Weathered", -w * 0.5, w * 0.5, -d * 0.5, d * 0.5, h - 0.08, h, bevel_w=0.02, parent=desk_root)
    # 4 steel legs
    for sx in (-w * 0.45, w * 0.45):
        for sy in (-d * 0.42, d * 0.42):
            create_box(f"Trim_DeskLeg_{name}_{sx:.1f}_{sy:.1f}", col, mats, "Mat_Steel_Dark", sx - 0.04, sx + 0.04, sy - 0.04, sy + 0.04, 0.0, h - 0.08, bevel_w=0.008, parent=desk_root)
    # Modesty panel
    create_box(f"Trim_DeskPanel_{name}", col, mats, "Mat_Metal_Rusted", -w * 0.44, w * 0.44, d * 0.36, d * 0.42, 0.15, h - 0.10, bevel_w=0.01, parent=desk_root)


def add_shelving_rack(name: str, col, mats, x0: float, x1: float, y0: float, y1: float, z_fl: float, h: float = 2.2):
    for ix, sx in enumerate((x0 + 0.05, x1 - 0.05)):
        for iy, sy in enumerate((y0 + 0.05, y1 - 0.05)):
            create_box(f"Trim_RackPost_{name}_{ix}_{iy}", col, mats, "Mat_Steel_Dark", sx - 0.04, sx + 0.04, sy - 0.04, sy + 0.04, z_fl, z_fl + h, bevel_w=0.008)
    for si in range(4):
        sz = z_fl + 0.25 + si * ((h - 0.35) / 3.0)
        create_box(f"Rack_{name}_Shelf{si}", col, mats, "Mat_Metal_Rusted", x0, x1, y0, y1, sz, sz + 0.06, bevel_w=0.01)


# ==============================================================================
# 1. OUTPOST PERIMETER & GATE KIT
# ==============================================================================
def build_perimeter_and_gate(mats: dict[str, bpy.types.Material]):
    col = make_collection("01_Perimeter_And_Gate")

    # Kit A: Main Gate at origin (0, 0, 0)
    gate_root = create_empty("Kit_MainGate", col, (0, 0, 0))
    create_box("Plinth_Gate_L", col, mats, "Mat_Concrete_Weathered", -5.4, -3.9, -0.9, 0.9, 0.0, 4.7, parent=gate_root)
    create_box("Plinth_Gate_R", col, mats, "Mat_Concrete_Weathered", 3.9, 5.4, -0.9, 0.9, 0.0, 4.7, parent=gate_root)
    create_box("Trim_Gate_BumperL", col, mats, "Mat_Hazard_YellowBlack", -5.5, -3.8, -0.95, 0.95, 0.0, 0.65, bevel_w=0.02, parent=gate_root)
    create_box("Trim_Gate_BumperR", col, mats, "Mat_Hazard_YellowBlack", 3.8, 5.5, -0.95, 0.95, 0.0, 0.65, bevel_w=0.02, parent=gate_root)
    create_box("Wall_Gate_ArchBeam", col, mats, "Mat_Steel_Dark", -5.6, 5.6, -0.65, 0.65, 4.3, 5.2, parent=gate_root)
    create_box("Trim_Gate_Hazard", col, mats, "Mat_Hazard_YellowBlack", -4.2, 4.2, -0.68, 0.68, 4.12, 4.34, bevel_w=0.015, parent=gate_root)
    create_box("Plaque_GateSign", col, mats, "Mat_Poster_Outpost1987", -2.2, 2.2, -0.72, -0.64, 4.38, 5.48, bevel_w=0.01, planar_uv=True, parent=gate_root)
    create_cylinder("Trim_Gate_BeaconL", col, mats, "Mat_Emissive_Status", (-4.6, -0.4, 4.9), 0.16, 0.35, parent=gate_root)
    create_cylinder("Trim_Gate_BeaconR", col, mats, "Mat_Emissive_Status", (4.6, -0.4, 4.9), 0.16, 0.35, parent=gate_root)

    create_box("Gate_Door_Left", col, mats, "Mat_Metal_Rusted", -3.9, -0.04, -0.10, 0.10, 0.08, 3.65, bevel_w=0.02, pivot=(-3.9, 0.0, 0.0), parent=gate_root)
    create_box("Gate_Door_Right", col, mats, "Mat_Metal_Rusted", 0.04, 3.9, -0.10, 0.10, 0.08, 3.65, bevel_w=0.02, pivot=(3.9, 0.0, 0.0), parent=gate_root)

    # Kit B: 8m Perimeter Fence Module at (18, 0, 0)
    fence_root = create_empty("Kit_Fence_Module_8m", col, (18, 0, 0))
    create_box("Fence_Base_8m", col, mats, "Mat_Concrete_Weathered", -4.0, 4.0, -0.24, 0.24, 0.0, 0.85, parent=fence_root)
    for px in (-3.85, 0.0, 3.85):
        create_box(f"Post_Fence_{int(px + 10)}", col, mats, "Mat_Steel_Dark", px - 0.11, px + 0.11, -0.11, 0.11, 0.85, 3.55, bevel_w=0.015, parent=fence_root)
        create_box(f"Trim_Fence_Arm_{int(px + 10)}", col, mats, "Mat_Steel_Dark", px - 0.05, px + 0.05, -0.35, 0.05, 3.50, 3.95, bevel_w=0.01, rot_euler=(math.radians(35.0), 0.0, 0.0), parent=fence_root)
    create_box("Fence_Mesh_Panel", col, mats, "Mat_Metal_Rusted", -3.9, 3.9, -0.04, 0.04, 0.85, 3.30, bevel_w=0.01, parent=fence_root)
    create_box("Trim_Fence_TopBar", col, mats, "Mat_Hazard_YellowBlack", -4.0, 4.0, -0.08, 0.08, 3.30, 3.45, bevel_w=0.01, parent=fence_root)

    # Kit C: Corner Watchtower at (34, 0, 0)
    wt_root = create_empty("Kit_Corner_Watchtower", col, (34, 0, 0))
    create_box("Plinth_Watchtower", col, mats, "Mat_Concrete_Weathered", -2.1, 2.1, -2.1, 2.1, 0.0, 0.45, parent=wt_root)
    for lx in (-1.65, 1.65):
        for ly in (-1.65, 1.65):
            create_box(f"Post_WT_{lx}_{ly}", col, mats, "Mat_Steel_Dark", lx - 0.14, lx + 0.14, ly - 0.14, ly + 0.14, 0.45, 7.65, bevel_w=0.02, parent=wt_root)
    create_box("Floor_WT_Deck", col, mats, "Mat_Wood_Weathered", -2.05, 2.05, -2.05, 2.05, 4.8, 5.05, parent=wt_root)
    create_box("Wall_WT_RailN", col, mats, "Mat_Metal_Rusted", -2.0, 2.0, 1.85, 2.0, 5.05, 6.15, bevel_w=0.02, parent=wt_root)
    create_box("Wall_WT_RailS", col, mats, "Mat_Metal_Rusted", -2.0, 2.0, -2.0, -1.85, 5.05, 6.15, bevel_w=0.02, parent=wt_root)
    create_box("Wall_WT_RailW", col, mats, "Mat_Metal_Rusted", -2.0, -1.85, -1.85, 1.85, 5.05, 6.15, bevel_w=0.02, parent=wt_root)
    create_box("Wall_WT_RailE", col, mats, "Mat_Metal_Rusted", 1.85, 2.0, -1.85, 1.85, 5.05, 6.15, bevel_w=0.02, parent=wt_root)
    create_box("Roof_WT_Canopy", col, mats, "Mat_Metal_Rusted", -2.45, 2.45, -2.45, 2.45, 7.5, 7.78, parent=wt_root)

    # Kit D: Floodlight Pole at (46, 0, 0)
    fl_root = create_empty("Kit_Floodlight_Pole", col, (46, 0, 0))
    create_box("Plinth_Flood", col, mats, "Mat_Concrete_Weathered", -0.55, 0.55, -0.55, 0.55, 0.0, 0.50, parent=fl_root)
    create_cylinder("Post_Flood", col, mats, "Mat_Metal_Rusted", (0.0, 0.0, 4.50), 0.14, 8.0, parent=fl_root)
    create_box("Trim_Flood_Arm", col, mats, "Mat_Steel_Dark", -0.95, 0.95, -0.14, 0.14, 8.35, 8.58, bevel_w=0.015, parent=fl_root)
    create_box("Trim_Flood_HeadL", col, mats, "Mat_Emissive_Status", -0.88, -0.35, -0.32, 0.0, 8.15, 8.42, bevel_w=0.01, parent=fl_root)
    create_box("Trim_Flood_HeadR", col, mats, "Mat_Emissive_Status", 0.35, 0.88, -0.32, 0.0, 8.15, 8.42, bevel_w=0.01, parent=fl_root)


# ==============================================================================
# 2. BUILDING 1 — SECURITY WING (18m x 14m x 3.8m)
# ==============================================================================
def build_building1(mats: dict[str, bpy.types.Material]):
    col = make_collection("02_Building1_SecurityWing")
    z_fl = 0.40
    z_ceil = 4.20

    create_box("Plinth_Bldg1", col, mats, "Mat_Concrete_Weathered", -9.35, 9.35, -7.35, 7.35, 0.0, z_fl)
    create_box("Floor_Bldg1", col, mats, "Mat_Concrete_Interior", -9.0, 9.0, -7.0, 7.0, z_fl - 0.05, z_fl + 0.02)

    create_box("Ramp_Bldg1_Main", col, mats, "Mat_Concrete_Weathered", -5.2, -2.8, -8.4, -7.0, 0.0, z_fl)
    create_box("Ramp_Bldg1_Side", col, mats, "Mat_Concrete_Weathered", 9.0, 10.4, 1.8, 4.2, 0.0, z_fl)

    # Exterior Walls with pilasters, recessed window surrounds, canopies & struts
    add_wall_with_openings("B1_S", col, mats, "Mat_Concrete_Weathered", "X", -7.0, 0.30, -9.0, 9.0, z_fl, z_ceil, [
        {"a": -5.0, "b": -3.0, "z0": z_fl, "z1": 3.20, "kind": "door"},
        {"a": 2.5, "b": 6.0, "z0": 1.35, "z1": 2.85, "kind": "window", "barred": True},
    ], is_exterior=True, outward_sign=-1.0)
    add_wall_with_openings("B1_N", col, mats, "Mat_Concrete_Weathered", "X", 7.0, 0.30, -9.0, 9.0, z_fl, z_ceil, [
        {"a": -7.2, "b": -4.6, "z0": 1.35, "z1": 2.85, "kind": "window", "barred": True},
        {"a": 2.8, "b": 6.2, "z0": 1.35, "z1": 2.85, "kind": "window", "barred": True},
    ], is_exterior=True, outward_sign=1.0)
    add_wall_with_openings("B1_W", col, mats, "Mat_Concrete_Weathered", "Y", -9.0, 0.30, -7.0, 7.0, z_fl, z_ceil, [
        {"a": -4.8, "b": -1.8, "z0": 1.35, "z1": 2.85, "kind": "window", "barred": True},
        {"a": 2.0, "b": 5.0, "z0": 1.35, "z1": 2.85, "kind": "window", "barred": True},
    ], is_exterior=True, outward_sign=-1.0)
    add_wall_with_openings("B1_E", col, mats, "Mat_Concrete_Weathered", "Y", 9.0, 0.30, -7.0, 7.0, z_fl, z_ceil, [
        {"a": 2.0, "b": 4.0, "z0": z_fl, "z1": 3.20, "kind": "door"},
    ], is_exterior=True, outward_sign=1.0)

    # Exterior AC condenser boxes & conduits
    add_exterior_ac_and_conduits("B1_S", col, mats, "X", -7.15, -1.0, [0.8, 7.5], z_fl, z_ceil)
    add_exterior_ac_and_conduits("B1_N", col, mats, "X", 7.15, 1.0, [-1.2], z_fl, z_ceil)

    # Interior Partitions (4 connected rooms, 2.8m wide doorways)
    add_wall_with_openings("B1_IntX0", col, mats, "Mat_Concrete_Interior", "Y", 0.0, 0.22, -6.85, 6.85, z_fl, z_ceil, [
        {"a": -5.0, "b": -2.2, "z0": z_fl, "z1": 3.20, "kind": "door"},
        {"a": 2.2, "b": 5.0, "z0": z_fl, "z1": 3.20, "kind": "door"},
    ])
    add_wall_with_openings("B1_IntY0", col, mats, "Mat_Concrete_Interior", "X", 0.0, 0.22, -8.85, 8.85, z_fl, z_ceil, [
        {"a": -7.2, "b": -4.4, "z0": z_fl, "z1": 3.20, "kind": "door"},
        {"a": 3.2, "b": 6.0, "z0": z_fl, "z1": 3.20, "kind": "door"},
    ])

    # Interior floor baseboards (non-blocking trim along exterior walls)
    create_box("Trim_Baseboard_B1_N", col, mats, "Mat_Steel_Dark", -8.85, 8.85, 6.78, 6.86, z_fl, z_fl + 0.16, bevel_w=0.01)
    create_box("Trim_Baseboard_B1_W", col, mats, "Mat_Steel_Dark", -8.86, -8.78, -6.85, 6.85, z_fl, z_fl + 0.16, bevel_w=0.01)

    # Interactive Doors (hinge pivots)
    create_box("Door_Bldg1_Main", col, mats, "Mat_Metal_Rusted", -5.0, -3.0, -7.06, -6.94, z_fl, 3.20, bevel_w=0.02, pivot=(-5.0, -7.0, z_fl))
    create_box("Door_Bldg1_Side", col, mats, "Mat_Metal_Rusted", 8.94, 9.06, 2.0, 4.0, z_fl, 3.20, bevel_w=0.02, pivot=(9.0, 2.0, z_fl))

    # Security Office (NW room)
    add_industrial_desk("B1_Security", col, mats, -6.1, 4.7, z_fl, w=2.2, d=1.0, h=0.80)
    create_box("Cabinet_B1_Files1", col, mats, "Mat_Steel_Dark", -8.6, -7.8, 5.4, 6.5, z_fl, 1.95)
    create_box("Cabinet_B1_Files2", col, mats, "Mat_Steel_Dark", -8.6, -7.8, 4.2, 5.2, z_fl, 1.95)
    create_box("Plaque_Outpost1987", col, mats, "Mat_Poster_Outpost1987", -3.8, -1.6, 6.72, 6.84, 1.70, 2.80, bevel_w=0.01, planar_uv=True)

    # Storage & Locker Bay (NE room)
    add_shelving_rack("B1_S1", col, mats, 2.0, 5.2, 5.6, 6.5, z_fl, h=2.45)
    add_shelving_rack("B1_S2", col, mats, 6.2, 8.5, 5.6, 6.5, z_fl, h=2.45)
    create_box("Locker_B1_Row", col, mats, "Mat_Steel_Dark", 5.8, 8.4, 0.35, 1.15, z_fl, 2.45)

    # Utility / Breaker Closet (SE room)
    create_box("Cabinet_B1_Breaker", col, mats, "Mat_Hazard_YellowBlack", 6.8, 8.6, -5.8, -4.4, z_fl, 2.35)

    add_roof_parapet_and_machinery("Bldg1", col, mats, -9.0, 9.0, -7.0, 7.0, z_ceil, ibeam_count=4, ladder_side="N", ladder_coord=0.2, chiller_count=1)


# ==============================================================================
# 3. BUILDING 2 — OPS COMMAND (24m x 18m x 4.2m)
# ==============================================================================
def build_building2(mats: dict[str, bpy.types.Material]):
    col = make_collection("03_Building2_OpsCommand")
    z_fl = 0.40
    z_ceil = 4.60

    create_box("Plinth_Bldg2", col, mats, "Mat_Concrete_Weathered", -12.35, 12.35, -9.35, 9.35, 0.0, z_fl)
    create_box("Floor_Bldg2", col, mats, "Mat_Concrete_Interior", -12.0, 12.0, -9.0, 9.0, z_fl - 0.05, z_fl + 0.02)
    create_box("Ramp_Bldg2_West", col, mats, "Mat_Concrete_Weathered", -13.6, -12.0, -1.6, 1.6, 0.0, z_fl)

    # Exterior Walls with structural depth
    add_wall_with_openings("B2_W", col, mats, "Mat_Concrete_Weathered", "Y", -12.0, 0.30, -9.0, 9.0, z_fl, z_ceil, [
        {"a": -1.2, "b": 1.2, "z0": z_fl, "z1": 3.40, "kind": "door"},
    ], is_exterior=True, outward_sign=-1.0)
    add_wall_with_openings("B2_E", col, mats, "Mat_Concrete_Weathered", "Y", 12.0, 0.30, -9.0, 9.0, z_fl, z_ceil, [
        {"a": -7.8, "b": -4.5, "z0": 1.40, "z1": 3.00, "kind": "window"},
        {"a": 4.0, "b": 8.0, "z0": 1.20, "z1": 3.40, "kind": "window"},
    ], is_exterior=True, outward_sign=1.0)
    add_wall_with_openings("B2_N", col, mats, "Mat_Concrete_Weathered", "X", 9.0, 0.30, -12.0, 12.0, z_fl, z_ceil, [
        {"a": -4.5, "b": 1.5, "z0": 1.40, "z1": 3.10, "kind": "window"},
        {"a": 6.5, "b": 10.5, "z0": 1.20, "z1": 3.30, "kind": "window"},
    ], is_exterior=True, outward_sign=1.0)
    add_wall_with_openings("B2_S", col, mats, "Mat_Concrete_Weathered", "X", -9.0, 0.30, -12.0, 12.0, z_fl, z_ceil, [
        {"a": -4.5, "b": 1.5, "z0": 1.40, "z1": 3.10, "kind": "window"},
    ], is_exterior=True, outward_sign=-1.0)

    add_exterior_ac_and_conduits("B2_S", col, mats, "X", -9.15, -1.0, [-8.5, 5.5], z_fl, z_ceil)
    add_exterior_ac_and_conduits("B2_E", col, mats, "Y", 12.15, 1.0, [-1.5], z_fl, z_ceil)

    # Interior Dividers
    add_wall_with_openings("B2_Vest", col, mats, "Mat_Concrete_Interior", "Y", -7.0, 0.24, -8.85, 8.85, z_fl, z_ceil, [
        {"a": -1.5, "b": 1.5, "z0": z_fl, "z1": 3.40, "kind": "door"},
    ])
    add_wall_with_openings("B2_EastWing", col, mats, "Mat_Concrete_Interior", "Y", 5.0, 0.22, -8.85, 8.85, z_fl, z_ceil, [
        {"a": -7.2, "b": -4.6, "z0": z_fl, "z1": 3.30, "kind": "door"},
        {"a": -1.3, "b": 1.3, "z0": z_fl, "z1": 3.30, "kind": "door"},
        {"a": 4.7, "b": 7.3, "z0": z_fl, "z1": 3.30, "kind": "door"},
    ])
    add_wall_with_openings("B2_E_DivS", col, mats, "Mat_Concrete_Interior", "X", -3.0, 0.22, 5.12, 11.85, z_fl, z_ceil, [])
    add_wall_with_openings("B2_E_DivN", col, mats, "Mat_Concrete_Interior", "X", 3.0, 0.22, 5.12, 11.85, z_fl, z_ceil, [])

    create_box("Trim_Baseboard_B2_N", col, mats, "Mat_Steel_Dark", -11.85, 11.85, 8.78, 8.86, z_fl, z_fl + 0.16, bevel_w=0.01)
    create_box("Trim_Baseboard_B2_S", col, mats, "Mat_Steel_Dark", -11.85, 11.85, -8.86, -8.78, z_fl, z_fl + 0.16, bevel_w=0.01)

    # Interactive Vestibule Parts
    create_box("Door_Bldg2_Sliding", col, mats, "Mat_Hazard_YellowBlack", -12.18, -12.04, -1.2, 1.2, z_fl, 3.40, bevel_w=0.02, pivot=(-12.11, 1.2, z_fl))
    create_box("Panel_Bldg2_Keypad", col, mats, "Mat_Steel_Dark", -12.30, -12.15, -1.95, -1.55, 1.55, 2.05, bevel_w=0.01)
    create_box("Circuit_JunctionBox", col, mats, "Mat_Metal_Rusted", -12.35, -12.15, 1.60, 2.35, 1.35, 2.25, bevel_w=0.015)

    # Operations Hall Pillars & Multi-part Briefing Desks
    for px in (-3.6, 1.8):
        for py in (-4.8, 4.8):
            create_box(f"Pillar_B2_{px}_{py}", col, mats, "Mat_Concrete_Interior", px - 0.36, px + 0.36, py - 0.36, py + 0.36, z_fl, z_ceil)
            create_box(f"Trim_PillarCap_B2_{px}_{py}", col, mats, "Mat_Steel_Dark", px - 0.44, px + 0.44, py - 0.44, py + 0.44, z_ceil - 0.25, z_ceil, bevel_w=0.015)
    add_industrial_desk("B2_Briefing1", col, mats, -0.9, -2.3, z_fl, w=2.5, d=1.0, h=0.80, rot_z=0.25, rot_x=0.14)
    add_industrial_desk("B2_Briefing2", col, mats, -0.2, 2.5, z_fl, w=2.6, d=1.0, h=0.80, rot_z=-0.18)

    # East Wing Room Props
    add_shelving_rack("B2_Medical", col, mats, 9.8, 11.4, -8.4, -4.0, z_fl, h=2.30)
    create_box("Rack_B2_Server1", col, mats, "Mat_Steel_Dark", 10.6, 11.5, -2.4, 2.4, z_fl, 2.65)
    add_industrial_desk("B2_Director", col, mats, 9.3, 6.4, z_fl, w=1.9, d=2.2, h=0.82)

    add_roof_parapet_and_machinery("Bldg2", col, mats, -12.0, 12.0, -9.0, 9.0, z_ceil, ibeam_count=5, ladder_side="S", ladder_coord=-7.5, chiller_count=2)


# ==============================================================================
# 4. NUCLEAR LAB COMPLEX (42m x 32m x 5.0m)
# ==============================================================================
def build_nuclear_lab(mats: dict[str, bpy.types.Material]):
    col = make_collection("04_NuclearLab_Complex")
    z_fl = 0.40
    z_ceil = 5.40

    create_box("Plinth_Lab", col, mats, "Mat_Concrete_Weathered", -21.45, 21.45, -16.45, 16.45, 0.0, z_fl)
    create_box("Floor_Lab", col, mats, "Mat_Concrete_Interior", -21.0, 21.0, -16.0, 16.0, z_fl - 0.05, z_fl + 0.02)
    create_box("Ramp_Lab_Airlock", col, mats, "Mat_Concrete_Weathered", -23.4, -21.0, -2.0, 2.0, 0.0, z_fl)

    # Exterior Bunker Walls with Structural Depth
    add_wall_with_openings("Lab_W", col, mats, "Mat_Concrete_Weathered", "Y", -21.0, 0.40, -16.0, 16.0, z_fl, z_ceil, [
        {"a": -1.4, "b": 1.4, "z0": z_fl, "z1": 3.60, "kind": "door"},
    ], is_exterior=True, outward_sign=-1.0)
    add_wall_with_openings("Lab_E", col, mats, "Mat_Concrete_Weathered", "Y", 21.0, 0.40, -16.0, 16.0, z_fl, z_ceil, [], is_exterior=True, outward_sign=1.0)
    add_wall_with_openings("Lab_N", col, mats, "Mat_Concrete_Weathered", "X", 16.0, 0.40, -21.0, 21.0, z_fl, z_ceil, [
        {"a": 10.0, "b": 16.0, "z0": 1.50, "z1": 3.50, "kind": "window", "barred": True},
    ], is_exterior=True, outward_sign=1.0)
    add_wall_with_openings("Lab_S", col, mats, "Mat_Concrete_Weathered", "X", -16.0, 0.40, -21.0, 21.0, z_fl, z_ceil, [], is_exterior=True, outward_sign=-1.0)

    # Heavy Angled Blast-Door Bulkhead Frame + Warning Beacon Housings around Door_Lab_Airlock
    create_box("Wall_Lab_BulkheadN", col, mats, "Mat_Concrete_Weathered", -22.25, -21.15, 1.50, 2.45, z_fl, 4.45, bevel_w=0.05)
    create_box("Wall_Lab_BulkheadS", col, mats, "Mat_Concrete_Weathered", -22.25, -21.15, -2.45, -1.50, z_fl, 4.45, bevel_w=0.05)
    create_box("Wall_Lab_BulkheadTop", col, mats, "Mat_Concrete_Weathered", -22.35, -21.15, -2.55, 2.55, 3.62, 4.55, bevel_w=0.05)
    create_box("Trim_Lab_AirlockFrame", col, mats, "Mat_Hazard_YellowBlack", -21.30, -21.05, -1.75, 1.75, 3.60, 4.15, bevel_w=0.02)
    create_box("Door_Lab_Airlock", col, mats, "Mat_Steel_Dark", -21.25, -21.08, -1.4, 1.4, z_fl, 3.60, bevel_w=0.02, pivot=(-21.16, 1.4, z_fl))
    for by in (-2.05, 2.05):
        create_box(f"Trim_Lab_BeaconHousing_{by}", col, mats, "Mat_Steel_Dark", -22.50, -22.20, by - 0.18, by + 0.18, 3.70, 4.20, bevel_w=0.015)
        create_cylinder(f"Trim_Lab_BeaconLens_{by}", col, mats, "Mat_Emissive_Status", (-22.52, by, 3.95), 0.12, 0.22, rot_euler=(0.0, math.radians(90.0), 0.0))

    # Exposed Twin Coolant Pipes running along South & North exterior facades
    for z_pipe in (1.45, 2.05):
        create_box(f"Trim_Lab_CoolantS_{z_pipe}", col, mats, "Mat_Metal_Rusted", -19.5, 19.5, -16.48, -16.24, z_pipe - 0.10, z_pipe + 0.10, bevel_w=0.02)
        create_box(f"Trim_Lab_CoolantN_{z_pipe}", col, mats, "Mat_Metal_Rusted", -19.5, 8.5, 16.24, 16.48, z_pipe - 0.10, z_pipe + 0.10, bevel_w=0.02)
    add_exterior_ac_and_conduits("Lab_W", col, mats, "Y", -21.20, -1.0, [-10.0, 10.0], z_fl, z_ceil)
    add_exterior_ac_and_conduits("Lab_E", col, mats, "Y", 21.20, 1.0, [-8.0, 8.0], z_fl, z_ceil)

    # Airlock & Decontamination Corridor
    add_wall_with_openings("Lab_AirlockInner", col, mats, "Mat_Concrete_Interior", "Y", -16.0, 0.25, -15.8, 15.8, z_fl, z_ceil, [
        {"a": -1.4, "b": 1.4, "z0": z_fl, "z1": 3.60, "kind": "door"},
    ])
    add_wall_with_openings("Lab_DeconN", col, mats, "Mat_Concrete_Interior", "X", 2.4, 0.22, -15.88, -9.0, z_fl, z_ceil, [])
    add_wall_with_openings("Lab_DeconS", col, mats, "Mat_Concrete_Interior", "X", -2.4, 0.22, -15.88, -9.0, z_fl, z_ceil, [])

    # Bio-Containment Wing (4 ribbed specimen pods + 2 side lab alcoves)
    add_wall_with_openings("Lab_AlcoveS", col, mats, "Mat_Concrete_Interior", "X", -10.5, 0.22, -8.88, 0.88, z_fl, z_ceil, [
        {"a": -5.8, "b": -2.4, "z0": z_fl, "z1": 3.60, "kind": "door"},
        {"a": -8.2, "b": -6.2, "z0": 1.30, "z1": 3.30, "kind": "window"},
    ])
    add_wall_with_openings("Lab_AlcoveN", col, mats, "Mat_Concrete_Interior", "X", 10.5, 0.22, -8.88, 0.88, z_fl, z_ceil, [
        {"a": -5.8, "b": -2.4, "z0": z_fl, "z1": 3.60, "kind": "door"},
        {"a": -8.2, "b": -6.2, "z0": 1.30, "z1": 3.30, "kind": "window"},
    ])
    for py in (-7.8, -4.6, 4.6, 7.8):
        create_cylinder(f"Pod_Bio_{py}", col, mats, "Mat_Glass_Shattered", (-6.2, py, z_fl + 1.60), 0.92, 2.8, bevel_w=0.02)
        create_cylinder(f"Pod_Base_{py}", col, mats, "Mat_Steel_Dark", (-6.2, py, z_fl + 0.24), 1.12, 0.48, bevel_w=0.02)
        create_cylinder(f"Trim_PodCap_{py}", col, mats, "Mat_Hazard_YellowBlack", (-6.2, py, z_fl + 3.10), 1.12, 0.30, bevel_w=0.02)
        for ang_deg in (45, 135, 225, 315):
            rad = math.radians(ang_deg)
            rx, ry = -6.2 + 1.02 * math.cos(rad), py + 1.02 * math.sin(rad)
            create_box(f"Trim_PodRib_{py}_{ang_deg}", col, mats, "Mat_Steel_Dark", rx - 0.06, rx + 0.06, ry - 0.06, ry + 0.06, z_fl + 0.45, z_fl + 2.98, bevel_w=0.01)

    add_industrial_desk("Lab_AlcoveS", col, mats, -6.5, -14.5, z_fl, w=2.5, d=1.0, h=0.82)
    add_industrial_desk("Lab_AlcoveN", col, mats, -6.5, 14.5, z_fl, w=2.5, d=1.0, h=0.82)

    # Reactor Hall Entry Partition (4.0m wide blast archway)
    add_wall_with_openings("Lab_ReactorEntry", col, mats, "Mat_Concrete_Interior", "Y", 1.0, 0.30, -15.8, 15.8, z_fl, z_ceil, [
        {"a": -2.0, "b": 2.0, "z0": z_fl, "z1": 3.80, "kind": "door"},
    ])

    # Main Reactor & Generator Hall (20m x 25m boss arena)
    for px in (6.5, 15.5):
        for py in (-10.5, 3.5):
            create_box(f"Pillar_Lab_{px}_{py}", col, mats, "Mat_Concrete_Interior", px - 0.48, px + 0.48, py - 0.48, py + 0.48, z_fl, z_ceil)
            create_box(f"Trim_PillarCap_Lab_{px}_{py}", col, mats, "Mat_Hazard_YellowBlack", px - 0.54, px + 0.54, py - 0.54, py + 0.54, z_fl, z_fl + 0.85, bevel_w=0.015)

    create_box("Catwalk_Lab_East", col, mats, "Mat_Metal_Rusted", 18.4, 20.7, -15.6, 8.6, 3.55, 3.75, bevel_w=0.02)
    create_box("Catwalk_Lab_South", col, mats, "Mat_Metal_Rusted", 1.4, 18.4, -15.6, -13.4, 3.55, 3.75, bevel_w=0.02)
    create_box("Trim_CatwalkRail_E", col, mats, "Mat_Hazard_YellowBlack", 18.35, 18.48, -13.4, 8.6, 3.75, 4.75, bevel_w=0.01)
    create_box("Trim_CatwalkRail_S", col, mats, "Mat_Hazard_YellowBlack", 1.4, 18.4, -13.48, -13.35, 3.75, 4.75, bevel_w=0.01)

    # Detailed Generator Rack (Mission 6 objective)
    create_box("Lab_GeneratorRack", col, mats, "Mat_Hazard_YellowBlack", 10.5, 13.8, -5.2, -2.2, z_fl, 2.75)
    create_cylinder("Trim_GenTurbine1", col, mats, "Mat_Steel_Dark", (11.5, -3.7, 2.95), 0.55, 2.2, rot_euler=(0.0, math.radians(90.0), 0.0))
    create_cylinder("Trim_GenTurbine2", col, mats, "Mat_Metal_Rusted", (13.0, -3.7, 2.95), 0.55, 2.2, rot_euler=(0.0, math.radians(90.0), 0.0))

    # Shielded Observation & Master Control Room
    add_wall_with_openings("Lab_ControlWall", col, mats, "Mat_Concrete_Interior", "Y", 9.0, 0.28, 1.15, 20.8, z_fl, z_ceil, [
        {"a": 3.0, "b": 6.0, "z0": z_fl, "z1": 3.60, "kind": "door"},
        {"a": 8.5, "b": 18.5, "z0": 1.30, "z1": 3.80, "kind": "window"},
    ])
    create_box("Lab_RadioControlDesk", col, mats, "Mat_Steel_Dark", 11.5, 15.5, 13.5, 15.0, z_fl, 1.30)
    create_box("Trim_RadioMonitor1", col, mats, "Mat_Emissive_Status", 12.1, 13.1, 14.3, 14.8, 1.30, 1.95, bevel_w=0.01)
    create_box("Trim_RadioMonitor2", col, mats, "Mat_Emissive_Status", 13.7, 14.7, 14.3, 14.8, 1.30, 1.95, bevel_w=0.01)
    create_box("Emergency_Vent_Override_Panel", col, mats, "Mat_Hazard_YellowBlack", 7.2, 8.6, 15.45, 15.78, 1.50, 2.45, bevel_w=0.015)

    # 3 Recessed Industrial Steel Exhaust Shafts + Louvered Mechanical Flaps (Vent_Flap_01..03)
    for i, vx in enumerate((6.0, 12.0, 18.0), start=1):
        create_box(f"Vent_Shaft_0{i}", col, mats, "Mat_Steel_Dark", vx - 1.25, vx + 1.25, -16.65, -15.70, 3.65, 5.45, bevel_w=0.025)
        create_box(f"Trim_VentCollar_0{i}", col, mats, "Mat_Metal_Rusted", vx - 1.32, vx + 1.32, -16.72, -16.58, 3.60, 5.50, bevel_w=0.015)
        create_box(
            f"Vent_Flap_0{i}", col, mats, "Mat_Hazard_YellowBlack",
            vx - 1.05, vx + 1.05, -16.82, -16.66, 3.85, 5.25,
            bevel_w=0.015, pivot=(vx, -16.74, 5.25),
        )

    add_roof_parapet_and_machinery("Lab", col, mats, -21.0, 21.0, -16.0, 16.0, z_ceil, roof_h=0.50, overhang=0.75, ibeam_count=6, ladder_side="E", ladder_coord=0.0, chiller_count=3)


# ==============================================================================
# 5. SIGNAL TOWER COMPLEX (38m TALL HERO LANDMARK)
# ==============================================================================
def build_signal_tower(mats: dict[str, bpy.types.Material]):
    col = make_collection("05_SignalTower_Complex")
    z_fl = 0.40

    # Reinforced Concrete Pad
    create_box("Plinth_Tower_Pad", col, mats, "Mat_Concrete_Weathered", -4.6, 4.6, -10.2, 4.6, 0.0, z_fl)

    # Walkable 5m x 4m Equipment Shelter Shack with Corrugated Metal Ribs & Rain Canopy
    create_box("Ramp_Tower_Shack", col, mats, "Mat_Concrete_Weathered", -2.2, 0.2, -10.6, -9.0, 0.0, z_fl)
    add_wall_with_openings("Shack_S", col, mats, "Mat_Metal_Rusted", "X", -9.0, 0.22, -3.5, 1.5, z_fl, 3.60, [
        {"a": -2.0, "b": 0.0, "z0": z_fl, "z1": 3.00, "kind": "door"},
    ], is_exterior=True, outward_sign=-1.0)
    add_wall_with_openings("Shack_N", col, mats, "Mat_Metal_Rusted", "X", -5.0, 0.22, -3.5, 1.5, z_fl, 3.60, [])
    add_wall_with_openings("Shack_W", col, mats, "Mat_Metal_Rusted", "Y", -3.5, 0.22, -9.0, -5.0, z_fl, 3.60, [
        {"a": -7.8, "b": -6.2, "z0": 1.35, "z1": 2.65, "kind": "window", "barred": True},
    ], is_exterior=True, outward_sign=-1.0)
    add_wall_with_openings("Shack_E", col, mats, "Mat_Metal_Rusted", "Y", 1.5, 0.22, -9.0, -5.0, z_fl, 3.60, [])
    create_box("Roof_Tower_Shack", col, mats, "Mat_Steel_Dark", -3.85, 1.85, -9.35, -4.65, 3.60, 3.88)

    # Corrugated metal paneling vertical ribs along Shack walls & roof
    rx = -3.35
    ri = 0
    while rx < 1.35:
        create_box(f"Trim_ShackRib_N_{ri}", col, mats, "Mat_Steel_Dark", rx - 0.04, rx + 0.04, -4.90, -4.82, z_fl + 0.05, 3.55, bevel_w=0.008)
        create_box(f"Trim_ShackRib_Roof_{ri}", col, mats, "Mat_Metal_Rusted", rx - 0.04, rx + 0.04, -9.32, -4.68, 3.88, 3.94, bevel_w=0.008)
        rx += 0.45
        ri += 1
    ry = -8.75
    while ry < -5.20:
        create_box(f"Trim_ShackRib_E_{ri}", col, mats, "Mat_Steel_Dark", 1.58, 1.66, ry - 0.04, ry + 0.04, z_fl + 0.05, 3.55, bevel_w=0.008)
        ry += 0.45
        ri += 1

    # Shack interior fluorescent light & coastal map desk
    create_box("Trim_Shack_LightTube", col, mats, "Mat_Emissive_Status", -2.0, 0.0, -7.1, -6.9, 3.45, 3.55, bevel_w=0.005)
    add_industrial_desk("Tower_MapTable", col, mats, -2.1, -5.9, z_fl, w=2.0, d=1.0, h=0.82)

    # Fenced Transformer Bay
    create_box("Prop_Transformer_Box", col, mats, "Mat_Steel_Dark", 2.5, 3.8, -7.8, -6.2, z_fl, 2.25)
    create_box("Fence_Transformer_S", col, mats, "Mat_Hazard_YellowBlack", 2.1, 4.1, -8.85, -8.72, z_fl, 2.35, bevel_w=0.01)
    create_box("Fence_Transformer_E", col, mats, "Mat_Hazard_YellowBlack", 4.02, 4.15, -8.8, -5.2, z_fl, 2.35, bevel_w=0.01)

    # Tapered 38m Steel Lattice Tower
    levels = [
        (0.40, 2.80),
        (5.40, 2.45),
        (10.40, 2.10),
        (15.40, 1.78),
        (18.00, 1.62),
        (23.00, 1.38),
        (28.00, 1.15),
        (33.00, 0.96),
        (36.80, 0.85),
    ]
    signs = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for li in range(len(levels) - 1):
        z0, h0 = levels[li]
        z1, h1 = levels[li + 1]
        for ci, (sx, sy) in enumerate(signs):
            p0 = (sx * h0, sy * h0, z0)
            p1 = (sx * h1, sy * h1, z1)
            create_strut(f"Brace_Leg_L{li}_C{ci}", col, mats, "Mat_Metal_Rusted", p0, p1, thickness=0.22)
            nsx, nsy = signs[(ci + 1) % 4]
            np0 = (nsx * h0, nsy * h0, z0)
            np1 = (nsx * h1, nsy * h1, z1)
            create_strut(f"Brace_Horiz_L{li}_F{ci}", col, mats, "Mat_Steel_Dark", p1, np1, thickness=0.12)
            create_strut(f"Brace_DiagA_L{li}_F{ci}", col, mats, "Mat_Metal_Rusted", p0, np1, thickness=0.09)
            create_strut(f"Brace_DiagB_L{li}_F{ci}", col, mats, "Mat_Metal_Rusted", np0, p1, thickness=0.09)

    # Caged Maintenance Ladder up East face
    for z_lad in range(1, 35, 3):
        t0 = (z_lad - 0.4) / 36.4
        x_lad = 2.80 * (1.0 - t0) + 0.85 * t0 + 0.25
        create_box(f"Ladder_Rail_{z_lad}", col, mats, "Mat_Steel_Dark", x_lad, x_lad + 0.08, -0.32, 0.32, z_lad, min(36.5, z_lad + 3.0), bevel_w=0.01)

    # Mid-level Observation Platform (Z = 18.0m) + 4 Microwave Relay Drums
    create_box("Floor_Tower_MidDeck", col, mats, "Mat_Steel_Dark", -2.25, 2.25, -2.25, 2.25, 17.85, 18.05)
    create_box("Trim_Tower_MidRailN", col, mats, "Mat_Hazard_YellowBlack", -2.25, 2.25, 2.12, 2.25, 18.05, 19.20, bevel_w=0.01)
    create_box("Trim_Tower_MidRailS", col, mats, "Mat_Hazard_YellowBlack", -2.25, 2.25, -2.25, -2.12, 18.05, 19.20, bevel_w=0.01)
    create_box("Trim_Tower_MidRailW", col, mats, "Mat_Hazard_YellowBlack", -2.25, -2.12, -2.12, 2.12, 18.05, 19.20, bevel_w=0.01)
    relay_locs = [(-1.95, -1.95, 0.0), (1.95, -1.95, 0.0), (-1.95, 1.95, math.pi), (1.95, 1.95, math.pi)]
    for ri, (rx, ry, rz) in enumerate(relay_locs, start=1):
        create_cylinder(f"Trim_Tower_RelayDrum_0{ri}", col, mats, "Mat_Concrete_Interior", (rx, ry, 18.85), 0.42, 0.65, rot_euler=(math.radians(90.0), 0.0, rz))

    # Summit Deck & Mast (Z = 38m)
    create_box("Floor_Tower_TopDeck", col, mats, "Mat_Steel_Dark", -1.35, 1.35, -1.35, 1.35, 36.65, 36.85)
    create_cylinder("Post_Tower_Mast", col, mats, "Mat_Steel_Dark", (0.0, 0.0, 37.45), 0.11, 1.25)
    create_cylinder("Tower_StatusLight", col, mats, "Mat_Emissive_Status", (0.0, 0.0, 38.12), 0.24, 0.36)

    # Interactive Parts: Junction Box + Door + 3.5m Parabolic Lattice Radar Dish
    create_box("Tower_JunctionBox", col, mats, "Mat_Hazard_YellowBlack", 2.55, 3.05, -2.55, -1.75, 1.25, 2.15, bevel_w=0.015)
    create_box("Tower_JunctionBox_Door", col, mats, "Mat_Metal_Rusted", 3.04, 3.12, -2.52, -1.78, 1.28, 2.12, bevel_w=0.01, pivot=(3.08, -2.52, 1.70))

    # 3.5m Tilted Parabolic Lattice Radar Dish under Tower_Dish_Pivot
    dish_pivot = create_empty("Tower_Dish_Pivot", col, (0.0, 0.0, 36.85))
    create_cylinder("Dish_GimbalPedestal", col, mats, "Mat_Steel_Dark", (0.0, 0.0, 0.35), 0.28, 0.70, parent=dish_pivot)
    dish_rot = (math.radians(-62.0), 0.0, 0.0)
    dish_center = (0.0, -0.55, 0.85)
    create_parabolic_dish("Dish_ParabolicBowl", col, mats, "Mat_Concrete_Interior", diameter=3.5, depth=0.62, parent=dish_pivot, local_offset=dish_center, rot_euler=dish_rot)
    # 3-leg feed tripod & central feed horn
    rot_m = Matrix.Translation(Vector(dish_center)) @ Matrix.Rotation(math.radians(-62.0), 4, "X")
    feed_tip = rot_m @ Vector((0.0, 0.0, 1.55))
    for ang_deg in (90, 210, 330):
        rad = math.radians(ang_deg)
        rim_pt = rot_m @ Vector((1.55 * math.cos(rad), 1.55 * math.sin(rad), 0.50))
        create_strut(f"Dish_TripodLeg_{ang_deg}", col, mats, "Mat_Steel_Dark", tuple(rim_pt), tuple(feed_tip), thickness=0.06, parent=dish_pivot)
    create_cylinder("Dish_FeedHorn", col, mats, "Mat_Hazard_YellowBlack", tuple(feed_tip), 0.16, 0.42, parent=dish_pivot, rot_euler=dish_rot)


def export_collection_fbx(col_name: str, out_fbx: Path):
    out_fbx.parent.mkdir(parents=True, exist_ok=True)
    col = bpy.data.collections[col_name]
    bpy.ops.object.select_all(action="DESELECT")

    mesh_objs = 0
    total_verts = 0
    total_tris = 0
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
        f"Exported {col_name:26s} -> {out_fbx.name:36s} | "
        f"Meshes={mesh_objs:3d}, Verts={total_verts:6d}, Tris={total_tris:6d}, Size={out_fbx.stat().st_size:7d} bytes"
    )


def main():
    reset_scene()
    mats = ensure_materials()

    build_perimeter_and_gate(mats)
    build_building1(mats)
    build_building2(mats)
    build_nuclear_lab(mats)
    build_signal_tower(mats)

    BLEND_OUT.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))
    print(f"Saved blend file: {BLEND_OUT} ({BLEND_OUT.stat().st_size} bytes)")

    exports = [
        ("01_Perimeter_And_Gate", FBX_DIR / "Outpost_Perimeter_And_Gate.fbx"),
        ("02_Building1_SecurityWing", FBX_DIR / "Outpost_Building1_SecurityWing.fbx"),
        ("03_Building2_OpsCommand", FBX_DIR / "Outpost_Building2_OpsCommand.fbx"),
        ("04_NuclearLab_Complex", FBX_DIR / "Outpost_NuclearLab_Complex.fbx"),
        ("05_SignalTower_Complex", FBX_DIR / "Outpost_SignalTower_Complex.fbx"),
    ]
    for cname, fpath in exports:
        export_collection_fbx(cname, fpath)

    print("ALL 5 HIGH-DETAIL OUTPOST-09 STRUCTURES BUILT AND EXPORTED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
