"""Build the "量子化" VFX textures and SFX.

Inputs (tools/vfx/source, excluded from the PCK):
    liang_zi_hua_charge_raw.mp3   Meowa SFX: rising digital shimmer that peaks around 0.55s
    liang_zi_hua_lock_raw.mp3     Meowa SFX: crystalline bell lock-on with a decaying tail

Outputs (Selee/images/scenes/vfx/):
    liang_zi_hua_qubit.png          glowing square "quantum cell" (drawn locally)
    liang_zi_hua_qubit_hollow.png   hollow square quantum cell (drawn locally)

Output (Selee/audio/):
    liang_zi_hua.wav   0.78s SFX: rising quantize shimmer -> crystalline shield lock at 0.312s
                       (the original 1.30s / 0.52s timeline shortened to 60%)

The orbital light trails and hex shield are drawn procedurally in C# (Line2D); no ribbon
texture is used, so the effect stays visually distinct from 「春风化雨」. Everything except the
two AI sound layers is synthesized locally with numpy and miniaudio (no extra credits).

    python tools/vfx/make_liang_zi_hua.py
"""

from __future__ import annotations

import sys
import wave
from pathlib import Path

import miniaudio
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SRC_DIR = ROOT / "tools" / "vfx" / "source"
OUT_VFX = ROOT / "Selee" / "images" / "scenes" / "vfx"
OUT_AUDIO = ROOT / "Selee" / "audio"

CHARGE_SRC = SRC_DIR / "liang_zi_hua_charge_raw.mp3"
LOCK_SRC = SRC_DIR / "liang_zi_hua_lock_raw.mp3"

SAMPLE_RATE = 44100
DURATION_SCALE = 0.60
SFX_SECONDS = 1.30 * DURATION_SCALE
IMPACT_SECONDS = 0.52 * DURATION_SCALE


def ts(seconds: float) -> float:
    """Scale an original (full-length) timeline value to the shortened SFX."""
    return seconds * DURATION_SCALE


# --------------------------------------------------------------------------- textures


def _qubit(hollow: bool) -> Image.Image:
    """64x64 glowing square cell: crisp cyan frame, white core (or hollow centre)."""
    size = 64
    ss = 4
    big = size * ss
    mask = Image.new("L", (big, big), 0)
    draw = ImageDraw.Draw(mask)

    # Centre frame: outer square 30px, line 3px; the solid variant has a 12px core inside.
    c = big / 2.0
    half = 15.0 * ss
    frame_w = 3.0 * ss
    draw.rectangle([c - half, c - half, c + half, c + half], outline=255, width=int(frame_w))
    if not hollow:
        core = 8.5 * ss
        draw.rectangle([c - core, c - core, c + core, c + core], fill=255)

    # Subtle inner tick marks at the four corners of the frame.
    tick = 4.0 * ss
    for sx in (-1, 1):
        for sy in (-1, 1):
            x0 = c + sx * half - (tick if sx > 0 else 0)
            y0 = c + sy * half - (tick if sy > 0 else 0)
            draw.rectangle([x0, y0, x0 + tick, y0 + tick], fill=255)

    mask_small = mask.resize((size, size), Image.LANCZOS)
    crisp = np.asarray(mask_small, dtype=np.float32) / 255.0

    # Outer glow: blur the frame, tint it cyan-blue, keep it under the crisp shape.
    glow_img = mask_small.filter(ImageFilter.GaussianBlur(5.0))
    glow = np.asarray(glow_img, dtype=np.float32) / 255.0
    glow = np.clip(glow * 1.35, 0.0, 1.0)

    core_rgb = np.array([1.0, 1.0, 1.0], dtype=np.float32)
    frame_rgb = np.array([0.62, 0.93, 1.0], dtype=np.float32)
    glow_rgb = np.array([0.28, 0.66, 1.0], dtype=np.float32)

    rgb = np.zeros((size, size, 3), dtype=np.float32)
    rgb += glow[..., None] * glow_rgb
    # The frame/core pixels blend to near-white; keep the glow underneath.
    rgb = rgb * (1.0 - crisp[..., None]) + (frame_rgb * 0.45 + core_rgb * 0.55) * crisp[..., None]

    alpha = np.clip(crisp + glow * 0.55 * (1.0 - crisp), 0.0, 1.0)
    out = np.dstack([np.clip(rgb, 0.0, 1.0), alpha])
    return Image.fromarray((out * 255).astype(np.uint8), "RGBA")


