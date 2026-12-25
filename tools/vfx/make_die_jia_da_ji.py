"""Build the 「叠加打击」 VFX textures and sound effects.

Inputs (tools/vfx/source, excluded from the PCK):
  * die_jia_da_ji_slash_raw.png   Updream/qwen-image-3.0-pro 16:9 1K:
                                  cyan-white crescent + violet afterimage on black
  * die_jia_da_ji_slash_raw.mp3   Meowa/audio sfx-generate, 1 second
  * die_jia_da_ji_impact_raw.mp3  Meowa/audio sfx-generate, 2 seconds

Outputs (Selee/images/scenes/vfx/):
  * die_jia_da_ji_slash.png / _slash_bloom.png  aligned additive crescent textures
  * die_jia_da_ji_flash.png                     cyan-white cross-star impact (local)
  * die_jia_da_ji_glint.png                     small four-point quantum glint (local)

Outputs (Selee/audio/, 16-bit mono PCM WAV):
  * die_jia_da_ji_slash.wav   short swing whose peak meets the hit frame
  * die_jia_da_ji_impact.wav  crystal impact with its transient at the start
  * die_jia_da_ji_stack.wav   two ascending quantum-lock chimes (local synthesis)

Usage:
  python tools/vfx/make_die_jia_da_ji.py
"""

from __future__ import annotations

import math
import wave
from pathlib import Path

import miniaudio
import numpy as np
from PIL import Image, ImageFilter

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SOURCE_DIR = HERE / "source"
VFX_DIR = ROOT / "Selee" / "images" / "scenes" / "vfx"
AUDIO_DIR = ROOT / "Selee" / "audio"
SAMPLE_RATE = 44100


def to_image(rgb: np.ndarray, alpha: np.ndarray) -> Image.Image:
    rgba = np.dstack([np.clip(rgb, 0.0, 1.0), np.clip(alpha, 0.0, 1.0)])
    return Image.fromarray((rgba * 255.0 + 0.5).astype(np.uint8), "RGBA")


def derive_slash() -> None:
    origin = Image.open(SOURCE_DIR / "die_jia_da_ji_slash_raw.png").convert("RGB")
    luma = origin.convert("L")
    alpha = luma.point(lambda v: int(round(255 * ((v / 255.0) ** 0.88))))
    rgba = origin.convert("RGBA")
    rgba.putalpha(alpha)

    bbox = alpha.point(lambda a: 255 if a > 5 else 0).getbbox()
    if bbox is not None:
        bbox = (
            max(0, bbox[0] - 24),
            max(0, bbox[1] - 24),
            min(rgba.width, bbox[2] + 24),
            min(rgba.height, bbox[3] + 24),
        )
        rgba = rgba.crop(bbox)

    if max(rgba.size) > 1400:
        scale = 1400 / max(rgba.size)
        rgba = rgba.resize(
            (round(rgba.width * scale), round(rgba.height * scale)),
            Image.Resampling.LANCZOS,
        )

    pad = 64
    body = Image.new("RGBA", (rgba.width + pad * 2, rgba.height + pad * 2), (0, 0, 0, 0))
    body.paste(rgba, (pad, pad))
    blurred = body.filter(ImageFilter.GaussianBlur(radius=18))
    bloom_rgb = Image.eval(blurred.convert("RGB"), lambda v: min(255, round(v * 1.20)))
    bloom = Image.merge("RGBA", (*bloom_rgb.split(), blurred.getchannel("A")))
    body.save(VFX_DIR / "die_jia_da_ji_slash.png", optimize=True)
    bloom.save(VFX_DIR / "die_jia_da_ji_slash_bloom.png", optimize=True)


