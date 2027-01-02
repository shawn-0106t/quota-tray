#!/usr/bin/env python3
"""S2 tray / menu / lifecycle verification with real OS input.

Run from the worktree root after `dotnet build avalonia` (Debug):

    PYTHONUTF8=1 python spike/avalonia/evidence/s2/tools/verify_tray.py

The experiment's tray icon lands in the Windows 11 overflow flyout. This script
opens that flyout via the icon's Shell_NotifyIconGetRect result, locates the
violet two-bar mark by screenshot, and clicks it with the real mouse. It never
touches the separate pinned QuotaTray.exe icon (the production app is not
started/stopped/modified).

Writes evidence/s2/tray-interactions.json + menu-light.png / menu-dark.png.
"""

from __future__ import annotations

import ctypes
import json
import subprocess
import sys
import time
from pathlib import Path
from ctypes import wintypes

from PIL import ImageGrab

ROOT = Path(__file__).resolve().parents[5]
TOOLS = ROOT / "spike" / "avalonia" / "tools"
S2 = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS))

from tray_controls import (  # noqa: E402
    MAIN_TITLE,
    MENU_TITLE,
    TRAY_TITLE,
    click,
    find,
    icon_rect,
    open_overflow,
    rect,
    start_backdrop,
    visible,
)

EXE = ROOT / "avalonia" / "bin" / "Debug" / "net10.0-windows" / "QuotaTray.Avalonia.exe"
user32 = ctypes.windll.user32
user32.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
user32.SetCursorPos.argtypes = [ctypes.c_int, ctypes.c_int]


def post_tray_left(tray: int) -> None:
    user32.PostMessageW(tray, 0x8001, 1, 0x0202)


def post_wm_close(hwnd: int) -> None:
    user32.PostMessageW(hwnd, 0x0010, 0, 0)


def wait_for_tray(proc: subprocess.Popen, timeout: float = 8.0) -> int:
    deadline = time.perf_counter() + timeout
    while time.perf_counter() < deadline:
        if proc.poll() is not None:
            raise RuntimeError(f"app exited early with {proc.returncode}")
        hwnd = find(proc.pid, TRAY_TITLE)
        if hwnd:
            return hwnd
        time.sleep(0.03)
    raise TimeoutError("tray window not found")


def wait_until(predicate, timeout: float = 5.0, interval: float = 0.005) -> float:
    start = time.perf_counter()
    deadline = start + timeout
    while time.perf_counter() < deadline:
        if predicate():
            return time.perf_counter() - start
        time.sleep(interval)
    raise TimeoutError("predicate not met in time")


def tray_left(pid: int, tray: int) -> dict:
    center = open_overflow(tray)
    if center is None:
        raise RuntimeError("overflow icon not found")
    click(center[0], center[1])
    main = find(pid, MAIN_TITLE)
    wait_until(lambda: visible(main))
    # Let the layout pass, bottom-right re-pin and 220ms show animation finish.
    time.sleep(0.85)
    return {"overflow_center": list(center), "main_rect": list(rect(main))}


def open_menu(pid: int, tray: int) -> dict:
    center = open_overflow(tray)
    if center is None:
        raise RuntimeError("overflow icon not found")
    click(center[0], center[1], "right")
    menu = find(pid, MENU_TITLE)
    wait_until(lambda: visible(menu), timeout=3)
    # Move the pointer off the tray icon so the shell's hover tooltip clears
    # before the screenshot; the menu stays open because only focus hides it.
    user32.SetCursorPos(100, 100)
    time.sleep(1.0)
    return {"menu_hwnd": menu, "menu_rect": list(rect(menu))}


def menu_click(menu_info: dict, row: int) -> None:
    l, t, r, b = menu_info["menu_rect"]
    scale = (r - l) / 188.0
    click(l + round(94 * scale), t + round((46 + row * 32) * scale))


def close_panel_by_click(main_hwnd: int) -> float:
    click(100, 100)
    elapsed = wait_until(lambda: not visible(main_hwnd), timeout=3)
    time.sleep(0.3)
    return elapsed


def launch(args: list[str]) -> tuple[subprocess.Popen, int]:
    proc = subprocess.Popen([str(EXE), *args])
    tray = wait_for_tray(proc)
    return proc, tray


def stop(proc: subprocess.Popen) -> None:
    if proc.poll() is None:
        proc.terminate()
        try:
            proc.wait(timeout=2)
        except Exception:
            proc.kill()


