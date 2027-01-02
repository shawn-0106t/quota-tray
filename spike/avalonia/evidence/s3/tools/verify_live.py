#!/usr/bin/env python3
"""S3 live-data screenshot + state verification.

    # fixture probe (build: dotnet build spike/avalonia/tools/FixtureProbe)
    PYTHONUTF8=1 python spike/avalonia/evidence/s3/tools/verify_live.py

    # optional: also run the isolated real Tauri probe (no credentials):
    $env:QUOTA_TRAY_REAL_PROBE = '<path to an existing quota-tray debug exe>'
    PYTHONUTF8=1 python spike/avalonia/evidence/s3/tools/verify_live.py

Every fixture screenshot uses the inert FixtureProbe (no account data). The
real-probe case runs in a temporary KIMI_CODE_HOME/APPDATA/LOCALAPPDATA and
with DEEPSEEK_* environment credentials removed, so it can only show the
unconfigured state. Writes evidence/s3/live-states.json + PNGs.
"""

from __future__ import annotations

import json
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path

from PIL import ImageGrab

ROOT = Path(__file__).resolve().parents[5]
TOOLS = ROOT / "spike" / "avalonia" / "tools"
S3 = Path(__file__).resolve().parents[1]
SHOTS = ROOT / ".shots"
sys.path.insert(0, str(TOOLS))

from tray_controls import click, rect, start_backdrop  # noqa: E402

EXE = ROOT / "avalonia" / "bin" / "Debug" / "net10.0-windows" / "QuotaTray.Avalonia.exe"
FIXTURE_PROBE = ROOT / "spike" / "avalonia" / "tools" / "FixtureProbe" / "bin" / "Debug" / "net10.0" / "FixtureProbe.exe"
REAL_PROBE = os.environ.get("QUOTA_TRAY_REAL_PROBE", "")
SCREEN_RIGHT = 2880
TASKBAR_TOP = 1690


def wait_report(path: Path, timeout: float = 12.0) -> dict:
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


def last_tooltip(log: Path) -> str | None:
    if not log.exists():
        return None
    lines = [ln for ln in log.read_text(encoding="utf-8", errors="replace").splitlines()
             if "Tooltip:" in ln]
    if not lines:
        return None
    return lines[-1].split("Tooltip:", 1)[1].strip()


def stop(proc: subprocess.Popen) -> None:
    if proc.poll() is None:
        proc.terminate()
        try:
            proc.wait(timeout=2)
        except Exception:
            proc.kill()


def grab_clean(hwnd: int, path: Path) -> tuple[int, int, int, int]:
    l, t, r, b = rect(hwnd)
    # Keep the card, clip the off-screen right edge (16 DIP accepted overhang)
    # and the taskbar strip under the transparent bottom shadow room.
    bbox = (l, t, min(r, SCREEN_RIGHT), min(b, TASKBAR_TOP))
    ImageGrab.grab(bbox=bbox).save(path)
    return bbox


def run_case(name: str, scenario: str | None, tab: str, theme: str, env_base: dict[str, str],
             expect_stamp: str, extra_check=None) -> dict:
    report = SHOTS / f"live-{name}.json"
    log = SHOTS / f"live-{name}.log"
    for f in (report, log):
        if f.exists():
            f.unlink()
    env = env_base.copy()
    env["QUOTA_TRAY_AVALONIA_LOG"] = str(log)
    if scenario is not None:
        env["QUOTA_FIXTURE_SCENARIO"] = scenario
    else:
        env.pop("QUOTA_FIXTURE_SCENARIO", None)
    proc = subprocess.Popen(
        [str(EXE), "--show", "--no-autohide", "--theme", theme, "--tab", tab, "--report", str(report)],
        env=env)
    try:
        data = wait_report(report)
        time.sleep(0.45)
        hwnd = int(data["window"]["handle"])
        png = S3 / f"{name}.png"
        bbox = grab_clean(hwnd, png)
        tip = last_tooltip(log)
        checks = {
            "stamp": data["state"]["stamp"],
            "stamp_matches": data["state"]["stamp"] == expect_stamp
            or (expect_stamp == "Updated" and data["state"]["stamp"].startswith("Updated ")),
            "stamp_is_error": False,
            "height_dip": round(data["window"]["clientHeightDip"], 2),
            "clamped": data["window"]["clamped"],
            "tooltip": tip,
        }
        if extra_check:
            checks["extra_ok"] = bool(extra_check(data, tip))
        return {
            "name": name,
            "scenario": scenario or "real-probe-isolated",
            "tab": tab,
            "theme": theme,
            "png": png.name,
            "bbox": list(bbox),
            **checks,
        }
    finally:
        stop(proc)


