using System.Globalization;
using System.Text;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>
/// The inert, checked-in fixtures under src-tauri/tests/fixtures are copied
/// beside the test binary by the csproj; tests only read them.
/// </summary>
internal static class TestFixtures
{
    public static string Directory => Path.Combine(AppContext.BaseDirectory, "Fixtures");

    public static string Read(string name) =>
        File.ReadAllText(Path.Combine(Directory, name), Encoding.UTF8);

    /// <summary>Month fixtures carry the "@@TODAY@@" bait in days[]; substitute the local date like the Rust suite.</summary>
    public static string ReadMonth(string name) =>
        Read(name).Replace("@@TODAY@@", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal);
}
