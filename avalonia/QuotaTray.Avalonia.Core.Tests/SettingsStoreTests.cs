using System.Text.Json;
using QuotaTray.Avalonia.Core;
using Xunit;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>
/// The experiment's isolated settings file. The persisted shape and the
/// normalisers mirror src-tauri/src/settings.rs (PLAN §7 / S4) so a future
/// migration can read the same file.
/// </summary>
public class SettingsStoreTests
{
    [Theory]
    [InlineData("system", "system")]
    [InlineData("light", "light")]
    [InlineData("dark", "dark")]
    [InlineData("Dark", "system")]
    [InlineData("", "system")]
    [InlineData(null, "system")]
    public void Theme_names_normalise_the_same_way(string? input, string expected)
    {
        Assert.Equal(expected, ExperimentSettings.NormalizeTheme(input));
    }

    [Theory]
    [InlineData(-5, 1)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 5)]
    [InlineData(5, 5)]
    [InlineData(7, 10)]
    [InlineData(10, 10)]
    [InlineData(15, 30)]
    [InlineData(30, 30)]
    [InlineData(60, 30)]
    public void The_interval_snaps_upwards_to_one_of_the_four_offered_values(int input, int expected)
    {
        Assert.Equal(expected, ExperimentSettings.NormalizeInterval(input));
    }

    [Theory]
    [InlineData("deepseek", "deepseek")]
    [InlineData("kimi", "kimi")]
    [InlineData("", "kimi")]
    [InlineData("DeepSeek", "kimi")]
    [InlineData(null, "kimi")]
    public void Unknown_tab_names_normalise_to_kimi(string? input, string expected)
    {
        Assert.Equal(expected, ExperimentSettings.NormalizeTab(input));
    }

    [Fact]
    public void Missing_file_loads_defaults()
    {
        using var temp = new TempDir();
        ExperimentSettings settings = SettingsStore.Load(temp.Path);
        Assert.Equal("system", settings.Theme);
        Assert.Equal(5, settings.RefreshMinutes);
        Assert.False(settings.AutoStart);
        Assert.Equal("kimi", settings.ActiveTab);
    }

    [Fact]
    public void A_partial_file_keeps_the_present_fields_and_defaults_the_rest()
    {
        using var temp = new TempDir();
        File.WriteAllText(SettingsStore.FilePath(temp.Path),
            """{"Theme":"dark","RefreshMinutes":10,"AutoStart":true}""");

        ExperimentSettings settings = SettingsStore.Load(temp.Path);

        Assert.Equal("dark", settings.Theme);
        Assert.Equal(10, settings.RefreshMinutes);
        Assert.True(settings.AutoStart);
        Assert.Equal("kimi", settings.ActiveTab);
    }

    [Fact]
    public void Hand_edited_values_are_normalised_on_load()
    {
        using var temp = new TempDir();
        File.WriteAllText(SettingsStore.FilePath(temp.Path),
            """{"Theme":"neon","RefreshMinutes":2,"AutoStart":false,"ActiveTab":"nope"}""");

        ExperimentSettings settings = SettingsStore.Load(temp.Path);

        Assert.Equal("system", settings.Theme);
        Assert.Equal(5, settings.RefreshMinutes);
        Assert.Equal("kimi", settings.ActiveTab);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"Theme":"dark","RefreshMinutes":"5"}""")]
    [InlineData("""{"Theme":7}""")]
    public void A_corrupt_or_wrong_shape_file_falls_back_to_defaults(string body)
    {
        using var temp = new TempDir();
        File.WriteAllText(SettingsStore.FilePath(temp.Path), body);

        ExperimentSettings settings = SettingsStore.Load(temp.Path);

        Assert.Equal("system", settings.Theme);
        Assert.Equal(5, settings.RefreshMinutes);
        Assert.False(settings.AutoStart);
        Assert.Equal("kimi", settings.ActiveTab);
    }

    [Fact]
    public void Save_writes_pascal_case_fields_and_round_trips()
    {
        using var temp = new TempDir();
        var settings = new ExperimentSettings
        {
            Theme = "dark",
            RefreshMinutes = 10,
            AutoStart = true,
            ActiveTab = "deepseek",
        };

        Assert.True(SettingsStore.Save(temp.Path, settings));

        string json = File.ReadAllText(SettingsStore.FilePath(temp.Path));
        using (JsonDocument doc = JsonDocument.Parse(json))
        {
            JsonElement root = doc.RootElement;
            Assert.Equal("dark", root.GetProperty("Theme").GetString());
            Assert.Equal(10, root.GetProperty("RefreshMinutes").GetInt32());
            Assert.True(root.GetProperty("AutoStart").GetBoolean());
            Assert.Equal("deepseek", root.GetProperty("ActiveTab").GetString());
        }

        ExperimentSettings loaded = SettingsStore.Load(temp.Path);
        Assert.Equal(settings, loaded);
    }

    [Fact]
    public void Save_normalises_before_writing()
    {
        using var temp = new TempDir();
        var settings = new ExperimentSettings
        {
            Theme = "midnight",
            RefreshMinutes = 7,
            AutoStart = true,
            ActiveTab = "DeepSeek",
        };

        Assert.True(SettingsStore.Save(temp.Path, settings));

        ExperimentSettings loaded = SettingsStore.Load(temp.Path);
        Assert.Equal("system", loaded.Theme);
        Assert.Equal(10, loaded.RefreshMinutes);
        Assert.True(loaded.AutoStart);
        Assert.Equal("kimi", loaded.ActiveTab);
    }

    [Fact]
    public void Save_creates_the_directory_and_leaves_only_the_target_behind()
    {
        using var temp = new TempDir();
        string nested = Path.Combine(temp.Path, "state", "inner");

        Assert.True(SettingsStore.Save(nested, ExperimentSettings.Default));

        Assert.Equal(["settings.json"], Directory.GetFileSystemEntries(nested).Select(p => Path.GetFileName(p)!).ToArray());
    }

    [Fact]
    public void A_failed_save_leaves_the_previous_file_intact_and_no_temp_behind()
    {
        using var temp = new TempDir();
        string target = SettingsStore.FilePath(temp.Path);
        Assert.True(SettingsStore.Save(temp.Path, new ExperimentSettings { Theme = "light" }));

        // A directory sitting on the target's name makes the rename fail.
        using var blocked = new TempDir();
        Directory.CreateDirectory(SettingsStore.FilePath(blocked.Path));
        Assert.False(SettingsStore.Save(blocked.Path, new ExperimentSettings { Theme = "dark" }));
        Assert.Equal(["settings.json"],
            Directory.GetFileSystemEntries(blocked.Path).Select(p => Path.GetFileName(p)!).ToArray());

        // The healthy file is untouched by the failed write above.
        Assert.Equal("light", SettingsStore.Load(temp.Path).Theme);
    }

    [Fact]
    public void State_directory_is_isolated_from_the_shipped_app()
    {
        string fakeAppData = Path.Combine(Path.GetTempPath(), "fake-appdata");
        string resolved = SettingsStore.ResolveStateDirectory(name => name switch
        {
            "APPDATA" => fakeAppData,
            _ => null,
        });

        Assert.Equal(Path.Combine(fakeAppData, "QuotaTray-Avalonia"), resolved);
        Assert.NotEqual(Path.Combine(fakeAppData, "QuotaTray"), resolved);
    }

    [Fact]
    public void The_environment_override_wins_and_is_trimmed()
    {
        string fakeAppData = Path.Combine(Path.GetTempPath(), "fake-appdata");
        string overrideDir = Path.Combine(Path.GetTempPath(), "isolated-state");
        string resolved = SettingsStore.ResolveStateDirectory(name => name switch
        {
            SettingsStore.StateDirEnvironmentVariable => "  " + overrideDir + "  ",
            "APPDATA" => fakeAppData,
            _ => null,
        });

        Assert.Equal(overrideDir, resolved);
    }

    private sealed class TempDir : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "qt-settings-test-" + Guid.NewGuid().ToString("N"));

        public TempDir() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception)
            {
                // Best-effort cleanup.
            }
        }
    }
}
