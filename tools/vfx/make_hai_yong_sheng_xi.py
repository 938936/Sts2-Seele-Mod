"""Build the "海涌生息" VFX textures and sound effects.

Inputs (tools/vfx/source, excluded from the PCK):
    hai_yong_sheng_xi_ring_raw.png    Updream (qwen-image-3.0-pro, 1:1 1K, card art as
                                      reference) cyan circular star-ring sigil with a
                                      white-silver star emblem on pure black
    hai_yong_sheng_xi_wave_raw.png    Updream (qwen-image-3.0-pro, 16:9 1K) glowing cyan
                                      crescent wave crest with white seafoam on pure black
    hai_yong_sheng_xi_stream_raw.png  Updream (qwen-image-3.0-pro, 16:9 1K) cyan water
                                      stream spiralling bottom-left -> top-right on black
    hai_yong_sheng_xi_{cast,impact,draw}_raw.mp3
                                      Meowa audio sfx-generate takes.  They are kept as source
                                      material and layered under local synthesis (the raw impact
                                      take is too bright on its own: centroid ~8.4 kHz).

Outputs (Selee/images/scenes/vfx/):
    hai_yong_sheng_xi_ring.png / _ring_bloom.png    additive star-ring sigil + aligned halo
    hai_yong_sheng_xi_wave.png / _wave_bloom.png    additive crescent tide wave + halo
    hai_yong_sheng_xi_stream.png / _stream_bloom.png additive water stream + halo
    hai_yong_sheng_xi_ray.png                       tapered cyan-white light ray (local)
    hai_yong_sheng_xi_bubble.png                    small glowing bubble bead (local)

Outputs (Selee/audio/, 16-bit mono 44.1 kHz PCM WAV):
    hai_yong_sheng_xi_cast.wav      rising tide swell, soft bubbles and ascending bells (~1.12s)
    hai_yong_sheng_xi_impact.wav    star-ring crystal chord, warm bloom and water burst (~1.52s)
    hai_yong_sheng_xi_draw.wav      water-droplet chimes fluttering back toward the hand (~1.12s)

    python tools/vfx/make_hai_yong_sheng_xi.py
"""

from __future__ import annotations

import math
import sys
import wave
from pathlib import Path

import miniaudio
import numpy as np
from PIL import Image, ImageFilter

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SRC_DIR = ROOT / "tools" / "vfx" / "source"
OUT_DIR = ROOT / "Selee" / "images" / "scenes" / "vfx"
AUDIO_DIR = ROOT / "Selee" / "audio"
SAMPLE_RATE = 44100


def smoothstep(edge0: float, edge1: float, value):
    t = np.clip((value - edge0) / (edge1 - edge0), 0.0, 1.0) if edge1 != edge0 else np.zeros_like(value)
    return t * t * (3.0 - 2.0 * t)


def to_image(rgb: np.ndarray, alpha: np.ndarray) -> Image.Image:
    rgba = np.dstack([np.clip(rgb, 0.0, 1.0), np.clip(alpha, 0.0, 1.0)])
    return Image.fromarray((rgba * 255.0 + 0.5).astype(np.uint8), "RGBA")


def crop_to_content(rgb: np.ndarray, alpha: np.ndarray, threshold: float, pad: int) -> tuple[np.ndarray, np.ndarray]:
    ys, xs = np.nonzero(alpha > threshold)
    y0, y1 = max(int(ys.min()) - pad, 0), min(int(ys.max()) + pad + 1, alpha.shape[0])
    x0, x1 = max(int(xs.min()) - pad, 0), min(int(xs.max()) + pad + 1, alpha.shape[1])
    return rgb[y0:y1, x0:x1], alpha[y0:y1, x0:x1]


