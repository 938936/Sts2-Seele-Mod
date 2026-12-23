"""Turn generated green-screen / transparent source art into game-ready sprites.

Inputs (tools/character_static/source/):
  rest_site.png  - Selee sitting at the rest site (green screen)
  merchant.png   - Selee standing relaxed in the shop (green screen)
  hands_a.png    - transparent sheet: [point | rock] arms
  hands_b.png    - transparent sheet: [paper | scissors] arms

Outputs:
  Selee/images/scenes/rest_site/selee_rest_site.png      (900x900, seat/bottom anchored)
  Selee/images/scenes/merchant/selee_merchant.png        (800x1000, feet anchored)
  Selee/images/charui/multiplayer_hand_selee_{point,rock,paper,scissors}.png (424x1200)

Run:
    python tools/character_static/process_sprites.py
"""

from __future__ import annotations

import sys
from pathlib import Path

import cv2
import numpy as np

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SRC = Path(__file__).resolve().parent / "source"
REST_OUT = ROOT / "Selee" / "images" / "scenes" / "rest_site"
MERCHANT_OUT = ROOT / "Selee" / "images" / "scenes" / "merchant"
HAND_OUT = ROOT / "Selee" / "images" / "charui"

# canvas layouts, also read by build_scenes.py
REST_CANVAS = (900, 900)
REST_ANCHOR_Y = 870  # bottom of character bbox in canvas
REST_TARGET_H = 690
MERCHANT_CANVAS = (800, 1000)
MERCHANT_ANCHOR_Y = 970
MERCHANT_TARGET_H = 940

HAND_W, HAND_H = 424, 1200


def load_bgr(path: Path) -> np.ndarray:
    img = cv2.imread(str(path), cv2.IMREAD_COLOR)
    if img is None:
        raise RuntimeError(f"cannot read {path}")
    return img


def chroma_key(img: np.ndarray, lo: float = 26.0, hi: float = 92.0) -> np.ndarray:
    """Green-screen -> RGBA with feathered alpha and despill."""
    b, g, r = (img[:, :, i].astype(np.int16) for i in range(3))
    rival = np.maximum(r, b)
    score = g - rival

    alpha = np.clip((hi - score) / (hi - lo), 0.0, 1.0).astype(np.float32)

    # Keep only substantial connected components; drop tiny speckles and the soft
    # ground shadow (wide, flat, low components under the feet).
    alpha_u8 = (alpha * 255).astype(np.uint8)
    n, labels, stats, _ = cv2.connectedComponentsWithStats((alpha_u8 > 40).astype(np.uint8), 8)
    keep = np.zeros_like(alpha_u8)
    h, w = alpha_u8.shape
    for i in range(1, n):
        area = stats[i, cv2.CC_STAT_AREA]
        cw = stats[i, cv2.CC_STAT_WIDTH]
        ch = stats[i, cv2.CC_STAT_HEIGHT]
        if area < 1500:
            continue
        if ch < 60 and cw > 120:  # flat shadow ellipse
            continue
        keep[labels == i] = 255
    keep = cv2.dilate(keep, np.ones((7, 7), np.uint8))
    alpha = alpha * (keep.astype(np.float32) / 255.0)

    # Despill and drop residual green-tinted edge pixels (enclosed gaps between
    # hair/ornament keep a dark green fringe after the connected-component pass).
    green_fringe = np.clip(score / 14.0, 0.0, 1.0).astype(np.float32)
    alpha = alpha * (1.0 - green_fringe)
    g_out = np.minimum(g, rival + 4)

    rgba = np.dstack([r, g_out, b, (alpha * 255).astype(np.uint8)]).astype(np.uint8)
    return rgba


def bbox_of(rgba: np.ndarray, thresh: int = 32) -> tuple[int, int, int, int]:
    a = rgba[:, :, 3]
    ys, xs = np.where(a > thresh)
    if len(xs) == 0:
        raise RuntimeError("empty alpha")
    return int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1


