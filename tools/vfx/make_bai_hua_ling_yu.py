"""Build the "白花领域" VFX textures and sound effects.

Inputs (tools/vfx/source, excluded from the PCK):
    bai_hua_ling_yu_orb_raw.png     Updream (qwen-image-3.0-pro, 1:1 1K) violet-cyan quantum orb
                                    on a dark background
    bai_hua_ling_yu_flower_raw.png  Updream (qwen-image-3.0-pro, 1:1 1K) single white five-petal
                                    flower with a golden center on pure black
    bai_hua_ling_yu_{cast,bless}_raw.mp3
                                    first Meowa audio sfx-generate take. Kept as source history;
                                    the 2026-12-24 revision resynthesises both clips locally because
                                    the AI takes were too bright / noisy (centroid 6-8 kHz).

Outputs (Selee/images/scenes/vfx/):
    bai_hua_ling_yu_orb.png         additive quantum orb, same canvas as its bloom
    bai_hua_ling_yu_orb_bloom.png   blurred halo layer aligned with the orb
    bai_hua_ling_yu_flower.png      white flower, straight alpha + true colour (normal blending)
    bai_hua_ling_yu_flower_glow.png icy-blue halo of the same flower (additive, same canvas)
    bai_hua_ling_yu_petal.png       one white petal cut from the flower (drifting petals)
    bai_hua_ling_yu_ray.png         tapered cyan-white ray for the light fan around the orb (local)

Outputs (Selee/audio/, 16-bit mono PCM WAV, soft revision, 0 extra credits):
    bai_hua_ling_yu_cast.wav        gentle warm pad + soft chime arpeggio + faint low-passed air
                                    (~1.05s, chimes rise toward the 0.82s bloom)
    bai_hua_ling_yu_bless.wav       soft crystal bell chord + warm energy bloom + faint air
                                    (~1.25s, transient at t=0)

    python tools/vfx/make_bai_hua_ling_yu.py
"""

from __future__ import annotations

import sys
import wave
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SRC_DIR = ROOT / "tools" / "vfx" / "source"
OUT_DIR = ROOT / "Selee" / "images" / "scenes" / "vfx"
AUDIO_DIR = ROOT / "Selee" / "audio"
SAMPLE_RATE = 44100


