using QuotaTray.Avalonia.Core;
using Xunit;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>
/// Pure formatting/threshold rules. Ported from tests/frontend/format.test.ts
/// plus the JS rounding traps pinned by tray.rs's money() comment.
/// </summary>
public class FormatsTests
{
    private static readonly TimeZoneInfo PlusEight = TimeZoneInfo.CreateCustomTimeZone(
        "Test+08", TimeSpan.FromHours(8), "Test+08", "Test+08");

    // ---- fmtTokens ----

    [Fact]
    public void FmtTokens_switches_to_M_at_the_rounded_boundary()
    {
        Assert.Equal("999.9K", Formats.FmtTokens(999_949));
        Assert.Equal("1M", Formats.FmtTokens(999_950));
        Assert.Equal("1M", Formats.FmtTokens(1_000_000));
        Assert.Equal("1M", Formats.FmtTokens(999_999));
    }

    [Fact]
    public void FmtTokens_keeps_at_most_two_decimals_and_drops_trailing_zeros()
    {
        Assert.Equal("1.33M", Formats.FmtTokens(1_330_000));
        Assert.Equal("1.5K", Formats.FmtTokens(1_500));
        Assert.Equal("284K", Formats.FmtTokens(284_000));
        Assert.Equal("1K", Formats.FmtTokens(1_000));
        Assert.Equal("100K", Formats.FmtTokens(100_000));
        Assert.Equal("10M", Formats.FmtTokens(10_000_000));
        Assert.Equal("96", Formats.FmtTokens(96));
        Assert.Equal("0", Formats.FmtTokens(0));
        Assert.Equal("999", Formats.FmtTokens(999));
        Assert.Equal("-1", Formats.FmtTokens(-1));
        Assert.Equal("1.23M", Formats.FmtTokens(1_234_567));
        Assert.Equal("12.35M", Formats.FmtTokens(12_345_678));
    }

    // ---- fmtMoney / fmtYuan ----

    [Fact]
    public void FmtMoney_is_yuan_two_decimals_always_with_the_USD_symbol()
    {
        Assert.Equal("¥3.00", Formats.FmtMoney(3));
        Assert.Equal("¥0.00", Formats.FmtMoney(0));
        Assert.Equal("¥3.50", Formats.FmtMoney(3.5));
        Assert.Equal("¥49.52", Formats.FmtMoney(49.52));
        Assert.Equal("$3.00", Formats.FmtMoney(3, "USD"));
        // Currency matching is exact, like src/format.ts and tray.rs.
        Assert.Equal("¥3.00", Formats.FmtMoney(3, "usd"));
        Assert.Equal("¥3.00", Formats.FmtMoney(3, "EUR"));
        // The symbol comes first, the sign after it (fmtMoney = symbol + toFixed).
        Assert.Equal("¥-3.00", Formats.FmtMoney(-3));
    }

    [Fact]
    public void FmtMoney_rounds_like_JavaScript_toFixed_not_like_default_CSharp_rounding()
    {
        // JS toFixed rounds the exact binary value: ties-to-even never enters.
        Assert.Equal("¥1.00", Formats.FmtMoney(1.005));   // binary 1.00499999…
        Assert.Equal("¥0.13", Formats.FmtMoney(0.125));   // exact half -> larger candidate
        Assert.Equal("¥2.67", Formats.FmtMoney(2.675));   // binary 2.67499999…
        Assert.Equal("¥1.33", Formats.FmtMoney(1.335));
        Assert.Equal("¥1.34", Formats.FmtMoney(1.345));
        Assert.Equal("¥0.01", Formats.FmtMoney(0.005));
        Assert.Equal("¥1.01", Formats.FmtMoney(1.015));
        Assert.Equal("¥3.14", Formats.FmtMoney(3.14159));
        Assert.Equal("¥100.56", Formats.FmtMoney(100.555));
        Assert.Equal("¥-1.00", Formats.FmtMoney(-1.005));
        Assert.Equal("¥-0.00", Formats.FmtMoney(-0.0001));
        Assert.Equal("$0.13", Formats.FmtMoney(0.125, "USD"));
        // JS exact-binary toFixed: (0.015).toFixed(2) is "0.01", while Rust's
        // (x * 100).round() / 100 two-step gives 0.02. Core follows src/format.ts
        // (the panel), so the tooltip and the panel agree; see core-api.md.
        Assert.Equal("¥0.01", Formats.FmtMoney(0.015));
        Assert.Equal("¥0.04", Formats.FmtMoney(0.045));
    }

