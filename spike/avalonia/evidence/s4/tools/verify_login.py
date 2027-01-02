#!/usr/bin/env python3
"""S4 WebView2 sign-in PoC evidence: probe, interactive window, parent watch, app button.

Run from the worktree root after `dotnet build avalonia`:

    PYTHONUTF8=1 python spike/avalonia/evidence/s4/tools/verify_login.py

Uses a dedicated WebView2 profile under .shots/s4/verify-wv2 (never the shipped
app's profile) and the InPrivate controller option. No token value is written to
any evidence file or log; the report records shapes/booleans only.
Writes spike/avalonia/evidence/s4/login.json, login-probe.json, login-host.png.
"""

from __future__ import annotations

import ctypes
import json
import os
import shutil
import subprocess
import sys
import time
from ctypes import wintypes
from pathlib import Path

from PIL import ImageGrab

sys.path.insert(0, str(Path(__file__).resolve().parent))
from s4_common import (  # noqa: E402
    EVIDENCE,
    EXE,
    LOGIN_TITLE,
    ROOT,
    SETTINGS_TITLE,
    SHOTS,
    bring_backdrop_top,
    capture_to,
    click_dip,
    find,
    find_any_window,
    launch,
    prepare_env,
    read_log,
    rect,
    save_json,
    start_backdrop,
    stop,
    wait_until,
    wait_window,
)

sys.path.insert(0, str(ROOT / "spike" / "avalonia" / "tools"))
from tray_controls import user32  # noqa: E402

user32.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]

PROBE_TOKEN = "probe-token-that-is-long-enough-000"


def webview_env(log_path: Path) -> dict[str, str]:
    env = dict(os.environ)
    env["QUOTA_TRAY_AVALONIA_WEBVIEW2_DIR"] = str(SHOTS / "verify-wv2")
    if log_path.exists():
        log_path.unlink()
    env["QUOTA_TRAY_AVALONIA_LOG"] = str(log_path)
    return env


def pid_of_window(hwnd: int) -> int:
    pid = wintypes.DWORD()
    user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
    return pid.value


def scale_of(hwnd: int) -> float:
    dpi = user32.GetDpiForWindow(hwnd)
    return dpi / 96.0 if dpi else 1.0


