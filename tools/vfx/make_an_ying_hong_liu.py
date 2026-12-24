"""Build the 「暗影洪流」 VFX textures and sound effects.

Inputs (tools/vfx/source, excluded from the PCK):
  * an_ying_hong_liu_wave_raw.png       Updream/qwen-image-3.0-pro 16:9 1K: crimson-white
                                        crescent shadow wave on pure black
  * an_ying_hong_liu_ring_raw.png       Updream/qwen-image-3.0-pro 1:1 1K: crimson-white
                                        scythe ring vortex with hearts, hollow center, on black
  * an_ying_hong_liu_{cast,slash,impact,resonance}_raw.mp3
                                        Meowa/audio sfx-generate raw sounds

Outputs (Selee/images/scenes/vfx/):
  * an_ying_hong_liu_wave.png / _wave_bloom.png          crimson wave + aligned bloom
  * an_ying_hong_liu_wave_violet.png / _wave_violet_bloom.png
                                                         violet-tinted second wave + bloom
  * an_ying_hong_liu_ring.png / _ring_bloom.png          crimson scythe ring + aligned bloom
  * an_ying_hong_liu_flash.png                           radial crimson-white burst (local)
  * an_ying_hong_liu_heart.png                           small glowing crimson heart (local)
  * an_ying_hong_liu_spark.png                           four-point crimson-white sparkle (local)

Outputs (Selee/audio/, 16-bit mono PCM WAV so the hit starts on the exact frame):
  * an_ying_hong_liu_cast.wav         shadow vortex gather (~0.90s)
  * an_ying_hong_liu_slash.wav        wave slash, transient at t=0 (~0.52s)
  * an_ying_hong_liu_impact.wav       heavy shadow burst, transient at t=0 (~0.52s)
  * an_ying_hong_liu_resonance.wav    resonant blessing chime (~0.72s)

Body and bloom textures keep the exact same canvas and pixel layout, so the VFX can
stack them with one Position/Scale.  The pure black background adds nothing under
additive blending.

Usage:
  python tools/vfx/make_an_ying_hong_liu.py
"""

from __future__ import annotations

import argparse
import math
import os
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


# ---------------------------------------------------------------------------------------
# Image helpers
# ---------------------------------------------------------------------------------------

def to_image(rgb: np.ndarray, alpha: np.ndarray) -> Image.Image:
    rgba = np.dstack([np.clip(rgb, 0.0, 1.0), np.clip(alpha, 0.0, 1.0)])
    return Image.fromarray((rgba * 255.0 + 0.5).astype(np.uint8), "RGBA")


