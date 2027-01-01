namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Header stamp text and whether it paints as a failure (the <c>bad</c> class).
/// An empty <see cref="Text"/> means "no stamp": nothing has been fetched yet.
/// </summary>
public readonly record struct HeaderStamp(string Text, bool IsFailure);

/// <summary>
/// User-visible text derived from provider state, ported 1:1 from the decision
/// branches in <c>src/main.ts</c> (renderStamp, renderDeepseek, renderExtra,
/// modelRow, renderModels). Keeping them here means the Avalonia view models do
/// not re-derive the failure/configuration rules.
/// </summary>
public static class StatusTexts
{
    public const string NotConfigured = "Not configured";
    public const string FetchFailed = "Fetch failed";
    public const string ApiKeyNotSet = "API key not set";
    public const string UsageDriftHint =
        "Usage may be incomplete — the response format may have changed. Check for updates in Settings.";
    public const string NoUsageData = "No usage data this month";

    // ---- Header stamp (belongs to whichever provider tab is on screen) ----

    /// <summary>
    /// Kimi header stamp. <c>no-token</c> is "Not configured" (neutral); any
    /// other error is "Fetch failed" (red); otherwise the local
    /// "Updated HH:MM" / "Updated M/D HH:MM" stamp.
    /// </summary>
    public static HeaderStamp KimiHeader(QuotaResult? quota, DateTimeOffset now)
    {
        if (quota is null) return new HeaderStamp(string.Empty, false);
        if (quota.Error == ErrorCodes.NoToken) return new HeaderStamp(NotConfigured, false);
        if (quota.Error is not null) return new HeaderStamp(FetchFailed, true);
        return new HeaderStamp(Formats.FmtUpdated(quota.FetchedAt, now), false);
    }

    public static HeaderStamp KimiHeader(QuotaResult? quota) => KimiHeader(quota, DateTimeOffset.Now);

    /// <summary>
    /// DeepSeek header stamp: a real failure outranks "Not configured". "Not
    /// configured" needs BOTH halves to be configuration states
    /// (<c>no-api-key</c> + <c>no-user-token</c>); if either half is live the
    /// stamp dates the provider (each block carries its own hint). A null
    /// result renders no stamp.
    /// </summary>
    public static HeaderStamp DeepSeekHeader(DeepseekResult? deepseek, DateTimeOffset now)
    {
        if (deepseek is null) return new HeaderStamp(string.Empty, false);
        bool configured = IsConfiguredError(deepseek.BalanceError) && IsConfiguredError(deepseek.UsageError);
        if (!configured) return new HeaderStamp(FetchFailed, true);
        if (deepseek.BalanceError == ErrorCodes.NoApiKey && deepseek.UsageError == ErrorCodes.NoUserToken)
        {
            return new HeaderStamp(NotConfigured, false);
        }

        return new HeaderStamp(Formats.FmtUpdated(deepseek.FetchedAt, now), false);
    }

    public static HeaderStamp DeepSeekHeader(DeepseekResult? deepseek) => DeepSeekHeader(deepseek, DateTimeOffset.Now);

    /// <summary>
    /// The header's "configured" predicate: null, <c>no-api-key</c> and
    /// <c>no-user-token</c> are configuration states; anything else (including
    /// <c>no-token</c> if it ever appears on a DeepSeek result) is a failure.
    /// </summary>
    public static bool IsConfiguredError(string? code) =>
        code is null || code == ErrorCodes.NoApiKey || code == ErrorCodes.NoUserToken;

    // ---- DeepSeek balance block ----

    /// <summary>Status text for a balance error code (empty when there is no error).</summary>
    public static string BalanceStatus(string? code) => code switch
    {
        null => string.Empty,
        ErrorCodes.NoApiKey => NotConfigured,
        ErrorCodes.KeyInvalid => "Key invalid",
        ErrorCodes.RateLimited => "Rate limited",
        _ => FetchFailed,
    };

    /// <summary>
    /// Whether a balance error code is a failure (red). Configuration codes do
    /// not paint red. Mirrors <c>balanceErrorIsFailure</c> in main.ts.
    /// </summary>
    public static bool BalanceErrorIsFailure(string? code) =>
        code is not null
        && code != ErrorCodes.NoApiKey
        && code != ErrorCodes.NoUserToken
        && code != ErrorCodes.NoToken;

    /// <summary>
    /// Status line of the balance block: a live balance with no error reads
    /// "Available" / "Insufficient balance"; a live balance with an error code
    /// (last-good number after a failed refresh) names the error instead of
    /// claiming "Available"; no balance falls back to the error text.
    /// </summary>
    public static string BalanceLineStatus(DeepseekResult? result)
    {
        if (result?.Balance is { } balance)
        {
            return result.BalanceError is { } error
                ? BalanceStatus(error)
                : balance.IsAvailable ? "Available" : "Insufficient balance";
        }

        return BalanceStatus(result?.BalanceError);
    }

