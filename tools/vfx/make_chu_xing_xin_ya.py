"""Build the "初醒新芽" VFX textures.

Inputs (tools/vfx/source, excluded from the PCK):
    chu_xing_xin_ya_ribbon_raw.png   Updream (qwen-image-3.0-pro, 3:4 1K) blue-violet
                                     ribbon column with a warm golden-white core on pure black

Outputs (Selee/images/scenes/vfx/):
    chu_xing_xin_ya_ribbon.png         additive ribbon column, same canvas as its bloom
    chu_xing_xin_ya_ribbon_bloom.png   blurred, widened halo layer aligned with the ribbon
    chu_xing_xin_ya_blossom.png        small five-petal blue-white ground blossom (PIL/numpy)

Both ribbon textures keep the same dimensions and the artwork sits at the same pixel
position, so the VFX node can stack them with one scale and one pivot.  The set is drawn
additively, so the pure black background simply adds nothing.

    python tools/vfx/make_chu_xing_xin_ya.py
"""

from __future__ import annotations

import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SRC_DIR = ROOT / "tools" / "vfx" / "source"
OUT_DIR = ROOT / "Selee" / "images" / "scenes" / "vfx"

RIBBON_SRC = SRC_DIR / "chu_xing_xin_ya_ribbon_raw.png"


def to_image(rgb: np.ndarray, alpha: np.ndarray) -> Image.Image:
    return Image.fromarray(
        np.dstack([np.clip(rgb, 0.0, 1.0), np.clip(alpha, 0.0, 1.0)]).__mul__(255).astype(np.uint8),
        "RGBA",
    )


def crop_to_content(rgb: np.ndarray, alpha: np.ndarray, threshold: float, pad: int) -> tuple[np.ndarray, np.ndarray]:
    ys, xs = np.nonzero(alpha > threshold)
    y0, y1 = max(int(ys.min()) - pad, 0), min(int(ys.max()) + pad + 1, alpha.shape[0])
    x0, x1 = max(int(xs.min()) - pad, 0), min(int(xs.max()) + pad + 1, alpha.shape[1])
    return rgb[y0:y1, x0:x1], alpha[y0:y1, x0:x1]


def process_ribbon() -> None:
    image = Image.open(RIBBON_SRC).convert("RGB")
    rgb = np.asarray(image, dtype=np.float32) / 255.0

    luma = rgb.max(axis=2)
    alpha = np.clip(luma * 1.06, 0.0, 1.0) ** 0.90

    # A generous transparent border on the body texture as well, so body and bloom share
    # the exact same canvas and pixel layout.
    pad = 64
    rgb, alpha = crop_to_content(rgb, alpha, threshold=0.025, pad=pad)

    body_path = OUT_DIR / "chu_xing_xin_ya_ribbon.png"
    to_image(rgb, alpha).save(body_path, optimize=True)
    print(f"wrote {body_path.relative_to(ROOT)} ({alpha.shape[1]}x{alpha.shape[0]})")

    # Wide soft halo of the very same art.  The padding is already part of the crop, so
    # blurring in place keeps the glow centred on the ribbon instead of shifting it.
    alpha_img = Image.fromarray((alpha * 255).astype(np.uint8), "L").filter(ImageFilter.GaussianBlur(20.0))
    rgb_img = Image.fromarray((rgb * 255).astype(np.uint8), "RGB").filter(ImageFilter.GaussianBlur(26.0))

    bloom_alpha = np.asarray(alpha_img, dtype=np.float32) / 255.0
    bloom_alpha = np.clip(bloom_alpha * 1.75, 0.0, 1.0) ** 0.92
    bloom_rgb = np.asarray(rgb_img, dtype=np.float32) / 255.0
    # Lift the halo slightly toward lavender-blue so it reads around the dark night scene.
    tint = np.array([0.78, 0.84, 1.0], dtype=np.float32)
    bloom_rgb = np.clip(bloom_rgb * 0.75 + tint * 0.25, 0.0, 1.0)

    bloom_path = OUT_DIR / "chu_xing_xin_ya_ribbon_bloom.png"
    to_image(bloom_rgb, bloom_alpha).save(bloom_path, optimize=True)
    print(f"wrote {bloom_path.relative_to(ROOT)} ({bloom_alpha.shape[1]}x{bloom_alpha.shape[0]})")