def main() -> int:
    if not FIXTURE_PROBE.exists():
        print("FixtureProbe is not built; run: dotnet build spike/avalonia/tools/FixtureProbe", file=sys.stderr)
        return 2
    base_env = os.environ.copy()
    base_env["QUOTA_TRAY_PROBE_EXE"] = str(FIXTURE_PROBE)
    base_env.pop("QUOTA_FIXTURE_FILES", None)

    cases = []
    backdrop = start_backdrop(ROOT)
    try:
        cases.append(run_case("live-kimi-full-light", "full", "kimi", "light", base_env, "Updated",
                              lambda d, t: t == "Quota Tray|Kimi 5h 31% · month 12%|DeepSeek ¥45.44"))
        cases.append(run_case("live-kimi-full-dark", "full", "kimi", "dark", base_env, "Updated",
                              lambda d, t: "month 12%" in (t or "")))
        cases.append(run_case("live-deepseek-full-light", "full", "deepseek", "light", base_env, "Updated",
                              lambda d, t: "DeepSeek ¥45.44" in (t or "") and abs(d["window"]["clientHeightDip"] - 600.89) < 0.5))
        cases.append(run_case("live-deepseek-full-dark", "full", "deepseek", "dark", base_env, "Updated",
                              lambda d, t: "DeepSeek ¥45.44" in (t or "")))
        cases.append(run_case("live-kimi-legacy", "legacy", "kimi", "light", base_env, "Updated",
                              lambda d, t: t == "Quota Tray|Kimi 5h 31% · week 12%|DeepSeek ¥45.44"))
        cases.append(run_case("live-deepseek-error", "error", "deepseek", "light", base_env, "Fetch failed",
                              lambda d, t: "(fetch failed)" in (t or "")))
        cases.append(run_case("live-dark-kimi-error", "error", "kimi", "dark", base_env, "Fetch failed",
                              lambda d, t: "Kimi -- (fetch failed)" in (t or "")))
        cases.append(run_case("live-deepseek-partial", "partial", "deepseek", "light", base_env, "Fetch failed",
                              lambda d, t: t == "Quota Tray|Kimi 5h 31% · month 12%|DeepSeek ¥45.44 (fetch failed)"))
        cases.append(run_case("live-deepseek-suspect", "suspect", "deepseek", "light", base_env, "Updated",
                              lambda d, t: "DeepSeek ¥45.44" in (t or "")))
        cases.append(run_case("live-deepseek-not-configured", "not-configured", "deepseek", "light", base_env,
                              "Not configured", lambda d, t: t == "Quota Tray|Kimi --|DeepSeek --"))
        cases.append(run_case("live-kimi-not-configured", "not-configured", "kimi", "light", base_env,
                              "Not configured", lambda d, t: t == "Quota Tray|Kimi --|DeepSeek --"))

        # Real probe in an isolated environment: no credentials, therefore only
        # the neutral not-configured states are reachable and no account data
        # can enter the screenshots.
        if REAL_PROBE and Path(REAL_PROBE).exists():
            iso = SHOTS / "isolated-live"
            shutil.rmtree(iso, ignore_errors=True)
            for sub in ("appdata", "localappdata", "kimi-home"):
                (iso / sub).mkdir(parents=True, exist_ok=True)
            iso_env = os.environ.copy()
            iso_env["QUOTA_TRAY_PROBE_EXE"] = REAL_PROBE
            iso_env.pop("QUOTA_FIXTURE_SCENARIO", None)
            iso_env.pop("QUOTA_FIXTURE_FILES", None)
            iso_env.pop("DEEPSEEK_API_KEY", None)
            iso_env.pop("DEEPSEEK_USER_TOKEN", None)
            iso_env["QUOTA_TRAY_APP_DATA_DIR"] = str(iso / "appdata")
            iso_env["APPDATA"] = str(iso / "appdata")
            iso_env["LOCALAPPDATA"] = str(iso / "localappdata")
            iso_env["KIMI_CODE_HOME"] = str(iso / "kimi-home")
            cases.append(run_case("live-real-probe-isolated-kimi", None, "kimi", "dark", iso_env,
                                  "Not configured", lambda d, t: t == "Quota Tray|Kimi --|DeepSeek --"))
            cases.append(run_case("live-real-probe-isolated-deepseek", None, "deepseek", "light", iso_env,
                                  "Not configured", lambda d, t: t == "Quota Tray|Kimi --|DeepSeek --"))

        # Manual Refresh: file-backed fixture payload switches full -> partial.
        refresh_dir = SHOTS / "refresh-fixtures-live"
        shutil.rmtree(refresh_dir, ignore_errors=True)
        refresh_dir.mkdir(parents=True, exist_ok=True)
        gen_env = base_env.copy()
        gen_env.pop("QUOTA_TRAY_PROBE_EXE", None)
        gen_env.pop("QUOTA_TRAY_AVALONIA_LOG", None)
        for scenario, fname, arg in (
            ("full", "fetch.json", "--test-fetch"),
            ("full", "deepseek.json", "--test-deepseek"),
            ("partial", "deepseek-partial.json", "--test-deepseek"),
        ):
            gen_env["QUOTA_FIXTURE_SCENARIO"] = scenario
            out = subprocess.check_output([str(FIXTURE_PROBE), arg], env=gen_env, text=True)
            (refresh_dir / fname).write_text(out, encoding="utf-8")
        refresh_env = base_env.copy()
        refresh_env["QUOTA_FIXTURE_FILES"] = str(refresh_dir)
        refresh_env.pop("QUOTA_FIXTURE_SCENARIO", None)
        report = SHOTS / "live-refresh.json"
        log = SHOTS / "live-refresh.log"
        for f in (report, log):
            if f.exists():
                f.unlink()
        refresh_env["QUOTA_TRAY_AVALONIA_LOG"] = str(log)
        proc = subprocess.Popen(
            [str(EXE), "--show", "--no-autohide", "--theme", "light", "--tab", "deepseek", "--report", str(report)],
            env=refresh_env)
        try:
            data = wait_report(report)
            time.sleep(0.4)
            hwnd = int(data["window"]["handle"])
            before = rect(hwnd)
            before_tip = last_tooltip(log)
            shutil.copyfile(refresh_dir / "deepseek-partial.json", refresh_dir / "deepseek.json")
            scale = (before[2] - before[0]) / 424.0
            click(before[0] + round(167.5 * scale), before[3] - round(64 * scale))
            time.sleep(1.9)
            after = rect(hwnd)
            after_tip = last_tooltip(log)
            refresh = {
                "before_rect": list(before),
                "after_rect": list(after),
                "before_height_dip": data["window"]["clientHeightDip"],
                "after_height_dip": round((after[3] - after[1]) / scale, 2),
                "before_tooltip": before_tip,
                "after_tooltip": after_tip,
                "checks": {
                    "height_changed": (before[3] - before[1]) != (after[3] - after[1]),
                    "still_anchored_bottom_right": after[2] == before[2] and after[3] == before[3],
                    "tooltip_gained_failure": (
                        before_tip == "Quota Tray|Kimi 5h 31% · month 12%|DeepSeek ¥45.44"
                        and after_tip == "Quota Tray|Kimi 5h 31% · month 12%|DeepSeek ¥45.44 (fetch failed)"
                    ),
                },
            }
        finally:
            stop(proc)
        (S3 / "refresh.json").write_text(json.dumps(refresh, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

        all_checks = all(c.get("stamp_matches") and c.get("extra_ok", False) for c in cases)
        all_checks = all_checks and all(refresh["checks"].values())
        result = {
            "cases": cases,
            "refresh": refresh,
            "verdict": "PASS" if all_checks else "FAIL",
        }
        (S3 / "live-states.json").write_text(
            json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(json.dumps({
            "verdict": result["verdict"],
            "cases": [{"name": c["name"], "png": c["png"], "stamp": c["stamp"],
                       "height_dip": c["height_dip"], "tooltip": c["tooltip"],
                       "ok": c["stamp_matches"] and c.get("extra_ok", False)} for c in cases],
            "refresh": refresh["checks"],
        }, ensure_ascii=False, indent=2))
        return 0 if all_checks else 1
    finally:
        backdrop.stop()


if __name__ == "__main__":
    raise SystemExit(main())
