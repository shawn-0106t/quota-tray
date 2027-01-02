#!/usr/bin/env python3
"""S4 settings sheet: geometry/shadow, real-click save, isolated persistence, restart.

Run from the worktree root after `dotnet build avalonia`:

    PYTHONUTF8=1 python spike/avalonia/evidence/s4/tools/verify_settings.py

Evidence written to spike/avalonia/evidence/s4/settings.json + settings-*.png.
Never touches %APPDATA%\\QuotaTray or the HKCU Run value (checked, not assumed).
"""

from __future__ import annotations

import ctypes
import hashlib
import json
import os
import shutil
import sys
import time
import winreg
from pathlib import Path

from PIL import Image, ImageStat

sys.path.insert(0, str(Path(__file__).resolve().parent))
from s4_common import (  # noqa: E402
    EVIDENCE,
    ROOT,
    SHOTS,
    SETTINGS_TITLE,
    assert_clean_backdrop,
    capture,
    capture_to,
    click_dip,
    dwm_corner_preference,
    launch,
    margin_shadow_metrics,
    move_away,
    prepare_env,
    read_log,
    read_registry_value,
    rect,
    save_json,
    start_backdrop,
    stop,
    visible,
    wait_until,
    wait_window,
)


def sha256(path: Path) -> str | None:
    if not path.exists() or not path.is_file():
        return None
    return hashlib.sha256(path.read_bytes()).hexdigest()


def scale_of(hwnd: int) -> float:
    dpi = ctypes.windll.user32.GetDpiForWindow(hwnd)
    return dpi / 96.0 if dpi else 1.0


def work_area() -> tuple[int, int, int, int]:
    class RECT(ctypes.Structure):
        _fields_ = [("left", ctypes.c_long), ("top", ctypes.c_long),
                    ("right", ctypes.c_long), ("bottom", ctypes.c_long)]

    r = RECT()
    ctypes.windll.user32.SystemParametersInfoW(48, 0, ctypes.byref(r), 0)
    return r.left, r.top, r.right, r.bottom


def median_luma(path: Path) -> float:
    return ImageStat.Stat(Image.open(path).convert("L")).median[0]


