"""Build the 「飞漾涤痕」 VFX textures and copy its sound effects.

Inputs (kept in tools/vfx/source/):
  * Meowa/image-2.5: one luminous cyan water crescent wave on pure black
  * Meowa/audio sfx-generate: cast shimmer, water slash hit and finishing wave (mp3)

Outputs (in Selee/images/scenes/vfx/):
  * fei_yang_wave.png        cyan water crescent wave, additive-friendly RGBA
  * fei_yang_wave_bloom.png  same layout blurred halo of the wave
  * fei_yang_impact.png      radial cyan-white impact flash, drawn locally
  * fei_yang_drop.png        cyan water droplet for splash particles, drawn locally
  * fei_yang_spark.png       four-point cyan diamond sparkle, drawn locally

Outputs (in Selee/audio/, PCM WAV so playback starts on the exact hit frame):
  * fei_yang_cast.wav    cast shimmer + swift blade unsheathe (0.34s)
  * fei_yang_hit.wav     water blade slash impact with the transient at t=0 (0.21s)
  * fei_yang_finish.wav  big purifying wave crash with the peak at t=0 (0.85s)

The raw AI sounds had a long lead-in before their loud hit (the hit's peak was 0.36s into the
clip), which made the impacts feel delayed and out of step with the fast three-hit visual. The
local trim below cuts straight to each transient so every hit sound starts on its VFX frame.

Usage:
  python tools/vfx/make_feiyang_dihen.py
"""

from __future__ import annotations

import argparse
import math
import os
import wave

import miniaudio
import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
SOURCE_DIR = os.path.join(HERE, "source")
VFX_DIR = os.path.join(ROOT, "Selee", "images", "scenes", "vfx")
AUDIO_DIR = os.path.join(ROOT, "Selee", "audio")


def derive_wave(
    src: str,
    gamma: float,
    pad: int,
    threshold: int,
    max_size: int,
    bloom_pad: int,
    bloom_blur: int,
    bloom_gain: float,
) -> tuple[Image.Image, Image.Image]:
    """Black-background render -> additive RGBA + aligned bloom on the same canvas."""
    origin = Image.open(src).convert("RGB")
    luma = origin.convert("L")
    alpha = luma.point(lambda v: int(round(255 * ((v / 255.0) ** gamma))))
    rgba = origin.convert("RGBA")
    rgba.putalpha(alpha)

    bbox = alpha.point(lambda a: 255 if a > threshold else 0).getbbox()
    if bbox is not None:
        bbox = (
            max(0, bbox[0] - pad),
            max(0, bbox[1] - pad),
            min(rgba.width, bbox[2] + pad),
            min(rgba.height, bbox[3] + pad),
        )
        rgba = rgba.crop(bbox)

    longest = max(rgba.width, rgba.height)
    if longest > max_size:
        scale = max_size / longest
        rgba = rgba.resize(
            (max(1, int(round(rgba.width * scale))), max(1, int(round(rgba.height * scale)))),
            Image.Resampling.LANCZOS,
        )

    canvas = Image.new("RGBA", (rgba.width + bloom_pad * 2, rgba.height + bloom_pad * 2), (0, 0, 0, 0))
    canvas.paste(rgba, (bloom_pad, bloom_pad))

    blurred = canvas.filter(ImageFilter.GaussianBlur(radius=bloom_blur))
    bloom_rgb = Image.eval(blurred.convert("RGB"), lambda v: min(255, int(v * bloom_gain)))
    bloom = Image.merge("RGBA", (*bloom_rgb.split(), blurred.getchannel("A")))
    return canvas, bloom


