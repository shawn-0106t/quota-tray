#!/usr/bin/env python3
"""S4 secondary windows via real tray menu + footer, and focus coordination.

Run from the worktree root after `dotnet build avalonia`:

    PYTHONUTF8=1 python spike/avalonia/evidence/s4/tools/verify_windows.py

Verifies:
  * footer Settings opens the sheet while the panel stays up;
  * losing focus while the sheet is open does not hide the panel;
  * closing Settings collapses a panel that did not regain focus (150 ms);
  * the real tray right-click menu's Settings and Skills rows are enabled and
    open the respective windows;
  * closing the Skills sheet via its close button and Settings via WM_CLOSE
    hide without destroying the windows; the tray process stays alive.
"""

from __future__ import annotations

import json
import shutil
import sys
import time
from ctypes import wintypes
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from s4_common import (  # noqa: E402
    ROOT,
    SETTINGS_TITLE,
    SHOTS,
    SKILLS_TITLE,
    bring_backdrop_top,
    build_skills_fixture,
    click,
    click_dip,
    find,
    launch,
    prepare_env,
    read_log,
    rect,
    save_json,
    skills_env,
    start_backdrop,
    stop,
    user32,
    visible,
    wait_until,
    wait_window,
)
from tray_controls import (  # noqa: E402
    MENU_TITLE,
    TRAY_TITLE,
    accent_center,
    icon_rect,
    open_overflow,
)

user32.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
MAIN_TITLE = "Quota Tray"


def scale_of(hwnd: int) -> float:
    return user32.GetDpiForWindow(hwnd) / 96.0


def menu_visible(pid: int, timeout: float) -> int:
    menu = find(pid, MENU_TITLE)
    try:
        wait_until(lambda: visible(menu), timeout=timeout, interval=0.03)
        return menu
    except TimeoutError:
        return 0


def open_app_menu(pid: int, tray: int) -> int:
    """Right-click the experiment's tray icon, coping with the Win11 overflow flyout."""
    ir = icon_rect(tray)
    if not ir:
        raise RuntimeError("Shell_NotifyIconGetRect returned no rect")
    cx, cy = (ir[0] + ir[2]) // 2, (ir[1] + ir[3]) // 2
    click(cx, cy, "right")
    menu = menu_visible(pid, 1.2)
    if menu:
        return menu
    # The icon may sit in the overflow flyout: open the flyout and find the
    # violet two-bar mark by screenshot, then right-click it.
    click(cx, cy, "left")
    time.sleep(0.8)
    center, count = accent_center((1500, 1250, 2500, 1685))
    if center:
        click(center[0], center[1], "right")
        menu = menu_visible(pid, 1.6)
        if menu:
            return menu
    # Some layouts open the overflow on the first right click instead.
    center, count = accent_center((1500, 1250, 2500, 1685))
    if center:
        click(center[0], center[1], "right")
        menu = menu_visible(pid, 1.6)
        if menu:
            return menu
    raise RuntimeError("tray menu did not open")


def click_menu_row(menu: int, row: int) -> None:
    l, t, _r, _b = rect(menu)
    scale = scale_of(menu)
    click(l + round(94 * scale), t + round((46 + row * 32) * scale))


