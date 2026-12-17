"""Build the "天坠的星辉" VFX textures and copy its SFX.

Everything here is drawn locally with numpy/PIL (no AI credits):
  * tian_zhui_de_xing_hui_meteor.png  red meteor: white-hot head at the exact canvas centre,
                                      flame tail trailing to the upper-left (the fall direction)
  * tian_zhui_de_xing_hui_impact.png  red-orange radial impact flash

The sprite rotates/positions the meteor head on the node origin, so the meteor texture must keep
its head at the canvas centre (do NOT auto-crop it).

Outputs (in Selee/images/scenes/vfx/):
  * tian_zhui_de_xing_hui_meteor.png
  * tian_zhui_de_xing_hui_impact.png

Outputs (in Selee/audio/):
  * tian_zhui_de_xing_hui.wav   user-provided sound, copied verbatim

Usage:
  python tools/vfx/make_tian_zhui_de_xing_hui.py --audio "<wav>"
"""

from __future__ import annotations

import argparse
import math
import os
import shutil
import tempfile

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
VFX_DIR = os.path.normpath(os.path.join(HERE, "..", "..", "Selee", "images", "scenes", "vfx"))
AUDIO_DIR = os.path.normpath(os.path.join(HERE, "..", "..", "Selee", "audio"))


def smoothstep(edge0: float, edge1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def make_meteor(size: int = 512) -> Image.Image:
    """Red meteor with its head at the exact canvas centre and a flame tail to the upper-left."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx = cy = (size - 1) * 0.5
    dx = xx - cx
    dy = yy - cy

    # Tail direction: upper-left (-1, -1) normalised. `along` is the distance back along the tail.
    inv = 1.0 / math.sqrt(2.0)
    ux, uy = -inv, -inv
    along = dx * ux + dy * uy
    perp = np.abs(dx * uy - dy * ux)
    dist = np.sqrt(dx * dx + dy * dy)

    # Star head: tight white-hot core + red-orange halo.
    core = np.exp(-((dist / 15.0) ** 2))
    inner = np.exp(-((dist / 30.0) ** 2))
    halo = np.exp(-((dist / 62.0) ** 2))
    outer = np.exp(-((dist / 105.0) ** 2))

    # Flame tail: only behind the head (along > 0), tapering and cooling with distance.
    behind = np.clip(along, 0.0, None)
    # Gentle wobble so the tail is not a perfect straight cone.
    wobble = 4.5 * np.sin(behind * 0.045) * (behind / 220.0)
    p = np.abs(perp - wobble)
    width = 7.0 + 30.0 * (1.0 - np.exp(-behind / 75.0))
    end_fade = 1.0 - smoothstep(150.0, 300.0, behind)
    tail = np.exp(-behind / 105.0) * np.exp(-((p / width) ** 2) * 1.15) * end_fade
    tail *= (along > 0.0)

    # Bright inner filament of the tail.
    tail_core = np.exp(-behind / 70.0) * np.exp(-((p / (width * 0.30)) ** 2)) * end_fade
    tail_core *= (along > 0.0)

    # A few hot embers trailing off to the upper-left.
    embers = np.zeros_like(dist)
    rng = np.random.default_rng(20261216)
    for _ in range(18):
        a = rng.uniform(18.0, 290.0)
        lateral = rng.uniform(-26.0, 26.0) * (0.3 + a / 260.0)
        ex = cx + ux * a - uy * lateral
        ey = cy + uy * a + ux * lateral
        r = rng.uniform(1.4, 3.2)
        strength = rng.uniform(0.35, 0.8) * (1.0 - a / 320.0)
        d2 = (xx - ex) ** 2 + (yy - ey) ** 2
        embers += strength * np.exp(-d2 / (r * r))

    value = np.clip(
        halo * 0.62 + outer * 0.30 + inner * 0.75 + core * 1.25 + tail * 0.72 + tail_core * 0.95 + embers * 0.9,
        0.0,
        1.0,
    )
    # Soft circular window so nothing ever clips on the square border.
    value *= np.clip(1.0 - (dist / (size * 0.52)) ** 8, 0.0, 1.0)

    white = np.clip(core * 1.1 + inner * 0.35 + tail_core * 0.25, 0.0, 1.0)
    red = np.clip(value * 1.0 + white * 0.25, 0.0, 1.0)
    green = np.clip(value * 0.16 + tail_core * 0.22 + white * 0.78, 0.0, 1.0)
    blue = np.clip(value * 0.10 + tail_core * 0.10 + white * 0.58, 0.0, 1.0)
    alpha = np.clip(value * 1.15, 0.0, 1.0)

    rgba = np.stack([red, green, blue, alpha], axis=-1)
    return Image.fromarray((np.clip(rgba, 0.0, 1.0) * 255).astype(np.uint8), mode="RGBA")


def make_impact(size: int = 640) -> Image.Image:
    """Radial red-orange impact flash with sharp uneven spikes, drawn locally."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx = cy = (size - 1) * 0.5
    dx = (xx - cx) / cx
    dy = (yy - cy) / cy
    radius = np.sqrt(dx * dx + dy * dy)
    angle = np.arctan2(dy, dx)

    glow = np.exp(-((radius / 0.34) ** 2))
    core = np.exp(-((radius / 0.12) ** 2))

    spikes = np.zeros_like(radius)
    lengths = (0.98, 0.70, 0.88, 0.62, 0.92, 0.66, 0.82, 0.58)
    widths = (0.058, 0.034, 0.048, 0.03, 0.052, 0.032, 0.042, 0.028)
    for i, (length, width) in enumerate(zip(lengths, widths)):
        centre = -math.pi * 0.5 + i * (2 * math.pi / len(lengths)) + 0.21
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        lobe = np.exp(-((delta / width) ** 2)) * np.exp(-radius / (length * 0.42))
        spikes = np.maximum(spikes, lobe)

    value = np.clip(glow * 0.9 + core * 0.95 + spikes * 0.85, 0.0, 1.0)
    value *= np.clip(1.0 - radius ** 6, 0.0, 1.0)

    white = np.clip(value ** 1.8, 0.0, 1.0)
    red = np.clip(value * 0.95 + white * 0.35, 0.0, 1.0)
    green = np.clip(value * 0.26 + white * 0.62, 0.0, 1.0)
    blue = np.clip(value * 0.14 + white * 0.45, 0.0, 1.0)

    rgba = np.stack([red, green, blue, value], axis=-1)
    image = Image.fromarray((np.clip(rgba, 0.0, 1.0) * 255).astype(np.uint8), mode="RGBA")

    bbox = image.getchannel("A").point(lambda a: 255 if a > 4 else 0).getbbox()
    if bbox is not None:
        image = image.crop(bbox)
    return image


def main() -> None:
    tmp = tempfile.gettempdir()
    parser = argparse.ArgumentParser()
    parser.add_argument("--audio", default=os.path.join(tmp, "selee_sfx", "tian_zhui_de_xing_hui.wav"))
    parser.add_argument("--vfx-dir", default=VFX_DIR)
    parser.add_argument("--audio-dir", default=AUDIO_DIR)
    parser.add_argument("--skip-images", action="store_true")
    parser.add_argument("--skip-audio", action="store_true")
    args = parser.parse_args()

    os.makedirs(args.vfx_dir, exist_ok=True)
    os.makedirs(args.audio_dir, exist_ok=True)

    if not args.skip_images:
        meteor = make_meteor()
        impact = make_impact()
        meteor.save(os.path.join(args.vfx_dir, "tian_zhui_de_xing_hui_meteor.png"), optimize=True)
        impact.save(os.path.join(args.vfx_dir, "tian_zhui_de_xing_hui_impact.png"), optimize=True)
        for name, im in (
            ("tian_zhui_de_xing_hui_meteor.png", meteor),
            ("tian_zhui_de_xing_hui_impact.png", impact),
        ):
            print(f"{name}: {im.size[0]}x{im.size[1]} {im.mode}")

    if not args.skip_audio:
        shutil.copyfile(args.audio, os.path.join(args.audio_dir, "tian_zhui_de_xing_hui.wav"))
        print("tian_zhui_de_xing_hui.wav copied")


if __name__ == "__main__":
    main()
