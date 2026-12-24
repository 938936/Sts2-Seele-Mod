"""Build the 「羽落映花」 VFX textures and sound effects.

Inputs (kept in tools/vfx/source/):
  * Meowa/image-2.5: one luminous cyan-blue feather on pure black
  * Meowa/image-2.5: one wide pale-blue splash burst (tall centre spire + horizontal streaks)
  * Meowa/audio sfx-generate: cast wind-shimmer, bloom chime and blessing swell (mp3)

Outputs (in Selee/images/scenes/vfx/):
  * yu_luo_feather.png        cyan-blue glowing feather, additive-friendly RGBA
  * yu_luo_feather_bloom.png  same layout blurred halo of the feather
  * yu_luo_burst.png          single wide pale-blue splash burst (additive, covers the enemy row)
  * yu_luo_burst_bloom.png    same layout blurred halo of the burst
  * yu_luo_spark.png          six-point cyan sparkle for particles, drawn locally

Outputs (in Selee/audio/, 16-bit mono PCM WAV so playback starts on the exact VFX frame):
  * yu_luo_cast.wav   feather-fall wind + descending chimes (cast, ~0.72s)
  * yu_luo_bloom.wav  crystal flower bloom chime with the transient at t=0 (~0.62s)
  * yu_luo_bless.wav  rising light-pillar blessing swell (~1.35s)

Usage:
  python tools/vfx/make_yu_luo_ying_hua.py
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

SAMPLE_RATE = 44100


def derive(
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


def make_spark(size: int = 96) -> Image.Image:
    """Six-point cyan sparkle with a white core."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx = cy = (size - 1) * 0.5
    dx = (xx - cx) / cx
    dy = (yy - cy) / cy
    radius = np.sqrt(dx * dx + dy * dy)
    angle = np.arctan2(dy, dx)

    core = np.exp(-((radius / 0.17) ** 2))
    glow = np.exp(-((radius / 0.48) ** 2)) * 0.40

    rays = np.zeros_like(radius)
    for i in range(6):
        centre = i * (math.pi / 3.0) + math.pi / 6.0
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        weight = 1.0 if i % 2 == 0 else 0.62
        rays = np.maximum(rays, np.exp(-((delta / 0.07) ** 2)) * np.exp(-radius / 0.58) * weight)

    value = np.clip(core + glow + rays * 0.88, 0.0, 1.0) * np.clip(1.0 - radius ** 5, 0.0, 1.0)
    red = np.clip(value * 0.66 + value ** 3 * 0.34, 0.0, 1.0)
    green = np.clip(value * 0.94 + value ** 3 * 0.06, 0.0, 1.0)
    blue = np.clip(value * 1.00, 0.0, 1.0)
    rgb = np.stack([red, green, blue], axis=-1)
    rgba = np.concatenate([rgb, value[..., None]], axis=-1)
    return Image.fromarray((np.clip(rgba, 0.0, 1.0) * 255).astype(np.uint8), mode="RGBA")


def load_mono(path: str) -> np.ndarray:
    decoded = miniaudio.decode_file(
        path,
        output_format=miniaudio.SampleFormat.SIGNED16,
        nchannels=1,
        sample_rate=SAMPLE_RATE,
    )
    return np.frombuffer(decoded.samples, dtype=np.int16).astype(np.float32) / 32768.0


def chime(length: float, freq: float, start: float, decay: float, gain: float) -> np.ndarray:
    """Soft crystalline bell partial: fundamental + two inharmonic overtones."""
    n = int(length * SAMPLE_RATE)
    t = np.arange(n, dtype=np.float32) / SAMPLE_RATE
    env = np.clip(t - start, 0.0, None)
    attack = np.clip(env / 0.012, 0.0, 1.0)
    ring = np.exp(-env / decay)
    wave_ = (
        np.sin(2 * math.pi * freq * env)
        + 0.42 * np.sin(2 * math.pi * freq * 2.01 * env)
        + 0.22 * np.sin(2 * math.pi * freq * 3.02 * env)
    )
    return (wave_ * attack * ring * gain).astype(np.float32)


def write_wav(path: str, samples: np.ndarray, peak: float, fade_in: float, fade_out: float) -> None:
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


