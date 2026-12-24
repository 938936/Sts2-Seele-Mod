"""Build the 「永恒=一瞬」 VFX textures and sound effects.

Inputs (kept in tools/vfx/source/):
  * Updream/qwen-image-3.0-pro: one colossal white-blue supernova starburst with a blue energy
    crescent on pure black (yong_heng_star_raw.png, 20 credits)
  * Meowa/audio sfx-generate: time-stop cast, starlight slash impact, superposition blessing,
    quantum collapse seal (four mp3 files, 12 credits total)

Outputs (in Selee/images/scenes/vfx/):
  * yong_heng_star.png        white-blue supernova (alpha from luminance, additive-friendly)
  * yong_heng_star_bloom.png  same-layout blurred halo of the supernova
  * yong_heng_shard.png       cold blue crystal shard for the frozen-clock fracture, drawn locally
  * yong_heng_glint.png       four-point cold starlight glint for particles, drawn locally

Outputs (in Selee/audio/, 16-bit mono PCM WAV so playback starts on the exact VFX frame):
  * yong_heng_cast.wav      rising time-stop swell + accelerating clock ticks + freeze click (0.62s)
  * yong_heng_impact.wav    crystalline starlight slash + deep boom, transient at t=0 (0.95s)
  * yong_heng_bless.wav     ascending superposition chimes (0.44s)
  * yong_heng_collapse.wav  inward suction + soft thud + descending chimes (0.46s)

Usage:
  python tools/vfx/make_yong_heng_yi_shun.py

Budget: Updream 20/200; Meowa 12/25 (4+4+2+2).
"""

from __future__ import annotations

import argparse
import math
import os
import wave

import miniaudio
import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
SOURCE_DIR = os.path.join(HERE, "source")
VFX_DIR = os.path.join(ROOT, "Selee", "images", "scenes", "vfx")
AUDIO_DIR = os.path.join(ROOT, "Selee", "audio")

SAMPLE_RATE = 44100


# ---------------------------------------------------------------------------
# Textures
# ---------------------------------------------------------------------------

def derive(
    src: str,
    gamma: float,
    pad: int,
    threshold: int,
    max_size: int,
    bloom_pad: int,
    bloom_blur: int,
    bloom_gain: float,
) -> tuple[Image.Image, Image.Image]:
    """Black-background render -> additive RGBA + aligned bloom on the same canvas."""
    origin = Image.open(src).convert("RGB")
    luma = origin.convert("L")
    alpha = luma.point(lambda v: int(round(255 * ((v / 255.0) ** gamma))))
    rgba = origin.convert("RGBA")
    rgba.putalpha(alpha)

    bbox = alpha.point(lambda a: 255 if a > threshold else 0).getbbox()
    if bbox is not None:
        bbox = (
            max(0, bbox[0] - pad),
            max(0, bbox[1] - pad),
            min(rgba.width, bbox[2] + pad),
            min(rgba.height, bbox[3] + pad),
        )
        rgba = rgba.crop(bbox)

    longest = max(rgba.width, rgba.height)
    if longest > max_size:
        scale = max_size / longest
        rgba = rgba.resize(
            (max(1, int(round(rgba.width * scale))), max(1, int(round(rgba.height * scale)))),
            Image.Resampling.LANCZOS,
        )

    canvas = Image.new("RGBA", (rgba.width + bloom_pad * 2, rgba.height + bloom_pad * 2), (0, 0, 0, 0))
    canvas.paste(rgba, (bloom_pad, bloom_pad))

    blurred = canvas.filter(ImageFilter.GaussianBlur(radius=bloom_blur))
    bloom_rgb = Image.eval(blurred.convert("RGB"), lambda v: min(255, int(v * bloom_gain)))
    bloom = Image.merge("RGBA", (*bloom_rgb.split(), blurred.getchannel("A")))
    return canvas, bloom