def smoothstep(edge0: float, edge1: float, value: np.ndarray) -> np.ndarray:
    t = np.clip((value - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def draw_blossom(out: Path, size: int = 128, samples: int = 4) -> None:
    """Five-petal icy-blue ground blossom with a small warm golden heart."""
    width = size * samples
    ys, xs = np.mgrid[0:width, 0:width].astype(np.float32)
    cx = cy = (width - 1) / 2.0
    x = (xs - cx) / (width * 0.5)
    y = (ys - cy) / (width * 0.5)

    alpha = np.zeros((width, width), dtype=np.float32)
    rgb = np.zeros((width, width, 3), dtype=np.float32)

    for i in range(5):
        angle = -math.pi / 2.0 + i * math.tau / 5.0
        c, s = math.cos(angle), math.sin(angle)
        along = x * c + y * s
        across = -x * s + y * c

        # Elliptical petal radiating from the centre; outer end is a little broader.
        u = (along - 0.47) / 0.44
        v = across / (0.255 * (1.0 - 0.16 * np.clip(u, -1.0, 1.0)))
        r = np.sqrt(u * u + v * v)
        petal_alpha = 1.0 - smoothstep(0.80, 1.0, r)
        if i % 2 == 1:
            petal_alpha *= 0.92

        centre_weight = np.clip(1.0 - r, 0.0, 1.0) ** 1.4
        base = np.array([0.50, 0.68, 1.00], dtype=np.float32)
        edge = np.array([0.76, 0.88, 1.00], dtype=np.float32)
        bright = np.array([0.96, 0.985, 1.00], dtype=np.float32)
        petal_rgb = base * (1.0 - centre_weight[..., None]) + bright * centre_weight[..., None]
        petal_rgb = petal_rgb * 0.72 + edge * 0.28
        # A fine pale vein up the middle of each petal.
        vein = np.exp(-((across / 0.022) ** 2)) * np.clip(1.0 - np.abs(along - 0.48) / 0.36, 0.0, 1.0)
        petal_rgb = np.clip(petal_rgb + vein[..., None] * 0.16, 0.0, 1.0)

        replace = petal_alpha > alpha
        rgb[replace] = petal_rgb[replace]
        alpha = np.maximum(alpha, petal_alpha)

    # Warm golden heart over the petal bases.
    dist = np.sqrt(x * x + y * y)
    glow = np.clip(1.0 - dist / 0.24, 0.0, 1.0) ** 2.2
    core = np.clip(1.0 - dist / 0.085, 0.0, 1.0) ** 1.2
    heart_rgb = np.array([1.00, 0.83, 0.42], dtype=np.float32)
    heart_core = np.array([1.00, 0.97, 0.82], dtype=np.float32)
    heart_alpha = np.clip(glow * 0.85 + core, 0.0, 1.0)
    heart_colour = heart_rgb * (1.0 - core[..., None]) + heart_core * core[..., None]

    out_rgb = rgb * (1.0 - heart_alpha[..., None]) + heart_colour * heart_alpha[..., None]
    out_alpha = np.clip(alpha + heart_alpha * (1.0 - alpha), 0.0, 1.0)

    image = to_image(out_rgb, out_alpha).resize((size, size), Image.LANCZOS)
    image.save(out, optimize=True)
    print(f"wrote {out.relative_to(ROOT)} ({size}x{size})")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    if not RIBBON_SRC.exists():
        raise SystemExit(f"missing source render: {RIBBON_SRC}")
    process_ribbon()
    draw_blossom(OUT_DIR / "chu_xing_xin_ya_blossom.png")


if __name__ == "__main__":
    main()