def face_center_x(img_bgr: np.ndarray, y0: int, y1: int) -> int | None:
    """Horizontal centre of the largest skin blob in the upper half (the face)."""
    b, g, r = (img_bgr[:, :, i].astype(np.int16) for i in range(3))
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


def resize_rgba_premultiplied(rgba: np.ndarray, new_w: int, new_h: int) -> np.ndarray:
    """Resize RGBA with premultiplied alpha to avoid dark/light edge halos."""
    rgb = rgba[:, :, :3].astype(np.float32)
    a = rgba[:, :, 3:4].astype(np.float32) / 255.0
    prem = np.concatenate([rgb * a, a * 255.0], axis=2).astype(np.uint8)
    resized = cv2.resize(prem, (new_w, new_h), interpolation=cv2.INTER_AREA).astype(np.float32)
    ra = resized[:, :, 3:4]
    safe = np.maximum(ra / 255.0, 1e-4)
    out_rgb = np.clip(resized[:, :, :3] / safe, 0, 255)
    out = np.concatenate([out_rgb, ra], axis=2).astype(np.uint8)
    return out


def place_on_canvas(scaled: np.ndarray, canvas_w: int, canvas_h: int, dx: int, dy: int) -> np.ndarray:
    canvas = np.zeros((canvas_h, canvas_w, 4), np.uint8)
    sx0, sy0 = max(0, -dx), max(0, -dy)
    dst_x0, dst_y0 = max(0, dx), max(0, dy)
    w = min(scaled.shape[1] - sx0, canvas_w - dst_x0)
    h = min(scaled.shape[0] - sy0, canvas_h - dst_y0)
    if w > 0 and h > 0:
        canvas[dst_y0:dst_y0 + h, dst_x0:dst_x0 + w] = scaled[sy0:sy0 + h, sx0:sx0 + w]
    return canvas


def process_green_character(name: str, out_path: Path, canvas_size: tuple[int, int],
                            anchor_y: int, target_h: int) -> None:
    raw = load_bgr(SRC / f"{name}.png")
    rgba = chroma_key(raw)
    x0, y0, x1, y1 = bbox_of(rgba)
    scale = target_h / float(y1 - y0)
    new_w = int(round(rgba.shape[1] * scale))
    new_h = int(round(rgba.shape[0] * scale))
    scaled = resize_rgba_premultiplied(rgba, new_w, new_h)

    face = face_center_x(raw, y0, y1)
    body_cx = face if face is not None else (x0 + x1) / 2.0
    cx = int(round(body_cx * scale))
    canvas_w, canvas_h = canvas_size
    bottom_y = int(round(y1 * scale))
    dx = canvas_w // 2 - cx
    dy = anchor_y - bottom_y
    canvas = place_on_canvas(scaled, canvas_w, canvas_h, dx, dy)

    out_path.parent.mkdir(parents=True, exist_ok=True)
    cv2.imwrite(str(out_path), cv2.cvtColor(canvas, cv2.COLOR_RGBA2BGRA))
    print(f"{name}: src bbox={x1 - x0}x{y1 - y0} scale={scale:.3f} -> {out_path.relative_to(ROOT)}")


def fade_bottom(canvas: np.ndarray, fade_px: int = 110) -> np.ndarray:
    h = canvas.shape[0]
    y = np.arange(h, dtype=np.float32)
    t = np.clip((h - 1 - y) / float(fade_px), 0.0, 1.0)
    t = t * t * (3.0 - 2.0 * t)  # smoothstep: opaque above, 0 at the bottom edge
    canvas = canvas.copy()
    canvas[:, :, 3] = (canvas[:, :, 3].astype(np.float32) * t[:, None]).astype(np.uint8)
    return canvas


