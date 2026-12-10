"""
Generate weathered research livery texture for Crashed Plane Aegis-4:
  Assets/_Project/Textures/Landmarks/Plane_Aegis4Livery_Albedo.png (1024x256)
"""

import random
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont


OUT_PATH = (
    Path(r"c:\Users\MSI\Documents\Antigravity\unity game")
    / "Assets"
    / "_Project"
    / "Textures"
    / "Landmarks"
    / "Plane_Aegis4Livery_Albedo.png"
)


def load_font(size: int):
    candidates = [
        r"C:\Windows\Fonts\impact.ttf",
        r"C:\Windows\Fonts\arialbd.ttf",
        r"C:\Windows\Fonts\consolab.ttf",
    ]
    for p in candidates:
        if Path(p).exists():
            try:
                return ImageFont.truetype(p, size)
            except OSError:
                pass
    return ImageFont.load_default()


def main():
    w, h = 1024, 256
    img = Image.new("RGBA", (w, h), (204, 206, 201, 255))
    draw = ImageDraw.Draw(img)

    # Panel shading bands
    draw.rectangle([0, 0, w, 34], fill=(182, 185, 180, 255))
    draw.rectangle([0, h - 44, w, h], fill=(154, 157, 152, 255))

    # Research Division cheatline stripes (dark navy + hazard amber)
    draw.rectangle([0, 156, w, 174], fill=(24, 42, 66, 255))
    draw.rectangle([0, 174, w, 188], fill=(208, 128, 28, 255))
    draw.rectangle([0, 188, w, 198], fill=(24, 42, 66, 255))

    # Riveted panel seams & access hatches
    for x in range(128, w, 128):
        draw.line([(x, 0), (x, h)], fill=(122, 126, 124, 255), width=2)
        for y in range(12, h, 20):
            draw.ellipse([x - 5, y, x - 3, y + 2], fill=(110, 112, 110, 255))
            draw.ellipse([x + 3, y, x + 5, y + 2], fill=(110, 112, 110, 255))
    draw.line([(0, 42), (w, 42)], fill=(128, 130, 128, 255), width=2)
    draw.line([(0, 212), (w, 212)], fill=(128, 130, 128, 255), width=2)

    # Crisp stencil lettering
    font_main = load_font(54)
    text = "AEGIS-4  |  RESEARCH DIVISION"
    bbox = draw.textbbox((0, 0), text, font=font_main)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    tx = (w - tw) // 2
    ty = 74 - th // 2
    draw.text((tx + 2, ty + 2), text, font=font_main, fill=(215, 215, 210, 160))
    draw.text((tx, ty), text, font=font_main, fill=(26, 38, 54, 255))

    # Scorch smudges, soot streaks, and rivet weathering
    rng = random.Random(404)
    px = img.load()
    for _ in range(90):
        sx = rng.randint(20, w - 20)
        sy = rng.randint(15, h - 15)
        rx = rng.randint(16, 65)
        ry = rng.randint(8, 28)
        dark = rng.uniform(0.55, 0.85)
        for yy in range(max(0, sy - ry), min(h, sy + ry)):
            for xx in range(max(0, sx - rx), min(w, sx + rx)):
                d2 = ((xx - sx) / rx) ** 2 + ((yy - sy) / ry) ** 2
                if d2 < 1.0:
                    k = 1.0 - (1.0 - d2) * (1.0 - dark) * 0.45
                    r, g, b, a = px[xx, yy]
                    px[xx, yy] = (int(r * k), int(g * k), int(b * k), a)

    OUT_PATH.parent.mkdir(parents=True, exist_ok=True)
    img.save(OUT_PATH)
    print(f"Generated {OUT_PATH} ({OUT_PATH.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
