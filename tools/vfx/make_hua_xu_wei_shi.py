"""Build the "化虚为实" laser + orb-explosion textures.

Inputs (not committed):
  * a Meowa/game-assets generated orb on a pure black background (see docs/开发经验/美术特效音效/飞行激光与球形爆炸演出-Region裁剪光束-加色球体-战斗计时Instant坑-CombatInstantModePatch.md)

Outputs (in Selee/images/scenes/vfx/):
  * hua_xu_wei_shi_beam.png        horizontal soft-edged white laser strip
  * hua_xu_wei_shi_orb.png         orb + radiating spikes, alpha from luminance (additive)
  * hua_xu_wei_shi_orb_bloom.png   blurred halo derived from the orb (additive, same layout)

Everything is post-processed locally so no extra credits are spent.

Usage:
  python tools/vfx/make_hua_xu_wei_shi.py --orb "<path to generated orb png>"
"""

from __future__ import annotations

import argparse
import math
import os
import tempfile

from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT_DIR = os.path.normpath(os.path.join(HERE, "..", "..", "Selee", "images", "scenes", "vfx"))


def build_beam(width: int = 512, height: int = 192) -> Image.Image:
    """A gaussian falloff laser cross-section: hot white core inside a cool white halo."""
    img = Image.new("RGBA", (width, height))
    pixels = img.load()
    mid = (height - 1) * 0.5

    for y in range(height):
        dy = y - mid

        core = math.exp(-((dy / 3.2) ** 2))
        inner = math.exp(-((dy / 13.0) ** 2)) * 0.62
        halo = math.exp(-((dy / 46.0) ** 2)) * 0.18

        # Cool white: only the halo picks up a faint blue tint.
        r = core + inner * 0.90 + halo * 0.55
        g = core + inner * 0.96 + halo * 0.78
        b = core + inner * 1.00 + halo * 1.00
        a = core + inner + halo

        col = (
            min(255, int(round(min(r, 1.0) * 255))),
            min(255, int(round(min(g, 1.0) * 255))),
            min(255, int(round(min(b, 1.0) * 255))),
            min(255, int(round(min(a, 1.0) * 255))),
        )
        for x in range(width):
            pixels[x, y] = col

    return img


def build_orb(src: str) -> tuple[Image.Image, Image.Image]:
    """Turn the black-background orb render into an additive-friendly RGBA plus a bloom copy."""
    origin = Image.open(src).convert("RGB")
    luma = origin.convert("L")

    # Alpha = luminance with a gentle gamma so the dim halo survives additive blending.
    alpha = luma.point(lambda v: int(round(255 * ((v / 255.0) ** 0.78))))
    orb = origin.convert("RGBA")
    orb.putalpha(alpha)

    bbox = alpha.point(lambda a: 255 if a > 6 else 0).getbbox()
    if bbox is not None:
        pad = 8
        bbox = (
            max(0, bbox[0] - pad),
            max(0, bbox[1] - pad),
            min(orb.width, bbox[2] + pad),
            min(orb.height, bbox[3] + pad),
        )
        orb = orb.crop(bbox)

    # Bloom keeps the same pixel layout (padded) so both sprites can share a pivot.
    pad = 96
    canvas = Image.new("RGBA", (orb.width + pad * 2, orb.height + pad * 2), (0, 0, 0, 0))
    canvas.paste(orb, (pad, pad))
    blurred = canvas.filter(ImageFilter.GaussianBlur(radius=26))
    bloom = Image.new("RGBA", blurred.size)
    bloom.putalpha(blurred.getchannel("A"))
    bloom_rgb = Image.eval(blurred.convert("RGB"), lambda v: min(255, int(v * 1.25)))
    bloom = Image.merge("RGBA", (*bloom_rgb.split(), blurred.getchannel("A")))

    return orb, bloom


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument(
        "--orb",
        default=os.path.join(tempfile.gettempdir(), "selee_vfx", "hua_xu_wei_shi_orb_src.png"),
        help="Generated orb render on a black background.",
    )
    parser.add_argument("--out-dir", default=OUT_DIR)
    args = parser.parse_args()

    os.makedirs(args.out_dir, exist_ok=True)

    beam = build_beam()
    beam_path = os.path.join(args.out_dir, "hua_xu_wei_shi_beam.png")
    beam.save(beam_path, optimize=True)

    orb, bloom = build_orb(args.orb)
    orb_path = os.path.join(args.out_dir, "hua_xu_wei_shi_orb.png")
    bloom_path = os.path.join(args.out_dir, "hua_xu_wei_shi_orb_bloom.png")
    orb.save(orb_path, optimize=True)
    bloom.save(bloom_path, optimize=True)

    for p in (beam_path, orb_path, bloom_path):
        im = Image.open(p)
        print(f"{os.path.basename(p)}: {im.size[0]}x{im.size[1]} {im.mode}")


if __name__ == "__main__":
    main()
