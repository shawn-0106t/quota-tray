using QuotaTray.Avalonia.Core;
using QuotaTray.Avalonia.Models;
using Xunit;

namespace QuotaTray.Avalonia.Tests;

public class PanelDataFactoryTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 15, 0, 0, TimeSpan.FromHours(8));

    private static QuotaResult ManagedQuota(string? error = null, ExtraInfo? extra = null) => new()
    {
        Windows =
        [
            new QuotaWindow { Kind = QuotaWindowKind.FiveHour, Percent = 31, ResetAt = Now.AddHours(3).AddMinutes(33) },
            new QuotaWindow { Kind = QuotaWindowKind.Monthly, Percent = 12, ResetAt = Now.AddDays(17).AddHours(16) },
        ],
        Extra = extra ?? new ExtraInfo
        {
            State = ExtraState.Ready,
            BalanceCents = 1000,
            MonthlyEnabled = true,
            MonthlyUsedCents = 1200,
            MonthlyLimitCents = 10000,
        },
        FetchedAt = Now.AddMinutes(-5),
        Error = error,
    };

    private static ModelUsage Model(
        string id,
        string name,
        long tokens,
        double cost,
        double? hit,
        double today) => new()
    {
        Model = id,
        DisplayName = name,
        MonthTokens = tokens,
        MonthRequests = 10,
        MonthCost = cost,
        CacheHitRate = hit,
        TodayTokens = 1000,
        TodayCost = today,
    };

    private static DeepseekResult DeepSeekFull(
        IReadOnlyList<ModelUsage>? models = null,
        string currency = "CNY",
        bool suspect = false,
        string? balanceError = null,
        string? usageError = null,
        BalanceInfo? balance = null,
        UsageInfo? usage = null,
        bool withBalance = true)
    {
        models ??=
        [
            Model("deepseek-v4-pro", "V4 Pro", 4_000_000, 12.5, 59.9, 0.5),
            Model("deepseek-v4-flash", "V4 Flash", 2_000_000, 3.25, 60.0, 0.25),
        ];
        if (withBalance)
        {
            balance ??= new BalanceInfo
            {
                IsAvailable = true,
                Currency = currency,
                Total = 45.44,
                Granted = 0,
                ToppedUp = 45.44,
            };
        }
        usage ??= new UsageInfo
        {
            MonthTokens = models.Sum(m => m.MonthTokens),
            MonthRequests = models.Sum(m => m.MonthRequests),
            MonthCost = models.Sum(m => m.MonthCost),
            CacheHitRate = 60,
            TodayTokens = models.Sum(m => m.TodayTokens),
            TodayCost = models.Sum(m => m.TodayCost),
            UsageSuspect = suspect,
            ByModel = models,
        };
        return new DeepseekResult
        {
            Balance = balance,
            Usage = usage,
            BalanceError = balanceError,
            UsageError = usageError,
            FetchedAt = Now.AddMinutes(-5),
        };
    }

    [Fact]
    public void Kimi_live_maps_windows_wallet_and_stamp_without_inventing_aux_blocks()
    {
        var data = PanelDataFactory.FromKimi(ManagedQuota(), Now);

        Assert.Equal("Updated 14:55", data.StampText);
        Assert.False(data.StampIsError);
        Assert.False(data.Quota.Placeholder);
        Assert.Single(data.Quota.Rows);
        Assert.Equal(new[] { "5-hour", "Monthly" }, data.Quota.Rows[0].Select(c => c.Label));
        Assert.Equal(2, data.Windows.Count);
        Assert.Equal(31, data.Windows[0].Percent);
        Assert.Equal(Formats.FormatReset(Now.AddHours(3).AddMinutes(33), Now), data.Windows[0].ResetText);
        Assert.Equal("¥10.00", data.ExtraBalance);
        Assert.NotNull(data.ExtraMonthly);
        Assert.Equal(12.0, data.ExtraMonthly!.Percent);
        Assert.Equal("Used ¥12.00 this month / ¥100.00 limit", data.ExtraMonthly.Caption);
        // The probe has no cache/decode/CLI numbers: hide the rows instead of
        // filling them with stale or fabricated sample values.
        Assert.False(data.ShowCache);
        Assert.False(data.ShowSpeed);
        Assert.False(data.ShowCli);
        Assert.Null(data.CacheWeek);
        Assert.Null(data.CacheToday);
    }

    [Fact]
    public void Kimi_no_token_is_neutral_not_configured_with_placeholder()
    {
        var data = PanelDataFactory.FromKimi(QuotaResult.Failure("no-token", Now), Now);

        Assert.Equal("Not configured", data.StampText);
        Assert.False(data.StampIsError);
        Assert.True(data.Quota.Placeholder);
        Assert.Empty(data.Windows);
        Assert.Equal("--", data.ExtraBalance);
        Assert.Null(data.ExtraMonthly);
    }

    [Fact]
    public void Kimi_failure_is_red_fetch_failed_and_keeps_last_good_windows()
    {
        var last = ManagedQuota();
        var fresh = QuotaResult.Failure("token-expired", Now.AddMinutes(-5)).FillMissingFrom(last);
        var data = PanelDataFactory.FromKimi(fresh, Now);

        Assert.Equal("Fetch failed", data.StampText);
        Assert.True(data.StampIsError);
        Assert.False(data.Quota.Placeholder);
        Assert.Equal(2, data.Windows.Count);
        Assert.Equal("¥10.00", data.ExtraBalance);
    }

    [Fact]
    public void DeepSeek_live_maps_balance_models_summary_and_thresholds()
    {
        var (data, currency) = PanelDataFactory.FromDeepSeek(DeepSeekFull(), "CNY", Now);

        Assert.Equal("CNY", currency);
        Assert.Equal("Updated 14:55", data.StampText);
        Assert.False(data.StampIsError);
        Assert.Equal("¥45.44", data.BalanceTotal);
        Assert.False(data.BalanceIsDanger);
        Assert.Equal("Available", data.BalanceStatus);
        Assert.False(data.BalanceStatusIsBad);
        Assert.Equal("Granted ¥0.00 · Topped up ¥45.44", data.BalanceDetail);
        Assert.NotNull(data.Models);
        Assert.Equal(2, data.Models!.Count);

        var pro = data.Models[0];
        Assert.Equal("V4 Pro", pro.Name);
        Assert.Equal("¥12.50", pro.MonthCost);
        Assert.Equal(100.0, pro.SharePercent);
        Assert.Equal("4M tok · ", pro.TokensAndSep);
        Assert.Equal("cache 59.9%", pro.HitRateText);
        Assert.True(pro.HitRateIsLow);
        Assert.Equal("today ¥0.50", pro.TodayText);

        var flash = data.Models[1];
        Assert.Equal(50.0, flash.SharePercent);
        Assert.Equal("cache 60%", flash.HitRateText);
        Assert.False(flash.HitRateIsLow);

        Assert.Null(data.HintText);
        Assert.Equal("This month ¥15.75 · 6M tok", data.SummaryLeft);
        Assert.Equal("today ¥0.75", data.SummaryRight);
    }

    [Fact]
    public void DeepSeek_uses_the_account_currency_and_remembers_it_without_a_balance()
    {
        var usd = DeepSeekFull(currency: "USD");
        var (withBalance, currency) = PanelDataFactory.FromDeepSeek(usd, null, Now);
        Assert.Equal("USD", currency);
        Assert.Equal("$45.44", withBalance.BalanceTotal);
        Assert.Equal("$12.50", withBalance.Models![0].MonthCost);
        Assert.Equal("today $0.50", withBalance.Models[0].TodayText);
        Assert.Equal("This month $15.75 · 6M tok", withBalance.SummaryLeft);

        var usageOnly = DeepSeekFull(
            withBalance: false,
            balanceError: "no-api-key",
            usageError: null,
            models: [Model("deepseek-chat", "Chat", 1_000_000, 2.0, 80, 0.1)]);
        var (data, kept) = PanelDataFactory.FromDeepSeek(usageOnly, "USD", Now);
        Assert.Equal("USD", kept);
        Assert.Equal("--", data.BalanceTotal);
        Assert.Equal("Not configured", data.BalanceStatus);
        Assert.False(data.BalanceStatusIsBad);
        Assert.Equal("API key not set", data.BalanceDetail);
        Assert.Equal("$2.00", data.Models![0].MonthCost);
        Assert.Equal("Updated 14:55", data.StampText);
    }

    [Fact]
    public void DeepSeek_usage_error_replaces_models_and_summary_even_with_last_good_usage()
    {
        var result = DeepSeekFull(usageError: "token-expired");

        var (data, _) = PanelDataFactory.FromDeepSeek(result, "CNY", Now);

        Assert.Equal("Fetch failed", data.StampText);
        Assert.True(data.StampIsError);
        Assert.Null(data.Models);
        Assert.Null(data.SummaryLeft);
        Assert.Null(data.SummaryRight);
        Assert.Equal("Usage token expired — sign in again to sync", data.HintText);
        Assert.True(data.HintIsBad);
        // The balance half was healthy, so its own block is not painted red.
        Assert.Equal("Available", data.BalanceStatus);
        Assert.False(data.BalanceStatusIsBad);
    }

    [Fact]
    public void DeepSeek_both_halves_unconfigured_is_neutral_and_keeps_usage_hint()
    {
        var result = new DeepseekResult
        {
            BalanceError = "no-api-key",
            UsageError = "no-user-token",
            FetchedAt = Now.AddMinutes(-5),
        };

        var (data, _) = PanelDataFactory.FromDeepSeek(result, null, Now);

        Assert.Equal("Not configured", data.StampText);
        Assert.False(data.StampIsError);
        Assert.Equal("--", data.BalanceTotal);
        Assert.Equal("Not configured", data.BalanceStatus);
        Assert.False(data.BalanceStatusIsBad);
        Assert.Equal("API key not set", data.BalanceDetail);
        Assert.Equal("Usage token not configured", data.HintText);
        Assert.True(data.HintIsBad);
        Assert.Null(data.Models);
    }

    [Fact]
    public void DeepSeek_real_two_half_failure_is_red_and_uses_failure_texts()
    {
        var result = new DeepseekResult
        {
            BalanceError = "server-error",
            UsageError = "rate-limited",
            FetchedAt = Now.AddMinutes(-5),
        };

        var (data, _) = PanelDataFactory.FromDeepSeek(result, null, Now);

        Assert.Equal("Fetch failed", data.StampText);
        Assert.True(data.StampIsError);
        Assert.Equal("Fetch failed", data.BalanceStatus);
        Assert.True(data.BalanceStatusIsBad);
        Assert.Equal("Usage was rate limited — retrying in 30s", data.HintText);
    }

    [Fact]
    public void DeepSeek_suspect_month_shows_drift_hint_without_inventing_rows()
    {
        var (noRows, _) = PanelDataFactory.FromDeepSeek(DeepSeekFull(models: [], suspect: true), null, Now);
        Assert.Equal(StatusTexts.UsageDriftHint, noRows.HintText);
        Assert.False(noRows.HintIsBad);
        Assert.Null(noRows.Models);
        Assert.Null(noRows.SummaryLeft);
        Assert.False(noRows.StampIsError);
    }

    [Fact]
    public void DeepSeek_suspect_month_keeps_live_rows_and_summary_with_the_drift_line()
    {
        var models = new[] { Model("deepseek-v4-pro", "V4 Pro", 1_000_000, 2.5, 55, 0.2) };
        var (data, _) = PanelDataFactory.FromDeepSeek(DeepSeekFull(models: models, suspect: true), "CNY", Now);

        Assert.Equal(StatusTexts.UsageDriftHint, data.HintText);
        Assert.Single(data.Models!);
        Assert.NotNull(data.SummaryLeft);
    }

    [Fact]
    public void DeepSeek_empty_month_is_neutral_no_usage_data()
    {
        var (data, _) = PanelDataFactory.FromDeepSeek(DeepSeekFull(models: []), null, Now);

        Assert.Equal("No usage data this month", data.HintText);
        Assert.False(data.HintIsBad);
        Assert.Null(data.Models);
        Assert.Null(data.SummaryLeft);
    }

    [Fact]
    public void DeepSeek_rows_are_not_filtered_or_capped_a_second_time()
    {
        var models = Enumerable.Range(0, 7)
            .Select(i => Model($"model-{i}", $"Model {i}", 1_000_000 - i * 1000, 1.0, 80, 0.1))
            .ToArray();

        var (data, _) = PanelDataFactory.FromDeepSeek(DeepSeekFull(models: models), "CNY", Now);

        Assert.Equal(7, data.Models!.Count);
        Assert.Equal("Model 0", data.Models[0].Name);
        Assert.Equal("Model 6", data.Models[6].Name);
    }

    [Fact]
    public void Empty_helpers_are_placeholders_without_stamps()
    {
        var kimi = PanelDataFactory.EmptyKimi();
        Assert.Equal(string.Empty, kimi.StampText);
        Assert.True(kimi.Quota.Placeholder);
        Assert.Equal("--", kimi.ExtraBalance);

        var ds = PanelDataFactory.EmptyDeepSeek();
        Assert.Equal(string.Empty, ds.StampText);
        Assert.Equal("--", ds.BalanceTotal);
        Assert.Null(ds.Models);
        Assert.Null(ds.HintText);
    }
}
