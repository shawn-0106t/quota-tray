using System.Globalization;
using System.Text.Json;

namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Tolerant JSON accessors shared by the raw provider parsers. They mirror the
/// Rust helpers in <c>quota.rs</c> / <c>deepseek/parse.rs</c>: payload numbers
/// may be JSON numbers or numeric strings, and Rust's float parser accepts
/// <c>NaN</c>/<c>inf</c> spellings that .NET spells differently.
/// </summary>
internal static class JsonRead
{
    public static bool TryProp(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out value))
        {
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>
    /// Rust-style <c>str::parse::&lt;f64&gt;()</c> / <c>serde_json::Value::as_f64</c>
    /// string-or-number parse. Non-finite results are returned (callers decide
    /// whether to filter them with <see cref="TryFiniteNumber"/>).
    /// </summary>
    public static bool TryParseRustF64(string text, out double value)
    {
        string s = text.Trim();
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        switch (s.ToLowerInvariant())
        {
            case "inf":
            case "+inf":
            case "infinity":
            case "+infinity":
                value = double.PositiveInfinity;
                return true;
            case "-inf":
            case "-infinity":
                value = double.NegativeInfinity;
                return true;
            case "nan":
            case "+nan":
            case "-nan":
                value = double.NaN;
                return true;
            default:
                value = 0.0;
                return false;
        }
    }

    /// <summary>Number-or-string -> f64 (may be non-finite); anything else is not a number.</summary>
    public static bool TryNumber(JsonElement element, out double value)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
                if (element.TryGetDouble(out value))
                {
                    return true;
                }

                value = 0.0;
                return false;
            case JsonValueKind.String:
                return TryParseRustF64(element.GetString() ?? string.Empty, out value);
            default:
                value = 0.0;
                return false;
        }
    }

    /// <summary>Number-or-string -> finite f64; NaN / inf / garbage are "missing".</summary>
    public static bool TryFiniteNumber(JsonElement element, out double value)
    {
        if (TryNumber(element, out value) && double.IsFinite(value))
        {
            return true;
        }

        value = 0.0;
        return false;
    }

    /// <summary>
    /// Number-or-string -> i64 with the Rust semantics: integers pass through,
    /// floats / decimal strings round to nearest (half away from zero), and
    /// values outside the finite i64 range read as missing instead of saturating.
    /// </summary>
    public static bool TryI64(JsonElement element, out long value)
    {
        value = 0;
        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
                if (element.TryGetInt64(out value))
                {
                    return true;
                }

                if (element.TryGetDouble(out double d))
                {
                    return TryRoundToI64(d, out value);
                }

                return false;
            case JsonValueKind.String:
                string text = (element.GetString() ?? string.Empty).Trim();
                if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value))
                {
                    return true;
                }

                if (TryParseRustF64(text, out double parsed))
                {
                    return TryRoundToI64(parsed, out value);
                }

                return false;
            default:
                return false;
        }
    }

    public static bool TryRoundToI64(double value, out long result)
    {
        result = 0;
        if (!double.IsFinite(value) || Math.Abs(value) > 9223372036854775808.0)
        {
            return false;
        }

        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        if (rounded >= 9223372036854775808.0)
        {
            result = long.MaxValue;
            return true;
        }

        if (rounded <= -9223372036854775808.0)
        {
            result = long.MinValue;
            return true;
        }

        result = (long)rounded;
        return true;
    }

    public static long? GetI64(JsonElement obj, string name) =>
        TryProp(obj, name, out JsonElement value) && TryI64(value, out long number) ? number : null;

    public static double NumberOrZero(JsonElement obj, string name) =>
        TryProp(obj, name, out JsonElement value) && TryFiniteNumber(value, out double number) ? number : 0.0;

    public static string? GetString(JsonElement obj, string name) =>
        TryProp(obj, name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Saturating i64 addition (Rust <c>saturating_add</c>).</summary>
    public static long SatAdd(long a, long b)
    {
        long sum = unchecked(a + b);
        if ((a > 0 && b > 0 && sum < 0) || (a < 0 && b < 0 && sum >= 0))
        {
            return a > 0 ? long.MaxValue : long.MinValue;
        }

        return sum;
    }

    /// <summary>Rust <c>f64::max</c>: NaN operands are ignored rather than propagated.</summary>
    public static double MaxIgnoreNaN(double a, double b)
    {
        if (double.IsNaN(a)) return b;
        if (double.IsNaN(b)) return a;
        return Math.Max(a, b);
    }
}