def main() -> int:
    result: dict[str, object] = {}
    home = SHOTS / "verify-windows-home"
    build_skills_fixture(home)
    state = SHOTS / "verify-windows-state"
    if state.exists():
        shutil.rmtree(state)
    log_path = SHOTS / "verify-windows.log"
    env = prepare_env(state, log_path, skills_env(home))
    backdrop = start_backdrop(ROOT)
    proc = None
    proc_noauto = None
    try:
        bring_backdrop_top()
        proc = launch(["--theme", "light", "--source", "sample", "--show"], env)
        panel = wait_window(proc.pid, MAIN_TITLE)
        time.sleep(1.1)
        user32.SetCursorPos(60, 60)
        time.sleep(0.25)
        scale = scale_of(panel)
        l, t, r, b = rect(panel)
        log = read_log(log_path)

        # --- footer Settings opens the sheet; the panel stays visible ---
        y_footer = (b - t) / scale - 55.5
        click_dip(panel, scale, 257, y_footer)
        wait_until(lambda: "Settings opened" in read_log(log_path), timeout=5)
        settings = wait_window(proc.pid, SETTINGS_TITLE)
        assert visible(panel), "panel hid when Settings opened"
        result["footerSettings"] = {"opened": True, "panelVisible": True}

        # --- blur while the sheet is open must not hide the panel ---
        click(80, 80)
        time.sleep(0.7)
        assert visible(panel), "panel auto-hid on blur while settings was open"
        assert visible(settings), "settings hid on blur"
        result["blurSuppressed"] = {"panelStillVisible": True, "settingsStillVisible": True}

        # --- close settings with its close button: panel loses focus -> collapses ---
        click_dip(settings, scale_of(settings), 350, 52)
        wait_until(lambda: not visible(settings), timeout=4)
        wait_until(lambda: "Panel collapsed after settings close" in read_log(log_path), timeout=4)
        # HidePanel plays its 170 ms fade before the window is actually hidden.
        wait_until(lambda: not visible(panel), timeout=3)
        result["closeSettingsCollapsesPanel"] = {"settingsHidden": True, "panelHidden": True}

        # --- real tray right-click -> Settings row ---
        tray = find(proc.pid, TRAY_TITLE)
        assert tray, "tray host window missing"
        menu = open_app_menu(proc.pid, tray)
        assert visible(menu)
        click_menu_row(menu, 2)  # Settings
        wait_until(lambda: read_log(log_path).count("Settings opened") >= 2, timeout=5)
        settings = wait_window(proc.pid, SETTINGS_TITLE)
        assert visible(settings) and not visible(menu)
        result["trayMenuSettings"] = {"menuRow": "Settings", "settingsVisible": True, "menuHidden": True}

        # WM_CLOSE (Alt+F4 equivalent) hides the sheet; the app stays alive.
        user32.PostMessageW(settings, 0x0010, 0, 0)
        wait_until(lambda: not visible(settings), timeout=4)
        assert proc.poll() is None
        result["settingsWmClose"] = {"hidden": True, "processAlive": True}

        # --- real tray right-click -> Skills row ---
        menu = open_app_menu(proc.pid, tray)
        click_menu_row(menu, 3)  # Skills
        wait_until(lambda: "Skills opened" in read_log(log_path), timeout=5)
        skills = wait_window(proc.pid, SKILLS_TITLE)
        wait_until(lambda: "SkillsWindow rendered count=" in read_log(log_path), timeout=8)
        assert visible(skills) and not visible(menu)
        time.sleep(0.6)
        result["trayMenuSkills"] = {"menuRow": "Skills", "skillsVisible": True, "menuHidden": True}
        render_line = [line for line in read_log(log_path).splitlines() if "SkillsWindow rendered count=" in line][-1]
        result["skillsRenderLog"] = render_line.split(" ", 2)[-1]

        # Close skills with its close button; window hides, process stays.
        click_dip(skills, scale_of(skills), 350, 52)
        wait_until(lambda: not visible(skills), timeout=4)
        assert "Skills closed" in read_log(log_path)
        assert proc.poll() is None
        result["skillsClose"] = {"hidden": True, "processAlive": True}

        # --- --no-autohide must also suppress the post-settings-close collapse ---
        stop(proc)
        proc = None
        noauto_state = SHOTS / "verify-windows-noauto-state"
        if noauto_state.exists():
            shutil.rmtree(noauto_state)
        noauto_log = SHOTS / "verify-windows-noauto.log"
        noauto_env = prepare_env(noauto_state, noauto_log, skills_env(home))
        proc_noauto = launch(["--theme", "light", "--source", "sample", "--show", "--no-autohide",
                              "--open", "settings"], noauto_env)
        panel2 = wait_window(proc_noauto.pid, MAIN_TITLE)
        settings2 = wait_window(proc_noauto.pid, SETTINGS_TITLE)
        time.sleep(1.0)
        click(80, 80)  # blur the panel while the sheet is open (suppressed)
        time.sleep(0.5)
        click_dip(settings2, scale_of(settings2), 350, 52)  # close settings
        wait_until(lambda: not visible(settings2), timeout=4)
        time.sleep(0.9)
        assert visible(panel2), "panel collapsed despite --no-autohide"
        assert "Panel collapsed after settings close" not in read_log(noauto_log)
        result["noAutohideSuppressesCollapse"] = {
            "panelStillVisible": True,
            "collapseLogAbsent": True,
        }
        stop(proc_noauto)
        proc_noauto = None

        result["verdict"] = "PASS"
        save_json("windows.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2))
        return 0
    except Exception as exc:
        result["verdict"] = "FAIL"
        result["error"] = repr(exc)
        save_json("windows.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2), file=sys.stderr)
        return 1
    finally:
        stop(proc)
        stop(proc_noauto)
        backdrop.stop()


if __name__ == "__main__":
    raise SystemExit(main())