def make_qubits() -> None:
    for name, hollow in (("liang_zi_hua_qubit.png", False), ("liang_zi_hua_qubit_hollow.png", True)):
        path = OUT_VFX / name
        _qubit(hollow).save(path, optimize=True)
        print(f"wrote {path.relative_to(ROOT)} (64x64)")


# --------------------------------------------------------------------------- SFX


def decode_mono(path: Path) -> np.ndarray:
    decoded = miniaudio.decode_file(
        str(path),
        output_format=miniaudio.SampleFormat.FLOAT32,
        nchannels=1,
        sample_rate=SAMPLE_RATE,
    )
    return np.asarray(decoded.samples, dtype=np.float32)


def add_at(mix: np.ndarray, clip: np.ndarray, start_seconds: float, gain: float) -> None:
    start = int(round(start_seconds * SAMPLE_RATE))
    end = min(len(mix), start + len(clip))
    if end <= start:
        return
    mix[start:end] += clip[: end - start] * gain


def fade_edges(clip: np.ndarray, fade_in: float, fade_out: float) -> np.ndarray:
    out = clip.copy()
    n_in = min(len(out), int(fade_in * SAMPLE_RATE))
    n_out = min(len(out), int(fade_out * SAMPLE_RATE))
    if n_in > 0:
        out[:n_in] *= np.linspace(0.0, 1.0, n_in, dtype=np.float32) ** 1.5
    if n_out > 0:
        out[-n_out:] *= np.linspace(1.0, 0.0, n_out, dtype=np.float32) ** 1.5
    return out