def make_impact(size: int = 640) -> Image.Image:
    """Radial cyan-white impact flash: white-hot core, azure lobes and a deep blue fringe."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx = cy = (size - 1) * 0.5
    dx = (xx - cx) / cx
    dy = (yy - cy) / cy
    radius = np.sqrt(dx * dx + dy * dy)
    angle = np.arctan2(dy, dx)

    glow = np.exp(-((radius / 0.30) ** 2))
    core = np.exp(-((radius / 0.095) ** 2))
    halo = np.exp(-((radius / 0.60) ** 2))

    # Uneven angular lobes so the flash does not look like a mirrored star.
    spikes = np.zeros_like(radius)
    lengths = (0.98, 0.62, 0.88, 0.58, 0.94, 0.64, 0.82, 0.56, 0.78, 0.54)
    widths = (0.050, 0.028, 0.042, 0.026, 0.046, 0.028, 0.038, 0.024, 0.034, 0.022)
    for i, (length, width) in enumerate(zip(lengths, widths)):
        centre = -math.pi * 0.5 + i * (2 * math.pi / len(lengths)) + 0.08
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        lobe = np.exp(-((delta / width) ** 2)) * np.exp(-radius / (length * 0.40))
        spikes = np.maximum(spikes, lobe)

    # Long diagonal streaks echo the card art's flying light cuts.
    rays = np.zeros_like(radius)
    for centre in (math.radians(-38.0), math.radians(142.0), math.radians(58.0), math.radians(-122.0)):
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        weight = 0.62 if centre in (math.radians(-38.0), math.radians(142.0)) else 0.36
        rays = np.maximum(rays, np.exp(-((delta / 0.020) ** 2)) * np.exp(-radius / 0.62) * weight)

    value = np.clip(glow * 0.88 + core * 0.95 + spikes * 0.84 + rays * 0.72, 0.0, 1.0)
    value *= np.clip(1.0 - radius ** 6, 0.0, 1.0)

    white = np.clip(value ** 2.0, 0.0, 1.0)
    cool = np.clip(halo * 0.55 + spikes * 0.25, 0.0, 1.0) * np.clip(radius * 2.2, 0.0, 1.0)

    # White-hot centre -> ice-cyan body -> deep azure outer fringe.
    red = np.clip(value * 0.62 + white * 0.42 + cool * 0.12, 0.0, 1.0)
    green = np.clip(value * 0.88 + white * 0.16 + cool * 0.52, 0.0, 1.0)
    blue = np.clip(value * 1.00 + white * 0.02 + cool * 1.00, 0.0, 1.0)
    rgb = np.stack([red, green, blue], axis=-1)
    alpha = np.clip(value * 0.94 + cool * 0.32, 0.0, 1.0)
    rgba = np.concatenate([rgb, alpha[..., None]], axis=-1)
    image = Image.fromarray((np.clip(rgba, 0.0, 1.0) * 255).astype(np.uint8), mode="RGBA")

    bbox = image.getchannel("A").point(lambda a: 255 if a > 4 else 0).getbbox()
    if bbox is not None:
        image = image.crop(bbox)
    return image


def make_drop(width: int = 72, height: int = 112) -> Image.Image:
    """Cyan water droplet: pointed top, round bottom, bright rim and white highlight."""
    yy, xx = np.mgrid[0:height, 0:width].astype(np.float32)
    cx = (width - 1) * 0.5
    t = np.clip(yy / (height - 1), 0.0, 1.0)
    max_half = width * 0.34

    half = np.where(
        t < 0.70,
        max_half * np.clip(t / 0.70, 0.0, 1.0) ** 0.88,
        max_half * np.sqrt(np.clip(1.0 - ((t - 0.70) / 0.30) ** 2, 0.0, 1.0)),
    )
    dx = np.abs(xx - cx)
    edge = np.clip((half - dx) / 1.6, 0.0, 1.0)
    body = edge * np.clip(t / 0.05, 0.0, 1.0) * np.clip((1.0 - t) / 0.05, 0.0, 1.0)

    # Bright inner highlight on the upper-left, cyan body, pale rim.
    hx = (xx - (cx - max_half * 0.28)) / (max_half * 0.50)
    hy = (yy - height * 0.55) / (height * 0.24)
    highlight = np.exp(-(hx * hx + hy * hy) * 2.2)
    rim = np.clip(1.0 - np.abs(dx / np.maximum(half, 0.001) - 0.78) / 0.30, 0.0, 1.0)

    value = np.clip(body * (0.55 + 0.45 * highlight + 0.30 * rim), 0.0, 1.0)
    red = np.clip(value * 0.60 + highlight * 0.55, 0.0, 1.0)
    green = np.clip(value * 0.90 + highlight * 0.32, 0.0, 1.0)
    blue = np.clip(value * 1.00 + highlight * 0.20, 0.0, 1.0)
    alpha = np.clip(body * 0.96, 0.0, 1.0)
    rgba = np.stack([red, green, blue, alpha], axis=-1)
    return Image.fromarray((np.clip(rgba, 0.0, 1.0) * 255).astype(np.uint8), mode="RGBA")


def make_spark(size: int = 96) -> Image.Image:
    """Four-point diamond sparkle with a white core and cyan fringe."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx = cy = (size - 1) * 0.5
    dx = (xx - cx) / cx
    dy = (yy - cy) / cy
    radius = np.sqrt(dx * dx + dy * dy)
    angle = np.arctan2(dy, dx)

    core = np.exp(-((radius / 0.17) ** 2))
    glow = np.exp(-((radius / 0.48) ** 2)) * 0.40

    rays = np.zeros_like(radius)
    for i in range(4):
        centre = i * math.pi * 0.5
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        rays = np.maximum(rays, np.exp(-((delta / 0.065) ** 2)) * np.exp(-radius / 0.58))
    for i in range(4):
        centre = i * math.pi * 0.5 + math.pi * 0.25
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        rays = np.maximum(rays, np.exp(-((delta / 0.11) ** 2)) * np.exp(-radius / 0.28) * 0.45)

    value = np.clip(core + glow + rays * 0.88, 0.0, 1.0) * np.clip(1.0 - radius ** 5, 0.0, 1.0)
    red = np.clip(value * 0.68 + value ** 3 * 0.32, 0.0, 1.0)
    green = np.clip(value * 0.94 + value ** 3 * 0.06, 0.0, 1.0)
    blue = np.clip(value * 1.00, 0.0, 1.0)
    rgb = np.stack([red, green, blue], axis=-1)
    rgba = np.concatenate([rgb, value[..., None]], axis=-1)
    return Image.fromarray((np.clip(rgba, 0.0, 1.0) * 255).astype(np.uint8), mode="RGBA")


