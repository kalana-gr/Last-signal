"""
Generate a 1025x1025 16-bit unsigned little-endian RAW heightmap, a matching
1024x1024 overgrown dirt trail mask PNG, and a labeled shaded-relief preview
for the 1200m x 1200m Kora Atoll ("LAST SIGNAL").

Coordinate convention (matches Unity TerrainData.SetHeights):
- World footprint: 1200m x 1200m, Max Height: 180m, Sea Level: 14m
- RAW array shape: (1025, 1025) indexed as [row_z, col_x]
  - col_x in [0..1024] -> X in [0..1200] meters (West -> East)
  - row_z in [0..1024] -> Z in [0..1200] meters (South -> North)
- TrailMask PNG: (1024, 1024) grayscale flipped vertically so Unity
  Texture2D.GetPixel(x, z) maps directly to (X, Z) with zero flip.
"""

from __future__ import annotations

from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont


RES = 1025
TRAIL_RES = 1024
SIZE_M = 1200.0
MAX_H = 180.0
SEA_LEVEL = 14.0

LANDMARKS = [
    {
        "name": "Parachute Landing Clearing",
        "short": "1. Landing",
        "x": 600.0,
        "z": 170.0,
        "y": 18.0,
        "flat_r": 24.0,
        "blend_r": 24.0,
        "color": (255, 220, 70),
    },
    {
        "name": "Mountain Overlook Checkpoint",
        "short": "2. Overlook",
        "x": 600.0,
        "z": 440.0,
        "y": 128.0,
        "flat_r": 5.5,
        "blend_r": 16.0,
        "color": (255, 95, 65),
    },
    {
        "name": "Crashed Plane (Aegis-4)",
        "short": "3. Aegis-4 Crash",
        "x": 260.0,
        "z": 580.0,
        "y": 42.0,
        "flat_r": 45.0,
        "blend_r": 28.0,
        "color": (75, 210, 255),
    },
    {
        "name": "Outpost-09 Compound Plateau",
        "short": "4. Outpost-09",
        "x": 910.0,
        "z": 620.0,
        "y": 54.0,
        "flat_r": 95.0,
        "blend_r": 36.0,
        "color": (120, 255, 120),
    },
    {
        "name": "Cave 1 Cliff Face",
        "short": "5. Cave 1",
        "x": 950.0,
        "z": 840.0,
        "y": 36.0,
        "flat_r": 15.0,
        "blend_r": 15.0,
        "color": (210, 130, 255),
    },
    {
        "name": "Cave 2 Cliff Face",
        "short": "6. Cave 2",
        "x": 830.0,
        "z": 970.0,
        "y": 34.0,
        "flat_r": 15.0,
        "blend_r": 15.0,
        "color": (255, 130, 220),
    },
    {
        "name": "Ship Cove (SS Horizon)",
        "short": "7. Ship Cove",
        "x": 650.0,
        "z": 1055.0,
        "y": 13.0,
        "flat_r": 32.0,
        "blend_r": 22.0,
        "color": (70, 155, 255),
    },
]

HIDDEN_CLEARINGS = [
    {
        "name": "Hidden Scout Camp",
        "short": "H1. Scout Camp",
        "x": 410.0,
        "z": 320.0,
        "y": 38.0,
        "flat_r": 16.0,
        "blend_r": 14.0,
        "color": (255, 175, 80),
    },
    {
        "name": "Wrecked Supply Truck Bend",
        "short": "H2. Supply Truck",
        "x": 770.0,
        "z": 480.0,
        "y": 56.0,
        "flat_r": 18.0,
        "blend_r": 14.0,
        "color": (255, 175, 80),
    },
]


