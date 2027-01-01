#!/usr/bin/env python3
"""Real-window checks for the S1 shell: shadow fade, transparency, and live tab clicks.

    $env:PYTHONUTF8 = '1'
    python spike/avalonia/evidence/s1/tools/verify_window.py

Part A (shadow + transparency): starts a static solid-colour topmost backdrop
(tools/backdrop.py, #7A8088, covering the moved window), launches the panel in
dark and light, moves it to a fully on-screen spot (HWND_TOPMOST), captures it
WITH the window, hides it (ShowWindow SW_HIDE), captures the bare backdrop,
re-shows it and captures again. Diffing with vs without gives the window's
actual visual contribution at 225%: the shadow over the backdrop, exact
transparency in the margins/rounded-off corners, and nothing at the window
boundary where the shadow has faded out.

Part B (tab interaction): launches the real light Kimi-managed window, clicks
the DeepSeek cell with the OS mouse, checks the window grew and re-pinned its
bottom-right corner while the segmented control switched, then clicks Kimi and
checks it returned. Saves both post-click captures.

Writes geometry/window-verification.json.
"""

from __future__ import annotations

import ctypes
import json
import subprocess
import sys
import time
from ctypes import wintypes
from pathlib import Path

import numpy as np
from PIL import ImageGrab

ROOT = Path(__file__).resolve().parents[5]
S1 = Path(__file__).resolve().parents[1]
GEOM = S1 / "geometry"
HERE = Path(__file__).resolve().parent
EXE = ROOT / "avalonia" / "bin" / "Debug" / "net10.0-windows" / "QuotaTray.Avalonia.exe"
BACKDROP_HEX = "#7A8088"
BACKDROP_RGB = (0x7A, 0x80, 0x88)

user32 = ctypes.windll.user32
user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
user32.GetWindowRect.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]
user32.GetWindowRect.restype = wintypes.BOOL
user32.SetWindowPos.argtypes = [
    wintypes.HWND, wintypes.HWND, ctypes.c_int, ctypes.c_int,
    ctypes.c_int, ctypes.c_int, wintypes.UINT,
]
user32.SetWindowPos.restype = wintypes.BOOL
user32.ShowWindow.argtypes = [wintypes.HWND, ctypes.c_int]
user32.ShowWindow.restype = wintypes.BOOL
user32.IsWindowVisible.argtypes = [wintypes.HWND]
user32.IsWindowVisible.restype = wintypes.BOOL
user32.SetCursorPos.argtypes = [ctypes.c_int, ctypes.c_int]
user32.SetCursorPos.restype = wintypes.BOOL
user32.mouse_event.argtypes = [wintypes.DWORD, wintypes.DWORD, wintypes.DWORD, wintypes.DWORD, ctypes.c_void_p]

SWP_NOSIZE = 0x0001
SWP_NOACTIVATE = 0x0010
SW_HIDE = 0
SW_SHOWNOACTIVATE = 4
HWND_TOPMOST = -1
MOUSEEVENTF_LEFTDOWN = 0x0002
MOUSEEVENTF_LEFTUP = 0x0004


def wait_for_json(path: Path, timeout: float = 15.0) -> dict:
    deadline = time.time() + timeout
    while time.time() < deadline:
        if path.exists():
            try:
                data = json.loads(path.read_text(encoding="utf-8"))
                if data.get("window", {}).get("handle"):
                    return data
            except (OSError, json.JSONDecodeError):
                pass
        time.sleep(0.05)
    raise TimeoutError(f"report {path.name} not ready")


def rect_of(hwnd: int) -> tuple[int, int, int, int]:
    r = wintypes.RECT()
    user32.GetWindowRect(wintypes.HWND(hwnd), ctypes.byref(r))
    return r.left, r.top, r.right, r.bottom


def start_app(name: str, args: list[str]) -> tuple[subprocess.Popen, dict, Path]:
    report_path = GEOM / f"{name}.json"
    if report_path.exists():
        report_path.unlink()
    proc = subprocess.Popen([str(EXE), *args, "--report", str(report_path)], cwd=str(ROOT))
    report = wait_for_json(report_path)
    time.sleep(0.5)
    return proc, report, report_path


def stop_proc(proc: subprocess.Popen) -> None:
    if proc.poll() is None:
        proc.terminate()
        try:
            proc.wait(timeout=5)
        except subprocess.TimeoutExpired:
            proc.kill()
            proc.wait(timeout=5)


def start_backdrop() -> subprocess.Popen:
    proc = subprocess.Popen(
        [sys.executable, str(HERE / "backdrop.py"), BACKDROP_HEX],
        stdout=subprocess.PIPE,
        text=True,
        encoding="utf-8",
    )
    line = proc.stdout.readline().strip() if proc.stdout else ""
    if not line.startswith("READY"):
        stop_proc(proc)
        raise RuntimeError(f"backdrop did not start: {line!r}")
    time.sleep(0.4)
    return proc


