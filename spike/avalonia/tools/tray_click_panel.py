#!/usr/bin/env python3
"""Open (or exit) the Avalonia experiment through its real hidden tray icon.

    python tray_click_panel.py <pid>            # left-click the overflow icon
    python tray_click_panel.py <pid> --exit     # right-click -> menu Exit

Used by the memory measurement and evidence scripts. The tray icon lands in the
Windows 11 overflow flyout; tray_controls opens the flyout and finds the violet
mark. Prints one JSON line for the caller.
"""

from __future__ import annotations

import json
import sys
import time

from tray_controls import (
    MAIN_TITLE,
    MENU_TITLE,
    TRAY_TITLE,
    click,
    close_overflow,
    find,
    open_overflow,
    rect,
    visible,
)


def main() -> int:
    if len(sys.argv) < 2:
        print("usage: tray_click_panel.py <pid> [--exit]", file=sys.stderr)
        return 2
    pid = int(sys.argv[1])
    exit_mode = "--exit" in sys.argv[2:]
    tray = find(pid, TRAY_TITLE)
    main_hwnd = find(pid, MAIN_TITLE)
    menu_hwnd = find(pid, MENU_TITLE)
    center = open_overflow(tray)
    result: dict[str, object] = {"tray": tray, "overflow": center}
    if center is None:
        result["ok"] = False
        result["error"] = "overflow icon not found"
        print(json.dumps(result))
        return 1

    if exit_mode:
        click(center[0], center[1], "right")
        time.sleep(0.7)
        menu_rect = rect(menu_hwnd)
        # Last item (Exit): card top margin 24 + 1 border + 5 padding + 4*32 +
        # 16 center = 174 DIP; x center = 94 DIP. Menu scale is 2.25 on this
        # machine, so derive it from the 188 DIP window width instead.
        scale = (menu_rect[2] - menu_rect[0]) / 188.0
        click(menu_rect[0] + int(94 * scale), menu_rect[1] + int(174 * scale))
        time.sleep(0.8)
        result["menu_visible"] = visible(menu_hwnd)
        result["exited"] = not bool(find(pid, TRAY_TITLE))
    else:
        click(center[0], center[1])
        time.sleep(0.9)
        result["main_visible"] = visible(main_hwnd)
        result["main_rect"] = rect(main_hwnd) if main_hwnd else None
        result["ok"] = bool(result["main_visible"])
    print(json.dumps(result))
    return 0 if result.get("ok", True) else 1


if __name__ == "__main__":
    sys.exit(main())
