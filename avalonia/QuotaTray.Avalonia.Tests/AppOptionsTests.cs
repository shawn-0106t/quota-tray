using QuotaTray.Avalonia;
using QuotaTray.Avalonia.Models;
using Xunit;

namespace QuotaTray.Avalonia.Tests;

public class AppOptionsTests
{
    [Fact]
    public void Default_is_live_and_tray_only()
    {
        var options = AppOptions.Default;
        Assert.Equal(PanelDataSource.Live, options.Source);
        Assert.False(options.ShowOnStart);
        Assert.Null(options.ReportPath);
    }

    [Fact]
    public void A_sample_flag_selects_the_whole_sample_set_for_s1_screenshots()
    {
        var options = AppOptions.FromCommandLine(["--theme", "dark", "--tab", "deepseek", "--deepseek", "four"]);

        Assert.Equal(PanelDataSource.Sample, options.Source);
        Assert.Equal(DeepSeekSampleState.Four, options.DeepSeekState);
        Assert.Equal(KimiSampleState.Managed, options.KimiState);
        Assert.False(options.ShowOnStart);
    }

    [Fact]
    public void An_explicit_source_wins_over_sample_flags()
    {
        var options = AppOptions.FromCommandLine(["--source", "live", "--kimi", "managed"]);

        Assert.Equal(PanelDataSource.Live, options.Source);
    }

    [Fact]
    public void Show_and_report_open_the_panel_at_startup()
    {
        var show = AppOptions.FromCommandLine(["--show", "--source", "sample"]);
        Assert.True(show.ShowOnStart);

        var report = AppOptions.FromCommandLine(["--kimi", "wallet", "--report", "report.json"]);
        Assert.True(report.ShowOnStart);
        Assert.True(report.DisableAutoHide);
        Assert.NotNull(report.ReportPath);
        Assert.EndsWith("report.json", report.ReportPath);
        Assert.Equal(KimiSampleState.Wallet, report.KimiState);
    }

    [Fact]
    public void No_autohide_is_an_explicit_capture_switch()
    {
        var plain = AppOptions.FromCommandLine(["--show", "--source", "sample"]);
        Assert.False(plain.DisableAutoHide);

        var held = AppOptions.FromCommandLine(["--show", "--source", "sample", "--no-autohide"]);
        Assert.True(held.DisableAutoHide);
    }

    [Theory]
    [InlineData("--theme", "blue")]
    [InlineData("--source", "cloud")]
    [InlineData("--tab", "other")]
    [InlineData("--kimi", "unknown")]
    [InlineData("--deepseek", "unknown")]
    [InlineData("--unknown")]
    public void Invalid_arguments_are_rejected(params string[] args)
    {
        Assert.Throws<ArgumentException>(() => AppOptions.FromCommandLine(args));
    }
}
