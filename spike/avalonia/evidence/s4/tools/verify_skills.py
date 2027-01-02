#!/usr/bin/env python3
"""S4 Skills sheet: geometry, three-root fixture render, scroll, Refresh, empty.

Run from the worktree root after `dotnet build avalonia`:

    PYTHONUTF8=1 python spike/avalonia/evidence/s4/tools/verify_skills.py

Fixture skills live under .shots/s4/ (USERPROFILE + KIMI_CODE_HOME override), so
no real ~/.kimi-code or ~/.agents content is read or shown in evidence.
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
    EVIDENCE,
    ROOT,
    SHOTS,
    SKILLS_TITLE,
    assert_clean_backdrop,
    bring_backdrop_top,
    build_skills_fixture,
    capture,
    capture_to,
    click_dip,
    dwm_corner_preference,
    launch,
    margin_shadow_metrics,
    move_away,
    prepare_env,
    read_log,
    rect,
    save_json,
    skills_env,
    start_backdrop,
    stop,
    visible,
    wait_until,
    wait_window,
    wheel,
    write_skill,
)
from s4_common import click  # noqa: E402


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


def band_changed(a: Path, b: Path, box: tuple[int, int, int, int]) -> bool:
    diff = ImageChops.difference(Image.open(a).convert("RGB").crop(box),
                                 Image.open(b).convert("RGB").crop(box))
    return diff.getbbox() is not None


def main() -> int:
    result: dict[str, object] = {}
    home = SHOTS / "verify-skills-home"
    build_skills_fixture(home, extras=8)
    state = SHOTS / "verify-skills-state"
    if state.exists():
        shutil.rmtree(state)
    log_path = SHOTS / "verify-skills.log"
    env = prepare_env(state, log_path, skills_env(home))

    backdrop = start_backdrop(ROOT)
    proc = None
    proc_empty = None
    try:
        bring_backdrop_top()
        proc = launch(["--theme", "light", "--source", "sample", "--open", "skills"], env)
        hwnd = wait_window(proc.pid, SKILLS_TITLE)
        wait_until(lambda: "SkillsWindow rendered count=15" in read_log(log_path), timeout=8)
        time.sleep(0.9)
        move_away()
        log = read_log(log_path)
        scale = scale_of(hwnd)
        l, t, r, b = rect(hwnd)
        width_dip, height_dip = (r - l) / scale, (b - t) / scale
        wa = work_area()
        dx = (l + r) / 2.0 - (wa[0] + wa[2]) / 2.0
        dy = (t + b) / 2.0 - (wa[1] + wa[3]) / 2.0
        dwm = dwm_corner_preference(hwnd)
        assert abs(width_dip - 404.0) < 0.6, width_dip
        assert abs(height_dip - 520.0) < 0.6, height_dip
        assert abs(dx) <= 2.0 and abs(dy) <= 2.0, (dx, dy)
        assert dwm == 1, f"DWM corner preference {dwm}"
        first = capture(hwnd, "skills-light.png")
        assert_clean_backdrop(first)
        shadow = margin_shadow_metrics(first, scale)
        assert shadow["minLuma"] is not None and shadow["minLuma"] <= 124.0, shadow
        assert shadow["maxLuma"] - shadow["minLuma"] >= 2.0, shadow
        result["geometry"] = {
            "scale": scale,
            "widthDip": round(width_dip, 2),
            "heightDip": round(height_dip, 2),
            "centerOffsetPx": [round(dx, 2), round(dy, 2)],
            "dwmCornerPreference": dwm,
            "fixtureCount": 15,
            "shadowMargin": shadow,
        }

        # Wheel-scroll inside the list: header/summary band stays put, rows move.
        wheel(l + (r - l) // 2, t + round(300 * scale), -4)
        time.sleep(0.6)
        move_away()
        scrolled = SHOTS / "verify-skills-scrolled.png"
        capture_to(hwnd, scrolled)
        W, H = r - l, b - t
        header = (0, 0, W, int(88 * scale))
        content = (0, int(120 * scale), W, int(480 * scale))
        header_changed = band_changed(first, scrolled, header)
        content_changed = band_changed(first, scrolled, content)
        assert not header_changed, "title/summary band moved on list scroll"
        assert content_changed, "list content did not move on wheel"
        result["scroll"] = {
            "headerUnchanged": not header_changed,
            "contentChanged": content_changed,
        }

        # Refresh rescans: add one skill on disk, click Refresh, expect count=16.
        write_skill(home / ".kimi-code" / "skills" / "added-later",
                    "---\nname: added-later\ndescription: Added after the first scan.\n---\nBody")
        before_refresh_clicks = read_log(log_path).count("SkillsWindow rendered count=")
        click_dip(hwnd, scale, 334, 84)
        wait_until(lambda: "SkillsWindow rendered count=16" in read_log(log_path), timeout=8)
        time.sleep(0.7)
        move_away()
        assert read_log(log_path).count("SkillsWindow rendered count=") > before_refresh_clicks
        capture(hwnd, "skills-refreshed.png")
        result["refresh"] = {"rescanSawNewSkill": True, "count": 16}
        stop(proc)
        proc = None

        # Empty roots: neutral "No skills found" state, same fixed geometry.
        empty_home = SHOTS / "verify-skills-empty"
        if empty_home.exists():
            shutil.rmtree(empty_home)
        empty_home.mkdir(parents=True)
        empty_state = SHOTS / "verify-skills-empty-state"
        if empty_state.exists():
            shutil.rmtree(empty_state)
        empty_log = SHOTS / "verify-skills-empty.log"
        empty_env = prepare_env(empty_state, empty_log, skills_env(empty_home))
        proc_empty = launch(["--theme", "light", "--source", "sample", "--open", "skills"], empty_env)
        hwnd2 = wait_window(proc_empty.pid, SKILLS_TITLE)
        wait_until(lambda: "SkillsWindow rendered count=0" in read_log(empty_log), timeout=8)
        time.sleep(0.8)
        move_away()
        l2, t2, r2, b2 = rect(hwnd2)
        assert abs((r2 - l2) / scale - 404.0) < 0.6
        assert abs((b2 - t2) / scale - 520.0) < 0.6
        capture(hwnd2, "skills-empty.png")
        assert_clean_backdrop(EVIDENCE / "skills-empty.png")
        result["empty"] = {"renderedCount": 0, "sameFixedGeometry": True}

        result["verdict"] = "PASS"
        save_json("skills.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2))
        return 0
    except Exception as exc:
        result["verdict"] = "FAIL"
        result["error"] = repr(exc)
        save_json("skills.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2), file=sys.stderr)
        return 1
    finally:
        stop(proc)
        stop(proc_empty)
        backdrop.stop()


if __name__ == "__main__":
    raise SystemExit(main())
