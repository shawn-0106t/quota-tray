using System;
using Avalonia;

namespace QuotaTray.Avalonia;

class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            // DEBUG builds parse --theme/--tab/--kimi/--deepseek/--report;
            // Release builds ignore the command line and always run defaults.
            App.StartupOptions = AppOptions.FromCommandLine(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine("quota-tray-avalonia: " + ex.Message);
            return 2;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .LogToTrace();
}