def make_flash(size: int = 512) -> Image.Image:
    """Cross-star hit flash echoing the card art's long intersecting cyan beams."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    c = (size - 1) * 0.5
    dx = (xx - c) / c
    dy = (yy - c) / c
    radius = np.sqrt(dx * dx + dy * dy)
    angle = np.arctan2(dy, dx)

    glow = np.exp(-((radius / 0.27) ** 2))
    core = np.exp(-((radius / 0.075) ** 2))
    rays = np.zeros_like(radius)
    specifications = [
        (-math.pi * 0.25, 0.030, 1.00),
        (math.pi * 0.25, 0.030, 1.00),
        (math.pi * 0.75, 0.030, 1.00),
        (-math.pi * 0.75, 0.030, 1.00),
        (0.0, 0.055, 0.62),
        (math.pi, 0.055, 0.62),
        (math.pi * 0.5, 0.050, 0.72),
        (-math.pi * 0.5, 0.050, 0.72),
    ]
    for centre, width, strength in specifications:
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        ray = np.exp(-((delta / width) ** 2)) * np.exp(-radius / 0.42) * strength
        rays = np.maximum(rays, ray)

    value = np.clip(glow * 0.74 + core + rays * 0.90, 0.0, 1.0)
    value *= np.clip(1.0 - radius**6, 0.0, 1.0)
    white = np.clip(value**2.4, 0.0, 1.0)
    fringe = np.exp(-((radius / 0.52) ** 2)) * np.clip(radius * 2.4, 0.0, 1.0)

    red = np.clip(value * 0.32 + white * 0.68 + fringe * 0.24, 0.0, 1.0)
    green = np.clip(value * 0.76 + white * 0.24 + fringe * 0.12, 0.0, 1.0)
    blue = np.clip(value * 0.98 + fringe * 0.34, 0.0, 1.0)
    return to_image(np.stack([red, green, blue], axis=-1), np.clip(value + fringe * 0.15, 0.0, 1.0))


def make_glint(size: int = 96) -> Image.Image:
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    c = (size - 1) * 0.5
    dx = (xx - c) / c
    dy = (yy - c) / c
    radius = np.sqrt(dx * dx + dy * dy)
    angle = np.arctan2(dy, dx)
    core = np.exp(-((radius / 0.16) ** 2))
    rays = np.zeros_like(radius)
    for centre in (0.0, math.pi * 0.5, math.pi, -math.pi * 0.5):
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        rays = np.maximum(rays, np.exp(-((delta / 0.075) ** 2)) * np.exp(-radius / 0.52))
    value = np.clip(core + rays * 0.90, 0.0, 1.0) * np.clip(1.0 - radius**5, 0.0, 1.0)
    rgb = np.stack(
        [np.clip(value * 0.60 + core * 0.40, 0.0, 1.0), value * 0.90 + core * 0.10, np.ones_like(value)],
        axis=-1,
    )
    return to_image(rgb, value)


def read_audio(name: str) -> np.ndarray:
    decoded = miniaudio.decode_file(
        str(SOURCE_DIR / name),
        output_format=miniaudio.SampleFormat.FLOAT32,
        nchannels=1,
        sample_rate=SAMPLE_RATE,
    )
    return np.frombuffer(decoded.samples, dtype=np.float32).copy()


def write_audio(name: str, samples: np.ndarray, peak: float = 0.84) -> None:
    samples = np.nan_to_num(samples, nan=0.0, posinf=0.0, neginf=0.0)
    maximum = float(np.max(np.abs(samples)))
    if maximum > 1e-6:
        samples = samples * (peak / maximum)
    pcm = (np.clip(samples, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(str(AUDIO_DIR / name), "wb") as output:
        output.setnchannels(1)
        output.setsampwidth(2)
        output.setframerate(SAMPLE_RATE)
        output.writeframes(pcm.tobytes())


def smooth_band(samples: np.ndarray, high_pass: float, low_pass: float) -> np.ndarray:
    """Gentle zero-cost FFT band shaping; avoids a hard filter's metallic edge."""
    spectrum = np.fft.rfft(samples)
    frequency = np.fft.rfftfreq(len(samples), 1.0 / SAMPLE_RATE)
    response = (1.0 - np.exp(-((frequency / high_pass) ** 4))) * np.exp(-((frequency / low_pass) ** 4))
    return np.fft.irfft(spectrum * response, n=len(samples)).astype(np.float32)


