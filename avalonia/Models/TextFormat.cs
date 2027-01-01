using System;
using System.Globalization;

namespace QuotaTray.Avalonia.Models;

/// <summary>
/// Minimal display formatters for the S1 samples, kept in step with
/// src/format.ts (PLAN §5.2). S3 will grow this into the tested Format/ port;
/// the sample values only need money, token shorthand, hit rate and percent.
/// </summary>
public static class TextFormat
{
    /// <summary>DeepSeek money is yuan, always two decimals (PLAN §5.2).</summary>
    public static string Money(double yuan, string currency = "CNY") =>
        (currency == "USD" ? "$" : "¥") + yuan.ToString("F2", CultureInfo.InvariantCulture);

    /// <summary>1.33M / 284K / 96, with the 999,950 boundary from src/format.ts.</summary>
    public static string Tokens(double tokens)
    {
        if (tokens >= 999_950)
        {
            return Trim(tokens / 1_000_000, 2) + "M";
        }

        if (tokens >= 1_000)
        {
            return Trim(tokens / 1_000, 1) + "K";
        }

        return Math.Max(0, Math.Round(tokens)).ToString("0", CultureInfo.InvariantCulture);
    }

    /// <summary><c>cache 80%</c>, one decimal with a trailing zero dropped; <c>cache --</c> when unknown.</summary>
    public static string HitRate(double? rate)
    {
        if (rate is null)
        {
            return "cache --";
        }

        return "cache " + OneDecimal(rate.Value) + "%";
    }

    /// <summary>One decimal, trailing <c>.0</c> dropped: <c>99.4</c>, <c>100</c>; <c>--</c> when unknown.</summary>
    public static string Percent(double? value) => value is null ? "--" : OneDecimal(value.Value);

    /// <summary>Thousands separator for request / call counts: <c>3,097</c>.</summary>
    public static string Count(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string OneDecimal(double value)
    {
        var text = value.ToString("F1", CultureInfo.InvariantCulture);
        return text.EndsWith(".0", StringComparison.Ordinal) ? text[..^2] : text;
    }

    private static string Trim(double value, int decimals)
    {
        var text = value.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        return text.TrimEnd('0').TrimEnd('.');
    }
}
