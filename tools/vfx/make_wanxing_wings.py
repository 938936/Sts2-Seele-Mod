"""Turn the "如晚星，谧引归途" wings art into game-ready additive VFX textures.

Inputs (tools/vfx/source, excluded from the PCK):
    wanxing_wings_raw.png   Updream (qwen-image-3.0-pro) light wings on pure black

Outputs (Selee/images/scenes/vfx/):
    ru_wan_xin_wings.png         cropped wing texture, alpha from luminance
    ru_wan_xin_wings_bloom.png   heavily blurred copy used as the soft glow layer

Both are drawn on pure black, so luminance doubles as the alpha mask and the
textures stay clean under additive blending (the black background adds nothing).

    python tools/vfx/make_wanxing_wings.py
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

SRC = SRC_DIR / "wanxing_wings_raw.png"


def load_alpha_rgba(path: Path, gain: float = 1.0, gamma: float = 1.0) -> tuple[np.ndarray, np.ndarray]:
    img = Image.open(path).convert("RGB")
    rgb = np.asarray(img, dtype=np.float32) / 255.0
    luma = rgb.max(axis=2)
    alpha = np.clip(luma * gain, 0.0, 1.0) ** gamma
    return rgb, alpha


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


def process_wings() -> tuple[np.ndarray, np.ndarray]:
    rgb, alpha = load_alpha_rgba(SRC, gain=1.0, gamma=0.88)
    # Keep a small transparent border so the glow never touches the texture edge.
    rgb, alpha = crop_to_content(rgb, alpha, threshold=0.02, pad=24)

    path = OUT_DIR / "ru_wan_xin_wings.png"
    to_image(rgb, alpha).save(path, optimize=True)
    print(f"wrote {path.relative_to(ROOT)} ({alpha.shape[1]}x{alpha.shape[0]})")
    return rgb, alpha


def process_bloom(rgb: np.ndarray, alpha: np.ndarray) -> None:
    # Soft, wide halo behind the crisp wings. Blurring the same art keeps the
    # glow perfectly aligned with the feathers instead of needing a second generation.
    soft = Image.fromarray((np.clip(alpha, 0.0, 1.0) * 255).astype(np.uint8), "L")
    soft = soft.filter(ImageFilter.GaussianBlur(28.0))

    # Blur in place with a transparent margin so the glow does not clip at the border.
    pad = 64
    canvas = Image.new("L", (soft.width + pad * 2, soft.height + pad * 2), 0)
    canvas.paste(soft, (pad, pad))
    canvas = canvas.filter(ImageFilter.GaussianBlur(10.0))

    bloom_alpha = np.asarray(canvas, dtype=np.float32) / 255.0
    bloom_alpha = np.clip(bloom_alpha * 1.9, 0.0, 1.0) ** 0.95

    # Tint the glow toward pale cyan-white and keep the hue of the source art.
    pad_rgb = np.zeros((bloom_alpha.shape[0], bloom_alpha.shape[1], 3), dtype=np.float32)
    padded = Image.fromarray((rgb * 255).astype(np.uint8), "RGB")
    rgb_canvas = Image.new("RGB", (padded.width + pad * 2, padded.height + pad * 2), (0, 0, 0))
    rgb_canvas.paste(padded, (pad, pad))
    rgb_canvas = rgb_canvas.filter(ImageFilter.GaussianBlur(34.0))
    pad_rgb = np.asarray(rgb_canvas, dtype=np.float32) / 255.0

    path = OUT_DIR / "ru_wan_xin_wings_bloom.png"
    to_image(pad_rgb, bloom_alpha).save(path, optimize=True)
    print(f"wrote {path.relative_to(ROOT)} ({bloom_alpha.shape[1]}x{bloom_alpha.shape[0]})")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    rgb, alpha = process_wings()
    process_bloom(rgb, alpha)


if __name__ == "__main__":
    main()
