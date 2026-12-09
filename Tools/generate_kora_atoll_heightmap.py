"""
Generate a 513x513 16-bit unsigned little-endian RAW heightmap and labeled
shaded-relief preview for Kora Atoll ("LAST SIGNAL").

Coordinate convention (matches Unity TerrainData.SetHeights):
- World footprint: 600m x 600m, Max Height: 120m, Sea Level: 10m
- Array shape: (513, 513) indexed as [row_z, col_x]
  - col_x in [0..512] -> X in [0..600] meters (West -> East)
  - row_z in [0..512] -> Z in [0..600] meters (South -> North)
"""

from __future__ import annotations

from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont


RES = 513
SIZE_M = 600.0
MAX_H = 120.0
SEA_LEVEL = 10.0

LANDMARKS = [
    {
        "name": "Parachute Landing",
        "short": "1. Landing",
        "x": 300.0,
        "z": 90.0,
        "y": 13.0,
        "flat_r": 15.0,
        "blend_r": 15.0,
        "color": (255, 220, 70),
    },
    {
        "name": "Mountain Overlook",
        "short": "2. Overlook",
        "x": 300.0,
        "z": 220.0,
        "y": 82.0,
        "flat_r": 4.0,
        "blend_r": 14.0,
        "color": (255, 95, 65),
    },
    {
        "name": "Crashed Plane (Aegis-4)",
        "short": "3. Aegis-4 Plane",
        "x": 140.0,
        "z": 290.0,
        "y": 28.0,
        "flat_r": 28.0,
        "blend_r": 18.0,
        "color": (75, 210, 255),
    },
    {
        "name": "Outpost-09 Camp",
        "short": "4. Outpost-09",
        "x": 450.0,
        "z": 310.0,
        "y": 36.0,
        "flat_r": 48.0,
        "blend_r": 22.0,
        "color": (120, 255, 120),
    },
    {
        "name": "Cave 1 Cliff Face",
        "short": "5. Cave 1",
        "x": 480.0,
        "z": 420.0,
        "y": 24.0,
        "flat_r": 9.0,
        "blend_r": 11.0,
        "color": (210, 130, 255),
    },
    {
        "name": "Cave 2 Cliff Face",
        "short": "6. Cave 2",
        "x": 430.0,
        "z": 490.0,
        "y": 24.0,
        "flat_r": 9.0,
        "blend_r": 11.0,
        "color": (255, 130, 220),
    },
    {
        "name": "Ship Cove (SS Horizon)",
        "short": "7. Ship Cove",
        "x": 340.0,
        "z": 535.0,
        "y": 9.5,
        "flat_r": 18.0,
        "blend_r": 14.0,
        "color": (70, 155, 255),
    },
]


