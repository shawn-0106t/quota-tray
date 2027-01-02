using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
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

            // Default follows the system theme (AppsUseLightTheme via
            // PlatformSettings); light/dark are DEBUG-only forced variants.
            RequestedThemeVariant = options.Theme switch
            {
                "light" => ThemeVariant.Light,
                "dark" => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };

            // S2: the app is tray-only. Do NOT set desktop.MainWindow — the
            // classic lifetime auto-shows it and would defeat the tray-only
            // start. Shutdown is explicit through the tray/menu Exit path.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var main = new MainWindow(options);
            var menu = new MenuWindow();
            _controller = new AppController(desktop, options, main, menu);
            desktop.Exit += (_, _) => _controller?.Dispose();
            _controller.Start();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
