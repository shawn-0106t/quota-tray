#!/usr/bin/env python3
"""Solid neutral backdrop behind the Avalonia panel for clean screenshots.

Run as a helper process: backdrop_low.py #7A8088
Prints READY once mapped, then stays alive until killed.

Unlike the S1 probe backdrop, this one is NOT topmost and leaves the taskbar
strip uncovered: the experiment's tray interactions need the real overflow
flyout and its click position, while the app's own topmost windows still draw
above this normal window.
"""

from __future__ import annotations

import ctypes
import sys
import tkinter as tk

user32 = ctypes.windll.user32
user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))

color = sys.argv[1] if len(sys.argv) > 1 else "#7A8088"
root = tk.Tk()
root.title("Avalonia evidence backdrop")
root.overrideredirect(True)
root.configure(bg=color)
screen_w = root.winfo_screenwidth()
screen_h = root.winfo_screenheight()
root.geometry(f"{screen_w}x{screen_h - 60}+0+0")
root.update_idletasks()
root.update()
root.lift()
print("READY " + color, flush=True)
root.mainloop()