def make_shard(width: int = 72, height: int = 136) -> Image.Image:
    """Elongated cold-blue crystal shard pointing up, bright edges, soft outer halo."""
    yy, xx = np.mgrid[0:height, 0:width].astype(np.float32)
    cx = (width - 1) * 0.5
    cy = (height - 1) * 0.5
    nx = (xx - cx) / cx
    ny = (yy - cy) / cy  # -1 = tip, +1 = tail

    # Slight diagonal bend so the shard reads as a broken clock hand rather than a plain diamond.
    bend = 0.10 * np.sin((ny + 0.25) * 2.1)
    profile = np.clip(1.0 - np.abs(ny + 0.10) / 0.94, 0.0, 1.0)
    half_width = 0.66 * np.power(profile, 1.18) + 1e-4
    local = (nx - bend) / half_width
    inside = np.clip(1.0 - np.abs(local), 0.0, 1.0)
    body = np.power(inside, 0.62)

    # Bright facet on the left half and a razor edge all along the contour.
    facet = 0.55 + 0.45 * np.clip(-local, 0.0, 1.0)
    edge = np.exp(-((inside - 0.16) / 0.11) ** 2) * 0.85
    halo = np.exp(-((np.abs(local) - 1.0) ** 2) / 0.08) * np.power(profile, 1.9) * 0.35
    halo *= np.clip(np.abs(local), 1.0, 1.5) < 1.55
    value = np.clip(body * facet * 0.86 + edge + halo, 0.0, 1.0) * np.clip(profile * 3.0, 0.0, 1.0)

    red = np.clip(value * 0.62 + value ** 3 * 0.38, 0.0, 1.0)
    green = np.clip(value * 0.86 + value ** 3 * 0.14, 0.0, 1.0)
    blue = np.clip(value * 1.00, 0.0, 1.0)
    rgb = np.stack([red, green, blue], axis=-1)
    alpha = np.clip(value * 0.96, 0.0, 1.0)
    rgba = np.concatenate([rgb, alpha[..., None]], axis=-1)
    return Image.fromarray((np.clip(rgba, 0.0, 1.0) * 255).astype(np.uint8), mode="RGBA")