def process_hand_arm(rgba: np.ndarray, scale: float, align: str, out_path: Path) -> None:
    """Place one arm crop into the 424x1200 hand canvas.

    align='fingertip' puts the topmost fingertip at x=163 (vanilla pointing pivot);
    align='forearm' puts the forearm centre at x=197 (vanilla fighting pivot).
    """
    x0, y0, x1, y1 = bbox_of(rgba, thresh=16)
    crop = rgba[y0:y1, x0:x1]
    new_w = max(1, int(round(crop.shape[1] * scale)))
    new_h = max(1, int(round(crop.shape[0] * scale)))
    scaled = resize_rgba_premultiplied(crop, new_w, new_h)

    if align == "fingertip":
        a = scaled[:, :, 3]
        ys, xs = np.where(a > 32)
        top = ys.min()
        top_xs = xs[ys < top + max(6, int(25 * scale))]
        anchor_x = float(top_xs.mean())
        target_x = 163.0
    else:
        a = scaled[:, :, 3]
        lower = a[int(new_h * 0.72):, :]
        ys, xs = np.where(lower > 32)
        anchor_x = (xs.min() + xs.max()) / 2.0 if len(xs) else new_w / 2.0
        target_x = 197.0

    dx = int(round(target_x - anchor_x))
    dy = HAND_H - new_h
    canvas = place_on_canvas(scaled, HAND_W, HAND_H, dx, dy)
    canvas = fade_bottom(canvas, 110)
    cv2.imwrite(str(out_path), cv2.cvtColor(canvas, cv2.COLOR_RGBA2BGRA))
    print(f"hand {out_path.name}: src bbox={x1 - x0}x{y1 - y0} scale={scale:.3f} -> {out_path.relative_to(ROOT)}")


def process_hands() -> None:
    HAND_OUT.mkdir(parents=True, exist_ok=True)
    sheet_a = cv2.imread(str(SRC / "hands_a.png"), cv2.IMREAD_UNCHANGED)
    sheet_b = cv2.imread(str(SRC / "hands_b.png"), cv2.IMREAD_UNCHANGED)
    if sheet_a is None or sheet_b is None:
        raise RuntimeError("hands_a.png / hands_b.png missing")
    for s in (sheet_a, sheet_b):
        if s.shape[2] == 3:
            raise RuntimeError("hand sheets must be RGBA with transparent background")
        # cv2 loads BGRA; convert to RGBA for consistent channel order
    sheet_a = cv2.cvtColor(sheet_a, cv2.COLOR_BGRA2RGBA)
    sheet_b = cv2.cvtColor(sheet_b, cv2.COLOR_BGRA2RGBA)

    mid = sheet_a.shape[1] // 2

    # sheet A: [point | rock]; keep their relative scale from the same sheet.
    point = sheet_a[:, :mid]
    rock = sheet_a[:, mid:]
    _, py0, _, py1 = bbox_of(point, 16)
    a_scale = (HAND_H - 12) / float(py1 - py0)
    process_hand_arm(point, a_scale, "fingertip", HAND_OUT / "multiplayer_hand_selee_point.png")
    process_hand_arm(rock, a_scale, "forearm", HAND_OUT / "multiplayer_hand_selee_rock.png")

    # sheet B: [paper | scissors]; common scale so both hands align at the same height.
    mid_b = sheet_b.shape[1] // 2
    paper = sheet_b[:, :mid_b]
    scissors = sheet_b[:, mid_b:]
    px0, py0_b, px1, py1_b = bbox_of(paper, 16)
    sx0, sy0_b, sx1, sy1_b = bbox_of(scissors, 16)
    b_scale = min(
        (HAND_H - 12) / float(max(py1_b - py0_b, sy1_b - sy0_b)),
        (HAND_W - 32) / float(max(px1 - px0, sx1 - sx0)),
    )
    process_hand_arm(paper, b_scale, "forearm", HAND_OUT / "multiplayer_hand_selee_paper.png")
    process_hand_arm(scissors, b_scale, "forearm", HAND_OUT / "multiplayer_hand_selee_scissors.png")


def main() -> None:
    process_green_character("rest_site", REST_OUT / "selee_rest_site.png", REST_CANVAS,
                            REST_ANCHOR_Y, REST_TARGET_H)
    process_green_character("merchant", MERCHANT_OUT / "selee_merchant.png", MERCHANT_CANVAS,
                            MERCHANT_ANCHOR_Y, MERCHANT_TARGET_H)
    process_hands()


if __name__ == "__main__":
    main()
