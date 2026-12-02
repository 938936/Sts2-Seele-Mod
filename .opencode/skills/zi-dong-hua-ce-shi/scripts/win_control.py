#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Windows 窗口控制工具（零第三方依赖：仅用 ctypes + zlib）。

用于模组自动化测试时对指定窗口做 截图 / 点击 / 输入。以窗口标题（子串匹配）
或 HWND 定位目标窗口。

用法（通过 opencode Bash 工具执行，路径相对项目根目录）：

    # 列出可见窗口（可用 --filter 过滤标题）
    python .opencode/skills/zi-dong-hua-ce-shi/scripts/win_control.py list --filter 杀戮

    # 查看某个窗口的坐标/尺寸信息
    python .opencode/skills/zi-dong-hua-ce-shi/scripts/win_control.py info --title "Slay the Spire 2"

    # 截图（默认 auto：优先 PrintWindow，黑屏则回退 BitBlt/屏幕区域）
    python .opencode/skills/zi-dong-hua-ce-shi/scripts/win_control.py screenshot \
        --title "Slay the Spire 2" --out shot.png

    # 点击（--client 表示坐标相对于窗口客户区左上角）
    python .opencode/skills/zi-dong-hua-ce-shi/scripts/win_control.py click \
        --title "Slay the Spire 2" --x 640 --y 360 --client --double

    # 输入文本（支持中文/Unicode）或按键组合
    python .opencode/skills/zi-dong-hua-ce-shi/scripts/win_control.py type \
        --title "Slay the Spire 2" --text "你好"
    python .opencode/skills/zi-dong-hua-ce-shi/scripts/win_control.py keys \
        --title "Slay the Spire 2" --keys "ctrl+a"

