"""
Batch-clean Tripo3D downloads placed in _RawTripo/:
- Imports .glb, .gltf, and .fbx files
- Joins sub-meshes, scales to target real-world height from Tools/tripo_targets.json
- Sets origin to bottom-center (Z = 0 at lowest vertex)
- Applies UV-preserving Decimate modifier when over triangle budget
  (<= 5,000 tris for props, <= 15,000 tris for creatures)
- Applies All Transforms and exports clean FBX + extracted textures into
  Assets/_Project/Models/Props/

Usage:
  blender --background --python Tools/clean_tripo_assets.py
"""

from __future__ import annotations

import json
import math
from pathlib import Path
import bpy
from mathutils import Vector


REPO_ROOT = Path(r"c:\Users\MSI\Documents\Antigravity\unity game")
RAW_DIR = REPO_ROOT / "_RawTripo"
OUT_DIR = REPO_ROOT / "Assets" / "_Project" / "Models" / "Props"
TEX_OUT_DIR = REPO_ROOT / "Assets" / "_Project" / "Textures" / "Props"
RULES_PATH = REPO_ROOT / "Tools" / "tripo_targets.json"


def clear_scene():
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for mesh in list(bpy.data.meshes):
        bpy.data.meshes.remove(mesh)
    for mat in list(bpy.data.materials):
        bpy.data.materials.remove(mat)
    for img in list(bpy.data.images):
        bpy.data.images.remove(img)


def load_rules() -> dict:
    if RULES_PATH.exists():
        return json.loads(RULES_PATH.read_text(encoding="utf-8"))
    return {
        "default_prop": {"target_height_m": 0.8, "max_tris": 5000},
        "default_creature": {"target_height_m": 1.8, "max_tris": 15000},
        "rules": [],
    }


def resolve_target(stem: str, rules_cfg: dict) -> tuple[float, int]:
    low = stem.lower()
    for rule in rules_cfg.get("rules", []):
        if any(kw in low for kw in rule.get("keywords", [])):
            return float(rule["target_height_m"]), int(rule["max_tris"])
    if any(k in low for k in ("creature", "monster", "enemy", "npc", "character")):
        d = rules_cfg["default_creature"]
        return float(d["target_height_m"]), int(d["max_tris"])
    d = rules_cfg["default_prop"]
    return float(d["target_height_m"]), int(d["max_tris"])


def import_asset(path: Path):
    ext = path.suffix.lower()
    if ext in (".glb", ".gltf"):
        bpy.ops.import_scene.gltf(filepath=str(path))
    elif ext == ".fbx":
        bpy.ops.import_scene.fbx(filepath=str(path))
    else:
        raise ValueError(f"Unsupported Tripo asset extension: {path}")


def process_file(src_path: Path, rules_cfg: dict):
    clear_scene()
    import_asset(src_path)

    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        print(f"[SKIP] No mesh objects found in {src_path.name}")
        return

    bpy.ops.object.select_all(action="DESELECT")
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()

    obj = bpy.context.view_layer.objects.active
    obj.name = src_path.stem
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

    # Compute world bounds and scale to target height
    corners = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    xs = [c.x for c in corners]
    ys = [c.y for c in corners]
    zs = [c.z for c in corners]
    cur_h = max(1e-4, max(zs) - min(zs))
    target_h, max_tris = resolve_target(src_path.stem, rules_cfg)
    scale_factor = target_h / cur_h
    obj.scale = (scale_factor, scale_factor, scale_factor)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)

    # Shift bottom-center to (0, 0, 0)
    corners = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    cx = 0.5 * (min(c.x for c in corners) + max(c.x for c in corners))
    cy = 0.5 * (min(c.y for c in corners) + max(c.y for c in corners))
    min_z = min(c.z for c in corners)
    obj.location -= Vector((cx, cy, min_z))
    bpy.ops.object.transform_apply(location=True, rotation=False, scale=False)

    # UV-preserving Decimate if triangle count exceeds budget
    tri_count = sum(max(0, len(p.vertices) - 2) for p in obj.data.polygons)
    if tri_count > max_tris:
        ratio = max(0.05, min(1.0, max_tris / float(tri_count)))
        mod = obj.modifiers.new(name="TripoDecimate", type="DECIMATE")
        mod.decimate_type = "COLLAPSE"
        mod.ratio = ratio
        bpy.ops.object.modifier_apply(modifier=mod.name)
        tri_count = sum(max(0, len(p.vertices) - 2) for p in obj.data.polygons)

    # Ensure UV map exists
    if not obj.data.uv_layers:
        obj.data.uv_layers.new(name="UVMap")

    # Save any packed textures cleanly to Assets/_Project/Textures/Props/
    TEX_OUT_DIR.mkdir(parents=True, exist_ok=True)
    for img in bpy.data.images:
        if img.packed_file or img.has_data:
            tex_name = f"{src_path.stem}_{Path(img.name).stem}.png"
            img.filepath_raw = str(TEX_OUT_DIR / tex_name)
            img.file_format = "PNG"
            try:
                img.save()
            except Exception as exc:
                print(f"[WARN] Could not save image {img.name}: {exc}")

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    out_fbx = OUT_DIR / f"{src_path.stem}.fbx"
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=str(out_fbx),
        use_selection=True,
        object_types={"MESH"},
        global_scale=1.0,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        path_mode="COPY",
        embed_textures=True,
    )
    print(f"[DONE] {src_path.name} -> {out_fbx.name} | Height={target_h:.2f}m, Tris={tri_count}")


def main():
    RAW_DIR.mkdir(parents=True, exist_ok=True)
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    rules_cfg = load_rules()

    candidates = [
        p for p in sorted(RAW_DIR.iterdir())
        if p.is_file() and p.suffix.lower() in (".glb", ".gltf", ".fbx")
    ]
    if not candidates:
        print(f"No .glb/.gltf/.fbx assets found in {RAW_DIR}. Tripo3D cleanup pipeline ready.")
        return

    for asset in candidates:
        process_file(asset, rules_cfg)


if __name__ == "__main__":
    main()
