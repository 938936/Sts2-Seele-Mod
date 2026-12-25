"""Build the 「点水惊涟」 VFX textures and sound effects.

Inputs (tools/vfx/source, excluded from the PCK):
    dian_shui_jing_lian_splash_raw.png
        Updream qwen-image-3.0-pro, 1:1 1K: cyan/violet splash crown and elliptical
        water ripples on pure black (20 credits).
    dian_shui_jing_lian_cast_raw.mp3
        Meowa audio sfx-generate, one delicate water-drop tap (1 second / 2 credits).
    dian_shui_jing_lian_ripple_raw.mp3
        Meowa audio sfx-generate, water ripple and crystalline chimes (2 seconds / 4 credits).

Outputs (Selee/images/scenes/vfx/):
    dian_shui_jing_lian_splash.png / _splash_bloom.png
        Additive splash crown + aligned halo, derived locally from the black-background render.
    dian_shui_jing_lian_drop.png
        Small luminous falling droplet, drawn locally.
    dian_shui_jing_lian_bubble.png
        Small rim-lit water bubble, drawn locally.

Outputs (Selee/audio/, 16-bit mono 44.1 kHz PCM WAV):
    dian_shui_jing_lian_cast.wav
        Descending shimmer whose water-drop transient lands at about 0.26 s.
    dian_shui_jing_lian_ripple.wav
        Immediate soft water bloom, then three crystalline return-to-hand chimes.

Usage:
    python tools/vfx/make_dian_shui_jing_lian.py
"""

from __future__ import annotations

import math
import sys
import wave
from pathlib import Path

import miniaudio
import numpy as np
from PIL import Image, ImageFilter

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SRC_DIR = ROOT / "tools" / "vfx" / "source"
OUT_DIR = ROOT / "Selee" / "images" / "scenes" / "vfx"
AUDIO_DIR = ROOT / "Selee" / "audio"
SAMPLE_RATE = 44100
STEM = "dian_shui_jing_lian"