def main() -> int:
    result: dict[str, object] = {}
    probe_report = EVIDENCE / "login-probe.json"
    probe_log = SHOTS / "verify-login-probe.log"
    interactive_log = SHOTS / "verify-login-interactive.log"
    parent_log = SHOTS / "verify-login-parent.log"
    app_log = SHOTS / "verify-login-app.log"

    # ---------------- 1. --login-host --probe ----------------
    if probe_report.exists():
        probe_report.unlink()
    probe_env = webview_env(probe_log)
    started = time.perf_counter()
    proc = subprocess.run(
        [str(EXE), "--login-host", "--probe", "--report", str(probe_report)],
        env=probe_env, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=300,
    )
    elapsed = time.perf_counter() - started
    assert proc.returncode == 0, (proc.returncode, proc.stdout, proc.stderr)
    assert probe_report.exists(), "probe report missing"
    report = json.loads(probe_report.read_text(encoding="utf-8"))
    for key in ("inPrivate", "hookInjected", "probeCaptureReceived", "probeTokenCaptured",
                "navigationCompleted"):
        assert report.get(key) is True, (key, report)
    assert report.get("verdict") == "PASS", report
    assert report.get("navigationSuccess") is True and report.get("httpStatusCode") == 200, report
    assert report.get("forgedNonceDropped", 0) >= 1, report
    assert report.get("hostObjectsCount") == 0, report
    assert report.get("usageRequestShapeSeen") is True, report
    assert report.get("usageRequestAppVersion") == "poc-probe-version", report
    # Source-level invariants (the PoC contains no token-persistence path, no
    # WebMessageReceived subscription and no WebResourceRequested handler).
    # They are recorded as declared invariants, not runtime measurements.
    assert report.get("tokenPersistenceImplemented") is False
    assert report.get("webMessageReceivedSubscribed") is False
    assert report.get("webResourceRequestedSubscribed") is False
    assert report.get("otherCandidatesSeen") == 0, report
    assert report.get("error") is None, report
    raw_report = probe_report.read_text(encoding="utf-8")
    raw_log = read_log(probe_log)
    assert PROBE_TOKEN not in raw_report and PROBE_TOKEN not in raw_log, "probe token leaked into evidence"
    assert "probe-token" not in raw_report and "probe-token" not in raw_log
    result["probe"] = {
        "verdict": report["verdict"],
        "elapsedS": round(elapsed, 2),
        "report": report,
        "stdout": proc.stdout.strip(),
        "tokenValueWrittenToEvidenceOrLog": False,
        "invariantsNote": "tokenPersistenceImplemented / webMessageReceivedSubscribed / webResourceRequestedSubscribed are source-level invariants, not runtime measurements.",
    }
    # ---------------- 2. interactive host window ----------------
    env = webview_env(interactive_log)
    host = subprocess.Popen([str(EXE), "--login-host"], env=env)
    host_hwnd = 0
    try:
        host_hwnd = wait_window(host.pid, LOGIN_TITLE, timeout=40)
        wait_until(lambda: "page completed success=True" in read_log(interactive_log), timeout=40)
        time.sleep(1.5)
        user32.SetCursorPos(40, 40)
        time.sleep(0.4)
        l, t, r, b = rect(host_hwnd)
        ImageGrab.grab(bbox=(l, t, r, b)).save(EVIDENCE / "login-host.png")
        scale = scale_of(host_hwnd)
        log = read_log(interactive_log)
        assert "inPrivate=True" in log, log
        # Logged client area is 900x680 DIP scaled by the window DPI.
        client_line = [line for line in log.splitlines() if "client=" in line][-1]
        client_token = client_line.split("client=")[-1]
        cw, ch = (int(v) for v in client_token.split("x"))
        assert abs(cw - round(900 * scale)) <= 2, (cw, scale)
        assert abs(ch - round(680 * scale)) <= 2, (ch, scale)
        user32.PostMessageW(host_hwnd, 0x0010, 0, 0)
        code = host.wait(timeout=15)
        assert code == 0, code
        assert "candidate captured" not in log
        result["interactive"] = {
            "windowTitle": LOGIN_TITLE,
            "clientPx": [cw, ch],
            "scale": scale,
            "clientDip": [round(cw / scale, 1), round(ch / scale, 1)],
            "pageLoaded": True,
            "inPrivate": True,
            "closedByWmClose": True,
            "exitCode": code,
            "screenshot": "login-host.png",
        }
    finally:
        if host.poll() is None:
            host.kill()

    # ---------------- 3. --parent-pid watch ----------------
    parent = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(60)"])
    env = webview_env(parent_log)
    child = subprocess.Popen([str(EXE), "--login-host", "--parent-pid", str(parent.pid)], env=env)
    try:
        wait_until(lambda: find(child.pid, LOGIN_TITLE) != 0, timeout=40)
        time.sleep(1.0)
        parent.kill()
        parent.wait(timeout=5)
        try:
            code = child.wait(timeout=10)
        except subprocess.TimeoutExpired:
            child.kill()
            raise AssertionError("host did not exit after its parent died")
        assert code == 3, code
        assert "parent exited, closing" in read_log(parent_log)
        result["parentWatch"] = {"exitCode": code, "note": "parent killed -> host exits 3"}
    finally:
        if parent.poll() is None:
            parent.kill()
        if child.poll() is None:
            child.kill()

    # ---------------- 4. settings button spawns the host process ----------------
    state = SHOTS / "verify-login-app-state"
    if state.exists():
        shutil.rmtree(state)
    env = prepare_env(state, app_log)
    env.update({"QUOTA_TRAY_AVALONIA_WEBVIEW2_DIR": str(SHOTS / "verify-wv2")})
    backdrop = start_backdrop(ROOT)
    app = None
    spawned_hwnd = 0
    try:
        bring_backdrop_top()
        app = launch(["--theme", "light", "--source", "sample", "--open", "settings"], env)
        settings_hwnd = wait_window(app.pid, SETTINGS_TITLE)
        time.sleep(0.9)
        scale = scale_of(settings_hwnd)
        click_dip(settings_hwnd, scale, 201, 553)  # Open sign-in window…
        wait_until(lambda: "Login host started pid=" in read_log(app_log), timeout=8)
        deadline = time.perf_counter() + 40
        while time.perf_counter() < deadline:
            spawned_hwnd = find_any_window(LOGIN_TITLE)
            if spawned_hwnd:
                break
            time.sleep(0.15)
        if not spawned_hwnd:
            raise TimeoutError("sign-in host window did not open from the settings button")
        time.sleep(1.2)
        host_pid = pid_of_window(spawned_hwnd)
        host_pid = int(host_pid)
        assert host_pid != app.pid, "sign-in window belongs to the tray process"
        assert app.poll() is None, "tray app exited when opening the host"
        user32.PostMessageW(spawned_hwnd, 0x0010, 0, 0)
        gone = wait_until(lambda: find(host_pid, LOGIN_TITLE) == 0, timeout=12)
        assert app.poll() is None, "tray app exited when the host closed"
        result["appButton"] = {
            "spawnedVia": "settings sheet -> Open sign-in window…",
            "hostPid": host_pid,
            "hostIsSeparateProcess": True,
            "hostClosedAfterS": round(gone, 2),
            "trayAppStillAlive": app.poll() is None,
            "logLine": [line for line in read_log(app_log).splitlines() if "Login host started" in line][-1],
        }
        stop(app)
        app = None

        result["verdict"] = "PASS"
        save_json("login.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2))
        return 0
    except Exception as exc:
        result["verdict"] = "FAIL"
        result["error"] = repr(exc)
        save_json("login.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2), file=sys.stderr)
        return 1
    finally:
        stop(app)
        backdrop.stop()


if __name__ == "__main__":
    raise SystemExit(main())
