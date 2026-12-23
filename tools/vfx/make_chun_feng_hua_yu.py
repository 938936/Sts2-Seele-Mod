"""Build the "春风化雨" VFX textures.

Inputs (tools/vfx/source, excluded from the PCK):
    chun_feng_wind_raw.png   Meowa (image-2.5, 1K 1:1) spring-wind ribbon on pure black

Outputs (Selee/images/scenes/vfx/):
    chun_feng_wind.png         cropped wind ribbon, additive-friendly (black = nothing)
    chun_feng_wind_bloom.png   blurred copy of the same ribbon for the soft halo layer
    chun_feng_drop.png         cyan raindrop (drawn locally, no credits)
    chun_feng_leaf.png         fresh green leaf, stem at bottom centre (drawn locally)
    chun_feng_star.png         four-point cyan sparkle (drawn locally)

The wind ribbon is drawn on pure black with additive blending, so black simply adds nothing
and the RGB channels stay exactly as rendered. Everything else is drawn locally with PIL/numpy.

    python tools/vfx/make_chun_feng_hua_yu.py
"""

from __future__ import annotations

import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SRC_DIR = ROOT / "tools" / "vfx" / "source"
OUT_DIR = ROOT / "Selee" / "images" / "scenes" / "vfx"

SRC = SRC_DIR / "chun_feng_wind_raw.png"


def process_wind() -> None:
    image = Image.open(SRC).convert("RGB")
    rgb = np.asarray(image, dtype=np.float32) / 255.0
    luma = rgb.max(axis=2)
    ys, xs = np.nonzero(luma > 0.04)
    pad = 24
    y0, y1 = max(int(ys.min()) - pad, 0), min(int(ys.max()) + pad + 1, luma.shape[0])
    x0, x1 = max(int(xs.min()) - pad, 0), min(int(xs.max()) + pad + 1, luma.shape[1])
    cropped = rgb[y0:y1, x0:x1]

    # Additive blending: keep the rendered RGB and an opaque alpha; black adds nothing.
    out = np.dstack([cropped, np.ones(cropped.shape[:2], dtype=np.float32)])
    path = OUT_DIR / "chun_feng_wind.png"
    Image.fromarray((np.clip(out, 0.0, 1.0) * 255).astype(np.uint8), "RGBA").save(path, optimize=True)
    print(f"wrote {path.relative_to(ROOT)} ({cropped.shape[1]}x{cropped.shape[0]})")

    # Soft halo: blur the ribbon on black, then lift the dim glow a little.
    bloom_image = Image.fromarray((np.clip(cropped, 0.0, 1.0) * 255).astype(np.uint8), "RGB")
    bloom_image = bloom_image.filter(ImageFilter.GaussianBlur(18.0))
    bloom = np.asarray(bloom_image, dtype=np.float32) / 255.0
    bloom = np.clip(bloom * 1.35, 0.0, 1.0)
    bloom_out = np.dstack([bloom, np.ones(bloom.shape[:2], dtype=np.float32)])
    bloom_path = OUT_DIR / "chun_feng_wind_bloom.png"
    Image.fromarray((np.clip(bloom_out, 0.0, 1.0) * 255).astype(np.uint8), "RGBA").save(bloom_path, optimize=True)
    print(f"wrote {bloom_path.relative_to(ROOT)} ({bloom.shape[1]}x{bloom.shape[0]})")


