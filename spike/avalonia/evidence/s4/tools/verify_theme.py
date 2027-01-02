#!/usr/bin/env python3
"""S4 runtime theme switching: all four app windows follow Windows Light/Dark.

Run from the worktree root after `dotnet build avalonia`:

    PYTHONUTF8=1 python spike/avalonia/evidence/s4/tools/verify_theme.py

The script flips the real HKCU AppsUseLightTheme value (broadcasting
WM_SETTINGCHANGE) while the app runs with --theme system, captures every window
in both themes, checks their luminance, and always restores the original value.
Evidence: spike/avalonia/evidence/s4/theme.json + theme-*.png.
"""

from __future__ import annotations

import ctypes
import json
import shutil
import sys
import time
import winreg
from ctypes import wintypes
from pathlib import Path

from PIL import Image, ImageStat

sys.path.insert(0, str(Path(__file__).resolve().parent))
from s4_common import (  # noqa: E402
    EVIDENCE,
    ROOT,
    SETTINGS_TITLE,
    SHOTS,
    SKILLS_TITLE,
    assert_clean_backdrop,
    bring_backdrop_top,
    build_skills_fixture,
    click,
    find,
    launch,
    open_overflow,
    prepare_env,
    prepare_clean_capture,
    read_log,
    rect,
    release_clean_capture,
    save_json,
    skills_env,
    start_backdrop,
    stop,
    user32,
    visible,
    wait_until,
    wait_window,
)
from tray_controls import MENU_TITLE, TRAY_TITLE  # noqa: E402

KEY = r"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"
MAIN_TITLE = "Quota Tray"

user32.SendMessageTimeoutW.argtypes = [
    wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPCWSTR,
    wintypes.UINT, wintypes.UINT, ctypes.POINTER(ctypes.c_ulonglong),
]


def read_light() -> int:
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, KEY, 0, winreg.KEY_QUERY_VALUE) as key:
        value, _ = winreg.QueryValueEx(key, "AppsUseLightTheme")
        return int(value)


def write_light(value: int) -> None:
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, KEY, 0, winreg.KEY_SET_VALUE) as key:
        winreg.SetValueEx(key, "AppsUseLightTheme", 0, winreg.REG_DWORD, int(value))
    result = ctypes.c_ulonglong()
    user32.SendMessageTimeoutW(0xFFFF, 0x001A, 0, "ImmersiveColorSet", 0x0002, 2000, ctypes.byref(result))


def grab(hwnd: int, name: str, inset_dip: float = 0.0) -> dict:
    l, t, r, b = rect(hwnd)
    from PIL import ImageGrab

    prepare_clean_capture(hwnd)
    time.sleep(0.15)
    image = ImageGrab.grab(bbox=(l, t, r, b))
    release_clean_capture(hwnd)
    if inset_dip:
        scale = user32.GetDpiForWindow(hwnd) / 96.0
        inset = round(inset_dip * scale)
        image = image.crop((inset, inset, image.width - inset, image.height - inset))
    path = EVIDENCE / name
    image.save(path)
    if not inset_dip:
        assert_clean_backdrop(path)
    median = ImageStat.Stat(image.convert("L")).median[0]
    return {"file": name, "sizePx": [r - l, b - t], "medianLuma": round(median, 1)}


def open_menu(pid: int, tray: int) -> int:
    center = open_overflow(tray)
    if center is None:
        raise RuntimeError("overflow tray icon not found")
    click(center[0], center[1], "right")
    menu = find(pid, MENU_TITLE)
    wait_until(lambda: visible(menu), timeout=4)
    user32.SetCursorPos(100, 100)
    time.sleep(0.8)
    return menu


def close_menu() -> None:
    click(100, 100)
    time.sleep(0.4)


