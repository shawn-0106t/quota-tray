using System;
using System.Threading;
using Avalonia;

namespace QuotaTray.Avalonia;

class Program
{
    private const string SingleInstanceName = "QuotaTray.Avalonia.SingleInstance";

    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static int Main(string[] args)
    {
        // S4 sign-in PoC: --login-host runs a short-lived WebView2 host process
        // before the single-instance mutex, so it can open next to the running
        // tray app (same rule the Tauri --test-* probes follow).
        if (Array.IndexOf(args, "--login-host") >= 0)
        {
            return LoginHost.Run(args);
        }

        if (!TryAcquireSingleInstance(out var instanceMutex))
        {
            // SPEC §20 / PLAN §7: a second launch is a silent no-op.
            return 0;
        }

        using (instanceMutex)
        {
            try
            {
                // DEBUG builds parse --theme/--tab/--kimi/--deepseek/--report;
                // plus --show/--source for S2/S3. Release builds ignore the
                // command line and always run the live defaults.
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
    }

    private static bool TryAcquireSingleInstance(out Mutex? mutex)
    {
        try
        {
            var candidate = new Mutex(initiallyOwned: true, name: SingleInstanceName, createdNew: out var created);
            if (!created)
            {
                candidate.Dispose();
                mutex = null;
                return false;
            }

            mutex = candidate;
            return true;
        }
        catch (AbandonedMutexException)
        {
            // The previous owner died without releasing; create/own a fresh one.
            try
            {
                mutex = new Mutex(initiallyOwned: true, name: SingleInstanceName, createdNew: out _);
                return true;
            }
            catch (Exception)
            {
                mutex = null;
                return true;
            }
        }
        catch (Exception)
        {
            // Never crash on the mutex; two tray icons beat an invisible crash loop.
            mutex = null;
            return true;
        }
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
