"""Build the 「急救训练」 VFX textures and sound effects.

Inputs (tools/vfx/source, excluded from the PCK):
    ji_jiu_xun_lian_bandage_raw.png
        Updream qwen-image-3.0-pro, 1:1 1K: one white linen bandage roll with a
        short loose ribbon and mint rim light on black (20 credits).
    ji_jiu_xun_lian_wrap_raw.mp3
        Meowa audio sfx-generate, soft linen wrapping (1 second / 2 credits).
    ji_jiu_xun_lian_heal_raw.mp3
        Meowa audio sfx-generate, gentle healing bells (1 second / 2 credits).

Outputs (Selee/images/scenes/vfx/):
    ji_jiu_xun_lian_bandage.png / _bandage_bloom.png
        Normal-blended white cloth and an aligned additive mint halo.
    ji_jiu_xun_lian_heal_cross.png
        Locally drawn rounded mint-white healing cross.
    ji_jiu_xun_lian_leaf.png
        Locally drawn mint leaf used by the first-play healing motes.

Outputs (Selee/audio/, 16-bit mono 44.1 kHz PCM WAV):
    ji_jiu_xun_lian_wrap.wav   cloth pulls and a soft protection-lock tone (~0.88s)
    ji_jiu_xun_lian_heal.wav   warm restorative chord and rising bells (~1.08s)

Usage:
    python tools/vfx/make_ji_jiu_xun_lian.py
"""

from __future__ import annotations

import sys
import wave
from pathlib import Path

import miniaudio
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SRC_DIR = ROOT / "tools" / "vfx" / "source"
OUT_DIR = ROOT / "Selee" / "images" / "scenes" / "vfx"
AUDIO_DIR = ROOT / "Selee" / "audio"
SAMPLE_RATE = 44100
STEM = "ji_jiu_xun_lian"


