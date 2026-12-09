"""
Generate crisp 512x512 alpha-cutout botanical foliage textures, normal maps,
and tropical bark textures in Assets/_Project/Textures/Foliage/.
"""

from __future__ import annotations

import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw


OUT_DIR = Path(r"c:\Users\MSI\Documents\Antigravity\unity game\Assets\_Project\Textures\Foliage")


def compute_normal_from_height(hf: np.ndarray, strength: float = 3.0) -> Image.Image:
    dy, dx = np.gradient(hf)
    nx = -dx * strength
    ny = dy * strength
    nz = np.ones_like(hf)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz)
    rgb = np.stack([
        np.clip((nx * inv * 0.5 + 0.5) * 255.0, 0, 255),
        np.clip((ny * inv * 0.5 + 0.5) * 255.0, 0, 255),
        np.clip((nz * inv * 0.5 + 0.5) * 255.0, 0, 255),
    ], axis=-1).astype(np.uint8)
    return Image.fromarray(rgb, mode="RGB")


def make_palm_frond():
    W, H = 1024, 1024
    img = Image.new("RGBA", (W, H), (28, 64, 20, 0))
    draw = ImageDraw.Draw(img)
    hf = np.zeros((H, W), dtype=np.float32)

    # Central woody rachis stem along X = 512 from base (Y=1012) to tip (Y=28)
    draw.polygon([(500, 1012), (524, 1012), (517, 28), (507, 28)], fill=(78, 102, 38, 255))
    draw.line([(512, 1012), (512, 28)], fill=(98, 124, 48, 255), width=4)

    rng = np.random.default_rng(11)
    # 34 pairs of slender overlapping pinnate leaflets with tropical olive & weathered yellow-tip variation
    for i in range(34):
        t = i / 33.0
        cy = int(965 - t * 905)
        span = int((410 * math.sin(0.16 + t * 2.58)) + 52)
        droop = int(38 + 72 * (1.0 - 0.65 * t))
        w_leaf = max(8, int(20 * (1.0 - 0.52 * t)))
        for side in (-1, 1):
            g_var = int(rng.integers(-12, 14))
            # Rich deep tropical dark-olive green
            base_r = max(18, 34 + g_var)
            base_g = min(150, 84 + g_var)
            base_b = max(12, 22 + g_var // 2)
            p0 = (512, cy)
            p1 = (512 + side * int(span * 0.42), cy - int(droop * 0.20) - w_leaf)
            p_mid = (512 + side * int(span * 0.72), cy + int(droop * 0.25) - int(w_leaf * 0.4))
            p2 = (512 + side * span, cy + droop)
            p3 = (512 + side * int(span * 0.68), cy + int(droop * 0.40) + int(w_leaf * 0.5))
            p4 = (512 + side * int(span * 0.36), cy + int(droop * 0.22) + w_leaf)
            draw.polygon([p0, p1, p_mid, p2, p3, p4], fill=(base_r, base_g, base_b, 255))
            # Midrib ridge & subtle weathered golden-brown leaflet tip on ~25% of leaflets
            draw.line([p0, p_mid, p2], fill=(min(255, base_r + 22), min(255, base_g + 24), base_b + 4, 255), width=3)
            if rng.random() < 0.28:
                tip_p1 = (512 + side * int(span * 0.85), cy + int(droop * 0.62) - 4)
                tip_p3 = (512 + side * int(span * 0.85), cy + int(droop * 0.66) + 5)
                draw.polygon([tip_p1, p2, tip_p3], fill=(92, 94, 38, 255))

    arr = np.array(img)
    alpha = arr[..., 3].astype(np.float32) / 255.0
    lum = (0.3 * arr[..., 0] + 0.6 * arr[..., 1] + 0.1 * arr[..., 2]) / 255.0
    hf = alpha * (0.65 + 0.55 * lum)
    img.save(OUT_DIR / "PalmFrond_Albedo.png")
    compute_normal_from_height(hf, 4.2).save(OUT_DIR / "PalmFrond_Normal.png")


def make_jungle_canopy():
    W, H = 512, 512
    img = Image.new("RGBA", (W, H), (34, 76, 22, 0))
    draw = ImageDraw.Draw(img)
    rng = np.random.default_rng(22)

    # Central woody twig & branching petioles
    draw.line([(256, 505), (256, 120)], fill=(78, 60, 36, 255), width=8)
    for by in (390, 310, 230, 160):
        draw.line([(256, by), (130, by - 65)], fill=(76, 58, 34, 255), width=4)
        draw.line([(256, by), (382, by - 65)], fill=(76, 58, 34, 255), width=4)

    # Dense cluster of 26 overlapping tropical broadleaf blades
    centers = [
        (256, 95, 0.0, 1.0), (195, 130, -0.5, 0.95), (317, 130, 0.5, 0.95),
        (135, 175, -0.8, 0.92), (377, 175, 0.8, 0.92), (256, 185, 0.1, 1.05),
        (180, 225, -0.6, 1.0), (332, 225, 0.6, 1.0), (110, 255, -1.0, 0.88),
        (402, 255, 1.0, 0.88), (256, 265, -0.1, 1.05), (170, 305, -0.7, 0.95),
        (342, 305, 0.7, 0.95), (115, 345, -1.05, 0.85), (397, 345, 1.05, 0.85),
        (256, 355, 0.15, 0.95), (195, 405, -0.55, 0.88), (317, 405, 0.55, 0.88),
    ]
    for cx, cy, ang, sc in centers:
        L = 95 * sc
        Wd = 46 * sc
        ca, sa = math.cos(ang), math.sin(ang)
        pts = []
        for k in range(16):
            th = (2.0 * math.pi * k) / 16.0
            lx = math.sin(th) * Wd * (0.75 + 0.25 * math.cos(th))
            ly = -math.cos(th) * L
            rx = cx + lx * ca - ly * sa
            ry = cy + lx * sa + ly * ca
            pts.append((rx, ry))
        gv = int(rng.integers(-16, 18))
        col = (max(18, 38 + gv), min(175, 98 + gv), max(12, 24 + gv // 2), 255)
        draw.polygon(pts, fill=col)
        # Leaf vein
        tip = (cx + L * sa, cy - L * ca)
        base = (cx - L * 0.7 * sa, cy + L * 0.7 * ca)
        draw.line([base, tip], fill=(min(255, col[0] + 24), min(255, col[1] + 28), col[2], 255), width=2)

    arr = np.array(img)
    hf = (arr[..., 3].astype(np.float32) / 255.0) * 0.85
    img.save(OUT_DIR / "JungleCanopy_Albedo.png")
    compute_normal_from_height(hf, 3.0).save(OUT_DIR / "JungleCanopy_Normal.png")


def make_fern():
    W, H = 512, 512
    img = Image.new("RGBA", (W, H), (30, 82, 22, 0))
    draw = ImageDraw.Draw(img)
    draw.line([(256, 508), (256, 20)], fill=(64, 108, 34, 255), width=6)
    rng = np.random.default_rng(33)
    for i in range(24):
        t = i / 23.0
        cy = int(485 - t * 450)
        w_pinna = int(175 * (1.0 - t * 0.85) * math.sin(0.2 + t * 2.4) + 18)
        for side in (-1, 1):
            gv = int(rng.integers(-12, 14))
            col = (max(20, 40 + gv), min(180, 114 + gv), max(14, 26 + gv // 2), 255)
            draw.polygon([
                (256, cy - 7),
                (256 + side * w_pinna, cy - 12),
                (256 + side * int(w_pinna * 0.85), cy + 5),
                (256, cy + 7),
            ], fill=col)
    arr = np.array(img)
    hf = (arr[..., 3].astype(np.float32) / 255.0) * 0.8
    img.save(OUT_DIR / "TropicalFern_Albedo.png")
    compute_normal_from_height(hf, 2.8).save(OUT_DIR / "TropicalFern_Normal.png")


def make_tall_grass():
    W, H = 512, 512
    img = Image.new("RGBA", (W, H), (44, 92, 24, 0))
    draw = ImageDraw.Draw(img)
    rng = np.random.default_rng(44)
    for i in range(34):
        bx = int(rng.integers(32, W - 32))
        lean = int(rng.integers(-65, 65))
        top_y = int(rng.integers(25, 190))
        bw = int(rng.integers(6, 12))
        gv = int(rng.integers(-15, 18))
        col = (max(28, 52 + gv), min(185, 112 + gv), max(14, 26 + gv // 2), 255)
        draw.polygon([
            (bx - bw, H),
            (bx + bw, H),
            (bx + lean, top_y),
        ], fill=col)
    img.save(OUT_DIR / "TallGrass_Albedo.png")


def make_bark_textures(prefix: str, base_rgb: tuple[int, int, int], dark_rgb: tuple[int, int, int], ringed: bool, seed: int):
    W, H = 1024 if ringed else 512, 1024 if ringed else 512
    rng = np.random.default_rng(seed)
    xs = np.linspace(0, 1, W, endpoint=False)
    ys = np.linspace(0, 1, H, endpoint=False)
    X, Y = np.meshgrid(xs, ys)
    noise = rng.normal(0.0, 0.08, (H, W)).astype(np.float32)
    if ringed:
        # Sharp stepped leaf-scar rings characteristic of coconut palm trunks + fibrous grain
        phase = (Y * 32.0 + 0.25 * np.sin(X * 2.0 * math.pi)) % 1.0
        rings = np.clip(1.0 - phase * 1.15, 0.0, 1.0)
        fibers = 0.5 + 0.5 * np.sin(X * 48.0 * 2.0 * math.pi + noise * 4.0)
        pattern = np.clip(0.62 * rings + 0.22 * fibers + 0.16 * (0.5 + noise * 3.0), 0.0, 1.0)
    else:
        furrows = 0.5 + 0.5 * np.sin((X * 18.0 + 0.4 * np.sin(Y * 2.0 * math.pi)) * 2.0 * math.pi)
        pattern = np.clip(0.60 * furrows + 0.40 * (0.5 + noise * 3.0), 0.0, 1.0)

    rgb = np.zeros((H, W, 3), dtype=np.uint8)
    for c in range(3):
        rgb[..., c] = np.clip(dark_rgb[c] * (1.0 - pattern) + base_rgb[c] * pattern, 0, 255).astype(np.uint8)
    if ringed:
        # Subtle coastal lichen/moss tint on lower V
        moss_w = np.clip((1.0 - Y) * 0.45, 0.0, 0.35)
        rgb[..., 0] = np.clip(rgb[..., 0] * (1.0 - moss_w) + 52 * moss_w, 0, 255).astype(np.uint8)
        rgb[..., 1] = np.clip(rgb[..., 1] * (1.0 - moss_w) + 74 * moss_w, 0, 255).astype(np.uint8)
        rgb[..., 2] = np.clip(rgb[..., 2] * (1.0 - moss_w) + 42 * moss_w, 0, 255).astype(np.uint8)
    Image.fromarray(rgb, mode="RGB").save(OUT_DIR / f"{prefix}_Albedo.png")
    compute_normal_from_height(pattern, 4.0 if ringed else 3.5).save(OUT_DIR / f"{prefix}_Normal.png")


def main():
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    make_palm_frond()
    make_jungle_canopy()
    make_fern()
    make_tall_grass()
    make_bark_textures("PalmBark", (128, 108, 86), (74, 58, 44), ringed=True, seed=55)
    make_bark_textures("JungleBark", (88, 72, 54), (44, 48, 32), ringed=False, seed=66)
    print("Generated all botanical foliage & bark textures in", OUT_DIR)


if __name__ == "__main__":
    main()
