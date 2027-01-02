#!/usr/bin/env python3
"""S2 motion + clamp verification.

    PYTHONUTF8=1 python spike/avalonia/evidence/s2/tools/verify_motion.py

1. Tab motion on the deterministic S1 sample set: click DeepSeek and Kimi with
   the real mouse while sampling the top-level window rect and capturing the
   pre-grown taller window. The window should jump to the taller tab once and
   only settle to the final height after the shrink animation (~167ms).
2. Clamp: launch with the inert FixtureProbe `tall` scenario (18 rows) so the
   natural window exceeds the work area; assert the window caps at 728 DIP,
   header/tab and footer pixels stay fixed while the wheel scrolls the pane.

Writes evidence/s2/motion.json and PNGs next to this folder's parent.
"""

from __future__ import annotations

import ctypes
import json
import os
import subprocess
import sys
import threading
import time
from pathlib import Path

from PIL import Image, ImageChops, ImageGrab

ROOT = Path(__file__).resolve().parents[5]
TOOLS = ROOT / "spike" / "avalonia" / "tools"
S2 = Path(__file__).resolve().parents[1]
SHOTS = ROOT / ".shots"
sys.path.insert(0, str(TOOLS))

from tray_controls import click, rect, start_backdrop, wheel  # noqa: E402

EXE = ROOT / "avalonia" / "bin" / "Debug" / "net10.0-windows" / "QuotaTray.Avalonia.exe"
PROBE = ROOT / "spike" / "avalonia" / "tools" / "FixtureProbe" / "bin" / "Debug" / "net10.0" / "FixtureProbe.exe"
SCREEN_RIGHT = 2880
SCREEN_BOTTOM = 1800


def run_app(args: list[str], env_extra: dict[str, str] | None = None) -> subprocess.Popen:
    env = os.environ.copy()
    if env_extra:
        env.update(env_extra)
    return subprocess.Popen([str(EXE), *args], env=env)


def wait_report(path: Path, timeout: float = 10.0) -> dict:
    deadline = time.perf_counter() + timeout
    while time.perf_counter() < deadline:
        if path.exists():
            try:
                data = json.loads(path.read_text(encoding="utf-8"))
                if data.get("window", {}).get("handle"):
                    return data
            except Exception:
                pass
        time.sleep(0.03)
    raise TimeoutError(f"report not ready: {path.name}")


def grab(hwnd: int) -> tuple[Image.Image, tuple[int, int, int, int]]:
    l, t, r, b = rect(hwnd)
    bbox = (l, t, min(r, SCREEN_RIGHT), min(b, 1690))
    return ImageGrab.grab(bbox=bbox), bbox


def sample_rects(hwnd: int, duration: float, interval: float = 0.008) -> list[dict]:
    samples = []
    start = time.perf_counter()
    while time.perf_counter() - start < duration:
        l, t, r, b = rect(hwnd)
        samples.append({
            "t_ms": round((time.perf_counter() - start) * 1000, 1),
            "rect": [l, t, r, b],
            "height_px": b - t,
        })
        time.sleep(interval)
    return samples


def stop(proc: subprocess.Popen) -> None:
    if proc.poll() is None:
        proc.terminate()
        try:
            proc.wait(timeout=2)
        except Exception:
            proc.kill()


def tab_motion() -> dict:
    report_path = SHOTS / "motion-report.json"
    if report_path.exists():
        report_path.unlink()
    proc = run_app([
        "--show", "--theme", "light", "--no-autohide",
        "--kimi", "managed", "--deepseek", "four", "--report", str(report_path),
    ])
    try:
        report = wait_report(report_path)
        time.sleep(0.4)
        hwnd = int(report["window"]["handle"])
        initial = rect(hwnd)
        img0, _ = grab(hwnd)
        img0.save(S2 / "tab-motion-initial.png")

        # --- grow: Kimi (1255px) -> DeepSeek (1352px) ---
        click(initial[0] + 665, initial[1] + 195)
        grow = sample_rects(hwnd, 0.32)
        # capture mid-animation: the window is already pre-sized to 1352;
        # the card inside grows over 200ms.
        # (sampling started after click; grab immediately after the loop is the
        # final state; mid frames are captured in the second run below)
        time.sleep(0.3)
        grown = rect(hwnd)
        img_ds, _ = grab(hwnd)
        img_ds.save(S2 / "tab-motion-deepseek-final.png")

        # --- shrink: DeepSeek (1352px) -> Kimi (1255px) ---
        click(grown[0] + 289, grown[1] + 195)
        shrink = sample_rects(hwnd, 0.38)
        time.sleep(0.35)
        shrunk = rect(hwnd)
        img_kimi, _ = grab(hwnd)
        img_kimi.save(S2 / "tab-motion-kimi-final.png")

        grow_heights = sorted({s["height_px"] for s in grow})
        shrink_heights = sorted({s["height_px"] for s in shrink})
        settle_sample = next((s for s in shrink if s["height_px"] <= 1255), None)
        return {
            "initial_rect": list(initial),
            "deepseek_rect": list(grown),
            "kimi_rect": list(shrunk),
            "grow_unique_heights_px": grow_heights,
            "shrink_unique_heights_px": shrink_heights,
            "grow_samples": grow,
            "shrink_samples": shrink,
            "shrink_settle_t_ms": settle_sample["t_ms"] if settle_sample else None,
            "bottom_edge_stable": initial[3] == grown[3] == shrunk[3],
            "left_edge_stable": initial[0] == grown[0] == shrunk[0],
        }
    finally:
        stop(proc)