    /// <summary>Whether the balance block's status paints as a failure.</summary>
    public static bool BalanceLineIsBad(DeepseekResult? result)
    {
        if (result?.Balance is { } balance)
        {
            return result.BalanceError is { } error ? BalanceErrorIsFailure(error) : !balance.IsAvailable;
        }

        return BalanceErrorIsFailure(result?.BalanceError);
    }

    /// <summary>
    /// Secondary line under the balance: "Granted ¥.. · Topped up ¥.." while a
    /// balance exists; "API key not set" for <c>no-api-key</c>; otherwise empty.
    /// </summary>
    public static string BalanceLineDetail(DeepseekResult? result)
    {
        if (result?.Balance is { } balance)
        {
            return "Granted " + Formats.FmtMoney(balance.Granted, balance.Currency)
                   + " · Topped up " + Formats.FmtMoney(balance.ToppedUp, balance.Currency);
        }

        return result?.BalanceError == ErrorCodes.NoApiKey ? ApiKeyNotSet : string.Empty;
    }

    // ---- DeepSeek usage block ----

    /// <summary>
    /// One-line hint that replaces the whole usage block when a usage error is
    /// present (error wins even over a refilled last-good month).
    /// </summary>
    public static string UsageHint(string? code) => code switch
    {
        null => string.Empty,
        ErrorCodes.NoUserToken => "Usage token not configured",
        ErrorCodes.TokenExpired => "Usage token expired — sign in again to sync",
        ErrorCodes.RateLimited => "Usage was rate limited — retrying in 30s",
        _ => "Usage fetch failed — retrying in 30s",
    };

    /// <summary>Model display label: non-empty display name, else the raw id.</summary>
    public static string ModelName(ModelUsage model) =>
        string.IsNullOrEmpty(model.DisplayName) ? model.Model : model.DisplayName;

    /// <summary>Model row meta: <c>1.33M tok · cache 80%</c>.</summary>
    public static string ModelTokensMeta(ModelUsage model) =>
        Formats.FmtTokens(model.MonthTokens) + " tok · " + Formats.FmtHitRate(model.CacheHitRate);

    /// <summary>Model row right side: <c>today ¥0.35</c>.</summary>
    public static string ModelToday(ModelUsage model, string currency) =>
        "today " + Formats.FmtMoney(model.TodayCost, currency);

    /// <summary>Summary line: <c>This month ¥3.00 · 2.45M tok</c>.</summary>
    public static string SummaryText(UsageInfo usage, string currency) =>
        "This month " + Formats.FmtMoney(usage.MonthCost, currency) + " · " + Formats.FmtTokens(usage.MonthTokens) + " tok";

    /// <summary>Summary today: <c>today ¥0.43</c>.</summary>
    public static string SummaryTodayText(UsageInfo usage, string currency) =>
        "today " + Formats.FmtMoney(usage.TodayCost, currency);

    // ---- Kimi Extra Usage wallet ----

    /// <summary>
    /// Extra Usage balance text: <c>¥12.00</c> when ready, "No data" when the
    /// wallet is active but carries no readable balance, "Not activated" when
    /// the wallet is absent or gated off (PLAN §5.1).
    /// </summary>
    public static string ExtraBalance(ExtraInfo? extra)
    {
        if (extra is null) return "--";
        return extra.State switch
        {
            ExtraState.Ready => extra.BalanceCents is { } cents ? Formats.FmtYuan(cents) : "--",
            ExtraState.NoData => "No data",
            _ => "Not activated",
        };
    }

    /// <summary>
    /// Monthly spend line, or <c>null</c> when the bar is hidden: monthly
    /// charging must be enabled with a positive limit and a used amount.
    /// </summary>
    public static string? ExtraMonthlyText(ExtraInfo? extra)
    {
        if (extra is null || !extra.MonthlyEnabled) return null;
        if (extra.MonthlyUsedCents is not { } used || extra.MonthlyLimitCents is not { } limit || limit <= 0) return null;
        return "Used " + Formats.FmtYuan(used) + " this month / " + Formats.FmtYuan(limit) + " limit";
    }

    /// <summary>Clamped fill percentage for the monthly spend bar, or null when hidden.</summary>
    public static double? ExtraMonthlyPercent(ExtraInfo? extra)
    {
        if (extra is null || !extra.MonthlyEnabled) return null;
        if (extra.MonthlyUsedCents is not { } used || extra.MonthlyLimitCents is not { } limit || limit <= 0) return null;
        return Formats.ClampPercent((double)used / limit * 100.0);
    }
}