def smoothstep(edge0: float, edge1: float, value: np.ndarray) -> np.ndarray:
    t = np.clip((value - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def to_image(rgb: np.ndarray, alpha: np.ndarray) -> Image.Image:
    rgba = np.dstack([np.clip(rgb, 0.0, 1.0), np.clip(alpha, 0.0, 1.0)])
    return Image.fromarray((rgba * 255.0 + 0.5).astype(np.uint8), "RGBA")


def crop_to_content(rgb: np.ndarray, alpha: np.ndarray, threshold: float, pad: int) -> tuple[np.ndarray, np.ndarray]:
    ys, xs = np.nonzero(alpha > threshold)
    y0, y1 = max(int(ys.min()) - pad, 0), min(int(ys.max()) + pad + 1, alpha.shape[0])
    x0, x1 = max(int(xs.min()) - pad, 0), min(int(xs.max()) + pad + 1, alpha.shape[1])
    return rgb[y0:y1, x0:x1], alpha[y0:y1, x0:x1]


def process_orb() -> None:
    rgb = np.asarray(Image.open(SRC_DIR / "bai_hua_ling_yu_orb_raw.png").convert("RGB"), dtype=np.float32) / 255.0
    luma = rgb.max(axis=2)

    # The render has a very dark navy backdrop; cut it completely and keep the bright orb + flare.
    alpha = smoothstep(0.075, 0.78, luma) ** 0.92
    rgb, alpha = crop_to_content(rgb, alpha, threshold=0.025, pad=20)

    body = to_image(rgb, alpha)
    longest = max(body.size)
    if longest > 760:
        scale = 760.0 / longest
        body = body.resize((int(round(body.width * scale)), int(round(body.height * scale))), Image.Resampling.LANCZOS)

    pad = 56
    canvas = Image.new("RGBA", (body.width + pad * 2, body.height + pad * 2), (0, 0, 0, 0))
    canvas.paste(body, (pad, pad))

    blurred = canvas.filter(ImageFilter.GaussianBlur(radius=24.0))
    bloom_rgb = Image.eval(blurred.convert("RGB"), lambda v: min(255, int(v * 1.45)))
    bloom = Image.merge("RGBA", (*bloom_rgb.split(), blurred.getchannel("A")))

    canvas.save(OUT_DIR / "bai_hua_ling_yu_orb.png", optimize=True)
    bloom.save(OUT_DIR / "bai_hua_ling_yu_orb_bloom.png", optimize=True)
    print(f"orb: body {canvas.size}, bloom {bloom.size}")


def process_flower() -> None:
    rgb = np.asarray(Image.open(SRC_DIR / "bai_hua_ling_yu_flower_raw.png").convert("RGB"), dtype=np.float32) / 255.0
    luma = rgb.max(axis=2)

    # White petals are bright, the golden heart is warm; black backdrop becomes transparent.
    coverage = smoothstep(0.045, 0.60, luma)
    true_rgb = np.clip(rgb / np.maximum(coverage, 0.16)[..., None], 0.0, 1.0)
    true_rgb, coverage = crop_to_content(true_rgb, coverage, threshold=0.02, pad=10)

    # Square canvas, content resized to 360px and centred on a 416px canvas with 28px padding.
    height, width = coverage.shape
    side = max(height, width)
    square_rgb = np.zeros((side, side, 3), dtype=np.float32)
    square_alpha = np.zeros((side, side), dtype=np.float32)
    top = (side - height) // 2
    left = (side - width) // 2
    square_rgb[top : top + height, left : left + width] = true_rgb
    square_alpha[top : top + height, left : left + width] = coverage
    body = to_image(square_rgb, square_alpha).resize((360, 360), Image.Resampling.LANCZOS)

    pad = 28
    canvas = Image.new("RGBA", (360 + pad * 2, 360 + pad * 2), (0, 0, 0, 0))
    canvas.paste(body, (pad, pad))
    canvas.save(OUT_DIR / "bai_hua_ling_yu_flower.png", optimize=True)

    # Same canvas halo: blur body alpha / RGB in place, tint icy blue, keep content aligned.
    alpha_blur = canvas.getchannel("A").filter(ImageFilter.GaussianBlur(radius=15.0))
    rgb_blur = canvas.convert("RGB").filter(ImageFilter.GaussianBlur(radius=20.0))
    glow_a = np.asarray(alpha_blur, dtype=np.float32) / 255.0
    glow_a = np.clip(glow_a * 1.7, 0.0, 1.0) ** 0.92
    glow_rgb = np.asarray(rgb_blur, dtype=np.float32) / 255.0
    glow_rgb = np.clip(glow_rgb / np.maximum(glow_a[..., None], 0.10), 0.0, 1.0)
    tint = np.array([0.62, 0.86, 1.0], dtype=np.float32)
    glow_rgb = np.clip(glow_rgb * 0.40 + tint * 0.60, 0.0, 1.0)
    glow = to_image(glow_rgb, glow_a)
    glow.save(OUT_DIR / "bai_hua_ling_yu_flower_glow.png", optimize=True)
    print(f"flower: body {canvas.size}, glow {glow.size}")

    # Cut the top petal out of the raw render for the drifting petals. A traced polygon removes
    # the golden heart and the neighbouring petals so only one clean white petal remains.
    raw_image = Image.open(SRC_DIR / "bai_hua_ling_yu_flower_raw.png").convert("RGB")
    raw_rgb = np.asarray(raw_image, dtype=np.float32) / 255.0
    petal_rgb = raw_rgb[76:596, 440:900]
    p_luma = petal_rgb.max(axis=2)
    p_alpha = smoothstep(0.05, 0.58, p_luma)

    mask = Image.new("L", raw_image.size, 0)
    from PIL import ImageDraw

    ImageDraw.Draw(mask).polygon(
        [
            (662, 96), (742, 104), (818, 158), (858, 238), (876, 330),
            (862, 420), (812, 498), (746, 526), (700, 554), (630, 554),
            (582, 526), (520, 492), (466, 416), (442, 332), (456, 236),
            (506, 158), (578, 108),
        ],
        fill=255,
    )
    mask = mask.filter(ImageFilter.GaussianBlur(5.0))
    mask_arr = np.asarray(mask, dtype=np.float32)[76:596, 440:900] / 255.0
    p_alpha *= mask_arr

    p_true = np.clip(petal_rgb / np.maximum(p_alpha, 0.16)[..., None], 0.0, 1.0)
    # Push the petal edges very slightly icy blue so it reads against bright battle backgrounds.
    p_true = np.clip(p_true * np.array([0.94, 0.97, 1.0], dtype=np.float32), 0.0, 1.0)
    p_true, p_alpha = crop_to_content(p_true, p_alpha, threshold=0.03, pad=6)
    petal = to_image(p_true, p_alpha)
    petal_h = 160
    petal_w = max(1, int(round(petal.width * petal_h / petal.height)))
    petal = petal.resize((petal_w, petal_h), Image.Resampling.LANCZOS)
    petal.save(OUT_DIR / "bai_hua_ling_yu_petal.png", optimize=True)
    print(f"petal: {petal.size}")


def make_ray(width: int = 256, height: int = 64) -> Image.Image:
    """Tapered horizontal white-cyan ray, brightest at the left (orb) and fading to the right."""
    ys, xs = np.mgrid[0:height, 0:width].astype(np.float32)
    x = xs / (width - 1)
    y = (ys - (height - 1) * 0.5) / ((height - 1) * 0.5)

    # Width tapers from fat near the orb to a needle tip.
    half_width = 0.30 * (1.0 - 0.80 * x) + 0.025
    v = y / half_width
    core = np.exp(-((v * 1.55) ** 2))
    halo = np.exp(-(v ** 2)) * 0.55
    envelope = (1.0 - x) ** 1.35 * smoothstep(0.0, 0.06, x) * (0.55 + 0.45 * (1.0 - x))

    value = np.clip((core * 0.95 + halo * 0.45) * envelope, 0.0, 1.0)
    white = np.clip(core * envelope * 1.25, 0.0, 1.0) ** 1.4
    cyan = np.array([0.45, 0.85, 1.0], dtype=np.float32)
    pale = np.array([0.95, 0.99, 1.0], dtype=np.float32)
    rgb = np.clip(cyan[None, None, :] * (1.0 - white[..., None]) + pale[None, None, :] * white[..., None], 0.0, 1.0)
    return to_image(rgb, value)


def soft_bell(t: np.ndarray, start: float, freq: float, amp: float, decay: float, *, attack: float = 0.016, harm2: float = 0.10, harm3: float = 0.025) -> np.ndarray:
    """Soft glass/harp bell: smooth attack, nearly sine body, weak quickly-dying upper partials."""
    u = t - start
    pos = u > 0.0
    ue = np.where(pos, u, 0.0)
    env = smoothstep(0.0, attack, ue) * np.exp(-decay * ue)
    ph = 2.0 * np.pi * freq * ue
    body = (
        np.sin(ph)
        + harm2 * np.sin(2.0 * ph) * np.exp(-1.5 * decay * ue)
        + harm3 * np.sin(3.0 * ph) * np.exp(-2.2 * decay * ue)
    )
    return np.where(pos, amp * env * body, 0.0)


def soft_pad(t: np.ndarray, freq: float, start: float, attack: float, release_start: float, release: float, amp: float) -> np.ndarray:
    """Warm two-voice sine pad with a slow swell and a gentle release; no harmonics / noise."""
    env = smoothstep(start, start + attack, t) * (1.0 - smoothstep(release_start, release_start + release, t))
    vib = 0.0012 * np.sin(2.0 * np.pi * 3.6 * t)
    voice_a = np.sin(2.0 * np.pi * freq * 0.9988 * t + vib)
    voice_b = np.sin(2.0 * np.pi * freq * 1.0012 * t + 0.8 + vib)
    return amp * env * (voice_a + voice_b) * 0.5


def soft_air(t: np.ndarray, peak: float, end: float, amp: float, cutoff: float, seed: int) -> np.ndarray:
    """Very quiet low-passed 'breath' bed: FFT-shaped noise with no hiss and a slow swell."""
    rng = np.random.default_rng(seed)
    noise = rng.standard_normal(len(t))
    spec = np.fft.rfft(noise)
    f = np.fft.rfftfreq(len(t), 1.0 / SAMPLE_RATE)
    # Remove rumble below ~140 Hz and roll off steeply above the cutoff (3rd-order-ish).
    mag = (f / (f + 140.0)) / (1.0 + (f / cutoff) ** 3.0)
    shaped = np.fft.irfft(spec * mag, n=len(t))
    shaped /= np.sqrt(np.mean(shaped * shaped)) + 1e-9
    env = smoothstep(0.0, max(peak, 1e-4), t) * (1.0 - smoothstep(peak, end, t))
    return amp * env * shaped


def write_wav(path: Path, samples: np.ndarray, peak: float, fade_in: float, fade_out: float) -> None:
    data = samples.astype(np.float32).copy()
    fade_in_n = min(len(data), max(1, int(fade_in * SAMPLE_RATE)))
    fade_out_n = min(len(data), max(1, int(fade_out * SAMPLE_RATE)))
    data[:fade_in_n] *= np.linspace(0.0, 1.0, fade_in_n, dtype=np.float32)
    data[-fade_out_n:] *= np.linspace(1.0, 0.0, fade_out_n, dtype=np.float32)
    max_abs = float(np.max(np.abs(data)))
    if max_abs > 1e-6:
        data *= peak / max_abs
    pcm = (np.clip(data, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(SAMPLE_RATE)
        wav.writeframes(pcm.tobytes())


def build_cast() -> None:
    """Gentle flower-field opening: warm E4/B4 pad, soft rising E-major chimes, faint air."""
    length = 1.08
    n = int(length * SAMPLE_RATE)
    t = np.arange(n, dtype=np.float64) / SAMPLE_RATE
    mix = np.zeros(n, dtype=np.float64)

    mix += soft_pad(t, 164.81, 0.00, 0.14, 0.30, 0.62, 0.09)   # E3 warmth
    mix += soft_pad(t, 329.63, 0.00, 0.16, 0.38, 0.64, 0.15)   # E4
    mix += soft_pad(t, 493.88, 0.02, 0.18, 0.40, 0.60, 0.10)   # B4

    # Rising soft chimes leading the ear up to the 0.82s bloom frame.
    for start, freq, amp, decay in (
        (0.06, 659.25, 0.22, 3.4),    # E5
        (0.19, 830.61, 0.20, 3.2),    # G#5
        (0.32, 987.77, 0.20, 3.0),    # B5
        (0.45, 1318.51, 0.23, 2.7),   # E6
    ):
        mix += soft_bell(t, start, freq, amp, decay, attack=0.022)

    mix += soft_air(t, peak=0.40, end=1.02, amp=0.105, cutoff=1500.0, seed=11)
    write_wav(AUDIO_DIR / "bai_hua_ling_yu_cast.wav", mix, peak=0.62, fade_in=0.012, fade_out=0.34)
    peak_t = float(np.argmax(np.abs(mix))) / SAMPLE_RATE
    print(f"cast sfx: {length:.2f}s peak at {peak_t:.3f}s (soft local synthesis)")


def build_bless() -> None:
    """Soft blessing: mellow E-major bell chord, warm 110->156 Hz bloom, quiet sparkles, faint air."""
    length = 1.28
    n = int(length * SAMPLE_RATE)
    t = np.arange(n, dtype=np.float64) / SAMPLE_RATE
    mix = np.zeros(n, dtype=np.float64)

    # Warm energy bloom (energy gain body): slow 110 -> 156 Hz rise, soft attack, no click.
    glide = 110.0 + 46.0 * smoothstep(0.0, 0.24, t)
    phase = 2.0 * np.pi * np.cumsum(glide) / SAMPLE_RATE
    bloom_env = smoothstep(0.0, 0.010, t) * np.exp(-4.6 * t)
    mix += 0.20 * bloom_env * (np.sin(phase) + 0.10 * np.sin(2.0 * phase) * np.exp(-4.0 * t))

    # Warm pad bed that holds the chord together and fades out with the card tail.
    mix += soft_pad(t, 329.63, 0.00, 0.04, 0.42, 0.74, 0.15)   # E4
    mix += soft_pad(t, 493.88, 0.01, 0.05, 0.46, 0.72, 0.11)   # B4

    # Mellow bell chord spread over 36 ms so the onset feels rounded, not sharp.
    for start, freq, amp, decay in (
        (0.000, 659.25, 0.26, 2.3),    # E5
        (0.012, 987.77, 0.20, 2.2),    # B5
        (0.024, 1318.51, 0.14, 2.5),   # E6
        (0.036, 1661.22, 0.065, 3.0),  # G#6
    ):
        mix += soft_bell(t, start, freq, amp, decay, attack=0.014, harm2=0.10, harm3=0.022)

    # Quiet sparkles answering the flowers.
    for start, freq, amp, decay in (
        (0.13, 880.00, 0.070, 5.0),    # A5
        (0.21, 1108.73, 0.060, 5.5),   # C#6
        (0.30, 1318.51, 0.045, 6.0),   # E6
    ):
        mix += soft_bell(t, start, freq, amp, decay, attack=0.018, harm2=0.06, harm3=0.015)

    mix += soft_air(t, peak=0.14, end=1.05, amp=0.065, cutoff=1400.0, seed=23)
    write_wav(AUDIO_DIR / "bai_hua_ling_yu_bless.wav", mix, peak=0.60, fade_in=0.004, fade_out=0.36)
    peak_t = float(np.argmax(np.abs(mix))) / SAMPLE_RATE
    print(f"bless sfx: {length:.2f}s peak at {peak_t:.3f}s (soft local synthesis)")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    AUDIO_DIR.mkdir(parents=True, exist_ok=True)
    process_orb()
    process_flower()
    ray = make_ray()
    ray.save(OUT_DIR / "bai_hua_ling_yu_ray.png", optimize=True)
    print(f"ray: {ray.size}")
    build_cast()
    build_bless()


if __name__ == "__main__":
    main()