def smoothstep(edge0: float, edge1: float, value: np.ndarray) -> np.ndarray:
    t = np.clip((value - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def derive_art(
    src: Path,
    *,
    gamma: float,
    pad: int,
    threshold: int,
    max_size: int,
    bloom_pad: int,
    bloom_blur: float,
    bloom_gain: float,
) -> tuple[Image.Image, Image.Image]:
    """Black-background render -> additive RGBA body + aligned bloom on the same canvas."""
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


def violet_variant(image: Image.Image) -> Image.Image:
    """Shift a crimson-white additive texture toward violet while keeping its white-hot core."""
    rgba = np.asarray(image.convert("RGBA"), dtype=np.float32) / 255.0
    rgb = rgba[..., :3]
    alpha = rgba[..., 3]

    # White-hot pixels (all channels high) stay nearly white; crimson body shifts to violet.
    mn = rgb.min(axis=2)
    white = smoothstep(0.58, 0.94, mn)[..., None]
    tinted = np.stack(
        [
            np.clip(rgb[..., 0] * 0.84 + rgb[..., 2] * 0.12 + 0.03, 0.0, 1.0),
            np.clip(rgb[..., 1] * 0.42 + rgb[..., 2] * 0.08, 0.0, 1.0),
            np.clip(rgb[..., 2] * 0.92 + rgb[..., 0] * 0.42 + 0.10, 0.0, 1.0),
        ],
        axis=-1,
    )
    out = tinted * (1.0 - white * 0.82) + rgb * (white * 0.82)
    return to_image(out, alpha)


def make_flash(size: int = 512) -> Image.Image:
    """Radial crimson-white burst: white-hot core, crimson spikes and a violet outer fringe."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx = cy = (size - 1) * 0.5
    dx = (xx - cx) / cx
    dy = (yy - cy) / cy
    radius = np.sqrt(dx * dx + dy * dy)
    angle = np.arctan2(dy, dx)

    glow = np.exp(-((radius / 0.30) ** 2))
    core = np.exp(-((radius / 0.10) ** 2))
    halo = np.exp(-((radius / 0.62) ** 2))

    spikes = np.zeros_like(radius)
    lengths = (0.98, 0.64, 0.88, 0.58, 0.94, 0.62, 0.84, 0.56, 0.78, 0.52)
    widths = (0.050, 0.028, 0.042, 0.026, 0.046, 0.028, 0.038, 0.024, 0.034, 0.022)
    for i, (length, width) in enumerate(zip(lengths, widths)):
        centre = -math.pi * 0.5 + i * (2 * math.pi / len(lengths)) + 0.10
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        lobe = np.exp(-((delta / width) ** 2)) * np.exp(-radius / (length * 0.40))
        spikes = np.maximum(spikes, lobe)

    value = np.clip(glow * 0.86 + core * 0.95 + spikes * 0.86, 0.0, 1.0)
    value *= np.clip(1.0 - radius ** 6, 0.0, 1.0)
    white = np.clip(value ** 2.0, 0.0, 1.0)
    fringe = np.clip(halo * 0.55 + spikes * 0.22, 0.0, 1.0) * np.clip(radius * 2.2, 0.0, 1.0)

    red = np.clip(value * 1.0 + white * 0.14 + fringe * 0.38, 0.0, 1.0)
    green = np.clip(value * 0.30 + white * 0.68 + fringe * 0.06, 0.0, 1.0)
    blue = np.clip(value * 0.34 + white * 0.62 + fringe * 0.78, 0.0, 1.0)
    rgb = np.stack([red, green, blue], axis=-1)
    alpha = np.clip(value * 0.95 + fringe * 0.30, 0.0, 1.0)
    image = to_image(rgb, alpha)

    bbox = image.getchannel("A").point(lambda a: 255 if a > 4 else 0).getbbox()
    if bbox is not None:
        image = image.crop(bbox)
    return image


def make_heart(size: int = 96, samples: int = 4) -> Image.Image:
    """Small glowing crimson heart (additive sprite for resonance / wave embers)."""
    w = size * samples
    yy, xx = np.mgrid[0:w, 0:w].astype(np.float32)
    cx = cy = (w - 1) * 0.5
    # Heart implicit curve: (x^2 + y^2 - 1)^3 - x^2 y^3 <= 0, y up.
    x = (xx - cx) / (w * 0.255)
    y = -(yy - cy) / (w * 0.255) + 0.12
    f = (x * x + y * y - 1.0) ** 3 - x * x * y * y * y
    inside = np.clip(-f * 16.0, 0.0, 1.0)

    # Soft outer glow around the silhouette.
    mask_img = Image.fromarray((inside * 255).astype(np.uint8), "L").resize((size, size), Image.Resampling.LANCZOS)
    glow_img = mask_img.filter(ImageFilter.GaussianBlur(radius=size * 0.09))
    glow = np.asarray(glow_img, dtype=np.float32) / 255.0
    body = np.asarray(mask_img, dtype=np.float32) / 255.0

    by, bx = np.mgrid[0:size, 0:size].astype(np.float32)
    # Top-left specular highlight.
    hx = (bx - size * 0.38) / (size * 0.20)
    hy = (by - size * 0.34) / (size * 0.18)
    highlight = np.exp(-(hx * hx + hy * hy) * 1.8)

    rgb = np.zeros((size, size, 3), dtype=np.float32)
    base = np.array([1.00, 0.18, 0.42], dtype=np.float32)
    core = np.array([1.00, 0.78, 0.86], dtype=np.float32)
    body_rgb = base[None, None, :] * (1.0 - highlight[..., None]) + core[None, None, :] * highlight[..., None]
    glow_rgb = np.array([1.00, 0.10, 0.34], dtype=np.float32)

    glow_alpha = np.clip(glow * 1.25, 0.0, 1.0) * 0.55
    out_alpha = np.clip(body + glow_alpha * (1.0 - body), 0.0, 1.0)
    out_rgb = (body_rgb * body[..., None] + glow_rgb[None, None, :] * (glow_alpha * (1.0 - body))[..., None]) / np.maximum(
        out_alpha[..., None], 1e-4
    )
    return to_image(out_rgb, out_alpha)


def make_spark(size: int = 96) -> Image.Image:
    """Four-point crimson-white sparkle."""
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
    white = np.clip(value ** 3.0, 0.0, 1.0)
    red = np.clip(value * 1.0 + white * 0.05, 0.0, 1.0)
    green = np.clip(value * 0.44 + white * 0.56, 0.0, 1.0)
    blue = np.clip(value * 0.48 + white * 0.52, 0.0, 1.0)
    rgb = np.stack([red, green, blue], axis=-1)
    return to_image(rgb, value)


# ---------------------------------------------------------------------------------------
# Audio helpers
# ---------------------------------------------------------------------------------------

def load_mono(path: Path) -> np.ndarray:
    decoded = miniaudio.decode_file(
        str(path),
        output_format=miniaudio.SampleFormat.SIGNED16,
        nchannels=1,
        sample_rate=SAMPLE_RATE,
    )
    return np.frombuffer(decoded.samples, dtype=np.int16).astype(np.float32) / 32768.0


def write_wav(path: Path, samples: np.ndarray, peak: float, fade_in: float, fade_out: float) -> None:
    data = samples.astype(np.float32).copy()
    fade_in_n = min(len(data), max(1, int(fade_in * SAMPLE_RATE)))
    fade_out_n = min(len(data), max(1, int(fade_out * SAMPLE_RATE)))
    data[:fade_in_n] *= np.linspace(0.0, 1.0, fade_in_n, dtype=np.float32)
    data[-fade_out_n:] *= np.linspace(1.0, 0.0, fade_out_n, dtype=np.float32)
    max_abs = float(np.max(np.abs(data)))
    if max_abs > 1e-6:
        data *= peak / max_abs
    pcm = (np.clip(data, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(SAMPLE_RATE)
        wav.writeframes(pcm.tobytes())


def build_sfx(src: Path, dst: Path, *, start: float, end: float, peak: float, fade_in: float, fade_out: float) -> None:
    raw = load_mono(src)
    a = max(0, int(start * SAMPLE_RATE))
    b = min(len(raw), int(end * SAMPLE_RATE))
    clip = raw[a:b]
    write_wav(dst, clip, peak, fade_in, fade_out)
    env = np.abs(clip)
    peak_t = float(np.argmax(env)) / SAMPLE_RATE
    print(f"{dst.name}: {len(clip) / SAMPLE_RATE:.2f}s (trim {start:.2f}-{end:.2f}s, peak at {peak_t:.3f}s)")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--wave", default=str(SOURCE_DIR / "an_ying_hong_liu_wave_raw.png"))
    parser.add_argument("--ring", default=str(SOURCE_DIR / "an_ying_hong_liu_ring_raw.png"))
    parser.add_argument("--vfx-dir", default=str(VFX_DIR))
    parser.add_argument("--audio-dir", default=str(AUDIO_DIR))
    parser.add_argument("--skip-images", action="store_true")
    parser.add_argument("--skip-audio", action="store_true")
    args = parser.parse_args()

    vfx_dir = Path(args.vfx_dir)
    audio_dir = Path(args.audio_dir)
    vfx_dir.mkdir(parents=True, exist_ok=True)
    audio_dir.mkdir(parents=True, exist_ok=True)

    if not args.skip_images:
        wave, wave_bloom = derive_art(
            Path(args.wave),
            gamma=0.86,
            pad=14,
            threshold=6,
            max_size=1280,
            bloom_pad=48,
            bloom_blur=18,
            bloom_gain=1.35,
        )
        wave_violet = violet_variant(wave)
        wave_violet_bloom = violet_variant(wave_bloom)
        ring, ring_bloom = derive_art(
            Path(args.ring),
            gamma=0.88,
            pad=16,
            threshold=6,
            max_size=1100,
            bloom_pad=56,
            bloom_blur=22,
            bloom_gain=1.40,
        )
        outputs = (
            ("an_ying_hong_liu_wave.png", wave),
            ("an_ying_hong_liu_wave_bloom.png", wave_bloom),
            ("an_ying_hong_liu_wave_violet.png", wave_violet),
            ("an_ying_hong_liu_wave_violet_bloom.png", wave_violet_bloom),
            ("an_ying_hong_liu_ring.png", ring),
            ("an_ying_hong_liu_ring_bloom.png", ring_bloom),
            ("an_ying_hong_liu_flash.png", make_flash()),
            ("an_ying_hong_liu_heart.png", make_heart()),
            ("an_ying_hong_liu_spark.png", make_spark()),
        )
        for name, im in outputs:
            im.save(vfx_dir / name, optimize=True)
            print(f"{name}: {im.size[0]}x{im.size[1]} {im.mode}")

    if not args.skip_audio:
        # All four Meowa clips are already loud from t=0 and decay quickly; trim the silent tail
        # and keep the transient at t=0 so the hit sounds land on the exact damage frame.
        build_sfx(
            SOURCE_DIR / "an_ying_hong_liu_cast_raw.mp3",
            audio_dir / "an_ying_hong_liu_cast.wav",
            start=0.00,
            end=0.92,
            peak=0.82,
            fade_in=0.004,
            fade_out=0.28,
        )
        build_sfx(
            SOURCE_DIR / "an_ying_hong_liu_slash_raw.mp3",
            audio_dir / "an_ying_hong_liu_slash.wav",
            start=0.00,
            end=0.52,
            peak=0.90,
            fade_in=0.002,
            fade_out=0.18,
        )
        build_sfx(
            SOURCE_DIR / "an_ying_hong_liu_impact_raw.mp3",
            audio_dir / "an_ying_hong_liu_impact.wav",
            start=0.00,
            end=0.54,
            peak=0.88,
            fade_in=0.002,
            fade_out=0.22,
        )
        build_sfx(
            SOURCE_DIR / "an_ying_hong_liu_resonance_raw.mp3",
            audio_dir / "an_ying_hong_liu_resonance.wav",
            start=0.00,
            end=0.72,
            peak=0.84,
            fade_in=0.002,
            fade_out=0.24,
        )


if __name__ == "__main__":
    main()
