"""Build the "跨过黑夜的晨曦" VFX textures for the scythe slash.

Inputs (not committed):
  * Updream/qwen-image-3.0-pro: a translucent blue energy scythe phantom on pure black
  * Meowa/audio sfx-generate: the metallic slash swing and the heavy hit impact (mp3)

Outputs (in Selee/images/scenes/vfx/):
  * kua_guo_hei_ye_scythe.png        scythe phantom, alpha from luminance (additive)
  * kua_guo_hei_ye_scythe_bloom.png  blurred halo of the scythe (same layout)
  * kua_guo_hei_ye_impact.png        radial impact flash, drawn locally (no credits)

The semicircular blade-light trail is not a texture: it is drawn at runtime as a tapered ring band
along the circle the blade cuts (see KuaGuoHeiYeSlashVfx).

Outputs (in Selee/audio/):
  * kua_guo_hei_ye_slash.mp3     bright metallic swing, played during the slash
  * kua_guo_hei_ye_impact.mp3    heavy slam, played on the hit frame

Usage:
  python tools/vfx/make_kua_guo_hei_ye.py --scythe "<scythe png>" \
      --slash "<slash mp3>" --impact "<impact mp3>"
"""

from __future__ import annotations

import argparse
import math
import os
import shutil
import tempfile

import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
VFX_DIR = os.path.normpath(os.path.join(HERE, "..", "..", "Selee", "images", "scenes", "vfx"))
AUDIO_DIR = os.path.normpath(os.path.join(HERE, "..", "..", "Selee", "audio"))


def derive(
    src: str,
    gamma: float,
    pad: int,
    threshold: int,
    bloom_pad: int,
    bloom_blur: int,
) -> tuple[Image.Image, Image.Image]:
    """Black-background render -> additive RGBA + an aligned bloom copy."""
    origin = Image.open(src).convert("RGB")
    luma = origin.convert("L")

    # Alpha from luminance: the pure black background becomes transparent while the glow survives
    # additive blending. The gamma is kept gentle so the halo does not vanish.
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

    canvas = Image.new("RGBA", (rgba.width + bloom_pad * 2, rgba.height + bloom_pad * 2), (0, 0, 0, 0))
    canvas.paste(rgba, (bloom_pad, bloom_pad))
    blurred = canvas.filter(ImageFilter.GaussianBlur(radius=bloom_blur))
    bloom_rgb = Image.eval(blurred.convert("RGB"), lambda v: min(255, int(v * 1.25)))
    bloom = Image.merge("RGBA", (*bloom_rgb.split(), blurred.getchannel("A")))

    return rgba, bloom


def make_impact(size: int = 640) -> Image.Image:
    """Radial white-blue impact flash with a handful of sharp spikes, drawn locally."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx = cy = (size - 1) * 0.5
    dx = (xx - cx) / cx
    dy = (yy - cy) / cy
    radius = np.sqrt(dx * dx + dy * dy)
    angle = np.arctan2(dy, dx)

    # Soft core.
    glow = np.exp(-((radius / 0.34) ** 2))
    # Slightly tighter hot centre.
    core = np.exp(-((radius / 0.12) ** 2))

    # Spikes: narrow angular lobes that fade out quickly along the radius, unevenly long so the
    # flash does not look like a mirrored star.
    spikes = np.zeros_like(radius)
    lengths = (0.96, 0.72, 0.86, 0.6, 0.9, 0.66, 0.8, 0.58)
    widths = (0.055, 0.032, 0.045, 0.028, 0.05, 0.03, 0.04, 0.026)
    for i, (length, width) in enumerate(zip(lengths, widths)):
        centre = -math.pi * 0.5 + i * (2 * math.pi / len(lengths)) + 0.12
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        lobe = np.exp(-((delta / width) ** 2)) * np.exp(-radius / (length * 0.42))
        spikes = np.maximum(spikes, lobe)

    value = np.clip(glow * 0.95 + core * 0.9 + spikes * 0.85, 0.0, 1.0)
    value *= np.clip(1.0 - radius ** 6, 0.0, 1.0)

    # White hot centre bleeding into a cyan-blue fringe.
    white = np.clip(value ** 1.6, 0.0, 1.0)
    red = value * 0.72 + white * 0.28
    green = value * 0.9 + white * 0.1
    blue = np.clip(value * 1.0 + white * 0.35, 0.0, 1.0)

    rgb = np.stack([red, green, blue], axis=-1)
    rgba = np.concatenate([rgb, value[..., None]], axis=-1)
    image = Image.fromarray((np.clip(rgba, 0.0, 1.0) * 255).astype(np.uint8), mode="RGBA")

    bbox = image.getchannel("A").point(lambda a: 255 if a > 4 else 0).getbbox()
    if bbox is not None:
        image = image.crop(bbox)
    return image


def main() -> None:
    tmp = tempfile.gettempdir()
    parser = argparse.ArgumentParser()
    parser.add_argument("--scythe", default=os.path.join(tmp, "selee_vfx", "kghy_scythe_src.png"))
    parser.add_argument("--slash", default=os.path.join(tmp, "selee_sfx", "kghy_slash.mp3"))
    parser.add_argument("--impact", default=os.path.join(tmp, "selee_sfx", "kghy_impact.mp3"))
    parser.add_argument("--vfx-dir", default=VFX_DIR)
    parser.add_argument("--audio-dir", default=AUDIO_DIR)
    parser.add_argument("--skip-images", action="store_true")
    parser.add_argument("--skip-audio", action="store_true")
    args = parser.parse_args()

    os.makedirs(args.vfx_dir, exist_ok=True)
    os.makedirs(args.audio_dir, exist_ok=True)

    if not args.skip_images:
        scythe, scythe_bloom = derive(
            args.scythe, gamma=0.78, pad=10, threshold=6, bloom_pad=70, bloom_blur=18
        )
        scythe.save(os.path.join(args.vfx_dir, "kua_guo_hei_ye_scythe.png"), optimize=True)
        scythe_bloom.save(os.path.join(args.vfx_dir, "kua_guo_hei_ye_scythe_bloom.png"), optimize=True)

        impact = make_impact()
        impact.save(os.path.join(args.vfx_dir, "kua_guo_hei_ye_impact.png"), optimize=True)

        for name, im in (
            ("kua_guo_hei_ye_scythe.png", scythe),
            ("kua_guo_hei_ye_scythe_bloom.png", scythe_bloom),
            ("kua_guo_hei_ye_impact.png", impact),
        ):
            print(f"{name}: {im.size[0]}x{im.size[1]} {im.mode}")

    if not args.skip_audio:
        shutil.copyfile(args.slash, os.path.join(args.audio_dir, "kua_guo_hei_ye_slash.mp3"))
        shutil.copyfile(args.impact, os.path.join(args.audio_dir, "kua_guo_hei_ye_impact.mp3"))
        print("kua_guo_hei_ye_slash.mp3 / kua_guo_hei_ye_impact.mp3 copied")


if __name__ == "__main__":
    main()
