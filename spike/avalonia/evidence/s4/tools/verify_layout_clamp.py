#!/usr/bin/env python3
"""S4 settings clamp/scroll: 90% cap path forced with --settings-max-height.

Run from the worktree root after `dotnet build avalonia`:

    PYTHONUTF8=1 python spike/avalonia/evidence/s4/tools/verify_layout_clamp.py

The normal sheet at 225% is 675 DIP against a 676.8 DIP cap (work area 752 DIP
* 0.9), so it just fits. This run lowers the cap to 300 DIP with the DEBUG-only
--settings-max-height switch to exercise the same clamp branch: the window is
capped, the title bar and fixed Save footer stay put, and only the pane scrolls.
"""

from __future__ import annotations

import ctypes
import json
import shutil
import sys
import time
from pathlib import Path

from PIL import Image, ImageChops

sys.path.insert(0, str(Path(__file__).resolve().parent))
from s4_common import (  # noqa: E402
    ROOT,
    SETTINGS_TITLE,
    SHOTS,
    assert_clean_backdrop,
    bring_backdrop_top,
    capture,
    capture_to,
    dwm_corner_preference,
    launch,
    move_away,
    prepare_env,
    read_log,
    rect,
    save_json,
    start_backdrop,
    stop,
    wait_window,
    wheel,
)


def scale_of(hwnd: int) -> float:
    dpi = ctypes.windll.user32.GetDpiForWindow(hwnd)
    return dpi / 96.0 if dpi else 1.0


def changed(a: Path, b: Path, box: tuple[int, int, int, int]) -> bool:
    return ImageChops.difference(
        Image.open(a).convert("RGB").crop(box),
        Image.open(b).convert("RGB").crop(box),
    ).getbbox() is not None


def main() -> int:
    result: dict[str, object] = {}
    state = SHOTS / "verify-clamp-state"
    if state.exists():
        shutil.rmtree(state)
    log_path = SHOTS / "verify-clamp.log"
    env = prepare_env(state, log_path)
    backdrop = start_backdrop(ROOT)
    proc = None
    try:
        bring_backdrop_top()
        proc = launch(["--theme", "light", "--source", "sample", "--open", "settings",
                       "--settings-max-height", "300"], env)
        hwnd = wait_window(proc.pid, SETTINGS_TITLE)
        time.sleep(1.0)
        move_away()
        log = read_log(log_path)
        assert "clamped=True" in log, log
        assert "maxWindow=300.00" in log and "height=300.00" in log, log
        assert "naturalCard=618.00" in log
        scale = scale_of(hwnd)
        l, t, r, b = rect(hwnd)
        W, H = r - l, b - t
        assert abs(W / scale - 404.0) < 0.6
        assert abs(H / scale - 300.0) < 0.8, H / scale
        assert dwm_corner_preference(hwnd) == 1
        top = capture(hwnd, "settings-clamped-top.png")
        assert_clean_backdrop(top)

        # Wheel inside the pane scrolls only the middle; header and footer stay.
        wheel(l + W // 2, t + round(150 * scale), -5)
        time.sleep(0.7)
        move_away()
        bottom = SHOTS / "verify-settings-clamped-scrolled.png"
        capture_to(hwnd, bottom)
        header = (0, 0, W, int(72 * scale))
        footer = (0, int(214 * scale), W, int(272 * scale))
        middle = (0, int(80 * scale), W, int(205 * scale))
        header_changed = changed(top, bottom, header)
        footer_changed = changed(top, bottom, footer)
        middle_changed = changed(top, bottom, middle)
        assert not header_changed, "header moved while scrolling the clamped sheet"
        assert not footer_changed, "Save footer moved while scrolling the clamped sheet"
        assert middle_changed, "pane content did not scroll"

        result["geometry"] = {
            "scale": scale,
            "windowDip": [round(W / scale, 2), round(H / scale, 2)],
            "naturalCardDip": 618.0,
            "capDip": 300.0,
            "clamped": True,
        }
        result["scroll"] = {
            "headerUnchanged": not header_changed,
            "saveFooterUnchanged": not footer_changed,
            "middleChanged": middle_changed,
        }
        result["layoutLog"] = [line for line in log.splitlines() if "SettingsWindow layout" in line]
        result["verdict"] = "PASS"
        save_json("layout-clamp.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2))
        return 0
    except Exception as exc:
        result["verdict"] = "FAIL"
        result["error"] = repr(exc)
        save_json("layout-clamp.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2), file=sys.stderr)
        return 1
    finally:
        stop(proc)
        backdrop.stop()


if __name__ == "__main__":
    raise SystemExit(main())