def make_sfx() -> None:
    total = int(round(SFX_SECONDS * SAMPLE_RATE))
    t_all = np.arange(total, dtype=np.float32) / SAMPLE_RATE
    mix = np.zeros(total, dtype=np.float32)

    # --- AI layers -----------------------------------------------------------
    charge = decode_mono(CHARGE_SRC)
    # The generated charge peaks around 0.55s; keep 0..0.56s and fade it into the lock.
    charge_clip = fade_edges(charge[: int(ts(0.56) * SAMPLE_RATE)], ts(0.02), ts(0.035))
    add_at(mix, charge_clip, 0.0, 1.35)

    lock = decode_mono(LOCK_SRC)
    lock_clip = fade_edges(lock[: int(ts(0.84) * SAMPLE_RATE)], ts(0.004), ts(0.22))
    add_at(mix, lock_clip, IMPACT_SECONDS, 1.05)

    # --- Local synthesis: rising body under the sparkle ----------------------
    T = IMPACT_SECONDS
    n = int(T * SAMPLE_RATE)
    tt = np.arange(n, dtype=np.float32) / SAMPLE_RATE
    u = tt / T
    # Exponential frequency glide 130Hz -> 520Hz (a rising fifth+octave).
    freq = 130.0 * np.power(4.0, u)
    phase = 2.0 * np.pi * np.cumsum(freq) / SAMPLE_RATE
    body = np.sin(phase) * 0.11 + np.sin(2.0 * phase) * 0.035 + np.sin(3.0 * phase) * 0.018
    body *= np.power(u, 1.6) * (1.0 - np.power(u, 14.0))
    # A soft airy noise sweep layered on top (one-pole high-passed white noise).
    rng = np.random.default_rng(20261222)
    noise = rng.standard_normal(n).astype(np.float32)
    hp = np.empty_like(noise)
    prev_x = 0.0
    prev_y = 0.0
    for i in range(n):
        y = 0.86 * (prev_y + noise[i] - prev_x)
        hp[i] = y
        prev_x = noise[i]
        prev_y = y
    hp *= np.power(u, 2.2) * 0.055
    add_at(mix, (body + hp).astype(np.float32), 0.0, 1.0)

    # --- Local synthesis: impact at 0.52s -----------------------------------
    imp_n = total - int(IMPACT_SECONDS * SAMPLE_RATE)
    it = np.arange(imp_n, dtype=np.float32) / SAMPLE_RATE

    # 1) Soft sub thump: 120Hz -> 52Hz pitch drop.
    thump_freq = 52.0 + 68.0 * np.exp(-it / ts(0.045))
    thump_phase = 2.0 * np.pi * np.cumsum(thump_freq) / SAMPLE_RATE
    thump = np.sin(thump_phase) * np.exp(-it / ts(0.085)) * 0.30
    thump[: int(ts(0.003) * SAMPLE_RATE)] *= np.linspace(0.0, 1.0, int(ts(0.003) * SAMPLE_RATE))

    # 2) Crisp digital "lock" tick: 4ms noise click + two short metallic pings.
    click = rng.standard_normal(int(ts(0.006) * SAMPLE_RATE)).astype(np.float32)
    click *= np.exp(-np.arange(len(click), dtype=np.float32) / (ts(0.0012) * SAMPLE_RATE)) * 0.26
    ping = (
        np.sin(2.0 * np.pi * 2093.0 * it) * 0.13
        + np.sin(2.0 * np.pi * 3136.0 * it) * 0.08
    ) * np.exp(-it / ts(0.035))
    ping[: int(ts(0.001) * SAMPLE_RATE)] *= np.linspace(0.0, 1.0, int(ts(0.001) * SAMPLE_RATE))

    # 3) Crystalline bell partials (E6, B6, E7, G#7) with staggered decays.
    partials = [
        (1318.5, ts(0.150), ts(0.42)),
        (1975.5, ts(0.110), ts(0.34)),
        (2637.0, ts(0.085), ts(0.27)),
        (3322.4, ts(0.050), ts(0.21)),
        (3951.1, ts(0.040), ts(0.16)),
        (5274.0, ts(0.022), ts(0.11)),
    ]
    bell = np.zeros(imp_n, dtype=np.float32)
    for freq_hz, amp, decay in partials:
        detune = 1.0 + 0.0015 * np.sin(2.0 * np.pi * 5.0 * it + freq_hz)
        wave_f = np.sin(2.0 * np.pi * freq_hz * it * detune + 0.3)
        bell += wave_f * amp * np.exp(-it / decay)
    attack = int(ts(0.002) * SAMPLE_RATE)
    bell[:attack] *= np.linspace(0.0, 1.0, attack, dtype=np.float32)

    # 4) Tiny trailing sparkle pings for the shimmer tail.
    sparkle = np.zeros(imp_n, dtype=np.float32)
    for start, freq_hz, amp in (
        (0.10, 2637.0, 0.040),
        (0.19, 3322.4, 0.032),
        (0.29, 3951.1, 0.026),
        (0.41, 5274.0, 0.020),
        (0.52, 3136.0, 0.015),
    ):
        s = int(ts(start) * SAMPLE_RATE)
        seg_t = np.arange(imp_n - s, dtype=np.float32) / SAMPLE_RATE
        seg = np.sin(2.0 * np.pi * freq_hz * seg_t) * np.exp(-seg_t / ts(0.10)) * amp
        seg[: int(ts(0.002) * SAMPLE_RATE)] *= np.linspace(0.0, 1.0, int(ts(0.002) * SAMPLE_RATE))
        sparkle[s:] += seg.astype(np.float32)

    add_at(mix, thump.astype(np.float32), IMPACT_SECONDS, 1.0)
    add_at(mix, click, IMPACT_SECONDS, 1.0)
    add_at(mix, ping.astype(np.float32), IMPACT_SECONDS, 1.0)
    add_at(mix, bell, IMPACT_SECONDS, 1.0)
    add_at(mix, sparkle, IMPACT_SECONDS, 1.0)

    # Master: gentle high-pass at ~35Hz via one-pole, fade in/out, soft clip, normalize.
    hp_out = np.empty_like(mix)
    prev_x = 0.0
    prev_y = 0.0
    a = 0.995
    for i in range(total):
        y = a * (prev_y + mix[i] - prev_x)
        hp_out[i] = y
        prev_x = mix[i]
        prev_y = y
    mix = hp_out
    mix = fade_edges(mix, ts(0.012), ts(0.09))
    mix = np.tanh(mix * 1.05) / np.tanh(1.05)
    peak = float(np.max(np.abs(mix)))
    mix *= 0.86 / max(peak, 1e-6)

    path = OUT_AUDIO / "liang_zi_hua.wav"
    pcm = (np.clip(mix, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(SAMPLE_RATE)
        wav.writeframes(pcm.tobytes())
    print(f"wrote {path.relative_to(ROOT)} ({SFX_SECONDS:.2f}s, peak={float(np.max(np.abs(mix))):.3f})")

    # Print a compact envelope so the mix can be sanity-checked without listening.
    win = int(0.05 * SAMPLE_RATE)
    env = [float(np.sqrt(np.mean(mix[i : i + win] ** 2))) for i in range(0, total, win)]
    print("  rms/50ms:", " ".join(f"{e:.2f}" for e in env))


def main() -> None:
    OUT_VFX.mkdir(parents=True, exist_ok=True)
    OUT_AUDIO.mkdir(parents=True, exist_ok=True)
    make_qubits()
    make_sfx()


if __name__ == "__main__":
    main()
