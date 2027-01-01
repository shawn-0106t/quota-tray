using System;
using System.Collections.Generic;
using System.Linq;

namespace QuotaTray.Avalonia.Models;

/// <summary>
/// S1 sample data — inert, hand-written / demo-derived values only. No network,
/// no credentials, no real account data (S1 excludes probes; S3 replaces this
/// with real data).
///
/// Provenance:
///  - Kimi managed/legacy cache, decode and CLI values mirror the shipped
///    demo/ui-demo.html JS block (the same values the README screenshots show).
///  - The Kimi wallet state uses src-tauri/tests/fixtures/kimi_usages_managed_mixed.json:
///    booster_wallet.balance.amountLeft = 1000000000 (1e-8 yuan) -> ¥10.00,
///    monthlyUsed.priceInCents = 1200 -> ¥12.00, monthlyChargeLimit 10000 -> ¥100.00.
///  - DeepSeek four-model rows mirror demo/ui-demo.html (names, month tokens,
///    month cost, hit rate, today cost, balance block). Formatted through
///    TextFormat so the money/token/hit rules match src/format.ts.
/// </summary>
public static class SampleData
{
    public const string UpdatedStamp = "Updated 16:42";

    public static KimiPanelData Kimi(KimiSampleState state) => state switch
    {
        KimiSampleState.Managed => KimiManaged(walletActive: false),
        KimiSampleState.Wallet => KimiManaged(walletActive: true),
        KimiSampleState.Legacy => KimiLegacy(),
        KimiSampleState.Empty => KimiEmpty(),
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    public static DeepSeekPanelData DeepSeek(DeepSeekSampleState state) => state switch
    {
        DeepSeekSampleState.Four => DeepSeekFour(),
        DeepSeekSampleState.NoKey => DeepSeekNoKey(),
        DeepSeekSampleState.Error => DeepSeekError(),
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    private static KimiPanelData KimiManaged(bool walletActive)
    {
        var windows = new[]
        {
            new QuotaWindowData(QuotaWindowKind.FiveHour, 31, "Resets in 3h 33m"),
            new QuotaWindowData(QuotaWindowKind.Monthly, 12, "Resets in 17d 16h"),
        };

        return new KimiPanelData(
            StampText: UpdatedStamp,
            StampIsError: false,
            Quota: QuotaLayout.Compute(windows.Select(w => w.Kind)),
            Windows: windows,
            ShowCache: true,
            CacheWeek: new CacheCellData(99.5, "3,169 requests · scanned 16:42"),
            CacheToday: new CacheCellData(99.7, "807 requests"),
            ShowSpeed: true,
            SpeedText: "135.8 tok/s",
            SpeedNote: "First token 1.04 s · 3,166 calls",
            ExtraBalance: walletActive ? "¥10.00" : "No data",
            ExtraMonthly: walletActive
                ? new ExtraMonthlyData(12.0, "Used ¥12.00 this month / ¥100.00 limit")
                : null,
            CliVersion: "0.39.1",
            CliUpdateAvailable: true);
    }

    private static KimiPanelData KimiLegacy()
    {
        // Legacy plan: Weekly + 5-hour only. quotaLayout() keeps Weekly on the left.
        var windows = new[]
        {
            new QuotaWindowData(QuotaWindowKind.Weekly, 12, "Resets in 2d 18h"),
            new QuotaWindowData(QuotaWindowKind.FiveHour, 31, "Resets in 3h 33m"),
        };

        return new KimiPanelData(
            StampText: UpdatedStamp,
            StampIsError: false,
            Quota: QuotaLayout.Compute(windows.Select(w => w.Kind)),
            Windows: windows,
            ShowCache: true,
            CacheWeek: new CacheCellData(99.5, "3,169 requests · scanned 16:42"),
            CacheToday: new CacheCellData(99.7, "807 requests"),
            ShowSpeed: true,
            SpeedText: "135.8 tok/s",
            SpeedNote: "First token 1.04 s · 3,166 calls",
            ExtraBalance: "No data",
            ExtraMonthly: null,
            CliVersion: "0.39.1",
            CliUpdateAvailable: false);
    }

    private static KimiPanelData KimiEmpty() => new(
        StampText: "Not configured",
        StampIsError: false,
        Quota: QuotaLayout.Compute(null),
        Windows: Array.Empty<QuotaWindowData>(),
        ShowCache: false,
        CacheWeek: null,
        CacheToday: null,
        ShowSpeed: false,
        SpeedText: string.Empty,
        SpeedNote: string.Empty,
        ExtraBalance: "--",
        ExtraMonthly: null,
        CliVersion: "Not detected",
        CliUpdateAvailable: false);

    private static DeepSeekPanelData DeepSeekFour() => DeepSeekLive(
        // [name, month tokens, month cost (yuan), cache hit rate %, today cost (yuan)]
        new (string, double, double, double?, double)[]
        {
            ("DeepSeek-V4.1-Flash", 665_797_039, 28.50316864, 99.6, 4.531104),
            ("DeepSeek-V4.1-Pro", 184_200_311, 12.88204117, 71.3, 1.902244),
            ("DeepSeek-V3.2", 41_203_311, 2.13409922, 58.4, 0.301188),
            ("DeepSeek-V4.1-Reasoner-Pro-Max-Extended", 9_033_112, 0.88201133, null, 0.112004),
        },
        summaryLeft: "This month ¥44.40 · 897M tok",
        summaryRight: "today ¥6.85");

    private static DeepSeekPanelData DeepSeekError()
    {
        var live = DeepSeekLive(Array.Empty<(string, double, double, double?, double)>(), null, null);
        return live with
        {
            StampText = "Fetch failed",
            StampIsError = true,
            Models = null,
            HintText = "Usage fetch failed — retrying in 30s",
            HintIsBad = true,
        };
    }

    private static DeepSeekPanelData DeepSeekNoKey() => new(
        StampText: "Not configured",
        StampIsError: false,
        BalanceTotal: "--",
        BalanceIsDanger: false,
        BalanceStatus: "Not configured",
        BalanceStatusIsBad: false,
        BalanceDetail: "API key not set",
        Models: null,
        // PLAN §3.5 / T36: the usage row's no-user-token is the one documented
        // exception that still renders red; "Not configured" stays neutral.
        HintText: "Usage token not configured",
        HintIsBad: true,
        SummaryLeft: null,
        SummaryRight: null);

    private static DeepSeekPanelData DeepSeekLive(
        (string Name, double Tokens, double Cost, double? Hit, double Today)[] rows,
        string? summaryLeft,
        string? summaryRight)
    {
        var maxTokens = rows.Length == 0 ? 1d : rows.Max(r => r.Tokens);
        var models = rows.Select(r => new DeepSeekModelData(
                Name: r.Name,
                MonthCost: TextFormat.Money(r.Cost),
                SharePercent: Math.Min(100d, r.Tokens / maxTokens * 100d),
                TokensAndSep: TextFormat.Tokens(r.Tokens) + " tok · ",
                HitRateText: TextFormat.HitRate(r.Hit),
                HitRateIsLow: r.Hit is < 60d,
                TodayText: "today " + TextFormat.Money(r.Today)))
            .ToArray();

        return new DeepSeekPanelData(
            StampText: UpdatedStamp,
            StampIsError: false,
            BalanceTotal: "¥45.44",
            BalanceIsDanger: false,
            BalanceStatus: "Available",
            BalanceStatusIsBad: false,
            BalanceDetail: "Granted ¥0.00 · Topped up ¥45.44",
            Models: models.Length == 0 ? null : models,
            HintText: null,
            HintIsBad: false,
            SummaryLeft: summaryLeft,
            SummaryRight: summaryRight);
    }
}