def fit(raw: np.ndarray, end: float) -> np.ndarray:
    n = int(end * SAMPLE_RATE)
    if len(raw) >= n:
        return raw[:n].copy()
    return np.pad(raw, (0, n - len(raw)))


def build_audio(args: argparse.Namespace) -> None:
    # Cast: feather wind + soft descending chime gliss (E6 -> C6 -> A5 -> F#5).
    cast = fit(load_mono(args.sfx_cast), 0.72)
    cast *= 0.92
    for freq, start in ((1318.5, 0.05), (1046.5, 0.13), (880.0, 0.21), (740.0, 0.30)):
        cast += chime(0.72, freq, start, 0.16, 0.11)
    write_wav(os.path.join(args.audio_dir, "yu_luo_cast.wav"), cast, peak=0.78, fade_in=0.002, fade_out=0.26)

    # Bloom: the chime burst starts at t=0, with a bright rising crystal triad on top.
    bloom = fit(load_mono(args.sfx_bloom), 0.62)
    for freq, start, gain in ((1046.5, 0.00, 0.22), (1568.0, 0.025, 0.20), (2093.0, 0.05, 0.16), (2637.0, 0.085, 0.11)):
        bloom += chime(0.62, freq, start, 0.20, gain)
    write_wav(os.path.join(args.audio_dir, "yu_luo_bloom.wav"), bloom, peak=0.88, fade_in=0.002, fade_out=0.20)

    # Blessing: rising pillar swell plus a warm ascending C-E-G-C arpeggio.
    bless = fit(load_mono(args.sfx_bless), 1.35)
    bless *= 0.95
    for freq, start in ((523.25, 0.02), (659.25, 0.10), (783.99, 0.18), (1046.5, 0.26), (1568.0, 0.36)):
        bless += chime(1.35, freq, start, 0.30, 0.10)
    write_wav(os.path.join(args.audio_dir, "yu_luo_bless.wav"), bless, peak=0.84, fade_in=0.002, fade_out=0.36)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--feather", default=os.path.join(SOURCE_DIR, "yu_luo_feather_raw.png"))
    parser.add_argument("--burst", default=os.path.join(SOURCE_DIR, "yu_luo_burst_raw.png"))
    parser.add_argument("--sfx-cast", default=os.path.join(SOURCE_DIR, "yu_luo_cast_raw.mp3"))
    parser.add_argument("--sfx-bloom", default=os.path.join(SOURCE_DIR, "yu_luo_bloom_raw.mp3"))
    parser.add_argument("--sfx-bless", default=os.path.join(SOURCE_DIR, "yu_luo_bless_raw.mp3"))
    parser.add_argument("--vfx-dir", default=VFX_DIR)
    parser.add_argument("--audio-dir", default=AUDIO_DIR)
    parser.add_argument("--skip-images", action="store_true")
    parser.add_argument("--skip-audio", action="store_true")
    args = parser.parse_args()

    os.makedirs(args.vfx_dir, exist_ok=True)
    os.makedirs(args.audio_dir, exist_ok=True)

    if not args.skip_images:
        feather, feather_bloom = derive(
            args.feather,
            gamma=0.82,
            pad=12,
            threshold=6,
            max_size=720,
            bloom_pad=40,
            bloom_blur=15,
            bloom_gain=1.35,
        )
        burst, burst_bloom = derive(
            args.burst,
            gamma=0.86,
            pad=12,
            threshold=6,
            max_size=1360,
            bloom_pad=40,
            bloom_blur=16,
            bloom_gain=1.30,
        )
        spark = make_spark()
        for name, im in (
            ("yu_luo_feather.png", feather),
            ("yu_luo_feather_bloom.png", feather_bloom),
            ("yu_luo_burst.png", burst),
            ("yu_luo_burst_bloom.png", burst_bloom),
            ("yu_luo_spark.png", spark),
        ):
            im.save(os.path.join(args.vfx_dir, name), optimize=True)
            print(f"{name}: {im.size[0]}x{im.size[1]} {im.mode}")

    if not args.skip_audio:
        build_audio(args)
        for name in ("yu_luo_cast.wav", "yu_luo_bloom.wav", "yu_luo_bless.wav"):
            path = os.path.join(args.audio_dir, name)
            with wave.open(path, "rb") as wav:
                print(f"{name}: {wav.getnframes() / wav.getframerate():.2f}s")


if __name__ == "__main__":
    main()
