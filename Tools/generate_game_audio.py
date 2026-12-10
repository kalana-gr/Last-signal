"""Synthesizes 44.1 kHz 16-bit mono PCM WAV audio assets for LAST SIGNAL."""

import os
import wave
import numpy as np

SR = 44100
ROOT_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
AMBIENCE_DIR = os.path.join(ROOT_DIR, "Assets", "_Project", "Audio", "Ambience")
SFX_DIR = os.path.join(ROOT_DIR, "Assets", "_Project", "Audio", "SFX")


def ensure_dirs():
    os.makedirs(AMBIENCE_DIR, exist_ok=True)
    os.makedirs(SFX_DIR, exist_ok=True)


def biquad_bandpass(x, f0, q=2.0):
    w0 = 2.0 * np.pi * f0 / SR
    alpha = np.sin(w0) / (2.0 * q)
    b0 = alpha
    b1 = 0.0
    b2 = -alpha
    a0 = 1.0 + alpha
    a1 = -2.0 * np.cos(w0)
    a2 = 1.0 - alpha

    b0 /= a0
    b1 /= a0
    b2 /= a0
    a1 /= a0
    a2 /= a0

    y = np.zeros_like(x, dtype=np.float64)
    x1 = x2 = y1 = y2 = 0.0
    for i in range(len(x)):
        xi = float(x[i])
        yi = b0 * xi + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2, x1 = x1, xi
        y2, y1 = y1, yi
        y[i] = yi
    return y


def one_pole_lowpass(x, cutoff_hz):
    dt = 1.0 / SR
    rc = 1.0 / (2.0 * np.pi * max(1.0, cutoff_hz))
    alpha = dt / (rc + dt)
    y = np.zeros_like(x, dtype=np.float64)
    prev = 0.0
    for i in range(len(x)):
        prev += alpha * (float(x[i]) - prev)
        y[i] = prev
    return y


def one_pole_highpass(x, cutoff_hz):
    return x - one_pole_lowpass(x, cutoff_hz)


def pink_ish_noise(rng, n):
    white = rng.standard_normal(n)
    lp1 = one_pole_lowpass(white, 900.0)
    lp2 = one_pole_lowpass(white, 180.0)
    return 0.45 * white + 0.35 * lp1 + 0.50 * lp2


def make_seamless_loop(samples, xfade_sec=1.5):
    xf = int(xfade_sec * SR)
    total = len(samples)
    if total <= xf * 2:
        raise ValueError("Sample too short for overlap crossfade")
    loop_len = total - xf
    out = np.copy(samples[:loop_len]).astype(np.float64)
    t = np.linspace(0.0, 1.0, xf, endpoint=False)
    fade_in = np.sin(0.5 * np.pi * t)
    fade_out = np.cos(0.5 * np.pi * t)
    out[:xf] = out[:xf] * fade_in + samples[loop_len:loop_len + xf] * fade_out
    return out