def smoothstep(edge0: float, edge1: float, x: np.ndarray | float) -> np.ndarray | float:
    t = np.clip((x - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def smin(a: np.ndarray, b: np.ndarray, k: float = 0.22) -> np.ndarray:
    h_s = np.clip(0.5 + 0.5 * (b - a) / k, 0.0, 1.0)
    return a * h_s + b * (1.0 - h_s) - k * h_s * (1.0 - h_s)


def quintic_fade(t: np.ndarray) -> np.ndarray:
    return t * t * t * (t * (t * 6.0 - 15.0) + 10.0)


def value_noise_2d(
    nx: np.ndarray, nz: np.ndarray, freq: int, rng: np.random.Generator
) -> np.ndarray:
    grid = rng.random((freq + 1, freq + 1), dtype=np.float64)
    fx = np.clip(nx * freq, 0.0, freq - 1e-9)
    fz = np.clip(nz * freq, 0.0, freq - 1e-9)
    ix = np.floor(fx).astype(np.int32)
    iz = np.floor(fz).astype(np.int32)
    tx = quintic_fade(fx - ix)
    tz = quintic_fade(fz - iz)

    v00 = grid[iz, ix]
    v10 = grid[iz, ix + 1]
    v01 = grid[iz + 1, ix]
    v11 = grid[iz + 1, ix + 1]

    v0 = v00 * (1.0 - tx) + v10 * tx
    v1 = v01 * (1.0 - tx) + v11 * tx
    return v0 * (1.0 - tz) + v1 * tz


def fbm_noise(
    nx: np.ndarray,
    nz: np.ndarray,
    base_freq: int,
    octaves: int,
    seed: int,
    ridged: bool = False,
) -> np.ndarray:
    rng = np.random.default_rng(seed)
    total = np.zeros_like(nx, dtype=np.float64)
    amp = 0.5
    norm = 0.0
    freq = base_freq
    for _ in range(octaves):
        n = value_noise_2d(nx, nz, freq, rng)
        if ridged:
            n = 1.0 - np.abs(2.0 * n - 1.0)
            n = n * n
        total += n * amp
        norm += amp
        amp *= 0.5
        freq *= 2
    return total / norm


def sample_bilinear(h: np.ndarray, x_m: float, z_m: float) -> float:
    n_res = h.shape[0]
    fx = np.clip(x_m / SIZE_M * (n_res - 1), 0.0, n_res - 1.000001)
    fz = np.clip(z_m / SIZE_M * (n_res - 1), 0.0, n_res - 1.000001)
    ix = int(np.floor(fx))
    iz = int(np.floor(fz))
    tx = fx - ix
    tz = fz - iz
    v0 = h[iz, ix] * (1.0 - tx) + h[iz, ix + 1] * tx
    v1 = h[iz + 1, ix] * (1.0 - tx) + h[iz + 1, ix + 1] * tx
    return float(v0 * (1.0 - tz) + v1 * tz)


def gaussian_smooth_3x3(h: np.ndarray, iterations: int = 1) -> np.ndarray:
    out = h.copy()
    for _ in range(iterations):
        p = np.pad(out, 1, mode="edge")
        out = (
            4.0 * p[1:-1, 1:-1]
            + 2.0 * (p[:-2, 1:-1] + p[2:, 1:-1] + p[1:-1, :-2] + p[1:-1, 2:])
            + 1.0 * (p[:-2, :-2] + p[:-2, 2:] + p[2:, :-2] + p[2:, 2:])
        ) / 16.0
    return out


def carve_trail(
    h: np.ndarray,
    trail_mask: np.ndarray,
    X: np.ndarray,
    Z: np.ndarray,
    waypoints: list[tuple[float, float, float]],
    half_width: float = 4.2,
    shoulder: float = 11.0,
) -> tuple[np.ndarray, np.ndarray]:
    """Carve gentle walkable corridor and accumulate trail mask intensity."""
    out = h.copy()
    mask = trail_mask.copy()
    for i in range(len(waypoints) - 1):
        x0, z0, y0 = waypoints[i]
        x1, z1, y1 = waypoints[i + 1]
        dx = x1 - x0
        dz = z1 - z0
        seg_len2 = dx * dx + dz * dz
        if seg_len2 < 1e-6:
            continue
        t = np.clip(((X - x0) * dx + (Z - z0) * dz) / seg_len2, 0.0, 1.0)
        cx = x0 + t * dx
        cz = z0 + t * dz
        dist = np.hypot(X - cx, Z - cz)

        st = t * t * (3.0 - 2.0 * t)
        target_y = y0 * (1.0 - st) + y1 * st
        w_h = (1.0 - smoothstep(half_width, half_width + shoulder, dist)) * 0.85
        out = out * (1.0 - w_h) + target_y * w_h

        w_m = 1.0 - smoothstep(half_width * 0.65, half_width + shoulder * 0.45, dist)
        mask = np.maximum(mask, w_m)
    return out, mask


def enforce_sightline(
    h: np.ndarray,
    X: np.ndarray,
    Z: np.ndarray,
    p0: tuple[float, float, float],
    p1: tuple[float, float, float],
    corridor_half_w: float = 20.0,
    corridor_blend: float = 22.0,
    clearance_m: float = 5.5,
    start_protect_r: float = 5.5,
    end_protect_r: float = 45.0,
) -> np.ndarray:
    x0, z0, y0 = p0
    x1, z1, y1 = p1
    dx = x1 - x0
    dz = z1 - z0
    seg_len2 = dx * dx + dz * dz
    t = ((X - x0) * dx + (Z - z0) * dz) / seg_len2
    tc = np.clip(t, 0.0, 1.0)
    cx = x0 + tc * dx
    cz = z0 + tc * dz
    dist = np.hypot(X - cx, Z - cz)
    d_start = np.hypot(X - x0, Z - z0)
    d_end = np.hypot(X - x1, Z - z1)
    end_w = smoothstep(start_protect_r, start_protect_r + 5.0, d_start) * smoothstep(
        end_protect_r, end_protect_r + 16.0, d_end
    )
    lat_w = 1.0 - smoothstep(corridor_half_w, corridor_half_w + corridor_blend, dist)
    w = np.where((t >= 0.0) & (t <= 1.0), end_w * lat_w, 0.0)
    ray_y = (y0 + 1.8) * (1.0 - tc) + (y1 + 2.0) * tc
    max_allowed = ray_y - clearance_m
    capped = np.minimum(h, max_allowed)
    return h * (1.0 - w) + capped * w


def get_trails() -> list[tuple[str, list[tuple[float, float, float]]]]:
    return [
        (
            "Landing -> Overlook",
            [
                (600.0, 170.0, 18.0),
                (520.0, 225.0, 36.0),
                (475.0, 305.0, 54.0),
                (530.0, 365.0, 76.0),
                (625.0, 375.0, 98.0),
                (645.0, 420.0, 114.0),
                (600.0, 440.0, 128.0),
            ],
        ),
        (
            "Hidden Scout Camp Branch",
            [
                (475.0, 305.0, 54.0),
                (442.0, 312.0, 45.0),
                (410.0, 320.0, 38.0),
            ],
        ),
        (
            "Overlook -> West Branch (Aegis-4)",
            [
                (600.0, 440.0, 128.0),
                (510.0, 470.0, 100.0),
                (425.0, 515.0, 74.0),
                (345.0, 545.0, 55.0),
                (260.0, 580.0, 42.0),
            ],
        ),
        (
            "Overlook -> East Branch (Supply Truck -> Outpost Gate)",
            [
                (600.0, 440.0, 128.0),
                (665.0, 395.0, 104.0),
                (740.0, 415.0, 78.0),
                (770.0, 480.0, 56.0),
                (802.0, 555.0, 54.0),
                (830.0, 620.0, 54.0),
            ],
        ),
        (
            "North Coastal Trail -> Cave 1",
            [
                (915.0, 710.0, 54.0),
                (942.0, 775.0, 45.0),
                (950.0, 840.0, 36.0),
            ],
        ),
        (
            "Cave 1 -> Cave 2 (West Flank)",
            [
                (950.0, 840.0, 36.0),
                (885.0, 832.0, 36.0),
                (828.0, 900.0, 34.0),
                (830.0, 970.0, 34.0),
            ],
        ),
        (
            "Cave 2 -> Ship Cove",
            [
                (830.0, 970.0, 34.0),
                (765.0, 1005.0, 26.0),
                (710.0, 1030.0, 18.0),
                (650.0, 1055.0, 13.0),
            ],
        ),
    ]


def build_heightmap() -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    xs = np.linspace(0.0, SIZE_M, RES, dtype=np.float64)
    zs = np.linspace(0.0, SIZE_M, RES, dtype=np.float64)
    X, Z = np.meshgrid(xs, zs)
    nx = X / SIZE_M
    nz = Z / SIZE_M

    # Rich multi-octave volcanic island noise
    warp_x = (fbm_noise(nx, nz, 2, 4, seed=101) - 0.5) * 165.0
    warp_z = (fbm_noise(nx, nz, 2, 4, seed=202) - 0.5) * 165.0
    detail_fbm = fbm_noise(nx, nz, 5, 6, seed=303)
    ridge_noise = fbm_noise(nx, nz, 6, 5, seed=404, ridged=True)
    gully_noise = fbm_noise(nx, nz, 14, 4, seed=606, ridged=True)
    fine_noise = fbm_noise(nx, nz, 24, 4, seed=505)

    wx = X + warp_x * 0.72
    wz = Z + warp_z * 0.72
    dx_c = (wx - 615.0) / 445.0
    dz_c = (wz - 610.0) / 455.0
    r_main = np.hypot(dx_c, dz_c)

    # Organic coastal lobes smoothed together via smin (zero artificial seams)
    d_landing = np.hypot((wx - 600.0) / 215.0, (wz - 245.0) / 175.0)
    d_plane = np.hypot((wx - 315.0) / 205.0, (wz - 585.0) / 210.0)
    d_east = np.hypot((wx - 880.0) / 215.0, (wz - 660.0) / 275.0)
    d_cove_rim = np.hypot((wx - 745.0) / 225.0, (wz - 945.0) / 175.0)

    r_eff = smin(r_main, d_landing, 0.22)
    r_eff = smin(r_eff, d_plane, 0.22)
    r_eff = smin(r_eff, d_east, 0.22)
    r_eff = smin(r_eff, d_cove_rim, 0.22)

    land_t = 1.0 - smoothstep(0.24, 1.12, r_eff)

    # Ocean floor strictly within 0.5m - 8.5m
    ocean_floor = 1.6 + 5.6 * detail_fbm + 1.0 * fine_noise

    # Stepped coastal shelves + wide sandy coves + lush inland valleys
    shelf_step = smoothstep(0.14, 0.24, land_t) * 3.8 + smoothstep(0.32, 0.44, land_t) * 6.0
    inland_band = smoothstep(0.34, 0.98, land_t)
    h = (
        ocean_floor
        + (14.2 - ocean_floor) * smoothstep(0.02, 0.19, land_t)
        + shelf_step
        + 28.0 * inland_band
        + (detail_fbm - 0.5) * 20.0 * smoothstep(0.24, 0.86, land_t)
        + (ridge_noise - 0.35) * 14.0 * smoothstep(0.42, 0.96, land_t)
    )

    # Central volcanic peak massif around Mountain Overlook (600, 440) -> 128m
    d_peak = np.hypot((X + warp_x * 0.22 - 600.0) / 170.0, (Z + warp_z * 0.22 - 438.0) / 160.0)
    peak_dome = np.exp(-2.15 * d_peak * d_peak)
    h += peak_dome * (78.0 + 26.0 * ridge_noise)

    # Secondary rocky volcanic shoulder south-east of peak for dramatic silhouette
    d_shoulder = np.hypot((X - 710.0) / 105.0, (Z - 350.0) / 92.0)
    h += np.exp(-2.4 * d_shoulder * d_shoulder) * (34.0 + 16.0 * ridge_noise)

    # Eroded rain gullies cutting mid-slopes around mountain & ridges
    slope_band = smoothstep(26.0, 52.0, h) * (1.0 - smoothstep(105.0, 138.0, h))
    gully_carve = (1.0 - gully_noise) * 6.5 * slope_band
    h -= gully_carve

    # Cave 1 (950, 840) & Cave 2 (830, 970) steep rocky tunnel ridge between/behind them
    # Centered at (905, 905) peaking >= 92m for deep cave carving
    d_cave_ridge = np.hypot((X - 905.0) / 68.0, (Z - 905.0) / 68.0)
    h += np.exp(-2.3 * d_cave_ridge * d_cave_ridge) * (62.0 + 18.0 * ridge_noise)

    # North-west sea cliffs framing the coast west of Ship Cove
    d_nw_cliff = np.hypot((X - 480.0) / 115.0, (Z - 920.0) / 88.0)
    h += np.exp(-2.2 * d_nw_cliff * d_nw_cliff) * (26.0 + 14.0 * ridge_noise)

    # Ship Cove (650, 1055): shallow bay (13.0m) framed by 16m-22m shoreline cliffs, open north
    dx_cov = X - 650.0
    dz_cov = Z - 1055.0
    r_cov = np.hypot(dx_cov, dz_cov)
    north_channel = smoothstep(15.0, 62.0, dz_cov) * (1.0 - smoothstep(32.0, 74.0, np.abs(dx_cov)))
    ring_w = (
        smoothstep(38.0, 58.0, r_cov)
        * (1.0 - smoothstep(82.0, 114.0, r_cov))
        * (1.0 - north_channel)
    )
    ring_target = 19.0 + 2.8 * (ridge_noise - 0.3)
    h = h * (1.0 - 0.85 * ring_w) + ring_target * (0.85 * ring_w)

    # Carve northern mouth from Ship Cove out to ocean
    channel_w = (1.0 - smoothstep(26.0, 56.0, np.abs(dx_cov))) * smoothstep(1040.0, 1115.0, Z)
    channel_target = 13.0 * (1.0 - smoothstep(1065.0, 1135.0, Z)) + 4.5 * smoothstep(1065.0, 1135.0, Z)
    h = h * (1.0 - channel_w) + channel_target * channel_w

    # Gentle natural smoothing pass
    h = 0.74 * h + 0.26 * gaussian_smooth_3x3(h, iterations=2)

    # Carve winding walkable trails and paint overgrown trail mask
    trail_mask = np.zeros_like(h, dtype=np.float64)
    for _, waypoints in get_trails():
        h, trail_mask = carve_trail(h, trail_mask, X, Z, waypoints, half_width=4.5, shoulder=12.0)

    # Organic overgrowth breakup on the trail mask
    overgrowth = fbm_noise(nx, nz, 18, 4, seed=707)
    patchy = smoothstep(0.28, 0.78, overgrowth)
    trail_mask = np.clip(trail_mask * (0.45 + 0.70 * patchy) - 0.12 * (1.0 - patchy), 0.0, 1.0)
    # Suppress trail mask underwater
    trail_mask *= smoothstep(SEA_LEVEL + 0.8, SEA_LEVEL + 2.5, h)

    # Outer border ocean floor guarantee (0m - 9m within outer ~60m)
    border_dist = np.minimum(np.minimum(X, SIZE_M - X), np.minimum(Z, SIZE_M - Z))
    border_w = 1.0 - smoothstep(25.0, 68.0, border_dist)
    border_floor = np.clip(1.5 + 6.0 * detail_fbm + 1.0 * fine_noise, 0.5, 8.5)
    h = h * (1.0 - border_w) + border_floor * border_w

    # Smoothstep flattening pass at all 7 story landmarks + 2 hidden clearings
    for zone in LANDMARKS + HIDDEN_CLEARINGS:
        d = np.hypot(X - zone["x"], Z - zone["z"])
        w = 1.0 - smoothstep(zone["flat_r"], zone["flat_r"] + zone["blend_r"], d)
        h = h * (1.0 - w) + zone["y"] * w

    # Subtle impact trench at Crashed Plane (Aegis-4) along approach vector (302,556 -> 266,576)
    tx0, tz0 = 302.0, 556.0
    tx1, tz1 = 266.0, 576.0
    tdx, tdz = tx1 - tx0, tz1 - tz0
    tt = np.clip(((X - tx0) * tdx + (Z - tz0) * tdz) / (tdx * tdx + tdz * tdz), 0.0, 1.0)
    tdist = np.hypot(X - (tx0 + tt * tdx), Z - (tz0 + tt * tdz))
    trench_w = (1.0 - smoothstep(2.5, 7.5, tdist)) * smoothstep(0.0, 0.18, tt) * (1.0 - smoothstep(0.75, 1.0, tt))
    h -= 1.15 * trench_w

    # Final sightline enforcement from Mountain Overlook (600, 440, 128) West & East
    h = enforce_sightline(
        h, X, Z, (600.0, 440.0, 128.0), (260.0, 580.0, 42.0),
        corridor_half_w=20.0, corridor_blend=24.0, clearance_m=6.0,
        start_protect_r=5.5, end_protect_r=45.0,
    )
    h = enforce_sightline(
        h, X, Z, (600.0, 440.0, 128.0), (910.0, 620.0, 54.0),
        corridor_half_w=20.0, corridor_blend=24.0, clearance_m=6.0,
        start_protect_r=5.5, end_protect_r=95.0,
    )

    h = np.clip(h, 0.0, MAX_H)
    return X, Z, h, trail_mask


def export_raw(h: np.ndarray, out_path: Path) -> None:
    out_path.parent.mkdir(parents=True, exist_ok=True)
    scaled = np.clip(h / MAX_H, 0.0, 1.0) * 65535.0
    raw_u16 = np.rint(scaled).astype("<u2")
    assert raw_u16.shape == (RES, RES)
    raw_u16.tofile(out_path)


def export_trail_mask(trail_mask: np.ndarray, out_path: Path) -> None:
    """Export 1024x1024 grayscale trail mask flipped for Unity Texture2D.GetPixel(x, z)."""
    out_path.parent.mkdir(parents=True, exist_ok=True)
    img_u8 = np.rint(np.clip(np.flipud(trail_mask), 0.0, 1.0) * 255.0).astype(np.uint8)
    img = Image.fromarray(img_u8, mode="L").resize((TRAIL_RES, TRAIL_RES), Image.Resampling.BILINEAR)
    img.save(out_path)


def verify_terrain(h: np.ndarray, X: np.ndarray, Z: np.ndarray) -> None:
    print("=== Kora Atoll 1200m Heightmap Verification ===")
    for lm in LANDMARKS + HIDDEN_CLEARINGS:
        sampled = sample_bilinear(h, lm["x"], lm["z"])
        delta = sampled - lm["y"]
        status = "PASS" if abs(delta) <= 0.5 else "FAIL"
        print(
            f"  [{status}] {lm['name']:30s} ({lm['x']:6.1f}, {lm['z']:6.1f}) "
            f"Target={lm['y']:6.2f}m | Sampled={sampled:6.2f}m | Delta={delta:+.3f}m"
        )
        if abs(delta) > 0.5:
            raise RuntimeError(f"Landmark {lm['name']} deviation {delta:+.3f}m exceeds 0.5m")

    # Cave ridge height behind Cave 1 & Cave 2
    ridge_mask = (X >= 875.0) & (X <= 945.0) & (Z >= 870.0) & (Z <= 945.0)
    ridge_max = float(np.max(h[ridge_mask]))
    print(f"  [{'PASS' if ridge_max >= 85.0 else 'FAIL'}] Cave 1/2 Tunnel Ridge Max Height = {ridge_max:.2f}m (req >= 85.0m)")
    if ridge_max < 85.0:
        raise RuntimeError(f"Cave tunnel ridge too low: {ridge_max:.2f}m")

    # Outer border ocean floor check (outer 20m ring)
    edge_mask = (X <= 20.0) | (X >= SIZE_M - 20.0) | (Z <= 20.0) | (Z >= SIZE_M - 20.0)
    edge_min = float(np.min(h[edge_mask]))
    edge_max = float(np.max(h[edge_mask]))
    print(f"  [{'PASS' if edge_max <= 9.0 and edge_min >= 0.0 else 'FAIL'}] Outer Border Ocean Floor = [{edge_min:.2f}m .. {edge_max:.2f}m] (req 0m..9m)")
    if edge_max > 9.0:
        raise RuntimeError(f"Outer border exceeds 9m: {edge_max:.2f}m")

    # Sightline checks from Mountain Overlook (eye +1.8m)
    overlook_y = sample_bilinear(h, 600.0, 440.0) + 1.8
    for target_name, tx, tz in [("Crashed Plane (Aegis-4)", 260.0, 580.0), ("Outpost-09 Plateau", 910.0, 620.0)]:
        target_y = sample_bilinear(h, tx, tz) + 2.0
        min_clear = 999.0
        for s in np.linspace(0.015, 0.985, 300):
            px = 600.0 * (1.0 - s) + tx * s
            pz = 440.0 * (1.0 - s) + tz * s
            ray_y = overlook_y * (1.0 - s) + target_y * s
            terr_y = sample_bilinear(h, px, pz)
            min_clear = min(min_clear, ray_y - terr_y)
        status = "PASS" if min_clear >= 0.45 else "FAIL"
        print(f"  [{status}] Sightline Overlook -> {target_name:24s}: Min Clearance = {min_clear:.2f}m")
        if min_clear < 0.45:
            raise RuntimeError(f"Sightline to {target_name} blocked (clearance {min_clear:.2f}m)")

    # Trail slope check (<= 22 degrees)
    max_slope_deg = 0.0
    worst_seg = ""
    for tname, wps in get_trails():
        for i in range(len(wps) - 1):
            x0, z0, _ = wps[i]
            x1, z1, _ = wps[i + 1]
            dist = float(np.hypot(x1 - x0, z1 - z0))
            if dist < 1.0:
                continue
            y0 = sample_bilinear(h, x0, z0)
            y1 = sample_bilinear(h, x1, z1)
            slope_deg = float(np.degrees(np.arctan2(abs(y1 - y0), dist)))
            if slope_deg > max_slope_deg:
                max_slope_deg = slope_deg
                worst_seg = f"{tname} seg {i}"
    print(f"  [{'PASS' if max_slope_deg <= 22.0 else 'FAIL'}] Max Trail Longitudinal Slope = {max_slope_deg:.2f} deg ({worst_seg}, req <= 22.0 deg)")
    if max_slope_deg > 22.0:
        raise RuntimeError(f"Trail slope exceeds 22 deg: {max_slope_deg:.2f} deg on {worst_seg}")


def render_preview(h: np.ndarray, trail_mask: np.ndarray, out_path: Path) -> None:
    out_path.parent.mkdir(parents=True, exist_ok=True)
    h_img = np.flipud(h)
    t_img = np.flipud(trail_mask)

    step = SIZE_M / (RES - 1)
    dz_dy, dx_dx = np.gradient(h_img, step, step)
    nx_s = -dx_dx
    nz_s = dz_dy
    ny_s = np.ones_like(h_img)
    inv_len = 1.0 / np.sqrt(nx_s * nx_s + ny_s * ny_s + nz_s * nz_s)
    nx_s *= inv_len
    ny_s *= inv_len
    nz_s *= inv_len

    sun = np.array([-0.48, 0.56, 0.67])
    sun /= np.linalg.norm(sun)
    shade = 0.42 + 0.68 * np.clip(nx_s * sun[0] + ny_s * sun[1] + nz_s * sun[2], 0.18, 1.0)
    slope_deg = np.degrees(np.arccos(np.clip(ny_s, -1.0, 1.0)))

    deep_ocean = np.array([13.0, 44.0, 68.0])
    shallow_ocean = np.array([32.0, 118.0, 134.0])
    sand = np.array([224.0, 204.0, 150.0])
    low_jungle = np.array([58.0, 118.0, 58.0])
    mid_jungle = np.array([42.0, 92.0, 48.0])
    high_moss = np.array([94.0, 112.0, 64.0])
    rock = np.array([124.0, 118.0, 114.0])
    trail_dirt = np.array([138.0, 108.0, 72.0])

    t_sea = np.clip(h_img / SEA_LEVEL, 0.0, 1.0)[..., None]
    ocean_col = deep_ocean * (1.0 - t_sea) + shallow_ocean * t_sea

    t_sand = smoothstep(SEA_LEVEL, 18.5, h_img)[..., None]
    t_mid = smoothstep(20.0, 62.0, h_img)[..., None]
    t_high = smoothstep(88.0, 122.0, h_img)[..., None]
    land_col = sand * (1.0 - t_sand) + low_jungle * t_sand
    land_col = land_col * (1.0 - t_mid) + mid_jungle * t_mid
    land_col = land_col * (1.0 - t_high) + high_moss * t_high

    rock_w = np.maximum(smoothstep(27.0, 35.0, slope_deg), smoothstep(105.0, 132.0, h_img))[..., None]
    land_col = land_col * (1.0 - rock_w) + rock * rock_w
    land_col = land_col * (1.0 - 0.72 * t_img[..., None]) + trail_dirt * (0.72 * t_img[..., None])

    is_land = (h_img >= SEA_LEVEL)[..., None]
    rgb = np.where(is_land, land_col * shade[..., None], ocean_col * (0.75 + 0.25 * shade[..., None]))

    contour = (np.abs((h_img % 15.0) - 7.5) > 7.1) & (h_img > SEA_LEVEL + 0.6)
    rgb[contour] *= 0.80
    shoreline = np.abs(h_img - SEA_LEVEL) < 0.45
    rgb[shoreline] = np.array([235.0, 240.0, 220.0])

    img_small = Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), mode="RGB")
    img = img_small.resize((1200, 1200), Image.Resampling.BILINEAR)
    draw = ImageDraw.Draw(img, "RGBA")

    def to_px(x_m: float, z_m: float) -> tuple[float, float]:
        return (x_m / SIZE_M) * 1200.0, (1.0 - z_m / SIZE_M) * 1200.0

    for _, wps in get_trails():
        pts = [to_px(x, z) for x, z, _ in wps]
        draw.line(pts, fill=(255, 240, 190, 175), width=3)

    font = ImageFont.load_default()
    offsets = {
        "1. Landing": (18, -18),
        "2. Overlook": (-120, -34),
        "3. Aegis-4 Crash": (-70, 22),
        "4. Outpost-09": (18, -22),
        "5. Cave 1": (-130, -16),
        "6. Cave 2": (-145, -14),
        "7. Ship Cove": (-155, -32),
        "H1. Scout Camp": (-150, -14),
        "H2. Supply Truck": (16, 12),
    }

    for zone in LANDMARKS + HIDDEN_CLEARINGS:
        px, py = to_px(zone["x"], zone["z"])
        r = (zone["flat_r"] / SIZE_M) * 1200.0
        col = zone["color"]
        draw.ellipse([px - r, py - r, px + r, py + r], outline=(*col, 200), width=2)
        draw.ellipse([px - 6, py - 6, px + 6, py + 6], fill=(*col, 255), outline=(15, 15, 15, 255), width=2)
        ox, oy = offsets.get(zone["short"], (14, -14))
        lx, ly = px + ox, py + oy
        sampled = sample_bilinear(h, zone["x"], zone["z"])
        label = f"{zone['short']}\n({int(zone['x'])},{int(zone['z'])}) Y={sampled:.1f}m"
        bbox = draw.multiline_textbbox((lx, ly), label, font=font)
        pad = 5
        draw.rectangle(
            [bbox[0] - pad, bbox[1] - pad, bbox[2] + pad, bbox[3] + pad],
            fill=(12, 16, 22, 215),
            outline=(*col, 240),
            width=1,
        )
        draw.multiline_text((lx, ly), label, fill=(245, 248, 250, 255), font=font)

    draw.rectangle([16, 16, 510, 58], fill=(12, 16, 22, 215), outline=(180, 200, 215, 180), width=1)
    draw.text((26, 24), "KORA ATOLL (LAST SIGNAL) - 1200m x 1200m | Max 180m | Sea 14m", fill=(245, 248, 250, 255), font=font)
    draw.text((26, 40), "North (+Z) UP | East (+X) RIGHT | Circles = Flattened Landmark/Clearing Zones", fill=(185, 215, 225, 255), font=font)

    sb_len = (200.0 / SIZE_M) * 1200.0
    draw.rectangle([20, 1142, 20 + sb_len + 46, 1178], fill=(12, 16, 22, 210))
    draw.line([(28, 1166), (28 + sb_len, 1166)], fill=(255, 255, 255, 255), width=4)
    draw.text((28, 1148), "200m", fill=(255, 255, 255, 255), font=font)

    draw.ellipse([1136, 20, 1178, 62], fill=(12, 16, 22, 215), outline=(255, 255, 255, 210), width=2)
    draw.text((1153, 34), "N", fill=(255, 220, 100, 255), font=font)

    img.save(out_path)


def main() -> None:
    repo_root = Path(__file__).resolve().parent.parent
    raw_path = repo_root / "Assets" / "_Project" / "Terrain" / "KoraAtoll_Heightmap.raw"
    mask_path = repo_root / "Assets" / "_Project" / "Terrain" / "KoraAtoll_TrailMask.png"
    preview_path = repo_root / "Tools" / "KoraAtoll_Preview.png"

    X, Z, h, trail_mask = build_heightmap()
    verify_terrain(h, X, Z)
    export_raw(h, raw_path)
    export_trail_mask(trail_mask, mask_path)
    render_preview(h, trail_mask, preview_path)

    print(f"Exported RAW heightmap : {raw_path} ({raw_path.stat().st_size} bytes)")
    print(f"Exported TrailMask PNG : {mask_path} ({mask_path.stat().st_size} bytes)")
    print(f"Exported Preview PNG   : {preview_path} ({preview_path.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
