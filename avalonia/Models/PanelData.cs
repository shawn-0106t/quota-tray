using System.Collections.Generic;
using QuotaTray.Avalonia.Core;

namespace QuotaTray.Avalonia.Models;

public enum ProviderTab
{
    Kimi,
    DeepSeek,
}

/// <summary>Debug sample states for the Kimi pane (S1 scope, kept for screenshots).</summary>
public enum KimiSampleState
{
    /// <summary>5-hour + Monthly row, cache/decode block, no wallet data — matches demo/ui-demo.html main-kimi.</summary>
    Managed,

    /// <summary>Managed layout with an active Extra-usage wallet (values from kimi_usages_managed_mixed.json).</summary>
    Wallet,

    /// <summary>Old plan: Weekly + 5-hour row (no Monthly).</summary>
    Legacy,

    /// <summary>No windows and no cache: neutral `--` placeholder.</summary>
    Empty,

    /// <summary>
    /// Weekly arriving beside 5-hour + Monthly (a managed response that also
    /// carries limit_7d): the primary pair on top plus the compact full-width
    /// Weekly secondary card below it (S12-FIX2 / review H-2).
    /// </summary>
    AllThree,
}

/// <summary>Debug sample states for the DeepSeek pane (S1 scope).</summary>
public enum DeepSeekSampleState
{
    /// <summary>Live balance plus four model rows and the month total.</summary>
    Four,

    /// <summary>Neither credential configured: neutral balance block, red usage hint, neutral Free stamp.</summary>
    NoKey,

    /// <summary>Live balance, usage fetch failed: red usage hint and red `Fetch failed` stamp.</summary>
    Error,
}

public sealed record QuotaWindowData(QuotaWindowKind Kind, double Percent, string? ResetText);

public sealed record CacheCellData(double? HitRatePercent, string Note);

public sealed record ExtraMonthlyData(double Percent, string Caption);

public sealed record KimiPanelData(
    string StampText,
    bool StampIsError,
    QuotaLayout Quota,
    IReadOnlyList<QuotaWindowData> Windows,
    bool ShowCache,
    CacheCellData? CacheWeek,
    CacheCellData? CacheToday,
    bool ShowSpeed,
    string SpeedText,
    string SpeedNote,
    string ExtraBalance,
    ExtraMonthlyData? ExtraMonthly,
    bool ShowCli,
    string CliVersion,
    bool CliUpdateAvailable);

public sealed record DeepSeekModelData(
    string Name,
    string MonthCost,
    double SharePercent,
    string TokensAndSep,
    string HitRateText,
    bool HitRateIsLow,
    string TodayText);

public sealed record DeepSeekPanelData(
    string StampText,
    bool StampIsError,
    string BalanceTotal,
    bool BalanceIsDanger,
    string BalanceStatus,
    bool BalanceStatusIsBad,
    string? BalanceDetail,
    IReadOnlyList<DeepSeekModelData>? Models,
    string? HintText,
    bool HintIsBad,
    string? SummaryLeft,
    string? SummaryRight);
