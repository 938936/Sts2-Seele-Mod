"""Fast cropped burst capture of the game window (animation verification)."""

import importlib.util
import json
import sys
import tempfile
import time
import urllib.request
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / ".opencode" / "skills" / "zi-dong-hua-ce-shi" / "scripts" / "win_control.py"
spec = importlib.util.spec_from_file_location("wc", SCRIPT)
wc = importlib.util.module_from_spec(spec)
spec.loader.exec_module(wc)

OUT = Path(tempfile.gettempdir()) / "selee_anim"
OUT.mkdir(parents=True, exist_ok=True)
hwnd = wc.find_window(title="Slay the Spire 2")
info = wc.window_info(hwnd)
win_w = info["window_rect"][2] - info["window_rect"][0]
win_h = info["window_rect"][3] - info["window_rect"][1]

# character area (physical px)
CX, CY, CW, CH = 440, 380, 620, 660


def post(action: dict) -> str:
    req = urllib.request.Request(
        "http://127.0.0.1:8080/action",
        data=json.dumps(action).encode(),
        headers={"Content-Type": "application/json"},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=30) as resp:
        data = json.load(resp)
    return str(data.get("data", {}).get("status"))


def grab(path: Path) -> None:
    buf = wc._grab_printwindow(hwnd, win_w, win_h)
    crop = wc._crop_bgra(buf, win_w, CX, CY, CW, CH)
    rgb = wc._bgra_to_rgb(crop, CW, CH)
    wc.write_png(str(path), CW, CH, rgb)


if __name__ == "__main__":
    prefix = sys.argv[1]
    card_index = int(sys.argv[2]) if len(sys.argv) > 2 else None
    seconds = float(sys.argv[3]) if len(sys.argv) > 3 else 1.6
    target = int(sys.argv[4]) if len(sys.argv) > 4 else None
    if card_index is not None and card_index >= 0:
        # wait for the combat snapshot to settle before issuing the play action
        for _ in range(24):
            with urllib.request.urlopen("http://127.0.0.1:8080/state", timeout=15) as resp:
                state = json.load(resp)["data"]
            readiness = (state.get("combat") or {}).get("action_readiness") or {}
            if readiness.get("can_use_combat_actions"):
                break
            time.sleep(0.25)
        action = {"action": "play_card", "card_index": card_index}
        if target is not None:
            action["target_index"] = target
        print("play ->", post(action))
    start = time.perf_counter()
    i = 0
    while time.perf_counter() - start < seconds:
        t = time.perf_counter() - start
        grab(OUT / f"{prefix}_{i:02d}.png")
        print(f"frame {i:02d} @ {t:.2f}s")
        i += 1
    print("frames", i, "elapsed", round(time.perf_counter() - start, 2))
