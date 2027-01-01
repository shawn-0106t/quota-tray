namespace QuotaTray.Avalonia.Core;

/// <summary>The three Kimi quota windows PLAN §5.1 defines, in canonical order.</summary>
public enum QuotaWindowKind
{
    FiveHour,
    Weekly,
    Monthly,
}

/// <summary>Wire names, card labels and tray labels for the Kimi window kinds.</summary>
public static class QuotaWindowKinds
{
    /// <summary>The fixed order the tray tooltip names windows in.</summary>
    public static IReadOnlyList<QuotaWindowKind> TooltipOrder { get; } =
        [QuotaWindowKind.FiveHour, QuotaWindowKind.Weekly, QuotaWindowKind.Monthly];

    /// <summary>The snake_case name serialized by the backend (<c>five_hour</c>, ...).</summary>
    public static string WireName(QuotaWindowKind kind) => kind switch
    {
        QuotaWindowKind.FiveHour => "five_hour",
        QuotaWindowKind.Weekly => "weekly",
        QuotaWindowKind.Monthly => "monthly",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static bool TryParseWireName(string? value, out QuotaWindowKind kind)
    {
        switch (value)
        {
            case "five_hour":
                kind = QuotaWindowKind.FiveHour;
                return true;
            case "weekly":
                kind = QuotaWindowKind.Weekly;
                return true;
            case "monthly":
                kind = QuotaWindowKind.Monthly;
                return true;
            default:
                kind = default;
                return false;
        }
    }

    /// <summary>Fixed card label from <c>view.ts</c>: <c>5-hour</c> / <c>Weekly</c> / <c>Monthly</c>.</summary>
    public static string CardLabel(QuotaWindowKind kind) => kind switch
    {
        QuotaWindowKind.FiveHour => "5-hour",
        QuotaWindowKind.Weekly => "Weekly",
        QuotaWindowKind.Monthly => "Monthly",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Tray tooltip label from <c>tray.rs</c>: <c>5h</c> / <c>week</c> / <c>month</c>.</summary>
    public static string TooltipLabel(QuotaWindowKind kind) => kind switch
    {
        QuotaWindowKind.FiveHour => "5h",
        QuotaWindowKind.Weekly => "week",
        QuotaWindowKind.Monthly => "month",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}

/// <summary>
/// One Kimi quota window as serialized by <c>--test-fetch</c> and passed over
/// IPC: <c>{"kind":"five_hour","percent":31.0,"resetAt":"…"}</c>.
/// </summary>
public sealed record QuotaWindow
{
    public QuotaWindowKind Kind { get; init; }

    /// <summary>Percent used, 0–100 (a ratio times 100).</summary>
    public double Percent { get; init; }

    /// <summary>Reset instant; <c>null</c> means the countdown is simply absent.</summary>
    public DateTimeOffset? ResetAt { get; init; }
}

/// <summary>Serialized form of Kimi's Extra Usage wallet state.</summary>
public enum ExtraState
{
    NotActivated,
    NoData,
    Ready,
}

/// <summary>
/// Kimi Extra Usage wallet as serialized (camelCase): <c>state</c>,
/// <c>balanceCents</c>, <c>monthlyEnabled</c>, <c>monthlyUsedCents</c>,
/// <c>monthlyLimitCents</c>.
/// </summary>
public sealed record ExtraInfo
{
    public ExtraState State { get; init; } = ExtraState.NotActivated;
    public long? BalanceCents { get; init; }
    public bool MonthlyEnabled { get; init; }
    public long? MonthlyUsedCents { get; init; }
    public long? MonthlyLimitCents { get; init; }
}

/// <summary>
/// Kimi quota result, in the exact JSON shape <c>--test-fetch</c> prints
/// (<c>windows</c>, <c>extra</c>, <c>fetchedAt</c>, <c>error</c>). Immutable;
/// <see cref="FillMissingFrom"/> returns the snapshot the Tauri backend would
/// have produced via its in-place <c>fill_missing_from</c>.
/// </summary>
public sealed record QuotaResult
{
    public IReadOnlyList<QuotaWindow> Windows { get; init; } = Array.Empty<QuotaWindow>();
    public ExtraInfo? Extra { get; init; }
    public DateTimeOffset FetchedAt { get; init; }
    public string? Error { get; init; }

    /// <summary>A failure result with no windows and no wallet (like <c>QuotaResult::failed</c>).</summary>
    public static QuotaResult Failure(string error, DateTimeOffset? fetchedAt = null) => new()
    {
        Windows = Array.Empty<QuotaWindow>(),
        Extra = null,
        FetchedAt = fetchedAt ?? DateTimeOffset.Now,
        Error = error,
    };

    /// <summary>
    /// Is this a real failure rather than a configuration state?
    /// <c>no-token</c> is "not configured" (no "(fetch failed)", no 30 s retry);
    /// everything else, including <c>token-expired</c> and probe failures, is a failure.
    /// </summary>
    public bool IsFailure => Error is not null && Error != ErrorCodes.NoToken;

    /// <summary>
    /// On a real failure keep the last-known-good snapshot as a whole: windows,
    /// wallet and timestamp come from <paramref name="last"/>, while this
    /// result's error code stays. A success (and a <c>no-token</c> configuration
    /// state) is never merged, so a window a new plan no longer reports (for
    /// example Weekly) disappears on the first success instead of lingering.
    /// </summary>
    public QuotaResult FillMissingFrom(QuotaResult? last)
    {
        if (!IsFailure || last is null) return this;
        return this with { Windows = last.Windows, Extra = last.Extra, FetchedAt = last.FetchedAt };
    }
}