    [Fact]
    public void FmtYuan_is_cents_two_decimals_always_and_keeps_the_sign_outside_the_symbol()
    {
        Assert.Equal("¥0.00", Formats.FmtYuan(0));
        Assert.Equal("¥3.00", Formats.FmtYuan(300));
        Assert.Equal("¥12.34", Formats.FmtYuan(1234));
        Assert.Equal("-¥1.50", Formats.FmtYuan(-150));
        Assert.Equal("¥0.05", Formats.FmtYuan(5));
        Assert.Equal("-¥0.05", Formats.FmtYuan(-5));
        // long.MinValue must not overflow the sign handling.
        Assert.Equal("-¥92233720368547758.08", Formats.FmtYuan(long.MinValue));
        Assert.Equal("¥92233720368547758.07", Formats.FmtYuan(long.MaxValue));
    }

    // ---- hit rate / pct / count / clamp ----

    [Fact]
    public void FmtHitRate_drops_a_trailing_dot_zero_but_keeps_real_decimals()
    {
        Assert.Equal("cache --", Formats.FmtHitRate(null));
        Assert.Equal("cache 80%", Formats.FmtHitRate(80));
        Assert.Equal("cache 80.5%", Formats.FmtHitRate(80.5));
        Assert.Equal("cache 60%", Formats.FmtHitRate(60));
        Assert.Equal("cache 0%", Formats.FmtHitRate(0));
        Assert.Equal("cache 100%", Formats.FmtHitRate(100));
        // (80.55).toFixed(1) is "80.5" in JS because the binary value is just below.
        Assert.Equal("cache 80.5%", Formats.FmtHitRate(80.55));
        // (59.95).toFixed(1) is "60.0" in JS (the binary value is just above), then ".0" drops.
        Assert.Equal("cache 60%", Formats.FmtHitRate(59.95));
        Assert.Equal("cache 59.9%", Formats.FmtHitRate(59.94));
        Assert.Equal("cache 100%", Formats.FmtHitRate(99.95));
    }

    [Fact]
    public void FmtPct_is_one_decimal_with_no_trailing_zero_and_null_when_unknown()
    {
        Assert.Equal("99.4", Formats.FmtPct(99.4));
        Assert.Equal("100", Formats.FmtPct(100));
        Assert.Equal("0", Formats.FmtPct(0));
        Assert.Equal("80.5", Formats.FmtPct(80.55));
        Assert.Null(Formats.FmtPct(null));
    }

    [Fact]
    public void FmtCount_uses_an_en_US_thousands_separator()
    {
        Assert.Equal("3,097", Formats.FmtCount(3097));
        Assert.Equal("0", Formats.FmtCount(0));
        Assert.Equal("1,234,567", Formats.FmtCount(1_234_567));
        Assert.Equal("-1,234", Formats.FmtCount(-1234));
    }

    [Fact]
    public void ClampPercent_keeps_bars_inside_the_track()
    {
        Assert.Equal(0, Formats.ClampPercent(-5));
        Assert.Equal(100, Formats.ClampPercent(105));
        Assert.Equal(42, Formats.ClampPercent(42));
        Assert.Equal(double.NaN, Formats.ClampPercent(double.NaN));
    }

