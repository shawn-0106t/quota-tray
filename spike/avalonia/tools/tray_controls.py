"""Win32 helpers for the Avalonia shell/evidence scripts.

The experiment's tray icon is a Shell_NotifyIconW icon created by the app's
hidden window. On Windows 11 a fresh icon lands in the overflow flyout, so the
real-click helpers open that flyout through the icon's Shell_NotifyIconGetRect
result, find the app's violet two-bar mark in a screenshot, and click it. The
colour scan avoids depending on other tray icons or on the user's pinned icons.
"""

from __future__ import annotations

import ctypes
import subprocess
import sys
import time
from ctypes import wintypes
from pathlib import Path

from PIL import ImageGrab

user32 = ctypes.windll.user32
shell32 = ctypes.windll.shell32
user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))


class RECT(ctypes.Structure):
    _fields_ = [("left", ctypes.c_long), ("top", ctypes.c_long),
                ("right", ctypes.c_long), ("bottom", ctypes.c_long)]


class NOTIFYICONIDENTIFIER(ctypes.Structure):
    _fields_ = [("cbSize", wintypes.DWORD), ("hWnd", wintypes.HWND),
                ("uID", wintypes.UINT), ("guidItem", ctypes.c_byte * 16)]


EnumProc = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
user32.EnumWindows.argtypes = [EnumProc, wintypes.LPARAM]
user32.GetWindowTextW.argtypes = [wintypes.HWND, wintypes.LPWSTR, ctypes.c_int]
user32.GetWindowThreadProcessId.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]
user32.IsWindowVisible.argtypes = [wintypes.HWND]
user32.GetWindowRect.argtypes = [wintypes.HWND, ctypes.POINTER(RECT)]
user32.SetCursorPos.argtypes = [ctypes.c_int, ctypes.c_int]
user32.mouse_event.argtypes = [wintypes.DWORD, wintypes.DWORD, wintypes.DWORD,
                               wintypes.DWORD, ctypes.c_void_p]
user32.SetForegroundWindow.argtypes = [wintypes.HWND]
shell32.Shell_NotifyIconGetRect.argtypes = [ctypes.POINTER(NOTIFYICONIDENTIFIER),
                                             ctypes.POINTER(RECT)]
shell32.Shell_NotifyIconGetRect.restype = ctypes.c_long

TRAY_CLASS = "QuotaTrayAvaloniaTrayHost"
TRAY_TITLE = "QuotaTrayAvaloniaTrayHost"
MAIN_TITLE = "Quota Tray"
MENU_TITLE = "Quota Tray Menu"


def windows(pid: int) -> list[tuple[int, str]]:
    found: list[tuple[int, str]] = []

    @EnumProc
    def callback(hwnd, _lparam):
        owner = wintypes.DWORD()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if owner.value == pid:
            buf = ctypes.create_unicode_buffer(256)
            user32.GetWindowTextW(hwnd, buf, 256)
            found.append((hwnd, buf.value))
        return True

    user32.EnumWindows(callback, 0)
    return found


def find(pid: int, title: str) -> int:
    for hwnd, text in windows(pid):
        if text == title:
            return hwnd
    return 0


def rect(hwnd: int) -> tuple[int, int, int, int]:
    r = RECT()
    user32.GetWindowRect(hwnd, ctypes.byref(r))
    return r.left, r.top, r.right, r.bottom


def visible(hwnd: int) -> bool:
    return bool(hwnd) and bool(user32.IsWindowVisible(hwnd))


def click(x: int, y: int, button: str = "left") -> None:
    user32.SetCursorPos(int(x), int(y))
    time.sleep(0.08)
    if button == "right":
        user32.mouse_event(0x0008, 0, 0, 0, None)
        user32.mouse_event(0x0010, 0, 0, 0, None)
    else:
        user32.mouse_event(0x0002, 0, 0, 0, None)
        user32.mouse_event(0x0004, 0, 0, 0, None)


def wheel(x: int, y: int, notches: int) -> None:
    user32.SetCursorPos(int(x), int(y))
    time.sleep(0.08)
    user32.mouse_event(0x0800, 0, 0, ctypes.c_long(notches * 120).value & 0xFFFFFFFF, None)


def icon_rect(tray_hwnd: int) -> tuple[int, int, int, int] | None:
    ident = NOTIFYICONIDENTIFIER()
    ident.cbSize = ctypes.sizeof(NOTIFYICONIDENTIFIER)
    ident.hWnd = tray_hwnd
    ident.uID = 1
    r = RECT()
    if shell32.Shell_NotifyIconGetRect(ctypes.byref(ident), ctypes.byref(r)) != 0:
        return None
    return r.left, r.top, r.right, r.bottom


def accent_center(bbox: tuple[int, int, int, int] = (1500, 1200, 2500, 1690)):
    """Centre and pixel count of the violet two-bar mark inside bbox."""
    im = ImageGrab.grab(bbox=bbox)
    px = im.load()
    pts = []
    for y in range(im.height):
        for x in range(im.width):
            r, g, b = px[x, y][:3]
            if abs(r - 140) <= 18 and abs(g - 116) <= 18 and abs(b - 177) <= 18:
                pts.append((x, y))
    if not pts:
        return None, 0
    xs = [p[0] for p in pts]
    ys = [p[1] for p in pts]
    return (bbox[0] + (min(xs) + max(xs)) // 2,
            bbox[1] + (min(ys) + max(ys)) // 2), len(pts)


def open_overflow(tray_hwnd: int, settle: float = 0.6, attempts: int = 3) -> tuple[int, int] | None:
    for _ in range(attempts):
        ir = icon_rect(tray_hwnd)
        if not ir:
            return None
        click((ir[0] + ir[2]) // 2, (ir[1] + ir[3]) // 2)
        time.sleep(settle)
        center, _count = accent_center()
        if center:
            return center
        # Timing around foreground changes can swallow the first click; if the
        # flyout was already open this closes it and the next attempt reopens.
        time.sleep(0.3)
    return None


def close_overflow() -> None:
    # Click a neutral desktop/backdrop corner to dismiss any popup.
    click(60, 60)
    time.sleep(0.25)


class Backdrop:
    def __init__(self, proc: subprocess.Popen):
        self.proc = proc

    def stop(self) -> None:
        if self.proc.poll() is None:
            self.proc.terminate()
            try:
                self.proc.wait(timeout=2)
            except Exception:
                self.proc.kill()


def start_backdrop(root: Path, color: str = "#7A8088") -> Backdrop:
    """Start the normal (non-topmost) solid backdrop used for clean captures."""
    script = root / "spike" / "avalonia" / "tools" / "backdrop_low.py"
    proc = subprocess.Popen([sys.executable, str(script), color], stdout=subprocess.PIPE, text=True)
    line = proc.stdout.readline() if proc.stdout else ""
    if not line.startswith("READY"):
        proc.terminate()
        raise RuntimeError("backdrop did not start")
    return Backdrop(proc)