def smoothstep(edge0, edge1, value):
    edge0 = np.asarray(edge0)
    edge1 = np.asarray(edge1)
    denominator = edge1 - edge0
    t = np.where(
        np.abs(denominator) > 1e-9,
        (value - edge0) / np.where(np.abs(denominator) > 1e-9, denominator, 1.0),
        0.0,
    )
    t = np.clip(t, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def to_image(rgb: np.ndarray, alpha: np.ndarray) -> Image.Image:
    rgba = np.dstack([np.clip(rgb, 0.0, 1.0), np.clip(alpha, 0.0, 1.0)])
    return Image.fromarray((rgba * 255.0 + 0.5).astype(np.uint8), "RGBA")


def process_bandage() -> None:
    raw = np.asarray(Image.open(SRC_DIR / f"{STEM}_bandage_raw.png").convert("RGB"), dtype=np.float32) / 255.0
    luma = raw.max(axis=2)
    alpha = smoothstep(0.018, 0.48, luma) ** 0.82
    ys, xs = np.nonzero(alpha > 0.018)
    pad = 24
    y0, y1 = max(int(ys.min()) - pad, 0), min(int(ys.max()) + pad + 1, alpha.shape[0])
    x0, x1 = max(int(xs.min()) - pad, 0), min(int(xs.max()) + pad + 1, alpha.shape[1])
    raw = raw[y0:y1, x0:x1]
    alpha = alpha[y0:y1, x0:x1]

    # The source is lit on black. Undo the edge attenuation before normal blending so the
    # white fabric does not acquire a dark cut-out fringe in Godot.
    body_rgb = np.clip(raw / np.maximum(alpha[..., None], 0.12), 0.0, 1.0)
    body = to_image(body_rgb, alpha)
    if body.width > 720:
        scale = 720 / body.width
        body = body.resize((720, max(1, int(round(body.height * scale)))), Image.Resampling.LANCZOS)

    border = 44
    canvas = Image.new("RGBA", (body.width + border * 2, body.height + border * 2), (0, 0, 0, 0))
    canvas.paste(body, (border, border))
    canvas.save(OUT_DIR / f"{STEM}_bandage.png", optimize=True)

    a_blur = canvas.getchannel("A").filter(ImageFilter.GaussianBlur(14))
    bloom_a = np.clip(np.asarray(a_blur, dtype=np.float32) / 255.0 * 1.35, 0.0, 1.0) ** 0.94
    mint = np.array([0.32, 1.0, 0.64], dtype=np.float32)
    bloom_rgb = np.broadcast_to(mint, (*bloom_a.shape, 3)) * (0.34 + 0.40 * bloom_a[..., None])
    to_image(bloom_rgb, bloom_a).save(OUT_DIR / f"{STEM}_bandage_bloom.png", optimize=True)
    print(f"bandage: {canvas.size}")


def make_heal_cross(size: int = 128) -> None:
    scale = 4
    s = size * scale
    image = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    # Rounded cross with a broad mint rim, pale body and a small white core.
    boxes = [
        (0.36, 0.12, 0.64, 0.88),
        (0.12, 0.36, 0.88, 0.64),
    ]
    for x0, y0, x1, y1 in boxes:
        draw.rounded_rectangle(
            (int(x0 * s), int(y0 * s), int(x1 * s), int(y1 * s)),
            radius=int(0.085 * s),
            fill=(105, 255, 166, 255),
        )
    for x0, y0, x1, y1 in boxes:
        inset = int(0.026 * s)
        draw.rounded_rectangle(
            (int(x0 * s) + inset, int(y0 * s) + inset, int(x1 * s) - inset, int(y1 * s) - inset),
            radius=int(0.060 * s),
            fill=(220, 255, 229, 255),
        )
    # A soft central highlight keeps it magical rather than a flat UI icon.
    highlight = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    hd = ImageDraw.Draw(highlight)
    hd.ellipse((int(0.38 * s), int(0.38 * s), int(0.62 * s), int(0.62 * s)), fill=(255, 255, 255, 225))
    highlight = highlight.filter(ImageFilter.GaussianBlur(int(0.025 * s)))
    image = Image.alpha_composite(image, highlight)
    image.resize((size, size), Image.Resampling.LANCZOS).save(OUT_DIR / f"{STEM}_heal_cross.png", optimize=True)


def make_leaf(width: int = 64, height: int = 96) -> None:
    scale = 4
    w, h = width * scale, height * scale
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    x = (xx - (w - 1) * 0.5) / (w * 0.5)
    y = (yy - (h - 1) * 0.5) / (h * 0.5)
    # Pointed ellipse with a slightly curved centre vein.
    centre = 0.12 * np.sin((y + 1.0) * np.pi * 0.5)
    half_width = 0.52 * np.sin(np.clip((y + 1.0) * 0.5, 0.0, 1.0) * np.pi) ** 0.82
    distance = np.abs(x - centre)
    mask = 1.0 - smoothstep(half_width - 0.025, half_width + 0.025, distance)
    vein = np.exp(-((distance / 0.025) ** 2)) * mask
    side_veins = np.exp(-((np.abs(distance - 0.22 * half_width) / 0.020) ** 2)) * mask * 0.22
    white = np.clip(vein * 0.75 + side_veins, 0.0, 1.0)
    mint = np.array([0.22, 0.92, 0.48], dtype=np.float32)
    pale = np.array([0.83, 1.0, 0.83], dtype=np.float32)
    rgb = mint[None, None, :] * (1.0 - white[..., None]) + pale[None, None, :] * white[..., None]
    to_image(rgb, mask * (0.80 + 0.20 * white)).resize((width, height), Image.Resampling.LANCZOS).save(
        OUT_DIR / f"{STEM}_leaf.png", optimize=True
    )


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


def smooth_band(x: np.ndarray, high_pass: float, low_pass: float) -> np.ndarray:
    spectrum = np.fft.rfft(x)
    frequency = np.fft.rfftfreq(len(x), 1.0 / SAMPLE_RATE)
    response = (1.0 - np.exp(-((frequency / high_pass) ** 4))) * np.exp(-((frequency / low_pass) ** 4))
    return np.fft.irfft(spectrum * response, n=len(x))


def band_noise(t: np.ndarray, low: float, high: float, seed: int) -> np.ndarray:
    rng = np.random.default_rng(seed)
    noise = rng.standard_normal(len(t))
    spectrum = np.fft.rfft(noise)
    frequency = np.fft.rfftfreq(len(t), 1.0 / SAMPLE_RATE)
    response = smoothstep(low * 0.55, low, frequency) * (1.0 - smoothstep(high, high * 1.8, frequency))
    shaped = np.fft.irfft(spectrum * response, n=len(t))
    return shaped / (np.sqrt(np.mean(shaped * shaped)) + 1e-9)


def soft_bell(t: np.ndarray, start: float, frequency: float, amplitude: float, decay: float, attack: float = 0.012) -> np.ndarray:
    u = t - start
    positive = u > 0.0
    ue = np.where(positive, u, 0.0)
    envelope = smoothstep(0.0, attack, ue) * np.exp(-decay * ue)
    phase = 2.0 * np.pi * frequency * ue
    tone = np.sin(phase) + 0.075 * np.sin(2.0 * phase) * np.exp(-decay * ue)
    return np.where(positive, amplitude * envelope * tone, 0.0)


def soft_pad(t: np.ndarray, frequency: float, start: float, attack: float, release_start: float, release: float, amplitude: float) -> np.ndarray:
    envelope = smoothstep(start, start + attack, t) * (1.0 - smoothstep(release_start, release_start + release, t))
    a = np.sin(2.0 * np.pi * frequency * 0.9988 * t)
    b = np.sin(2.0 * np.pi * frequency * 1.0012 * t + 0.7)
    return amplitude * envelope * (a + b) * 0.55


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


def build_wrap() -> None:
    length = 0.88
    t = np.arange(int(length * SAMPLE_RATE), dtype=np.float64) / SAMPLE_RATE
    raw = smooth_band(fit(decode_raw("wrap"), length), 110.0, 3300.0)
    raw *= smoothstep(0.0, 0.035, t) * (1.0 - smoothstep(0.64, 0.86, t))
    mix = 0.46 * raw

    # Two cloth pulls during the orbit and a soft fixed-in-place tone at 0.50 s.
    for start, duration, amplitude, seed in ((0.08, 0.19, 0.052, 11), (0.29, 0.18, 0.058, 17)):
        u = np.clip((t - start) / duration, 0.0, 1.0)
        env = np.sin(np.pi * u) ** 1.4 * ((t >= start) & (t <= start + duration))
        mix += amplitude * band_noise(t, 280.0, 2400.0, seed) * env
    mix += soft_pad(t, 196.00, 0.03, 0.12, 0.60, 0.24, 0.050)  # G3 warm cloth body
    mix += soft_pad(t, 293.66, 0.04, 0.14, 0.62, 0.22, 0.040)  # D4
    mix += soft_bell(t, 0.49, 523.25, 0.105, 6.0, attack=0.016)  # C5 protection lock
    mix += soft_bell(t, 0.51, 783.99, 0.060, 6.8, attack=0.014)  # G5
    write_wav(AUDIO_DIR / f"{STEM}_wrap.wav", mix, peak=0.58, fade_in=0.009, fade_out=0.16)


def build_heal() -> None:
    length = 1.08
    t = np.arange(int(length * SAMPLE_RATE), dtype=np.float64) / SAMPLE_RATE
    raw = smooth_band(fit(decode_raw("heal"), length), 120.0, 3400.0)
    raw *= smoothstep(0.0, 0.014, t) * np.exp(-2.8 * t)
    mix = 0.24 * raw
    mix += soft_pad(t, 261.63, 0.00, 0.025, 0.54, 0.50, 0.115)  # C4 restorative warmth
    mix += soft_pad(t, 329.63, 0.00, 0.035, 0.56, 0.48, 0.095)  # E4
    mix += soft_pad(t, 392.00, 0.00, 0.045, 0.58, 0.46, 0.075)  # G4
    for start, frequency, amplitude, decay in (
        (0.000, 523.25, 0.18, 3.4),   # C5
        (0.035, 659.25, 0.15, 3.5),   # E5
        (0.080, 783.99, 0.13, 3.7),   # G5
        (0.155, 1046.50, 0.10, 4.1),  # C6
        (0.265, 1318.51, 0.055, 4.8), # E6 rising healing sparkle
    ):
        mix += soft_bell(t, start, frequency, amplitude, decay, attack=0.018)
    write_wav(AUDIO_DIR / f"{STEM}_heal.wav", mix, peak=0.56, fade_in=0.008, fade_out=0.24)


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    AUDIO_DIR.mkdir(parents=True, exist_ok=True)
    process_bandage()
    make_heal_cross()
    make_leaf()
    build_wrap()
    build_heal()


if __name__ == "__main__":
    main()
