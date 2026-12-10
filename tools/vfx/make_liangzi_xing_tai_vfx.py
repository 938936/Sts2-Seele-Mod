"""Turn the AI-generated black-background VFX art into game-ready textures.

Inputs (tools/vfx/source, excluded from the PCK):
    liang_zi_mote_raw.png   Meowa "quantum shard" particle sprite

Outputs (Selee/images/scenes/vfx/):
    liang_zi_aura.png       procedural radial glow (soft, direction-less backdrop)
    liang_zi_mote.png       cropped + squared quantum mote, additive friendly

The mote source is drawn on pure black, so luminance doubles as an alpha mask.
The aura is generated here instead of using art: a vertical light pillar crossed
the hologram's face and read as scratches, so the backdrop is now a diffuse
radial bloom behind the ghost. Both textures are used with additive blending.

    python tools/vfx/make_liangzi_xing_tai_vfx.py
"""

from __future__ import annotations

import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SRC_DIR = ROOT / "tools" / "vfx" / "source"
OUT_DIR = ROOT / "Selee" / "images" / "scenes" / "vfx"


def load_alpha_rgba(path: Path, gain: float = 1.0, gamma: float = 1.0) -> tuple[np.ndarray, np.ndarray]:
    img = Image.open(path).convert("RGB")
    rgb = np.asarray(img, dtype=np.float32) / 255.0
    luma = rgb.max(axis=2)
    alpha = np.clip(luma * gain, 0.0, 1.0) ** gamma
    return rgb, alpha


def process_mote() -> None:
    rgb, alpha = load_alpha_rgba(SRC_DIR / "liang_zi_mote_raw.png", gain=1.25, gamma=0.9)
    ys, xs = np.nonzero(alpha > 0.06)
    pad = 10
    y0, y1 = max(ys.min() - pad, 0), min(ys.max() + pad, alpha.shape[0])
    x0, x1 = max(xs.min() - pad, 0), min(xs.max() + pad, alpha.shape[1])
    rgb, alpha = rgb[y0:y1, x0:x1], alpha[y0:y1, x0:x1]

    side = max(rgb.shape[0], rgb.shape[1])
    canvas_rgb = np.zeros((side, side, 3), dtype=np.float32)
    canvas_a = np.zeros((side, side), dtype=np.float32)
    oy = (side - rgb.shape[0]) // 2
    ox = (side - rgb.shape[1]) // 2
    canvas_rgb[oy:oy + rgb.shape[0], ox:ox + rgb.shape[1]] = rgb
    canvas_a[oy:oy + rgb.shape[0], ox:ox + rgb.shape[1]] = alpha

    out = Image.fromarray(
        np.dstack([canvas_rgb, canvas_a]).__mul__(255).astype(np.uint8), "RGBA"
    ).resize((256, 256), Image.LANCZOS)
    path = OUT_DIR / "liang_zi_mote.png"
    out.save(path, optimize=True)
    print(f"wrote {path.relative_to(ROOT)}")


def _smooth_noise(size: int, seed: int) -> np.ndarray:
    """Low-frequency value noise in 0..1, used to keep the glow from looking flat."""
    rng = np.random.default_rng(seed)
    low = rng.random((size // 14 + 2, size // 14 + 2)).astype(np.float32)
    img = Image.fromarray((low * 255).astype(np.uint8), "L")
    img = img.resize((size, size), Image.BICUBIC).filter(ImageFilter.GaussianBlur(4.0))
    arr = np.asarray(img, dtype=np.float32) / 255.0
    return arr


def make_radial_aura() -> None:
    size = 640
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    xx = (xx / (size - 1) * 2.0) - 1.0
    yy = (yy / (size - 1) * 2.0) - 1.0

    # Slightly tall ellipse so the glow frames the standing character instead of a circle.
    r = np.sqrt((xx / 1.00) ** 2 + (yy / 1.12) ** 2)
    falloff = np.clip(1.0 - r, 0.0, 1.0)
    core = falloff ** 2.6
    halo = falloff ** 1.15

    noise = _smooth_noise(size, seed=17)
    grain = 0.80 + 0.34 * noise

    alpha = np.clip((0.72 * core + 0.34 * halo) * grain, 0.0, 1.0)
    # Kill the hard edge just in case the ellipse touches the canvas border.
    border = np.clip(1.0 - r, 0.0, 1.0) ** 0.35
    alpha = alpha * border

    # Colour: white-cyan heart, blue-violet fringe, with the noise tinting the haze.
    center = np.array([0.70, 0.94, 1.00], dtype=np.float32)
    mid = np.array([0.36, 0.60, 1.00], dtype=np.float32)
    edge = np.array([0.42, 0.34, 1.00], dtype=np.float32)
    t = np.clip(r, 0.0, 1.0)[..., None]
    inner = center * (1.0 - np.clip(t * 2.0, 0.0, 1.0)) + mid * np.clip(t * 2.0, 0.0, 1.0)
    rgb = inner * (1.0 - t) + edge * t
    rgb = np.clip(rgb * (0.90 + 0.20 * noise[..., None]), 0.0, 1.0)

    out = Image.fromarray(
        np.dstack([rgb, alpha]).__mul__(255).astype(np.uint8), "RGBA"
    )
    path = OUT_DIR / "liang_zi_aura.png"
    out.save(path, optimize=True)
    print(f"wrote {path.relative_to(ROOT)} ({size}x{size})")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    process_mote()
    make_radial_aura()


if __name__ == "__main__":
    main()