def make_glint(size: int = 96) -> Image.Image:
    """Four-point cold starlight glint: white core, long cardinal rays, short diagonal rays."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx = cy = (size - 1) * 0.5
    dx = (xx - cx) / cx
    dy = (yy - cy) / cy
    radius = np.sqrt(dx * dx + dy * dy)
    angle = np.arctan2(dy, dx)

    core = np.exp(-((radius / 0.19) ** 2))
    glow = np.exp(-((radius / 0.50) ** 2)) * 0.42
    rays = np.zeros_like(radius)
    for i in range(4):
        centre = i * math.pi * 0.5
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        rays = np.maximum(rays, np.exp(-((delta / 0.070) ** 2)) * np.exp(-radius / 0.62))
    for i in range(4):
        centre = i * math.pi * 0.5 + math.pi * 0.25
        delta = np.abs(np.arctan2(np.sin(angle - centre), np.cos(angle - centre)))
        rays = np.maximum(rays, np.exp(-((delta / 0.105) ** 2)) * np.exp(-radius / 0.30) * 0.50)

    value = np.clip(core + glow + rays * 0.92, 0.0, 1.0) * np.clip(1.0 - radius ** 5, 0.0, 1.0)
    red = np.clip(value * 0.68 + value ** 3 * 0.32, 0.0, 1.0)
    green = np.clip(value * 0.90 + value ** 3 * 0.10, 0.0, 1.0)
    blue = np.clip(value * 1.00, 0.0, 1.0)
    rgb = np.stack([red, green, blue], axis=-1)
    rgba = np.concatenate([rgb, value[..., None]], axis=-1)
    return Image.fromarray((np.clip(rgba, 0.0, 1.0) * 255).astype(np.uint8), mode="RGBA")


# ---------------------------------------------------------------------------
# Audio
# ---------------------------------------------------------------------------

def load_mono(path: str) -> np.ndarray:
    decoded = miniaudio.decode_file(
        path,
        output_format=miniaudio.SampleFormat.SIGNED16,
        nchannels=1,
        sample_rate=SAMPLE_RATE,
    )
    return np.frombuffer(decoded.samples, dtype=np.int16).astype(np.float32) / 32768.0


def fit(sig: np.ndarray, seconds: float) -> np.ndarray:
    n = int(seconds * SAMPLE_RATE)
    if len(sig) >= n:
        return sig[:n].copy()
    return np.pad(sig, (0, n - len(sig)))


def envelope(n: int, attack: float, decay: float | None = None) -> np.ndarray:
    t = np.arange(n, dtype=np.float32) / SAMPLE_RATE
    env = np.clip(t / max(attack, 1e-4), 0.0, 1.0)
    if decay is not None:
        env *= np.exp(-t / decay)
    return env.astype(np.float32)


def chime(length: float, freq: float, start: float, decay: float, gain: float) -> np.ndarray:
    """Soft crystalline bell partial: fundamental + two inharmonic overtones."""
    n = int(length * SAMPLE_RATE)
    t = np.arange(n, dtype=np.float32) / SAMPLE_RATE
    local = np.clip(t - start, 0.0, None)
    attack = np.clip(local / 0.008, 0.0, 1.0)
    ring = np.exp(-local / decay) * (t >= start)
    wave_ = (
        np.sin(2 * math.pi * freq * local)
        + 0.42 * np.sin(2 * math.pi * freq * 2.01 * local)
        + 0.20 * np.sin(2 * math.pi * freq * 3.02 * local)
    )
    return (wave_ * attack * ring * gain).astype(np.float32)


def chirp(length: float, f0: float, f1: float, gain: float, attack: float, decay: float) -> np.ndarray:
    n = int(length * SAMPLE_RATE)
    t = np.arange(n, dtype=np.float32) / SAMPLE_RATE
    u = np.clip(t / max(length, 1e-4), 0.0, 1.0)
    freq = f0 * np.power(f1 / f0, u)
    phase = 2 * math.pi * np.cumsum(freq) / SAMPLE_RATE
    return (np.sin(phase) * envelope(n, attack, decay) * gain).astype(np.float32)


def tick(length: float, freq: float, gain: float) -> np.ndarray:
    n = int(length * SAMPLE_RATE)
    t = np.arange(n, dtype=np.float32) / SAMPLE_RATE
    body = np.sin(2 * math.pi * freq * t) * np.exp(-t / 0.0045)
    noise = np.random.default_rng(7).standard_normal(n).astype(np.float32) * np.exp(-t / 0.0018) * 0.5
    return ((body + noise) * gain).astype(np.float32)


def place(target: np.ndarray, sample: np.ndarray, start: float, gain: float = 1.0) -> None:
    i = int(start * SAMPLE_RATE)
    n = min(len(sample), len(target) - i)
    if n > 0:
        target[i : i + n] += sample[:n] * gain


def write_wav(path: str, samples: np.ndarray, peak: float, fade_in: float, fade_out: float) -> None:
    data = samples.astype(np.float32).copy()
    fade_in_n = min(len(data), max(1, int(fade_in * SAMPLE_RATE)))
    fade_out_n = min(len(data), max(1, int(fade_out * SAMPLE_RATE)))
    data[:fade_in_n] *= np.linspace(0.0, 1.0, fade_in_n, dtype=np.float32)
    data[-fade_out_n:] *= np.linspace(1.0, 0.0, fade_out_n, dtype=np.float32)
    max_abs = float(np.max(np.abs(data)))
    if max_abs > 1e-6:
        data *= peak / max_abs
    pcm = (np.clip(data, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(path, "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(SAMPLE_RATE)
        wav.writeframes(pcm.tobytes())


def build_audio(args: argparse.Namespace) -> None:
    rng = np.random.default_rng(20261223)

    # --- Cast: rising time-stop swell, accelerating clock ticks, freeze click at the end. ---
    length = 0.62
    n = int(length * SAMPLE_RATE)
    cast = fit(load_mono(args.sfx_cast), length) * 0.72
    t = np.arange(n, dtype=np.float32) / SAMPLE_RATE
    # Deep rising sub drone that sucks the air out of the scene.
    sub_freq = 46.0 * np.power(128.0 / 46.0, np.clip(t / 0.52, 0.0, 1.0))
    sub_phase = 2 * math.pi * np.cumsum(sub_freq) / SAMPLE_RATE
    sub_env = np.power(np.clip(t / 0.50, 0.0, 1.0), 1.6) * np.clip((length - t) / 0.06, 0.0, 1.0)
    cast += (np.sin(sub_phase) * sub_env * 0.36).astype(np.float32)
    # Rising shimmer glissando.
    shimmer = chirp(length, 660.0, 2640.0, 0.075, attack=0.18, decay=None)
    shimmer *= np.clip(np.clip(t / 0.50, 0.0, 1.0) ** 2.2, 0.0, 1.0)
    cast += shimmer
    # Accelerating clockwork ticks (the last one is the freeze lock).
    for start, freq, gain in (
        (0.07, 1850.0, 0.16),
        (0.22, 1950.0, 0.19),
        (0.34, 2050.0, 0.23),
        (0.42, 2150.0, 0.27),
        (0.475, 2300.0, 0.32),
        (0.505, 3200.0, 0.40),
    ):
        place(cast, tick(0.045, freq, gain), start)
    # Two glassy notes rising toward the freeze.
    place(cast, chime(length, 1318.5, 0.10, 0.12, 0.10), 0.0)
    place(cast, chime(length, 1975.5, 0.24, 0.12, 0.11), 0.0)
    place(cast, chime(length, 2637.0, 0.38, 0.12, 0.10), 0.0)
    cast *= np.clip(t / 0.05, 0.0, 1.0)
    write_wav(os.path.join(args.audio_dir, "yong_heng_cast.wav"), cast, peak=0.80, fade_in=0.03, fade_out=0.09)

    # --- Impact: trim the AI clip to its transient, then layer a slash chirp, boom and bells. ---
    length = 0.95
    n = int(length * SAMPLE_RATE)
    raw = load_mono(args.sfx_impact)
    # The AI impact's peak sits at 0.35s in the 2s clip; start at 0.332s so it lands in the first frames.
    start_sample = int(0.332 * SAMPLE_RATE)
    impact = fit(raw[start_sample:], length) * 0.92
    t = np.arange(n, dtype=np.float32) / SAMPLE_RATE
    # Immediate razor slash: bright noise burst + fast falling chirp.
    noise = rng.standard_normal(n).astype(np.float32)
    slash_noise = noise * np.exp(-t / 0.038) * 0.20
    slash_chirp = chirp(0.22, 5400.0, 820.0, 0.22, attack=0.001, decay=0.060)
    place(impact, slash_chirp, 0.0)
    impact += slash_noise
    # Deep boom.
    boom_freq = 88.0 * np.power(40.0 / 88.0, np.clip(t / 0.55, 0.0, 1.0))
    boom_phase = 2 * math.pi * np.cumsum(boom_freq) / SAMPLE_RATE
    boom = np.sin(boom_phase) * envelope(n, 0.004, 0.24) * 0.64
    impact += boom.astype(np.float32)
    # Crystalline starlight bells spreading out from the hit.
    for freq, start, gain, decay in (
        (1568.0, 0.00, 0.17, 0.26),
        (2093.0, 0.015, 0.16, 0.25),
        (2637.0, 0.035, 0.15, 0.24),
        (3136.0, 0.060, 0.12, 0.22),
        (4186.0, 0.095, 0.09, 0.20),
    ):
        place(impact, chime(length, freq, start, decay, gain), 0.0)
    write_wav(os.path.join(args.audio_dir, "yong_heng_impact.wav"), impact, peak=0.92, fade_in=0.002, fade_out=0.22)

    # --- Blessing (superposition): ascending crystal bells. ---
    length = 0.44
    n = int(length * SAMPLE_RATE)
    t = np.arange(n, dtype=np.float32) / SAMPLE_RATE
    bless = fit(load_mono(args.sfx_bless), length) * 0.55
    for freq, start, gain in (
        (1318.5, 0.000, 0.20),
        (1661.2, 0.040, 0.18),
        (1975.5, 0.080, 0.17),
        (2637.0, 0.120, 0.14),
        (3951.0, 0.155, 0.08),
    ):
        place(bless, chime(length, freq, start, 0.16, gain), 0.0)
    air = rng.standard_normal(n).astype(np.float32)
    air = np.convolve(air, np.ones(9, dtype=np.float32) / 9.0, mode="same")  # gentle high shimmer, not hiss
    air_env = np.power(np.sin(np.clip(t / length, 0.0, 1.0) * math.pi), 1.4)
    bless += (air * air_env * 0.045).astype(np.float32)
    write_wav(os.path.join(args.audio_dir, "yong_heng_bless.wav"), bless, peak=0.72, fade_in=0.010, fade_out=0.12)

    # --- Collapse: inward suction swell, soft dark thud, descending chimes. ---
    length = 0.46
    n = int(length * SAMPLE_RATE)
    t = np.arange(n, dtype=np.float32) / SAMPLE_RATE
    collapse = fit(load_mono(args.sfx_collapse), length) * 0.72
    seal_at = 0.17
    # Suction whoosh rising into the seal.
    suck_env = np.power(np.clip(t / seal_at, 0.0, 1.0), 2.0) * (t < seal_at + 0.02)
    suck_freq = 260.0 * np.power(72.0 / 260.0, np.clip(t / seal_at, 0.0, 1.0))
    suck = np.sin(2 * math.pi * np.cumsum(suck_freq) / SAMPLE_RATE) * suck_env * 0.30
    suck += rng.standard_normal(n).astype(np.float32) * suck_env * 0.10
    collapse += suck.astype(np.float32)
    # Soft dark thud on the seal frame.
    local = np.clip(t - seal_at, 0.0, None)
    thud_freq = 70.0 * np.power(38.0 / 70.0, np.clip(local / 0.16, 0.0, 1.0))
    thud = np.sin(2 * math.pi * np.cumsum(thud_freq) / SAMPLE_RATE) * np.exp(-local / 0.10) * (t >= seal_at) * 0.62
    collapse += thud.astype(np.float32)
    place(collapse, tick(0.04, 2500.0, 0.22), seal_at)
    for freq, start, gain in (
        (1046.5, seal_at + 0.00, 0.16),
        (784.0, seal_at + 0.055, 0.15),
        (587.3, seal_at + 0.110, 0.14),
        (440.0, seal_at + 0.165, 0.12),
    ):
        place(collapse, chime(length, freq, start, 0.12, gain), 0.0)
    write_wav(os.path.join(args.audio_dir, "yong_heng_collapse.wav"), collapse, peak=0.78, fade_in=0.006, fade_out=0.11)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--star", default=os.path.join(SOURCE_DIR, "yong_heng_star_raw.png"))
    parser.add_argument("--sfx-cast", default=os.path.join(SOURCE_DIR, "yong_heng_cast_raw.mp3"))
    parser.add_argument("--sfx-impact", default=os.path.join(SOURCE_DIR, "yong_heng_impact_raw.mp3"))
    parser.add_argument("--sfx-bless", default=os.path.join(SOURCE_DIR, "yong_heng_bless_raw.mp3"))
    parser.add_argument("--sfx-collapse", default=os.path.join(SOURCE_DIR, "yong_heng_collapse_raw.mp3"))
    parser.add_argument("--vfx-dir", default=VFX_DIR)
    parser.add_argument("--audio-dir", default=AUDIO_DIR)
    parser.add_argument("--skip-images", action="store_true")
    parser.add_argument("--skip-audio", action="store_true")
    args = parser.parse_args()

    os.makedirs(args.vfx_dir, exist_ok=True)
    os.makedirs(args.audio_dir, exist_ok=True)

    if not args.skip_images:
        star, star_bloom = derive(
            args.star,
            gamma=0.85,
            pad=14,
            threshold=6,
            max_size=1024,
            bloom_pad=44,
            bloom_blur=16,
            bloom_gain=1.35,
        )
        shard = make_shard()
        glint = make_glint()
        for name, im in (
            ("yong_heng_star.png", star),
            ("yong_heng_star_bloom.png", star_bloom),
            ("yong_heng_shard.png", shard),
            ("yong_heng_glint.png", glint),
        ):
            im.save(os.path.join(args.vfx_dir, name), optimize=True)
            print(f"{name}: {im.size[0]}x{im.size[1]} {im.mode}")

    if not args.skip_audio:
        build_audio(args)
        for name in ("yong_heng_cast.wav", "yong_heng_impact.wav", "yong_heng_bless.wav", "yong_heng_collapse.wav"):
            path = os.path.join(args.audio_dir, name)
            with wave.open(path, "rb") as wav:
                print(f"{name}: {wav.getnframes() / wav.getframerate():.2f}s")


if __name__ == "__main__":
    main()
