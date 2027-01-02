using System;
using System.Collections.Generic;
using System.Linq;
using QuotaTray.Avalonia.Core;

namespace QuotaTray.Avalonia.Models;

/// <summary>
/// Turns Core provider results into the display records the existing panes
/// render. Live mode mirrors src/main.ts's decision branches and never invents
/// data for blocks the probe does not supply: Kimi cache, decode and CLI rows
/// stay hidden, while wallet, quota windows, DeepSeek balance/usage and every
/// status string come from Core's tested formatters and rules.
/// </summary>
public static class PanelDataFactory
{
    public static KimiPanelData EmptyKimi() => new(
        StampText: string.Empty,
        StampIsError: false,
        Quota: QuotaLayouts.Build(null),
        Windows: Array.Empty<QuotaWindowData>(),
        ShowCache: false,
        CacheWeek: null,
        CacheToday: null,
        ShowSpeed: false,
        SpeedText: string.Empty,
        SpeedNote: string.Empty,
        ExtraBalance: StatusTexts.ExtraBalance(null),
        ExtraMonthly: null,
        ShowCli: false,
        CliVersion: string.Empty,
        CliUpdateAvailable: false);

    public static DeepSeekPanelData EmptyDeepSeek() => new(
        StampText: string.Empty,
        StampIsError: false,
        BalanceTotal: "--",
        BalanceIsDanger: false,
        BalanceStatus: string.Empty,
        BalanceStatusIsBad: false,
        BalanceDetail: null,
        Models: null,
        HintText: null,
        HintIsBad: false,
        SummaryLeft: null,
        SummaryRight: null);

    public static KimiPanelData FromKimi(QuotaResult? quota, DateTimeOffset now)
    {
        if (quota is null)
        {
            return EmptyKimi();
        }

        var header = StatusTexts.KimiHeader(quota, now);
        var layout = QuotaLayouts.Build(quota.Windows);
        var windows = quota.Windows
            .Select(w => new QuotaWindowData(w.Kind, w.Percent, Formats.FormatReset(w.ResetAt, now)))
            .ToArray();
        var monthlyText = StatusTexts.ExtraMonthlyText(quota.Extra);
        var monthlyPercent = StatusTexts.ExtraMonthlyPercent(quota.Extra);
        var monthly = monthlyText is not null && monthlyPercent is { } pct
            ? new ExtraMonthlyData(pct, monthlyText)
            : null;

        return new KimiPanelData(
            StampText: header.Text,
            StampIsError: header.IsFailure,
            Quota: layout,
            Windows: windows,
            ShowCache: false,
            CacheWeek: null,
            CacheToday: null,
            ShowSpeed: false,
            SpeedText: string.Empty,
            SpeedNote: string.Empty,
            ExtraBalance: StatusTexts.ExtraBalance(quota.Extra),
            ExtraMonthly: monthly,
            ShowCli: false,
            CliVersion: string.Empty,
            CliUpdateAvailable: false);
    }

    /// <summary>
    /// Maps a DeepSeek snapshot. <paramref name="currency"/> is the account
    /// currency to keep for the usage rows when the balance half is absent;
    /// the caller carries it across refreshes just like main.ts's lastCurrency.
    /// </summary>
    public static (DeepSeekPanelData Data, string Currency) FromDeepSeek(
        DeepseekResult? result,
        string? lastCurrency,
        DateTimeOffset now)
    {
        var currency = result?.Balance?.Currency ?? lastCurrency ?? "CNY";
        if (result is null)
        {
            return (EmptyDeepSeek(), currency);
        }

        var header = StatusTexts.DeepSeekHeader(result, now);
        var balance = result.Balance;
        var total = balance is null ? "--" : Formats.FmtMoney(balance.Total, balance.Currency);
        var totalDanger = balance is not null && Formats.IsLowBalance(balance.Total, balance.IsAvailable);
        var status = StatusTexts.BalanceLineStatus(result);
        var statusBad = StatusTexts.BalanceLineIsBad(result);
        var detail = StatusTexts.BalanceLineDetail(result);

        IReadOnlyList<DeepSeekModelData>? models = null;
        string? hint = null;
        var hintBad = false;
        string? summaryLeft = null;
        string? summaryRight = null;

        if (result.UsageError is { } usageError)
        {
            // Error first: replaces the whole usage block, even over last-good data.
            hint = StatusTexts.UsageHint(usageError);
            hintBad = true;
        }
        else if (result.Usage is { } usage)
        {
            var drift = usage.UsageSuspect ? StatusTexts.UsageDriftHint : null;
            // The probe payload is already pre-filtered at the backend fetch
            // boundary; render ByModel as-is (never filter a second time).
            var rows = usage.ByModel;
            if (rows.Count == 0)
            {
                hint = drift ?? StatusTexts.NoUsageData;
                hintBad = false;
            }
            else
            {
                hint = drift;
                hintBad = false;
                var maxTokens = Math.Max(1L, rows.Max(m => m.MonthTokens));
                models = rows.Select(m => new DeepSeekModelData(
                        Name: StatusTexts.ModelName(m),
                        MonthCost: Formats.FmtMoney(m.MonthCost, currency),
                        SharePercent: Formats.ClampPercent(m.MonthTokens * 100.0 / maxTokens),
                        TokensAndSep: Formats.FmtTokens(m.MonthTokens) + " tok · ",
                        HitRateText: Formats.FmtHitRate(m.CacheHitRate),
                        HitRateIsLow: Formats.IsLowCacheHit(m.CacheHitRate),
                        TodayText: StatusTexts.ModelToday(m, currency)))
                    .ToArray();
                summaryLeft = StatusTexts.SummaryText(usage, currency);
                summaryRight = StatusTexts.SummaryTodayText(usage, currency);
            }
        }

        var data = new DeepSeekPanelData(
            StampText: header.Text,
            StampIsError: header.IsFailure,
            BalanceTotal: total,
            BalanceIsDanger: totalDanger,
            BalanceStatus: status,
            BalanceStatusIsBad: statusBad,
            BalanceDetail: string.IsNullOrEmpty(detail) ? null : detail,
            Models: models,
            HintText: hint,
            HintIsBad: hintBad,
            SummaryLeft: summaryLeft,
            SummaryRight: summaryRight);
        return (data, currency);
    }
}
