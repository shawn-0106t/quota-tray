using QuotaTray.Avalonia.Core;
using Xunit;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>Tray tooltip composition, ported from tray.rs's tests (PLAN §5.3 / §5.4).</summary>
public class TrayTooltipTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 18, 0, 0, TimeSpan.FromHours(8));

    private static QuotaWindow Window(QuotaWindowKind kind, double percent) => new() { Kind = kind, Percent = percent };

    private static QuotaResult Quota(QuotaWindow[] windows, string? error = null) => new()
    {
        Windows = windows,
        Extra = null,
        FetchedAt = Now,
        Error = error,
    };

    private static DeepseekResult DeepSeek(BalanceInfo? balance = null, string? balanceError = null, string? usageError = null) => new()
    {
        Balance = balance,
        Usage = null,
        BalanceError = balanceError,
        UsageError = usageError,
        FetchedAt = Now,
    };

    // ---- update line ----

    [Fact]
    public void An_available_update_is_a_fourth_tooltip_line_only_with_a_known_version()
    {
        Assert.Equal("Update 1.0.8 available", TrayTooltip.UpdateLine(true, "1.0.8"));
        Assert.Null(TrayTooltip.UpdateLine(false, "1.0.7"));
        Assert.Null(TrayTooltip.UpdateLine(false, null));
        Assert.Null(TrayTooltip.UpdateLine(true, null));

        Assert.Equal(
            "Quota Tray\nKimi 5h 5% · month 2%\nDeepSeek ¥3.00\nUpdate 1.0.8 available",
            TrayTooltip.Compose(
                Quota([Window(QuotaWindowKind.FiveHour, 5.0), Window(QuotaWindowKind.Monthly, 2.0)]),
                DeepSeek(new BalanceInfo { Total = 3.0, Currency = "CNY" }),
                "1.0.8"));
        Assert.Equal(
            "Quota Tray\nKimi --\nDeepSeek --",
            TrayTooltip.Compose(null, null));
    }

    [Fact]
    public void ComposeLines_joins_provider_lines_and_optional_update_line()
    {
        Assert.Equal(
            "Quota Tray\nKimi 5h 5% · month 2%\nDeepSeek ¥3.00",
            TrayTooltip.ComposeLines("Kimi 5h 5% · month 2%", "DeepSeek ¥3.00"));
        Assert.Equal(
            "Quota Tray\nKimi --\nDeepSeek --\nUpdate 1.0.8 available",
            TrayTooltip.ComposeLines("Kimi --", "DeepSeek --", "1.0.8"));
    }

    // ---- Kimi line ----

    [Fact]
    public void Managed_tooltip_names_only_the_windows_that_exist()
    {
        QuotaResult current = Quota([Window(QuotaWindowKind.FiveHour, 5.0), Window(QuotaWindowKind.Monthly, 2.0)]);
        Assert.Equal("Kimi 5h 5% · month 2%", TrayTooltip.KimiLine(current));

        QuotaResult monthlyOnly = Quota([Window(QuotaWindowKind.Monthly, 2.0)]);
        Assert.Equal("Kimi month 2%", TrayTooltip.KimiLine(monthlyOnly));

        QuotaResult fiveOnly = Quota([Window(QuotaWindowKind.FiveHour, 31.0)]);
        Assert.Equal("Kimi 5h 31%", TrayTooltip.KimiLine(fiveOnly));
    }

    [Fact]
    public void Old_plan_can_show_three_windows_in_fixed_order_regardless_of_input_order()
    {
        QuotaResult old = Quota(
        [
            Window(QuotaWindowKind.Monthly, 3.0),
            Window(QuotaWindowKind.Weekly, 20.0),
            Window(QuotaWindowKind.FiveHour, 10.0),
        ]);
        Assert.Equal("Kimi 5h 10% · week 20% · month 3%", TrayTooltip.KimiLine(old));

        QuotaResult legacy = Quota([Window(QuotaWindowKind.Weekly, 20.0), Window(QuotaWindowKind.FiveHour, 10.0)]);
        Assert.Equal("Kimi 5h 10% · week 20%", TrayTooltip.KimiLine(legacy));
    }

    [Fact]
    public void Empty_or_failed_kimi_lines_keep_the_placeholder_and_suffix()
    {
        Assert.Equal("Kimi --", TrayTooltip.KimiLine(null));
        Assert.Equal("Kimi --", TrayTooltip.KimiLine(Quota([])));
        Assert.Equal("Kimi -- (fetch failed)", TrayTooltip.KimiLine(Quota([], "parse-error")));
        // no-token is a configuration state, not a failure: no suffix.
        Assert.Equal("Kimi --", TrayTooltip.KimiLine(Quota([], "no-token")));

        QuotaResult stale = Quota(
            [Window(QuotaWindowKind.FiveHour, 5.0), Window(QuotaWindowKind.Monthly, 2.0)],
            "HttpRequestException");
        Assert.Equal("Kimi 5h 5% · month 2% (fetch failed)", TrayTooltip.KimiLine(stale));

        // token-expired IS a failure (it keeps last-good numbers with the marker).
        QuotaResult expired = Quota([Window(QuotaWindowKind.FiveHour, 10.0)], "token-expired");
        Assert.Equal("Kimi 5h 10% (fetch failed)", TrayTooltip.KimiLine(expired));
    }

    [Fact]
    public void Kimi_tooltip_rounds_percentages_like_math_round()
    {
        Assert.Equal("Kimi 5h 32%", TrayTooltip.KimiLine(Quota([Window(QuotaWindowKind.FiveHour, 31.6)])));
        Assert.Equal("Kimi 5h 6% · month 0%", TrayTooltip.KimiLine(Quota(
            [Window(QuotaWindowKind.FiveHour, 5.5), Window(QuotaWindowKind.Monthly, 0.4)])));
    }

    [Fact]
    public void Duplicate_window_kinds_use_only_the_first_occurrence()
    {
        QuotaResult dup = Quota(
        [
            Window(QuotaWindowKind.FiveHour, 10.0),
            Window(QuotaWindowKind.FiveHour, 99.0),
        ]);
        Assert.Equal("Kimi 5h 10%", TrayTooltip.KimiLine(dup));
    }

    // ---- DeepSeek line ----

    [Fact]
    public void DeepSeek_line_uses_only_the_balance_with_two_decimals()
    {
        Assert.Equal("DeepSeek --", TrayTooltip.DeepSeekLine(null));
        Assert.Equal("DeepSeek ¥46.81", TrayTooltip.DeepSeekLine(DeepSeek(new BalanceInfo { Total = 46.81, Currency = "CNY" })));
        Assert.Equal("DeepSeek ¥3.00", TrayTooltip.DeepSeekLine(DeepSeek(new BalanceInfo { Total = 3.0 })));
        Assert.Equal("DeepSeek $3.00", TrayTooltip.DeepSeekLine(DeepSeek(new BalanceInfo { Total = 3.0, Currency = "USD" })));
        // The same JS toFixed rounding as the panel (0.125 -> 0.13).
        Assert.Equal("DeepSeek ¥0.13", TrayTooltip.DeepSeekLine(DeepSeek(new BalanceInfo { Total = 0.125 })));
    }

    [Fact]
    public void DeepSeek_failure_suffix_follows_is_failure_not_any_error()
    {
        // No balance, not configured: placeholder, no suffix.
        Assert.Equal("DeepSeek --", TrayTooltip.DeepSeekLine(DeepSeek(null, "no-api-key", "no-user-token")));
        // A real failure with no balance still gets the suffix.
        Assert.Equal("DeepSeek -- (fetch failed)", TrayTooltip.DeepSeekLine(DeepSeek(null, "network-error", "no-user-token")));
        // Last-good balance kept while the usage half failed.
        Assert.Equal(
            "DeepSeek ¥10.00 (fetch failed)",
            TrayTooltip.DeepSeekLine(DeepSeek(new BalanceInfo { Total = 10.0, Currency = "CNY" }, null, "token-expired")));
        // A configured-but-missing half is not a failure.
        Assert.Equal(
            "DeepSeek ¥10.00",
            TrayTooltip.DeepSeekLine(DeepSeek(new BalanceInfo { Total = 10.0, Currency = "CNY" }, null, "no-user-token")));
        // A probe failure has both halves failed and the last-good balance still shows.
        Assert.Equal(
            "DeepSeek ¥10.00 (fetch failed)",
            TrayTooltip.DeepSeekLine(DeepSeek(new BalanceInfo { Total = 10.0, Currency = "CNY" }, "probe-timeout", "probe-timeout")));
    }

    // ---- full tooltip ----

    [Fact]
    public void One_provider_failing_never_hides_the_other_providers_line()
    {
        QuotaResult kimi = Quota([Window(QuotaWindowKind.FiveHour, 5.0), Window(QuotaWindowKind.Monthly, 2.0)], "HttpRequestException");
        DeepseekResult deepseek = DeepSeek(new BalanceInfo { Total = 46.81, Currency = "CNY" });
        Assert.Equal(
            "Quota Tray\nKimi 5h 5% · month 2% (fetch failed)\nDeepSeek ¥46.81",
            TrayTooltip.Compose(kimi, deepseek));

        Assert.Equal(
            "Quota Tray\nKimi --\nDeepSeek ¥46.81",
            TrayTooltip.Compose(Quota([], "no-token"), deepseek));

        Assert.Equal(
            "Quota Tray\nKimi 5h 31% · month 12%\nDeepSeek --",
            TrayTooltip.Compose(
                Quota([Window(QuotaWindowKind.FiveHour, 31.0), Window(QuotaWindowKind.Monthly, 12.0)]),
                DeepSeek(null, "no-api-key", "no-user-token")));
    }
}
