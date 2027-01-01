using System.Globalization;

namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Pure formatting and threshold rules ported from <c>src/format.ts</c>
/// (PLAN §5.2), plus the Kimi card percentage rounding from
/// <c>src/main.ts</c> / <c>tray.rs</c>. All members are stateless and safe to
/// call from any thread (including a background poll loop).
/// </summary>
public static class Formats
{
    /// <summary>Balance under this many yuan is a failure, not a number (PLAN §5.2).</summary>
    public const double LowBalanceYuan = 10;

    /// <summary>Cache hit rate under this percentage is a failure (PLAN §5.2).</summary>
    public const double LowCacheHit = 60;

    /// <summary>
    /// DeepSeek money is yuan (never cents), always two decimals, rounded the
    /// way JavaScript's <c>Number.prototype.toFixed(2)</c> rounds (PLAN §5.2).
    /// Currency "USD" renders <c>$</c>, anything else <c>¥</c>.
    /// </summary>
    public static string FmtMoney(double yuan, string currency = "CNY")
    {
        string symbol = currency == "USD" ? "$" : "¥";
        return symbol + JsNumber.ToFixed(yuan, 2);
    }

    /// <summary>
    /// Kimi cents to yuan with two decimals always. The sign stays outside the
    /// symbol (<c>-¥1.50</c>), matching <c>fmtYuan</c>.
    /// </summary>
    public static string FmtYuan(long cents)
    {
        if (cents < 0)
        {
            // decimal avoids overflow at long.MinValue; -cents would wrap there.
            decimal magnitude = -(decimal)cents;
            return "-" + FormatYuan(magnitude);
        }

        return FormatYuan(cents);
    }

