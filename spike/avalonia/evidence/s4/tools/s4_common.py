"""Shared helpers for the S4 evidence scripts (real OS input, no product deps).

Run from the worktree root after `dotnet build avalonia` (Debug). Every script
uses an isolated state directory under .shots/s4/ (QUOTA_TRAY_AVALONIA_STATE_DIR)
and never touches the shipped app's %APPDATA%/QuotaTray or HKCU Run values.
"""

from __future__ import annotations

import ctypes
import json
import os
import subprocess
import sys
import time
from ctypes import wintypes
from pathlib import Path

from PIL import Image, ImageGrab

ROOT = Path(__file__).resolve().parents[5]
TOOLS = ROOT / "spike" / "avalonia" / "tools"
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

from tray_controls import (  # noqa: E402
    click,
    find,
    open_overflow,
    rect,
    start_backdrop,
    user32,
    visible,
    wheel,
)

EXE = ROOT / "avalonia" / "bin" / "Debug" / "net10.0-windows" / "QuotaTray.Avalonia.exe"
EVIDENCE = Path(__file__).resolve().parents[1]
SHOTS = ROOT / ".shots" / "s4"
SHOTS.mkdir(parents=True, exist_ok=True)

SETTINGS_TITLE = "Quota Tray Settings"
SKILLS_TITLE = "Kimi Skills"
LOGIN_TITLE = "DeepSeek sign-in"

dwmapi = ctypes.windll.dwmapi
dwmapi.DwmGetWindowAttribute.argtypes = [
    wintypes.HWND, wintypes.DWORD, ctypes.c_void_p, wintypes.DWORD
]
dwmapi.DwmGetWindowAttribute.restype = ctypes.c_long

user32.SetWindowPos.argtypes = [
    wintypes.HWND, wintypes.HWND, ctypes.c_int, ctypes.c_int,
    ctypes.c_int, ctypes.c_int, wintypes.UINT,
]
user32.SetWindowPos.restype = wintypes.BOOL
SWP_NOSIZE = 0x0001
SWP_NOMOVE = 0x0002
SWP_NOACTIVATE = 0x0010
SWP_FLAGS = SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
BACKDROP_TITLE = "Avalonia evidence backdrop"
BACKDROP_RGB = (122, 128, 136)  # #7A8088 from backdrop_low.py


def dwm_corner_preference(hwnd: int) -> int | None:
    """Read back DWMWA_WINDOW_CORNER_PREFERENCE (33); 1 means do-not-round."""
    value = ctypes.c_int(-1)
    hr = dwmapi.DwmGetWindowAttribute(hwnd, 33, ctypes.byref(value), ctypes.sizeof(value))
    return value.value if hr == 0 else None


def prepare_env(state_dir: Path, log_path: Path | None, extra: dict[str, str] | None = None) -> dict[str, str]:
    env = dict(os.environ)
    env["QUOTA_TRAY_AVALONIA_STATE_DIR"] = str(state_dir)
    if log_path is not None:
        if log_path.exists():
            log_path.unlink()
        env["QUOTA_TRAY_AVALONIA_LOG"] = str(log_path)
    else:
        env.pop("QUOTA_TRAY_AVALONIA_LOG", None)
    if extra:
        env.update(extra)
    return env


def launch(args: list[str], env: dict[str, str]) -> subprocess.Popen:
    if not EXE.exists():
        raise RuntimeError(f"debug build missing: {EXE} (run `dotnet build avalonia` first)")
    return subprocess.Popen([str(EXE), *args], env=env)


def stop(proc: subprocess.Popen | None) -> None:
    if proc is None or proc.poll() is not None:
        return
    proc.terminate()
    try:
        proc.wait(timeout=3)
    except Exception:
        proc.kill()
        try:
            proc.wait(timeout=3)
        except Exception:
            pass


def wait_window(pid: int, title: str, timeout: float = 20.0) -> int:
    deadline = time.perf_counter() + timeout
    while time.perf_counter() < deadline:
        hwnd = find(pid, title)
        if hwnd and visible(hwnd):
            return hwnd
        time.sleep(0.08)
    raise TimeoutError(f"window '{title}' not visible for pid {pid}")


def wait_until(predicate, timeout: float = 8.0, interval: float = 0.03) -> float:
    start = time.perf_counter()
    deadline = start + timeout
    while time.perf_counter() < deadline:
        if predicate():
            return time.perf_counter() - start
        time.sleep(interval)
    raise TimeoutError("predicate not met in time")


def read_log(path: Path) -> str:
    return path.read_text(encoding="utf-8", errors="replace") if path.exists() else ""


def capture(hwnd: int, name: str) -> Path:
    path = EVIDENCE / name
    capture_to(hwnd, path)
    return path


def capture_to(hwnd: int, path: Path) -> None:
    """Grab the window rect over the neutral backdrop, never the desktop behind.

    Raises the backdrop to the topmost band and the target above it for the
    grab, so another app's window (or its text) can never leak into the
    transparent 28 DIP margin; then returns the backdrop to the normal band.
    """
    prepare_clean_capture(hwnd)
    time.sleep(0.12)
    l, t, r, b = rect(hwnd)
    ImageGrab.grab(bbox=(l, t, r, b)).save(path)
    release_clean_capture(hwnd)


def prepare_clean_capture(hwnd: int) -> None:
    backdrop = find_any_window(BACKDROP_TITLE)
    if backdrop:
        user32.SetWindowPos(backdrop, ctypes.c_void_p(-1), 0, 0, 0, 0, SWP_FLAGS)  # HWND_TOPMOST
        time.sleep(0.05)
    user32.SetWindowPos(hwnd, ctypes.c_void_p(-1), 0, 0, 0, 0, SWP_FLAGS)