def main() -> int:
    result: dict[str, object] = {}
    original = read_light()
    result["originalAppsUseLightTheme"] = original
    backdrop = start_backdrop(ROOT)
    proc_a = None
    proc_b = None
    proc_c = None
    try:
        write_light(1)
        time.sleep(0.4)

        # ---------------- run A: panel + settings + menu ----------------
        state_a = SHOTS / "verify-theme-state-a"
        if state_a.exists():
            shutil.rmtree(state_a)
        log_a = SHOTS / "verify-theme-a.log"
        env_a = prepare_env(state_a, log_a)
        bring_backdrop_top()
        proc_a = launch(["--theme", "system", "--source", "sample", "--show", "--no-autohide",
                         "--open", "settings"], env_a)
        settings = wait_window(proc_a.pid, SETTINGS_TITLE)
        panel = wait_window(proc_a.pid, MAIN_TITLE)
        time.sleep(1.3)
        user32.SetCursorPos(60, 60)
        time.sleep(0.35)

        shots: dict[str, object] = {}
        shots["settingsLight"] = grab(settings, "theme-light-settings.png")
        shots["panelLight"] = grab(panel, "theme-light-panel.png")

        write_light(0)
        wait_until(lambda: "Theme effective=dark configured=system forced=-" in read_log(log_a), timeout=6)
        time.sleep(1.0)
        user32.SetCursorPos(60, 60)
        time.sleep(0.3)
        shots["settingsDark"] = grab(settings, "theme-dark-settings.png")
        shots["panelDark"] = grab(panel, "theme-dark-panel.png")

        for base in ("settings", "panel"):
            light = shots[base + "Light"]["medianLuma"]
            dark = shots[base + "Dark"]["medianLuma"]
            assert light > 150, f"{base} light median luma {light}"
            assert dark < 110, f"{base} dark median luma {dark}"
            assert light - dark > 80, f"{base} did not visibly flip: {light} -> {dark}"
        assert settings and visible(settings), "settings window vanished"
        stop(proc_a)
        proc_a = None

        # ---------------- run B: skills window ----------------
        write_light(1)
        time.sleep(0.4)
        fixture_home = SHOTS / "verify-skills-home"
        build_skills_fixture(fixture_home)
        state_b = SHOTS / "verify-theme-state-b"
        if state_b.exists():
            shutil.rmtree(state_b)
        log_b = SHOTS / "verify-theme-b.log"
        env_b = prepare_env(state_b, log_b, skills_env(fixture_home))
        bring_backdrop_top()
        proc_b = launch(["--theme", "system", "--source", "sample", "--open", "skills"], env_b)
        skills = wait_window(proc_b.pid, SKILLS_TITLE)
        wait_until(lambda: "SkillsWindow rendered count=" in read_log(log_b), timeout=8)
        time.sleep(0.8)
        user32.SetCursorPos(60, 60)
        time.sleep(0.3)
        shots["skillsLight"] = grab(skills, "theme-light-skills.png")

        write_light(0)
        wait_until(lambda: "Theme effective=dark configured=system forced=-" in read_log(log_b), timeout=6)
        time.sleep(1.0)
        shots["skillsDark"] = grab(skills, "theme-dark-skills.png")
        light = shots["skillsLight"]["medianLuma"]
        dark = shots["skillsDark"]["medianLuma"]
        assert light > 150 and dark < 110 and light - dark > 80, (light, dark)

        # Runtime switch back to light in the same process (same log line flips again).
        write_light(1)
        wait_until(lambda: read_log(log_b).count("Theme effective=light") >= 2, timeout=6)
        time.sleep(0.6)
        shots["skillsLightAgain"] = grab(skills, "theme-light-skills-again.png")
        assert shots["skillsLightAgain"]["medianLuma"] > 150
        stop(proc_b)
        proc_b = None

        # ---------------- run C: tray menu (DEBUG --open menu at the cursor) ----------------
        write_light(1)
        time.sleep(0.4)
        state_c = SHOTS / "verify-theme-state-c"
        if state_c.exists():
            shutil.rmtree(state_c)
        log_c = SHOTS / "verify-theme-c.log"
        env_c = prepare_env(state_c, log_c)
        user32.SetCursorPos(1400, 800)
        time.sleep(0.2)
        bring_backdrop_top()
        proc_c = launch(["--theme", "system", "--source", "sample", "--open", "menu"], env_c)
        wait_until(lambda: visible(find(proc_c.pid, MENU_TITLE)), timeout=8)
        menu = find(proc_c.pid, MENU_TITLE)
        time.sleep(0.7)
        user32.SetCursorPos(60, 60)
        time.sleep(0.2)
        shots["menuLight"] = grab(menu, "theme-light-menu.png", inset_dip=24.0)

        write_light(0)
        wait_until(lambda: "Theme effective=dark configured=system forced=-" in read_log(log_c), timeout=6)
        time.sleep(0.8)
        shots["menuDark"] = grab(menu, "theme-dark-menu.png", inset_dip=24.0)
        assert visible(menu), "menu closed during the system theme switch"
        light = shots["menuLight"]["medianLuma"]
        dark = shots["menuDark"]["medianLuma"]
        assert light > 150 and dark < 110 and light - dark > 80, (light, dark)
        stop(proc_c)
        proc_c = None

        write_light(original)
        time.sleep(0.9)
        restored = read_light()
        assert restored == original, (restored, original)
        result["restoredAppsUseLightTheme"] = restored
        result["shots"] = shots
        result["runALogThemeLines"] = [
            line for line in read_log(log_a).splitlines() if "Theme effective=" in line
        ]
        result["runBLogThemeLines"] = [
            line for line in read_log(log_b).splitlines() if "Theme effective=" in line
        ]
        result["runCLogThemeLines"] = [
            line for line in read_log(log_c).splitlines() if "Theme effective=" in line
        ]
        result["windows"] = ["panel", "settings", "skills", "menu"]
        result["verdict"] = "PASS"
        save_json("theme.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2))
        return 0
    except Exception as exc:
        result["verdict"] = "FAIL"
        result["error"] = repr(exc)
        save_json("theme.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2), file=sys.stderr)
        return 1
    finally:
        stop(proc_a)
        stop(proc_b)
        stop(proc_c)
        write_light(original)
        time.sleep(0.8)
        backdrop.stop()
        print("restored AppsUseLightTheme =", read_light())


if __name__ == "__main__":
    raise SystemExit(main())
