"""Turn Updream-generated green-screen character art into game-ready RGBA sprites.

Usage:
    python tools/character_anim/process_sprites.py

Inputs:  tools/character_anim/source/*.png (green #00FF00 background)
Outputs: Selee/images/scenes/anim/<name>.png (768x1024, transparent, feet anchored)
         Selee/images/scenes/anim/fx/<name>.png (particle / glow textures)
"""

from __future__ import annotations

import sys
from pathlib import Path

import cv2
import numpy as np

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SRC = Path(__file__).resolve().parent / "source"
OUT = ROOT / "Selee" / "images" / "scenes" / "anim"
OUT_FX = OUT / "fx"

CANVAS_W, CANVAS_H = 960, 1024
GROUND_Y = 1010  # bottom of the character bbox after alignment
BASE_SCALE = 768 / 1344  # raw 1344px-wide frames -> 0.5714


def load_bgr(path: Path) -> np.ndarray:
    img = cv2.imread(str(path), cv2.IMREAD_COLOR)
    if img is None:
        raise RuntimeError(f"cannot read {path}")
    return img


def chroma_key(img: np.ndarray, lo: float = 26.0, hi: float = 92.0) -> np.ndarray:
    """Green-screen -> RGBA with feathered alpha and despill."""
    b, g, r = (img[:, :, i].astype(np.int16) for i in range(3))
    rival = np.maximum(r, b)
    score = g - rival  # green dominance: ~255 on chroma background, <=0 on normal art

    # alpha = 1 where the pixel is not green-dominant, feathering to 0 on the background.
    alpha = np.clip((hi - score) / (hi - lo), 0.0, 1.0).astype(np.float32)

    # Remove tiny residual green speckles far from the character.
    alpha_u8 = (alpha * 255).astype(np.uint8)
    n, labels, stats, _ = cv2.connectedComponentsWithStats((alpha_u8 > 40).astype(np.uint8), 8)
    keep = np.zeros_like(alpha_u8)
    for i in range(1, n):
        if stats[i, cv2.CC_STAT_AREA] >= 120:
            keep[labels == i] = 255
    keep = cv2.dilate(keep, np.ones((5, 5), np.uint8))
    alpha = alpha * (keep.astype(np.float32) / 255.0)

    # Despill: pull green down to the other channels on semi-transparent edges.
    despilled_g = np.minimum(g, rival + 8)
    edge = (alpha < 0.98).astype(np.float32)
    g_out = g * (1.0 - edge) + despilled_g * edge

    rgba = np.dstack([r, g_out, b, (alpha * 255).astype(np.uint8)]).astype(np.uint8)
    return rgba


def bbox_of(rgba: np.ndarray) -> tuple[int, int, int, int]:
    a = rgba[:, :, 3]
    ys, xs = np.where(a > 32)
    if len(xs) == 0:
        raise RuntimeError("empty alpha")
    return int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1


def face_center_x(img: np.ndarray, y0: int, y1: int) -> int | None:
    """Find the horizontal centre of the face (largest skin blob in the upper half).

    Used to keep the character body centred between frames: the scythe makes the
    alpha bounding box lopsided, the face does not.
    """
    b, g, r = (img[:, :, i].astype(np.int16) for i in range(3))
    skin = ((r > 180) & (g > 135) & (b > 115) & (r - b > 6) & (r - b < 90)).astype(np.uint8)
    skin = cv2.morphologyEx(skin, cv2.MORPH_CLOSE, np.ones((11, 11), np.uint8))
    n, labels, stats, cent = cv2.connectedComponentsWithStats(skin, 8)
    limit = y0 + (y1 - y0) * 0.5
    best = None
    for i in range(1, n):
        area = stats[i, cv2.CC_STAT_AREA]
        top = stats[i, cv2.CC_STAT_TOP]
        if area >= 5000 and top < limit and (best is None or area > best[0]):
            best = (area, cent[i][0])
    return None if best is None else int(best[1])


