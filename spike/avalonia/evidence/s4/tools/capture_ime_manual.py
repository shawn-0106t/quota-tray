#!/usr/bin/env python3
"""Capture owner-verified manual IME evidence: screenshot + sanitized debug log.

Run from the worktree root after `dotnet build avalonia` (Debug):

    PYTHONUTF8=1 python spike/avalonia/evidence/s4/tools/capture_ime_manual.py

Opens the settings sheet, waits for the first committed non-ASCII IME input in
the Input test box (the DEBUG log now carries length / nonAscii / a short
SHA-256 digest, never the raw text), grabs a clean screenshot of the manual
state to spike/avalonia/evidence/s4/ime-manual.png, copies the sanitized log to
ime-manual-log.txt, then closes the app. The script does not simulate input;
the owner types with a real IME.
"""

from __future__ import annotations

import json
import re
import shutil
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from s4_common import (  # noqa: E402
    EVIDENCE,
    ROOT,
    SETTINGS_TITLE,
    SHOTS,
    bring_backdrop_top,
    capture_to,
    launch,
    prepare_env,
    read_log,
    save_json,
    start_backdrop,
    stop,
    wait_window,
)

LINE = re.compile(r"ImeBox length=(\d+) nonAscii=True sha256_8=([0-9a-f]{8})")


def main() -> int:
    timeout = 240.0
    for i, arg in enumerate(sys.argv):
        if arg == "--timeout" and i + 1 < len(sys.argv):
            timeout = float(sys.argv[i + 1])
    state = SHOTS / "manual-ime-state"
    if state.exists():
        shutil.rmtree(state)
    log_path = SHOTS / "manual-ime.log"
    env = prepare_env(state, log_path)
    capture_meta = SHOTS / "ime-manual-capture.json"
    if capture_meta.exists():
        capture_meta.unlink()
    backdrop = start_backdrop(ROOT)
    proc = None
    try:
        bring_backdrop_top()
        proc = launch(["--theme", "light", "--source", "sample", "--open", "settings"], env)
        hwnd = wait_window(proc.pid, SETTINGS_TITLE)
        deadline = time.time() + timeout
        matched = None
        while time.time() < deadline:
            if proc.poll() is not None:
                raise RuntimeError(f"app exited early code={proc.returncode}")
            for line in read_log(log_path).splitlines():
                m = LINE.search(line)
                if m and int(m.group(1)) >= 2:
                    matched = (line, m.group(1), m.group(2), int(m.group(1)))
                    break
            if matched:
                break
            time.sleep(0.15)
        if not matched:
            raise TimeoutError("no committed non-ASCII IME input observed before timeout")
        time.sleep(0.45)
        capture_to(hwnd, EVIDENCE / "ime-manual.png")
        log_text = read_log(log_path)
        (EVIDENCE / "ime-manual-log.txt").write_text(log_text, encoding="utf-8")
        meta = {
            "matchedLogLine": matched[0],
            "committedLength": matched[3],
            "committedSha256_8": matched[2],
            "screenshot": "ime-manual.png",
            "logFile": "ime-manual-log.txt",
            "capturedAt": time.strftime("%Y-%m-%d %H:%M:%S"),
            "rawTextLogged": False,
        }
        capture_meta.write_text(json.dumps(meta, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(json.dumps(meta, ensure_ascii=False, indent=2))
        time.sleep(2.0)
        return 0
    except Exception as exc:
        print(json.dumps({"verdict": "FAIL", "error": repr(exc)}, ensure_ascii=False), file=sys.stderr)
        return 1
    finally:
        stop(proc)
        backdrop.stop()


if __name__ == "__main__":
    raise SystemExit(main())