SAMPLE_RATE = 44100


def load_mono(path: str) -> np.ndarray:
    decoded = miniaudio.decode_file(
        path,
        output_format=miniaudio.SampleFormat.SIGNED16,
        nchannels=1,
        sample_rate=SAMPLE_RATE,
    )
    return np.frombuffer(decoded.samples, dtype=np.int16).astype(np.float32) / 32768.0


def write_wav(path: str, samples: np.ndarray, peak: float, fade_in: float, fade_out: float) -> None:
    """Normalize, apply short edge fades and write 16-bit mono PCM WAV."""
    data = samples.astype(np.float32).copy()
    fade_in_n = min(len(data), max(1, int(fade_in * SAMPLE_RATE)))
    fade_out_n = min(len(data), max(1, int(fade_out * SAMPLE_RATE)))
    data[:fade_in_n] *= np.linspace(0.0, 1.0, fade_in_n, dtype=np.float32)
    data[-fade_out_n:] *= np.linspace(1.0, 0.0, fade_out_n, dtype=np.float32)
    max_abs = float(np.max(np.abs(data)))
    if max_abs > 1e-6:
        data *= peak / max_abs
    pcm = (np.clip(data, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(path, "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(SAMPLE_RATE)
        wav.writeframes(pcm.tobytes())


def build_sfx(src: str, dst: str, start: float, end: float, peak: float, fade_in: float, fade_out: float) -> None:
    raw = load_mono(src)
    clip = raw[int(start * SAMPLE_RATE) : int(end * SAMPLE_RATE)]
    write_wav(dst, clip, peak, fade_in, fade_out)
    print(f"{os.path.basename(dst)}: {len(clip) / SAMPLE_RATE:.2f}s (trim {start:.2f}-{end:.2f}s, peak {peak:.2f})")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--wave", default=os.path.join(SOURCE_DIR, "fei_yang_wave_raw.png"))
    parser.add_argument("--sfx-cast", default=os.path.join(SOURCE_DIR, "fei_yang_cast_raw.mp3"))
    parser.add_argument("--sfx-hit", default=os.path.join(SOURCE_DIR, "fei_yang_hit_raw.mp3"))
    parser.add_argument("--sfx-finish", default=os.path.join(SOURCE_DIR, "fei_yang_finish_raw.mp3"))
    parser.add_argument("--vfx-dir", default=VFX_DIR)
    parser.add_argument("--audio-dir", default=AUDIO_DIR)
    parser.add_argument("--skip-images", action="store_true")
    parser.add_argument("--skip-audio", action="store_true")
    args = parser.parse_args()

    os.makedirs(args.vfx_dir, exist_ok=True)
    os.makedirs(args.audio_dir, exist_ok=True)

    if not args.skip_images:
        wave, wave_bloom = derive_wave(
            args.wave,
            gamma=0.86,
            pad=14,
            threshold=6,
            max_size=1280,
            bloom_pad=48,
            bloom_blur=18,
            bloom_gain=1.35,
        )
        impact = make_impact()
        drop = make_drop()
        spark = make_spark()

        outputs = (
            ("fei_yang_wave.png", wave),
            ("fei_yang_wave_bloom.png", wave_bloom),
            ("fei_yang_impact.png", impact),
            ("fei_yang_drop.png", drop),
            ("fei_yang_spark.png", spark),
        )
        for name, im in outputs:
            im.save(os.path.join(args.vfx_dir, name), optimize=True)
            print(f"{name}: {im.size[0]}x{im.size[1]} {im.mode}")

    if not args.skip_audio:
        # Raw AI sounds have a lead-in before the hit peak (hit peaks at 0.36s, finish at 0.18s).
        # Start each clip right at its transient so the audio lands on the same frame as the VFX.
        build_sfx(
            args.sfx_cast,
            os.path.join(args.audio_dir, "fei_yang_cast.wav"),
            start=0.00,
            end=0.34,
            peak=0.78,
            fade_in=0.002,
            fade_out=0.08,
        )
        build_sfx(
            args.sfx_hit,
            os.path.join(args.audio_dir, "fei_yang_hit.wav"),
            start=0.350,
            end=0.560,
            peak=0.88,
            fade_in=0.002,
            fade_out=0.03,
        )
        build_sfx(
            args.sfx_finish,
            os.path.join(args.audio_dir, "fei_yang_finish.wav"),
            start=0.150,
            end=1.000,
            peak=0.88,
            fade_in=0.002,
            fade_out=0.26,
        )


if __name__ == "__main__":
    main()
