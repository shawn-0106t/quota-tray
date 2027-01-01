#!/usr/bin/env python3
"""Capture real-window screenshots and Win32 facts for the S1 state matrix.

Usage (from the worktree root, DEBUG build already done):

    $env:PYTHONUTF8 = '1'
    python spike/avalonia/evidence/s1/tools/capture_states.py

The script resolves every path from its own location (no machine-specific
paths in the repository). It starts one process per state, waits for the
DEBUG-only `--report` geometry file (AppOptions.ReportPath), captures the
window's on-screen rectangle with Pillow's ImageGrab at physical pixels
(per-monitor-v2 DPI aware), records Win32 window facts, then terminates the
process. PNGs land in spike/avalonia/evidence/s1/; JSON lands in
spike/avalonia/evidence/s1/geometry/.

The window is anchored bottom-right exactly like the shipped panel, so its
right edge sits 16 DIP past the work-area corner (PLAN §4, accepted) and the
last 36 physical pixels at 225% are off-screen: the PNG is the visible part of
the window rectangle and `capture` records that clipping.
"""

from __future__ import annotations

import ctypes
import json
import subprocess
import sys
import time
from ctypes import wintypes
from pathlib import Path

from PIL import ImageGrab

ROOT = Path(__file__).resolve().parents[5]
S1 = Path(__file__).resolve().parents[1]
EXE = ROOT / "avalonia" / "bin" / "Debug" / "net10.0-windows" / "QuotaTray.Avalonia.exe"
GEOM = S1 / "geometry"

# Per-monitor-v2 DPI awareness: Win32 coordinates are physical pixels on this
# 225% display, matching what the Avalonia report records.
user32 = ctypes.windll.user32
user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
user32.GetWindowRect.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]
user32.GetWindowRect.restype = wintypes.BOOL
user32.GetClientRect.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]
user32.GetClientRect.restype = wintypes.BOOL
user32.GetWindowLongW.argtypes = [wintypes.HWND, ctypes.c_int]
user32.GetWindowLongW.restype = wintypes.LONG
user32.GetDpiForWindow.argtypes = [wintypes.HWND]
user32.GetDpiForWindow.restype = wintypes.UINT
user32.IsWindowVisible.argtypes = [wintypes.HWND]
user32.IsWindowVisible.restype = wintypes.BOOL
user32.GetWindow.argtypes = [wintypes.HWND, wintypes.UINT]
user32.GetWindow.restype = wintypes.HWND
dwmapi = ctypes.windll.dwmapi
dwmapi.DwmGetWindowAttribute.argtypes = [
    wintypes.HWND,
    wintypes.DWORD,
    ctypes.c_void_p,
    wintypes.DWORD,
]
dwmapi.DwmGetWindowAttribute.restype = ctypes.c_long

GWL_STYLE = -16
GWL_EXSTYLE = -20
WS_EX_TOPMOST = 0x00000008
WS_EX_TOOLWINDOW = 0x00000080
WS_EX_APPWINDOW = 0x00040000
WS_EX_LAYERED = 0x00080000
WS_EX_NOREDIRECTIONBITMAP = 0x00200000
DWMWA_WINDOW_CORNER_PREFERENCE = 33
GW_OWNER = 4

