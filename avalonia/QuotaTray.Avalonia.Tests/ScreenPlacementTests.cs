using Avalonia;
using QuotaTray.Avalonia.Platform;
using Xunit;

namespace QuotaTray.Avalonia.Tests;

public class ScreenPlacementTests
{
    private static NativeMethods.Rect Work(int width, int height) => new()
    {
        Left = 0,
        Top = 0,
        Right = width,
        Bottom = height,
    };

    [Fact]
    public void Menu_below_the_cursor_uses_the_cursor_monitor_scale()
    {
        var point = ScreenPlacement.PlaceMenuAtCursor(
            new NativeMethods.Point { X = 1200, Y = 600 },
            Work(2880, 1692),
            scale: 2.25,
            windowHeightDip: 220);

        Assert.Equal(new PixelPoint(1157, 575), point);
    }

    [Fact]
    public void Menu_clamps_to_the_right_edge_and_flips_up_near_the_bottom()
    {
        var right = ScreenPlacement.PlaceMenuAtCursor(
            new NativeMethods.Point { X = 2800, Y = 600 },
            Work(2880, 1692),
            scale: 2.25,
            windowHeightDip: 220);
        Assert.Equal(2482, right.X);
        Assert.Equal(575, right.Y);

        var bottom = ScreenPlacement.PlaceMenuAtCursor(
            new NativeMethods.Point { X = 1200, Y = 1600 },
            Work(2880, 1692),
            scale: 2.25,
            windowHeightDip: 220);
        Assert.Equal(1157, bottom.X);
        Assert.Equal(1130, bottom.Y);
    }

    [Fact]
    public void Menu_placement_at_100_percent_and_with_invalid_scale()
    {
        var at100 = ScreenPlacement.PlaceMenuAtCursor(
            new NativeMethods.Point { X = 100, Y = 100 },
            Work(1920, 1040),
            scale: 1.0,
            windowHeightDip: 220);
        Assert.Equal(new PixelPoint(81, 89), at100);

        var fallback = ScreenPlacement.PlaceMenuAtCursor(
            new NativeMethods.Point { X = 100, Y = 100 },
            Work(1920, 1040),
            scale: 0,
            windowHeightDip: 220);
        Assert.Equal(at100, fallback);
    }
}
