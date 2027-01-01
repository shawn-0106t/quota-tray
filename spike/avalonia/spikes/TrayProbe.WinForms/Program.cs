// S2 tray spike: can a WinForms NotifyIcon live inside an Avalonia 12.2.2
// process and expose the right button + cursor position?
//
// The probe registers a real tray icon for a couple of seconds, reflects over
// the public WinForms API, then removes and disposes the icon. It never
// synthesises input: an actual right-click on the icon is intentionally left
// for manual verification.
using System.Drawing;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Forms = System.Windows.Forms;

namespace TrayProbe.WinForms;

internal sealed class ProbeApp : Avalonia.Application
{
}

internal static class Program
{
    private static readonly List<string> Log = new();

    [STAThread]
    public static int Main(string[] args)
    {
        string? iconPath = null;
        string? logPath = null;
        var holdMs = 3000;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--icon" when i + 1 < args.Length:
                    iconPath = args[++i];
                    break;
                case "--log" when i + 1 < args.Length:
                    logPath = args[++i];
                    break;
                case "--hold-ms" when i + 1 < args.Length:
                    holdMs = int.Parse(args[++i]);
                    break;
            }
        }

        var exitCode = 1;
        try
        {
            iconPath ??= Path.Combine(AppContext.BaseDirectory, "Assets", "tray.png");

            // 1. Bring up Avalonia 12.2.2 with a real Win32 message loop.
            var lifetime = new ClassicDesktopStyleApplicationLifetime
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown,
            };
            AppBuilder.Configure<ProbeApp>()
                .UsePlatformDetect()
                .LogToTrace()
                .SetupWithLifetime(lifetime);
            Log.Add($"Avalonia initialized; runtime={Environment.Version}; process arch={RuntimeInformation.ProcessArchitecture}");
            Log.Add("UI dispatcher is pumping Win32 messages (classic desktop lifetime, OnExplicitShutdown)");

            // 2. Reflect the public WinForms API used by the fallback.
            var notifyType = typeof(Forms.NotifyIcon);
            Log.Add($"NotifyIcon type: {notifyType.FullName} in {notifyType.Assembly.GetName().Name} {notifyType.Assembly.GetName().Version}");
            var mouseUp = notifyType.GetEvent("MouseUp");
            Log.Add($"NotifyIcon.MouseUp: {mouseUp?.EventHandlerType}");
            Log.Add($"MouseEventArgs.Button: {typeof(Forms.MouseEventArgs).GetProperty("Button")?.PropertyType}");
            Log.Add($"MouseButtons values: {string.Join(", ", Enum.GetNames<Forms.MouseButtons>())}");
            var posProp = typeof(Forms.Cursor).GetProperty("Position", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            Log.Add($"Cursor.Position: {posProp?.PropertyType} (static)");
            var cursor = Forms.Cursor.Position;
            Log.Add($"Cursor.Position now = ({cursor.X}, {cursor.Y})");

            // 3. Register a real notification-area icon built from tray.png.
            using var bitmap = new Bitmap(iconPath);
            var hIcon = bitmap.GetHicon();
            using var icon = Icon.FromHandle(hIcon);
            var notify = new Forms.NotifyIcon
            {
                Icon = icon,
                Text = "Quota Tray S2 spike (auto-removes)",
                Visible = false,
            };
            notify.MouseUp += OnMouseUp;
            notify.Visible = true;
            Log.Add($"NotifyIcon.Visible={notify.Visible}; icon from {Path.GetFileName(iconPath)} {bitmap.Width}x{bitmap.Height}; text='{notify.Text}'");
            Log.Add("Icon is shown now; it will be removed automatically by the probe timer");

            // 4. Remove the icon automatically after holdMs.
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(holdMs) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                var visibleBefore = notify.Visible;
                notify.Visible = false;
                Log.Add($"Auto-remove: Visible {visibleBefore} -> {notify.Visible}; disposing icon");
                notify.MouseUp -= OnMouseUp;
                notify.Dispose();
                DestroyIcon(hIcon);
                Log.Add("NotifyIcon disposed and HICON destroyed");
                lifetime.Shutdown();
            };
            timer.Start();

            lifetime.Start(args);
            Log.Add("Avalonia dispatcher loop exited cleanly");
            exitCode = 0;
        }
        catch (Exception ex)
        {
            Log.Add("EXCEPTION: " + ex);
            exitCode = 1;
        }
        finally
        {
            WriteLog(logPath, exitCode);
        }

        return exitCode;
    }

    private static void OnMouseUp(object? sender, System.Windows.Forms.MouseEventArgs e)
    {
        var p = Forms.Cursor.Position;
        Log.Add($"[event] NotifyIcon.MouseUp button={e.Button} clicks={e.Clicks} cursor=({p.X},{p.Y})");
    }

    private static void WriteLog(string? logPath, int exitCode)
    {
        Log.Add($"exit={exitCode}");
        var lines = Log.ToArray();
        foreach (var line in lines)
        {
            Console.WriteLine(line);
        }

        if (logPath is not null)
        {
            File.WriteAllLines(logPath, lines);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
