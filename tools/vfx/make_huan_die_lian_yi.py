"""Build the 「幻蝶涟漪」 VFX textures and copy its sound effects.

Inputs (kept in tools/vfx/source/):
  * Updream/qwen-image-3.0-pro: one translucent ice-blue butterfly on pure black
  * Meowa/image-2.5: one horizontal golden-white energy slash on pure black
  * Meowa/audio sfx-generate: cast whoosh, impact burst and ripple chime (mp3)

Outputs (in Selee/images/scenes/vfx/):
  * huan_die_wing.png        ice-blue phantom butterfly, alpha from luminance (additive)
  * huan_die_wing_bloom.png  blurred halo of the same butterfly (same layout)
  * huan_die_slash.png       golden-white energy slash, alpha from luminance (additive)
  * huan_die_slash_bloom.png blurred halo of the slash (same layout)
  * huan_die_impact.png      radial golden-white / ice-blue impact flash, drawn locally
  * huan_die_spark.png       4-point sparkle for particles and trails, drawn locally

Outputs (in Selee/audio/):
  * huan_die_slash.mp3   wing flutter + golden slash whoosh (cast)
  * huan_die_impact.mp3  crystalline golden-white impact burst (hit frame)
  * huan_die_ripple.mp3  water-drop ripple chime (叠加 draw feedback)

Usage:
  python tools/vfx/make_huan_die_lian_yi.py
"""

from __future__ import annotations

import argparse
import math
import os
import shutil

import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
SOURCE_DIR = os.path.join(HERE, "source")
VFX_DIR = os.path.join(ROOT, "Selee", "images", "scenes", "vfx")
AUDIO_DIR = os.path.join(ROOT, "Selee", "audio")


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
    """Black-background render -> additive RGBA + an aligned bloom copy (same canvas)."""
    origin = Image.open(src).convert("RGB")
    luma = origin.convert("L")

    # Alpha from luminance: pure black becomes transparent, the glow survives additive blending.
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

    # Keep textures at a reasonable power-of-two-ish size for in-game downscaling.
    longest = max(rgba.width, rgba.height)
    if longest > max_size:
        scale = max_size / longest
        rgba = rgba.resize(
            (max(1, int(round(rgba.width * scale))), max(1, int(round(rgba.height * scale)))),
            Image.Resampling.LANCZOS,
        )

    # Pad both layers identically so the core and bloom line up when drawn at the same scale.
    canvas = Image.new("RGBA", (rgba.width + bloom_pad * 2, rgba.height + bloom_pad * 2), (0, 0, 0, 0))
    canvas.paste(rgba, (bloom_pad, bloom_pad))

    blurred = canvas.filter(ImageFilter.GaussianBlur(radius=bloom_blur))
    bloom_rgb = Image.eval(blurred.convert("RGB"), lambda v: min(255, int(v * bloom_gain)))
    bloom = Image.merge("RGBA", (*bloom_rgb.split(), blurred.getchannel("A")))
    return canvas, bloom


