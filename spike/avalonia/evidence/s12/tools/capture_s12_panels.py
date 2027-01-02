#!/usr/bin/env python3
"""Capture post-fix S12 panel evidence: Kimi managed / all-three + DeepSeek four, light/dark.

Run from the worktree root after `dotnet build avalonia` (Debug build):

    PYTHONUTF8=1 python spike/avalonia/evidence/s12/tools/capture_s12_panels.py

Writes six PNGs plus capture-panels.json under
spike/avalonia/evidence/s12/final/. This is a *final-stage* script: it launches
the real app and needs the single-instance mutex, so do not run it while another
QuotaTray.Avalonia.exe (another teammate's capture, a tray instance, a build
holding the exe) is active. It uses the same isolated state dir / backdrop
helpers as the S4 scripts (.shots/s4 and .shots/s12-verify only); it never
touches the shipped app's %APPDATA% or HKCU values, and it does not modify any
tracked S4 evidence.
"""

from __future__ import annotations

import argparse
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

SHOTS = [
    ("kimi", "managed", "light"),
    ("kimi", "managed", "dark"),
    ("kimi", "all-three", "light"),
    ("kimi", "all-three", "dark"),
    ("deepseek", "four", "light"),
    ("deepseek", "four", "dark"),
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
        print("ERROR: QuotaTray.Avalonia.exe is already running; wait until it exits "
              "(single-instance mutex + build lock). Running PIDs:")
        for line in other:
            print("  ", line)
        return 2
    if not s4.EXE.exists():
        print(f"ERROR: debug build missing: {s4.EXE} (run `dotnet build avalonia` first)")
        return 2

    state = common.SCRATCH / "capture-state"
    if state.exists():
        shutil.rmtree(state)
    log_path = common.SCRATCH / "capture.log"
    env = s4.prepare_env(state, log_path)

    result = {
        "schema": "s12-capture/1",
        "generatedAtUtc": common.utc_now(),
        "worktreeHead": common.git_head(),
        "exe": "avalonia/bin/Debug/net10.0-windows/QuotaTray.Avalonia.exe",
        "shots": [],
        "errors": [],
    }
    backdrop = s4.start_backdrop(common.ROOT)
    try:
        for kind, sample, theme in SHOTS:
            kimi_sample = sample if kind == "kimi" else "managed"
            launch_args = [
                "--theme", theme, "--source", "sample", "--tab", kind,
                "--kimi", kimi_sample, "--deepseek", "four", "--show", "--no-autohide",
            ]
            s4.bring_backdrop_top()
            proc = s4.launch(launch_args, env)
            try:
                try:
                    hwnd = s4.wait_window(proc.pid, "Quota Tray", timeout=20)
                except TimeoutError as exc:
                    hint = "another QuotaTray.Avalonia.exe probably held the single-instance mutex"
                    result["errors"].append(f"{kind} {theme}: {exc} ({hint})")
                    print(f"ERROR capturing {kind} {theme}: {exc}; {hint}")
                    continue
                time.sleep(1.2)
                s4.move_away()
                time.sleep(0.35)
                if kind == "deepseek":
                    slug = "deepseek"
                else:
                    slug = "kimi" if sample == "managed" else "kimi-allthree"
                name = f"panel-{slug}-{theme}.png"
                path = out_dir / name
                s4.capture_to(hwnd, path)
                image = Image.open(path)
                image.load()
                result["shots"].append({
                    "file": name, "kind": kind, "sample": sample, "theme": theme,
                    "size": [image.width, image.height], "sha256": common.sha256_file(path),
                    "args": launch_args,
                })
                print(f"captured {name} {image.width}x{image.height}")
            finally:
                s4.stop(proc)
                time.sleep(0.6)
    finally:
        backdrop.stop()

    common.write_json(out_dir / "capture-panels.json", result)
    if result["errors"]:
        print("capture finished with errors:", result["errors"])
        return 1
    print(f"captured {len(result['shots'])}/{len(SHOTS)} panels under {out_dir}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
