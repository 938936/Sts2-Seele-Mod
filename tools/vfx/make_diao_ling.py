"""Build the "凋零，只为盛开" VFX textures.

Inputs (tools/vfx/source, excluded from the PCK):
    diao_ling_petal_a_raw.png   Updream (qwen-image-3.0-pro, 3:4 1K) wide petal on pure black
    diao_ling_petal_c_raw.png   Updream (qwen-image-3.0-pro, 3:4 1K) slender curved petal on pure black

Outputs (Selee/images/scenes/vfx/):
    diao_ling_petal_a.png        wide petal, straight alpha + true colour (normal blending)
    diao_ling_petal_a_glow.png   blurred halo of the same layout (additive)
    diao_ling_petal_c.png        slender petal, straight alpha + true colour (normal blending)
    diao_ling_petal_c_glow.png   blurred halo of the same layout (additive)
    diao_ling_blood_drop.png     blood drop, drawn locally (no credits)
    diao_ling_blood_blob.png     round droplet used for the splash, drawn locally (no credits)
    diao_ling_sparkle.png        four-point sparkle used for the bloom motes, drawn locally (no credits)
    soft_glow.png                plain white radial glow, tinted at runtime (blood flash, flower heart)

The petals are drawn with normal blending, so the textures must not carry the black
background as a dark fringe: alpha comes from the brightness of the render (black = fully
transparent) and the colour is un-premultiplied again, which leaves a clean white / pale-blue
petal with soft translucent edges.

Both petals are shifted horizontally so the middle of the petal *base* sits exactly on the
horizontal centre of the image: the sprite pivots on the bottom centre of the texture.

    python tools/vfx/make_diao_ling.py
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

PETALS = {
    "a": SRC_DIR / "diao_ling_petal_a_raw.png",
    "c": SRC_DIR / "diao_ling_petal_c_raw.png",
}


def smoothstep(edge0: float, edge1: float, value: np.ndarray) -> np.ndarray:
    t = np.clip((value - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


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


def centre_base(rgb: np.ndarray, alpha: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Shifts the petal so the middle of its base is on the horizontal centre of the image."""
    height, width = alpha.shape
    rows = max(4, int(height * 0.03))
    weights = alpha[height - rows :].sum(axis=0)
    base_x = float((np.arange(width) * weights).sum() / max(weights.sum(), 1e-6))

    half = int(math.ceil(max(base_x, width - base_x)))
    new_width = half * 2
    out_rgb = np.zeros((height, new_width, 3), dtype=np.float32)
    out_alpha = np.zeros((height, new_width), dtype=np.float32)
    left = int(round(half - base_x))
    out_rgb[:, left : left + width] = rgb
    out_alpha[:, left : left + width] = alpha
    return out_rgb, out_alpha


def process_petal(key: str, src: Path) -> None:
    image = Image.open(src).convert("RGB")
    rgb = np.asarray(image, dtype=np.float32) / 255.0

    # Brightness of the render doubles as coverage: the petal body is near white, the soft
    # halo around it is dim and the background is black.
    coverage = smoothstep(0.05, 0.84, rgb.max(axis=2))
    true_rgb = np.clip(rgb / np.maximum(coverage, 0.12)[..., None], 0.0, 1.0)

    true_rgb, coverage = crop_to_content(true_rgb, coverage, threshold=0.02, pad=6)
    true_rgb, coverage = centre_base(true_rgb, coverage)

    path = OUT_DIR / f"diao_ling_petal_{key}.png"
    to_image(true_rgb, coverage).save(path, optimize=True)
    print(f"wrote {path.relative_to(ROOT)} ({coverage.shape[1]}x{coverage.shape[0]})")

    # Halo: blur the same art (so the glow stays aligned with the petal) and tint it pale blue.
    pad = 72
    alpha_image = Image.fromarray((np.clip(coverage, 0.0, 1.0) * 255).astype(np.uint8), "L")
    rgb_image = Image.fromarray((np.clip(true_rgb, 0.0, 1.0) * 255).astype(np.uint8), "RGB")

    alpha_canvas = Image.new("L", (alpha_image.width + pad * 2, alpha_image.height + pad * 2), 0)
    alpha_canvas.paste(alpha_image, (pad, pad))
    alpha_canvas = alpha_canvas.filter(ImageFilter.GaussianBlur(26.0))

    rgb_canvas = Image.new("RGB", (rgb_image.width + pad * 2, rgb_image.height + pad * 2), (0, 0, 0))
    rgb_canvas.paste(rgb_image, (pad, pad))
    rgb_canvas = rgb_canvas.filter(ImageFilter.GaussianBlur(34.0))

    glow_alpha = np.asarray(alpha_canvas, dtype=np.float32) / 255.0
    glow_alpha = np.clip(glow_alpha * 1.7, 0.0, 1.0) ** 0.9
    glow_rgb = np.asarray(rgb_canvas, dtype=np.float32) / 255.0
    glow_rgb = np.clip(glow_rgb / np.maximum(glow_alpha, 0.08)[..., None], 0.0, 1.0)
    tint = np.array([0.80, 0.90, 1.0], dtype=np.float32)
    glow_rgb = glow_rgb * 0.45 + tint * 0.55

    glow_path = OUT_DIR / f"diao_ling_petal_{key}_glow.png"
    to_image(glow_rgb, glow_alpha).save(glow_path, optimize=True)
    print(f"wrote {glow_path.relative_to(ROOT)} ({glow_alpha.shape[1]}x{glow_alpha.shape[0]})")


