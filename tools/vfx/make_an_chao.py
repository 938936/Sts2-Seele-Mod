"""Build the 「暗潮」 VFX textures and copy its sound effects.

The card art (Selee/images/card_portraits/an_chao.png) already shows four crimson spinning
energy rings; the bottom-right one is complete and has no long diagonal spike, so the projectile
texture is extracted directly from the card art (zero image-generation credits). Both layers keep
a pure black background and are drawn with additive blending, so only the glow is added to the
scene. The impact flash is drawn locally with numpy.

Inputs (raw audio kept in tools/vfx/source/):
  * Meowa/audio sfx-generate: an_chao_launch_raw.mp3 and an_chao_hit_raw.mp3

Outputs (in Selee/images/scenes/vfx/):
  * an_chao_orb.png         spinning crimson ring orb (880x880, black background, additive)
  * an_chao_orb_bloom.png   blurred halo of the same orb (same 880x880 layout)
  * an_chao_impact.png      radial crimson impact flash (512x512, black background, additive)

Outputs (in Selee/audio/):
  * an_chao_launch.mp3      launch / ricochet whoosh
  * an_chao_hit.mp3         bounce impact

Usage:
  python tools/vfx/make_an_chao.py --launch "<launch mp3>" --hit "<hit mp3>"
"""

from __future__ import annotations

import argparse
import math
import os
import shutil

import numpy as np
from PIL import Image, ImageEnhance, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
VFX_DIR = os.path.join(ROOT, "Selee", "images", "scenes", "vfx")
AUDIO_DIR = os.path.join(ROOT, "Selee", "audio")
CARD_ART = os.path.join(ROOT, "Selee", "images", "card_portraits", "an_chao.png")

# Bottom-right orb of the card art: a 720x720 square centred on the glowing core.
ORB_CROP = (1206, 946, 1926, 1666)
ORB_PAD = 80
ORB_SIZE = 880


def make_orb() -> tuple[Image.Image, Image.Image]:
    """Extract the bottom-right orb and derive a same-layout blurred bloom layer."""
    art = Image.open(CARD_ART).convert("RGB")
    orb = art.crop(ORB_CROP)

    core = Image.new("RGB", (ORB_SIZE, ORB_SIZE), (0, 0, 0))
    core.paste(orb, (ORB_PAD, ORB_PAD))

    # Blur the whole padded canvas so the halo never clips at the edge; the extra padding is part
    # of both textures, so the two sprites line up when drawn at the same scale.
    bloom = core.filter(ImageFilter.GaussianBlur(radius=22))
    bloom = ImageEnhance.Brightness(bloom).enhance(1.55)
    bloom = ImageEnhance.Color(bloom).enhance(1.15)
    return core, bloom


def make_impact(size: int = 512) -> Image.Image:
    """Radial crimson impact flash: hot white core, red-orange fringe and uneven spikes."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx = cy = (size - 1) * 0.5
    dx = (xx - cx) / cx
    dy = (yy - cy) / cy
    radius = np.sqrt(dx * dx + dy * dy)
    angle = np.arctan2(dy, dx)

    glow = np.exp(-((radius / 0.30) ** 2))
    core = np.exp(-((radius / 0.105) ** 2))

    # Narrow angular lobes, unevenly long so the flash does not look like a mirrored star.
    spikes = np.zeros_like(radius)
    lengths = (0.98, 0.66, 0.86, 0.60, 0.94, 0.64, 0.82, 0.56, 0.74, 0.52)
    widths = (0.050, 0.030, 0.040, 0.026, 0.045, 0.028, 0.038, 0.024, 0.032, 0.022)
    for i, (length, width) in enumerate(zip(lengths, widths)):
        centre = -math.pi * 0.5 + i * (2 * math.pi / len(lengths)) + 0.10
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        lobe = np.exp(-((delta / width) ** 2)) * np.exp(-radius / (length * 0.40))
        spikes = np.maximum(spikes, lobe)

    # Faint thin cross rays to echo the diagonal streak in the card art.
    rays = np.zeros_like(radius)
    for centre in (math.radians(-38.0), math.radians(142.0)):
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        rays = np.maximum(rays, np.exp(-((delta / 0.018) ** 2)) * np.exp(-radius / 0.52))

    value = np.clip(glow * 0.85 + core * 0.95 + spikes * 0.88 + rays * 0.55, 0.0, 1.0)
    value *= np.clip(1.0 - radius ** 6, 0.0, 1.0)
    white = np.clip(value ** 2.0, 0.0, 1.0)

    # Crimson body -> orange-red fringe -> white-hot centre.
    red = np.clip(value * 1.0 + white * 0.15, 0.0, 1.0)
    green = np.clip(value * 0.36 + white * 0.60, 0.0, 1.0)
    blue = np.clip(value * 0.24 + white * 0.55, 0.0, 1.0)
    rgb = np.stack([red, green, blue], axis=-1)
    image = Image.fromarray((np.clip(rgb, 0.0, 1.0) * 255).astype(np.uint8), mode="RGB")

    # Crop to the visible glow with a little breathing room, keeping the centre in the middle.
    luma = image.convert("L")
    bbox = luma.point(lambda v: 255 if v > 4 else 0).getbbox()
    if bbox is not None:
        half = max(cx - bbox[0], bbox[2] - cx, cy - bbox[1], bbox[3] - cy) + 6
        half = min(half, size * 0.5)
        box = (
            int(round(cx - half)),
            int(round(cy - half)),
            int(round(cx + half)),
            int(round(cy + half)),
        )
        image = image.crop(box)
    return image


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument(
        "--launch",
        default=os.path.join(HERE, "source", "an_chao_launch_raw.mp3"),
    )
    parser.add_argument(
        "--hit",
        default=os.path.join(HERE, "source", "an_chao_hit_raw.mp3"),
    )
    parser.add_argument("--vfx-dir", default=VFX_DIR)
    parser.add_argument("--audio-dir", default=AUDIO_DIR)
    parser.add_argument("--skip-images", action="store_true")
    parser.add_argument("--skip-audio", action="store_true")
    args = parser.parse_args()

    os.makedirs(args.vfx_dir, exist_ok=True)
    os.makedirs(args.audio_dir, exist_ok=True)

    if not args.skip_images:
        orb, bloom = make_orb()
        orb.save(os.path.join(args.vfx_dir, "an_chao_orb.png"), optimize=True)
        bloom.save(os.path.join(args.vfx_dir, "an_chao_orb_bloom.png"), optimize=True)
        impact = make_impact()
        impact.save(os.path.join(args.vfx_dir, "an_chao_impact.png"), optimize=True)

        for name, im in (
            ("an_chao_orb.png", orb),
            ("an_chao_orb_bloom.png", bloom),
            ("an_chao_impact.png", impact),
        ):
            print(f"{name}: {im.size[0]}x{im.size[1]} {im.mode}")

    if not args.skip_audio:
        shutil.copyfile(args.launch, os.path.join(args.audio_dir, "an_chao_launch.mp3"))
        shutil.copyfile(args.hit, os.path.join(args.audio_dir, "an_chao_hit.mp3"))
        print("an_chao_launch.mp3 / an_chao_hit.mp3 copied")


if __name__ == "__main__":
    main()