def grab(rect: tuple[int, int, int, int]):
    """Grab the on-screen part of rect. ImageGrab pads out-of-screen pixels
    with white, so clip to the physical screen first (the anchored window's
    right 36px are off-screen at 225%)."""
    sw = user32.GetSystemMetrics(0)
    sh = user32.GetSystemMetrics(1)
    left, top, right, bottom = rect
    clipped = (max(0, left), max(0, top), min(sw, right), min(sh, bottom))
    return ImageGrab.grab(bbox=clipped, all_screens=True).convert("RGB")


def run_shadow(theme: str) -> dict:
    backdrop = start_backdrop()
    proc, report, _ = start_app(
        f"shadow-{theme}",
        ["--theme", theme, "--tab", "kimi", "--kimi", "managed"],
    )
    try:
        hwnd = int(report["window"]["handle"])
        anchored = rect_of(hwnd)
        scale = report["screen"]["scaling"]
        card_h_px = int(round(report["card"]["height"] * scale))
        card_w_px = int(round(report["card"]["width"] * scale))
        card_x = int(round(report["card"]["x"] * scale))
        card_y = int(round(report["card"]["y"] * scale))

        # Put the panel above the static backdrop, fully on screen.
        moved = user32.SetWindowPos(
            wintypes.HWND(hwnd), wintypes.HWND(HWND_TOPMOST), 300, 150, 0, 0,
            SWP_NOSIZE | SWP_NOACTIVATE,
        )
        time.sleep(0.45)
        rect = rect_of(hwnd)
        left, top, right, bottom = rect
        W, H = right - left, bottom - top
        with_img = grab(rect)

        # Hide the panel: the solid backdrop is now what the camera sees.
        user32.ShowWindow(wintypes.HWND(hwnd), SW_HIDE)
        time.sleep(0.4)
        hidden_visible = bool(user32.IsWindowVisible(wintypes.HWND(hwnd)))
        bg_img = grab(rect)
        bg_again = grab(rect)

        # Re-show the panel topmost and capture again for a stability check.
        user32.SetWindowPos(
            wintypes.HWND(hwnd), wintypes.HWND(HWND_TOPMOST), 300, 150, 0, 0,
            SWP_NOSIZE | SWP_NOACTIVATE,
        )
        user32.ShowWindow(wintypes.HWND(hwnd), SW_SHOWNOACTIVATE)
        time.sleep(0.4)
        with_again = grab(rect)
        user32.ShowWindow(wintypes.HWND(hwnd), SW_HIDE)

        a = np.asarray(with_img).astype(np.int16)
        b = np.asarray(bg_img).astype(np.int16)
        diff = np.abs(a - b).max(axis=2)

        bg_colors = bg_img.getcolors(maxcolors=1 << 24) or []
        bg_total = sum(c for c, _ in bg_colors)
        bg_mode = max(bg_colors, key=lambda cv: cv[0]) if bg_colors else (0, None)
        bg_uniform = bool(bg_mode[0] == bg_total and bg_mode[1] == BACKDROP_RGB)

        card_left, card_top = card_x, card_y
        card_right, card_bottom = card_x + card_w_px, card_y + card_h_px

        def side_profile(side: str) -> dict:
            values = []
            if side == "top":
                max_d = card_top
                for d in range(1, max_d + 1):
                    values.append(int(diff[card_top - d, card_left:card_right].max()))
            elif side == "bottom":
                max_d = H - card_bottom
                for d in range(1, max_d + 1):
                    values.append(int(diff[card_bottom + d - 1, card_left:card_right].max()))
            elif side == "left":
                max_d = card_left
                for d in range(1, max_d + 1):
                    values.append(int(diff[card_top:card_bottom, card_left - d].max()))
            else:
                max_d = W - card_right
                for d in range(1, max_d + 1):
                    values.append(int(diff[card_top:card_bottom, card_right + d - 1].max()))
            distances = list(range(1, max_d + 1))
            support = {t: max([d for d, v in zip(distances, values) if v >= t], default=0) for t in (1, 2, 4)}
            return {
                "distanceFromCardEdgePx": distances,
                "maxDiffByDistance": values,
                "supportDistancePx": support,
                "distanceFromCardEdgeDip": round(support[2] / scale, 2),
                "outerEdgeMaxDiff": values[-1] if values else 0,
                "shadowRoomToWindowEdgePx": max_d,
            }

        sides = {s: side_profile(s) for s in ("top", "bottom", "left", "right")}
        # At the outer window boundary the shadow should have faded completely.
        boundary = {
            "row0MaxDiff": int(diff[0, :].max()),
            "rowLastMaxDiff": int(diff[H - 1, :].max()),
            "col0MaxDiff": int(diff[:, 0].max()),
            "colLastMaxDiff": int(diff[:, W - 1].max()),
        }
        # Top rounded corners: outside the 27px arc and away from the downward
        # shadow, the window must be fully transparent (diff 0 -> backdrop shows).
        corner_points = {
            "topLeft": (card_left + 2, card_top + 2),
            "topRight": (card_right - 3, card_top + 2),
            "bottomLeft": (card_left + 2, card_bottom - 3),
            "bottomRight": (card_right - 3, card_bottom - 3),
        }
        corners = {}
        for name, (px, py) in corner_points.items():
            patch = diff[py - 1:py + 2, px - 1:px + 2]
            corners[name] = {"at": [px, py], "maxDiff3x3": int(patch.max())}

        # Direct transparency proof: points in the 28 DIP margin far from any
        # shadow show the bare backdrop through the window.
        margin_points = {
            "topLeft": (3, 3),
            "topRight": (W - 4, 3),
            "bottomLeft": (3, H - 4),
            "bottomRight": (W - 4, H - 4),
            "leftMiddle": (3, H // 2),
            "topMiddle": (W // 2, 3),
        }
        transparent_margin = {}
        for name, (px, py) in margin_points.items():
            rgb = tuple(with_img.getpixel((px, py)))
            transparent_margin[name] = {
                "at": [px, py],
                "rgb": list(rgb),
                "equalsBackdrop": rgb == BACKDROP_RGB,
            }

        # Where does the rendered shadow reach compared with the nominal CSS
        # blur 18 / offsetY 8? Report the per-axis peak location too.
        full_profile = {s: v["maxDiffByDistance"] for s, v in sides.items()}
        return {
            "theme": theme,
            "backdropHex": BACKDROP_HEX,
            "backdropUniformWhenHidden": bool(bg_uniform),
            "backdropModeRgb": list(bg_mode[1]) if bg_mode[1] else None,
            "backdropModeFraction": round(bg_mode[0] / bg_total, 5) if bg_total else 0,
            "anchoredWindowRectPx": {"left": anchored[0], "top": anchored[1], "right": anchored[2], "bottom": anchored[3]},
            "movedToFullyOnScreen": bool(moved),
            "windowRectPx": {"left": left, "top": top, "right": right, "bottom": bottom, "width": W, "height": H},
            "scale": scale,
            "cardRectInWindowPx": {"x": card_x, "y": card_y, "w": card_w_px, "h": card_h_px},
            "shadowRoomPx": int(round(28 * scale)),
            "hiddenAfterShowWindowFalse": not hidden_visible,
            "windowStableBetweenTwoGrabs": bool(np.array_equal(np.asarray(with_img), np.asarray(with_again))),
            "windowVariationMax": int(
                np.abs(np.asarray(with_img).astype(np.int16) - np.asarray(with_again).astype(np.int16)).max()
            ),
            "sides": sides,
            "outerWindowBoundary": boundary,
            "transparentCornerDiffs": corners,
            "transparentMarginSamples": transparent_margin,
            "shadowMaxDiffOverWindow": int(diff.max()),
            "diffNotFromShadowCheck": {
                "note": "with the static backdrop, diff>0 outside the card is the shadow only",
                "maxDiffInTopCornersMustBeZero": max(corners["topLeft"]["maxDiff3x3"], corners["topRight"]["maxDiff3x3"]),
            },
        }
    finally:
        stop_proc(proc)
        stop_proc(backdrop)


def rect_dict(rect: tuple[int, int, int, int]) -> dict:
    return {
        "left": rect[0], "top": rect[1], "right": rect[2], "bottom": rect[3],
        "width": rect[2] - rect[0], "height": rect[3] - rect[1],
    }


def find_white_center_x(image) -> float | None:
    """x-centre of the exact white seg-on fill in the header (light theme).
    The capture is clipped to the screen, so only the visible cells count."""
    arr = np.asarray(image)
    region = arr[150:240, :, :]
    mask = (region[:, :, 0] == 255) & (region[:, :, 1] == 255) & (region[:, :, 2] == 255)
    ys, xs = np.nonzero(mask)
    if len(xs) == 0:
        return None
    return float(xs.min() + xs.max()) / 2.0


def click(x: int, y: int) -> None:
    user32.SetCursorPos(x, y)
    time.sleep(0.15)
    user32.mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, None)
    time.sleep(0.07)
    user32.mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, None)


