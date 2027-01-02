#!/usr/bin/env python3
"""S3 resource measurement (Windows, PowerShell 7, Pillow not required).

Before running, publish the artifacts from the worktree root:

    dotnet publish avalonia/QuotaTray.Avalonia.csproj -c Release -r win-x64 \
        --self-contained false -o artifacts/publish/fw
    dotnet publish avalonia/QuotaTray.Avalonia.csproj -c Release -r win-x64 \
        --self-contained true -p:PublishSingleFile=true -o artifacts/publish/sc-single
    dotnet publish avalonia/QuotaTray.Avalonia.csproj -c Release -r win-x64 \
        --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=true \
        -p:TrimMode=partial -o artifacts/publish/sc-trim
    dotnet build avalonia
    dotnet build spike/avalonia/tools/FixtureProbe

Note: publish with -r win-x64 rewrites the app/Core packages.lock.json files
(NuGet RID restore). Restore them with git after publishing so the committed
locks stay in the normal RID-less state used by dotnet restore --locked-mode.

Then:

    PYTHONUTF8=1 python spike/avalonia/evidence/s3/tools/measure_resources.py

Records:
  * release (framework-dependent) cold start -> tray icon ready, 5 runs;
  * debug `--show` cold start -> panel show animation complete, 5 runs;
  * release memory (WorkingSetPrivate via measure-memory.ps1), 3 runs each
    for tray-only hidden and after opening the panel through its real icon;
  * publish folder/exe sizes (payload excluding .pdb and with .pdb).

Writes evidence/s3/resources.json.
"""

from __future__ import annotations

import json
import os
import re
import statistics
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[5]
S3 = Path(__file__).resolve().parents[1]
TOOLS = ROOT / "spike" / "avalonia" / "tools"
sys.path.insert(0, str(TOOLS))

from tray_controls import (  # noqa: E402
    MAIN_TITLE,
    TRAY_TITLE,
    click,
    find,
    icon_rect,
    open_overflow,
    rect,
    visible,
)

FW_EXE = ROOT / "artifacts" / "publish" / "fw" / "QuotaTray.Avalonia.exe"
DEBUG_EXE = ROOT / "avalonia" / "bin" / "Debug" / "net10.0-windows" / "QuotaTray.Avalonia.exe"
PROBE = ROOT / "spike" / "avalonia" / "tools" / "FixtureProbe" / "bin" / "Debug" / "net10.0" / "FixtureProbe.exe"
SHOTS = ROOT / ".shots"
MEM_PS1 = TOOLS / "measure-memory.ps1"


def stop(proc: subprocess.Popen) -> None:
    if proc.poll() is None:
        proc.terminate()
        try:
            proc.wait(timeout=2)
        except Exception:
            proc.kill()
    time.sleep(0.25)


def tray_cold_start(runs: int = 5) -> list[dict]:
    env = os.environ.copy()
    env["QUOTA_TRAY_PROBE_EXE"] = str(PROBE)
    env["QUOTA_FIXTURE_SCENARIO"] = "full"
    out = []
    for i in range(runs):
        t0 = time.perf_counter()
        proc = subprocess.Popen([str(FW_EXE)], env=env)
        tray = 0
        tray_s = ready_s = None
        deadline = t0 + 10
        while time.perf_counter() < deadline:
            if not tray:
                tray = find(proc.pid, TRAY_TITLE)
                if tray:
                    tray_s = round(time.perf_counter() - t0, 4)
            if tray and icon_rect(tray):
                ready_s = round(time.perf_counter() - t0, 4)
                break
            time.sleep(0.002)
        out.append({"run": i + 1, "tray_window_s": tray_s, "tray_icon_ready_s": ready_s})
        stop(proc)
    return out


def debug_show_cold_start(runs: int = 5) -> list[dict]:
    log = SHOTS / "cold-panel-measure.log"
    env = os.environ.copy()
    env["QUOTA_TRAY_AVALONIA_LOG"] = str(log)
    out = []
    for i in range(runs):
        if log.exists():
            log.unlink()
        t0 = time.perf_counter()
        proc = subprocess.Popen([
            str(DEBUG_EXE), "--show", "--no-autohide", "--source", "sample", "--theme", "light",
        ], env=env)
        tray_s = show_s = None
        deadline = t0 + 10
        while time.perf_counter() < deadline:
            if log.exists():
                text = log.read_text(encoding="utf-8", errors="replace")
                if tray_s is None and "Tray created" in text:
                    tray_s = round(time.perf_counter() - t0, 4)
                if show_s is None and "Panel show complete" in text:
                    show_s = round(time.perf_counter() - t0, 4)
                    break
            time.sleep(0.004)
        out.append({"run": i + 1, "tray_created_s": tray_s, "panel_show_complete_s": show_s})
        stop(proc)
    return out


