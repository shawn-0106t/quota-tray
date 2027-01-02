using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using QuotaTray.Avalonia.Core;
using QuotaTray.Avalonia.Models;
using QuotaTray.Avalonia.Platform;
using QuotaTray.Avalonia.Views;

namespace QuotaTray.Avalonia;

public partial class App : Application
{
    /// <summary>Debug startup options parsed in Program.Main; defaults in Release.</summary>
    public static AppOptions StartupOptions { get; set; } = AppOptions.Default;

    private AppController? _controller;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var options = StartupOptions;

            // S4: the saved isolated settings supply Theme / ActiveTab when the
            // DEBUG flag did not pin them; --theme light|dark stays a per-run
            // pin for deterministic screenshots, --theme system follows the OS.
            string stateDirectory = SettingsStore.ResolveStateDirectory();
            ExperimentSettings saved = SettingsStore.Load(stateDirectory);
            string configuredTheme = options.ThemeSpecified ? options.Theme : saved.Theme;
            var theme = new ThemeController();
            theme.Initialize(
                configuredTheme,
                options.ThemeSpecified && options.Theme != ExperimentSettings.SystemTheme ? options.Theme : null);
            ProviderTab initialTab = options.TabSpecified
                ? options.Tab
                : saved.ActiveTab == "deepseek" ? ProviderTab.DeepSeek : ProviderTab.Kimi;
            AppOptions effectiveOptions = options with { Tab = initialTab, Theme = configuredTheme };

            // S2: the app is tray-only. Do NOT set desktop.MainWindow — the
            // classic lifetime auto-shows it and would defeat the tray-only
            // start. Shutdown is explicit through the tray/menu Exit path.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var main = new MainWindow(effectiveOptions);
            var menu = new MenuWindow();
            var settings = new SettingsWindow(options.SettingsMaxHeight);
            var skills = new SkillsWindow();
            _controller = new AppController(
                desktop, options, main, menu, settings, skills, theme, stateDirectory, saved);
            desktop.Exit += (_, _) =>
            {
                _controller?.Dispose();
                theme.Dispose();
            };
            _controller.Start();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