def click_until_rect(hwnd: int, x: int, y: int, target: tuple[int, int, int, int], attempts: int = 4) -> tuple[tuple[int, int, int, int], int]:
    """Click and wait for the content-driven resize. The first click normally
    lands; retrying covers focus/timing flakes of the synthetic OS click."""
    rect = rect_of(hwnd)
    for attempt in range(1, attempts + 1):
        click(x, y)
        time.sleep(0.9)
        rect = rect_of(hwnd)
        if rect == target:
            return rect, attempt
    return rect, attempts


def run_tab_click() -> dict:
    proc, report, _ = start_app(
        "interaction-light-tab-start",
        ["--theme", "light", "--tab", "kimi", "--kimi", "managed"],
    )
    try:
        hwnd = int(report["window"]["handle"])
        before = rect_of(hwnd)
        left, top, right, bottom = before
        track_w = 760  # 338 DIP * 2.25 physical px (measured in pixel-analysis)
        kimi_cx, ds_cx, cell_cy = 289, 665, 195

        img0 = grab(before)
        before_center = find_white_center_x(img0)

        target_ds = (before[0], bottom - 1352, before[2], bottom)
        click_until_rect(hwnd, left + ds_cx, top + cell_cy, target_ds)
        after_ds = rect_of(hwnd)
        img_ds = grab(after_ds)
        img_ds.save(S1 / "interaction-light-tab-deepseek.png")
        ds_center = find_white_center_x(img_ds)

        l2, t2, r2, b2 = after_ds
        click_until_rect(hwnd, l2 + kimi_cx, t2 + cell_cy, before)
        after_kimi = rect_of(hwnd)
        img_kimi = grab(after_kimi)
        img_kimi.save(S1 / "interaction-light-tab-kimi.png")
        kimi_center = find_white_center_x(img_kimi)

        def active(center):
            if center is None:
                return None
            return "kimi" if center < track_w / 2 else "deepseek"

        return {
            "trackWidthPx": track_w,
            "steps": [
                {
                    "step": "start",
                    "rect": rect_dict(before),
                    "segOnCenterX": before_center,
                    "activeCell": active(before_center),
                },
                {
                    "step": "click_deepseek_cell",
                    "clickAt": [left + ds_cx, top + cell_cy],
                    "rect": rect_dict(after_ds),
                    "segOnCenterX": ds_center,
                    "activeCell": active(ds_center),
                    "png": "interaction-light-tab-deepseek.png",
                },
                {
                    "step": "click_kimi_cell",
                    "clickAt": [l2 + kimi_cx, t2 + cell_cy],
                    "rect": rect_dict(after_kimi),
                    "segOnCenterX": kimi_center,
                    "activeCell": active(kimi_center),
                    "png": "interaction-light-tab-kimi.png",
                },
            ],
            "checks": {
                "startActiveCellIsKimi": active(before_center) == "kimi",
                "deepseekGrewWindowHeight": after_ds[3] - after_ds[1] > before[3] - before[1],
                "deepseekKeptLeftAndBottom": after_ds[0] == before[0] and after_ds[3] == before[3],
                "deepseekActiveCellIsRight": active(ds_center) == "deepseek",
                "returnedToKimiRect": after_kimi == before,
                "kimiActiveCellIsLeft": active(kimi_center) == "kimi",
                "deepseekHeightPx": after_ds[3] - after_ds[1],
                "kimiHeightPx": before[3] - before[1],
            },
        }
    finally:
        stop_proc(proc)


