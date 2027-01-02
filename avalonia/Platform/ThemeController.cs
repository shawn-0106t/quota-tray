using System;
using Avalonia;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Win32;
using QuotaTray.Avalonia.Core;

namespace QuotaTray.Avalonia.Platform;

/// <summary>
/// Keeps the application's theme variant in step with the configured preference
/// (system / light / dark) and, in system mode, with the live Windows setting
/// (HKCU ...\Personalize\AppsUseLightTheme). The shipped app polls the same
/// registry value every 3 s (theme_watch.rs); 700 ms keeps a runtime switch
/// feeling immediate. A DEBUG --theme light|dark pins the effective variant
/// without touching the saved preference.
/// </summary>
public sealed class ThemeController : IDisposable
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string LightValue = "AppsUseLightTheme";

    private readonly DispatcherTimer _timer;
    private string _configured = ExperimentSettings.SystemTheme;
    private string? _forced;
    private string? _appliedEffective;
    private bool _disposed;

    public ThemeController()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _timer.Tick += (_, _) => ApplyIfChanged(force: false);
    }

    public string ConfiguredTheme => _configured;

    public string EffectiveTheme => _appliedEffective ?? ResolveEffective();

    /// <summary>Start following; forcedTheme is a DEBUG light/dark pin or null.</summary>
    public void Initialize(string configuredTheme, string? forcedTheme)
    {
        _configured = ExperimentSettings.NormalizeTheme(configuredTheme);
        _forced = forcedTheme is ExperimentSettings.LightTheme or ExperimentSettings.DarkTheme ? forcedTheme : null;
        ApplyIfChanged(force: true);
        _timer.Start();
    }

    /// <summary>Apply a saved preference (settings Save) immediately.</summary>
    public void SetConfiguredTheme(string? theme)
    {
        _configured = ExperimentSettings.NormalizeTheme(theme);
        ApplyIfChanged(force: true);
    }

    /// <summary>0 = dark, 1 (or missing) = light — the same reading as theme_watch.rs.</summary>
    public static string ReadSystemTheme()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            object? value = key?.GetValue(LightValue);
            if (value is int number)
            {
                return number == 0 ? ExperimentSettings.DarkTheme : ExperimentSettings.LightTheme;
            }
        }
        catch (Exception)
        {
            // An unreadable registry value reads as light, like the shipped app.
        }

        return ExperimentSettings.LightTheme;
    }

    private string ResolveEffective()
    {
        if (_forced is not null)
        {
            return _forced;
        }

        return _configured == ExperimentSettings.SystemTheme ? ReadSystemTheme() : _configured;
    }

    private void ApplyIfChanged(bool force)
    {
        if (_disposed)
        {
            return;
        }

        string effective = ResolveEffective();
        if (!force && effective == _appliedEffective)
        {
            return;
        }

        _appliedEffective = effective;
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = effective == ExperimentSettings.DarkTheme
                ? ThemeVariant.Dark
                : ThemeVariant.Light;
        }

        DebugLog.Write($"Theme effective={effective} configured={_configured} forced={_forced ?? "-"}");
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
    }
}
