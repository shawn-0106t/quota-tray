namespace QuotaTray.Avalonia.Core;

/// <summary>
/// DeepSeek account balance as serialized (camelCase): <c>isAvailable</c>,
/// <c>currency</c>, <c>total</c>, <c>granted</c>, <c>toppedUp</c>. Money is yuan.
/// </summary>
public sealed record BalanceInfo
{
    public bool IsAvailable { get; init; }
    public string Currency { get; init; } = "CNY";
    public double Total { get; init; }
    public double Granted { get; init; }
    public double ToppedUp { get; init; }
}

/// <summary>One model row of the monthly usage payload (camelCase wire shape).</summary>
public sealed record ModelUsage
{
    public string Model { get; init; } = string.Empty;

    /// <summary>
    /// Official /models name when known; otherwise the base static/derived name.
    /// The backend resolves this before printing JSON; the probe parser takes it
    /// as-is. Model ids are data — never filter or rename them against a list.
    /// </summary>
    public string DisplayName { get; init; } = string.Empty;

    public long MonthTokens { get; init; }
    public long MonthRequests { get; init; }

    /// <summary>Yuan; snapped to the console's 1e-8-yuan quantum by the raw parser.</summary>
    public double MonthCost { get; init; }

    /// <summary>Percent 0–100; <c>null</c> when the model has no prompt tokens at all.</summary>
    public double? CacheHitRate { get; init; }

    public long TodayTokens { get; init; }
    public double TodayCost { get; init; }
}

/// <summary>Aggregated DeepSeek usage as serialized in <c>--test-deepseek</c> output.</summary>
public sealed record UsageInfo
{
    public long MonthTokens { get; init; }
    public long MonthRequests { get; init; }
    public double MonthCost { get; init; }
    public double? CacheHitRate { get; init; }
    public long TodayTokens { get; init; }
    public double TodayCost { get; init; }

    /// <summary>
    /// Every aggregate is zero while the raw month body still carries positive
    /// values: the response shape may have moved (PLAN §6.4 layer 4). The pane
    /// shows the drift hint instead of a quiet month; numbers are never changed.
    /// </summary>
    public bool UsageSuspect { get; init; }

    /// <summary>
    /// The probe payload is already filtered and capped by the backend
    /// (<c>visible_models</c> at the fetch boundary): draw it as-is (PLAN §5.2).
    /// </summary>
    public IReadOnlyList<ModelUsage> ByModel { get; init; } = Array.Empty<ModelUsage>();

    /// <summary>
    /// Rows worth rendering: drop all-zero placeholder rows, sort by month cost
    /// descending (stable, so equal-cost rows keep response order), keep at most
    /// four. The raw parser leaves <see cref="ByModel"/> untouched; call this
    /// (or assign the returned list) when emulating the backend's fetch boundary.
    /// </summary>
    public IReadOnlyList<ModelUsage> VisibleModels() =>
        ByModel
            .Where(m => m.MonthTokens > 0
                        || m.MonthRequests > 0
                        || m.MonthCost > 0.0
                        || m.TodayTokens > 0
                        || m.TodayCost > 0.0)
            .OrderByDescending(m => m.MonthCost)
            .Take(4)
            .ToList();
}

/// <summary>Which halves of a DeepSeek result were carried over from the last-good payload.</summary>
public readonly record struct Refilled(bool Balance, bool Usage);

/// <summary>
/// DeepSeek balance + usage result, in the exact JSON shape
/// <c>--test-deepseek</c> prints: <c>balance</c>, <c>usage</c>,
/// <c>balanceError</c>, <c>usageError</c>, <c>fetchedAt</c>. The two halves fail
/// independently. Immutable; <see cref="FillMissingFrom"/> models the backend's
/// last-good refill.
/// </summary>
public sealed record DeepseekResult
{
    public BalanceInfo? Balance { get; init; }
    public UsageInfo? Usage { get; init; }
    public string? BalanceError { get; init; }
    public string? UsageError { get; init; }
    public DateTimeOffset FetchedAt { get; init; }

    /// <summary>A probe-level failure: both halves failed with the same code.</summary>
    public static DeepseekResult Failure(string error, DateTimeOffset? fetchedAt = null) => new()
    {
        Balance = null,
        Usage = null,
        BalanceError = error,
        UsageError = error,
        FetchedAt = fetchedAt ?? DateTimeOffset.Now,
    };

    public bool HasError => BalanceError is not null || UsageError is not null;

    /// <summary>
    /// A real fetch failure rather than a configuration state. <c>no-api-key</c>
    /// on the balance half and <c>no-user-token</c> on the usage half are "not
    /// configured"; any other code (an expired token included) is a failure.
    /// </summary>
    public bool IsFailure =>
        (BalanceError is not null && BalanceError != ErrorCodes.NoApiKey)
        || (UsageError is not null && UsageError != ErrorCodes.NoUserToken);

    /// <summary>
    /// Keep the last-known-good half on failure (PLAN §5.3). A half whose own
    /// error is a configuration state is never refilled. When nothing fresh
    /// arrived at all, the timestamp stays the last-good one (nothing was
    /// fetched, so the payload still describes the earlier fetch). Returns the
    /// updated result plus which halves were carried, so the caller can keep a
    /// carried usage half out of the cache (its "today" would be stale).
    ///
    /// Only a real failure merges: configuration states (<c>no-api-key</c> /
    /// <c>no-user-token</c>) and successful payloads are returned unchanged,
    /// the same effective rule as the backend's
    /// <c>if r.is_failure() { r.fill_missing_from(&l) }</c> in polling.rs.
    /// </summary>
    public (DeepseekResult Result, Refilled Refilled) FillMissingFrom(DeepseekResult? last)
    {
        if (last is null || !IsFailure) return (this, default);

        bool fresh = Balance is not null || Usage is not null;
        bool balanceBlocked = BalanceError == ErrorCodes.NoApiKey;
        bool usageBlocked = UsageError == ErrorCodes.NoUserToken;
        BalanceInfo? balance = Balance;
        UsageInfo? usage = Usage;
        bool refilledBalance = false;
        bool refilledUsage = false;

        if (balance is null && !balanceBlocked && last.Balance is not null)
        {
            balance = last.Balance;
            refilledBalance = true;
        }

        if (usage is null && !usageBlocked && last.Usage is not null)
        {
            usage = last.Usage;
            refilledUsage = true;
        }

        DateTimeOffset fetchedAt = fresh ? FetchedAt : last.FetchedAt;
        DeepseekResult result = this with { Balance = balance, Usage = usage, FetchedAt = fetchedAt };
        return (result, new Refilled(refilledBalance, refilledUsage));
    }
}
