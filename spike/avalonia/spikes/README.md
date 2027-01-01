# S2 spike probes

Feasibility probes for S2 (tray right-click / cursor position + 225% DPI transparent window). None of these projects is referenced by production `avalonia/`.

| Project | Purpose | Run |
|---|---|---|
| `TrayProbe.WinForms/` | WinForms `NotifyIcon` fallback inside an Avalonia 12.2.2 process (`UseWindowsForms=true`); registers `tray.png` for ~2.5 s and auto-removes it | `dotnet build ... -c Debug` then run the exe with `--log <path>` |
| `TrayProbe.Win32/` | Bare Win32 `Shell_NotifyIcon` fallback (hidden window + WndProc, no WinForms); registers `icon.ico`, self-posts a synthetic `WM_RBUTTONUP` callback, removes the icon | `dotnet build ... -c Debug` then run the exe with `--log <path>` |
| `DpiWindowProbe/` | Transparent borderless 424-wide window, content-measured height + 56, `BoxShadow 0 8 18 #1F000000`, optional `DwmSetWindowAttribute(hwnd, 33, DWMWCP_DONOTROUND=1)`; writes JSON + screenshot evidence | `pwsh -File spike/avalonia/spikes/DpiWindowProbe/run-dpi-probe.ps1` |

No probe moves the mouse or synthesises OS-level input; real tray clicks remain a manual check. Findings, measurements, commands and limitations are in [`../evidence/s2/spikes.md`](../evidence/s2/spikes.md).

Tools used for static API evidence (not kept in the workspace): `ilspycmd 11.3.0.10298` against the local NuGet cache (`Avalonia` / `Avalonia.Win32` `12.2.2`). Decompiled excerpts and probe logs are under `spike/avalonia/evidence/s2/`. Build output (`bin/`, `obj/`) is gitignored.
