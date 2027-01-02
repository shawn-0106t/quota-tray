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
    public void All_three_kimi_sample_parses_and_selects_the_sample_set()
    {
        var options = AppOptions.FromCommandLine(["--kimi", "all-three"]);

        Assert.Equal(KimiSampleState.AllThree, options.KimiState);
        Assert.Equal(PanelDataSource.Sample, options.Source);
        Assert.Equal(DeepSeekSampleState.Four, options.DeepSeekState);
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
    [InlineData("--open", "login-host")]
    [InlineData("--settings-max-height", "50")]
    [InlineData("--settings-max-height", "abc")]
    [InlineData("--unknown")]
    public void Invalid_arguments_are_rejected(params string[] args)
    {
        Assert.Throws<ArgumentException>(() => AppOptions.FromCommandLine(args));
    }

    [Fact]
    public void S4_secondary_window_and_clamp_options_parse()
    {
        var settings = AppOptions.FromCommandLine(["--open", "settings", "--settings-max-height", "300"]);
        Assert.Equal("settings", settings.OpenOnStart);
        Assert.Equal(300d, settings.SettingsMaxHeight);
        Assert.False(settings.ShowOnStart);

        Assert.Equal("skills", AppOptions.FromCommandLine(["--open", "skills"]).OpenOnStart);
        Assert.Equal("login", AppOptions.FromCommandLine(["--open", "login"]).OpenOnStart);
        Assert.Equal("settings,skills", AppOptions.FromCommandLine(["--open", "settings,skills"]).OpenOnStart);
        Assert.Equal("menu", AppOptions.FromCommandLine(["--open", "menu"]).OpenOnStart);
    }

    [Fact]
    public void Theme_and_tab_flags_are_remembered_as_explicit_overrides()
    {
        AppOptions plain = AppOptions.FromCommandLine(["--show", "--source", "sample"]);
        Assert.False(plain.ThemeSpecified);
        Assert.False(plain.TabSpecified);

        AppOptions flagged = AppOptions.FromCommandLine(["--theme", "dark", "--tab", "deepseek", "--source", "sample"]);
        Assert.True(flagged.ThemeSpecified);
        Assert.True(flagged.TabSpecified);
        Assert.Equal("dark", flagged.Theme);
        Assert.Equal(ProviderTab.DeepSeek, flagged.Tab);
    }
}