# name, theme args (None = follow system), tab args, extra args
MATRIX = [
    ("dark-kimi-managed", ["--theme", "dark"], ["--tab", "kimi"], ["--kimi", "managed"]),
    ("light-kimi-managed", ["--theme", "light"], ["--tab", "kimi"], ["--kimi", "managed"]),
    ("dark-deepseek-four", ["--theme", "dark"], ["--tab", "deepseek"], ["--deepseek", "four"]),
    ("light-deepseek-four", ["--theme", "light"], ["--tab", "deepseek"], ["--deepseek", "four"]),
    ("dark-kimi-wallet", ["--theme", "dark"], ["--tab", "kimi"], ["--kimi", "wallet"]),
    ("light-kimi-wallet", ["--theme", "light"], ["--tab", "kimi"], ["--kimi", "wallet"]),
    ("dark-kimi-legacy", ["--theme", "dark"], ["--tab", "kimi"], ["--kimi", "legacy"]),
    ("light-kimi-legacy", ["--theme", "light"], ["--tab", "kimi"], ["--kimi", "legacy"]),
    ("dark-kimi-empty", ["--theme", "dark"], ["--tab", "kimi"], ["--kimi", "empty"]),
    ("light-kimi-empty", ["--theme", "light"], ["--tab", "kimi"], ["--kimi", "empty"]),
    ("dark-deepseek-no-key", ["--theme", "dark"], ["--tab", "deepseek"], ["--deepseek", "no-key"]),
    ("light-deepseek-no-key", ["--theme", "light"], ["--tab", "deepseek"], ["--deepseek", "no-key"]),
    ("dark-deepseek-error", ["--theme", "dark"], ["--tab", "deepseek"], ["--deepseek", "error"]),
    ("light-deepseek-error", ["--theme", "light"], ["--tab", "deepseek"], ["--deepseek", "error"]),
    # Default path: no --theme flag, so the app follows the system Light/Dark setting.
    ("system-kimi-managed", [], ["--tab", "kimi"], ["--kimi", "managed"]),
]


def wait_for_json(path: Path, timeout: float = 15.0) -> dict:
    deadline = time.time() + timeout
    last_error = None
    while time.time() < deadline:
        if path.exists():
            try:
                data = json.loads(path.read_text(encoding="utf-8"))
                if data.get("window", {}).get("handle"):
                    return data
            except (OSError, json.JSONDecodeError) as exc:  # still being written
                last_error = exc
        time.sleep(0.05)
    raise TimeoutError(f"report {path} not ready within {timeout}s ({last_error})")


def window_facts(report: dict) -> dict:
    hwnd = wintypes.HWND(report["window"]["handle"])
    rect = wintypes.RECT()
    crect = wintypes.RECT()
    user32.GetWindowRect(hwnd, ctypes.byref(rect))
    user32.GetClientRect(hwnd, ctypes.byref(crect))
    style = user32.GetWindowLongW(hwnd, GWL_STYLE) & 0xFFFFFFFF
    ex_style = user32.GetWindowLongW(hwnd, GWL_EXSTYLE) & 0xFFFFFFFF
    corner = ctypes.c_int(-1)
    corner_hr = dwmapi.DwmGetWindowAttribute(
        hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ctypes.byref(corner), ctypes.sizeof(corner)
    )
    owner = user32.GetWindow(hwnd, GW_OWNER)
    return {
        "handle": int(report["window"]["handle"]),
        "visible": bool(user32.IsWindowVisible(hwnd)),
        "windowRectPx": {
            "left": rect.left,
            "top": rect.top,
            "right": rect.right,
            "bottom": rect.bottom,
            "width": rect.right - rect.left,
            "height": rect.bottom - rect.top,
        },
        "clientRectPx": {"width": crect.right, "height": crect.bottom},
        "windowDpi": int(user32.GetDpiForWindow(hwnd)),
        "style": f"0x{style:08X}",
        "exStyle": f"0x{ex_style:08X}",
        "topmost": bool(ex_style & WS_EX_TOPMOST),
        "toolWindow": bool(ex_style & WS_EX_TOOLWINDOW),
        "appWindow": bool(ex_style & WS_EX_APPWINDOW),
        "layered": bool(ex_style & WS_EX_LAYERED),
        "noRedirectionBitmap": bool(ex_style & WS_EX_NOREDIRECTIONBITMAP),
        "hasOwner": owner is not None and int(owner) != 0,
        "dwmCornerPreference": int(corner.value),
        "dwmCornerQueryHr": f"0x{corner_hr & 0xFFFFFFFF:08X}",
    }


