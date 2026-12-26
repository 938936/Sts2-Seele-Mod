"""Build the 「开启门扉」 portal textures and sound effects.

Inputs (tools/vfx/source, excluded from the PCK):
    kai_qi_men_fei_portal_raw.png
        Updream qwen-image-3.0-pro, 3:4 1K with the card art as reference: an isolated
        silver/cyan segmented oval gate with dark star vortex on black (25 credits).
    kai_qi_men_fei_open_raw.mp3
        Meowa audio sfx-generate, mechanical latch + spatial opening (2 seconds / 4 credits).
    kai_qi_men_fei_seal_raw.mp3
        Meowa audio sfx-generate, short crystalline targeting seal (1 second / 2 credits).

Outputs:
    Selee/images/scenes/vfx/kai_qi_men_fei_portal.png
        Normal-blended opaque gate interior + metallic frame, transparent outside the gate.
    Selee/images/scenes/vfx/kai_qi_men_fei_portal_bloom.png
        Same-layout additive cyan halo, derived locally without another generation call.
    Selee/audio/kai_qi_men_fei_open.wav / kai_qi_men_fei_seal.wav
        Filtered, trimmed 16-bit mono 44.1 kHz PCM WAV mixes with smooth tails.

Usage:
    python tools/vfx/make_kai_qi_men_fei.py
"""

from __future__ import annotations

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
STEM = "kai_qi_men_fei"