def smoothstep(edge0: float, edge1: float, x: np.ndarray | float) -> np.ndarray | float:
    t = np.clip((x - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def quintic_fade(t: np.ndarray) -> np.ndarray:
    return t * t * t * (t * (t * 6.0 - 15.0) + 10.0)


def value_noise_2d(
    nx: np.ndarray, nz: np.ndarray, freq: int, rng: np.random.Generator
) -> np.ndarray:
    """Deterministic smooth 2D value noise over normalized coordinates [0, 1]."""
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
    fx = np.clip(x_m / SIZE_M * (RES - 1), 0.0, RES - 1.000001)
    fz = np.clip(z_m / SIZE_M * (RES - 1), 0.0, RES - 1.000001)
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
    X: np.ndarray,
    Z: np.ndarray,
    waypoints: list[tuple[float, float, float | None]],
    half_width: float = 6.0,
    shoulder: float = 14.0,
) -> np.ndarray:
    """Blend a gentle walkable corridor along a polyline of (x, z, optional_y)."""
    pts: list[tuple[float, float, float]] = []
    for x, z, y in waypoints:
        pts.append((x, z, sample_bilinear(h, x, z) if y is None else y))

    out = h.copy()
    for i in range(len(pts) - 1):
        x0, z0, y0 = pts[i]
        x1, z1, y1 = pts[i + 1]
        dx = x1 - x0
        dz = z1 - z0
        seg_len2 = dx * dx + dz * dz
        if seg_len2 < 1e-6:
            continue
        t = np.clip(((X - x0) * dx + (Z - z0) * dz) / seg_len2, 0.0, 1.0)
        cx = x0 + t * dx
        cz = z0 + t * dz
        dist = np.hypot(X - cx, Z - cz)
        # Smooth S-curve elevation transition along each segment
        st = t * t * (3.0 - 2.0 * t)
        target_y = y0 * (1.0 - st) + y1 * st
        w = (1.0 - smoothstep(half_width, half_width + shoulder, dist)) * 0.88
        out = out * (1.0 - w) + target_y * w
    return out


def enforce_sightline(
    h: np.ndarray,
    X: np.ndarray,
    Z: np.ndarray,
    p0: tuple[float, float, float],
    p1: tuple[float, float, float],
    corridor_half_w: float = 12.0,
    corridor_blend: float = 14.0,
    clearance_m: float = 3.5,
    start_protect_r: float = 5.5,
    end_protect_r: float = 28.0,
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
    # Taper smoothly right outside the summit rim and target clearing
    end_w = smoothstep(start_protect_r, start_protect_r + 3.5, d_start) * smoothstep(
        end_protect_r, end_protect_r + 12.0, d_end
    )
    lat_w = 1.0 - smoothstep(corridor_half_w, corridor_half_w + corridor_blend, dist)
    w = np.where((t >= 0.0) & (t <= 1.0), end_w * lat_w, 0.0)
    # Eye is +1.8m at overlook and target +2.0m; cap terrain below straight sightline
    ray_y = (y0 + 1.8) * (1.0 - tc) + (y1 + 2.0) * tc
    max_allowed = ray_y - clearance_m
    capped = np.minimum(h, max_allowed)
    return h * (1.0 - w) + capped * w


def build_heightmap() -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    xs = np.linspace(0.0, SIZE_M, RES, dtype=np.float64)
    zs = np.linspace(0.0, SIZE_M, RES, dtype=np.float64)
    X, Z = np.meshgrid(xs, zs)
    nx = X / SIZE_M
    nz = Z / SIZE_M

    # Multi-octave fBm and ridged noise fields
    warp_x = (fbm_noise(nx, nz, 2, 4, seed=101) - 0.5) * 95.0
    warp_z = (fbm_noise(nx, nz, 2, 4, seed=202) - 0.5) * 95.0
    detail_fbm = fbm_noise(nx, nz, 4, 6, seed=303)
    ridge_noise = fbm_noise(nx, nz, 5, 5, seed=404, ridged=True)
    fine_noise = fbm_noise(nx, nz, 16, 4, seed=505)

    # Organic volcanic island silhouette centered around (308, 305)
    # Warped by large-scale noise for natural bays and headlands (no uniform oval)
    wx = X + warp_x * 0.72
    wz = Z + warp_z * 0.72
    dx_c = (wx - 308.0) / 225.0
    dz_c = (wz - 305.0) / 230.0
    r_main = np.hypot(dx_c, dz_c)

    # Smooth organic coastal lobes blended with smooth-minimum (no sharp creases)
    d_landing = np.hypot((wx - 300.0) / 118.0, (wz - 135.0) / 96.0)
    d_plane = np.hypot((wx - 175.0) / 112.0, (wz - 290.0) / 112.0)
    d_east = np.hypot((wx - 432.0) / 110.0, (wz - 335.0) / 145.0)
    d_cove_rim = np.hypot((wx - 375.0) / 112.0, (wz - 470.0) / 90.0)

    def smin(a: np.ndarray, b: np.ndarray, k: float = 0.22) -> np.ndarray:
        h_s = np.clip(0.5 + 0.5 * (b - a) / k, 0.0, 1.0)
        return a * h_s + b * (1.0 - h_s) - k * h_s * (1.0 - h_s)

    r_eff = smin(r_main, d_landing)
    r_eff = smin(r_eff, d_plane)
    r_eff = smin(r_eff, d_east)
    r_eff = smin(r_eff, d_cove_rim)

    # Smooth inland factor: 0 in deep ocean (r >= 1.12) -> 1 deep inland (r <= 0.25)
    land_t = 1.0 - smoothstep(0.25, 1.12, r_eff)

    # Ocean floor strictly within 0.5m - 6.8m
    ocean_floor = 1.4 + 4.2 * detail_fbm + 0.8 * fine_noise

    # Gentle coastal profile: ocean -> shallow shelf -> wide sandy beach (10-14m) -> lush jungle hills (14-32m)
    beach_band = smoothstep(0.14, 0.42, land_t)
    inland_band = smoothstep(0.36, 0.98, land_t)
    h = (
        ocean_floor
        + (10.1 - ocean_floor) * smoothstep(0.02, 0.20, land_t)
        + 4.2 * beach_band
        + 17.5 * inland_band
        + (detail_fbm - 0.5) * 12.0 * smoothstep(0.25, 0.85, land_t)
        + (ridge_noise - 0.35) * 9.0 * smoothstep(0.45, 0.95, land_t)
    )

    # Central volcanic peak massif around Mountain Overlook (300, 220) -> ~82m
    d_peak = np.hypot((X + warp_x * 0.25 - 300.0) / 88.0, (Z + warp_z * 0.25 - 218.0) / 82.0)
    peak_dome = np.exp(-2.3 * d_peak * d_peak)
    h += peak_dome * (52.0 + 18.0 * ridge_noise)

    # Secondary rocky shoulder south-east of peak for natural volcanic silhouette
    d_shoulder = np.hypot((X - 348.0) / 54.0, (Z - 178.0) / 48.0)
    h += np.exp(-2.6 * d_shoulder * d_shoulder) * (24.0 + 10.0 * ridge_noise)

    # Cave 1 (480, 420) & Cave 2 (430, 490) steep rocky tunnel ridge between them at (456, 456)
    # Rises to 62m-68m behind both cave faces so a tunnel can be carved through solid cliff rock
    d_cave_ridge = np.hypot((X - 456.0) / 34.0, (Z - 456.0) / 34.0)
    h += np.exp(-2.4 * d_cave_ridge * d_cave_ridge) * (42.0 + 12.0 * ridge_noise)

    # Subtle coastal headland cliff west of Ship Cove
    d_nw_cliff = np.hypot((X - 245.0) / 55.0, (Z - 465.0) / 45.0)
    h += np.exp(-2.2 * d_nw_cliff * d_nw_cliff) * (18.0 + 9.0 * ridge_noise)

    # Ship Cove (340, 535): carve a bay opening north (+Z) ringed by a 12m-15m shoreline horseshoe
    dx_cov = X - 340.0
    dz_cov = Z - 535.0
    r_cov = np.hypot(dx_cov, dz_cov)
    # Ring arc around south/east/west of cove (30m..56m radius, excluding northern channel)
    north_channel = smoothstep(8.0, 32.0, dz_cov) * (1.0 - smoothstep(18.0, 40.0, np.abs(dx_cov)))
    ring_w = (
        smoothstep(22.0, 34.0, r_cov)
        * (1.0 - smoothstep(48.0, 66.0, r_cov))
        * (1.0 - north_channel)
    )
    ring_target = 13.6 + 1.1 * (fine_noise - 0.5)
    h = h * (1.0 - 0.85 * ring_w) + ring_target * (0.85 * ring_w)

    # Carve northern mouth out from Ship Cove (340, 535) to deep ocean (Z > 565)
    channel_w = (1.0 - smoothstep(14.0, 30.0, np.abs(dx_cov))) * smoothstep(525.0, 565.0, Z)
    channel_target = 9.5 * (1.0 - smoothstep(540.0, 580.0, Z)) + 3.2 * smoothstep(540.0, 580.0, Z)
    h = h * (1.0 - channel_w) + channel_target * channel_w

    # Light natural erosion smoothing on lowlands while keeping steep slopes crisp
    h_smooth = gaussian_smooth_3x3(h, iterations=2)
    h = 0.72 * h + 0.28 * h_smooth

    # Carve gentle walkable trail corridors connecting all story beats
    trails = [
        # Landing -> Mountain Overlook (switchback ascent)
        [(300.0, 90.0, 13.0), (255.0, 130.0, 28.0), (242.0, 178.0, 48.0), (272.0, 205.0, 68.0), (300.0, 220.0, 82.0)],
        # Mountain Overlook -> Crashed Plane
        [(300.0, 220.0, 82.0), (250.0, 244.0, 58.0), (195.0, 268.0, 40.0), (140.0, 290.0, 28.0)],
        # Mountain Overlook -> Outpost-09
        [(300.0, 220.0, 82.0), (350.0, 252.0, 60.0), (398.0, 282.0, 44.0), (450.0, 310.0, 36.0)],
        # Outpost-09 -> Cave 1
        [(450.0, 310.0, 36.0), (470.0, 365.0, 30.0), (480.0, 420.0, 24.0)],
        # Cave 1 -> Cave 2 (west-flanking coastal trail around the 55m+ tunnel ridge)
        [(480.0, 420.0, 24.0), (442.0, 412.0, 24.0), (408.0, 452.0, 22.0), (430.0, 490.0, 24.0)],
        # Cave 2 -> Ship Cove
        [(430.0, 490.0, 24.0), (395.0, 510.0, 18.0), (366.0, 522.0, 13.0), (340.0, 535.0, 9.5)],
    ]
    for trail in trails:
        h = carve_trail(h, X, Z, trail, half_width=5.5, shoulder=12.0)

    # Outer border ocean floor guarantee (0m - 7m within ~36m of map edges)
    border_dist = np.minimum(np.minimum(X, SIZE_M - X), np.minimum(Z, SIZE_M - Z))
    border_w = 1.0 - smoothstep(14.0, 38.0, border_dist)
    border_floor = np.clip(1.0 + 4.5 * detail_fbm + 0.8 * fine_noise, 0.5, 6.5)
    h = h * (1.0 - border_w) + border_floor * border_w

    # Smoothstep flattening pass at all 7 story landmark zones
    for lm in LANDMARKS:
        d = np.hypot(X - lm["x"], Z - lm["z"])
        w = 1.0 - smoothstep(lm["flat_r"], lm["flat_r"] + lm["blend_r"], d)
        h = h * (1.0 - w) + lm["y"] * w

    # Final sightline enforcement from Mountain Overlook to Crashed Plane and Outpost-09
    # Runs after flattening so the summit rim drops away cleanly along both sightline rays
    h = enforce_sightline(
        h, X, Z, (300.0, 220.0, 82.0), (140.0, 290.0, 28.0),
        corridor_half_w=14.0, corridor_blend=16.0, clearance_m=4.5,
        start_protect_r=4.0, end_protect_r=28.0,
    )
    h = enforce_sightline(
        h, X, Z, (300.0, 220.0, 82.0), (450.0, 310.0, 36.0),
        corridor_half_w=14.0, corridor_blend=16.0, clearance_m=4.5,
        start_protect_r=4.0, end_protect_r=48.0,
    )

    h = np.clip(h, 0.0, MAX_H)
    return X, Z, h


def export_raw(h: np.ndarray, out_path: Path) -> None:
    out_path.parent.mkdir(parents=True, exist_ok=True)
    scaled = np.clip(h / MAX_H, 0.0, 1.0) * 65535.0
    raw_u16 = np.rint(scaled).astype("<u2")
    assert raw_u16.shape == (RES, RES)
    raw_u16.tofile(out_path)


def verify_terrain(h: np.ndarray, X: np.ndarray, Z: np.ndarray) -> None:
    print("=== Kora Atoll Heightmap Verification ===")
    for lm in LANDMARKS:
        sampled = sample_bilinear(h, lm["x"], lm["z"])
        delta = sampled - lm["y"]
        status = "PASS" if abs(delta) <= 0.5 else "FAIL"
        print(
            f"  [{status}] {lm['name']:24s} ({lm['x']:5.1f}, {lm['z']:5.1f}) "
            f"Target={lm['y']:5.2f}m | Sampled={sampled:5.2f}m | Delta={delta:+.3f}m"
        )
        if abs(delta) > 0.5:
            raise RuntimeError(f"Landmark {lm['name']} deviation {delta:+.3f}m exceeds 0.5m")

    # Cave ridge height behind Cave 1 & Cave 2
    ridge_mask = (X >= 440.0) & (X <= 480.0) & (Z >= 435.0) & (Z <= 475.0)
    ridge_max = float(np.max(h[ridge_mask]))
    print(f"  [{'PASS' if ridge_max >= 55.0 else 'FAIL'}] Cave 1/2 Tunnel Ridge Max Height = {ridge_max:.2f}m (req >= 55.0m)")
    if ridge_max < 55.0:
        raise RuntimeError(f"Cave tunnel ridge too low: {ridge_max:.2f}m")

    # Outer border ocean floor check (outer 12m ring)
    edge_mask = (X <= 12.0) | (X >= SIZE_M - 12.0) | (Z <= 12.0) | (Z >= SIZE_M - 12.0)
    edge_min = float(np.min(h[edge_mask]))
    edge_max = float(np.max(h[edge_mask]))
    print(f"  [{'PASS' if edge_max <= 7.0 and edge_min >= 0.0 else 'FAIL'}] Outer Border Ocean Floor = [{edge_min:.2f}m .. {edge_max:.2f}m] (req 0m..7m)")
    if edge_max > 7.0:
        raise RuntimeError(f"Outer border exceeds 7m: {edge_max:.2f}m")

    # Sightline checks from Mountain Overlook (eye +1.8m) to Crashed Plane & Outpost-09 (+2.0m target)
    overlook_y = sample_bilinear(h, 300.0, 220.0) + 1.8
    for target_name, tx, tz in [("Crashed Plane (Aegis-4)", 140.0, 290.0), ("Outpost-09 Camp", 450.0, 310.0)]:
        target_y = sample_bilinear(h, tx, tz) + 2.0
        min_clear = 999.0
        for s in np.linspace(0.03, 0.97, 250):
            px = 300.0 * (1.0 - s) + tx * s
            pz = 220.0 * (1.0 - s) + tz * s
            ray_y = overlook_y * (1.0 - s) + target_y * s
            terr_y = sample_bilinear(h, px, pz)
            min_clear = min(min_clear, ray_y - terr_y)
        status = "PASS" if min_clear >= 0.45 else "FAIL"
        print(f"  [{status}] Sightline Overlook -> {target_name:24s}: Min Clearance = {min_clear:.2f}m")
        if min_clear < 0.45:
            raise RuntimeError(f"Sightline to {target_name} blocked (clearance {min_clear:.2f}m)")


def render_preview(h: np.ndarray, out_path: Path) -> None:
    """Render a 1024x1024 top-down shaded relief preview (+Z North at top, +X East at right)."""
    out_path.parent.mkdir(parents=True, exist_ok=True)
    # Flip vertically so row 0 of image is Z = 600m (North at top)
    h_img = np.flipud(h)

    # Hillshade (sun from NW/SW late-afternoon matching Y=-40, X=28 roughly)
    step = SIZE_M / (RES - 1)
    dz_dy, dx_dx = np.gradient(h_img, step, step)
    # In image coords, row increases southward (-Z), so negate dz_dy for +Z north
    nx_s = -dx_dx
    nz_s = dz_dy
    ny_s = np.ones_like(h_img)
    inv_len = 1.0 / np.sqrt(nx_s * nx_s + ny_s * ny_s + nz_s * nz_s)
    nx_s *= inv_len
    ny_s *= inv_len
    nz_s *= inv_len

    # Sun direction (elevation 34 deg, azimuth from SE/SW)
    sun = np.array([-0.48, 0.56, 0.67])
    sun /= np.linalg.norm(sun)
    shade = np.clip(nx_s * sun[0] + ny_s * sun[1] + nz_s * sun[2], 0.18, 1.0)
    shade = 0.42 + 0.68 * shade

    # Slope for rock highlight
    slope_deg = np.degrees(np.arccos(np.clip(ny_s, -1.0, 1.0)))

    # Hypsometric color ramp
    rgb = np.zeros((RES, RES, 3), dtype=np.float64)
    deep_ocean = np.array([15.0, 48.0, 74.0])
    shallow_ocean = np.array([34.0, 118.0, 134.0])
    sand = np.array([222.0, 202.0, 148.0])
    low_jungle = np.array([62.0, 122.0, 64.0])
    mid_jungle = np.array([46.0, 96.0, 52.0])
    high_moss = np.array([98.0, 114.0, 68.0])
    rock = np.array([124.0, 118.0, 114.0])

    # Ocean (< 10m)
    t_sea = np.clip(h_img / SEA_LEVEL, 0.0, 1.0)[..., None]
    ocean_col = deep_ocean * (1.0 - t_sea) + shallow_ocean * t_sea

    # Land (>= 10m)
    t_sand = smoothstep(10.0, 13.8, h_img)[..., None]
    t_mid = smoothstep(14.0, 42.0, h_img)[..., None]
    t_high = smoothstep(55.0, 80.0, h_img)[..., None]
    land_col = sand * (1.0 - t_sand) + low_jungle * t_sand
    land_col = land_col * (1.0 - t_mid) + mid_jungle * t_mid
    land_col = land_col * (1.0 - t_high) + high_moss * t_high

    rock_w = np.maximum(smoothstep(27.0, 36.0, slope_deg), smoothstep(68.0, 86.0, h_img))[..., None]
    land_col = land_col * (1.0 - rock_w) + rock * rock_w

    is_land = (h_img >= SEA_LEVEL)[..., None]
    rgb = np.where(is_land, land_col * shade[..., None], ocean_col * (0.75 + 0.25 * shade[..., None]))

    # Subtle 10m elevation contours on land & crisp shoreline at 10m
    contour = (np.abs((h_img % 10.0) - 5.0) > 4.65) & (h_img > SEA_LEVEL + 0.5)
    rgb[contour] *= 0.80
    shoreline = np.abs(h_img - SEA_LEVEL) < 0.38
    rgb[shoreline] = np.array([235.0, 240.0, 220.0])

    img_small = Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), mode="RGB")
    img = img_small.resize((1024, 1024), Image.Resampling.BILINEAR)
    draw = ImageDraw.Draw(img, "RGBA")

    def to_px(x_m: float, z_m: float) -> tuple[float, float]:
        px = (x_m / SIZE_M) * 1024.0
        py = (1.0 - z_m / SIZE_M) * 1024.0
        return px, py

    # Draw dashed trail connections
    trail_links = [
        ((300, 90), (255, 130)), ((255, 130), (242, 178)), ((242, 178), (300, 220)),
        ((300, 220), (140, 290)),
        ((300, 220), (450, 310)),
        ((450, 310), (480, 420)),
        ((480, 420), (442, 412)), ((442, 412), (408, 452)), ((408, 452), (430, 490)),
        ((430, 490), (340, 535)),
    ]
    for a, b in trail_links:
        ax, ay = to_px(*a)
        bx, by = to_px(*b)
        draw.line([(ax, ay), (bx, by)], fill=(255, 240, 190, 170), width=3)

    font = ImageFont.load_default()

    # Custom label offsets so zero labels overlap
    offsets = {
        "1. Landing": (14, -18),
        "2. Overlook": (-110, -34),
        "3. Aegis-4 Plane": (-60, 18),
        "4. Outpost-09": (14, -22),
        "5. Cave 1": (-120, -14),
        "6. Cave 2": (-135, -10),
        "7. Ship Cove": (-135, -34),
    }

    for lm in LANDMARKS:
        px, py = to_px(lm["x"], lm["z"])
        r = (lm["flat_r"] / SIZE_M) * 1024.0
        col = lm["color"]
        # Flat plateau circle outline
        draw.ellipse([px - r, py - r, px + r, py + r], outline=(*col, 210), width=2)
        # Center dot
        draw.ellipse([px - 6, py - 6, px + 6, py + 6], fill=(*col, 255), outline=(15, 15, 15, 255), width=2)

        ox, oy = offsets.get(lm["short"], (14, -14))
        lx, ly = px + ox, py + oy
        sampled = sample_bilinear(h, lm["x"], lm["z"])
        label = f"{lm['short']}\n({int(lm['x'])},{int(lm['z'])}) Y={sampled:.1f}m"
        bbox = draw.multiline_textbbox((lx, ly), label, font=font)
        pad = 5
        draw.rectangle(
            [bbox[0] - pad, bbox[1] - pad, bbox[2] + pad, bbox[3] + pad],
            fill=(12, 16, 22, 215),
            outline=(*col, 240),
            width=1,
        )
        draw.multiline_text((lx, ly), label, fill=(245, 248, 250, 255), font=font)

    # Header, North arrow, and 100m scale bar
    draw.rectangle([16, 16, 445, 58], fill=(12, 16, 22, 215), outline=(180, 200, 215, 180), width=1)
    draw.text((26, 24), "KORA ATOLL (LAST SIGNAL) - 600m x 600m | Max 120m | Sea 10m", fill=(245, 248, 250, 255), font=font)
    draw.text((26, 40), "North (+Z) UP | East (+X) RIGHT | Solid Circles = Flattened Zone", fill=(185, 215, 225, 255), font=font)

    # Scale bar (100m = 170.67 px)
    sb_len = (100.0 / SIZE_M) * 1024.0
    draw.rectangle([20, 972, 20 + sb_len + 46, 1004], fill=(12, 16, 22, 210))
    draw.line([(28, 992), (28 + sb_len, 992)], fill=(255, 255, 255, 255), width=4)
    draw.text((28, 976), "100m", fill=(255, 255, 255, 255), font=font)

    # Compass N
    draw.ellipse([962, 20, 1004, 62], fill=(12, 16, 22, 215), outline=(255, 255, 255, 210), width=2)
    draw.text((979, 34), "N", fill=(255, 220, 100, 255), font=font)

    img.save(out_path)


def main() -> None:
    repo_root = Path(__file__).resolve().parent.parent
    raw_path = repo_root / "Assets" / "_Project" / "Terrain" / "KoraAtoll_Heightmap.raw"
    preview_path = repo_root / "Tools" / "KoraAtoll_Preview.png"

    X, Z, h = build_heightmap()
    verify_terrain(h, X, Z)
    export_raw(h, raw_path)
    render_preview(h, preview_path)

    print(f"Exported RAW heightmap: {raw_path} ({raw_path.stat().st_size} bytes)")
    print(f"Exported Preview PNG  : {preview_path} ({preview_path.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