def capture_one(name: str, theme_args, tab_args, state_args) -> dict:
    report_path = GEOM / f"{name}.json"
    if report_path.exists():
        report_path.unlink()
    args = theme_args + tab_args + state_args + ["--report", str(report_path)]
    proc = subprocess.Popen([str(EXE), *args], cwd=str(ROOT))
    try:
        report = wait_for_json(report_path)
        time.sleep(0.35)  # let the first painted frames settle
        if proc.poll() is not None:
            raise RuntimeError(f"{name}: app exited early with code {proc.returncode}")
        facts = window_facts(report)
        r = facts["windowRectPx"]
        sw = user32.GetSystemMetrics(0)
        sh = user32.GetSystemMetrics(1)
        x0, y0 = max(0, r["left"]), max(0, r["top"])
        x1, y1 = min(sw, r["right"]), min(sh, r["bottom"])
        image = ImageGrab.grab(bbox=(x0, y0, x1, y1), all_screens=True)
        png = S1 / f"{name}.png"
        image.save(png)
        scale = report["screen"]["scaling"]
        crop = {
            "offsetX": x0,
            "offsetY": y0,
            "width": x1 - x0,
            "height": y1 - y0,
            "offscreenRightPx": max(0, r["right"] - sw),
            "offscreenBottomPx": max(0, r["bottom"] - sh),
        }
        return {
            "name": name,
            "png": png.name,
            "args": args[:-2],
            "report": f"geometry/{name}.json",
            "capture": crop,
            "win32": facts,
            "reportSummary": {
                "actualThemeVariant": report["themeVariants"]["actual"],
                "clientWidthDip": report["window"]["clientWidthDip"],
                "clientHeightDip": report["window"]["clientHeightDip"],
                "positionX": report["window"]["positionX"],
                "positionY": report["window"]["positionY"],
                "expectedX": report["window"]["expectedX"],
                "expectedY": report["window"]["expectedY"],
                "cardWidthDip": report["card"]["width"],
                "cardHeightDip": report["card"]["height"],
                "expectedWindowHeightDip": report["card"]["expectedWindowHeightDip"],
                "dwmDisableRoundHr": report["window"]["dwmDisableRoundHr"],
                "state": report["state"],
                "scale": scale,
            },
        }
    finally:
        if proc.poll() is None:
            proc.terminate()
            try:
                proc.wait(timeout=5)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait(timeout=5)


def main() -> int:
    if not EXE.exists():
        print(f"missing debug build: {EXE}", file=sys.stderr)
        return 1
    GEOM.mkdir(parents=True, exist_ok=True)
    results = []
    for name, theme_args, tab_args, state_args in MATRIX:
        try:
            item = capture_one(name, theme_args, tab_args, state_args)
        except Exception as exc:  # noqa: BLE001 - report and continue the matrix
            print(f"FAIL {name}: {exc}", file=sys.stderr)
            results.append({"name": name, "error": str(exc)})
            continue
        results.append(item)
        s = item["reportSummary"]
        w = item["win32"]["windowRectPx"]
        c = item["capture"]
        print(
            f"{name:<24} theme={s['actualThemeVariant']:<5} card={s['cardHeightDip']:.2f}dip "
            f"win={w['width']}x{w['height']}px@({w['left']},{w['top']}) "
            f"png={c['width']}x{c['height']} offRight={c['offscreenRightPx']}px "
            f"topmost={item['win32']['topmost']} cornerPref={item['win32']['dwmCornerPreference']} "
            f"owner={item['win32']['hasOwner']}"
        )
    (GEOM / "window-facts.json").write_text(
        json.dumps(results, indent=2, ensure_ascii=False) + "\n", encoding="utf-8"
    )
    failed = [r for r in results if "error" in r]
    print(f"captured {len(results) - len(failed)}/{len(results)} states; facts -> geometry/window-facts.json")
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