def _bezier(p0, p1, p2, steps):
    points = []
    for i in range(steps + 1):
        t = i / steps
        x = (1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * p1[0] + t * t * p2[0]
        y = (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * p1[1] + t * t * p2[1]
        points.append((x, y))
    return points


def make_drop() -> None:
    # Draw at 4x then downsample for smooth edges.
    s = 4
    w, h = 64 * s, 80 * s
    mask = Image.new("L", (w, h), 0)
    draw = ImageDraw.Draw(mask)

    cx, tip_y, cy, radius = w / 2, 5 * s, 50 * s, 14 * s
    distance = cy - tip_y
    phi = math.acos(min(radius / distance, 1.0))
    right = (cx + radius * math.sin(phi), cy - radius * math.cos(phi))
    left = (cx - radius * math.sin(phi), cy - radius * math.cos(phi))

    right_flank = _bezier((cx, tip_y), (cx + radius * 0.30, cy - radius * 1.28), right, 40)
    left_flank = _bezier(left, (cx - radius * 0.30, cy - radius * 1.28), (cx, tip_y), 40)
    arc = []
    start, end = phi, 2.0 * math.pi - phi
    for i in range(81):
        a = start + (end - start) * i / 80
        arc.append((cx + radius * math.sin(a), cy - radius * math.cos(a)))
    draw.polygon(right_flank + arc + left_flank, fill=255)
    mask_small = mask.resize((64, 80), Image.LANCZOS)

    # Vertical colour gradient: pale cyan tip -> saturated sky blue bulb.
    yy = np.linspace(0.0, 1.0, 80, dtype=np.float32)[:, None]
    top = np.array([0.82, 0.97, 1.0], dtype=np.float32)
    bottom = np.array([0.18, 0.62, 0.96], dtype=np.float32)
    rgb = top[None, None, :] * (1.0 - yy[..., None]) + bottom[None, None, :] * yy[..., None]
    rgb = np.broadcast_to(rgb, (80, 64, 3)).copy()

    # White highlight on the upper-left of the bulb.
    gy, gx = np.mgrid[0:80, 0:64].astype(np.float32)
    highlight = np.exp(-(((gx - 24.0) / 4.2) ** 2 + ((gy - 46.0) / 7.0) ** 2))
    rgb = np.clip(rgb + highlight[..., None] * 0.75, 0.0, 1.0)

    alpha = np.asarray(mask_small, dtype=np.float32) / 255.0

    # Soft cyan glow around the drop.
    glow = np.asarray(mask_small.filter(ImageFilter.GaussianBlur(4.5)), dtype=np.float32) / 255.0
    glow = np.clip(glow * 0.85, 0.0, 1.0)
    glow_rgb = np.broadcast_to(np.array([0.35, 0.85, 1.0], dtype=np.float32), (80, 64, 3))

    out_a = np.clip(alpha + glow * (1.0 - alpha), 0.0, 1.0)
    out_rgb = (rgb * alpha[..., None] + glow_rgb * (glow * (1.0 - alpha))[..., None]) / np.maximum(out_a, 1e-6)[..., None]
    out = np.dstack([out_rgb, out_a])
    path = OUT_DIR / "chun_feng_drop.png"
    Image.fromarray((np.clip(out, 0.0, 1.0) * 255).astype(np.uint8), "RGBA").save(path, optimize=True)
    print(f"wrote {path.relative_to(ROOT)} (64x80)")


def make_leaf() -> None:
    s = 4
    w, h = 48 * s, 64 * s
    mask = Image.new("L", (w, h), 0)
    draw = ImageDraw.Draw(mask)
    base = (w / 2, 60 * s)
    tip = (w / 2, 4 * s)
    # Leaf body: two mirrored quadratic curves, widest slightly below the middle.
    right = _bezier(base, (w / 2 + 20 * s, 40 * s), tip, 48)
    left = _bezier(tip, (w / 2 - 20 * s, 40 * s), base, 48)
    draw.polygon(right + left, fill=255)
    mask_small = mask.resize((48, 64), Image.LANCZOS)

    yy = np.linspace(0.0, 1.0, 64, dtype=np.float32)[:, None]
    top = np.array([0.68, 0.90, 0.42], dtype=np.float32)
    bottom = np.array([0.20, 0.62, 0.36], dtype=np.float32)
    rgb = top[None, None, :] * (1.0 - yy[..., None]) + bottom[None, None, :] * yy[..., None]
    rgb = np.broadcast_to(rgb, (64, 48, 3)).copy()

    # Central vein + faint side veins.
    gy, gx = np.mgrid[0:64, 0:48].astype(np.float32)
    vein = np.exp(-((gx - 24.0) / 1.05) ** 2) * np.clip((gy - 6.0) / 8.0, 0.0, 1.0) * np.clip((58.0 - gy) / 10.0, 0.0, 1.0)
    rgb = np.clip(rgb + vein[..., None] * 0.35, 0.0, 1.0)

    alpha = np.asarray(mask_small, dtype=np.float32) / 255.0
    # Slight bright rim for a crisp painted edge.
    glow = np.asarray(mask_small.filter(ImageFilter.GaussianBlur(2.0)), dtype=np.float32) / 255.0
    out_a = np.clip(alpha + glow * 0.25 * (1.0 - alpha), 0.0, 1.0)
    out = np.dstack([rgb, out_a])
    path = OUT_DIR / "chun_feng_leaf.png"
    Image.fromarray((np.clip(out, 0.0, 1.0) * 255).astype(np.uint8), "RGBA").save(path, optimize=True)
    print(f"wrote {path.relative_to(ROOT)} (48x64)")


def make_star() -> None:
    size = 64
    gy, gx = np.mgrid[0:size, 0:size].astype(np.float32)
    x = (gx - (size - 1) / 2.0) / 28.0
    y = (gy - (size - 1) / 2.0) / 28.0
    # Four-point sparkle: superellipse with a tiny exponent gives long thin rays.
    d = np.abs(x) ** 0.55 + np.abs(y) ** 0.55
    core = np.clip((1.0 - d) * 5.5, 0.0, 1.0) ** 1.25
    halo = np.exp(-(x * x + y * y) * 6.0) * 0.55
    alpha = np.clip(core + halo * (1.0 - core), 0.0, 1.0)
    inner = np.array([1.0, 1.0, 1.0], dtype=np.float32)
    outer = np.array([0.52, 0.92, 1.0], dtype=np.float32)
    mix = np.clip(core, 0.0, 1.0)[..., None]
    rgb = outer[None, None, :] * (1.0 - mix) + inner[None, None, :] * mix
    out = np.dstack([rgb, alpha])
    path = OUT_DIR / "chun_feng_star.png"
    Image.fromarray((np.clip(out, 0.0, 1.0) * 255).astype(np.uint8), "RGBA").save(path, optimize=True)
    print(f"wrote {path.relative_to(ROOT)} (64x64)")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    process_wind()
    make_drop()
    make_leaf()
    make_star()


if __name__ == "__main__":
    main()