def private_mb(pid: int) -> float:
    result = subprocess.run(
        ["pwsh", "-NoProfile", "-File", str(MEM_PS1), "-ProcessId", str(pid)],
        capture_output=True, text=True, encoding="utf-8", errors="replace", check=True)
    match = re.search(r"private total ([0-9.,]+) MB", result.stdout)
    if not match:
        raise RuntimeError("could not parse measure-memory output: " + result.stdout[-300:])
    return float(match.group(1).replace(",", ""))


def memory_runs(runs: int = 3) -> list[dict]:
    env = os.environ.copy()
    env["QUOTA_TRAY_PROBE_EXE"] = str(PROBE)
    env["QUOTA_FIXTURE_SCENARIO"] = "full"
    out = []
    for i in range(runs):
        proc = subprocess.Popen([str(FW_EXE)], env=env)
        time.sleep(6)
        hidden = private_mb(proc.pid)
        tray = find(proc.pid, TRAY_TITLE)
        center = open_overflow(tray)
        if not center:
            stop(proc)
            raise RuntimeError("could not open the tray overflow")
        click(center[0], center[1])
        main = find(proc.pid, MAIN_TITLE)
        deadline = time.perf_counter() + 4
        while not visible(main) and time.perf_counter() < deadline:
            time.sleep(0.02)
        time.sleep(4)
        shown = private_mb(proc.pid)
        main_rect = rect(main)
        out.append({
            "run": i + 1,
            "tray_hidden_private_mb": hidden,
            "panel_open_private_mb": shown,
            "panel_open_rect": list(main_rect),
        })
        print(out[-1], flush=True)
        stop(proc)
    return out


def publish_sizes() -> dict:
    out = {}
    for key in ("fw", "sc-single", "sc-trim"):
        folder = ROOT / "artifacts" / "publish" / key
        if not folder.exists():
            continue
        files = [f for f in folder.rglob("*") if f.is_file()]
        pdb = [f for f in files if f.suffix.lower() == ".pdb"]
        payload = [f for f in files if f.suffix.lower() != ".pdb"]
        exe = folder / "QuotaTray.Avalonia.exe"
        out[key] = {
            "files": len(files),
            "total_mb": round(sum(f.stat().st_size for f in files) / 1_048_576, 2),
            "pdb_mb": round(sum(f.stat().st_size for f in pdb) / 1_048_576, 2),
            "payload_files": len(payload),
            "payload_mb": round(sum(f.stat().st_size for f in payload) / 1_048_576, 2),
            "exe_mb": round(exe.stat().st_size / 1_048_576, 2) if exe.exists() else None,
            "largest_payload": [
                {"name": f.name, "mb": round(f.stat().st_size / 1_048_576, 2)}
                for f in sorted(payload, key=lambda f: f.stat().st_size, reverse=True)[:5]
            ],
        }
    return out


def summarize(values: list[float]) -> dict:
    return {
        "runs": len(values),
        "min": round(min(values), 3),
        "median": round(statistics.median(values), 3),
        "max": round(max(values), 3),
    }


def main() -> int:
    for needed in (FW_EXE, DEBUG_EXE, PROBE, MEM_PS1):
        if not needed.exists():
            print("missing prerequisite: " + str(needed.relative_to(ROOT)), file=sys.stderr)
            return 2
    result: dict[str, object] = {}
    print("cold start release -> tray ready ...", flush=True)
    cold = tray_cold_start()
    result["release_tray_cold_start"] = {
        "runs": cold,
        "tray_window_s": summarize([r["tray_window_s"] for r in cold if r["tray_window_s"]]),
        "tray_icon_ready_s": summarize([r["tray_icon_ready_s"] for r in cold if r["tray_icon_ready_s"]]),
        "method": "Popen -> poll EnumWindows/Shell_NotifyIconGetRect every 2ms; framework-dependent Release exe",
    }
    print("cold start debug --show -> panel shown ...", flush=True)
    show = debug_show_cold_start()
    result["debug_show_cold_start"] = {
        "runs": show,
        "panel_show_complete_s": summarize([r["panel_show_complete_s"] for r in show if r["panel_show_complete_s"]]),
        "method": "Debug build --show --no-autohide; start -> QUOTA_TRAY_AVALONIA_LOG 'Panel show complete' (220ms show animation finished)",
    }
    print("memory runs ...", flush=True)
    mem = memory_runs()
    result["memory"] = {
        "runs": mem,
        "hidden_private_mb": summarize([r["tray_hidden_private_mb"] for r in mem]),
        "panel_open_private_mb": summarize([r["panel_open_private_mb"] for r in mem]),
        "method": "measure-memory.ps1 (Win32_PerfFormattedData_PerfProc_Process WorkingSetPrivate), framework-dependent Release, 1 process, 6s settle hidden / 4s after real tray open",
    }
    result["publish"] = publish_sizes()
    (S3 / "resources.json").write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({
        "release_tray_cold_start": result["release_tray_cold_start"]["tray_icon_ready_s"],
        "debug_show": result["debug_show_cold_start"]["panel_show_complete_s"],
        "memory_hidden": result["memory"]["hidden_private_mb"],
        "memory_open": result["memory"]["panel_open_private_mb"],
        "publish": result["publish"],
    }, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
