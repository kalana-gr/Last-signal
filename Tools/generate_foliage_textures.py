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
    W, H = 512, 512
    img = Image.new("RGBA", (W, H), (36, 82, 24, 0))
    draw = ImageDraw.Draw(img)
    hf = np.zeros((H, W), dtype=np.float32)

    # Central rachis stem along X = W//2 from bottom (Y=500) to tip (Y=18)
    draw.polygon([(251, 505), (261, 505), (258, 18), (254, 18)], fill=(86, 118, 42, 255))

    rng = np.random.default_rng(11)
    # 22 pairs of sweeping pinnate leaflets
    for i in range(22):
        t = i / 21.0
        cy = int(475 - t * 445)
        span = int((195 * math.sin(0.18 + t * 2.55)) + 28)
        droop = int(18 + 32 * (1.0 - t))
        w_leaf = max(5, int(11 * (1.0 - 0.55 * t)))
        for side in (-1, 1):
            g_var = int(rng.integers(-14, 16))
            col = (max(20, 42 + g_var), min(180, 108 + g_var), max(14, 28 + g_var // 2), 255)
            p0 = (256, cy)
            p1 = (256 + side * int(span * 0.55), cy - int(droop * 0.25) - w_leaf)
            p2 = (256 + side * span, cy + droop)
            p3 = (256 + side * int(span * 0.50), cy + int(droop * 0.35) + w_leaf)
            draw.polygon([p0, p1, p2, p3], fill=col)
            # Midrib highlight
            draw.line([p0, p2], fill=(min(255, col[0] + 22), min(255, col[1] + 26), col[2], 255), width=2)

    arr = np.array(img)
    alpha = arr[..., 3].astype(np.float32) / 255.0
    hf = alpha * 0.8
    img.save(OUT_DIR / "PalmFrond_Albedo.png")
    compute_normal_from_height(hf, 3.2).save(OUT_DIR / "PalmFrond_Normal.png")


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
    W, H = 512, 512
    rng = np.random.default_rng(seed)
    xs = np.linspace(0, 1, W, endpoint=False)
    ys = np.linspace(0, 1, H, endpoint=False)
    X, Y = np.meshgrid(xs, ys)
    noise = rng.normal(0.0, 0.08, (H, W)).astype(np.float32)
    if ringed:
        rings = 0.5 + 0.5 * np.sin((Y * 28.0 + 0.3 * np.sin(X * 2.0 * math.pi)) * 2.0 * math.pi)
        pattern = np.clip(0.65 * rings + 0.35 * (0.5 + noise * 3.0), 0.0, 1.0)
    else:
        furrows = 0.5 + 0.5 * np.sin((X * 18.0 + 0.4 * np.sin(Y * 2.0 * math.pi)) * 2.0 * math.pi)
        pattern = np.clip(0.60 * furrows + 0.40 * (0.5 + noise * 3.0), 0.0, 1.0)

    rgb = np.zeros((H, W, 3), dtype=np.uint8)
    for c in range(3):
        rgb[..., c] = np.clip(dark_rgb[c] * (1.0 - pattern) + base_rgb[c] * pattern, 0, 255).astype(np.uint8)
    Image.fromarray(rgb, mode="RGB").save(OUT_DIR / f"{prefix}_Albedo.png")
    compute_normal_from_height(pattern, 3.5).save(OUT_DIR / f"{prefix}_Normal.png")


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