def release_clean_capture(hwnd: int) -> None:
    backdrop = find_any_window(BACKDROP_TITLE)
    if backdrop:
        user32.SetWindowPos(backdrop, ctypes.c_void_p(-2), 0, 0, 0, 0, SWP_FLAGS)  # HWND_NOTOPMOST
    user32.SetWindowPos(hwnd, ctypes.c_void_p(-1), 0, 0, 0, 0, SWP_FLAGS)


def assert_clean_backdrop(path: Path, tolerance: int = 14) -> None:
    """The top-left transparent margin must show the plain backdrop colour."""
    image = Image.open(path).convert("RGB")
    pixel = image.getpixel((5, 5))
    if any(abs(pixel[i] - BACKDROP_RGB[i]) > tolerance for i in range(3)):
        raise AssertionError(f"dirty backdrop in {path.name}: corner pixel {pixel}, expected ~{BACKDROP_RGB}")


def margin_shadow_metrics(path: Path, scale: float) -> dict:
    """Luma range in the left shadow margin at mid-height (a card shadow must darken it)."""
    image = Image.open(path).convert("RGB")
    mid_y = image.height // 2
    edge = max(4, round(28 * scale) - 2)
    samples = []
    for x in range(2, edge):
        r, g, b = image.getpixel((x, mid_y))
        samples.append(round(0.2126 * r + 0.7152 * g + 0.0722 * b, 1))
    return {
        "minLuma": min(samples) if samples else None,
        "maxLuma": max(samples) if samples else None,
        "samples": len(samples),
    }


def window_dip_size(hwnd: int, scale: float) -> tuple[float, float]:
    l, t, r, b = rect(hwnd)
    return (r - l) / scale, (b - t) / scale


def click_dip(hwnd: int, scale: float, x_dip: float, y_dip: float) -> None:
    l, t, _r, _b = rect(hwnd)
    click(l + round(x_dip * scale), t + round(y_dip * scale))


def move_away() -> None:
    user32.SetCursorPos(40, 40)
    time.sleep(0.25)


def save_json(name: str, data: object) -> Path:
    path = EVIDENCE / name
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return path


def read_registry_value(root, subkey: str, name: str):
    import winreg

    try:
        with winreg.OpenKey(root, subkey, 0, winreg.KEY_QUERY_VALUE) as key:
            value, _ = winreg.QueryValueEx(key, name)
            return value
    except OSError:
        return None


def find_any_window(title: str) -> int:
    """Visible top-level window with this exact title, regardless of process."""
    import ctypes
    from ctypes import wintypes

    found: list[int] = []
    enum_proc = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)

    @enum_proc
    def callback(hwnd, _lparam):
        buf = ctypes.create_unicode_buffer(256)
        user32.GetWindowTextW(hwnd, buf, 256)
        if buf.value == title and user32.IsWindowVisible(hwnd):
            found.append(hwnd)
        return True

    user32.EnumWindows(callback, 0)
    return found[0] if found else 0


def bring_backdrop_top() -> None:
    """Raise the neutral backdrop above other normal windows (topmost app windows stay above)."""
    hwnd = find_any_window(BACKDROP_TITLE)
    if hwnd:
        user32.SetWindowPos(hwnd, ctypes.c_void_p(0), 0, 0, 0, 0, SWP_FLAGS)
        time.sleep(0.25)


def write_skill(skill_dir: Path, body: str) -> None:
    skill_dir.mkdir(parents=True, exist_ok=True)
    (skill_dir / "SKILL.md").write_text(body, encoding="utf-8")


def build_skills_fixture(home: Path, extras: int = 8) -> None:
    """Synthetic three-root skill fixture (Kimi Code / Agents / managed plugin)."""
    import shutil

    if home.exists():
        shutil.rmtree(home)
    kimi = home / ".kimi-code"
    write_skill(kimi / "skills" / "alpha-skill",
                "---\nname: alpha-skill\ndescription: Short one-line description.\n---\nBody")
    write_skill(kimi / "skills" / "beta-skill",
                "---\nname: beta-skill\ndescription: >-\n  folded\n---\nBody")
    write_skill(kimi / "skills" / "中文技能",
                "---\nname: 中文技能\ndescription: 中文描述，用来验证字体回退与两行截断。\n---\nBody")
    long_desc = (
        "A deliberately long description that should wrap onto a second line and then be "
        "clipped by the two-line clamp so the list stays compact and never grows unbounded. "
        "More words follow here to guarantee overflow beyond the clamp."
    )
    write_skill(kimi / "skills" / "long-desc",
                "---\nname: long-desc\ndescription: " + long_desc + "\n---\nBody")
    write_skill(home / ".agents" / "skills" / "agent-one",
                "---\nname: agent-one\ndescription: From the shared Agents root.\n---\nBody")
    write_skill(home / ".agents" / "skills" / "agent-two", "---\nname: agent-two\n---\nBody")
    write_skill(kimi / "plugins" / "managed" / "demo-plugin" / "skills" / "plugin-skill",
                "---\nname: plugin-skill\ndescription: Managed plugin skill.\n---\nBody")
    for i in range(1, extras + 1):
        write_skill(kimi / "skills" / f"extra-{i:02d}",
                    f"---\nname: extra-{i:02d}\ndescription: Extra row {i} for scroll testing.\n---\nBody")


def skills_env(home: Path) -> dict[str, str]:
    return {
        "USERPROFILE": str(home),
        "KIMI_CODE_HOME": str(home / ".kimi-code"),
    }
