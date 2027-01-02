using System;

namespace QuotaTray.Avalonia.Platform;

/// <summary>
/// CSS cubic-bezier timing functions so the panel and tab motion can use the
/// exact WinUI curves from PLAN §3.6 (Avalonia's built-in easings do not expose
/// arbitrary cubic-bezier control points for our frame loop).
/// </summary>
public sealed class CubicBezier
{
    private readonly double _x1;
    private readonly double _y1;
    private readonly double _x2;
    private readonly double _y2;

    public CubicBezier(double x1, double y1, double x2, double y2)
    {
        _x1 = x1;
        _y1 = y1;
        _x2 = x2;
        _y2 = y2;
    }

    /// <summary>Map normalized time (0..1) to normalized progress.</summary>
    public double At(double x)
    {
        if (x <= 0)
        {
            return 0;
        }

        if (x >= 1)
        {
            return 1;
        }

        var s = SolveCurveX(x);
        return Sample(s, _y1, _y2);
    }

    private double SolveCurveX(double x)
    {
        var low = 0.0;
        var high = 1.0;
        var s = x;
        for (var i = 0; i < 12; i++)
        {
            var current = Sample(s, _x1, _x2);
            var delta = current - x;
            if (Math.Abs(delta) < 1e-6)
            {
                return s;
            }

            if (delta > 0)
            {
                high = s;
            }
            else
            {
                low = s;
            }

            var slope = SampleDerivative(s, _x1, _x2);
            if (Math.Abs(slope) > 1e-6)
            {
                var next = s - delta / slope;
                if (next > low && next < high)
                {
                    s = next;
                    continue;
                }
            }

            s = (low + high) / 2;
        }

        return s;
    }

    private static double Sample(double s, double p1, double p2)
    {
        var inv = 1 - s;
        return 3 * inv * inv * s * p1 + 3 * inv * s * s * p2 + s * s * s;
    }

    private static double SampleDerivative(double s, double p1, double p2)
    {
        var inv = 1 - s;
        return 3 * inv * inv * p1 + 6 * inv * s * (p2 - p1) + 3 * s * s * (1 - p2);
    }
}

/// <summary>The motion vocabulary shared by panel show/hide and tab switch (PLAN §3.6).</summary>
public static class Motion
{
    public const double PanelShowOpacityMs = 160;
    public const double PanelShowMoveMs = 220;
    public const double PanelHideOpacityMs = 130;
    public const double PanelHideMoveMs = 160;
    public const double PanelHideFinishMs = 170;
    public const double TabGrowMs = 200;
    public const double TabShrinkMs = 167;
    public const double TabFadeMs = 167;

    // CSS cubic-bezier(.215,.61,.355,1) for panel enter.
    public static CubicBezier PanelEnter { get; } = new(0.215, 0.61, 0.355, 1);
    // CSS cubic-bezier(.55,.055,.675,.19) for panel exit.
    public static CubicBezier PanelExit { get; } = new(0.55, 0.055, 0.675, 0.19);
    // WinUI page-refresh: enter cubic-bezier(0,0,0,1), exit cubic-bezier(1,0,1,1).
    public static CubicBezier TabEnter { get; } = new(0, 0, 0, 1);
    public static CubicBezier TabExit { get; } = new(1, 0, 1, 1);

    public static double Lerp(double from, double to, double progress) => from + (to - from) * progress;

    public static double Clamp01(double value) => Math.Clamp(value, 0.0, 1.0);
}
