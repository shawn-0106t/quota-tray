#!/usr/bin/env python3
"""Static solid-colour topmost backdrop for the shadow measurement.

Run as a helper process by verify_window.py:  backdrop.py #7A8088
Prints READY once the window is mapped, then stays in mainloop until killed.
It covers the area where verify_window.py moves the panel so a real-window
diff (with vs without the panel) measures only the panel's own shadow and
transparency, not desktop animations.
"""

from __future__ import annotations

import sys
import tkinter as tk

color = sys.argv[1] if len(sys.argv) > 1 else "#7A8088"
root = tk.Tk()
root.title("S1 backdrop")
root.overrideredirect(True)
root.attributes("-topmost", True)
root.configure(bg=color)
# tkinter is DPI-unaware, so this is scaled by the 225% display and covers the
# whole moved-window area (a smaller geometry left a strip uncovered).
root.geometry("1500x1400+0+0")
root.update_idletasks()
root.update()
print("READY " + color, flush=True)
root.mainloop()