    [Fact]
    public void PercentText_matches_JavaScript_Math_round()
    {
        Assert.Equal("32", Formats.PercentText(31.6));
        Assert.Equal("5", Formats.PercentText(4.5));
        Assert.Equal("6", Formats.PercentText(5.5));
        Assert.Equal("3", Formats.PercentText(2.5));
        Assert.Equal("0", Formats.PercentText(0.4));
        Assert.Equal("0", Formats.PercentText(-0.4));
        Assert.Equal("0", Formats.PercentText(-0.5));      // JS Math.round(-0.5) is -0 -> "0"
        Assert.Equal("-1", Formats.PercentText(-1.5));
        Assert.Equal("0", Formats.PercentText(0.49999999999999994));
        Assert.Equal("100", Formats.PercentText(100));
        Assert.Equal("NaN", Formats.PercentText(double.NaN));
        Assert.Equal("Infinity", Formats.PercentText(double.PositiveInfinity));
    }

    // ---- thresholds ----

    [Fact]
    public void Thresholds_match_the_PLAN_contract_and_the_boundary_is_inclusive()
    {
        Assert.Equal(10, Formats.LowBalanceYuan);
        Assert.Equal(60, Formats.LowCacheHit);

        Assert.False(Formats.IsLowBalance(100, true));
        Assert.False(Formats.IsLowBalance(10, true));
        Assert.True(Formats.IsLowBalance(9.99, true));
        Assert.True(Formats.IsLowBalance(0, true));
        Assert.True(Formats.IsLowBalance(-1, true));
        Assert.False(Formats.IsLowBalance(double.NaN, true));
        // An unavailable account is red whatever the number says.
        Assert.True(Formats.IsLowBalance(100, false));

        Assert.False(Formats.IsLowCacheHit(60));
        Assert.True(Formats.IsLowCacheHit(59.9));
        Assert.False(Formats.IsLowCacheHit(null));
        Assert.False(Formats.IsLowCacheHit(double.NaN));
        Assert.True(Formats.IsLowCacheHit(0));
        Assert.True(Formats.IsLowCacheHit(-0.1));
        Assert.False(Formats.IsLowCacheHit(double.PositiveInfinity));
    }

    // ---- reset countdown ----

    [Fact]
    public void FormatReset_counts_down_in_days_hours_and_minutes()
    {
        DateTimeOffset now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal("Resets in 2d 18h", Formats.FormatReset(now.AddSeconds((2 * 86400) + (18 * 3600)), now));
        Assert.Equal("Resets in 3h 33m", Formats.FormatReset(now.AddSeconds((3 * 3600) + (33 * 60)), now));
        Assert.Equal("Resets in 5m", Formats.FormatReset(now.AddMinutes(5), now));
        Assert.Equal("Resets in 23h 59m", Formats.FormatReset(now.AddDays(1).AddMinutes(-1), now));
        Assert.Equal("Resets in 1d 0h", Formats.FormatReset(now.AddDays(1), now));
        // Under a minute still reads as one minute, never "Resets in 0m".
        Assert.Equal("Resets in 1m", Formats.FormatReset(now.AddSeconds(30), now));
        Assert.Equal("Resets in 1m", Formats.FormatReset(now.AddMilliseconds(500), now));
        Assert.Equal("Resets in 1m", Formats.FormatReset(now, now));
        Assert.Equal("Resets soon", Formats.FormatReset(now.AddMilliseconds(-1), now));
        Assert.Equal("Resets soon", Formats.FormatReset(now.AddSeconds(-1000), now));
    }

    [Fact]
    public void FormatReset_accepts_wire_strings_nulls_and_rejects_garbage()
    {
        DateTimeOffset now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal("Resets in 5m", Formats.FormatReset("2026-12-06T12:05:00Z", now));
        Assert.Equal("Resets in 5m", Formats.FormatReset("2026-12-06T20:05:00+08:00", now));
        Assert.Equal(string.Empty, Formats.FormatReset("not-a-date", now));
        Assert.Equal(string.Empty, Formats.FormatReset((string?)null, now));
        Assert.Equal(string.Empty, Formats.FormatReset((DateTimeOffset?)null, now));
        Assert.Equal("Resets in 1m", Formats.FormatReset((DateTimeOffset?)now, now));
    }

    // ---- header stamp ----