def _bezier(p0: tuple[float, float], p1: tuple[float, float], p2: tuple[float, float], steps: int) -> list[tuple[float, float]]:
    points = []
    for i in range(steps + 1):
        t = i / steps
        x = (1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * p1[0] + t * t * p2[0]
        y = (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * p1[1] + t * t * p2[1]
        points.append((x, y))
    return points


def _drop_outline(cx: float, top: float, cy: float, radius: float, steps: int = 48) -> list[tuple[float, float]]:
    """Teardrop outline: a bulb (circle) with a pointed tip, slightly concave flanks."""
    distance = cy - top
    phi = math.acos(min(radius / distance, 1.0))
    right = (cx + radius * math.sin(phi), cy - radius * math.cos(phi))
    left = (cx - radius * math.sin(phi), cy - radius * math.cos(phi))

    flank_right = _bezier((cx, top), (cx + radius * 0.30, cy - radius * 1.28), right, steps)
    flank_left = _bezier(left, (cx - radius * 0.30, cy - radius * 1.28), (cx, top), steps)

    # The long way round the bulb: right flank -> bottom -> left flank (not over the top).
    arc = []
    start = phi
    end = 2.0 * math.pi - phi
    for i in range(steps * 2 + 1):
        a = start + (end - start) * i / (steps * 2)
        arc.append((cx + radius * math.sin(a), cy - radius * math.cos(a)))

    return flank_right + arc + flank_left


def _radial_shade(size: tuple[int, int], centre: tuple[float, float], radius: float, inner: tuple[int, int, int], outer: tuple[int, int, int]) -> Image.Image:
    width, height = size
    ys, xs = np.mgrid[0:height, 0:width].astype(np.float32)
    dist = np.sqrt((xs - centre[0]) ** 2 + (ys - centre[1]) ** 2) / radius
    t = np.clip(dist, 0.0, 1.0)[..., None] ** 1.25
    colour = np.array(inner, dtype=np.float32) * (1.0 - t) + np.array(outer, dtype=np.float32) * t
    return Image.fromarray(colour.astype(np.uint8), "RGB")


def draw_blood_drop(out: Path, size: tuple[int, int] = (128, 168), samples: int = 4) -> None:
    width, height = size[0] * samples, size[1] * samples
    cx = width * 0.5
    radius = width * 0.36
    cy = height - radius - width * 0.06
    top = width * 0.07

    outline = _drop_outline(cx, top, cy, radius)
    mask = Image.new("L", (width, height), 0)
    ImageDraw.Draw(mask).polygon(outline, fill=255)
    mask = mask.filter(ImageFilter.GaussianBlur(samples * 0.6))

    # Dark rim, then the lit body on top of it.
    rim = mask.filter(ImageFilter.MaxFilter(samples * 2 + 1)).filter(ImageFilter.GaussianBlur(samples * 0.8))
    image = Image.new("RGBA", (width, height), (58, 4, 10, 0))
    image.putalpha(rim)

    body = _radial_shade(
        (width, height),
        (cx - radius * 0.30, cy + radius * 0.10),
        radius * 1.45,
        (238, 52, 66),
        (128, 12, 26),
    ).convert("RGBA")
    inner = mask.filter(ImageFilter.MinFilter(samples * 2 + 1))
    body.putalpha(inner)
    image.alpha_composite(body)

    # Deep shadow on the lower right, cool rim light under it.
    shade = Image.new("RGBA", (width, height), (70, 4, 14, 0))
    shade_mask = Image.new("L", (width, height), 0)
    draw = ImageDraw.Draw(shade_mask)
    draw.ellipse(
        (cx - radius * 0.15, cy - radius * 0.10, cx + radius * 1.25, cy + radius * 1.30),
        fill=150,
    )
    shade_mask = shade_mask.filter(ImageFilter.GaussianBlur(radius * 0.32))
    shade_mask = Image.fromarray(
        (np.asarray(shade_mask, dtype=np.float32) * (np.asarray(inner, dtype=np.float32) / 255.0)).astype(np.uint8),
        "L",
    )
    shade.putalpha(shade_mask)
    image.alpha_composite(shade)

    # Specular highlights on the upper left of the bulb.
    highlights = Image.new("RGBA", (width, height), (255, 236, 238, 0))
    highlight_mask = Image.new("L", (width, height), 0)
    draw = ImageDraw.Draw(highlight_mask)
    draw.ellipse(
        (cx - radius * 0.70, cy - radius * 0.62, cx - radius * 0.34, cy + radius * 0.06),
        fill=225,
    )
    draw.ellipse(
        (cx - radius * 0.30, cy + radius * 0.20, cx - radius * 0.14, cy + radius * 0.38),
        fill=150,
    )
    # A thin streak running up the neck keeps the tip from looking flat.
    draw.polygon(
        [(cx - radius * 0.10, cy - radius * 1.05), (cx - radius * 0.02, cy - radius * 1.02), (cx - radius * 0.05, cy - radius * 0.55)],
        fill=120,
    )
    highlight_mask = highlight_mask.filter(ImageFilter.GaussianBlur(radius * 0.07))
    highlights.putalpha(highlight_mask)
    image.alpha_composite(highlights)

    image = image.resize(size, Image.LANCZOS)
    image.save(out, optimize=True)
    print(f"wrote {out.relative_to(ROOT)} ({size[0]}x{size[1]})")


def draw_blood_blob(out: Path, size: int = 64, samples: int = 4) -> None:
    width = size * samples
    cx = cy = width * 0.5
    radius = width * 0.42

    mask = Image.new("L", (width, width), 0)
    ImageDraw.Draw(mask).ellipse((cx - radius, cy - radius, cx + radius, cy + radius), fill=255)
    mask = mask.filter(ImageFilter.GaussianBlur(samples * 0.6))

    rim = mask.filter(ImageFilter.MaxFilter(samples * 2 + 1)).filter(ImageFilter.GaussianBlur(samples * 0.8))
    image = Image.new("RGBA", (width, width), (58, 4, 10, 0))
    image.putalpha(rim)

    body = _radial_shade((width, width), (cx - radius * 0.30, cy - radius * 0.25), radius * 1.5, (240, 56, 70), (132, 12, 26)).convert("RGBA")
    inner = mask.filter(ImageFilter.MinFilter(samples * 2 + 1))
    body.putalpha(inner)
    image.alpha_composite(body)

    highlights = Image.new("RGBA", (width, width), (255, 236, 238, 0))
    highlight_mask = Image.new("L", (width, width), 0)
    ImageDraw.Draw(highlight_mask).ellipse(
        (cx - radius * 0.62, cy - radius * 0.60, cx - radius * 0.20, cy - radius * 0.12),
        fill=220,
    )
    highlight_mask = highlight_mask.filter(ImageFilter.GaussianBlur(radius * 0.09))
    highlights.putalpha(highlight_mask)
    image.alpha_composite(highlights)

    image = image.resize((size, size), Image.LANCZOS)
    image.save(out, optimize=True)
    print(f"wrote {out.relative_to(ROOT)} ({size}x{size})")


def draw_soft_glow(out: Path, size: int = 256) -> None:
    ys, xs = np.mgrid[0:size, 0:size].astype(np.float32)
    centre = (size - 1) / 2.0
    radius = np.sqrt((xs - centre) ** 2 + (ys - centre) ** 2) / centre
    alpha = np.clip(1.0 - radius, 0.0, 1.0) ** 2.2
    rgb = np.ones((size, size, 3), dtype=np.float32)
    to_image(rgb, alpha).save(out, optimize=True)
    print(f"wrote {out.relative_to(ROOT)} ({size}x{size})")


def draw_sparkle(out: Path, size: int = 64) -> None:
    ys, xs = np.mgrid[0:size, 0:size].astype(np.float32)
    centre = (size - 1) / 2.0
    dx = (xs - centre) / centre
    dy = (ys - centre) / centre
    radius = np.sqrt(dx * dx + dy * dy)
    core = np.exp(-((radius / 0.16) ** 2))
    streak_h = np.exp(-((dy / 0.045) ** 2)) * np.clip(1.0 - np.abs(dx), 0.0, 1.0) ** 1.6
    streak_v = np.exp(-((dx / 0.045) ** 2)) * np.clip(1.0 - np.abs(dy), 0.0, 1.0) ** 1.6
    alpha = np.clip(core + 0.85 * np.maximum(streak_h, streak_v), 0.0, 1.0)
    rgb = np.ones((size, size, 3), dtype=np.float32)
    to_image(rgb, alpha).save(out, optimize=True)
    print(f"wrote {out.relative_to(ROOT)} ({size}x{size})")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    for key, src in PETALS.items():
        if not src.exists():
            raise SystemExit(f"missing source render: {src}")
        process_petal(key, src)
    draw_blood_drop(OUT_DIR / "diao_ling_blood_drop.png")
    draw_blood_blob(OUT_DIR / "diao_ling_blood_blob.png")
    draw_sparkle(OUT_DIR / "diao_ling_sparkle.png")
    draw_soft_glow(OUT_DIR / "soft_glow.png")


if __name__ == "__main__":
    main()
