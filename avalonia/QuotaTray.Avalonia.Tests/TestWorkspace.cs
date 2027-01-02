using System.Xml.Linq;

namespace QuotaTray.Avalonia.Tests;

/// <summary>
/// Locates the Avalonia project sources above the test binaries so the style
/// and layout guard tests can read the real XAML / code-behind without a UI
/// runtime (the same files MSBuild compiles).
/// </summary>
internal static class TestWorkspace
{
    public static string AvaloniaDirectory { get; } = FindAvaloniaDirectory();

    public static string ReadText(string relativePath) => File.ReadAllText(Path.Combine(AvaloniaDirectory, relativePath));

    public static XDocument LoadXaml(string relativePath) => XDocument.Load(Path.Combine(AvaloniaDirectory, relativePath));

    private static string FindAvaloniaDirectory()
    {
        // <worktree>/avalonia/QuotaTray.Avalonia.Tests/bin/<cfg>/<tfm>/ -> walk up.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var nested = Path.Combine(dir.FullName, "avalonia", "Themes", "Styles.axaml");
            if (File.Exists(nested))
            {
                return Path.Combine(dir.FullName, "avalonia");
            }

            var direct = Path.Combine(dir.FullName, "Themes", "Styles.axaml");
            if (File.Exists(direct))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException("Themes/Styles.axaml was not found above " + AppContext.BaseDirectory);
    }
}
