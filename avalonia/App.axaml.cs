using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using QuotaTray.Avalonia.Views;

namespace QuotaTray.Avalonia;

public partial class App : Application
{
    /// <summary>Debug startup options parsed in Program.Main; defaults in Release.</summary>
    public static AppOptions StartupOptions { get; set; } = AppOptions.Default;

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

            desktop.MainWindow = new MainWindow(options);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