def main() -> int:
    results = {
        "shadow": {theme: run_shadow(theme) for theme in ("dark", "light")},
        "tabClick": run_tab_click(),
    }
    out = GEOM / "window-verification.json"
    out.write_text(json.dumps(results, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    for theme, s in results["shadow"].items():
        sides = s["sides"]
        print(
            f"shadow {theme}: bgUniform={s['backdropUniformWhenHidden']} "
            f"windowStable={s['windowStableBetweenTwoGrabs']} "
            f"boundary={s['outerWindowBoundary']} "
            f"support(>=2)px t/b/l/r="
            f"{sides['top']['supportDistancePx'][2]}/{sides['bottom']['supportDistancePx'][2]}/"
            f"{sides['left']['supportDistancePx'][2]}/{sides['right']['supportDistancePx'][2]} "
            f"outerEdgeMax=t{sides['top']['outerEdgeMaxDiff']}/b{sides['bottom']['outerEdgeMaxDiff']}/"
            f"l{sides['left']['outerEdgeMaxDiff']}/r{sides['right']['outerEdgeMaxDiff']} "
            f"corners={ {k: v['maxDiff3x3'] for k, v in s['transparentCornerDiffs'].items()} }"
        )
    t = results["tabClick"]
    print("tabClick checks:", {k: v for k, v in t["checks"].items()})
    for step in t["steps"]:
        print("  ", step["step"], step["rect"], "active=", step["activeCell"], "segOnCenterX=", step["segOnCenterX"])
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