def make_audio() -> None:
    # Keep the original timing, but replace the hissy leading edge with a smooth melodic sweep.
    # The raw swing peaks at 0.422s, so the 0.30s cut still peaks near the 0.18s hit frame.
    slash_raw = read_audio("die_jia_da_ji_slash_raw.mp3")
    slash_raw = slash_raw[round(0.30 * SAMPLE_RATE) : round(0.68 * SAMPLE_RATE)].copy()
    slash_raw = smooth_band(slash_raw, high_pass=125.0, low_pass=3500.0)
    t = np.arange(len(slash_raw), dtype=np.float32) / SAMPLE_RATE
    progress = t / (len(slash_raw) / SAMPLE_RATE)
    frequency = 240.0 + 480.0 * np.sin(math.pi * progress)
    phase = np.cumsum(frequency, dtype=np.float64) * (2.0 * math.pi / SAMPLE_RATE)
    sweep_envelope = np.sin(math.pi * progress) ** 1.25
    sweep = (np.sin(phase) + 0.14 * np.sin(phase * 2.01)) * sweep_envelope
    slash = slash_raw * 0.54 + sweep.astype(np.float32) * 0.32
    slash[: round(0.010 * SAMPLE_RATE)] *= np.linspace(0.0, 1.0, round(0.010 * SAMPLE_RATE))
    slash[-round(0.080 * SAMPLE_RATE) :] *= np.linspace(1.0, 0.0, round(0.080 * SAMPLE_RATE))
    slash = np.tanh(slash * 1.08) / math.tanh(1.08)
    write_audio("die_jia_da_ji_slash.wav", slash, peak=0.72)

    # The impact keeps its exact transient, but the noisy high band is replaced by a round low
    # body and a soft D-major crystal chord. No additional noise or distortion is introduced.
    impact_raw = read_audio("die_jia_da_ji_impact_raw.mp3")[: round(0.72 * SAMPLE_RATE)].copy()
    impact_raw = smooth_band(impact_raw, high_pass=85.0, low_pass=3200.0)
    t = np.arange(len(impact_raw), dtype=np.float32) / SAMPLE_RATE
    body_frequency = 108.0 - 30.0 * np.clip(t / 0.30, 0.0, 1.0)
    body_phase = np.cumsum(body_frequency, dtype=np.float64) * (2.0 * math.pi / SAMPLE_RATE)
    body = np.sin(body_phase) * (1.0 - np.exp(-t / 0.006)) * np.exp(-t / 0.13)
    chord = np.zeros_like(t)
    for frequency, gain, decay in ((587.33, 0.70, 0.24), (880.0, 0.46, 0.28), (1174.66, 0.28, 0.32)):
        envelope = (1.0 - np.exp(-t / 0.008)) * np.exp(-t / decay)
        chord += np.sin(2.0 * math.pi * frequency * t) * envelope * gain
    impact = impact_raw * 0.48 + body.astype(np.float32) * 0.30 + chord * 0.20
    impact[: round(0.008 * SAMPLE_RATE)] *= np.linspace(0.0, 1.0, round(0.008 * SAMPLE_RATE))
    impact[-round(0.22 * SAMPLE_RATE) :] *= np.linspace(1.0, 0.0, round(0.22 * SAMPLE_RATE))
    impact = np.tanh(impact * 1.05) / math.tanh(1.05)
    write_audio("die_jia_da_ji_impact.wav", impact, peak=0.74)

    # Lower, longer and overlapping locks: the second note arrives before the first has faded.
    duration = 0.74
    t = np.arange(round(duration * SAMPLE_RATE), dtype=np.float32) / SAMPLE_RATE
    result = np.zeros_like(t)
    for start, frequency, gain in ((0.0, 1174.66, 0.56), (0.11, 1760.0, 0.46)):
        local = np.maximum(t - start, 0.0)
        active = (t >= start).astype(np.float32)
        envelope = active * (1.0 - np.exp(-local / 0.008)) * np.exp(-local / 0.23)
        tone = np.zeros_like(t)
        for harmonic, weight in ((1.0, 1.0), (2.0, 0.12), (3.0, 0.02)):
            tone += weight * np.sin(2.0 * math.pi * frequency * harmonic * local)
        result += tone * envelope * gain
    result[-round(0.12 * SAMPLE_RATE) :] *= np.linspace(1.0, 0.0, round(0.12 * SAMPLE_RATE))
    write_audio("die_jia_da_ji_stack.wav", result, peak=0.58)


def main() -> None:
    VFX_DIR.mkdir(parents=True, exist_ok=True)
    AUDIO_DIR.mkdir(parents=True, exist_ok=True)
    derive_slash()
    make_flash().save(VFX_DIR / "die_jia_da_ji_flash.png", optimize=True)
    make_glint().save(VFX_DIR / "die_jia_da_ji_glint.png", optimize=True)
    make_audio()
    print("Built DieJiaDaJi slash, bloom, flash, glint and three PCM sound effects.")


if __name__ == "__main__":
    main()
