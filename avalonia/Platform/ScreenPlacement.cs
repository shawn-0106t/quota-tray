using System;
using Avalonia;

namespace QuotaTray.Avalonia.Platform;

/// <summary>
/// Tray-menu placement, ported from src-tauri/src/panel.rs::show_menu. The
/// cursor is in physical pixels; work area and window size are converted to
/// DIPs using the DPI of the monitor under the cursor, then the window origin
/// is converted back to physical pixels.
/// </summary>
public static class ScreenPlacement
{
    public const double MenuWindowWidth = 188.0;
    private const double MenuLegacyWidth = 150.0; // 188 - 2 * 19px margin added around the card
    private const double MenuMarginDelta = 19.0;
    private const double MenuEdgeGap = 8.0;

    public static PixelPoint PlaceMenuAtCursor(
        NativeMethods.Point cursorPhysical,
        NativeMethods.Rect workAreaPhysical,
        double scale,
        double windowHeightDip)
    {
        if (scale <= 0)
        {
            scale = 1.0;
        }

        var cx = cursorPhysical.X / scale;
        var cy = cursorPhysical.Y / scale;
        var waRight = workAreaPhysical.Right / scale;
        var waBottom = workAreaPhysical.Bottom / scale;
        var legacyH = windowHeightDip - 2 * MenuMarginDelta;
        var left = Math.Min(cx, waRight - MenuLegacyWidth - MenuEdgeGap) - MenuMarginDelta;
        var top = (cy + legacyH + 24.0 > waBottom
            ? cy - legacyH - MenuEdgeGap
            : cy + MenuEdgeGap) - MenuMarginDelta;
        return new PixelPoint((int)Math.Round(left * scale), (int)Math.Round(top * scale));
    }
}
