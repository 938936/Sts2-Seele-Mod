"""Build the "溯回海语的摇篮" VFX textures and the water-burst impact SFX.

Inputs (not committed):
  * a Meowa/game-assets generated glowing teardrop on a pure black background
  * a Meowa/game-assets generated horizontal pale-blue shockwave on a pure black background
  * three free offline-synth SFX (``meowa.py audio sfx-download --id pf_explosion --id pf_splash
    --id pf_diveSplash``), mixed locally so no generation credits are spent on audio

Outputs (in Selee/images/scenes/vfx/):
  * su_hui_hai_yu_tear.png          teardrop, alpha from luminance (additive)
  * su_hui_hai_yu_tear_bloom.png    blurred halo derived from the teardrop (additive, same layout)
  * su_hui_hai_yu_burst.png         horizontal shockwave, alpha from luminance (additive)
  * su_hui_hai_yu_burst_bloom.png   blurred halo derived from the shockwave (additive)

Outputs (in Selee/audio/):
  * su_hui_hai_yu_de_yao_lan_burst.wav   splash + deep explosion layered into one impact hit

Usage:
  python tools/vfx/make_su_hui_hai_yu.py --tear "<tear png>" --burst "<burst png>" \
      --sfx-dir "<folder with pf_explosion.wav / pf_splash.wav / pf_diveSplash.wav>"
"""

from __future__ import annotations

import argparse
import os
import tempfile
import wave

import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
VFX_DIR = os.path.normpath(os.path.join(HERE, "..", "..", "Selee", "images", "scenes", "vfx"))
AUDIO_DIR = os.path.normpath(os.path.join(HERE, "..", "..", "Selee", "audio"))


def derive(
    src: str,
    gamma: float,
    pad: int,
    threshold: int,
    bloom_pad: int,
    bloom_blur: int,
    lighten: float = 0.0,
    tint: tuple[float, float, float] = (0.62, 0.85, 1.0),
) -> tuple[Image.Image, Image.Image]:
    """Black-background render -> additive RGBA + aligned bloom copy."""
    origin = Image.open(src).convert("RGB")
    luma = origin.convert("L")

    # Alpha = luminance (black background becomes transparent); the gentle gamma keeps the dim
    # halo alive under additive blending. Always derive alpha from the *original* render, so
    # lightening the colour does not change the silhouette.
    alpha = luma.point(lambda v: int(round(255 * ((v / 255.0) ** gamma))))

    rgb = origin
    if lighten > 0:
        tint_layer = Image.new("RGB", origin.size, tuple(int(round(c * 255)) for c in tint))
        rgb = Image.blend(origin, tint_layer, lighten)

    rgba = rgb.convert("RGBA")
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

    canvas = Image.new("RGBA", (rgba.width + bloom_pad * 2, rgba.height + bloom_pad * 2), (0, 0, 0, 0))
    canvas.paste(rgba, (bloom_pad, bloom_pad))
    blurred = canvas.filter(ImageFilter.GaussianBlur(radius=bloom_blur))
    bloom_rgb = Image.eval(blurred.convert("RGB"), lambda v: min(255, int(v * 1.3)))
    bloom = Image.merge("RGBA", (*bloom_rgb.split(), blurred.getchannel("A")))

    return rgba, bloom


def read_wav(path: str) -> tuple[np.ndarray, int, int]:
    with wave.open(path) as w:
        channels = w.getnchannels()
        rate = w.getframerate()
        width = w.getsampwidth()
        frames = w.readframes(w.getnframes())
    if width != 2:
        raise SystemExit(f"{os.path.basename(path)}: expected 16-bit PCM, got {width * 8}-bit")
    data = np.frombuffer(frames, dtype="<i2").astype(np.float32) / 32768.0
    return data.reshape(-1, channels), rate, channels


def fft_convolve(signal: np.ndarray, impulse: np.ndarray) -> np.ndarray:
    """FFT convolution (numpy only; the arrays are far too long for np.convolve)."""
    length = len(signal) + len(impulse) - 1
    size = 1 << (length - 1).bit_length()
    spectrum = np.fft.rfft(signal, size, axis=0) * np.fft.rfft(impulse, size, axis=0)
    return np.fft.irfft(spectrum, size, axis=0)[:length].astype(np.float32)


def one_pole_lowpass(signal: np.ndarray, alpha: float) -> np.ndarray:
    """Cheap one-pole low pass: rounds the sharp digital edge off and adds weight."""
    out = np.empty_like(signal)
    state = np.zeros(signal.shape[1], dtype=np.float32)
    for i in range(len(signal)):
        state += alpha * (signal[i] - state)
        out[i] = state
    return out


def make_reverb_ir(rate: int, seconds: float = 1.15, decay: float = 0.34, spread: float = 0.02) -> np.ndarray:
    """Exponentially decaying noise burst: a wide, wet hall tail."""
    frames = int(rate * seconds)
    time_axis = np.arange(frames, dtype=np.float32) / rate
    rng = np.random.default_rng(20261214)
    envelope = np.exp(-time_axis / decay)[:, None]
    impulse = rng.standard_normal((frames, 2)).astype(np.float32) * envelope
    # Small pre-delay so the dry hit stays readable, plus a bit of stereo decorrelation.
    pre = int(rate * 0.014)
    impulse[:pre] *= np.linspace(0.0, 0.25, pre, dtype=np.float32)[:, None]
    impulse[:, 1] = np.roll(impulse[:, 1], int(rate * spread))
    impulse /= np.sqrt(np.sum(impulse**2, axis=0, keepdims=True)) + 1e-9
    return impulse


