using System;
using System.IO;

namespace QuotaTray.Avalonia.Platform;

/// <summary>
/// Optional diagnostic log for the experiment (enabled only when
/// QUOTA_TRAY_AVALONIA_LOG names a file). Used for startup/lifecycle failures
/// that a windowed exe cannot print; never pass tokens or provider payloads.
/// </summary>
public static class DebugLog
{
    public static void Write(string message)
    {
#if DEBUG
        var path = Environment.GetEnvironmentVariable("QUOTA_TRAY_AVALONIA_LOG");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            File.AppendAllText(path, DateTimeOffset.Now.ToString("O") + " " + message + Environment.NewLine);
        }
        catch (Exception)
        {
            // Diagnostics must never affect the app.
        }
#endif
    }
}