def tab_motion_frames() -> dict:
    """Second run for mid-animation PNGs (fast grab right after the click)."""
    report_path = SHOTS / "motion-frames-report.json"
    if report_path.exists():
        report_path.unlink()
    proc = run_app([
        "--show", "--theme", "light", "--no-autohide",
        "--kimi", "managed", "--deepseek", "four", "--report", str(report_path),
    ])
    try:
        report = wait_report(report_path)
        time.sleep(0.5)
        hwnd = int(report["window"]["handle"])
        initial = rect(hwnd)
        click(initial[0] + 665, initial[1] + 195)
        time.sleep(0.045)
        mid_grow, _ = grab(hwnd)
        mid_grow.save(S2 / "tab-motion-grow-mid.png")
        time.sleep(0.45)
        grown = rect(hwnd)
        click(grown[0] + 289, grown[1] + 195)
        time.sleep(0.045)
        mid_shrink, _ = grab(hwnd)
        mid_shrink.save(S2 / "tab-motion-shrink-mid.png")
        time.sleep(0.45)
        final = rect(hwnd)
        return {
            "grow_mid_png": "tab-motion-grow-mid.png",
            "shrink_mid_png": "tab-motion-shrink-mid.png",
            "final_rect": list(final),
        }
    finally:
        stop(proc)


def clamp_test() -> dict:
    report_path = SHOTS / "clamp-report.json"
    if report_path.exists():
        report_path.unlink()
    env = {
        "QUOTA_TRAY_PROBE_EXE": str(PROBE),
        "QUOTA_FIXTURE_SCENARIO": "tall",
    }
    proc = run_app([
        "--show", "--theme", "light", "--tab", "deepseek", "--no-autohide",
        "--report", str(report_path),
    ], env)
    try:
        report = wait_report(report_path, timeout=12)
        time.sleep(0.4)
        hwnd = int(report["window"]["handle"])
        before_img, bbox = grab(hwnd)
        before_img.save(S2 / "clamped-before.png")
        # wheel over the pane body (not the footer/header), scroll to the end
        cx = (bbox[0] + bbox[2]) // 2
        cy = bbox[1] + 800
        wheel(cx, cy, -8)
        time.sleep(0.35)
        after_img, _ = grab(hwnd)
        after_img.save(S2 / "clamped-scrolled.png")

        # Header/tab (top 270px, above the pane scroller and its scrollbar) and
        # footer (bottom 120px) must be unchanged.
        top_diff = ImageChops.difference(before_img.crop((0, 0, before_img.width, 270)),
                                         after_img.crop((0, 0, after_img.width, 270))).getbbox()
        bottom = before_img.height
        foot_diff = ImageChops.difference(before_img.crop((0, bottom - 120, before_img.width, bottom)),
                                          after_img.crop((0, bottom - 120, after_img.width, bottom))).getbbox()
        body_diff = ImageChops.difference(before_img.crop((0, 270, before_img.width, bottom - 120)),
                                          after_img.crop((0, 270, after_img.width, bottom - 120))).getbbox()
        return {
            "report": {
                "window_height_dip": report["window"]["clientHeightDip"],
                "natural_window_height_dip": report["window"]["naturalWindowHeightDip"],
                "max_window_height_dip": report["window"]["maxWindowHeightDip"],
                "clamped": report["window"]["clamped"],
                "pane_height_dip": report["window"]["paneHeightDip"],
                "scroller_max_height_dip": report["window"]["scrollerMaxHeightDip"],
                "card_height_dip": report["card"]["height"],
                "position": [report["window"]["positionX"], report["window"]["positionY"]],
                "expected": [report["window"]["expectedX"], report["window"]["expectedY"]],
            },
            "capture_bbox": list(bbox),
            "header_changed_after_scroll": top_diff is not None,
            "footer_changed_after_scroll": foot_diff is not None,
            "body_changed_after_scroll": body_diff is not None,
            "checks": {
                "window_capped": abs(report["window"]["clientHeightDip"] - 728) < 0.01,
                "window_clamped_flag": report["window"]["clamped"] is True,
                "pane_taller_than_window": report["window"]["paneHeightDip"] > report["window"]["clientHeightDip"],
                "header_fixed": top_diff is None,
                "footer_fixed": foot_diff is None,
                "content_scrolled": body_diff is not None,
            },
        }
    finally:
        stop(proc)


def main() -> int:
    result: dict[str, object] = {}
    backdrop = start_backdrop(ROOT)
    try:
        result["tab_motion"] = tab_motion()
        result["tab_motion_frames"] = tab_motion_frames()
        result["clamp"] = clamp_test()
        checks = result["tab_motion"]["bottom_edge_stable"] and result["tab_motion"]["left_edge_stable"]
        checks = checks and all(result["clamp"]["checks"].values())
        result["verdict"] = "PASS" if checks else "FAIL"
        (S2 / "motion.json").write_text(
            json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(json.dumps({
            "verdict": result["verdict"],
            "tab": {
                "initial": result["tab_motion"]["initial_rect"],
                "deepseek": result["tab_motion"]["deepseek_rect"],
                "kimi": result["tab_motion"]["kimi_rect"],
                "grow_heights": result["tab_motion"]["grow_unique_heights_px"],
                "shrink_heights": result["tab_motion"]["shrink_unique_heights_px"],
                "shrink_settle_t_ms": result["tab_motion"]["shrink_settle_t_ms"],
                "edges": [result["tab_motion"]["bottom_edge_stable"],
                          result["tab_motion"]["left_edge_stable"]],
            },
            "clamp": result["clamp"]["checks"],
            "clamp_report": result["clamp"]["report"],
        }, ensure_ascii=False, indent=2))
        return 0 if checks else 1
    finally:
        backdrop.stop()


if __name__ == "__main__":
    raise SystemExit(main())