    /// <summary>
    /// Token counts: <c>1.33M</c> / <c>284K</c> / <c>96</c>, at most two decimals
    /// for M and one for K, trailing zeros dropped. The unit follows the rounded
    /// value: from 999,950 the K value would read "1000.0K", so M starts there.
    /// </summary>
    public static string FmtTokens(long tokens)
    {
        if (tokens >= 999_950)
        {
            return TrimTrailingZeros(JsNumber.ToFixed(tokens / 1_000_000.0, 2)) + "M";
        }

        if (tokens >= 1_000)
        {
            return TrimTrailingZeros(JsNumber.ToFixed(tokens / 1_000.0, 1)) + "K";
        }

        return tokens.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// One decimal, trailing <c>.0</c> dropped: <c>99.4</c>, <c>100</c>;
    /// <c>null</c> when unknown (<c>fmtPct</c>).
    /// </summary>
    public static string? FmtPct(double? value)
    {
        if (value is null) return null;
        string text = JsNumber.ToFixed(value.Value, 1);
        return text.EndsWith(".0", StringComparison.Ordinal) ? text[..^2] : text;
    }

    /// <summary>
    /// <c>cache 80%</c> / <c>cache 80.5%</c>; <c>cache --</c> when the rate is
    /// unknown (<c>fmtHitRate</c>).
    /// </summary>
    public static string FmtHitRate(double? rate)
    {
        if (rate is null) return "cache --";
        string text = JsNumber.ToFixed(rate.Value, 1);
        if (text.EndsWith(".0", StringComparison.Ordinal))
        {
            text = text[..^2];
        }

        return "cache " + text + "%";
    }

    /// <summary>Thousands separator for request / call counts: <c>3,097</c>.</summary>
    public static string FmtCount(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>Keeps progress bars inside their track.</summary>
    public static double ClampPercent(double percent) => Math.Min(100, Math.Max(0, percent));

    /// <summary>
    /// The Kimi quota card's big number: <c>String(Math.round(percent))</c>, no
    /// percent sign (the unit lives in the markup). The tray tooltip appends it.
    /// </summary>
    public static string PercentText(double percent)
    {
        double rounded = JsNumber.JsRound(percent);
        if (double.IsNaN(rounded)) return "NaN";
        if (double.IsPositiveInfinity(rounded)) return "Infinity";
        if (double.IsNegativeInfinity(rounded)) return "-Infinity";
        if (rounded == 0.0) return "0";
        if (Math.Abs(rounded) < 1e21)
        {
            return rounded.ToString("F0", CultureInfo.InvariantCulture);
        }

        return JsNumber.ToJsString(rounded);
    }

    /// <summary>PLAN §5.2: an unavailable or nearly empty balance is red.</summary>
    public static bool IsLowBalance(double total, bool isAvailable) => !isAvailable || total < LowBalanceYuan;

    /// <summary>PLAN §5.2: a cache hit rate under 60% is red; unknown is neutral.</summary>
    public static bool IsLowCacheHit(double? rate) => rate is double value && value < LowCacheHit;

    /// <summary>
    /// Reset countdown (<c>formatReset</c>): <c>Resets in 2d 18h</c>,
    /// <c>Resets in 3h 33m</c>, <c>Resets in 5m</c>; under a minute still reads
    /// <c>Resets in 1m</c>; a past time is <c>Resets soon</c>.
    /// </summary>
    public static string FormatReset(DateTimeOffset at, DateTimeOffset now)
    {
        TimeSpan span = at - now;
        if (span < TimeSpan.Zero) return "Resets soon";
        long totalSec = span.Ticks / TimeSpan.TicksPerSecond; // floor for positive spans

        long days = totalSec / 86400;
        if (days >= 1)
        {
            long hours = (totalSec / 3600) % 24;
            return "Resets in " + days.ToString(CultureInfo.InvariantCulture) + "d "
                   + hours.ToString(CultureInfo.InvariantCulture) + "h";
        }

        long totalHours = totalSec / 3600;
        if (totalHours >= 1)
        {
            long minutes = (totalSec / 60) % 60;
            return "Resets in " + totalHours.ToString(CultureInfo.InvariantCulture) + "h "
                   + minutes.ToString(CultureInfo.InvariantCulture) + "m";
        }

        long mins = Math.Max(1, totalSec / 60);
        return "Resets in " + mins.ToString(CultureInfo.InvariantCulture) + "m";
    }

    /// <summary>Null reset time renders no countdown text.</summary>
    public static string FormatReset(DateTimeOffset? at, DateTimeOffset now) =>
        at is { } value ? FormatReset(value, now) : string.Empty;

    /// <summary>
    /// String overload for wire payloads. A missing or unparseable timestamp
    /// renders the empty string, exactly like <c>formatReset</c> on an Invalid Date.
    /// </summary>
    public static string FormatReset(string? atIso, DateTimeOffset now)
    {
        if (!IsoTime.TryParse(atIso, out DateTimeOffset at)) return string.Empty;
        return FormatReset(at, now);
    }

    /// <summary>
    /// Panel stamp for a fetch time (<c>fmtUpdated</c>): <c>Updated HH:MM</c> in
    /// local time, prefixed <c>M/D </c> when the fetch happened on a different
    /// local calendar day, so a cache reused across a restart never reads as if
    /// it were fetched today. The local zone is injectable for tests.
    /// </summary>
    public static string FmtUpdated(DateTimeOffset fetchedAt, DateTimeOffset now, TimeZoneInfo? timeZone = null)
    {
        TimeZoneInfo zone = timeZone ?? TimeZoneInfo.Local;
        DateTimeOffset local = TimeZoneInfo.ConvertTime(fetchedAt, zone);
        DateTimeOffset nowLocal = TimeZoneInfo.ConvertTime(now, zone);
        string hh = local.Hour.ToString("00", CultureInfo.InvariantCulture);
        string mm = local.Minute.ToString("00", CultureInfo.InvariantCulture);
        bool sameDay = local.Year == nowLocal.Year && local.Month == nowLocal.Month && local.Day == nowLocal.Day;
        string day = sameDay
            ? string.Empty
            : local.Month.ToString(CultureInfo.InvariantCulture) + "/" + local.Day.ToString(CultureInfo.InvariantCulture) + " ";
        return "Updated " + day + hh + ":" + mm;
    }

    /// <summary>String overload for wire payloads; invalid timestamps render "".</summary>
    public static string FmtUpdated(string? fetchedAtIso, DateTimeOffset now, TimeZoneInfo? timeZone = null)
    {
        if (!IsoTime.TryParse(fetchedAtIso, out DateTimeOffset fetchedAt)) return string.Empty;
        return FmtUpdated(fetchedAt, now, timeZone);
    }

    private static string FormatYuan(decimal cents)
    {
        decimal yuan = decimal.Truncate(cents / 100m);
        int frac = (int)(cents - (yuan * 100m));
        return "¥" + yuan.ToString("0", CultureInfo.InvariantCulture) + "." + frac.ToString("00", CultureInfo.InvariantCulture);
    }

    private static string TrimTrailingZeros(string text)
    {
        int end = text.Length;
        while (end > 0 && text[end - 1] == '0')
        {
            end--;
        }

        if (end > 0 && text[end - 1] == '.')
        {
            end--;
        }

        return text[..end];
    }
}
