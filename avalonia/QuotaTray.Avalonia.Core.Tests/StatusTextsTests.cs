using QuotaTray.Avalonia.Core;
using Xunit;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>
/// Header stamps and derived status texts, asserted against src/main.ts
/// (renderStamp, renderDeepseek, renderExtra, modelRow, renderModels).
/// </summary>
public class StatusTextsTests
{
    private static readonly TimeZoneInfo PlusEight = TimeZoneInfo.CreateCustomTimeZone(
        "Test+08", TimeSpan.FromHours(8), "Test+08", "Test+08");

    private static DateTimeOffset At(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, TimeSpan.FromHours(8));

    // ---- header stamp: Kimi ----

    [Fact]
    public void Kimi_header_maps_no_token_to_neutral_Not_configured_and_other_errors_to_red_Fetch_failed()
    {
        DateTimeOffset now = At(2026, 12, 6, 18, 30);
        Assert.Equal(new HeaderStamp("", false), StatusTexts.KimiHeader(null, now));
        Assert.Equal(new HeaderStamp("Not configured", false), StatusTexts.KimiHeader(new QuotaResult { Error = "no-token", FetchedAt = now }, now));
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.KimiHeader(new QuotaResult { Error = "parse-error", FetchedAt = now }, now));
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.KimiHeader(new QuotaResult { Error = "token-expired", FetchedAt = now }, now));
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.KimiHeader(new QuotaResult { Error = "probe-timeout", FetchedAt = now }, now));
        // Last-good windows + failure code: still the failure stamp.
        QuotaResult stale = new()
        {
            Windows = [new QuotaWindow { Kind = QuotaWindowKind.FiveHour, Percent = 10 }],
            Error = "HttpRequestException",
            FetchedAt = At(2026, 12, 6, 17, 0),
        };
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.KimiHeader(stale, now));
    }

    [Fact]
    public void Kimi_header_uses_the_local_updated_stamp_which_turns_date_prefix_cross_day()
    {
        DateTimeOffset now = At(2026, 12, 6, 18, 30);
        QuotaResult sameDay = new() { FetchedAt = At(2026, 12, 6, 18, 14) };
        string expectedSameDay = Formats.FmtUpdated(sameDay.FetchedAt, now);
        Assert.Equal(expectedSameDay, StatusTexts.KimiHeader(sameDay, now).Text);
        Assert.StartsWith("Updated ", expectedSameDay);
        Assert.DoesNotContain("/", expectedSameDay);
        Assert.False(StatusTexts.KimiHeader(sameDay, now).IsFailure);

        QuotaResult previous = new() { FetchedAt = At(2026, 12, 5, 23, 50) };
        HeaderStamp stamp = StatusTexts.KimiHeader(previous, now);
        // The stamp uses the machine's local zone (same rule as fmtUpdated).
        Assert.Equal(Formats.FmtUpdated(previous.FetchedAt, now), stamp.Text);
        Assert.NotEqual(stamp.Text, expectedSameDay);
        Assert.False(stamp.IsFailure);
    }

    // ---- header stamp: DeepSeek ----

    [Fact]
    public void DeepSeek_header_is_Not_configured_only_when_both_halves_are_configuration_states()
    {
        DateTimeOffset now = At(2026, 12, 6, 18, 30);
        Assert.Equal(new HeaderStamp("", false), StatusTexts.DeepSeekHeader(null, now));
        Assert.Equal(
            new HeaderStamp("Not configured", false),
            StatusTexts.DeepSeekHeader(new DeepseekResult { BalanceError = "no-api-key", UsageError = "no-user-token", FetchedAt = now }, now));
    }

    [Fact]
    public void A_real_DeepSeek_failure_outranks_Not_configured()
    {
        DateTimeOffset now = At(2026, 12, 6, 18, 30);
        // no-api-key + token-expired: the tray would say (fetch failed); the header must too.
        DeepseekResult expired = new() { BalanceError = "no-api-key", UsageError = "token-expired", FetchedAt = now };
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.DeepSeekHeader(expired, now));

        DeepseekResult balanceDead = new() { BalanceError = "network-error", UsageError = "no-user-token", FetchedAt = now };
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.DeepSeekHeader(balanceDead, now));

        // A probe-level failure on both halves is a real failure.
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.DeepSeekHeader(DeepseekResult.Failure("probe-timeout", now), now));

        // no-token is not a DeepSeek configuration code: the header's predicate
        // only treats no-api-key / no-user-token as configuration.
        DeepseekResult odd = new() { BalanceError = "no-token", UsageError = null, FetchedAt = now };
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.DeepSeekHeader(odd, now));
    }

    [Fact]
    public void DeepSeek_header_dates_the_provider_when_at_least_one_half_is_live()
    {
        DateTimeOffset now = At(2026, 12, 6, 18, 30);
        DateTimeOffset fetched = At(2026, 12, 6, 18, 14);
        string expectedSameDay = Formats.FmtUpdated(fetched, now);

        // Both halves live.
        var bothLive = new DeepseekResult { FetchedAt = fetched };
        Assert.Equal(new HeaderStamp(expectedSameDay, false), StatusTexts.DeepSeekHeader(bothLive, now));

        // Usage-only account (sign-in stores only the token): balance is no-api-key.
        var usageOnly = new DeepseekResult { BalanceError = "no-api-key", UsageError = null, FetchedAt = fetched };
        Assert.Equal(new HeaderStamp(expectedSameDay, false), StatusTexts.DeepSeekHeader(usageOnly, now));

        // Balance-only account: usage is no-user-token.
        var balanceOnly = new DeepseekResult { BalanceError = null, UsageError = "no-user-token", FetchedAt = fetched };
        Assert.Equal(new HeaderStamp(expectedSameDay, false), StatusTexts.DeepSeekHeader(balanceOnly, now));

        // Cross-day cache reuse shows the date.
        var staleCache = new DeepseekResult { FetchedAt = At(2026, 12, 5, 9, 5) };
        HeaderStamp stamp = StatusTexts.DeepSeekHeader(staleCache, now);
        Assert.Equal(Formats.FmtUpdated(staleCache.FetchedAt, now), stamp.Text);
        Assert.False(stamp.IsFailure);
    }

    // ---- DeepSeek balance block ----

    [Fact]
    public void Balance_status_texts_match_the_error_code_table()
    {
        Assert.Equal("", StatusTexts.BalanceStatus(null));
        Assert.Equal("Not configured", StatusTexts.BalanceStatus("no-api-key"));
        Assert.Equal("Key invalid", StatusTexts.BalanceStatus("key-invalid"));
        Assert.Equal("Rate limited", StatusTexts.BalanceStatus("rate-limited"));
        Assert.Equal("Fetch failed", StatusTexts.BalanceStatus("http-500"));
        Assert.Equal("Fetch failed", StatusTexts.BalanceStatus("network-error"));
        Assert.Equal("Fetch failed", StatusTexts.BalanceStatus("parse-error"));
        Assert.Equal("Fetch failed", StatusTexts.BalanceStatus("no-user-token"));
        // usageHintText lives in its own method and has its own "no-user-token" text.
    }

    [Fact]
    public void Balance_error_is_a_failure_except_configuration_codes()
    {
        Assert.False(StatusTexts.BalanceErrorIsFailure(null));
        Assert.False(StatusTexts.BalanceErrorIsFailure("no-api-key"));
        Assert.False(StatusTexts.BalanceErrorIsFailure("no-user-token"));
        Assert.False(StatusTexts.BalanceErrorIsFailure("no-token"));
        Assert.True(StatusTexts.BalanceErrorIsFailure("key-invalid"));
        Assert.True(StatusTexts.BalanceErrorIsFailure("token-expired"));
        Assert.True(StatusTexts.BalanceErrorIsFailure("rate-limited"));
        Assert.True(StatusTexts.BalanceErrorIsFailure("network-error"));
        Assert.True(StatusTexts.BalanceErrorIsFailure("probe-timeout"));
    }

    [Fact]
    public void Balance_line_status_prefers_the_live_balance_and_otherwise_names_the_error()
    {
        BalanceInfo live = new() { IsAvailable = true, Currency = "CNY", Total = 100 };
        Assert.Equal("Available", StatusTexts.BalanceLineStatus(new DeepseekResult { Balance = live }));
        Assert.False(StatusTexts.BalanceLineIsBad(new DeepseekResult { Balance = live }));

        BalanceInfo unavailable = live with { IsAvailable = false, Total = 0 };
        Assert.Equal("Insufficient balance", StatusTexts.BalanceLineStatus(new DeepseekResult { Balance = unavailable }));
        Assert.True(StatusTexts.BalanceLineIsBad(new DeepseekResult { Balance = unavailable }));

        // A last-good balance kept while the refresh failed names the error, not "Available".
        var stale = new DeepseekResult { Balance = live, BalanceError = "key-invalid" };
        Assert.Equal("Key invalid", StatusTexts.BalanceLineStatus(stale));
        Assert.True(StatusTexts.BalanceLineIsBad(stale));

        // A stale balance + non-failure error code: still not "Available"; neutral.
        var staleConfig = new DeepseekResult { Balance = live, BalanceError = "no-api-key" };
        Assert.Equal("Not configured", StatusTexts.BalanceLineStatus(staleConfig));
        Assert.False(StatusTexts.BalanceLineIsBad(staleConfig));

        // No balance: the error text drives the line.
        Assert.Equal("Not configured", StatusTexts.BalanceLineStatus(new DeepseekResult { BalanceError = "no-api-key" }));
        Assert.False(StatusTexts.BalanceLineIsBad(new DeepseekResult { BalanceError = "no-api-key" }));
        Assert.Equal("Fetch failed", StatusTexts.BalanceLineStatus(new DeepseekResult { BalanceError = "network-error" }));
        Assert.True(StatusTexts.BalanceLineIsBad(new DeepseekResult { BalanceError = "network-error" }));
        Assert.Equal("", StatusTexts.BalanceLineStatus(null));
        Assert.False(StatusTexts.BalanceLineIsBad(null));
    }

    [Fact]
    public void Balance_line_detail_ports_the_granted_topped_up_and_api_key_hint()
    {
        BalanceInfo balance = new() { IsAvailable = true, Currency = "CNY", Total = 100, Granted = 50, ToppedUp = 50 };
        Assert.Equal("Granted ¥50.00 · Topped up ¥50.00", StatusTexts.BalanceLineDetail(new DeepseekResult { Balance = balance }));
        Assert.Equal(
            "Granted $50.00 · Topped up $50.00",
            StatusTexts.BalanceLineDetail(new DeepseekResult { Balance = balance with { Currency = "USD" } }));
        Assert.Equal("API key not set", StatusTexts.BalanceLineDetail(new DeepseekResult { BalanceError = "no-api-key" }));
        Assert.Equal("", StatusTexts.BalanceLineDetail(new DeepseekResult { BalanceError = "token-expired" }));
        Assert.Equal("", StatusTexts.BalanceLineDetail(null));
    }

    // ---- DeepSeek usage hints ----

    [Fact]
    public void Usage_hint_texts_match_the_contract()
    {
        Assert.Equal("", StatusTexts.UsageHint(null));
        Assert.Equal("Usage token not configured", StatusTexts.UsageHint("no-user-token"));
        Assert.Equal("Usage token expired — sign in again to sync", StatusTexts.UsageHint("token-expired"));
        Assert.Equal("Usage was rate limited — retrying in 30s", StatusTexts.UsageHint("rate-limited"));
        Assert.Equal("Usage fetch failed — retrying in 30s", StatusTexts.UsageHint("server-error"));
        Assert.Equal("Usage fetch failed — retrying in 30s", StatusTexts.UsageHint("http-500"));
        Assert.Equal("Usage fetch failed — retrying in 30s", StatusTexts.UsageHint("probe-timeout"));
        Assert.Equal("Usage fetch failed — retrying in 30s", StatusTexts.UsageHint("no-api-key"));
    }

    // ---- DeepSeek model/summary texts ----

    [Fact]
    public void Model_and_summary_texts_match_the_panel_copy()
    {
        ModelUsage model = new()
        {
            Model = "deepseek-v4-pro",
            DisplayName = "V4 Pro",
            MonthTokens = 1_330_000,
            MonthRequests = 1200,
            MonthCost = 2.50,
            CacheHitRate = 80.0,
            TodayTokens = 17_500,
            TodayCost = 0.35,
        };
        Assert.Equal("V4 Pro", StatusTexts.ModelName(model));
        Assert.Equal("deepseek-v4-pro", StatusTexts.ModelName(model with { DisplayName = "" }));
        Assert.Equal("1.33M tok · cache 80%", StatusTexts.ModelTokensMeta(model));
        Assert.Equal("today ¥0.35", StatusTexts.ModelToday(model, "CNY"));
        Assert.Equal("today $0.35", StatusTexts.ModelToday(model, "USD"));

        ModelUsage noPrompt = model with { MonthTokens = 0, CacheHitRate = null };
        Assert.Equal("0 tok · cache --", StatusTexts.ModelTokensMeta(noPrompt));

        UsageInfo usage = new()
        {
            MonthTokens = 2_450_000,
            MonthRequests = 4200,
            MonthCost = 3.0,
            CacheHitRate = 200.0 / 3.0,
            TodayTokens = 27_000,
            TodayCost = 0.43,
        };
        Assert.Equal("This month ¥3.00 · 2.45M tok", StatusTexts.SummaryText(usage, "CNY"));
        Assert.Equal("This month $3.00 · 2.45M tok", StatusTexts.SummaryText(usage, "USD"));
        Assert.Equal("today ¥0.43", StatusTexts.SummaryTodayText(usage, "CNY"));
    }

    // ---- Kimi Extra Usage ----

    [Fact]
    public void Extra_balance_text_maps_the_three_wallet_states()
    {
        Assert.Equal("--", StatusTexts.ExtraBalance(null));
        Assert.Equal("Not activated", StatusTexts.ExtraBalance(new ExtraInfo()));
        Assert.Equal("Not activated", StatusTexts.ExtraBalance(new ExtraInfo { State = ExtraState.NotActivated, BalanceCents = 100 }));
        Assert.Equal("No data", StatusTexts.ExtraBalance(new ExtraInfo { State = ExtraState.NoData }));
        Assert.Equal("¥10.00", StatusTexts.ExtraBalance(new ExtraInfo { State = ExtraState.Ready, BalanceCents = 1000 }));
        Assert.Equal("--", StatusTexts.ExtraBalance(new ExtraInfo { State = ExtraState.Ready, BalanceCents = null }));
        Assert.Equal("-¥1.50", StatusTexts.ExtraBalance(new ExtraInfo { State = ExtraState.Ready, BalanceCents = -150 }));
    }

    [Fact]
    public void Extra_monthly_text_and_bar_are_shown_only_for_an_enabled_positive_limit()
    {
        ExtraInfo ready = new()
        {
            State = ExtraState.Ready,
            BalanceCents = 1000,
            MonthlyEnabled = true,
            MonthlyUsedCents = 1200,
            MonthlyLimitCents = 10000,
        };
        Assert.Equal("Used ¥12.00 this month / ¥100.00 limit", StatusTexts.ExtraMonthlyText(ready));
        Assert.Equal(12.0, StatusTexts.ExtraMonthlyPercent(ready));

        // Over-limit is clamped for the bar, but the text still shows the real numbers.
        ExtraInfo over = ready with { MonthlyUsedCents = 20000 };
        Assert.Equal("Used ¥200.00 this month / ¥100.00 limit", StatusTexts.ExtraMonthlyText(over));
        Assert.Equal(100.0, StatusTexts.ExtraMonthlyPercent(over));

        Assert.Null(StatusTexts.ExtraMonthlyText(null));
        Assert.Null(StatusTexts.ExtraMonthlyPercent(null));
        Assert.Null(StatusTexts.ExtraMonthlyText(ready with { MonthlyEnabled = false }));
        Assert.Null(StatusTexts.ExtraMonthlyPercent(ready with { MonthlyEnabled = false }));
        Assert.Null(StatusTexts.ExtraMonthlyText(ready with { MonthlyLimitCents = 0 }));
        Assert.Null(StatusTexts.ExtraMonthlyPercent(ready with { MonthlyLimitCents = 0 }));
        Assert.Null(StatusTexts.ExtraMonthlyText(ready with { MonthlyLimitCents = null }));
        Assert.Null(StatusTexts.ExtraMonthlyText(ready with { MonthlyUsedCents = null }));
    }

    [Fact]
    public void Constants_match_the_panel_copy()
    {
        Assert.Equal("Not configured", StatusTexts.NotConfigured);
        Assert.Equal("Fetch failed", StatusTexts.FetchFailed);
        Assert.Equal("Usage may be incomplete — the response format may have changed. Check for updates in Settings.", StatusTexts.UsageDriftHint);
        Assert.Equal("No usage data this month", StatusTexts.NoUsageData);
        Assert.Equal("API key not set", StatusTexts.ApiKeyNotSet);
    }
}