退出码：0 成功；非 0 失败（窗口未找到、截图为空等）。
"""

import argparse
import ctypes
import ctypes.wintypes as wt
import struct
import sys
import time
import zlib

# --------------------------------------------------------------------------- #
# ctypes 基础类型与函数签名（64 位句柄必须显式声明，否则会被截断成 32 位）
# --------------------------------------------------------------------------- #
HDC = ctypes.c_void_p
HBITMAP = ctypes.c_void_p
HGDIOBJ = ctypes.c_void_p

user32 = ctypes.WinDLL("user32", use_last_error=True)
gdi32 = ctypes.WinDLL("gdi32", use_last_error=True)

SRCCOPY = 0x00CC0020
PW_RENDERFULLCONTENT = 0x00000002
BI_RGB = 0
INPUT_KEYBOARD = 1
KEYEVENTF_KEYUP = 0x0002
KEYEVENTF_UNICODE = 0x0004
MOUSEEVENTF_LEFTDOWN = 0x0002
MOUSEEVENTF_LEFTUP = 0x0004
MOUSEEVENTF_RIGHTDOWN = 0x0008
MOUSEEVENTF_RIGHTUP = 0x0010
MOUSEEVENTF_MIDDLEDOWN = 0x0020
MOUSEEVENTF_MIDDLEUP = 0x0040
SW_RESTORE = 9


class BITMAPINFOHEADER(ctypes.Structure):
    _fields_ = [
        ("biSize", wt.DWORD),
        ("biWidth", wt.LONG),
        ("biHeight", wt.LONG),
        ("biPlanes", wt.WORD),
        ("biBitCount", wt.WORD),
        ("biCompression", wt.DWORD),
        ("biSizeImage", wt.DWORD),
        ("biXPelsPerMeter", wt.LONG),
        ("biYPelsPerMeter", wt.LONG),
        ("biClrUsed", wt.DWORD),
        ("biClrImportant", wt.DWORD),
    ]


class BITMAPINFO(ctypes.Structure):
    _fields_ = [("bmiHeader", BITMAPINFOHEADER), ("bmiColors", wt.DWORD * 3)]


class MOUSEINPUT(ctypes.Structure):
    _fields_ = [
        ("dx", wt.LONG),
        ("dy", wt.LONG),
        ("mouseData", wt.DWORD),
        ("dwFlags", wt.DWORD),
        ("time", wt.DWORD),
        ("dwExtraInfo", ctypes.POINTER(wt.ULONG)),
    ]


class KEYBDINPUT(ctypes.Structure):
    _fields_ = [
        ("wVk", wt.WORD),
        ("wScan", wt.WORD),
        ("dwFlags", wt.DWORD),
        ("time", wt.DWORD),
        ("dwExtraInfo", ctypes.POINTER(wt.ULONG)),
    ]


class HARDWAREINPUT(ctypes.Structure):
    _fields_ = [
        ("uMsg", wt.DWORD),
        ("wParamL", wt.WORD),
        ("wParamH", wt.WORD),
    ]


class _INPUTUNION(ctypes.Union):
    _fields_ = [("mi", MOUSEINPUT), ("ki", KEYBDINPUT), ("hi", HARDWAREINPUT)]


class INPUT(ctypes.Structure):
    _anonymous_ = ("u",)
    _fields_ = [("type", wt.DWORD), ("u", _INPUTUNION)]


def _setup_signatures():
    user32.EnumWindows.argtypes = [ctypes.WINFUNCTYPE(ctypes.c_bool, wt.HWND, wt.LPARAM), wt.LPARAM]
    user32.EnumWindows.restype = wt.BOOL
    user32.GetWindowTextLengthW.argtypes = [wt.HWND]
    user32.GetWindowTextLengthW.restype = ctypes.c_int
    user32.GetWindowTextW.argtypes = [wt.HWND, wt.LPWSTR, ctypes.c_int]
    user32.GetWindowTextW.restype = ctypes.c_int
    user32.GetClassNameW.argtypes = [wt.HWND, wt.LPWSTR, ctypes.c_int]
    user32.GetClassNameW.restype = ctypes.c_int
    user32.GetWindowThreadProcessId.argtypes = [wt.HWND, ctypes.POINTER(wt.DWORD)]
    user32.GetWindowThreadProcessId.restype = wt.DWORD
    user32.IsWindowVisible.argtypes = [wt.HWND]
    user32.IsWindowVisible.restype = wt.BOOL
    user32.IsIconic.argtypes = [wt.HWND]
    user32.IsIconic.restype = wt.BOOL
    user32.ShowWindow.argtypes = [wt.HWND, ctypes.c_int]
    user32.ShowWindow.restype = wt.BOOL
    user32.SetForegroundWindow.argtypes = [wt.HWND]
    user32.SetForegroundWindow.restype = wt.BOOL
    user32.BringWindowToTop.argtypes = [wt.HWND]
    user32.BringWindowToTop.restype = wt.BOOL
    user32.GetForegroundWindow.restype = wt.HWND
    user32.GetWindowRect.argtypes = [wt.HWND, ctypes.POINTER(wt.RECT)]
    user32.GetWindowRect.restype = wt.BOOL
    user32.GetClientRect.argtypes = [wt.HWND, ctypes.POINTER(wt.RECT)]
    user32.GetClientRect.restype = wt.BOOL
    user32.ClientToScreen.argtypes = [wt.HWND, ctypes.POINTER(wt.POINT)]
    user32.ClientToScreen.restype = wt.BOOL
    user32.GetWindowDC.argtypes = [wt.HWND]
    user32.GetWindowDC.restype = HDC
    user32.GetDC.argtypes = [wt.HWND]
    user32.GetDC.restype = HDC
    user32.ReleaseDC.argtypes = [wt.HWND, HDC]
    user32.ReleaseDC.restype = ctypes.c_int
    user32.PrintWindow.argtypes = [wt.HWND, HDC, wt.UINT]
    user32.PrintWindow.restype = wt.BOOL
    user32.SetCursorPos.argtypes = [ctypes.c_int, ctypes.c_int]
    user32.SetCursorPos.restype = wt.BOOL
    user32.mouse_event.argtypes = [wt.DWORD, ctypes.c_int, ctypes.c_int, wt.DWORD, ctypes.c_void_p]
    user32.mouse_event.restype = None
    user32.SendInput.argtypes = [wt.UINT, ctypes.POINTER(INPUT), ctypes.c_int]
    user32.SendInput.restype = wt.UINT

    gdi32.CreateCompatibleDC.argtypes = [HDC]
    gdi32.CreateCompatibleDC.restype = HDC
    gdi32.CreateCompatibleBitmap.argtypes = [HDC, ctypes.c_int, ctypes.c_int]
    gdi32.CreateCompatibleBitmap.restype = HBITMAP
    gdi32.SelectObject.argtypes = [HDC, HGDIOBJ]
    gdi32.SelectObject.restype = HGDIOBJ
    gdi32.DeleteObject.argtypes = [HGDIOBJ]
    gdi32.DeleteObject.restype = wt.BOOL
    gdi32.DeleteDC.argtypes = [HDC]
    gdi32.DeleteDC.restype = wt.BOOL
    gdi32.BitBlt.argtypes = [HDC, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int,
                             HDC, ctypes.c_int, ctypes.c_int, wt.DWORD]
    gdi32.BitBlt.restype = wt.BOOL
    gdi32.GetDIBits.argtypes = [HDC, HBITMAP, wt.UINT, wt.UINT, ctypes.c_void_p,
                                ctypes.POINTER(BITMAPINFO), wt.UINT]
    gdi32.GetDIBits.restype = ctypes.c_int


def _set_dpi_aware():
    try:
        ctypes.windll.shcore.SetProcessDpiAwareness(2)  # per-monitor DPI aware
    except Exception:
        try:
            user32.SetProcessDPIAware()
        except Exception:
            pass


_setup_signatures()


# --------------------------------------------------------------------------- #
# 窗口枚举与定位
# --------------------------------------------------------------------------- #
def enum_windows(include_hidden=False):
    results = []
    cb_type = ctypes.WINFUNCTYPE(ctypes.c_bool, wt.HWND, wt.LPARAM)

    def _cb(hwnd, _lparam):
        if not include_hidden and not user32.IsWindowVisible(hwnd):
            return True
        length = user32.GetWindowTextLengthW(hwnd)
        if length == 0:
            return True
        buf = ctypes.create_unicode_buffer(length + 1)
        user32.GetWindowTextW(hwnd, buf, length + 1)
        title = buf.value
        if not title.strip():
            return True
        cls = ctypes.create_unicode_buffer(256)
        user32.GetClassNameW(hwnd, cls, 256)
        pid = wt.DWORD()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
        r = wt.RECT()
        user32.GetWindowRect(hwnd, ctypes.byref(r))
        results.append({
            "hwnd": hwnd,
            "title": title,
            "class": cls.value,
            "pid": pid.value,
            "rect": (r.left, r.top, r.right, r.bottom),
            "width": max(0, r.right - r.left),
            "height": max(0, r.bottom - r.top),
            "visible": bool(user32.IsWindowVisible(hwnd)),
        })
        return True

    user32.EnumWindows(cb_type(_cb), 0)
    return results


def find_window(title=None, hwnd=None, exact=False):
    if hwnd:
        return int(hwnd)
    if not title:
        raise SystemExit("必须提供 --title 或 --hwnd 来定位窗口")
    needle = title.lower()
    windows = enum_windows()
    if exact:
        matches = [w for w in windows if w["title"].lower() == needle]
    else:
        matches = [w for w in windows if needle in w["title"].lower()]
    if not matches:
        available = "\n".join(f"  {w['hwnd']:#x}  {w['title']}" for w in windows[:40])
        raise SystemExit(f"未找到标题包含 '{title}' 的可见窗口。当前可见窗口：\n{available}")
    # 候选过多时优先标题最短、最接近的
    matches.sort(key=lambda w: len(w["title"]))
    if len(matches) > 1:
        sys.stderr.write(
            "匹配到多个窗口，使用第一个：\n" +
            "\n".join(f"  {w['hwnd']:#x}  {w['title']}" for w in matches[:10]) + "\n"
        )
    return matches[0]["hwnd"]


def window_info(hwnd):
    r = wt.RECT()
    user32.GetWindowRect(hwnd, ctypes.byref(r))
    cr = wt.RECT()
    user32.GetClientRect(hwnd, ctypes.byref(cr))
    origin = wt.POINT(0, 0)
    user32.ClientToScreen(hwnd, ctypes.byref(origin))
    length = user32.GetWindowTextLengthW(hwnd)
    buf = ctypes.create_unicode_buffer(length + 1)
    user32.GetWindowTextW(hwnd, buf, length + 1)
    cls = ctypes.create_unicode_buffer(256)
    user32.GetClassNameW(hwnd, cls, 256)
    pid = wt.DWORD()
    user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
    return {
        "hwnd": hwnd,
        "title": buf.value,
        "class": cls.value,
        "pid": pid.value,
        "window_rect": (r.left, r.top, r.right, r.bottom),
        "client_screen_origin": (origin.x, origin.y),
        "client_size": (cr.right - cr.left, cr.bottom - cr.top),
        "minimized": bool(user32.IsIconic(hwnd)),
        "foreground": user32.GetForegroundWindow() == hwnd,
    }


def activate(hwnd):
    if user32.IsIconic(hwnd):
        user32.ShowWindow(hwnd, SW_RESTORE)
    user32.BringWindowToTop(hwnd)
    user32.SetForegroundWindow(hwnd)
    time.sleep(0.15)
    return user32.GetForegroundWindow() == hwnd


# --------------------------------------------------------------------------- #
# 截图
# --------------------------------------------------------------------------- #
def _dib_to_bgra(mem_dc, bmp, width, height):
    bmi = BITMAPINFO()
    bmi.bmiHeader.biSize = ctypes.sizeof(BITMAPINFOHEADER)
    bmi.bmiHeader.biWidth = width
    bmi.bmiHeader.biHeight = -height  # 负数 = top-down
    bmi.bmiHeader.biPlanes = 1
    bmi.bmiHeader.biBitCount = 32
    bmi.bmiHeader.biCompression = BI_RGB
    buf_len = width * height * 4
    buf = (ctypes.c_ubyte * buf_len)()
    scanned = gdi32.GetDIBits(mem_dc, bmp, 0, height, ctypes.cast(buf, ctypes.c_void_p),
                              ctypes.byref(bmi), 0)
    if scanned == 0:
        return None
    return bytes(buf)


def _grab_printwindow(hwnd, width, height):
    src = user32.GetWindowDC(hwnd)
    if not src:
        return None
    mem = gdi32.CreateCompatibleDC(src)
    bmp = gdi32.CreateCompatibleBitmap(src, width, height)
    old = gdi32.SelectObject(mem, bmp)
    try:
        user32.PrintWindow(hwnd, mem, PW_RENDERFULLCONTENT)
        return _dib_to_bgra(mem, bmp, width, height)
    finally:
        gdi32.SelectObject(mem, old)
        gdi32.DeleteObject(bmp)
        gdi32.DeleteDC(mem)
        user32.ReleaseDC(hwnd, src)


def _grab_bitblt(hwnd, x, y, width, height, from_screen=False, client_dc=False):
    if from_screen:
        src = user32.GetDC(0)
    elif client_dc:
        src = user32.GetDC(hwnd)        # 客户区 DC，原点为客户区左上角
    else:
        src = user32.GetWindowDC(hwnd)  # 整窗 DC，原点为窗口左上角（含边框）
    if not src:
        return None
    mem = gdi32.CreateCompatibleDC(src)
    bmp = gdi32.CreateCompatibleBitmap(src, width, height)
    old = gdi32.SelectObject(mem, bmp)
    try:
        sx, sy = (x, y) if from_screen else (0, 0)
        gdi32.BitBlt(mem, 0, 0, width, height, src, sx, sy, SRCCOPY)
        return _dib_to_bgra(mem, bmp, width, height)
    finally:
        gdi32.SelectObject(mem, old)
        gdi32.DeleteObject(bmp)
        gdi32.DeleteDC(mem)
        user32.ReleaseDC(0 if from_screen else hwnd, src)


def _crop_bgra(buf, src_w, x, y, w, h):
    out = bytearray(w * h * 4)
    for row in range(h):
        s = ((y + row) * src_w + x) * 4
        d = row * w * 4
        out[d:d + w * 4] = buf[s:s + w * 4]
    return bytes(out)


def _is_all_black(buf, samples=1000):
    if not buf:
        return True
    total = len(buf) // 4
    if total == 0:
        return True
    step = max(1, total // samples)
    for i in range(0, total, step):
        off = i * 4
        if buf[off] or buf[off + 1] or buf[off + 2]:
            return False
    return True


def _bgra_to_rgb(buf, width, height):
    out = bytearray(width * height * 3)
    j = 0
    for i in range(0, len(buf), 4):
        out[j] = buf[i + 2]      # R
        out[j + 1] = buf[i + 1]  # G
        out[j + 2] = buf[i]      # B
        j += 3
    return bytes(out)


def write_png(path, width, height, rgb_bytes):
    def chunk(tag, data):
        return (struct.pack(">I", len(data)) + tag + data +
                struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF))

    stride = width * 3
    raw = bytearray()
    for y in range(height):
        raw.append(0)  # filter: none
        raw += rgb_bytes[y * stride:(y + 1) * stride]
    ihdr = struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n")
        f.write(chunk(b"IHDR", ihdr))
        f.write(chunk(b"IDAT", zlib.compress(bytes(raw), 6)))
        f.write(chunk(b"IEND", b""))


def capture(hwnd, out_path, method="auto", client=False):
    info = window_info(hwnd)
    if info["minimized"]:
        raise SystemExit("窗口已最小化，无法截图；请先 activate 或还原窗口")

    wl, wt_, wr, wb = info["window_rect"]
    win_w, win_h = wr - wl, wb - wt_
    if client:
        cx, cy = info["client_screen_origin"]
        width, height = info["client_size"]
        off_x, off_y = cx - wl, cy - wt_
    else:
        cx, cy = wl, wt_
        width, height = win_w, win_h
        off_x = off_y = 0
    if width <= 0 or height <= 0:
        raise SystemExit(f"窗口尺寸无效：{width}x{height}，窗口可能已最小化")

    if method == "auto":
        # 客户区截图跳过 PrintWindow（它只能整窗渲染），避免裁切错位
        methods = ["bitblt", "screen"] if client else ["print", "bitblt", "screen"]
    else:
        methods = [method]

    buf = None
    used = None
    fallback = None
    for m in methods:
        if m == "print":
            candidate = _grab_printwindow(hwnd, win_w, win_h)
            if candidate and client:
                candidate = _crop_bgra(candidate, win_w, off_x, off_y, width, height)
        elif m == "bitblt":
            candidate = _grab_bitblt(hwnd, 0, 0, width, height,
                                     from_screen=False, client_dc=client)
        elif m == "screen":
            candidate = _grab_bitblt(hwnd, cx, cy, width, height, from_screen=True)
        else:
            raise SystemExit(f"未知截图方式：{m}（可选 auto|print|bitblt|screen）")
        if not candidate:
            continue
        if not _is_all_black(candidate):
            buf, used = candidate, m
            break
        if fallback is None:
            fallback = (candidate, m)  # 全黑时先记下，最后兜底
    if buf is None and fallback is not None:
        buf, used = fallback
    if not buf:
        raise SystemExit("截图失败：所有方式都返回空数据")

    rgb = _bgra_to_rgb(buf, width, height)
    write_png(out_path, width, height, rgb)
    return {"path": out_path, "width": width, "height": height, "method": used,
            "client": client}


# --------------------------------------------------------------------------- #
# 点击与输入
# --------------------------------------------------------------------------- #
VK = {
    "enter": 0x0D, "return": 0x0D, "tab": 0x09, "esc": 0x1B, "escape": 0x1B,
    "space": 0x20, "backspace": 0x08, "delete": 0x2E, "del": 0x2E,
    "home": 0x24, "end": 0x23, "insert": 0x2D,
    "left": 0x25, "up": 0x26, "right": 0x27, "down": 0x28,
    "pageup": 0x21, "pagedown": 0x22,
    "ctrl": 0x11, "control": 0x11, "alt": 0x12, "shift": 0x10, "win": 0x5B,
    "=": 0xBB, "-": 0xBD, ",": 0xBC, ".": 0xBE, "/": 0xBF, ";": 0xBA,
    "'": 0xDE, "[": 0xDB, "]": 0xDD, "\\": 0xDC, "`": 0xC0,
}
for _i in range(1, 13):
    VK[f"f{_i}"] = 0x6F + _i


def _vk_for(token):
    t = token.lower()
    if t in VK:
        return VK[t]
    if len(token) == 1:
        ch = token.upper()
        if "A" <= ch <= "Z" or "0" <= ch <= "9":
            return ord(ch)
    raise SystemExit(f"无法识别的按键：'{token}'")


def _send_inputs(inputs):
    n = len(inputs)
    arr = (INPUT * n)(*inputs)
    sent = user32.SendInput(n, arr, ctypes.sizeof(INPUT))
    if sent != n:
        raise SystemExit(f"SendInput 失败：已发送 {sent}/{n}（错误码 {ctypes.get_last_error()}）")


def _key_event(vk=0, scan=0, flags=0):
    inp = INPUT()
    inp.type = INPUT_KEYBOARD
    inp.ki.wVk = vk
    inp.ki.wScan = scan
    inp.ki.dwFlags = flags
    return inp


def type_text(text):
    inputs = []
    for ch in text:
        if ch == "\n":
            inputs.append(_key_event(vk=VK["enter"]))
            inputs.append(_key_event(vk=VK["enter"], flags=KEYEVENTF_KEYUP))
        elif ch == "\t":
            inputs.append(_key_event(vk=VK["tab"]))
            inputs.append(_key_event(vk=VK["tab"], flags=KEYEVENTF_KEYUP))
        else:
            code = ord(ch)
            inputs.append(_key_event(scan=code, flags=KEYEVENTF_UNICODE))
            inputs.append(_key_event(scan=code, flags=KEYEVENTF_UNICODE | KEYEVENTF_KEYUP))
    if inputs:
        _send_inputs(inputs)


def send_keys(combo):
    tokens = [t.strip() for t in combo.split("+") if t.strip()]
    if not tokens:
        raise SystemExit("按键组合为空")
    key = tokens[-1]
    modifiers = tokens[:-1]
    inputs = []
    for mod in modifiers:
        inputs.append(_key_event(vk=_vk_for(mod)))
    vk = _vk_for(key)
    inputs.append(_key_event(vk=vk))
    inputs.append(_key_event(vk=vk, flags=KEYEVENTF_KEYUP))
    for mod in reversed(modifiers):
        inputs.append(_key_event(vk=_vk_for(mod), flags=KEYEVENTF_KEYUP))
    _send_inputs(inputs)


def click(hwnd, x, y, client=True, button="left", double=False, do_activate=True):
    if do_activate:
        activate(hwnd)
    if client:
        origin = wt.POINT(0, 0)
        user32.ClientToScreen(hwnd, ctypes.byref(origin))
        sx, sy = origin.x + x, origin.y + y
    else:
        sx, sy = x, y
    # 先“抖动”一下光标，确保目标窗口收到 WM_MOUSEMOVE，Godot/SDL 等引擎需要先更新
    # 悬停目标才会把随后的按下事件派发给正确的控件；直接瞬移+点击可能被忽略。
    user32.SetCursorPos(int(sx), int(sy))
    time.sleep(0.18)
    user32.SetCursorPos(int(sx) + 1, int(sy))
    time.sleep(0.03)
    user32.SetCursorPos(int(sx), int(sy))
    time.sleep(0.18)

    if button == "left":
        down, up = MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_LEFTUP
    elif button == "right":
        down, up = MOUSEEVENTF_RIGHTDOWN, MOUSEEVENTF_RIGHTUP
    elif button == "middle":
        down, up = MOUSEEVENTF_MIDDLEDOWN, MOUSEEVENTF_MIDDLEUP
    else:
        raise SystemExit(f"未知鼠标键：{button}（可选 left|right|middle）")

    def _one():
        user32.mouse_event(down, 0, 0, 0, None)
        time.sleep(0.04)
        user32.mouse_event(up, 0, 0, 0, None)

    _one()
    if double:
        time.sleep(0.08)
        _one()
    time.sleep(0.08)
    return {"screen_x": int(sx), "screen_y": int(sy), "client": client, "button": button}


# --------------------------------------------------------------------------- #
# CLI
# --------------------------------------------------------------------------- #
def _target_hwnd(args):
    return find_window(title=args.title, hwnd=args.hwnd, exact=getattr(args, "exact", False))


def cmd_list(args):
    windows = enum_windows(include_hidden=getattr(args, "all", False))
    flt = (args.filter or "").lower()
    if flt:
        windows = [w for w in windows if flt in w["title"].lower()]
    for w in windows:
        print(f"{w['hwnd']:#010x}  pid={w['pid']:<6} {w['width']:>4}x{w['height']:<4}  "
              f"[{w['class']}]  {w['title']}")
    print(f"共 {len(windows)} 个窗口")


def cmd_info(args):
    hwnd = _target_hwnd(args)
    import json
    print(json.dumps(window_info(hwnd), ensure_ascii=False, indent=2))


def cmd_screenshot(args):
    hwnd = _target_hwnd(args)
    if args.activate:
        activate(hwnd)
    result = capture(hwnd, args.out, method=args.method, client=args.client)
    print(f"截图已保存：{result['path']}  {result['width']}x{result['height']}  "
          f"method={result['method']}  client={result['client']}")


def cmd_click(args):
    hwnd = _target_hwnd(args)
    result = click(hwnd, args.x, args.y, client=(not args.screen), button=args.button,
                   double=args.double, do_activate=(not args.no_activate))
    print(f"已点击：屏幕坐标=({result['screen_x']}, {result['screen_y']}) "
          f"button={result['button']} client={result['client']} double={args.double}")


def cmd_type(args):
    hwnd = _target_hwnd(args)
    if not args.no_activate:
        activate(hwnd)
    type_text(args.text)
    print(f"已输入 {len(args.text)} 个字符")


def cmd_keys(args):
    hwnd = _target_hwnd(args)
    if not args.no_activate:
        activate(hwnd)
    send_keys(args.keys)
    print(f"已发送按键：{args.keys}")


def cmd_activate(args):
    hwnd = _target_hwnd(args)
    ok = activate(hwnd)
    print("已激活窗口" if ok else "已请求激活，但前台切换未确认（可能被系统限制）")


def build_parser():
    p = argparse.ArgumentParser(
        description="Windows 窗口控制工具：截图 / 点击 / 输入（零第三方依赖）",
        formatter_class=argparse.RawDescriptionHelpFormatter,
        epilog="用窗口标题子串或 --hwnd 定位窗口。坐标默认按客户区左上角计算，加 --screen 改为屏幕绝对坐标。",
    )
    sub = p.add_subparsers(dest="command", required=True)

    def add_target(sp):
        sp.add_argument("--title", help="窗口标题子串（不区分大小写）")
        sp.add_argument("--hwnd", type=lambda v: int(v, 0), help="直接指定窗口句柄（支持 0x 前缀）")
        sp.add_argument("--exact", action="store_true", help="标题精确匹配")

    sp = sub.add_parser("list", help="列出可见窗口")
    sp.add_argument("--filter", help="标题过滤（子串）")
    sp.add_argument("--all", action="store_true", help="包含不可见窗口")
    sp.set_defaults(func=cmd_list)

    sp = sub.add_parser("info", help="查看窗口信息")
    add_target(sp)
    sp.set_defaults(func=cmd_info)

    sp = sub.add_parser("screenshot", help="截图并保存为 PNG")
    add_target(sp)
    sp.add_argument("--out", required=True, help="输出 PNG 路径")
    sp.add_argument("--method", default="auto", choices=["auto", "print", "bitblt", "screen"],
                    help="截图方式，默认 auto（PrintWindow→BitBlt→屏幕区域）")
    sp.add_argument("--client", action="store_true", help="截取客户区（默认整个窗口）")
    sp.add_argument("--activate", action="store_true", help="截图前先激活窗口")
    sp.set_defaults(func=cmd_screenshot)

    sp = sub.add_parser("click", help="鼠标点击")
    add_target(sp)
    sp.add_argument("--x", type=int, required=True)
    sp.add_argument("--y", type=int, required=True)
    sp.add_argument("--screen", action="store_true", help="坐标按屏幕绝对坐标解释（默认客户区相对）")
    sp.add_argument("--button", default="left", choices=["left", "right", "middle"])
    sp.add_argument("--double", action="store_true", help="双击")
    sp.add_argument("--no-activate", action="store_true", help="点击前不激活窗口")
    sp.set_defaults(func=cmd_click)

    sp = sub.add_parser("type", help="输入文本（支持 Unicode/中文）")
    add_target(sp)
    sp.add_argument("--text", required=True)
    sp.add_argument("--no-activate", action="store_true")
    sp.set_defaults(func=cmd_type)

    sp = sub.add_parser("keys", help="发送按键组合，如 ctrl+a / enter / alt+f4")
    add_target(sp)
    sp.add_argument("--keys", required=True, help="组合键，用 + 连接，如 ctrl+a")
    sp.add_argument("--no-activate", action="store_true")
    sp.set_defaults(func=cmd_keys)

    sp = sub.add_parser("activate", help="将窗口切到前台")
    add_target(sp)
    sp.set_defaults(func=cmd_activate)

    return p


def main(argv=None):
    _set_dpi_aware()
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
        sys.stderr.reconfigure(encoding="utf-8")
    parser = build_parser()
    args = parser.parse_args(argv)
    args.func(args)


if __name__ == "__main__":
    main()