def make_impact(size: int = 640) -> Image.Image:
    """Radial impact flash: warm white-gold core, golden lobes and an ice-blue outer fringe."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx = cy = (size - 1) * 0.5
    dx = (xx - cx) / cx
    dy = (yy - cy) / cy
    radius = np.sqrt(dx * dx + dy * dy)
    angle = np.arctan2(dy, dx)

    glow = np.exp(-((radius / 0.32) ** 2))
    core = np.exp(-((radius / 0.105) ** 2))
    halo = np.exp(-((radius / 0.62) ** 2))

    # Uneven angular lobes so the flash does not look like a mirrored star.
    spikes = np.zeros_like(radius)
    lengths = (0.98, 0.64, 0.88, 0.60, 0.94, 0.62, 0.84, 0.58, 0.76, 0.56)
    widths = (0.050, 0.030, 0.042, 0.026, 0.046, 0.028, 0.038, 0.024, 0.034, 0.022)
    for i, (length, width) in enumerate(zip(lengths, widths)):
        centre = -math.pi * 0.5 + i * (2 * math.pi / len(lengths)) + 0.10
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        lobe = np.exp(-((delta / width) ** 2)) * np.exp(-radius / (length * 0.40))
        spikes = np.maximum(spikes, lobe)

    # Thin horizontal rays echo the golden slash that just landed.
    rays = np.zeros_like(radius)
    for centre in (0.0, math.pi):
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        rays = np.maximum(rays, np.exp(-((delta / 0.022) ** 2)) * np.exp(-radius / 0.58))

    value = np.clip(glow * 0.88 + core * 0.95 + spikes * 0.86 + rays * 0.50, 0.0, 1.0)
    value *= np.clip(1.0 - radius ** 6, 0.0, 1.0)

    white = np.clip(value ** 2.0, 0.0, 1.0)
    cool = np.clip(halo * 0.55 + spikes * 0.25, 0.0, 1.0) * np.clip(radius * 2.2, 0.0, 1.0)

    # White-hot centre -> warm gold body -> ice-blue outer fringe.
    red = np.clip(value * 1.00 + white * 0.10 + cool * 0.34, 0.0, 1.0)
    green = np.clip(value * 0.84 + white * 0.26 + cool * 0.68, 0.0, 1.0)
    blue = np.clip(value * 0.56 + white * 0.56 + cool * 1.00, 0.0, 1.0)
    rgb = np.stack([red, green, blue], axis=-1)
    alpha = np.clip(value * 0.92 + cool * 0.32, 0.0, 1.0)
    rgba = np.concatenate([rgb, alpha[..., None]], axis=-1)
    image = Image.fromarray((np.clip(rgba, 0.0, 1.0) * 255).astype(np.uint8), mode="RGBA")

    bbox = image.getchannel("A").point(lambda a: 255 if a > 4 else 0).getbbox()
    if bbox is not None:
        image = image.crop(bbox)
    return image


def make_spark(size: int = 96) -> Image.Image:
    """Small four-point star sparkle (white core, ice-blue fringe) for particles."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx = cy = (size - 1) * 0.5
    dx = (xx - cx) / cx
    dy = (yy - cy) / cy
    radius = np.sqrt(dx * dx + dy * dy)
    angle = np.arctan2(dy, dx)

    core = np.exp(-((radius / 0.20) ** 2))
    glow = np.exp(-((radius / 0.52) ** 2)) * 0.45
    # Four long rays + four short diagonal rays.
    rays = np.zeros_like(radius)
    for i in range(4):
        centre = i * math.pi * 0.5
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        rays = np.maximum(rays, np.exp(-((delta / 0.075) ** 2)) * np.exp(-radius / 0.55))
    for i in range(4):
        centre = i * math.pi * 0.5 + math.pi * 0.25
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        rays = np.maximum(rays, np.exp(-((delta / 0.10) ** 2)) * np.exp(-radius / 0.30) * 0.55)

    value = np.clip(core + glow + rays * 0.9, 0.0, 1.0) * np.clip(1.0 - radius ** 5, 0.0, 1.0)
    red = np.clip(value * 0.86 + value ** 3 * 0.14, 0.0, 1.0)
    green = np.clip(value * 0.96 + value ** 3 * 0.04, 0.0, 1.0)
    blue = np.clip(value * 1.00, 0.0, 1.0)
    rgb = np.stack([red, green, blue], axis=-1)
    rgba = np.concatenate([rgb, value[..., None]], axis=-1)
    return Image.fromarray((np.clip(rgba, 0.0, 1.0) * 255).astype(np.uint8), mode="RGBA")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--wing", default=os.path.join(SOURCE_DIR, "huan_die_wing_raw.png"))
    parser.add_argument("--slash", default=os.path.join(SOURCE_DIR, "huan_die_slash_raw.png"))
    parser.add_argument("--sfx-slash", default=os.path.join(SOURCE_DIR, "huan_die_slash_raw.mp3"))
    parser.add_argument("--sfx-impact", default=os.path.join(SOURCE_DIR, "huan_die_impact_raw.mp3"))
    parser.add_argument("--sfx-ripple", default=os.path.join(SOURCE_DIR, "huan_die_ripple_raw.mp3"))
    parser.add_argument("--vfx-dir", default=VFX_DIR)
    parser.add_argument("--audio-dir", default=AUDIO_DIR)
    parser.add_argument("--skip-images", action="store_true")
    parser.add_argument("--skip-audio", action="store_true")
    args = parser.parse_args()

    os.makedirs(args.vfx_dir, exist_ok=True)
    os.makedirs(args.audio_dir, exist_ok=True)

    if not args.skip_images:
        wing, wing_bloom = derive(
            args.wing,
            gamma=0.82,
            pad=14,
            threshold=6,
            max_size=1024,
            bloom_pad=56,
            bloom_blur=20,
            bloom_gain=1.45,
        )
        slash, slash_bloom = derive(
            args.slash,
            gamma=0.80,
            pad=10,
            threshold=6,
            max_size=1024,
            bloom_pad=40,
            bloom_blur=14,
            bloom_gain=1.35,
        )
        impact = make_impact()
        spark = make_spark()

        outputs = (
            ("huan_die_wing.png", wing),
            ("huan_die_wing_bloom.png", wing_bloom),
            ("huan_die_slash.png", slash),
            ("huan_die_slash_bloom.png", slash_bloom),
            ("huan_die_impact.png", impact),
            ("huan_die_spark.png", spark),
        )
        for name, im in outputs:
            im.save(os.path.join(args.vfx_dir, name), optimize=True)
            print(f"{name}: {im.size[0]}x{im.size[1]} {im.mode}")

    if not args.skip_audio:
        shutil.copyfile(args.sfx_slash, os.path.join(args.audio_dir, "huan_die_slash.mp3"))
        shutil.copyfile(args.sfx_impact, os.path.join(args.audio_dir, "huan_die_impact.mp3"))
        shutil.copyfile(args.sfx_ripple, os.path.join(args.audio_dir, "huan_die_ripple.mp3"))
        print("huan_die_slash.mp3 / huan_die_impact.mp3 / huan_die_ripple.mp3 copied")


if __name__ == "__main__":
    main()
