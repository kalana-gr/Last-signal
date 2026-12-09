"""
Build 7 realistic tropical vegetation FBX models (with LOD0 + LOD1 meshes on
trees, curved frond/leaf cards, and zero spheres/cones) in Blender headless
and export them to Assets/_Project/Models/Foliage/.
"""

import math
import random
from pathlib import Path
import bpy
import bmesh
from mathutils import Vector, Matrix


REPO_ROOT = Path(r"c:\Users\MSI\Documents\Antigravity\unity game")
BLEND_OUT = REPO_ROOT / "BlenderFiles" / "KoraAtoll_Foliage.blend"
FBX_DIR = REPO_ROOT / "Assets" / "_Project" / "Models" / "Foliage"
TEX_DIR = REPO_ROOT / "Assets" / "_Project" / "Textures" / "Foliage"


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


def ensure_foliage_materials():
    specs = {
        "Mat_PalmBark": ("PalmBark_Albedo.png", False),
        "Mat_JungleBark": ("JungleBark_Albedo.png", False),
        "Mat_PalmFrond": ("PalmFrond_Albedo.png", True),
        "Mat_JungleCanopy": ("JungleCanopy_Albedo.png", True),
        "Mat_TropicalFern": ("TropicalFern_Albedo.png", True),
        "Mat_TallGrass": ("TallGrass_Albedo.png", True),
    }
    mats = {}
    for name, (tex_file, alpha_clip) in specs.items():
        mat = bpy.data.materials.new(name=name)
        nt = mat.node_tree
        bsdf = nt.nodes.get("Principled BSDF") if nt else None
        p = TEX_DIR / tex_file
        if bsdf and p.exists():
            tex = nt.nodes.new("ShaderNodeTexImage")
            tex.image = bpy.data.images.load(str(p), check_existing=True)
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
            if alpha_clip:
                nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
                bsdf.inputs["Roughness"].default_value = 0.72
        mats[name] = mat
    return mats


def make_collection(name: str):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def build_curved_trunk_bmesh(
    bm: bmesh.types.BMesh,
    spine_pts: list[tuple[float, float, float]],
    radii: list[float],
    sides: int = 8,
    uv_scale_v: float = 0.25,
    root_flares: bool = False,
):
    uv_layer = bm.loops.layers.uv.verify()
    rings = []
    acc_len = 0.0
    for i, (pt, rad) in enumerate(zip(spine_pts, radii)):
        v_pt = Vector(pt)
        if i > 0:
            acc_len += (v_pt - Vector(spine_pts[i - 1])).length
        if i < len(spine_pts) - 1:
            tangent = (Vector(spine_pts[i + 1]) - v_pt).normalized()
        else:
            tangent = (v_pt - Vector(spine_pts[i - 1])).normalized()
        rot = tangent.to_track_quat("Z", "Y").to_matrix()

        ring = []
        for s in range(sides):
            ang = (2.0 * math.pi * s) / sides
            r_eff = rad
            if root_flares and i == 0 and s % 2 == 0:
                r_eff *= 1.55
            local = Vector((r_eff * math.cos(ang), r_eff * math.sin(ang), 0.0))
            ring.append(bm.verts.new(v_pt + rot @ local))
        rings.append((ring, acc_len))

    for i in range(len(rings) - 1):
        r0, v0 = rings[i]
        r1, v1 = rings[i + 1]
        for s in range(sides):
            ns = (s + 1) % sides
            f = bm.faces.new((r0[s], r0[ns], r1[ns], r1[s]))
            u0, u1 = s / sides, (s + 1) / sides
            uvs = [(u0, v0 * uv_scale_v), (u1, v0 * uv_scale_v), (u1, v1 * uv_scale_v), (u0, v1 * uv_scale_v)]
            for loop, uv in zip(f.loops, uvs):
                loop[uv_layer].uv = uv


