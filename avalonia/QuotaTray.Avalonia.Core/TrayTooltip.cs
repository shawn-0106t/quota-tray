namespace QuotaTray.Avalonia.Core;

/// <summary>
/// The real tray tooltip, assembled with the rules of
/// <c>src-tauri/src/tray.rs</c> and PLAN §5.3:
/// <code>
/// Quota Tray
/// Kimi 5h 31% · month 12%
/// DeepSeek ¥46.81
/// </code>
/// Three lines by default; each provider line carries its own
/// <c> (fetch failed)</c> suffix, so a dead Kimi fetch never hides a healthy
/// DeepSeek balance. An optional fourth line <c>Update &lt;version&gt; available</c>
/// appears only when a newer release with a known version is present (PLAN §5.4).
/// </summary>
public static class TrayTooltip
{
    public const string ProductName = "Quota Tray";
    public const string FailureSuffix = " (fetch failed)";
    public const string WindowSeparator = " · ";

    /// <summary>Compose the complete tooltip from the latest provider snapshots.</summary>
    public static string Compose(QuotaResult? kimi, DeepseekResult? deepseek, string? updateVersion = null) =>
        ComposeLines(KimiLine(kimi), DeepSeekLine(deepseek), updateVersion);

    /// <summary>Compose from already-rendered provider lines.</summary>
    public static string ComposeLines(string kimiLine, string deepseekLine, string? updateVersion = null)
    {
        string text = ProductName + "\n" + kimiLine + "\n" + deepseekLine;
        if (updateVersion is not null)
        {
            text += "\nUpdate " + updateVersion + " available";
        }

        return text;
    }

    /// <summary>
    /// The optional update line: only a known newer release (<paramref name="updateAvailable"/>
    /// with a non-null <paramref name="latestVersion"/>) adds it. A failed check
    /// never adds a line (PLAN §3.5 / §5.4).
    /// </summary>
    public static string? UpdateLine(bool updateAvailable, string? latestVersion) =>
        updateAvailable && latestVersion is not null ? "Update " + latestVersion + " available" : null;

    /// <summary>
    /// The Kimi line: only windows actually present, in the fixed order
    /// five-hour → week → month, rounded with <see cref="Formats.PercentText"/>;
    /// no windows at all reads <c>Kimi --</c>; a real failure (not
    /// <c>no-token</c>) appends the failure suffix.
    /// </summary>
    public static string KimiLine(QuotaResult? kimi)
    {
        if (kimi is null) return "Kimi --";

        List<string> parts = [];
        foreach (QuotaWindowKind kind in QuotaWindowKinds.TooltipOrder)
        {
            QuotaWindow? window = kimi.Windows.FirstOrDefault(w => w is not null && w.Kind == kind);
            if (window is not null)
            {
                parts.Add(QuotaWindowKinds.TooltipLabel(kind) + " " + Formats.PercentText(window.Percent) + "%");
            }
        }

        string text = parts.Count == 0 ? "Kimi --" : "Kimi " + string.Join(WindowSeparator, parts);
        if (kimi.IsFailure)
        {
            text += FailureSuffix;
        }

        return text;
    }

    /// <summary>
    /// The DeepSeek line: only the balance, in yuan with two decimals (a USD
    /// account uses <c>$</c>); no balance reads <c>DeepSeek --</c>; a real
    /// failure (not <c>no-api-key</c> / <c>no-user-token</c>) appends the suffix.
    /// </summary>
    public static string DeepSeekLine(DeepseekResult? deepseek)
    {
        if (deepseek is null) return "DeepSeek --";
        string text = deepseek.Balance is { } balance
            ? "DeepSeek " + Formats.FmtMoney(balance.Total, balance.Currency)
            : "DeepSeek --";
        if (deepseek.IsFailure)
        {
            text += FailureSuffix;
        }

        return text;
    }
}
