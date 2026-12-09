"""
Generate a weathered 1024x256 hull nameplate texture for the abandoned freighter
SS Horizon ("SS HORIZON — IMO 784291") at
Assets/_Project/Textures/Landmarks/Ship_SSHorizonName_Albedo.png.
"""

from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont


OUT_PATH = Path(r"c:\Users\MSI\Documents\Antigravity\unity game\Assets\_Project\Textures\Landmarks\Ship_SSHorizonName_Albedo.png")


def load_font(size: int) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    candidates = [
        r"C:\Windows\Fonts\arialbd.ttf",
        r"C:\Windows\Fonts\bahnschrift.ttf",
        r"C:\Windows\Fonts\consolab.ttf",
        r"C:\Windows\Fonts\impact.ttf",
    ]
    for path in candidates:
        p = Path(path)
        if p.exists():
            return ImageFont.truetype(str(p), size=size)
    return ImageFont.load_default()


def main():
    W, H = 1024, 256
    rng = np.random.default_rng(784291)

    # Dark marine slate-navy steel hull background with subtle horizontal strake shading
    y_norm = np.linspace(0.0, 1.0, H)[:, None]
    x_norm = np.linspace(0.0, 1.0, W)[None, :]

    grain = rng.normal(0.0, 12.0, (H, W))
    salt = np.maximum(0.0, np.sin(y_norm * 14.0) * 0.4 + rng.normal(0.0, 0.25, (H, W))) * 22.0
    r = np.clip(28.0 + grain + salt * 0.8, 12, 110)
    g = np.clip(38.0 + grain + salt * 0.85, 16, 120)
    b = np.clip(46.0 + grain + salt * 0.9, 20, 130)

    # Vertical rust drip streaks from top weld line & rivets
    for dx in range(18, W - 18, 42):
        drip_len = int(rng.integers(30, 175))
        drip_w = int(rng.integers(4, 11))
        for yy in range(0, drip_len):
            fade = (1.0 - yy / max(1, drip_len)) * 0.65
            r[yy, max(0, dx - drip_w):min(W, dx + drip_w)] = (
                r[yy, max(0, dx - drip_w):min(W, dx + drip_w)] * (1.0 - fade) + 125.0 * fade
            )
            g[yy, max(0, dx - drip_w):min(W, dx + drip_w)] = (
                g[yy, max(0, dx - drip_w):min(W, dx + drip_w)] * (1.0 - fade) + 52.0 * fade
            )
            b[yy, max(0, dx - drip_w):min(W, dx + drip_w)] = (
                b[yy, max(0, dx - drip_w):min(W, dx + drip_w)] * (1.0 - fade) + 28.0 * fade
            )

    rgb = np.stack([r, g, b], axis=-1).astype(np.uint8)
    img = Image.fromarray(rgb, mode="RGB")
    draw = ImageDraw.Draw(img)

    # Outer riveted border frame
    draw.rectangle([10, 10, W - 11, H - 11], outline=(118, 62, 34), width=6)
    for rx in range(28, W - 20, 48):
        for ry in (22, H - 22):
            draw.ellipse([rx - 5, ry - 5, rx + 5, ry + 5], fill=(95, 98, 102), outline=(28, 30, 32))

    # Crisp stencil lettering
    font_main = load_font(94)
    font_sub = load_font(38)

    title = "SS HORIZON"
    sub = "IMO 784291  \u2022  PORT OF SUVA"
    tb = draw.textbbox((0, 0), title, font=font_main)
    tw = tb[2] - tb[0]
    tx = (W - tw) // 2
    draw.text((tx + 4, 42), title, font=font_main, fill=(14, 16, 18))
    draw.text((tx, 38), title, font=font_main, fill=(228, 224, 210))

    sb = draw.textbbox((0, 0), sub, font=font_sub)
    sw = sb[2] - sb[0]
    sx = (W - sw) // 2
    draw.text((sx + 2, 162), sub, font=font_sub, fill=(14, 16, 18))
    draw.text((sx, 160), sub, font=font_sub, fill=(208, 174, 96))

    # Apply subtle rust weathering scratches over painted text
    arr = np.array(img, dtype=np.float32)
    scratch = rng.random((H, W))
    peel = scratch > 0.94
    arr[peel, 0] = arr[peel, 0] * 0.4 + 92.0 * 0.6
    arr[peel, 1] = arr[peel, 1] * 0.4 + 44.0 * 0.6
    arr[peel, 2] = arr[peel, 2] * 0.4 + 26.0 * 0.6
    img_out = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), mode="RGB")

    OUT_PATH.parent.mkdir(parents=True, exist_ok=True)
    img_out.save(OUT_PATH)
    print(f"Generated ship nameplate texture: {OUT_PATH} ({OUT_PATH.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