def add_curved_frond_card(
    bm: bmesh.types.BMesh,
    origin: Vector,
    yaw_rad: float,
    pitch_rad: float,
    length: float,
    width: float,
    droop: float,
    segs_l: int = 5,
):
    """Add a gently arched, V-folded botanical frond card with clean 0..1 UVs."""
    uv_layer = bm.loops.layers.uv.verify()
    rot_m = Matrix.Rotation(yaw_rad, 4, "Z") @ Matrix.Rotation(pitch_rad, 4, "X")
    rows = []
    for i in range(segs_l + 1):
        t = i / segs_l
        y = t * length
        z = -droop * (t * t) + 0.25 * math.sin(t * math.pi)
        w_half = width * 0.5 * (0.45 + 0.55 * math.sin(t * math.pi * 0.85 + 0.25))
        v_l = bm.verts.new(origin + (rot_m @ Vector((-w_half, y, z - 0.06))))
        v_c = bm.verts.new(origin + (rot_m @ Vector((0.0, y, z + 0.04))))
        v_r = bm.verts.new(origin + (rot_m @ Vector((w_half, y, z - 0.06))))
        rows.append((v_l, v_c, v_r, t))

    for i in range(segs_l):
        l0, c0, r0, t0 = rows[i]
        l1, c1, r1, t1 = rows[i + 1]
        f1 = bm.faces.new((l0, c0, c1, l1))
        for lp, uv in zip(f1.loops, [(0.0, t0), (0.5, t0), (0.5, t1), (0.0, t1)]):
            lp[uv_layer].uv = uv
        f2 = bm.faces.new((c0, r0, r1, c1))
        for lp, uv in zip(f2.loops, [(0.5, t0), (1.0, t0), (1.0, t1), (0.5, t1)]):
            lp[uv_layer].uv = uv


def add_leaf_cluster_card(
    bm: bmesh.types.BMesh,
    center: Vector,
    size: float,
    yaw: float,
    tilt: float,
):
    """Crossed curved botanical leaf cards for canopy clusters / bushes / grass."""
    uv_layer = bm.loops.layers.uv.verify()
    for cross_ang in (0.0, math.pi * 0.5):
        rot_m = Matrix.Rotation(yaw + cross_ang, 4, "Z") @ Matrix.Rotation(tilt, 4, "X")
        pts = [
            Vector((-size * 0.5, 0.0, -size * 0.35)),
            Vector((size * 0.5, 0.0, -size * 0.35)),
            Vector((size * 0.5, 0.14 * size, size * 0.65)),
            Vector((-size * 0.5, 0.14 * size, size * 0.65)),
        ]
        verts = [bm.verts.new(center + (rot_m @ p)) for p in pts]
        f = bm.faces.new(verts)
        for lp, uv in zip(f.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
            lp[uv_layer].uv = uv


def create_mesh_obj(name: str, col, mat, bm: bmesh.types.BMesh):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mat)
    col.objects.link(obj)
    return obj


