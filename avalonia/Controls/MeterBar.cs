using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace QuotaTray.Avalonia.Controls;

/// <summary>
/// Capsule meter (PLAN §3.4): the 4px quota/cache bar and the 3px model share
/// bar. The CSS version is an overflow-hidden track with a width-percentage
/// fill; drawing both rounded rects here keeps the capsule shape at any value
/// and needs no per-update layout pass. Colours arrive through the shared
/// <c>MeterBar.meter</c> style (hair-soft track, accent-bar fill).
/// </summary>
public sealed class MeterBar : Control
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<MeterBar, double>(nameof(Value));

    public static readonly StyledProperty<IBrush?> TrackBrushProperty =
        AvaloniaProperty.Register<MeterBar, IBrush?>(nameof(TrackBrush));

    public static readonly StyledProperty<IBrush?> FillBrushProperty =
        AvaloniaProperty.Register<MeterBar, IBrush?>(nameof(FillBrush));

    static MeterBar()
    {
        AffectsRender<MeterBar>(ValueProperty, TrackBrushProperty, FillBrushProperty);
    }

    /// <summary>Percentage 0..100; clamped when drawn.</summary>
    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public IBrush? TrackBrush
    {
        get => GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public IBrush? FillBrush
    {
        get => GetValue(FillBrushProperty);
        set => SetValue(FillBrushProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        var radius = h / 2;
        if (TrackBrush is { } track)
        {
            context.DrawRectangle(track, null, new RoundedRect(new Rect(0, 0, w, h), radius));
        }

        var pct = Math.Clamp(Value, 0, 100);
        var fillWidth = w * pct / 100;
        if (fillWidth > 0 && FillBrush is { } fill)
        {
            // CSS scales the 2px corner radius down when the fill is narrower
            // than the capsule; min(radius, fillWidth / 2) is that same rule.
            var fillRadius = Math.Min(radius, fillWidth / 2);
            context.DrawRectangle(fill, null, new RoundedRect(new Rect(0, 0, fillWidth, h), fillRadius));
        }
    }
}
