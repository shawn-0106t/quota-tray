using System;
using System.Runtime.InteropServices;

namespace QuotaTray.Avalonia.Platform;

/// <summary>Win32 calls kept together so the window shell stays platform-thin.</summary>
internal static class NativeMethods
{
    // DWMWA_WINDOW_CORNER_PREFERENCE = 33; DWMWCP_DONOTROUND = 1 (Win11 22000+).
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpDoNotRound = 1;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    /// <summary>
    /// Opt the window out of DWM auto-rounded corners (PLAN §3.1 / T08), the
    /// same attribute the Tauri shell applies in lib.rs::apply_no_round.
    /// Returns the HRESULT; 0 means the attribute was accepted.
    /// </summary>
    public static int TryDisableRoundedCorners(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return unchecked((int)0x80070057); // E_INVALIDARG
        }

        var value = DwmwcpDoNotRound;
        return DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref value, sizeof(int));
    }

    public static bool TryGetWindowDpi(IntPtr hwnd, out uint dpi)
    {
        dpi = 0;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        dpi = GetDpiForWindow(hwnd);
        return dpi != 0;
    }
}