def mix_sfx(sfx_dir: str, out_path: str) -> None:
    big, rate, channels = read_wav(os.path.join(sfx_dir, "pf_explosionBig.wav"))
    explosion, explosion_rate, explosion_channels = read_wav(os.path.join(sfx_dir, "pf_explosion.wav"))
    splash, splash_rate, splash_channels = read_wav(os.path.join(sfx_dir, "pf_splash.wav"))
    dive, dive_rate, dive_channels = read_wav(os.path.join(sfx_dir, "pf_diveSplash.wav"))
    if not (rate == explosion_rate == splash_rate == dive_rate):
        raise SystemExit("SFX sources must share the same sample rate")
    if not (channels == explosion_channels == splash_channels == dive_channels == 2):
        raise SystemExit("SFX sources must be stereo")

    total = int(rate * 2.4)
    dry = np.zeros((total, 2), dtype=np.float32)

    def add(track: np.ndarray, delay: float, gain: float) -> None:
        start = int(rate * delay)
        end = min(total, start + len(track))
        dry[start:end] += track[: end - start] * gain

    # Water body of the impact, then the heavy blast, then a darker low-passed layer for weight
    # and a short underwater plunge so the hit reads as "a teardrop smashing into enemies".
    add(splash, 0.0, 0.7)
    add(big, 0.02, 0.9)
    add(one_pole_lowpass(explosion, 0.22), 0.05, 0.55)
    add(dive, 0.12, 0.3)

    mix = dry.copy()

    # Slap echoes: three discrete repeats falling away into the distance.
    for delay, gain in ((0.19, 0.34), (0.41, 0.18), (0.68, 0.09)):
        frames = int(rate * delay)
        mix[frames:] += dry[:-frames] * gain

    # Wet hall tail, then a final gentle low pass so the whole hit feels heavy instead of crispy.
    wet = fft_convolve(dry, make_reverb_ir(rate))[:total]
    mix += wet * 0.55
    mix = one_pole_lowpass(mix, 0.55)

    # Soft 4ms fade-in to avoid a click, long fade-out so the echo tail ends naturally.
    fade_in = int(rate * 0.004)
    mix[:fade_in] *= np.linspace(0.0, 1.0, fade_in, dtype=np.float32)[:, None]
    fade_out = int(rate * 0.55)
    mix[-fade_out:] *= np.linspace(1.0, 0.0, fade_out, dtype=np.float32)[:, None]

    peak = float(np.max(np.abs(mix)))
    if peak > 0:
        mix *= 0.9 / peak

    pcm = np.clip(mix, -1.0, 1.0)
    pcm = (pcm * 32767.0).astype("<i2")

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    with wave.open(out_path, "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(pcm.tobytes())

    print(f"{os.path.basename(out_path)}: {total / rate:.2f}s {rate}Hz stereo")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument(
        "--tear",
        default=os.path.join(tempfile.gettempdir(), "selee_vfx", "su_hui_hai_yu_tear_src.png"),
        help="Generated teardrop render on a black background.",
    )
    parser.add_argument(
        "--burst",
        default=os.path.join(tempfile.gettempdir(), "selee_vfx", "su_hui_hai_yu_burst_src.png"),
        help="Generated horizontal shockwave render on a black background.",
    )
    parser.add_argument(
        "--sfx-dir",
        default=os.path.join(tempfile.gettempdir(), "selee_sfx", "su_hui_hai_yu"),
        help="Folder with the free offline-synth wavs (pf_explosionBig / pf_explosion / pf_splash / pf_diveSplash).",
    )
    parser.add_argument("--vfx-dir", default=VFX_DIR)
    parser.add_argument("--audio-dir", default=AUDIO_DIR)
    parser.add_argument("--skip-images", action="store_true")
    parser.add_argument("--skip-audio", action="store_true")
    args = parser.parse_args()

    os.makedirs(args.vfx_dir, exist_ok=True)

    if not args.skip_images:
        tear, tear_bloom = derive(
            args.tear,
            gamma=0.72,
            pad=12,
            threshold=6,
            bloom_pad=80,
            bloom_blur=20,
            # Pale, watery blue instead of the deep sapphire of the raw render.
            lighten=0.55,
            tint=(0.63, 0.86, 1.0),
        )
        tear.save(os.path.join(args.vfx_dir, "su_hui_hai_yu_tear.png"), optimize=True)
        tear_bloom.save(os.path.join(args.vfx_dir, "su_hui_hai_yu_tear_bloom.png"), optimize=True)

        burst, burst_bloom = derive(args.burst, gamma=0.62, pad=18, threshold=4, bloom_pad=64, bloom_blur=22)
        burst.save(os.path.join(args.vfx_dir, "su_hui_hai_yu_burst.png"), optimize=True)
        burst_bloom.save(os.path.join(args.vfx_dir, "su_hui_hai_yu_burst_bloom.png"), optimize=True)

        for name, im in (
            ("su_hui_hai_yu_tear.png", tear),
            ("su_hui_hai_yu_tear_bloom.png", tear_bloom),
            ("su_hui_hai_yu_burst.png", burst),
            ("su_hui_hai_yu_burst_bloom.png", burst_bloom),
        ):
            print(f"{name}: {im.size[0]}x{im.size[1]} {im.mode}")

    if not args.skip_audio:
        mix_sfx(args.sfx_dir, os.path.join(args.audio_dir, "su_hui_hai_yu_de_yao_lan_burst.wav"))


if __name__ == "__main__":
    main()