def main() -> int:
    result: dict[str, object] = {}
    state = SHOTS / "verify-settings-state"
    if state.exists():
        shutil.rmtree(state)
    log_path = SHOTS / "verify-settings.log"
    env = prepare_env(state, log_path)

    real_settings = Path(os.environ.get("APPDATA", "")) / "QuotaTray" / "settings.json"
    real_before = (sha256(real_settings), real_settings.stat().st_mtime_ns if real_settings.exists() else None)
    run_before = read_registry_value(
        winreg.HKEY_CURRENT_USER, r"Software\Microsoft\Windows\CurrentVersion\Run", "QuotaTray")

    backdrop = start_backdrop(ROOT)
    proc = proc2 = proc3 = proc4 = proc5 = proc6 = None
    try:
        # ---------------- 1. geometry + shadow + immediate theme + save ----------------
        # --theme system (not a forced light pin): saving Dark must switch the
        # effective theme immediately, and the desktop is light right now.
        proc = launch(["--theme", "system", "--source", "sample", "--show", "--no-autohide",
                       "--open", "settings"], env)
        hwnd = wait_window(proc.pid, SETTINGS_TITLE)
        panel = wait_window(proc.pid, "Quota Tray")
        time.sleep(0.95)
        move_away()
        log = read_log(log_path)
        scale = scale_of(hwnd)
        l, t, r, b = rect(hwnd)
        width_dip, height_dip = (r - l) / scale, (b - t) / scale
        wa = work_area()
        center_dx = (l + r) / 2.0 - (wa[0] + wa[2]) / 2.0
        center_dy = (t + b) / 2.0 - (wa[1] + wa[3]) / 2.0
        dwm = dwm_corner_preference(hwnd)
        light_shot = capture(hwnd, "settings-light.png")
        assert_clean_backdrop(light_shot)
        shadow = margin_shadow_metrics(light_shot, scale)
        assert shadow["minLuma"] is not None and shadow["minLuma"] <= 124.0, shadow
        assert shadow["maxLuma"] - shadow["minLuma"] >= 2.0, shadow

        assert "SettingsWindow layout" in log, "no layout line in log"
        assert "clamped=False" in log, "default settings sheet should not be clamped at 225%"
        assert "height=675.00" in log, "expected content 618 + 56 + 1 = 675 DIP"
        assert abs(width_dip - 404.0) < 0.6, f"width {width_dip} DIP"
        assert abs(height_dip - 675.0) < 0.6, f"height {height_dip} DIP"
        assert abs(center_dx) <= 2.0 and abs(center_dy) <= 2.0, (center_dx, center_dy)
        assert dwm == 1, f"DWM corner preference {dwm}, expected DWMWCP_DONOTROUND=1"
        result["geometry"] = {
            "scale": scale,
            "windowPx": [r - l, b - t],
            "widthDip": round(width_dip, 2),
            "heightDip": round(height_dip, 2),
            "naturalCardDip": 618.0,
            "shadowRoomDip": 56.0,
            "roundingSpareDip": 1.0,
            "workAreaPx": list(wa),
            "centerOffsetPx": [round(center_dx, 2), round(center_dy, 2)],
            "dwmCornerPreference": dwm,
            "clamped": False,
            "shadowMargin": shadow,
        }

        # Real clicks: Theme Dark, Refresh interval 10 min, Auto-start on.
        click_dip(hwnd, scale, 306, 111)
        click_dip(hwnd, scale, 242, 189)
        click_dip(hwnd, scale, 340, 251)
        time.sleep(0.35)
        capture(hwnd, "settings-selected.png")
        move_away()
        panel_before = SHOTS / "verify-settings-panel-before-save.png"
        capture_to(panel, panel_before)
        luma_before = median_luma(panel_before)
        click_dip(hwnd, scale, 201, 615)  # Save settings (fixed footer)
        hidden_after = wait_until(lambda: not visible(hwnd), timeout=4)
        time.sleep(0.6)
        panel_after = SHOTS / "verify-settings-panel-after-save.png"
        capture_to(panel, panel_after)
        luma_after = median_luma(panel_after)
        assert luma_before > 150 and luma_after < 110, (luma_before, luma_after)
        log = read_log(log_path)
        assert "SaveSettings theme=dark interval=10 autostart=True" in log, log[-1500:]

        settings_file = state / "settings.json"
        assert settings_file.exists(), "isolated settings.json not written"
        saved = json.loads(settings_file.read_text(encoding="utf-8"))
        assert saved == {
            "Theme": "dark",
            "RefreshMinutes": 10,
            "AutoStart": True,
            "ActiveTab": "kimi",
        }, saved
        # The shipped app's config and the HKCU Run value are untouched.
        real_after = (sha256(real_settings), real_settings.stat().st_mtime_ns if real_settings.exists() else None)
        run_after = read_registry_value(
            winreg.HKEY_CURRENT_USER, r"Software\Microsoft\Windows\CurrentVersion\Run", "QuotaTray")
        assert real_after == real_before, "real %APPDATA%\\QuotaTray\\settings.json changed"
        assert run_after == run_before, "HKCU Run \\QuotaTray changed"
        assert proc.poll() is None, "app exited on Save"
        result["save"] = {
            "settingsPath": "isolated QUOTA_TRAY_AVALONIA_STATE_DIR/settings.json",
            "saved": saved,
            "windowHiddenAfterSave": True,
            "hiddenAfterS": round(hidden_after, 3),
            "realAppDataSettingsUnchanged": real_after == real_before,
            "runValueUnchanged": run_after == run_before,
            "processAlive": proc.poll() is None,
            "themeAppliedImmediately": {
                "panelMedianLumaBefore": luma_before,
                "panelMedianLumaAfter": luma_after,
            },
        }
        stop(proc)
        proc = None

        # ---------------- 2. restart readback ----------------
        log2_path = SHOTS / "verify-settings-restart.log"
        env2 = prepare_env(state, log2_path)
        proc2 = launch(["--source", "sample", "--open", "settings"], env2)
        hwnd2 = wait_window(proc2.pid, SETTINGS_TITLE)
        time.sleep(1.0)
        move_away()
        log2 = read_log(log2_path)
        assert "Theme effective=dark configured=dark forced=-" in log2, log2
        assert "SettingsWindow backfill theme=dark interval=10 autostart=True" in log2, log2
        assert "SettingsWindow layout" in log2 and "height=675.00" in log2
        scale2 = scale_of(hwnd2)
        l2, t2, r2, b2 = rect(hwnd2)
        assert abs((r2 - l2) / scale2 - 404.0) < 0.6
        assert abs((b2 - t2) / scale2 - 675.0) < 0.6
        restarted = capture(hwnd2, "settings-restarted-dark.png")
        assert_clean_backdrop(restarted)
        shadow_dark = margin_shadow_metrics(restarted, scale2)
        assert shadow_dark["minLuma"] is not None and shadow_dark["minLuma"] <= 120.0, shadow_dark
        result["restartReadback"] = {
            "themeAppliedAtStartup": "dark",
            "backfill": {"theme": "dark", "refreshMinutes": 10, "autoStart": True},
            "widthDip": round((r2 - l2) / scale2, 2),
            "heightDip": round((b2 - t2) / scale2, 2),
            "shadowMarginDark": shadow_dark,
        }
        stop(proc2)
        proc2 = None

        # ---------------- 3. failed save keeps the sheet open ----------------
        blocked = SHOTS / "verify-settings-blocked"
        if blocked.exists():
            shutil.rmtree(blocked)
        (blocked / "settings.json").mkdir(parents=True)
        log3_path = SHOTS / "verify-settings-blocked.log"
        env3 = prepare_env(blocked, log3_path)
        proc3 = launch(["--theme", "light", "--source", "sample", "--open", "settings"], env3)
        hwnd3 = wait_window(proc3.pid, SETTINGS_TITLE)
        time.sleep(0.9)
        scale3 = scale_of(hwnd3)
        click_dip(hwnd3, scale3, 201, 615)
        time.sleep(0.8)
        move_away()
        log3 = read_log(log3_path)
        assert "SaveSettings failed" in log3, log3
        assert visible(hwnd3), "sheet hid even though the save failed"
        assert proc3.poll() is None
        assert (blocked / "settings.json").is_dir(), "blocked target was replaced"
        capture(hwnd3, "settings-save-failed.png")
        result["failedSave"] = {
            "stayedOpen": True,
            "logReportedFailure": True,
            "targetLeftUntouched": True,
        }
        stop(proc3)
        proc3 = None

        # ---------------- 4. ActiveTab persists on a real tab switch ----------------
        tab_state = SHOTS / "verify-settings-tab-state"
        if tab_state.exists():
            shutil.rmtree(tab_state)
        tab_log = SHOTS / "verify-settings-tab-click.log"
        tab_env = prepare_env(tab_state, tab_log)
        proc4 = launch(["--source", "sample", "--show", "--no-autohide"], tab_env)
        panel4 = wait_window(proc4.pid, "Quota Tray")
        time.sleep(1.0)
        click_dip(panel4, scale_of(panel4), 295.6, 86.7)  # DeepSeek tab
        wait_until(lambda: "ActiveTab saved = deepseek" in read_log(tab_log), timeout=5)
        time.sleep(0.5)
        assert (tab_state / "settings.json").exists(), "tab switch did not persist settings.json"
        saved_tab = json.loads((tab_state / "settings.json").read_text(encoding="utf-8"))
        assert saved_tab == {
            "Theme": "system",
            "RefreshMinutes": 5,
            "AutoStart": False,
            "ActiveTab": "deepseek",
        }, saved_tab
        stop(proc4)
        proc4 = None

        tab_log2 = SHOTS / "verify-settings-tab-restart.log"
        tab_env2 = prepare_env(tab_state, tab_log2)
        proc5 = launch(["--source", "sample", "--show", "--no-autohide"], tab_env2)
        wait_window(proc5.pid, "Quota Tray")
        time.sleep(0.9)
        log5 = read_log(tab_log2)
        assert "Theme effective=light configured=system forced=-" in log5, log5
        assert "MainWindow initial tab=DeepSeek theme=system" in log5, log5
        stop(proc5)
        proc5 = None

        # A DEBUG --tab override must not be written back by Save settings.
        tab_log3 = SHOTS / "verify-settings-tab-forced.log"
        tab_env3 = prepare_env(tab_state, tab_log3)
        proc6 = launch(["--theme", "light", "--tab", "kimi", "--show", "--no-autohide",
                        "--open", "settings"], tab_env3)
        hwnd6 = wait_window(proc6.pid, SETTINGS_TITLE)
        time.sleep(0.9)
        click_dip(hwnd6, scale_of(hwnd6), 201, 615)
        wait_until(lambda: not visible(hwnd6), timeout=4)
        time.sleep(0.3)
        saved_after_forced = json.loads((tab_state / "settings.json").read_text(encoding="utf-8"))
        assert saved_after_forced["ActiveTab"] == "deepseek", saved_after_forced
        stop(proc6)
        proc6 = None

        result["activeTabRoundTrip"] = {
            "clickedTabPersisted": "deepseek",
            "otherPreferencesUntouched": True,
            "reopenedWithoutFlag": "DeepSeek",
            "forcedTabSaveDidNotOverwrite": saved_after_forced["ActiveTab"],
        }

        result["verdict"] = "PASS"
        save_json("settings.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2))
        return 0
    except Exception as exc:
        result["verdict"] = "FAIL"
        result["error"] = repr(exc)
        save_json("settings.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2), file=sys.stderr)
        return 1
    finally:
        for p in (proc, proc2, proc3, proc4, proc5, proc6):
            stop(p)
        backdrop.stop()


if __name__ == "__main__":
    raise SystemExit(main())