def smoothstep(edge0, edge1, value):
    edge0 = np.asarray(edge0)
    edge1 = np.asarray(edge1)
    denominator = edge1 - edge0
    t = np.where(np.abs(denominator) > 1e-9, (value - edge0) / np.where(np.abs(denominator) > 1e-9, denominator, 1.0), 0.0)
    t = np.clip(t, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def to_image(rgb: np.ndarray, alpha: np.ndarray) -> Image.Image:
    rgba = np.dstack([np.clip(rgb, 0.0, 1.0), np.clip(alpha, 0.0, 1.0)])
    return Image.fromarray((rgba * 255.0 + 0.5).astype(np.uint8), "RGBA")


def process_splash() -> None:
    raw = np.asarray(Image.open(SRC_DIR / f"{STEM}_splash_raw.png").convert("RGB"), dtype=np.float32) / 255.0
    luma = raw.max(axis=2)
    alpha = smoothstep(0.018, 0.58, luma) ** 0.86
    ys, xs = np.nonzero(alpha > 0.018)
    pad = 24
    y0, y1 = max(int(ys.min()) - pad, 0), min(int(ys.max()) + pad + 1, alpha.shape[0])
    x0, x1 = max(int(xs.min()) - pad, 0), min(int(xs.max()) + pad + 1, alpha.shape[1])
    body = to_image(raw[y0:y1, x0:x1], alpha[y0:y1, x0:x1])

    if body.width > 900:
        scale = 900 / body.width
        body = body.resize((900, max(1, int(round(body.height * scale)))), Image.Resampling.LANCZOS)

    border = 52
    canvas = Image.new("RGBA", (body.width + border * 2, body.height + border * 2), (0, 0, 0, 0))
    canvas.paste(body, (border, border))
    canvas.save(OUT_DIR / f"{STEM}_splash.png", optimize=True)

    a_blur = canvas.getchannel("A").filter(ImageFilter.GaussianBlur(18))
    rgb_blur = canvas.convert("RGB").filter(ImageFilter.GaussianBlur(23))
    bloom_a = np.clip(np.asarray(a_blur, dtype=np.float32) / 255.0 * 1.65, 0.0, 1.0) ** 0.94
    bloom_rgb = np.asarray(rgb_blur, dtype=np.float32) / 255.0
    tint = np.array([0.28, 0.48, 1.0], dtype=np.float32)
    bloom_rgb = np.clip(bloom_rgb * 1.38 + tint[None, None, :] * (0.12 * bloom_a[..., None]), 0.0, 1.0)
    to_image(bloom_rgb, bloom_a).save(OUT_DIR / f"{STEM}_splash_bloom.png", optimize=True)
    print(f"splash: {canvas.size}; ripple baseline is approximately 75% of texture height")


def make_drop(width: int = 96, height: int = 144) -> Image.Image:
    """Luminous droplet with a narrow top, round bottom, rim light and two highlights."""
    scale = 4
    w, h = width * scale, height * scale
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    x = (xx - (w - 1) * 0.5) / (w * 0.5)
    y = (yy - (h - 1) * 0.53) / (h * 0.47)

    # A pointed top and a full round bottom, rather than a plain ellipse.
    vertical = np.clip(1.0 - smoothstep(0.94, 1.02, np.abs(y)), 0.0, 1.0)
    half_width = 0.50 * np.sqrt(np.clip(1.0 - y * y, 0.0, 1.0)) * (0.52 + 0.48 * (y + 1.0) * 0.5)
    outer = (1.0 - smoothstep(half_width - 0.012, half_width + 0.022, np.abs(x))) * vertical
    inner = (1.0 - smoothstep(half_width - 0.095, half_width - 0.035, np.abs(x))) * vertical
    mask = np.clip(outer, 0.0, 1.0)
    rim = np.clip(outer - inner, 0.0, 1.0)
    body = mask * (0.34 + 0.32 * np.clip(y + 0.5, 0.0, 1.0))
    h1 = np.exp(-((((x + 0.16) / 0.095) ** 2) + (((y + 0.24) / 0.20) ** 2)))
    h2 = np.exp(-((((x - 0.19) / 0.07) ** 2) + (((y - 0.36) / 0.065) ** 2))) * 0.65
    alpha = np.clip(body * 0.68 + rim * 0.78 + h1 + h2, 0.0, 1.0)
    white = np.clip(rim * 0.64 + h1 * 1.1 + h2, 0.0, 1.0)
    cyan = np.array([0.24, 0.69, 1.0], dtype=np.float32)
    pale = np.array([0.94, 0.98, 1.0], dtype=np.float32)
    rgb = np.clip(cyan[None, None, :] * (1.0 - white[..., None]) + pale[None, None, :] * white[..., None], 0.0, 1.0)
    return to_image(rgb, alpha).resize((width, height), Image.Resampling.LANCZOS)


def make_bubble(size: int = 96) -> Image.Image:
    s = size * 4
    yy, xx = np.mgrid[0:s, 0:s].astype(np.float32)
    x = (xx - (s - 1) * 0.5) / (s * 0.5)
    y = (yy - (s - 1) * 0.5) / (s * 0.5)
    r = np.sqrt(x * x + y * y)
    angle = np.arctan2(y, x)
    body = np.clip(1.0 - smoothstep(0.60, 0.95, r), 0.0, 1.0) ** 1.7 * 0.28
    rim = np.exp(-(((r - 0.80) / 0.070) ** 2)) * (0.72 + 0.28 * np.cos(angle + 2.0))
    h1 = np.exp(-((((x + 0.31) / 0.18) ** 2) + (((y + 0.36) / 0.12) ** 2)))
    h2 = np.exp(-((((x - 0.35) / 0.13) ** 2) + (((y - 0.34) / 0.075) ** 2))) * 0.52
    alpha = np.clip(body + rim * 0.88 + h1 * 0.95 + h2, 0.0, 1.0)
    white = np.clip(rim * 0.68 + h1 + h2, 0.0, 1.0)
    cyan = np.array([0.35, 0.75, 1.0], dtype=np.float32)
    pale = np.array([0.94, 0.99, 1.0], dtype=np.float32)
    rgb = np.clip(cyan[None, None, :] * (1.0 - white[..., None]) + pale[None, None, :] * white[..., None], 0.0, 1.0)
    return to_image(rgb, alpha).resize((size, size), Image.Resampling.LANCZOS)


# ---------------------------------------------------------------------------------------
# Audio
# ---------------------------------------------------------------------------------------

def decode_raw(name: str) -> np.ndarray:
    decoded = miniaudio.decode_file(
        str(SRC_DIR / f"{STEM}_{name}_raw.mp3"),
        output_format=miniaudio.SampleFormat.FLOAT32,
        nchannels=1,
        sample_rate=SAMPLE_RATE,
    )
    return np.frombuffer(decoded.samples, dtype=np.float32).astype(np.float64).copy()


def fit(x: np.ndarray, length: float) -> np.ndarray:
    n = int(length * SAMPLE_RATE)
    if len(x) < n:
        return np.pad(x, (0, n - len(x)))
    return x[:n]


def lowpass(x: np.ndarray, cutoff: float, order: float = 4.0) -> np.ndarray:
    spectrum = np.fft.rfft(x)
    frequency = np.fft.rfftfreq(len(x), 1.0 / SAMPLE_RATE)
    spectrum *= 1.0 / (1.0 + (frequency / cutoff) ** order)
    return np.fft.irfft(spectrum, n=len(x))


def soft_bell(t: np.ndarray, start: float, frequency: float, amplitude: float, decay: float, attack: float = 0.012) -> np.ndarray:
    u = t - start
    positive = u > 0.0
    ue = np.where(positive, u, 0.0)
    envelope = smoothstep(0.0, attack, ue) * np.exp(-decay * ue)
    phase = 2.0 * np.pi * frequency * ue
    tone = np.sin(phase) + 0.085 * np.sin(2.0 * phase) * np.exp(-decay * ue) + 0.018 * np.sin(3.0 * phase) * np.exp(-2.0 * decay * ue)
    return np.where(positive, amplitude * envelope * tone, 0.0)


def soft_pad(t: np.ndarray, frequency: float, start: float, attack: float, release_start: float, release: float, amplitude: float) -> np.ndarray:
    envelope = smoothstep(start, start + attack, t) * (1.0 - smoothstep(release_start, release_start + release, t))
    a = np.sin(2.0 * np.pi * frequency * 0.9988 * t)
    b = np.sin(2.0 * np.pi * frequency * 1.0012 * t + 0.7)
    return amplitude * envelope * (a + b) * 0.55


def bubble(t: np.ndarray, start: float, f0: float, f1: float, duration: float, amplitude: float) -> np.ndarray:
    u = t - start
    positive = (u > 0.0) & (u < duration)
    ue = np.where(positive, u, 0.0)
    glide = f0 + (f1 - f0) * np.clip(ue / duration, 0.0, 1.0) ** 0.65
    phase = 2.0 * np.pi * np.cumsum(glide) / SAMPLE_RATE
    envelope = smoothstep(0.0, duration * 0.22, ue) * (1.0 - smoothstep(duration * 0.58, duration, ue))
    return np.where(positive, amplitude * envelope * np.sin(phase), 0.0)


def band_noise(t: np.ndarray, low: float, high: float, seed: int) -> np.ndarray:
    rng = np.random.default_rng(seed)
    noise = rng.standard_normal(len(t))
    spectrum = np.fft.rfft(noise)
    frequency = np.fft.rfftfreq(len(t), 1.0 / SAMPLE_RATE)
    response = smoothstep(low * 0.55, low, frequency) * (1.0 - smoothstep(high, high * 1.8, frequency))
    shaped = np.fft.irfft(spectrum * response, n=len(t))
    return shaped / (np.sqrt(np.mean(shaped * shaped)) + 1e-9)


def write_wav(path: Path, samples: np.ndarray, peak: float, fade_in: float, fade_out: float) -> None:
    data = samples.astype(np.float64).copy()
    n_in = min(len(data), max(1, int(fade_in * SAMPLE_RATE)))
    n_out = min(len(data), max(1, int(fade_out * SAMPLE_RATE)))
    data[:n_in] *= np.linspace(0.0, 1.0, n_in)
    data[-n_out:] *= np.linspace(1.0, 0.0, n_out)
    maximum = float(np.max(np.abs(data)))
    if maximum > 1e-6:
        data *= peak / maximum
    pcm = (np.clip(data, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(SAMPLE_RATE)
        wav.writeframes(pcm.tobytes())
    report(path.name, data)


def report(name: str, samples: np.ndarray) -> None:
    spectrum = np.abs(np.fft.rfft(samples))
    frequency = np.fft.rfftfreq(len(samples), 1.0 / SAMPLE_RATE)
    energy = spectrum * spectrum
    centroid = float((spectrum * frequency).sum() / (spectrum.sum() + 1e-9))
    high = float(energy[frequency > 6000].sum() / (energy.sum() + 1e-9) * 100.0)
    print(
        f"{name}: {len(samples) / SAMPLE_RATE:.3f}s, peak={np.max(np.abs(samples)):.3f}, "
        f"peak_at={np.argmax(np.abs(samples)) / SAMPLE_RATE:.3f}s, "
        f"centroid={centroid:.0f}Hz, >6kHz={high:.2f}%"
    )


def build_cast() -> None:
    length = 0.55
    t = np.arange(int(length * SAMPLE_RATE), dtype=np.float64) / SAMPLE_RATE
    # The raw plip peaks at ~16 ms. Delay it so its transient lands at ~0.26 s, when the
    # animated droplet reaches the pond; the first quarter-second is only a falling shimmer.
    raw = np.pad(decode_raw("cast"), (int(0.24 * SAMPLE_RATE), 0))
    raw = lowpass(fit(raw, length), 3600.0)
    raw *= smoothstep(0.22, 0.25, t) * (1.0 - smoothstep(0.45, 0.54, t))
    mix = 0.54 * raw
    mix += soft_pad(t, 293.66, 0.00, 0.055, 0.20, 0.22, 0.055)  # D4 falling air body
    mix += soft_pad(t, 440.00, 0.00, 0.070, 0.20, 0.22, 0.035)
    mix += bubble(t, 0.025, 920.0, 410.0, 0.23, 0.036)
    mix += soft_bell(t, 0.245, 1174.66, 0.055, 8.5)  # D6 water-drop sparkle
    write_wav(AUDIO_DIR / f"{STEM}_cast.wav", mix, peak=0.68, fade_in=0.008, fade_out=0.075)


def build_ripple() -> None:
    length = 1.36
    t = np.arange(int(length * SAMPLE_RATE), dtype=np.float64) / SAMPLE_RATE
    # Move the raw take's 0.41 s peak close to the visual impact, then soften its bright hiss.
    source = decode_raw("ripple")
    shifted = source[int(0.34 * SAMPLE_RATE):]
    raw = lowpass(fit(shifted, length), 3800.0)
    raw *= smoothstep(0.0, 0.025, t) * (1.0 - smoothstep(0.96, 1.34, t))
    mix = 0.34 * raw

    water = band_noise(t, 120.0, 2400.0, seed=20261225)
    water *= np.exp(-t * 7.0) * smoothstep(0.0, 0.014, t)
    mix += 0.036 * water
    mix += soft_pad(t, 220.00, 0.00, 0.025, 0.32, 0.52, 0.095)
    mix += soft_pad(t, 329.63, 0.02, 0.040, 0.40, 0.56, 0.070)
    mix += bubble(t, 0.015, 310.0, 690.0, 0.20, 0.065)

    # Ripple bloom and two/three card-return chimes. These remain gentle and rounded rather
    # than turning the common skill card into a heavy attack.
    mix += soft_bell(t, 0.015, 587.33, 0.120, 4.8)   # D5
    mix += soft_bell(t, 0.120, 880.00, 0.075, 5.6)   # A5
    mix += soft_bell(t, 0.285, 1174.66, 0.100, 5.0)  # D6, draw begins around here
    mix += soft_bell(t, 0.405, 1318.51, 0.078, 5.7)  # E6
    mix += soft_bell(t, 0.515, 1760.00, 0.055, 6.4)  # A6, optional third draw
    write_wav(AUDIO_DIR / f"{STEM}_ripple.wav", mix, peak=0.74, fade_in=0.006, fade_out=0.180)


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    AUDIO_DIR.mkdir(parents=True, exist_ok=True)
    process_splash()
    make_drop().save(OUT_DIR / f"{STEM}_drop.png", optimize=True)
    make_bubble().save(OUT_DIR / f"{STEM}_bubble.png", optimize=True)
    build_cast()
    build_ripple()


if __name__ == "__main__":
    main()
