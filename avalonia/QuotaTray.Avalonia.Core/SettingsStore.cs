using System;
using System.IO;
using System.Text.Json;

namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Persisted preferences for the Avalonia experiment. Field names mirror the
/// shipped Tauri settings.json (PascalCase: Theme / RefreshMinutes / AutoStart /
/// ActiveTab) so a future migration reads the same shape; this experiment only
/// ever writes its own isolated directory (%APPDATA%\QuotaTray-Avalonia).
/// </summary>
public sealed record ExperimentSettings
{
    public const string SystemTheme = "system";
    public const string LightTheme = "light";
    public const string DarkTheme = "dark";
    public const int DefaultRefreshMinutes = 5;

    public string Theme { get; init; } = SystemTheme;
    public int RefreshMinutes { get; init; } = DefaultRefreshMinutes;
    public bool AutoStart { get; init; }
    public string ActiveTab { get; init; } = "kimi";

    public static ExperimentSettings Default { get; } = new();

    /// <summary>Anything that is not light/dark reads as system (settings.rs).</summary>
    public static string NormalizeTheme(string? theme) => theme switch
    {
        LightTheme => LightTheme,
        DarkTheme => DarkTheme,
        _ => SystemTheme,
    };

    /// <summary>
    /// Snap to one of the four offered values (1/5/10/30), rounding upwards so
    /// an unrecognised setting never polls more often than it says; past 30 it
    /// stays at 30. Mirrors settings::normalize_interval.
    /// </summary>
    public static int NormalizeInterval(int minutes) => minutes switch
    {
        <= 1 => 1,
        <= 5 => 5,
        <= 10 => 10,
        _ => 30,
    };

    /// <summary>Only "deepseek" survives; anything else reads as kimi.</summary>
    public static string NormalizeTab(string? tab) => tab == "deepseek" ? "deepseek" : "kimi";

    public ExperimentSettings Normalized() => this with
    {
        Theme = NormalizeTheme(Theme),
        RefreshMinutes = NormalizeInterval(RefreshMinutes),
        ActiveTab = NormalizeTab(ActiveTab),
    };
}

/// <summary>
/// The experiment's own settings file. The directory is isolated from the
/// shipped app (%APPDATA%\QuotaTray-Avalonia, or QUOTA_TRAY_AVALONIA_STATE_DIR
/// for tests) and the write is atomic: temp sibling + rename, with the temp
/// removed on failure. Load never throws: a missing, corrupt or partial file
/// falls back to defaults and is normalised the way settings::load does.
/// </summary>
public static class SettingsStore
{
    public const string StateDirEnvironmentVariable = "QUOTA_TRAY_AVALONIA_STATE_DIR";
    public const string DirectoryName = "QuotaTray-Avalonia";
    public const string FileName = "settings.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public static string ResolveStateDirectory(Func<string, string?>? getEnvironmentVariable = null)
    {
        Func<string, string?> lookup = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
        string? overrideDir = lookup(StateDirEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(overrideDir))
        {
            return overrideDir.Trim();
        }

        string? appData = lookup("APPDATA");
        if (!string.IsNullOrWhiteSpace(appData))
        {
            return Path.Combine(appData.Trim(), DirectoryName);
        }

        string special = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(special))
        {
            return Path.Combine(special, DirectoryName);
        }

        return Path.Combine(Path.GetTempPath(), DirectoryName);
    }

    public static string FilePath(string stateDirectory) => Path.Combine(stateDirectory, FileName);

    public static ExperimentSettings Load(string stateDirectory) => LoadFile(FilePath(stateDirectory));

    public static ExperimentSettings LoadFile(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return ExperimentSettings.Default;
            }

            string text = File.ReadAllText(path);
            SettingsFile? dto = JsonSerializer.Deserialize<SettingsFile>(text, JsonOptions);
            if (dto is null)
            {
                return ExperimentSettings.Default;
            }

            ExperimentSettings defaults = ExperimentSettings.Default;
            return new ExperimentSettings
            {
                Theme = dto.Theme ?? defaults.Theme,
                RefreshMinutes = dto.RefreshMinutes ?? defaults.RefreshMinutes,
                AutoStart = dto.AutoStart ?? defaults.AutoStart,
                ActiveTab = dto.ActiveTab ?? defaults.ActiveTab,
            }.Normalized();
        }
        catch (Exception)
        {
            return ExperimentSettings.Default;
        }
    }

    public static bool Save(string stateDirectory, ExperimentSettings settings) =>
        SaveFile(FilePath(stateDirectory), settings);

    public static bool SaveFile(string path, ExperimentSettings settings)
    {
        string temp = path + ".tmp-" + Environment.ProcessId;
        try
        {
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(settings.Normalized(), JsonOptions);
            File.WriteAllText(temp, json);
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception)
        {
            try
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
            catch (Exception)
            {
                // Best effort: a failed cleanup must not replace the false result.
            }

            return false;
        }
    }

    private sealed class SettingsFile
    {
        public string? Theme { get; set; }
        public int? RefreshMinutes { get; set; }
        public bool? AutoStart { get; set; }
        public string? ActiveTab { get; set; }
    }
}
