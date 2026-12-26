"""Build the 「七拳碎海」 PCM sound effects.

Inputs (tools/vfx/source, excluded from the PCK):
    qi_quan_charge/*/01_primary.mp3
        Meowa audio sfx-generate: deep underwater pressure and seven muffled punches
        (2 seconds / 4 credits; job_843828acf398458ca53fd8f186cf8f61).
    qi_quan_shatter/*/01_primary.mp3
        Meowa audio sfx-generate: one huge underwater punch and basalt plates breaking
        (2 seconds / 4 credits; job_a20f6f83c9f64ccd947224d2c1a24c39).

The charge take naturally fades out, so its low-passed body is only used as a quiet pressure
texture. Seven local, deterministic sub-heavy knuckle thumps and a rising pressure glide provide
the actual charge rhythm. The shatter take already has a suitably clean low-mid spectrum and is
kept prominent. No extra paid generation or image assets are needed.

Outputs:
    Selee/audio/qi_quan_sui_hai_charge.wav
    Selee/audio/qi_quan_sui_hai_shatter.wav
        16-bit mono 44.1 kHz PCM, smoothed head/tail and no clipping.

Usage:
    python tools/vfx/make_qi_quan_sui_hai.py
"""

from __future__ import annotations

import sys
import wave
from pathlib import Path

import miniaudio
import numpy as np

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SRC_DIR = ROOT / "tools" / "vfx" / "source"
AUDIO_DIR = ROOT / "Selee" / "audio"
SAMPLE_RATE = 44100
STEM = "qi_quan_sui_hai"


def smoothstep(edge0, edge1, value):
    edge0 = np.asarray(edge0)
    edge1 = np.asarray(edge1)
    denominator = edge1 - edge0
    safe = np.where(np.abs(denominator) > 1e-9, denominator, 1.0)
    t = np.where(np.abs(denominator) > 1e-9, (value - edge0) / safe, 0.0)
    t = np.clip(t, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def decode_raw(folder: str) -> np.ndarray:
    matches = sorted((SRC_DIR / folder).glob("*/01_primary.mp3"))
    if not matches:
        raise FileNotFoundError(f"Missing raw Meowa take under {SRC_DIR / folder}")
    decoded = miniaudio.decode_file(
        str(matches[0]),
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


def glide(t: np.ndarray, start: float, duration: float, f0: float, f1: float, amplitude: float) -> np.ndarray:
    u = t - start
    positive = (u >= 0.0) & (u <= duration)
    ue = np.where(positive, u, 0.0)
    progress = np.clip(ue / duration, 0.0, 1.0)
    frequency = f0 + (f1 - f0) * progress * progress
    phase = 2.0 * np.pi * np.cumsum(frequency) / SAMPLE_RATE
    envelope = smoothstep(0.0, 0.035, ue) * (1.0 - smoothstep(duration * 0.74, duration, ue))
    return np.where(positive, amplitude * envelope * np.sin(phase), 0.0)


def thump(t: np.ndarray, start: float, frequency: float, amplitude: float, decay: float) -> np.ndarray:
    u = t - start
    positive = u >= 0.0
    ue = np.where(positive, u, 0.0)
    envelope = smoothstep(0.0, 0.004, ue) * np.exp(-decay * ue)
    # A fast downward pitch settle makes a compact fist/drum impact rather than a musical bell.
    phase = 2.0 * np.pi * (frequency * ue + 19.0 * (1.0 - np.exp(-32.0 * ue)) / 32.0)
    body = np.sin(phase) + 0.24 * np.sin(phase * 0.51) * np.exp(-8.0 * ue)
    return np.where(positive, amplitude * envelope * body, 0.0)


def write_wav(path: Path, samples: np.ndarray, peak: float, fade_in: float, fade_out: float) -> None:
    data = samples.astype(np.float64).copy()
    n_in = min(len(data), max(1, int(fade_in * SAMPLE_RATE)))
    n_out = min(len(data), max(1, int(fade_out * SAMPLE_RATE)))
    data[:n_in] *= np.linspace(0.0, 1.0, n_in)
    data[-n_out:] *= np.linspace(1.0, 0.0, n_out)
    # Gentle saturation controls coincident low-frequency peaks without hard clipping.
    data = np.tanh(data * 1.12) / np.tanh(1.12)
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


def build_charge() -> None:
    length = 1.05
    t = np.arange(int(length * SAMPLE_RATE), dtype=np.float64) / SAMPLE_RATE
    raw = smooth_band(fit(decode_raw("qi_quan_charge"), length), 48.0, 2800.0)
    pressure_envelope = smoothstep(0.0, 0.62, t) * (1.0 - smoothstep(0.76, 1.04, t))
    mix = 0.24 * raw * pressure_envelope

    starts = [0.030, 0.140, 0.250, 0.350, 0.440, 0.520, 0.595]
    for index, start in enumerate(starts):
        mix += thump(t, start, 92.0 - index * 3.0, 0.070 + index * 0.006, 19.0 - index * 0.7)
    mix += glide(t, 0.035, 0.64, 64.0, 248.0, 0.064)
    # The seventh seal closes into one compact, pitch-dropping pressure lock.
    mix += thump(t, 0.660, 66.0, 0.185, 10.5)
    mix += glide(t, 0.660, 0.30, 138.0, 48.0, 0.075)
    write_wav(AUDIO_DIR / f"{STEM}_charge.wav", mix, peak=0.74, fade_in=0.006, fade_out=0.17)


def build_shatter() -> None:
    length = 1.45
    t = np.arange(int(length * SAMPLE_RATE), dtype=np.float64) / SAMPLE_RATE
    raw = smooth_band(fit(decode_raw("qi_quan_shatter"), length), 38.0, 5200.0)
    raw *= 1.0 - smoothstep(1.18, 1.44, t)
    mix = 0.78 * raw
    # A short, non-musical pressure wave sits under the basalt break. Its transient is aligned
    # with the raw take's existing impact at roughly 40 ms.
    mix += thump(t, 0.012, 47.0, 0.145, 7.8)
    mix += glide(t, 0.018, 0.34, 92.0, 34.0, 0.050)
    write_wav(AUDIO_DIR / f"{STEM}_shatter.wav", mix, peak=0.80, fade_in=0.003, fade_out=0.22)


def main() -> None:
    AUDIO_DIR.mkdir(parents=True, exist_ok=True)
    build_charge()
    build_shatter()


if __name__ == "__main__":
    main()
