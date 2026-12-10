"""Build the "量子形态" hologram ghost textures from the battle idle sprite.

Outputs (Selee/images/scenes/vfx/):
    liang_zi_xing_tai_ghost.png      soft blue hologram fill with scanlines (normal blend)
    liang_zi_xing_tai_ghost_rim.png  bright cyan/violet rim light (additive blend)

Both keep the 960x1024 canvas of the idle pose so the VFX node can reuse the
same offset/scale as the body sprite (centered=false, offset=(-480,-1024)).

    python tools/vfx/make_liangzi_xing_tai_ghost.py
"""

from __future__ import annotations

import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SRC = ROOT / "Selee" / "images" / "scenes" / "anim" / "idle.png"
OUT_DIR = ROOT / "Selee" / "images" / "scenes" / "vfx"
PREVIEW_DIR = Path(__import__("tempfile").gettempdir()) / "selee_liangzi_preview"


def gauss(arr: np.ndarray, radius: float) -> np.ndarray:
    img = Image.fromarray(np.clip(arr * 255.0, 0, 255).astype(np.uint8), "L")
    return np.asarray(img.filter(ImageFilter.GaussianBlur(radius)), dtype=np.float32) / 255.0


def v_gradient(h: int, w: int, top: tuple[float, float, float],
               bottom: tuple[float, float, float]) -> np.ndarray:
    t = np.linspace(0.0, 1.0, h, dtype=np.float32)[:, None]
    chans = [top[c] * (1 - t) + bottom[c] * t for c in range(3)]
    rgb = np.concatenate([c[:, None] if False else c for c in chans], axis=1)
    return np.repeat(rgb[:, None, :], w, axis=1)


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)

    src = Image.open(SRC).convert("RGBA")
    w, h = src.size
    rgb = np.asarray(src, dtype=np.float32) / 255.0
    alpha = rgb[..., 3]

    # --- hologram fill -------------------------------------------------
    # Keep the sprite's own light/dark structure so the ghost reads as a
    # holographic copy of her instead of a flat silhouette.
    luma = rgb[..., :3] @ np.array([0.299, 0.587, 0.114], dtype=np.float32)
    luma = gauss(luma, 1.6)
    detail = np.clip((luma - 0.18) / 0.72, 0, 1) ** 0.72

    fill_alpha = np.clip(gauss(alpha, 2.4) * 0.62, 0, 1)
    # faint scanlines: every 4th pixel row is dimmed a little
    rows = np.arange(h, dtype=np.float32)
    scan = 0.86 + 0.14 * (0.5 + 0.5 * np.cos(rows * (2.0 * np.pi / 4.0)))
    fill_alpha = fill_alpha * scan[:, None]
    fill_alpha = np.clip(fill_alpha, 0, 1)

    fill_rgb = v_gradient(h, w, (0.28, 0.76, 1.00), (0.30, 0.30, 1.00))
    fill_rgb = fill_rgb * (0.55 + 1.05 * detail[..., None])
    fill = np.dstack([np.clip(fill_rgb, 0, 1), fill_alpha])

    # --- rim light -----------------------------------------------------
    wide = gauss(alpha, 17.0)
    mid = gauss(alpha, 4.0)
    thin = gauss(alpha, 1.6)
    outer = np.clip(wide * 1.45 - mid * 1.05, 0, 1)      # soft halo just outside
    inner = np.clip(alpha - mid, 0, 1) * 1.15            # crisp light on the silhouette
    rim_alpha = np.clip(outer * 1.05 + inner, 0, 1)

    rim_rgb = v_gradient(h, w, (0.90, 1.00, 1.00), (0.76, 0.82, 1.00))
    rim = np.dstack([rim_rgb, rim_alpha])

    # --- bloom ---------------------------------------------------------
    # Wide, soft additive halo so the ghost visibly radiates light.
    bloom_alpha = np.clip(gauss(alpha, 26.0) * 0.85, 0, 1)
    bloom_rgb = v_gradient(h, w, (0.30, 0.80, 1.00), (0.34, 0.36, 1.00))
    bloom = np.dstack([bloom_rgb, bloom_alpha])

    fill_img = Image.fromarray((fill * 255).astype(np.uint8), "RGBA")
    rim_img = Image.fromarray((rim * 255).astype(np.uint8), "RGBA")
    bloom_img = Image.fromarray((bloom * 255).astype(np.uint8), "RGBA")

    fill_path = OUT_DIR / "liang_zi_xing_tai_ghost.png"
    rim_path = OUT_DIR / "liang_zi_xing_tai_ghost_rim.png"
    bloom_path = OUT_DIR / "liang_zi_xing_tai_ghost_bloom.png"
    fill_img.save(fill_path, optimize=True)
    rim_img.save(rim_path, optimize=True)
    bloom_img.save(bloom_path, optimize=True)

    # --- preview on a dark battle-like backdrop ------------------------
    bg = Image.new("RGBA", (w, h), (18, 22, 44, 255))
    rim_add = np.asarray(rim_img, dtype=np.float32) / 255.0
    fill_n = np.asarray(fill_img, dtype=np.float32) / 255.0
    base = np.asarray(bg, dtype=np.float32)[..., :3] / 255.0
    # additive rim over background, then normal fill
    comp = np.clip(base + rim_add[..., :3] * rim_add[..., 3:4] * 1.0, 0, 1)
    fa = fill_n[..., 3:4] * 0.75
    comp = comp * (1 - fa) + fill_n[..., :3] * fa
    Image.fromarray((comp * 255).astype(np.uint8), "RGB").save(
        PREVIEW_DIR / "ghost_preview.png")

    print(f"wrote {fill_path.relative_to(ROOT)}")
    print(f"wrote {rim_path.relative_to(ROOT)}")
    print(f"wrote {bloom_path.relative_to(ROOT)}")
    print(f"preview {PREVIEW_DIR / 'ghost_preview.png'}")


if __name__ == "__main__":
    main()
