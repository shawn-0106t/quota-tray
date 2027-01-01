using System.Globalization;
using System.Text.RegularExpressions;

namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Lenient ISO-8601 / RFC 3339 timestamp parsing for probe output and raw
/// provider payloads. The probe prints chrono's <c>DateTime&lt;Local&gt;</c>
/// (RFC 3339 with up to nine fractional digits and a numeric offset); the Kimi
/// API also uses the slightly looser shapes DateTimeOffset.TryParse accepts.
/// Offset-less values are interpreted in the machine's local time zone, the
/// same way JavaScript's <c>new Date(text)</c> does for date-time forms.
/// </summary>
internal static class IsoTime
{
    private static readonly Regex Pattern = new(
        @"^\s*(\d{4})-(\d{2})-(\d{2})[T ](\d{2}):(\d{2}):(\d{2})(?:\.(\d+))?\s*(Z|z|[+-]\d{2}:?\d{2})?\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool TryParse(string? text, out DateTimeOffset value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        Match match = Pattern.Match(text);
        if (match.Success)
        {
            try
            {
                int year = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                int month = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                int day = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
                int hour = int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);
                int minute = int.Parse(match.Groups[5].Value, CultureInfo.InvariantCulture);
                int second = int.Parse(match.Groups[6].Value, CultureInfo.InvariantCulture);
                long ticks = 0;
                if (match.Groups[7].Success)
                {
                    string fraction = match.Groups[7].Value;
                    if (fraction.Length > 7)
                    {
                        fraction = fraction[..7];
                    }
                    fraction = fraction.PadRight(7, '0');
                    ticks = long.Parse(fraction, CultureInfo.InvariantCulture);
                }

                DateTime local = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified)
                    .AddTicks(ticks);

                TimeSpan offset;
                string zone = match.Groups[8].Value;
                if (zone.Length == 0)
                {
                    offset = TimeZoneInfo.Local.GetUtcOffset(local);
                }
                else if (zone is "Z" or "z")
                {
                    offset = TimeSpan.Zero;
                }
                else
                {
                    int sign = zone[0] == '-' ? -1 : 1;
                    string digits = zone[1..].Replace(":", string.Empty, StringComparison.Ordinal);
                    int oh = int.Parse(digits[..2], CultureInfo.InvariantCulture);
                    int om = int.Parse(digits[2..], CultureInfo.InvariantCulture);
                    if (om > 59 || oh > 14 || (oh == 14 && om > 0))
                    {
                        return false;
                    }
                    offset = new TimeSpan(sign * oh, sign * om, 0);
                }

                value = new DateTimeOffset(local, offset);
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        // Fallback for shapes chrono's parse_reset_time tolerates beyond the
        // regex above (for example "2026-12-25 18:11:15 +0800").
        return DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal,
            out value);
    }
}