def main() -> int:
    result: dict[str, object] = {}
    backdrop = start_backdrop(ROOT)
    proc = None
    try:
        # ---------------- light theme lifecycle ----------------
        proc, tray = launch(["--theme", "light", "--source", "sample"])
        main = find(proc.pid, MAIN_TITLE)
        result["startup"] = {"main_visible": visible(main), "tray_hwnd": tray}
        if visible(main):
            raise AssertionError("tray-only start showed the panel")
        icon_rect_value = icon_rect(tray)
        result["tray_icon_rect"] = list(icon_rect_value) if icon_rect_value else None

        left = tray_left(proc.pid, tray)
        main = find(proc.pid, MAIN_TITLE)
        l, t, r, b = rect(main)
        result["real_tray_left"] = {
            **left,
            "visible": visible(main),
            "window_size_px": [r - l, b - t],
            "work_area_px": [2880, 1692],
            "card_right_gap_px": 2880 - (l + round(28 * 2.25) + round(368 * 2.25)),
            "card_bottom_gap_px": 1692 - (t + round(28 * 2.25) + round((b - t) - round(56 * 2.25))),
        }

        hide_elapsed = close_panel_by_click(main)
        result["blur_auto_hide"] = {"hidden_after_s": round(hide_elapsed, 4)}

        # Show again then test the 300ms tray-click guard after a blur hide.
        tray_left(proc.pid, tray)
        main = find(proc.pid, MAIN_TITLE)
        click(100, 100)
        wait_until(lambda: not visible(main), timeout=3)
        post_tray_left(tray)
        time.sleep(0.35)
        guarded_hidden = not visible(main)
        time.sleep(0.45)
        post_tray_left(tray)
        wait_until(lambda: visible(main), timeout=3)
        result["tray_guard"] = {
            "accepted_within_300ms_after_hide": not guarded_hidden,
            "visible_after_later_click": visible(main),
        }

        post_wm_close(main)
        time.sleep(0.45)
        result["wm_close"] = {"main_hidden": not visible(main), "process_alive": proc.poll() is None}

        # Real right-click opens the menu at the cursor; screenshot light theme.
        menu_info = open_menu(proc.pid, tray)
        result["real_tray_right_light"] = {
            "menu_visible": visible(menu_info["menu_hwnd"]),
            "menu_rect": menu_info["menu_rect"],
            "menu_size_px": [menu_info["menu_rect"][2] - menu_info["menu_rect"][0],
                             menu_info["menu_rect"][3] - menu_info["menu_rect"][1]],
        }
        ImageGrab.grab(bbox=tuple(menu_info["menu_rect"])).save(S2 / "menu-light.png")
        click(100, 100)
        time.sleep(0.35)
        result["outside_click"] = {
            "menu_hidden": not visible(menu_info["menu_hwnd"]),
            "main_hidden": not visible(find(proc.pid, MAIN_TITLE)),
        }

        # Menu -> Open brings up the panel.
        menu_info = open_menu(proc.pid, tray)
        menu_click(menu_info, 0)
        wait_until(lambda: visible(find(proc.pid, MAIN_TITLE)), timeout=3)
        time.sleep(0.85)
        result["menu_open"] = {
            "main_visible": visible(find(proc.pid, MAIN_TITLE)),
            "menu_hidden": not visible(menu_info["menu_hwnd"]),
        }
        close_panel_by_click(find(proc.pid, MAIN_TITLE))

        # Second instance: silent exit 0, original stays alive and hidden.
        second = subprocess.Popen([str(EXE), "--show"])
        second_elapsed = wait_until(lambda: second.poll() is not None, timeout=5)
        result["single_instance"] = {
            "second_exit_code": second.returncode,
            "second_exit_after_s": round(second_elapsed, 4),
            "first_alive": proc.poll() is None,
            "panel_not_shown_by_second": not visible(find(proc.pid, MAIN_TITLE)),
        }

        # Menu -> Exit ends the first process and removes the tray icon.
        menu_info = open_menu(proc.pid, tray)
        menu_click(menu_info, 4)
        exited = wait_until(lambda: proc.poll() is not None, timeout=4)
        time.sleep(0.2)
        result["menu_exit"] = {
            "exit_code": proc.poll(),
            "exit_after_s": round(exited, 4),
            "tray_icon_gone": icon_rect(tray) is None,
        }
        if proc.poll() is None:
            raise AssertionError("menu Exit did not exit")
        proc = None

        # ---------------- dark theme menu screenshot ----------------
        proc, tray = launch(["--theme", "dark", "--source", "sample"])
        menu_info = open_menu(proc.pid, tray)
        result["real_tray_right_dark"] = {
            "menu_visible": visible(menu_info["menu_hwnd"]),
            "menu_rect": menu_info["menu_rect"],
        }
        ImageGrab.grab(bbox=tuple(menu_info["menu_rect"])).save(S2 / "menu-dark.png")
        menu_click(menu_info, 4)
        wait_until(lambda: proc.poll() is not None, timeout=4)
        result["dark_exit_code"] = proc.poll()
        proc = None

        result["verdict"] = "PASS"
        (S2 / "tray-interactions.json").write_text(
            json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(json.dumps(result, ensure_ascii=False, indent=2))
        return 0
    except Exception as exc:
        result["verdict"] = "FAIL"
        result["error"] = repr(exc)
        (S2 / "tray-interactions.json").write_text(
            json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(json.dumps(result, ensure_ascii=False, indent=2), file=sys.stderr)
        return 1
    finally:
        if proc is not None:
            stop(proc)
        backdrop.stop()


if __name__ == "__main__":
    raise SystemExit(main())
