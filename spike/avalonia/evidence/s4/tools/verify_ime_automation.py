#!/usr/bin/env python3
"""S4 IME test box — automated Unicode text-input / editing precheck.

Run from the worktree root after `dotnet build avalonia`:

    PYTHONUTF8=1 python spike/avalonia/evidence/s4/tools/verify_ime_automation.py

This sends committed Unicode characters (KEYEVENTF_UNICODE) and Backspace to
the settings Input test box through the real Win32 input queue, so it proves
the box accepts and edits Chinese text and that the text is never persisted.
It is NOT a substitute for the owner's manual test with a real Chinese IME
(candidate window, composition, Esc cancel) tracked in REPORT/HANDOFF.
"""

from __future__ import annotations

import ctypes
import hashlib
import json
import shutil
import sys
import time
from ctypes import wintypes
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from s4_common import (  # noqa: E402
    ROOT,
    SETTINGS_TITLE,
    SHOTS,
    bring_backdrop_top,
    capture,
    click_dip,
    launch,
    move_away,
    prepare_env,
    read_log,
    save_json,
    start_backdrop,
    stop,
    wait_window,
)

user32 = ctypes.windll.user32

ULONG_PTR = ctypes.c_size_t


class KEYBDINPUT(ctypes.Structure):
    _fields_ = [
        ("wVk", wintypes.WORD),
        ("wScan", wintypes.WORD),
        ("dwFlags", wintypes.DWORD),
        ("time", wintypes.DWORD),
        ("dwExtraInfo", ULONG_PTR),
    ]


class MOUSEINPUT(ctypes.Structure):
    _fields_ = [
        ("dx", wintypes.LONG),
        ("dy", wintypes.LONG),
        ("mouseData", wintypes.DWORD),
        ("dwFlags", wintypes.DWORD),
        ("time", wintypes.DWORD),
        ("dwExtraInfo", ULONG_PTR),
    ]


class _INPUTUNION(ctypes.Union):
    _fields_ = [("ki", KEYBDINPUT), ("mi", MOUSEINPUT), ("padding", ctypes.c_byte * 32)]


class INPUT(ctypes.Structure):
    _anonymous_ = ("u",)
    _fields_ = [("type", wintypes.DWORD), ("u", _INPUTUNION)]


user32.SendInput.argtypes = [wintypes.UINT, ctypes.POINTER(INPUT), ctypes.c_int]
user32.SendInput.restype = wintypes.UINT

KEYEVENTF_KEYUP = 0x0002
KEYEVENTF_UNICODE = 0x0004


def scale_of(hwnd: int) -> float:
    dpi = user32.GetDpiForWindow(hwnd)
    return dpi / 96.0 if dpi else 1.0


def send_unicode(text: str) -> None:
    for ch in text:
        for unit in (ch.encode("utf-16-le")[i:i + 2] for i in range(0, len(ch.encode("utf-16-le")), 2)):
            code = int.from_bytes(unit, "little")
            for flags in (KEYEVENTF_UNICODE, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP):
                item = INPUT(type=1)
                item.ki = KEYBDINPUT(wVk=0, wScan=code, dwFlags=flags, time=0, dwExtraInfo=0)
                sent = user32.SendInput(1, ctypes.byref(item), ctypes.sizeof(INPUT))
                if sent != 1:
                    raise RuntimeError("SendInput unicode failed")
                time.sleep(0.012)
        time.sleep(0.012)


def send_vk(vk: int, times: int = 1) -> None:
    for _ in range(times):
        for flags in (0, KEYEVENTF_KEYUP):
            item = INPUT(type=1)
            item.ki = KEYBDINPUT(wVk=vk, wScan=0, dwFlags=flags, time=0, dwExtraInfo=0)
            sent = user32.SendInput(1, ctypes.byref(item), ctypes.sizeof(INPUT))
            if sent != 1:
                raise RuntimeError("SendInput vk failed")
            time.sleep(0.02)
        time.sleep(0.06)


def ime_state(text: str) -> str:
    """The sanitized ImeBox log shape (length / non-ASCII flag / 8-hex digest)."""
    non_ascii = any(ord(ch) > 0x7F for ch in text)
    digest = hashlib.sha256(text.encode("utf-8")).hexdigest()[:8]
    return f"ImeBox length={len(text)} nonAscii={non_ascii} sha256_8={digest}"


def main() -> int:
    text = "中文输入测试：你好，世界！"
    expected_after = text[:-2]  # two Backspaces remove the full-width exclamation and 界
    result: dict[str, object] = {"scope": "committed Unicode text input + editing precheck (not a real IME test)"}
    state = SHOTS / "verify-ime-state"
    if state.exists():
        shutil.rmtree(state)
    log_path = SHOTS / "verify-ime.log"
    env = prepare_env(state, log_path)
    backdrop = start_backdrop(ROOT)
    proc = None
    try:
        bring_backdrop_top()
        proc = launch(["--theme", "light", "--source", "sample", "--open", "settings"], env)
        hwnd = wait_window(proc.pid, SETTINGS_TITLE)
        time.sleep(0.9)
        scale = scale_of(hwnd)
        user32.SetForegroundWindow(hwnd)
        time.sleep(0.25)
        click_dip(hwnd, scale, 201, 396)  # Input test (IME) box
        time.sleep(0.4)

        send_unicode(text)
        time.sleep(0.6)
        move_away()
        log = read_log(log_path)
        assert ime_state(text) in log, log[-2000:]
        assert text not in log, "raw IME box text must never be written to the DEBUG log"
        capture(hwnd, "ime-entered.png")

        send_vk(0x08, times=2)  # Backspace x2
        time.sleep(0.5)
        log = read_log(log_path)
        assert ime_state(expected_after) in log, log[-2000:]
        assert expected_after not in log, "raw IME box text must never be written to the DEBUG log"
        capture(hwnd, "ime-after-delete.png")

        # Save must persist only the three preferences — never the test text.
        click_dip(hwnd, scale, 201, 615)
        time.sleep(0.8)
        settings_file = state / "settings.json"
        assert settings_file.exists()
        raw = settings_file.read_text(encoding="utf-8")
        assert text not in raw and expected_after not in raw and "ImeBox" not in raw, raw
        saved = json.loads(raw)

        result["entered"] = {"text": text, "length": len(text)}
        result["afterBackspace"] = {"text": expected_after, "length": len(expected_after)}
        result["debugLogShape"] = {
            "entered": ime_state(text),
            "afterBackspace": ime_state(expected_after),
            "rawTextLogged": False,
        }
        result["savedSettings"] = saved
        result["imeTextPersisted"] = False
        result["verdict"] = "PASS"
        save_json("ime-automation.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2))
        return 0
    except Exception as exc:
        result["verdict"] = "FAIL"
        result["error"] = repr(exc)
        save_json("ime-automation.json", result)
        print(json.dumps(result, ensure_ascii=False, indent=2), file=sys.stderr)
        return 1
    finally:
        stop(proc)
        backdrop.stop()


if __name__ == "__main__":
    raise SystemExit(main())