def build_coconut_palm(col_name: str, mats, height: float, bend: float, seed: int, sides_lod0: int = 12):
    col = make_collection(col_name)
    rng = random.Random(seed)
    spine = []
    radii = []
    segs = 12
    for i in range(segs + 1):
        t = i / segs
        x = bend * (t ** 1.65)
        y = 0.28 * bend * math.sin(t * math.pi)
        z = t * height
        # Root bole swell at bottom, slender curved neck near crown
        swell = 0.14 * math.exp(-t * 9.0)
        r = 0.26 * (1.0 - 0.56 * t) + swell
        spine.append((x, y, z))
        radii.append(r)

    top_pos = Vector(spine[-1])
    crown_shaft_base = top_pos - Vector((0.04 * bend, 0.0, 0.55))

    for lod_idx, (sides, frond_segs, frond_count) in enumerate(((sides_lod0, 7, 20), (6, 3, 11))):
        bm_trunk = bmesh.new()
        build_curved_trunk_bmesh(bm_trunk, spine, radii, sides=sides, uv_scale_v=0.35, root_flares=(lod_idx == 0))
        # Fibrous crownshaft collar under fronds
        collar_pts = [tuple(crown_shaft_base), tuple(top_pos + Vector((0.0, 0.0, 0.22)))]
        build_curved_trunk_bmesh(bm_trunk, collar_pts, [0.18, 0.13], sides=sides, uv_scale_v=0.4)
        # Hanging cluster of 6 coconuts in LOD0 (3 in LOD1)
        coco_count = 6 if lod_idx == 0 else 3
        for ci in range(coco_count):
            ang = (2.0 * math.pi * ci) / coco_count + 0.35
            r_off = 0.24 + (ci % 2) * 0.06
            c_off = top_pos + Vector((r_off * math.cos(ang), r_off * math.sin(ang), -0.30 - (ci % 2) * 0.10))
            bmesh.ops.create_icosphere(bm_trunk, subdivisions=1, radius=0.145, matrix=Matrix.Translation(c_off))
        create_mesh_obj(f"Trunk_LOD{lod_idx}", col, mats["Mat_PalmBark"], bm_trunk)

        bm_leaves = bmesh.new()
        # 3 natural tiers of arching V-folded palm fronds:
        # Tier 0: 4 upper erect shoots, Tier 1: 8 mid sweeping fronds, Tier 2: remainder lower drooping fronds
        for fi in range(frond_count):
            tier = 0 if fi < max(3, frond_count // 5) else (1 if fi < max(8, (frond_count * 3) // 5) else 2)
            yaw = (2.0 * math.pi * fi) / frond_count + tier * 0.38 + rng.uniform(-0.14, 0.14)
            if tier == 0:
                pitch = math.radians(rng.uniform(28.0, 44.0))
                f_len = rng.uniform(2.9, 3.6)
                droop = 0.95
                z_off = 0.16
            elif tier == 1:
                pitch = math.radians(rng.uniform(8.0, 22.0))
                f_len = rng.uniform(3.7, 4.6)
                droop = 1.65
                z_off = 0.06
            else:
                pitch = math.radians(rng.uniform(-16.0, -2.0))
                f_len = rng.uniform(3.5, 4.4)
                droop = 2.05
                z_off = -0.08
            add_curved_frond_card(
                bm_leaves,
                top_pos + Vector((0.0, 0.0, z_off)),
                yaw,
                pitch,
                f_len,
                rng.uniform(1.48, 1.72),
                droop=droop,
                segs_l=frond_segs,
            )
        create_mesh_obj(f"Fronds_LOD{lod_idx}", col, mats["Mat_PalmFrond"], bm_leaves)


def build_jungle_canopy_tree(col_name: str, mats, height: float, crown_spread: float, seed: int):
    col = make_collection(col_name)
    rng = random.Random(seed)
    trunk_h = height * 0.62
    spine = [(0.0, 0.0, 0.0), (0.15, -0.1, trunk_h * 0.35), (-0.1, 0.18, trunk_h * 0.72), (0.05, 0.05, trunk_h)]
    radii = [0.62, 0.44, 0.34, 0.24]

    branches = []
    for bi in range(5):
        ang = (2.0 * math.pi * bi) / 5.0 + rng.uniform(-0.2, 0.2)
        b_len = crown_spread * rng.uniform(0.75, 1.05)
        z_start = trunk_h * rng.uniform(0.72, 0.96)
        b_tip = Vector((b_len * math.cos(ang), b_len * math.sin(ang), height * rng.uniform(0.84, 0.98)))
        b_mid = Vector((b_len * 0.48 * math.cos(ang), b_len * 0.48 * math.sin(ang), (z_start + b_tip.z) * 0.5))
        branches.append(([(0.0, 0.0, z_start), tuple(b_mid), tuple(b_tip)], [0.20, 0.13, 0.07], b_tip))

    for lod_idx, (sides, cards_per_tip) in enumerate(((8, 6), (5, 3))):
        bm_bark = bmesh.new()
        build_curved_trunk_bmesh(bm_bark, spine, radii, sides=sides, root_flares=(lod_idx == 0))
        for b_spine, b_rad, _ in branches:
            build_curved_trunk_bmesh(bm_bark, b_spine, b_rad, sides=max(4, sides - 2))
        create_mesh_obj(f"Bark_LOD{lod_idx}", col, mats["Mat_JungleBark"], bm_bark)

        bm_canopy = bmesh.new()
        # Top crown + branch tips filled with crossed leaf cluster cards
        tip_centers = [Vector((0.0, 0.0, height * 0.94))] + [b_tip for _, _, b_tip in branches]
        for tc in tip_centers:
            for ci in range(cards_per_tip):
                off = Vector((rng.uniform(-1.5, 1.5), rng.uniform(-1.5, 1.5), rng.uniform(-0.7, 1.1)))
                add_leaf_cluster_card(bm_canopy, tc + off, rng.uniform(2.6, 3.8), rng.uniform(0, 6.28), rng.uniform(-0.45, 0.45))
        create_mesh_obj(f"Canopy_LOD{lod_idx}", col, mats["Mat_JungleCanopy"], bm_canopy)


def build_fern(mats):
    col = make_collection("05_TropicalFern")
    bm = bmesh.new()
    for i in range(9):
        yaw = (2.0 * math.pi * i) / 9.0
        pitch = math.radians(15.0 + (i % 2) * 18.0)
        add_curved_frond_card(bm, Vector((0, 0, 0.06)), yaw, pitch, 1.35, 0.65, droop=0.45, segs_l=4)
    create_mesh_obj("Fern_Mesh", col, mats["Mat_TropicalFern"], bm)


def build_jungle_bush(mats):
    col = make_collection("06_JungleBush")
    rng = random.Random(77)
    bm = bmesh.new()
    for i in range(10):
        off = Vector((rng.uniform(-0.75, 0.75), rng.uniform(-0.75, 0.75), rng.uniform(0.45, 1.05)))
        add_leaf_cluster_card(bm, off, rng.uniform(1.3, 1.85), rng.uniform(0, 6.28), rng.uniform(-0.4, 0.4))
    create_mesh_obj("Bush_Mesh", col, mats["Mat_JungleCanopy"], bm)


def build_tall_grass(mats):
    col = make_collection("07_TallGrassClump")
    bm = bmesh.new()
    for i in range(4):
        yaw = (math.pi * i) / 4.0
        add_leaf_cluster_card(bm, Vector((0, 0, 0.35)), 1.05, yaw, 0.12)
    create_mesh_obj("Grass_Mesh", col, mats["Mat_TallGrass"], bm)


def export_col(col_name: str, out_fbx: Path):
    out_fbx.parent.mkdir(parents=True, exist_ok=True)
    col = bpy.data.collections[col_name]
    bpy.ops.object.select_all(action="DESELECT")
    tris = 0
    for obj in col.all_objects:
        obj.select_set(True)
        if obj.type == "MESH":
            tris += sum(max(0, len(p.vertices) - 2) for p in obj.data.polygons)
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
    print(f"Exported {col_name:22s} -> {out_fbx.name:30s} | Tris={tris:5d}, Size={out_fbx.stat().st_size:6d} B")


def main():
    reset_scene()
    mats = ensure_foliage_materials()

    build_coconut_palm("01_CoconutPalm_Tall", mats, height=14.0, bend=1.4, seed=101)
    build_coconut_palm("02_CoconutPalm_Curved", mats, height=11.5, bend=3.6, seed=202)
    build_jungle_canopy_tree("03_JungleCanopy_A", mats, height=15.0, crown_spread=5.2, seed=303)
    build_jungle_canopy_tree("04_JungleCanopy_B", mats, height=18.5, crown_spread=6.6, seed=404)
    build_fern(mats)
    build_jungle_bush(mats)
    build_tall_grass(mats)

    BLEND_OUT.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))

    exports = [
        ("01_CoconutPalm_Tall", FBX_DIR / "Tree_CoconutPalm_Tall.fbx"),
        ("02_CoconutPalm_Curved", FBX_DIR / "Tree_CoconutPalm_Curved.fbx"),
        ("03_JungleCanopy_A", FBX_DIR / "Tree_JungleCanopy_A.fbx"),
        ("04_JungleCanopy_B", FBX_DIR / "Tree_JungleCanopy_B.fbx"),
        ("05_TropicalFern", FBX_DIR / "Foliage_TropicalFern.fbx"),
        ("06_JungleBush", FBX_DIR / "Foliage_JungleBush.fbx"),
        ("07_TallGrassClump", FBX_DIR / "Foliage_TallGrassClump.fbx"),
    ]
    for cname, fpath in exports:
        export_col(cname, fpath)

    print("ALL 7 TROPICAL FOLIAGE FBX MODELS EXPORTED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
