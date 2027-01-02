#!/usr/bin/env python3
"""Capture selected-state settings screenshots missing from the S4 set (L-2).

The S4 evidence covers selected System, Dark, 5 min and 10 min labels. These two
shots use real clicks in an isolated state directory to select the remaining
labels, so every one of the seven seg labels is observed both selected and
unselected in final.json:

    settings-light-light-1min.png   light theme; Theme=Light, Refresh interval=1 min
    settings-dark-light-30min.png   dark theme;  Theme=Light, Refresh interval=30 min

Run from the worktree root after `dotnet build avalonia` (Debug build):

    PYTHONUTF8=1 python spike/avalonia/evidence/s12/tools/capture_s12_settings_selected.py

Writes the two PNGs plus capture-settings-selected.json under
spike/avalonia/evidence/s12/final/. Needs the single-instance mutex and the
interactive desktop; refuses to start while another QuotaTray.Avalonia.exe is
running. Never touches %APPDATA%\\QuotaTray, HKCU, or tracked S4 evidence.
"""

from __future__ import annotations

import argparse
import ctypes
import shutil
import subprocess
import sys
import time
from pathlib import Path

from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
import s12_common as common  # noqa: E402

S4_TOOLS = common.ROOT / "spike" / "avalonia" / "evidence" / "s4" / "tools"
sys.path.insert(0, str(S4_TOOLS))
import s4_common as s4  # noqa: E402

# Click coordinates are window-relative DIP centres derived from the XAML layout
# (same constants as verify_settings.py: Theme Dark is clicked at 306,111 and
# Refresh 10 min at 242,189 there).
SHOTS = [
    {
        "slug": "settings-light-light-1min",
        "theme": "light",
        "themeCell": "Light",
        "intervalCell": "1 min",
        "themeClickDip": [202.0, 111.0],
        "intervalClickDip": [84.25, 189.0],
        "expectedSelected": {"theme": "Light", "refresh-interval": "1 min"},
    },
    {
        "slug": "settings-dark-light-30min",
        "theme": "dark",
        "themeCell": "Light",
        "intervalCell": "30 min",
        "themeClickDip": [202.0, 111.0],
        "intervalClickDip": [319.75, 189.0],
        "expectedSelected": {"theme": "Light", "refresh-interval": "30 min"},
    },
]


def running_instances() -> list[str]:
    try:
        out = subprocess.check_output(
            ["tasklist", "/FI", "IMAGENAME eq QuotaTray.Avalonia.exe", "/FO", "CSV", "/NH"],
            text=True, encoding="utf-8", errors="replace",
        )
    except Exception:
        return []
    return [line for line in out.splitlines() if "QuotaTray.Avalonia.exe" in line]


def scale_of(hwnd: int) -> float:
    dpi = ctypes.windll.user32.GetDpiForWindow(hwnd)
    return dpi / 96.0 if dpi else 1.0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out-dir", default=str(common.S12 / "final"))
    args = parser.parse_args(argv)
    out_dir = Path(args.out_dir)
    if not out_dir.is_absolute():
        out_dir = Path.cwd() / out_dir
    out_dir.mkdir(parents=True, exist_ok=True)

    other = running_instances()
    if other:
        print("ERROR: QuotaTray.Avalonia.exe is already running; wait until it exits. Running PIDs:")
        for line in other:
            print("  ", line)
        return 2
    if not s4.EXE.exists():
        print(f"ERROR: debug build missing: {s4.EXE} (run `dotnet build avalonia` first)")
        return 2

    result = {
        "schema": "s12-capture-settings-selected/1",
        "generatedAtUtc": common.utc_now(),
        "worktreeHead": common.git_head(),
        "shotCount": len(SHOTS),
        "shots": [],
        "errors": [],
    }
    backdrop = s4.start_backdrop(common.ROOT)
    try:
        for shot in SHOTS:
            slug = shot["slug"]
            state = common.SCRATCH / f"settings-sel-{slug}"
            if state.exists():
                shutil.rmtree(state)
            log_path = common.SCRATCH / f"settings-sel-{slug}.log"
            env = s4.prepare_env(state, log_path)
            launch_args = ["--theme", shot["theme"], "--source", "sample", "--open", "settings"]
            s4.bring_backdrop_top()
            proc = s4.launch(launch_args, env)
            try:
                try:
                    hwnd = s4.wait_window(proc.pid, s4.SETTINGS_TITLE, timeout=20)
                except TimeoutError as exc:
                    hint = "another QuotaTray.Avalonia.exe probably held the single-instance mutex"
                    result["errors"].append(f"{slug}: {exc} ({hint})")
                    print(f"ERROR capturing {slug}: {exc}; {hint}")
                    continue
                time.sleep(1.1)
                s4.move_away()
                scale = scale_of(hwnd)
                s4.click_dip(hwnd, scale, shot["themeClickDip"][0], shot["themeClickDip"][1])
                time.sleep(0.35)
                s4.click_dip(hwnd, scale, shot["intervalClickDip"][0], shot["intervalClickDip"][1])
                time.sleep(0.55)
                s4.move_away()
                time.sleep(0.3)
                name = f"{slug}.png"
                path = out_dir / name
                s4.capture_to(hwnd, path)
                image = Image.open(path)
                image.load()
                log = s4.read_log(log_path)
                backfill = [line for line in log.splitlines() if "SettingsWindow backfill" in line]
                result["shots"].append({
                    "file": name, "theme": shot["theme"],
                    "themeCell": shot["themeCell"], "intervalCell": shot["intervalCell"],
                    "expectedSelected": shot["expectedSelected"],
                    "themeClickDip": shot["themeClickDip"], "intervalClickDip": shot["intervalClickDip"],
                    "scale": scale, "size": [image.width, image.height],
                    "sha256": common.sha256_file(path), "args": launch_args,
                    "stateDir": f".shots/s12-verify/settings-sel-{slug}",
                    "settingsLogBackfill": backfill,
                })
                print(f"captured {name} {image.width}x{image.height} "
                      f"(clicked {shot['themeCell']} + {shot['intervalCell']})")
            finally:
                s4.stop(proc)
                time.sleep(0.6)
    finally:
        backdrop.stop()

    common.write_json(out_dir / "capture-settings-selected.json", result)
    if result["errors"]:
        print("capture finished with errors:", result["errors"])
        return 1
    print(f"captured {len(result['shots'])}/{len(SHOTS)} settings shots under {out_dir}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