def smoothstep(edge0, edge1, value):
    edge0 = np.asarray(edge0)
    edge1 = np.asarray(edge1)
    denominator = edge1 - edge0
    safe = np.where(np.abs(denominator) > 1e-9, denominator, 1.0)
    t = np.where(np.abs(denominator) > 1e-9, (value - edge0) / safe, 0.0)
    t = np.clip(t, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def to_image(rgb: np.ndarray, alpha: np.ndarray) -> Image.Image:
    rgba = np.dstack([np.clip(rgb, 0.0, 1.0), np.clip(alpha, 0.0, 1.0)])
    return Image.fromarray((rgba * 255.0 + 0.5).astype(np.uint8), "RGBA")


def process_portal() -> None:
    source = Image.open(SRC_DIR / f"{STEM}_portal_raw.png").convert("RGB")
    raw = np.asarray(source, dtype=np.float32) / 255.0
    height, width = raw.shape[:2]
    yy, xx = np.mgrid[0:height, 0:width].astype(np.float32)

    # Luma-alpha keeps the generated side locks and faint dark-energy filaments. An additional
    # fitted outer-ellipse mask makes the doorway itself genuinely opaque instead of turning its
    # black interior transparent; the battlefield must not show through the open gate.
    luma = raw.max(axis=2)
    luminous_alpha = smoothstep(0.012, 0.52, luma) ** 0.86
    ellipse = ((xx - width * 0.500) / (width * 0.333)) ** 2 + ((yy - height * 0.482) / (height * 0.397)) ** 2
    inside = 1.0 - smoothstep(0.975, 1.015, ellipse)
    body_alpha = np.maximum(luminous_alpha, inside * 0.985)

    ys, xs = np.nonzero(body_alpha > 0.012)
    pad = 24
    y0, y1 = max(int(ys.min()) - pad, 0), min(int(ys.max()) + pad + 1, height)
    x0, x1 = max(int(xs.min()) - pad, 0), min(int(xs.max()) + pad + 1, width)
    body = to_image(raw[y0:y1, x0:x1], body_alpha[y0:y1, x0:x1])

    target_height = 920
    if body.height > target_height:
        scale = target_height / body.height
        body = body.resize((max(1, round(body.width * scale)), target_height), Image.Resampling.LANCZOS)

    border = 56
    canvas = Image.new("RGBA", (body.width + border * 2, body.height + border * 2), (0, 0, 0, 0))
    canvas.paste(body, (border, border))
    canvas.save(OUT_DIR / f"{STEM}_portal.png", optimize=True)

    # Bloom follows only the luminous metal/cyan features, never the opaque black doorway.
    luminous = to_image(raw[y0:y1, x0:x1], luminous_alpha[y0:y1, x0:x1]).resize(body.size, Image.Resampling.LANCZOS)
    glow_canvas = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    glow_canvas.paste(luminous, (border, border))
    blurred_a = glow_canvas.getchannel("A").filter(ImageFilter.GaussianBlur(17))
    blurred_rgb = glow_canvas.convert("RGB").filter(ImageFilter.GaussianBlur(21))
    bloom_a = np.clip(np.asarray(blurred_a, dtype=np.float32) / 255.0 * 1.72, 0.0, 1.0) ** 0.90
    bloom_rgb = np.asarray(blurred_rgb, dtype=np.float32) / 255.0
    cyan = np.array([0.10, 0.72, 1.0], dtype=np.float32)
    bloom_rgb = np.clip(bloom_rgb * 1.42 + cyan[None, None, :] * bloom_a[..., None] * 0.16, 0.0, 1.0)
    to_image(bloom_rgb, bloom_a).save(OUT_DIR / f"{STEM}_portal_bloom.png", optimize=True)
    print(f"portal: {canvas.size}; opaque oval interior + aligned luminous bloom")


def decode_raw(name: str) -> np.ndarray:
    decoded = miniaudio.decode_file(
        str(SRC_DIR / f"{STEM}_{name}_raw.mp3"),
        output_format=miniaudio.SampleFormat.FLOAT32,
        nchannels=1,
        sample_rate=SAMPLE_RATE,
    )
    return np.frombuffer(decoded.samples, dtype=np.float32).astype(np.float64).copy()


def fit(samples: np.ndarray, seconds: float) -> np.ndarray:
    length = int(seconds * SAMPLE_RATE)
    if len(samples) < length:
        return np.pad(samples, (0, length - len(samples)))
    return samples[:length]


def smooth_band(samples: np.ndarray, high_pass: float, low_pass: float) -> np.ndarray:
    spectrum = np.fft.rfft(samples)
    frequency = np.fft.rfftfreq(len(samples), 1.0 / SAMPLE_RATE)
    response = (1.0 - np.exp(-((frequency / high_pass) ** 4))) * np.exp(-((frequency / low_pass) ** 4))
    return np.fft.irfft(spectrum * response, n=len(samples))


def soft_bell(t: np.ndarray, start: float, frequency: float, amplitude: float, decay: float) -> np.ndarray:
    u = t - start
    positive = u > 0.0
    ue = np.where(positive, u, 0.0)
    envelope = smoothstep(0.0, 0.009, ue) * np.exp(-decay * ue)
    phase = 2.0 * np.pi * frequency * ue
    tone = np.sin(phase) + 0.065 * np.sin(2.0 * phase) * np.exp(-decay * ue)
    return np.where(positive, amplitude * envelope * tone, 0.0)


def glide(t: np.ndarray, start: float, duration: float, f0: float, f1: float, amplitude: float) -> np.ndarray:
    u = t - start
    positive = (u >= 0.0) & (u <= duration)
    ue = np.where(positive, u, 0.0)
    progress = np.clip(ue / duration, 0.0, 1.0)
    frequency = f0 + (f1 - f0) * progress * progress
    phase = 2.0 * np.pi * np.cumsum(frequency) / SAMPLE_RATE
    envelope = smoothstep(0.0, 0.035, ue) * (1.0 - smoothstep(duration * 0.70, duration, ue))
    return np.where(positive, amplitude * envelope * np.sin(phase), 0.0)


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


def build_open() -> None:
    length = 1.35
    t = np.arange(int(length * SAMPLE_RATE), dtype=np.float64) / SAMPLE_RATE
    raw = smooth_band(fit(decode_raw("open"), length), 70.0, 4800.0)
    raw *= smoothstep(0.0, 0.025, t) * (1.0 - smoothstep(0.96, 1.34, t))
    mix = 0.64 * raw
    # A restrained upward mechanical opening followed by downward spatial suction. The raw take's
    # main latch/whoosh peak is around 0.60 s, matching the gate reaching full width at 0.56 s.
    mix += glide(t, 0.025, 0.54, 118.0, 310.0, 0.048)
    mix += glide(t, 0.53, 0.54, 420.0, 92.0, 0.054)
    mix += soft_bell(t, 0.13, 740.0, 0.035, 13.0)
    mix += soft_bell(t, 0.31, 987.77, 0.040, 12.0)
    mix += soft_bell(t, 0.535, 1318.51, 0.064, 7.5)
    write_wav(AUDIO_DIR / f"{STEM}_open.wav", mix, peak=0.72, fade_in=0.008, fade_out=0.20)


def build_seal() -> None:
    length = 0.78
    t = np.arange(int(length * SAMPLE_RATE), dtype=np.float64) / SAMPLE_RATE
    raw = smooth_band(fit(decode_raw("seal"), length), 65.0, 4400.0)
    raw *= 1.0 - smoothstep(0.48, 0.77, t)
    mix = 0.56 * raw
    # Descending three-note coordinate lock, deliberately unlike the mod's ascending buff chimes.
    mix += soft_bell(t, 0.000, 880.00, 0.090, 8.8)
    mix += soft_bell(t, 0.055, 587.33, 0.075, 8.0)
    mix += soft_bell(t, 0.115, 392.00, 0.068, 7.0)
    mix += glide(t, 0.0, 0.30, 180.0, 72.0, 0.050)
    write_wav(AUDIO_DIR / f"{STEM}_seal.wav", mix, peak=0.68, fade_in=0.005, fade_out=0.16)


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    AUDIO_DIR.mkdir(parents=True, exist_ok=True)
    process_portal()
    build_open()
    build_seal()


if __name__ == "__main__":
    main()