    [Fact]
    public void FmtUpdated_adds_the_date_only_when_the_fetch_was_on_another_local_day()
    {
        DateTimeOffset now = new(2026, 12, 6, 18, 30, 0, TimeSpan.FromHours(8));
        DateTimeOffset sameDay = new(2026, 12, 6, 18, 14, 0, TimeSpan.FromHours(8));
        DateTimeOffset previousDay = new(2026, 12, 5, 9, 5, 0, TimeSpan.FromHours(8));
        Assert.Equal("Updated 18:14", Formats.FmtUpdated(sameDay, now, PlusEight));
        Assert.Equal("Updated 12/5 09:05", Formats.FmtUpdated(previousDay, now, PlusEight));
        Assert.Equal(string.Empty, Formats.FmtUpdated("not-a-date", now, PlusEight));
        Assert.Equal(string.Empty, Formats.FmtUpdated((string?)null, now, PlusEight));
        // The same instant stored as UTC still renders in the local zone.
        Assert.Equal("Updated 18:14", Formats.FmtUpdated(sameDay.ToUniversalTime(), now, PlusEight));
        // A later day is also prefixed (the stamp is not only for "earlier").
        Assert.Equal("Updated 12/7 09:05", Formats.FmtUpdated(sameDay.AddDays(1).AddHours(-9).AddMinutes(-9), now, PlusEight));
    }

    [Fact]
    public void FmtUpdated_reads_local_calendar_fields_not_UTC_ones()
    {
        // Local Dec 6 00:30 is still Dec 5 in UTC at UTC+8; a UTC-field
        // implementation would print 12/5 here.
        DateTimeOffset now = new(2026, 12, 7, 12, 0, 0, TimeSpan.FromHours(8));
        DateTimeOffset early = new(2026, 12, 6, 0, 30, 0, TimeSpan.FromHours(8));
        Assert.Equal("Updated 12/6 00:30", Formats.FmtUpdated(early, now, PlusEight));

        // 00:20 local Dec 7 vs 23:50 local Dec 6 are the same UTC day at UTC+8.
        DateTimeOffset nearMidnightNow = new(2026, 12, 7, 0, 20, 0, TimeSpan.FromHours(8));
        DateTimeOffset fetch = new(2026, 12, 6, 23, 50, 0, TimeSpan.FromHours(8));
        Assert.Equal("Updated 12/6 23:50", Formats.FmtUpdated(fetch, nearMidnightNow, PlusEight));

        // Local Jan 1 00:30 is still Dec 31 in UTC; the stamp must stay 1/1, not
        // 12/31. (The TS test's `new Date(2027, 1, 1)` is Feb 1 because months
        // are zero-based there; the point is only that the local day differs.)
        DateTimeOffset newYearNow = new(2027, 2, 1, 12, 0, 0, TimeSpan.FromHours(8));
        DateTimeOffset newYearFetch = new(2027, 1, 1, 0, 30, 0, TimeSpan.FromHours(8));
        Assert.Equal("Updated 1/1 00:30", Formats.FmtUpdated(newYearFetch, newYearNow, PlusEight));
        // Confirm the UTC calendar day really is the previous year.
        Assert.Equal(2026, newYearFetch.ToUniversalTime().Year);
        Assert.Equal(12, newYearFetch.ToUniversalTime().Month);
        Assert.Equal(31, newYearFetch.ToUniversalTime().Day);
    }

    [Fact]
    public void FmtUpdated_uses_the_requested_zone_and_defaults_to_local()
    {
        DateTimeOffset fetch = new(2026, 12, 6, 0, 30, 0, TimeSpan.FromHours(8));
        DateTimeOffset now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        // In UTC the fetch instant is Dec 5 16:30.
        Assert.Equal("Updated 12/5 16:30", Formats.FmtUpdated(fetch, now, TimeZoneInfo.Utc));
        // A string overload behaves the same.
        Assert.Equal("Updated 12/5 16:30", Formats.FmtUpdated("2026-12-06T00:30:00+08:00", now, TimeZoneInfo.Utc));
        // Default zone is TimeZoneInfo.Local.
        string viaLocal = Formats.FmtUpdated(fetch, now, TimeZoneInfo.Local);
        Assert.Equal(viaLocal, Formats.FmtUpdated(fetch, now));
    }
}
