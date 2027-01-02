using QuotaTray.Avalonia.Platform;
using Xunit;

namespace QuotaTray.Avalonia.Tests;

public class MotionTests
{
    [Fact]
    public void Cubic_bezier_hits_its_endpoints()
    {
        foreach (var curve in new[] { Motion.PanelEnter, Motion.PanelExit, Motion.TabEnter, Motion.TabExit })
        {
            Assert.Equal(0, curve.At(0), 6);
            Assert.Equal(1, curve.At(1), 6);
            Assert.Equal(0, curve.At(-0.25), 6);
            Assert.Equal(1, curve.At(1.25), 6);
        }
    }

    [Fact]
    public void Curves_are_monotonic_over_normalized_time()
    {
        foreach (var curve in new[] { Motion.PanelEnter, Motion.PanelExit, Motion.TabEnter, Motion.TabExit })
        {
            var previous = 0.0;
            for (var i = 1; i <= 50; i++)
            {
                var value = curve.At(i / 50.0);
                Assert.True(value >= previous - 1e-9, $"non-monotonic at {i}: {value} < {previous}");
                previous = value;
            }
        }
    }

    [Fact]
    public void Enter_curve_is_fast_out_slow_in_and_exit_is_the_opposite()
    {
        // TabEnter (0,0,0,1): x = s^3, y = 3s^2 - 2s^3; at x = 0.5 this is
        // about 0.8899 — fast out of the gate, slow into the target.
        Assert.Equal(0.8899, Motion.TabEnter.At(0.5), 4);
        // The exit curve starts slower, so its midpoint progress is below linear.
        Assert.True(Motion.TabExit.At(0.5) < 0.3);
        // Panel enter is a decelerating curve.
        Assert.True(Motion.PanelEnter.At(0.5) > 0.5);
    }

    [Fact]
    public void Lerp_and_clamp_cover_the_motion_edges()
    {
        Assert.Equal(10, Motion.Lerp(0, 20, 0.5), 6);
        Assert.Equal(0, Motion.Clamp01(-1));
        Assert.Equal(1, Motion.Clamp01(2));
        Assert.Equal(0.25, Motion.Clamp01(0.25));
    }
}