def fade_edges(samples, fade_in_ms=4.0, fade_out_ms=12.0):
    y = np.copy(samples).astype(np.float64)
    fi = min(len(y) // 4, int(SR * fade_in_ms / 1000.0))
    fo = min(len(y) // 2, int(SR * fade_out_ms / 1000.0))
    if fi > 1:
        y[:fi] *= np.linspace(0.0, 1.0, fi)
    if fo > 1:
        y[-fo:] *= np.linspace(1.0, 0.0, fo)
    return y


def normalize_and_save(path, samples, peak_target=0.84):
    peak = float(np.max(np.abs(samples)))
    if peak < 1e-8:
        raise ValueError(f"Silent output for {path}")
    scaled = samples * (peak_target / peak)
    if np.max(np.abs(scaled)) > 0.98:
        raise ValueError(f"Clipping risk for {path}")
    pcm = np.clip(np.round(scaled * 32767.0), -32768, 32767).astype(np.int16)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())
    return len(pcm) / SR, peak_target


def gen_amb_ocean_surf():
    rng = np.random.default_rng(101)
    raw_dur = 15.5
    n = int(raw_dur * SR)
    t = np.arange(n) / SR
    noise = pink_ish_noise(rng, n)
    surf_low = one_pole_lowpass(noise, 420.0)
    surf_foam = one_pole_highpass(one_pole_lowpass(rng.standard_normal(n), 3600.0), 750.0)

    # Slow rolling wave swells (~0.14 Hz and ~0.09 Hz)
    swell1 = 0.5 + 0.5 * np.sin(2.0 * np.pi * 0.14 * t + 0.4)
    swell2 = 0.5 + 0.5 * np.sin(2.0 * np.pi * 0.21 * t + 2.1)
    wave_env = 0.28 + 0.55 * (swell1 ** 1.8) + 0.25 * (swell2 ** 2.4)
    foam_env = 0.08 + 0.45 * (swell1 ** 3.2)

    breeze = one_pole_lowpass(rng.standard_normal(n), 680.0) * 0.16
    sig = surf_low * wave_env * 0.85 + surf_foam * foam_env * 0.35 + breeze
    return make_seamless_loop(sig, xfade_sec=1.5)


def gen_amb_jungle_day():
    rng = np.random.default_rng(202)
    raw_dur = 15.5
    n = int(raw_dur * SR)
    t = np.arange(n) / SR

    wind_noise = pink_ish_noise(rng, n)
    canopy = one_pole_lowpass(one_pole_highpass(wind_noise, 140.0), 1100.0)
    gust = 0.45 + 0.40 * np.sin(2.0 * np.pi * 0.11 * t) + 0.15 * np.sin(2.0 * np.pi * 0.29 * t + 1.2)
    sig = canopy * gust * 0.55

    # Subtle tropical cicada / insect bed
    insect_carrier = np.sin(2.0 * np.pi * 4350.0 * t) + 0.6 * np.sin(2.0 * np.pi * 5120.0 * t)
    insect_mod = 0.5 + 0.5 * np.sin(2.0 * np.pi * 7.5 * t)
    sig += insect_carrier * insect_mod * 0.022

    # Distant tropical bird chirps
    bird_times = [1.4, 3.1, 4.9, 6.8, 8.7, 10.6, 12.8]
    for bt in bird_times:
        start = int(bt * SR)
        dur = int(0.24 * SR)
        if start + dur >= n:
            continue
        lt = np.arange(dur) / SR
        base_f = rng.uniform(1950.0, 2900.0)
        freq = base_f + 420.0 * np.sin(2.0 * np.pi * 12.0 * lt) * np.exp(-lt * 4.0)
        phase = 2.0 * np.pi * np.cumsum(freq) / SR
        env = np.sin(np.pi * lt / 0.24) ** 1.6
        sig[start:start + dur] += np.sin(phase) * env * 0.08

    return make_seamless_loop(sig, xfade_sec=1.5)


def gen_amb_cave_drone():
    rng = np.random.default_rng(303)
    raw_dur = 15.5
    n = int(raw_dur * SR)
    t = np.arange(n) / SR

    rumble = one_pole_lowpass(rng.standard_normal(n), 130.0) * 0.65
    drone = (
        0.24 * np.sin(2.0 * np.pi * 52.0 * t)
        + 0.16 * np.sin(2.0 * np.pi * 78.0 * t + 0.7)
        + 0.08 * np.sin(2.0 * np.pi * 104.0 * t)
    )
    air_draft = one_pole_lowpass(one_pole_highpass(rng.standard_normal(n), 220.0), 650.0) * 0.14
    sig = rumble + drone * (0.65 + 0.35 * np.sin(2.0 * np.pi * 0.18 * t)) + air_draft

    # Echoing cavern water drips
    drip_times = [1.1, 2.9, 5.2, 7.6, 9.4, 11.7, 13.5]
    for dt_sec in drip_times:
        for echo_idx, gain in enumerate([0.24, 0.11, 0.05]):
            start = int((dt_sec + echo_idx * 0.28) * SR)
            dur = int(0.18 * SR)
            if start + dur >= n:
                continue
            lt = np.arange(dur) / SR
            f0 = rng.uniform(1100.0, 1550.0) if echo_idx == 0 else 1300.0
            f = f0 * (1.0 + 0.55 * (lt / 0.18))
            phase = 2.0 * np.pi * np.cumsum(f) / SR
            env = np.exp(-lt * 24.0)
            sig[start:start + dur] += np.sin(phase) * env * gain

    return make_seamless_loop(sig, xfade_sec=1.5)


def gen_amb_lab_radiation_geiger():
    rng = np.random.default_rng(404)
    raw_dur = 13.5
    n = int(raw_dur * SR)
    t = np.arange(n) / SR

    # Industrial reactor hum (harmonics of 60 Hz)
    hum = (
        0.30 * np.sin(2.0 * np.pi * 60.0 * t)
        + 0.22 * np.sin(2.0 * np.pi * 120.0 * t + 0.5)
        + 0.11 * np.sin(2.0 * np.pi * 180.0 * t + 1.1)
        + 0.05 * np.sin(2.0 * np.pi * 240.0 * t)
    )
    vent_noise = one_pole_lowpass(one_pole_highpass(rng.standard_normal(n), 150.0), 900.0) * 0.18
    sig = hum + vent_noise

    # Poisson-distributed crisp Geiger counter crackle clicks
    cur = 0.08
    click_dur = int(0.006 * SR)
    lt = np.arange(click_dur) / SR
    click_wave = (np.sin(2.0 * np.pi * 3400.0 * lt) + 0.6 * rng.standard_normal(click_dur)) * np.exp(-lt * 650.0)
    while cur < raw_dur - 0.1:
        cur += rng.exponential(scale=0.068)
        idx = int(cur * SR)
        if idx + click_dur < n:
            amp = rng.uniform(0.35, 0.78)
            sig[idx:idx + click_dur] += click_wave * amp

    return make_seamless_loop(sig, xfade_sec=1.5)


def gen_footstep_dirt():
    rng = np.random.default_rng(501)
    n = int(0.18 * SR)
    t = np.arange(n) / SR
    thud = np.sin(2.0 * np.pi * 92.0 * np.exp(-t * 18.0) * t) * np.exp(-t * 32.0) * 0.65
    grit = one_pole_lowpass(one_pole_highpass(rng.standard_normal(n), 320.0), 2600.0) * np.exp(-t * 24.0) * 0.55
    return fade_edges(thud + grit, 2.0, 12.0)


def gen_footstep_sand():
    rng = np.random.default_rng(502)
    n = int(0.22 * SR)
    t = np.arange(n) / SR
    crunch = one_pole_highpass(one_pole_lowpass(rng.standard_normal(n), 5200.0), 900.0)
    env = np.sin(np.pi * np.minimum(1.0, t / 0.18)) * np.exp(-t * 14.0)
    thump = np.sin(2.0 * np.pi * 68.0 * t) * np.exp(-t * 36.0) * 0.28
    return fade_edges(crunch * env * 0.75 + thump, 3.0, 15.0)


def gen_footstep_metal():
    rng = np.random.default_rng(503)
    n = int(0.20 * SR)
    t = np.arange(n) / SR
    clang = (
        0.50 * np.sin(2.0 * np.pi * 310.0 * t) * np.exp(-t * 26.0)
        + 0.35 * np.sin(2.0 * np.pi * 645.0 * t) * np.exp(-t * 32.0)
        + 0.22 * np.sin(2.0 * np.pi * 1190.0 * t) * np.exp(-t * 42.0)
    )
    impact = one_pole_lowpass(rng.standard_normal(n), 1800.0) * np.exp(-t * 45.0) * 0.45
    return fade_edges(clang + impact, 1.5, 14.0)


def gen_knife_slash():
    rng = np.random.default_rng(504)
    n = int(0.22 * SR)
    t = np.arange(n) / SR
    u = t / 0.22
    env = np.sin(np.pi * u) ** 1.2
    whoosh = one_pole_highpass(one_pole_lowpass(rng.standard_normal(n), 4200.0), 650.0) * env * 0.65
    blade = np.sin(2.0 * np.pi * (1400.0 - 750.0 * u) * t) * np.exp(-t * 20.0) * 0.30
    return fade_edges(whoosh + blade, 3.0, 15.0)


def gen_stone_throw():
    rng = np.random.default_rng(505)
    n = int(0.18 * SR)
    t = np.arange(n) / SR
    u = t / 0.18
    env = np.sin(np.pi * u) ** 1.4
    air = one_pole_lowpass(one_pole_highpass(rng.standard_normal(n), 280.0), 1900.0) * env * 0.75
    tone = np.sin(2.0 * np.pi * (380.0 - 190.0 * u) * t) * env * 0.25
    return fade_edges(air + tone, 3.0, 12.0)


def gen_pistol_shot():
    rng = np.random.default_rng(506)
    n = int(0.42 * SR)
    t = np.arange(n) / SR
    crack = rng.standard_normal(n) * np.exp(-t * 32.0)
    crack_bp = one_pole_lowpass(one_pole_highpass(crack, 350.0), 7500.0)
    punch = np.sin(2.0 * np.pi * np.cumsum(240.0 * np.exp(-t * 26.0)) / SR) * np.exp(-t * 28.0)
    tail = one_pole_lowpass(rng.standard_normal(n), 950.0) * np.exp(-t * 8.5) * 0.28
    return fade_edges(crack_bp * 0.75 + punch * 0.75 + tail, 0.8, 25.0)


def gen_rifle_shot():
    rng = np.random.default_rng(507)
    n = int(0.68 * SR)
    t = np.arange(n) / SR
    crack = rng.standard_normal(n) * np.exp(-t * 22.0)
    crack_bp = one_pole_lowpass(one_pole_highpass(crack, 240.0), 8500.0)
    boom = np.sin(2.0 * np.pi * np.cumsum(165.0 * np.exp(-t * 18.0)) / SR) * np.exp(-t * 18.0)
    echo_tail = one_pole_lowpass(rng.standard_normal(n), 700.0) * np.exp(-t * 4.8) * 0.42
    return fade_edges(crack_bp * 0.72 + boom * 0.90 + echo_tail, 0.8, 35.0)


def gen_empty_click():
    rng = np.random.default_rng(508)
    n = int(0.06 * SR)
    t = np.arange(n) / SR
    pin = (np.sin(2.0 * np.pi * 2350.0 * t) + 0.5 * np.sin(2.0 * np.pi * 4100.0 * t)) * np.exp(-t * 110.0)
    noise = rng.standard_normal(n) * np.exp(-t * 140.0) * 0.35
    return fade_edges(pin + noise, 0.5, 6.0)


def gen_hitmarker():
    n = int(0.08 * SR)
    t = np.arange(n) / SR
    tick = (np.sin(2.0 * np.pi * 1750.0 * t) + 0.5 * np.sin(2.0 * np.pi * 2650.0 * t)) * np.exp(-t * 68.0)
    return fade_edges(tick, 0.8, 8.0)


def gen_player_hurt():
    rng = np.random.default_rng(510)
    n = int(0.28 * SR)
    t = np.arange(n) / SR
    thump = np.sin(2.0 * np.pi * np.cumsum(135.0 * np.exp(-t * 10.0)) / SR) * np.exp(-t * 16.0)
    grunt = one_pole_lowpass(rng.standard_normal(n), 750.0) * np.exp(-t * 14.0) * 0.42
    return fade_edges(thump * 0.80 + grunt, 2.0, 20.0)


def gen_flashlight_click():
    rng = np.random.default_rng(511)
    n = int(0.065 * SR)
    t = np.arange(n) / SR
    c1 = np.sin(2.0 * np.pi * 2100.0 * t) * np.exp(-t * 130.0)
    # Second micro snap at 18 ms
    c2 = np.where(t >= 0.018, np.sin(2.0 * np.pi * 2850.0 * (t - 0.018)) * np.exp(-(t - 0.018) * 150.0), 0.0)
    noise = rng.standard_normal(n) * np.exp(-t * 95.0) * 0.18
    return fade_edges(c1 + 0.75 * c2 + noise, 0.5, 5.0)


def gen_eat_food():
    rng = np.random.default_rng(512)
    n = int(0.36 * SR)
    t = np.arange(n) / SR
    sig = np.zeros(n, dtype=np.float64)
    for onset in [0.02, 0.13, 0.24]:
        idx = int(onset * SR)
        dur = int(0.08 * SR)
        lt = np.arange(dur) / SR
        crunch = one_pole_highpass(one_pole_lowpass(rng.standard_normal(dur), 3200.0), 550.0)
        sig[idx:idx + dur] += crunch * np.exp(-lt * 34.0)
    return fade_edges(sig, 2.0, 18.0)


def gen_pickup_item():
    n = int(0.24 * SR)
    t = np.arange(n) / SR
    note1 = np.sin(2.0 * np.pi * 587.33 * t) * np.exp(-t * 18.0)
    note2 = np.where(t >= 0.065, np.sin(2.0 * np.pi * 880.0 * (t - 0.065)) * np.exp(-(t - 0.065) * 14.0), 0.0)
    return fade_edges(note1 * 0.65 + note2 * 0.75, 2.0, 20.0)


def gen_discovery_chime():
    n = int(1.65 * SR)
    t = np.arange(n) / SR
    # Warm atmospheric fifth + octave pad chime
    freqs = [293.66, 440.00, 587.33, 880.00]
    weights = [0.42, 0.35, 0.28, 0.14]
    sig = np.zeros(n, dtype=np.float64)
    for f, w in zip(freqs, weights):
        env = np.minimum(1.0, t / 0.09) * np.exp(-t * 2.1)
        sig += np.sin(2.0 * np.pi * f * t) * env * w
    return fade_edges(sig, 6.0, 80.0)


def gen_keypad_beep():
    n = int(0.08 * SR)
    t = np.arange(n) / SR
    tone = (np.sin(2.0 * np.pi * 980.0 * t) + 0.35 * np.sin(2.0 * np.pi * 1470.0 * t)) * np.exp(-t * 24.0)
    return fade_edges(tone, 2.0, 8.0)


def gen_keypad_granted():
    n = int(0.45 * SR)
    t = np.arange(n) / SR
    sig = np.zeros(n, dtype=np.float64)
    notes = [(0.00, 660.0), (0.11, 880.0), (0.22, 1320.0)]
    for onset, f in notes:
        idx = int(onset * SR)
        dur = min(n - idx, int(0.18 * SR))
        lt = np.arange(dur) / SR
        sig[idx:idx + dur] += np.sin(2.0 * np.pi * f * lt) * np.exp(-lt * 16.0)
    return fade_edges(sig, 2.0, 25.0)


def gen_keypad_denied():
    n = int(0.42 * SR)
    t = np.arange(n) / SR
    sig = np.zeros(n, dtype=np.float64)
    for onset in [0.00, 0.18]:
        idx = int(onset * SR)
        dur = int(0.14 * SR)
        lt = np.arange(dur) / SR
        buzz = np.sin(2.0 * np.pi * 210.0 * lt) + 0.55 * np.sin(2.0 * np.pi * 295.0 * lt)
        sig[idx:idx + dur] += buzz * np.exp(-lt * 12.0)
    return fade_edges(sig, 2.0, 18.0)


def gen_door_heavy_slide():
    rng = np.random.default_rng(601)
    n = int(0.95 * SR)
    t = np.arange(n) / SR
    u = t / 0.95
    env = np.sin(np.pi * u) ** 0.75
    rumble = one_pole_lowpass(rng.standard_normal(n), 320.0) * 0.75
    scrape = biquad_bandpass(rng.standard_normal(n), 620.0, q=3.2) * 0.40
    # Heavy latch clunk at end
    latch = np.where(t >= 0.78, np.sin(2.0 * np.pi * 115.0 * (t - 0.78)) * np.exp(-(t - 0.78) * 32.0) * 0.85, 0.0)
    return fade_edges((rumble + scrape) * env + latch, 8.0, 40.0)


def gen_door_metal_creak():
    rng = np.random.default_rng(602)
    n = int(0.75 * SR)
    t = np.arange(n) / SR
    u = t / 0.75
    f = 420.0 + 180.0 * np.sin(2.0 * np.pi * 3.5 * t) - 110.0 * u
    phase = 2.0 * np.pi * np.cumsum(f) / SR
    creak = (np.sin(phase) + 0.45 * np.sin(2.0 * phase) + 0.25 * np.sin(3.0 * phase)) * np.sin(np.pi * u)
    grit = one_pole_lowpass(rng.standard_normal(n), 1200.0) * np.exp(-t * 5.0) * 0.18
    return fade_edges(creak * 0.55 + grit, 6.0, 35.0)


def gen_vent_purge_air():
    rng = np.random.default_rng(603)
    n = int(2.2 * SR)
    t = np.arange(n) / SR
    env = np.minimum(1.0, t / 0.12) * np.exp(-t * 1.15)
    hiss = one_pole_highpass(one_pole_lowpass(rng.standard_normal(n), 5500.0), 420.0)
    clunk = np.sin(2.0 * np.pi * 95.0 * t) * np.exp(-t * 25.0) * 0.60
    return fade_edges(hiss * env * 0.75 + clunk, 4.0, 120.0)


def gen_tower_power_up():
    rng = np.random.default_rng(604)
    n = int(1.85 * SR)
    t = np.arange(n) / SR
    u = t / 1.85
    freq = 55.0 + 165.0 * (u ** 1.4)
    phase = 2.0 * np.pi * np.cumsum(freq) / SR
    turbine = 0.55 * np.sin(phase) + 0.30 * np.sin(2.0 * phase) + 0.15 * np.sin(3.0 * phase)
    env = np.minimum(1.0, t / 0.15) * (0.4 + 0.6 * u)
    lock_tone = np.where(t >= 1.45, np.sin(2.0 * np.pi * 880.0 * (t - 1.45)) * np.exp(-(t - 1.45) * 9.0) * 0.45, 0.0)
    static_bed = one_pole_lowpass(rng.standard_normal(n), 1600.0) * 0.12 * env
    return fade_edges(turbine * env + lock_tone + static_bed, 8.0, 90.0)


def gen_sos_broadcast_morse():
    rng = np.random.default_rng(605)
    dit = 0.085
    dah = 0.255
    intra = 0.085
    letter_gap = 0.24
    word_gap = 0.52

    # ... --- ... repeated twice
    sos_seq = [
        dit, intra, dit, intra, dit, letter_gap,
        dah, intra, dah, intra, dah, letter_gap,
        dit, intra, dit, intra, dit
    ]
    # Build (is_on, dur)
    pattern = []
    for rep in range(2):
        for i, d in enumerate(sos_seq):
            is_tone = (i % 2 == 0)
            pattern.append((is_tone, d))
        if rep == 0:
            pattern.append((False, word_gap))

    total_sec = 0.25 + sum(d for _, d in pattern) + 0.35
    n = int(total_sec * SR)
    t = np.arange(n) / SR

    # Radio carrier static & squelch
    static = one_pole_highpass(one_pole_lowpass(rng.standard_normal(n), 3200.0), 380.0) * 0.16
    carrier = np.sin(2.0 * np.pi * 820.0 * t)
    gate = np.zeros(n, dtype=np.float64)

    cur_sec = 0.25
    edge = int(0.006 * SR)
    for is_tone, dur in pattern:
        s = int(cur_sec * SR)
        e = min(n, int((cur_sec + dur) * SR))
        if is_tone and e > s + 2 * edge:
            gate[s:e] = 1.0
            gate[s:s + edge] = np.linspace(0.0, 1.0, edge)
            gate[e - edge:e] = np.linspace(1.0, 0.0, edge)
        cur_sec += dur

    return fade_edges(carrier * gate * 0.72 + static, 20.0, 80.0)


def _synth_vocal_roar(seed, dur, f_start, f_end, grit_freq, vibrato_hz):
    rng = np.random.default_rng(seed)
    n = int(dur * SR)
    t = np.arange(n) / SR
    u = t / dur
    env = np.minimum(1.0, t / 0.07) * np.exp(-u * 1.45) * np.sin(np.pi * np.minimum(1.0, u * 0.92 + 0.08))
    f = f_start + (f_end - f_start) * u + 8.0 * np.sin(2.0 * np.pi * vibrato_hz * t)
    phase = 2.0 * np.pi * np.cumsum(f) / SR
    glottal = 0.55 * np.sin(phase) + 0.32 * np.sin(2.0 * phase) + 0.20 * np.sin(3.0 * phase)
    snarl = biquad_bandpass(rng.standard_normal(n), grit_freq, q=1.8) * 0.65
    return fade_edges((glottal + snarl) * env, 8.0, 45.0)


def gen_wolf_growl():
    return _synth_vocal_roar(701, 0.85, 138.0, 96.0, 480.0, 18.0)


def gen_wolf_bite():
    rng = np.random.default_rng(702)
    n = int(0.32 * SR)
    t = np.arange(n) / SR
    snap = np.sin(2.0 * np.pi * np.cumsum(380.0 * np.exp(-t * 24.0)) / SR) * np.exp(-t * 28.0)
    snarl = biquad_bandpass(rng.standard_normal(n), 720.0, q=1.6) * np.exp(-t * 12.0) * 0.70
    jaw = one_pole_lowpass(rng.standard_normal(n), 1500.0) * np.exp(-t * 36.0) * 0.55
    return fade_edges(snap * 0.65 + snarl + jaw, 1.5, 18.0)


def gen_bear_roar():
    return _synth_vocal_roar(703, 1.35, 92.0, 58.0, 320.0, 14.0)


def gen_werewolf_howl():
    rng = np.random.default_rng(704)
    n = int(1.55 * SR)
    t = np.arange(n) / SR
    u = t / 1.55
    env = np.minimum(1.0, t / 0.14) * np.exp(-np.maximum(0.0, u - 0.35) * 2.2)
    # Rise into eerie howl then descend into snarl
    f = np.where(u < 0.32, 190.0 + 230.0 * (u / 0.32), 420.0 - 210.0 * ((u - 0.32) / 0.68))
    f += 10.0 * np.sin(2.0 * np.pi * 6.5 * t)
    phase = 2.0 * np.pi * np.cumsum(f) / SR
    howl = 0.60 * np.sin(phase) + 0.30 * np.sin(2.0 * phase) + 0.14 * np.sin(3.0 * phase)
    rasp = biquad_bandpass(rng.standard_normal(n), 640.0, q=2.0) * 0.38
    return fade_edges((howl + rasp) * env, 10.0, 60.0)


def gen_subject_zero_roar():
    # Layered mutant bellow with subharmonic octave
    base = _synth_vocal_roar(705, 1.50, 74.0, 44.0, 290.0, 21.0)
    n = len(base)
    t = np.arange(n) / SR
    sub = np.sin(2.0 * np.pi * 42.0 * t) * np.sin(np.pi * (t / 1.50)) * 0.45
    return fade_edges(base + sub, 10.0, 70.0)


def gen_debris_impact():
    rng = np.random.default_rng(706)
    n = int(0.45 * SR)
    t = np.arange(n) / SR
    thud = np.sin(2.0 * np.pi * np.cumsum(115.0 * np.exp(-t * 16.0)) / SR) * np.exp(-t * 14.0)
    shatter = one_pole_highpass(one_pole_lowpass(rng.standard_normal(n), 3800.0), 280.0) * np.exp(-t * 11.0) * 0.75
    return fade_edges(thud * 0.85 + shatter, 1.0, 30.0)


def gen_creature_death():
    return _synth_vocal_roar(707, 0.92, 130.0, 42.0, 350.0, 9.0)


def main():
    ensure_dirs()
    jobs = [
        (AMBIENCE_DIR, "AMB_OceanSurf.wav", gen_amb_ocean_surf),
        (AMBIENCE_DIR, "AMB_JungleDay.wav", gen_amb_jungle_day),
        (AMBIENCE_DIR, "AMB_CaveDrone.wav", gen_amb_cave_drone),
        (AMBIENCE_DIR, "AMB_LabRadiationGeiger.wav", gen_amb_lab_radiation_geiger),
        (SFX_DIR, "SFX_Footstep_Dirt.wav", gen_footstep_dirt),
        (SFX_DIR, "SFX_Footstep_Metal.wav", gen_footstep_metal),
        (SFX_DIR, "SFX_Footstep_Sand.wav", gen_footstep_sand),
        (SFX_DIR, "SFX_KnifeSlash.wav", gen_knife_slash),
        (SFX_DIR, "SFX_StoneThrow.wav", gen_stone_throw),
        (SFX_DIR, "SFX_PistolShot.wav", gen_pistol_shot),
        (SFX_DIR, "SFX_RifleShot.wav", gen_rifle_shot),
        (SFX_DIR, "SFX_EmptyClick.wav", gen_empty_click),
        (SFX_DIR, "SFX_Hitmarker.wav", gen_hitmarker),
        (SFX_DIR, "SFX_PlayerHurt.wav", gen_player_hurt),
        (SFX_DIR, "SFX_FlashlightClick.wav", gen_flashlight_click),
        (SFX_DIR, "SFX_EatFood.wav", gen_eat_food),
        (SFX_DIR, "SFX_PickupItem.wav", gen_pickup_item),
        (SFX_DIR, "SFX_DiscoveryChime.wav", gen_discovery_chime),
        (SFX_DIR, "SFX_KeypadBeep.wav", gen_keypad_beep),
        (SFX_DIR, "SFX_KeypadGranted.wav", gen_keypad_granted),
        (SFX_DIR, "SFX_KeypadDenied.wav", gen_keypad_denied),
        (SFX_DIR, "SFX_DoorHeavySlide.wav", gen_door_heavy_slide),
        (SFX_DIR, "SFX_DoorMetalCreak.wav", gen_door_metal_creak),
        (SFX_DIR, "SFX_VentPurgeAir.wav", gen_vent_purge_air),
        (SFX_DIR, "SFX_TowerPowerUp.wav", gen_tower_power_up),
        (SFX_DIR, "SFX_SOSBroadcastMorse.wav", gen_sos_broadcast_morse),
        (SFX_DIR, "SFX_WolfGrowl.wav", gen_wolf_growl),
        (SFX_DIR, "SFX_WolfBite.wav", gen_wolf_bite),
        (SFX_DIR, "SFX_BearRoar.wav", gen_bear_roar),
        (SFX_DIR, "SFX_WerewolfHowl.wav", gen_werewolf_howl),
        (SFX_DIR, "SFX_SubjectZeroRoar.wav", gen_subject_zero_roar),
        (SFX_DIR, "SFX_DebrisImpact.wav", gen_debris_impact),
        (SFX_DIR, "SFX_CreatureDeath.wav", gen_creature_death),
    ]

    for folder, name, fn in jobs:
        out_path = os.path.join(folder, name)
        samples = fn()
        dur, peak = normalize_and_save(out_path, samples)
        size_kb = os.path.getsize(out_path) / 1024.0
        print(f"Generated {name:30s} | {dur:5.2f}s | {size_kb:7.1f} KB | peak={peak:.2f}")

    print(f"Total audio assets generated: {len(jobs)}")


if __name__ == "__main__":
    main()