def process_character(name: str) -> None:
    src = SRC / f"{name}.png"
    raw = load_bgr(src)
    rgba = chroma_key(raw)
    x0, y0, x1, y1 = bbox_of(rgba)

    # Uniform raw scale, corrected per pose so the chibi head keeps the same size
    # across frames (some frames are drawn slightly smaller to fit the scythe).
    POSE_SCALE = {
        "idle": 1.0,
        "windup": 1.055,
        "attack": 1.0,
        "cast_start": 0.93,
        "cast_raise": 1.0,
        "cast_lift": 1.055,
        "cast": 1.055,
        "hurt": 1.0,
        "die": 0.974,
    }
    scale = BASE_SCALE * POSE_SCALE.get(name, 1.0)
    new_w = int(round(rgba.shape[1] * scale))
    new_h = int(round(rgba.shape[0] * scale))
    scaled = cv2.resize(rgba, (new_w, new_h), interpolation=cv2.INTER_AREA)

    sx0, sy0 = int(x0 * scale), int(y0 * scale)
    sx1, sy1 = int(x1 * scale), int(y1 * scale)
    cx = (sx0 + sx1) // 2
    face = face_center_x(raw, y0, y1)
    if face is not None:
        cx = int(face * scale)

    canvas = np.zeros((CANVAS_H, CANVAS_W, 4), np.uint8)
    dx = CANVAS_W // 2 - cx
    dy = GROUND_Y - sy1
    # copy with clipping
    src_x0, src_y0 = max(0, -dx), max(0, -dy)
    dst_x0, dst_y0 = max(0, dx), max(0, dy)
    w = min(scaled.shape[1] - src_x0, CANVAS_W - dst_x0)
    h = min(scaled.shape[0] - src_y0, CANVAS_H - dst_y0)
    canvas[dst_y0:dst_y0 + h, dst_x0:dst_x0 + w] = scaled[src_y0:src_y0 + h, src_x0:src_x0 + w]

    OUT.mkdir(parents=True, exist_ok=True)
    out = OUT / f"{name}.png"
    cv2.imwrite(str(out), cv2.cvtColor(canvas, cv2.COLOR_RGBA2BGRA))
    print(f"{name}: bbox={x1 - x0}x{y1 - y0} -> {out.relative_to(ROOT)}")


def process_butterfly() -> None:
    src = SRC / "butterfly.png"
    if not src.exists():
        print("butterfly.png missing, skipped")
        return
    rgba = chroma_key(load_bgr(src), lo=14.0, hi=46.0)
    x0, y0, x1, y1 = bbox_of(rgba)
    crop = rgba[y0:y1, x0:x1]
    side = max(crop.shape[0], crop.shape[1])
    pad = int(side * 0.08)
    square = np.zeros((side + pad * 2, side + pad * 2, 4), np.uint8)
    oy = (square.shape[0] - crop.shape[0]) // 2
    ox = (square.shape[1] - crop.shape[1]) // 2
    square[oy:oy + crop.shape[0], ox:ox + crop.shape[1]] = crop
    square = cv2.resize(square, (256, 256), interpolation=cv2.INTER_AREA)
    OUT_FX.mkdir(parents=True, exist_ok=True)
    out = OUT_FX / "butterfly.png"
    cv2.imwrite(str(out), cv2.cvtColor(square, cv2.COLOR_RGBA2BGRA))
    print(f"butterfly -> {out.relative_to(ROOT)}")


def radial_texture(size: int, color: tuple[int, int, int], inner_a: float, power: float,
                   squash: float = 1.0) -> np.ndarray:
    h = max(2, int(size * squash))
    yy, xx = np.mgrid[0:h, 0:size].astype(np.float32)
    cx, cy = size / 2.0, h / 2.0
    d = np.sqrt(((xx - cx) / cx) ** 2 + ((yy - cy) / cy) ** 2)
    a = np.clip(1.0 - d, 0.0, 1.0) ** power * inner_a
    rgba = np.zeros((h, size, 4), np.uint8)
    rgba[:, :, 0] = color[0]
    rgba[:, :, 1] = color[1]
    rgba[:, :, 2] = color[2]
    rgba[:, :, 3] = (a * 255).astype(np.uint8)
    return rgba


def write_fx() -> None:
    OUT_FX.mkdir(parents=True, exist_ok=True)

    glow = radial_texture(512, (110, 220, 255), 0.75, 3.0)
    cv2.imwrite(str(OUT_FX / "glow.png"), cv2.cvtColor(glow, cv2.COLOR_RGBA2BGRA))

    flash = radial_texture(512, (255, 255, 255), 0.9, 2.5)
    cv2.imwrite(str(OUT_FX / "flash.png"), cv2.cvtColor(flash, cv2.COLOR_RGBA2BGRA))

    shadow = radial_texture(512, (0, 0, 0), 0.55, 1.6, squash=0.26)
    cv2.imwrite(str(OUT_FX / "shadow.png"), cv2.cvtColor(shadow, cv2.COLOR_RGBA2BGRA))

    ring = radial_texture(512, (120, 230, 255), 0.0, 1.0)
    # thin ring: opaque near r ~= 0.82
    yy, xx = np.mgrid[0:512, 0:512].astype(np.float32)
    d = np.sqrt(((xx - 256) / 256) ** 2 + ((yy - 256) / 256) ** 2)
    band = np.exp(-((d - 0.82) ** 2) / (2 * 0.035 ** 2))
    ring[:, :, 3] = (np.clip(band, 0, 1) * 235).astype(np.uint8)
    cv2.imwrite(str(OUT_FX / "ring.png"), cv2.cvtColor(ring, cv2.COLOR_RGBA2BGRA))

    print("fx textures written")


def main() -> None:
    names = ["idle", "windup", "attack", "cast_start", "cast_raise", "cast_lift", "cast", "hurt", "die"]
    todo = [n for n in names if (SRC / f"{n}.png").exists()]
    if not todo:
        raise SystemExit(f"no source images in {SRC}")
    for name in todo:
        process_character(name)
    process_butterfly()
    write_fx()


if __name__ == "__main__":
    main()