def process_additive(
    name: str,
    stem: str,
    *,
    lo: float,
    hi: float,
    gamma: float,
    crop_threshold: float,
    crop_pad: int,
    max_width: int,
    border_pad: int,
    blur_radius: float,
    halo_tint: tuple[float, float, float],
    square: bool = False,
) -> tuple[int, int]:
    """Turn a black-background render into an additive sprite and an aligned blurred halo."""
    raw = np.asarray(Image.open(SRC_DIR / f"hai_yong_sheng_xi_{name}_raw.png").convert("RGB"), dtype=np.float32) / 255.0
    luma = raw.max(axis=2)
    alpha = smoothstep(lo, hi, luma) ** gamma
    rgb, alpha = crop_to_content(raw, alpha, crop_threshold, crop_pad)
    body = to_image(rgb, alpha)

    if square:
        side = max(body.width, body.height)
        canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
        canvas.paste(body, ((side - body.width) // 2, (side - body.height) // 2))
        body = canvas

    if body.width > max_width:
        scale = max_width / body.width
        body = body.resize((max_width, max(1, int(round(body.height * scale)))), Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", (body.width + border_pad * 2, body.height + border_pad * 2), (0, 0, 0, 0))
    canvas.paste(body, (border_pad, border_pad))
    canvas.save(OUT_DIR / f"{stem}.png", optimize=True)

    # Halo: blur the alpha and the RGB separately, then lift the dim halo toward the theme
    # colour so the glow keeps its hue around the transparent edges.
    a_blur = canvas.getchannel("A").filter(ImageFilter.GaussianBlur(radius=blur_radius))
    rgb_blur = canvas.convert("RGB").filter(ImageFilter.GaussianBlur(radius=blur_radius * 1.25))
    bloom_a = np.clip(np.asarray(a_blur, dtype=np.float32) / 255.0 * 1.85, 0.0, 1.0) ** 0.94
    bloom_rgb = np.asarray(rgb_blur, dtype=np.float32) / 255.0
    tint = np.array(halo_tint, dtype=np.float32)
    bloom_rgb = np.clip(bloom_rgb * 1.55 + tint[None, None, :] * (0.16 * bloom_a[..., None]), 0.0, 1.0)
    bloom = to_image(bloom_rgb, bloom_a)
    bloom.save(OUT_DIR / f"{stem}_bloom.png", optimize=True)
    print(f"{stem}: body {canvas.size}, bloom {bloom.size}")
    return canvas.size


def process_stream() -> None:
    size = process_additive(
        "stream", "hai_yong_sheng_xi_stream", lo=0.055, hi=0.62, gamma=0.92,
        crop_threshold=0.02, crop_pad=22, max_width=940, border_pad=24, blur_radius=12.0,
        halo_tint=(0.22, 0.70, 1.0),
    )
    # Report the bright-stream centreline in normalised texture coordinates so the C# node can
    # place the travelling wavefront glow exactly on the water arc.
    img = Image.open(OUT_DIR / "hai_yong_sheng_xi_stream.png").convert("RGBA")
    rgba = np.asarray(img, dtype=np.float32) / 255.0
    lum = rgba[..., :3].max(axis=2) * rgba[..., 3]
    h, w = lum.shape
    print(f"stream texture {w}x{h}: centreline (x, y) in 0..1")
    for frac in (0.06, 0.18, 0.32, 0.46, 0.60, 0.74, 0.88, 0.96):
        x0, x1 = max(0, int((frac - 0.025) * w)), min(w, int((frac + 0.025) * w))
        col = lum[:, x0:x1].sum(axis=1)
        ys = np.arange(h, dtype=np.float32)
        cy = float((col * ys).sum() / max(col.sum(), 1e-6))
        print(f"  ({frac:.2f}, {cy / h:.3f})")


def make_ray(width: int = 256, height: int = 64) -> Image.Image:
    """Tapered horizontal white-cyan ray, brightest at the left and fading to the right."""
    ys, xs = np.mgrid[0:height, 0:width].astype(np.float32)
    x = xs / (width - 1)
    y = (ys - (height - 1) * 0.5) / ((height - 1) * 0.5)
    half_width = 0.30 * (1.0 - 0.80 * x) + 0.025
    v = y / half_width
    core = np.exp(-((v * 1.55) ** 2))
    halo = np.exp(-(v ** 2)) * 0.55
    envelope = (1.0 - x) ** 1.35 * smoothstep(0.0, 0.06, x) * (0.55 + 0.45 * (1.0 - x))
    value = np.clip((core * 0.95 + halo * 0.45) * envelope, 0.0, 1.0)
    white = np.clip(core * envelope * 1.25, 0.0, 1.0) ** 1.4
    cyan = np.array([0.38, 0.84, 1.0], dtype=np.float32)
    pale = np.array([0.95, 0.99, 1.0], dtype=np.float32)
    rgb = np.clip(cyan[None, None, :] * (1.0 - white[..., None]) + pale[None, None, :] * white[..., None], 0.0, 1.0)
    return to_image(rgb, value)


def make_bubble(size: int = 96) -> Image.Image:
    """Small luminous water bubble: soft cyan body, bright rim and two white highlights."""
    s = size * 4
    ys, xs = np.mgrid[0:s, 0:s].astype(np.float32)
    cx = cy = (s - 1) / 2.0
    x = (xs - cx) / (s * 0.5)
    y = (ys - cy) / (s * 0.5)
    r = np.sqrt(x * x + y * y)
    ang = np.arctan2(y, x)

    body = np.clip(1.0 - smoothstep(0.62, 0.94, r), 0.0, 1.0) ** 1.6 * 0.34
    rim = np.exp(-(((r - 0.80) / 0.075) ** 2)) * (0.72 + 0.28 * np.cos(ang + 2.2)) * 0.95
    rim = np.clip(rim, 0.0, 1.0)
    # Upper-left crescent highlight and a tiny opposite reflection.
    h1 = np.exp(-((((x + 0.30) / 0.20) ** 2) + (((y + 0.36) / 0.13) ** 2)))
    h2 = np.exp(-((((x - 0.36) / 0.14) ** 2) + (((y - 0.34) / 0.08) ** 2))) * 0.55
    alpha = np.clip(body + rim * 0.95 + h1 * 0.95 + h2, 0.0, 1.0)
    cyan = np.array([0.38, 0.80, 1.0], dtype=np.float32)
    pale = np.array([0.93, 0.99, 1.0], dtype=np.float32)
    w = np.clip(rim * 0.72 + h1 * 1.05 + h2, 0.0, 1.0)
    rgb = np.clip(cyan[None, None, :] * (1.0 - w[..., None]) + pale[None, None, :] * w[..., None], 0.0, 1.0)
    return to_image(rgb, alpha).resize((size, size), Image.Resampling.LANCZOS)


# ---------------------------------------------------------------------------------------
# Audio synthesis.
# ---------------------------------------------------------------------------------------

def decode_raw(name: str, length: float) -> np.ndarray:
    path = SRC_DIR / f"hai_yong_sheng_xi_{name}_raw.mp3"
    decoded = miniaudio.decode_file(str(path), output_format=miniaudio.SampleFormat.FLOAT32, nchannels=1, sample_rate=SAMPLE_RATE)
    x = np.frombuffer(decoded.samples, dtype=np.float32).astype(np.float64).copy()
    n = int(length * SAMPLE_RATE)
    if len(x) < n:
        x = np.pad(x, (0, n - len(x)))
    return x[:n]


def lowpass(x: np.ndarray, cutoff: float, order: float = 4.0) -> np.ndarray:
    spec = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1.0 / SAMPLE_RATE)
    spec *= 1.0 / (1.0 + (f / cutoff) ** order)
    return np.fft.irfft(spec, n=len(x))


def band_noise(t: np.ndarray, f_lo: float, f_hi: float, seed: int) -> np.ndarray:
    rng = np.random.default_rng(seed)
    noise = rng.standard_normal(len(t))
    spec = np.fft.rfft(noise)
    f = np.fft.rfftfreq(len(t), 1.0 / SAMPLE_RATE)
    mag = smoothstep(f_lo * 0.55, f_lo, f) * (1.0 - smoothstep(f_hi, f_hi * 1.9, f))
    shaped = np.fft.irfft(spec * mag, n=len(t))
    return shaped / (np.sqrt(np.mean(shaped * shaped)) + 1e-9)


def soft_bell(t: np.ndarray, start: float, freq: float, amp: float, decay: float, *, attack: float = 0.016, harm2: float = 0.09, harm3: float = 0.02) -> np.ndarray:
    u = t - start
    pos = u > 0.0
    ue = np.where(pos, u, 0.0)
    env = smoothstep(0.0, attack, ue) * np.exp(-decay * ue)
    ph = 2.0 * np.pi * freq * ue
    body = np.sin(ph) + harm2 * np.sin(2.0 * ph) * np.exp(-1.5 * decay * ue) + harm3 * np.sin(3.0 * ph) * np.exp(-2.2 * decay * ue)
    return np.where(pos, amp * env * body, 0.0)


def soft_pad(t: np.ndarray, freq: float, start: float, attack: float, release_start: float, release: float, amp: float) -> np.ndarray:
    env = smoothstep(start, start + attack, t) * (1.0 - smoothstep(release_start, release_start + release, t))
    vib = 0.0012 * np.sin(2.0 * np.pi * 3.4 * t)
    a = np.sin(2.0 * np.pi * freq * 0.9988 * t + vib)
    b = np.sin(2.0 * np.pi * freq * 1.0012 * t + 0.8 + vib)
    return amp * env * (a + b) * 0.6


def bubble(t: np.ndarray, start: float, f0: float, f1: float, duration: float, amp: float) -> np.ndarray:
    """Short rising-pitch water bubble ('bloop'): smooth envelope, sine, no click."""
    u = t - start
    pos = (u > 0.0) & (u < duration)
    ue = np.where(pos, u, 0.0)
    glide = f0 + (f1 - f0) * np.clip(ue / duration, 0.0, 1.0) ** 0.65
    phase = 2.0 * np.pi * np.cumsum(glide) / SAMPLE_RATE
    env = smoothstep(0.0, duration * 0.22, ue) * (1.0 - smoothstep(duration * 0.58, duration, ue))
    return np.where(pos, amp * env * np.sin(phase), 0.0)


def write_wav(path: Path, samples: np.ndarray, peak: float, fade_in: float, fade_out: float) -> None:
    data = samples.astype(np.float64).copy()
    fade_in_n = min(len(data), max(1, int(fade_in * SAMPLE_RATE)))
    fade_out_n = min(len(data), max(1, int(fade_out * SAMPLE_RATE)))
    data[:fade_in_n] *= np.linspace(0.0, 1.0, fade_in_n)
    data[-fade_out_n:] *= np.linspace(1.0, 0.0, fade_out_n)
    max_abs = float(np.max(np.abs(data)))
    if max_abs > 1e-6:
        data *= peak / max_abs
    pcm = (np.clip(data, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(SAMPLE_RATE)
        wav.writeframes(pcm.tobytes())


def audio_metrics(samples: np.ndarray) -> tuple[float, float, float, float]:
    n = len(samples)
    spec = np.abs(np.fft.rfft(samples))
    f = np.fft.rfftfreq(n, 1.0 / SAMPLE_RATE)
    centroid = float((spec * f).sum() / (spec.sum() + 1e-9))
    hi = float((spec[f > 6000] ** 2).sum() / ((spec ** 2).sum() + 1e-9) * 100.0)
    return float(np.max(np.abs(samples))), float(np.sqrt(np.mean(samples * samples))), centroid, hi


def build_cast() -> None:
    """Rising tide: low-passed raw wave texture + warm pad + rising bubbles + ascending bells."""
    length = 1.12
    n = int(length * SAMPLE_RATE)
    t = np.arange(n, dtype=np.float64) / SAMPLE_RATE

    raw = lowpass(decode_raw("cast", length), 2400.0)
    raw *= smoothstep(0.0, 0.10, t) * (1.0 - smoothstep(0.86, 1.10, t))
    mix = 0.42 * raw

    mix += soft_pad(t, 146.83, 0.00, 0.20, 0.70, 0.40, 0.10)  # D3 deep sea
    mix += soft_pad(t, 220.00, 0.00, 0.22, 0.72, 0.38, 0.11)  # A3
    mix += soft_pad(t, 329.63, 0.02, 0.24, 0.74, 0.36, 0.08)  # E4

    swell = band_noise(t, 260.0, 1500.0, seed=7)
    swell_env = smoothstep(0.0, 0.68, t) ** 1.5 * (1.0 - smoothstep(0.78, 1.08, t))
    mix += 0.085 * swell * swell_env

    for start, f0, f1, dur, amp in (
        (0.06, 420.0, 760.0, 0.13, 0.055),
        (0.16, 520.0, 900.0, 0.12, 0.065),
        (0.27, 600.0, 980.0, 0.11, 0.060),
        (0.36, 700.0, 1120.0, 0.11, 0.065),
        (0.47, 780.0, 1260.0, 0.10, 0.060),
        (0.56, 900.0, 1380.0, 0.10, 0.065),
        (0.66, 1020.0, 1520.0, 0.09, 0.060),
        (0.74, 1160.0, 1680.0, 0.09, 0.055),
    ):
        mix += bubble(t, start, f0, f1, dur, amp)

    for start, freq, amp, decay in (
        (0.08, 659.25, 0.15, 3.3),   # E5
        (0.23, 830.61, 0.14, 3.1),   # G#5
        (0.37, 987.77, 0.15, 2.9),   # B5
        (0.50, 1108.73, 0.15, 2.8),  # C#6
        (0.62, 1318.51, 0.18, 2.6),  # E6
        (0.74, 1661.22, 0.10, 3.2),  # G#6
    ):
        mix += soft_bell(t, start, freq, amp, decay, attack=0.03)

    write_wav(AUDIO_DIR / "hai_yong_sheng_xi_cast.wav", mix, peak=0.62, fade_in=0.02, fade_out=0.28)
    peak_t = float(np.argmax(np.abs(mix))) / SAMPLE_RATE
    print(f"cast sfx: {length:.2f}s peak at {peak_t:.3f}s metrics={tuple(round(v, 3) for v in audio_metrics(mix))}")


def build_impact() -> None:
    """Star-ring resonance: crystal bell chord, warm bloom, soft water burst and sparkles."""
    length = 1.52
    n = int(length * SAMPLE_RATE)
    t = np.arange(n, dtype=np.float64) / SAMPLE_RATE

    # Warm underwater bloom (110 -> 160 Hz rise) giving the chime a soft body.
    glide = 108.0 + 52.0 * smoothstep(0.0, 0.22, t)
    phase = 2.0 * np.pi * np.cumsum(glide) / SAMPLE_RATE
    bloom_env = smoothstep(0.0, 0.012, t) * np.exp(-4.4 * t)
    mix = 0.25 * bloom_env * (np.sin(phase) + 0.08 * np.sin(2.0 * phase) * np.exp(-5.0 * t))

    mix += soft_pad(t, 164.81, 0.00, 0.03, 0.46, 0.86, 0.13)  # E3
    mix += soft_pad(t, 246.94, 0.00, 0.03, 0.50, 0.84, 0.10)  # B3

    # Star-ring crystal chord: staggered 0-46 ms for a rounded onset.
    for start, freq, amp, decay in (
        (0.000, 659.25, 0.24, 2.1),   # E5
        (0.010, 987.77, 0.20, 2.2),   # B5
        (0.022, 1318.51, 0.16, 2.3),  # E6
        (0.034, 1661.22, 0.09, 2.7),  # G#6
        (0.046, 1975.53, 0.055, 3.1), # B6
    ):
        mix += soft_bell(t, start, freq, amp, decay, attack=0.012, harm2=0.08, harm3=0.018)

    # Water burst: two band-limited noise layers with a fast attack and quick decay.
    splash = band_noise(t, 420.0, 3100.0, seed=19)
    mix += 0.16 * splash * smoothstep(0.0, 0.008, t) * np.exp(-4.3 * t)
    spray = band_noise(t, 900.0, 4200.0, seed=23)
    mix += 0.055 * spray * smoothstep(0.0, 0.014, t) * np.exp(-7.0 * t)

    # Low-passed raw impact layer for real water texture (never the harsh unprocessed take).
    raw = lowpass(decode_raw("impact", 1.1), 2600.0)
    raw *= smoothstep(0.0, 0.01, t[: len(raw)]) * np.exp(-3.4 * t[: len(raw)])
    mix[: len(raw)] += 0.16 * raw

    # Sparkling pendant and small water plips in the tail.
    for start, freq, amp, decay in (
        (0.13, 1108.73, 0.070, 5.0),  # C#6
        (0.22, 1318.51, 0.060, 5.4),  # E6
        (0.33, 1661.22, 0.048, 5.8),  # G#6
        (0.45, 1975.53, 0.035, 6.4),  # B6
    ):
        mix += soft_bell(t, start, freq, amp, decay, attack=0.022, harm2=0.06, harm3=0.012)
    for start, f0, f1, dur, amp in (
        (0.36, 760.0, 1180.0, 0.10, 0.045),
        (0.52, 880.0, 1320.0, 0.09, 0.040),
        (0.68, 990.0, 1480.0, 0.09, 0.032),
    ):
        mix += bubble(t, start, f0, f1, dur, amp)

    write_wav(AUDIO_DIR / "hai_yong_sheng_xi_impact.wav", mix, peak=0.64, fade_in=0.004, fade_out=0.46)
    peak_t = float(np.argmax(np.abs(mix))) / SAMPLE_RATE
    print(f"impact sfx: {length:.2f}s peak at {peak_t:.3f}s metrics={tuple(round(v, 3) for v in audio_metrics(mix))}")


def build_draw() -> None:
    """Cards drawn as tide lights: droplet plips and rising droplet chimes fluttering back."""
    length = 1.12
    n = int(length * SAMPLE_RATE)
    t = np.arange(n, dtype=np.float64) / SAMPLE_RATE

    mix = np.zeros(n, dtype=np.float64)
    mix += soft_pad(t, 329.63, 0.00, 0.04, 0.34, 0.74, 0.10)  # E4
    mix += soft_pad(t, 493.88, 0.01, 0.05, 0.38, 0.72, 0.075) # B4

    for start, f0, f1, dur, amp in (
        (0.00, 520.0, 900.0, 0.12, 0.11),
        (0.085, 640.0, 1060.0, 0.11, 0.10),
        (0.175, 760.0, 1240.0, 0.11, 0.09),
        (0.255, 900.0, 1400.0, 0.10, 0.065),
    ):
        mix += bubble(t, start, f0, f1, dur, amp)

    for start, freq, amp, decay in (
        (0.000, 880.00, 0.20, 3.5),   # A5
        (0.075, 1108.73, 0.19, 3.4),  # C#6
        (0.150, 1318.51, 0.18, 3.3),  # E6
        (0.230, 1661.22, 0.11, 3.8),  # G#6
    ):
        mix += soft_bell(t, start, freq, amp, decay, attack=0.02)

    flutter = band_noise(t, 600.0, 3000.0, seed=31)
    fl_env = smoothstep(0.0, 0.05, t) * np.exp(-3.0 * t) + 0.45 * smoothstep(0.14, 0.20, t) * np.exp(-5.5 * np.maximum(t - 0.20, 0.0))
    mix += 0.085 * flutter * fl_env

    raw = lowpass(decode_raw("draw", 0.9), 2800.0)
    raw *= smoothstep(0.0, 0.02, t[: len(raw)]) * (1.0 - smoothstep(0.62, 0.86, t[: len(raw)]))
    mix[: len(raw)] += 0.22 * raw

    write_wav(AUDIO_DIR / "hai_yong_sheng_xi_draw.wav", mix, peak=0.56, fade_in=0.006, fade_out=0.36)
    peak_t = float(np.argmax(np.abs(mix))) / SAMPLE_RATE
    print(f"draw sfx: {length:.2f}s peak at {peak_t:.3f}s metrics={tuple(round(v, 3) for v in audio_metrics(mix))}")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    AUDIO_DIR.mkdir(parents=True, exist_ok=True)
    process_additive(
        "ring", "hai_yong_sheng_xi_ring", lo=0.045, hi=0.62, gamma=0.92,
        crop_threshold=0.02, crop_pad=26, max_width=768, border_pad=48, blur_radius=18.0,
        halo_tint=(0.28, 0.76, 1.0), square=True,
    )
    process_additive(
        "wave", "hai_yong_sheng_xi_wave", lo=0.045, hi=0.60, gamma=0.90,
        crop_threshold=0.02, crop_pad=26, max_width=960, border_pad=44, blur_radius=18.0,
        halo_tint=(0.26, 0.74, 1.0),
    )
    process_stream()
    ray = make_ray()
    ray.save(OUT_DIR / "hai_yong_sheng_xi_ray.png", optimize=True)
    print(f"ray: {ray.size}")
    bubble_img = make_bubble()
    bubble_img.save(OUT_DIR / "hai_yong_sheng_xi_bubble.png", optimize=True)
    print(f"bubble: {bubble_img.size}")
    build_cast()
    build_impact()
    build_draw()


if __name__ == "__main__":
    main()
