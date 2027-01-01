namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Resolves which Quota Tray exe to probe. The path comes from the
/// <c>QUOTA_TRAY_PROBE_EXE</c> environment variable, optionally overridden by
/// an explicit value (for example a dev setting). No path is hard-coded.
/// </summary>
public static class ProbeLocator
{
    public const string EnvironmentVariable = "QUOTA_TRAY_PROBE_EXE";

    /// <summary>
    /// Explicit non-blank path wins; otherwise the environment variable; both
    /// blank means not configured (returns null). Whitespace around either value
    /// is trimmed. The path is returned verbatim otherwise — no shell expansion
    /// and no <c>%VAR%</c> expansion — and existence is checked by the client.
    /// </summary>
    public static string? Resolve(string? explicitPath = null, Func<string, string?>? getEnvironmentVariable = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            return explicitPath.Trim();
        }

        Func<string, string?> lookup = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
        string? fromEnvironment = lookup(EnvironmentVariable);
        return string.IsNullOrWhiteSpace(fromEnvironment) ? null : fromEnvironment.Trim();
    }
}
