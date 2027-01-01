using System.Globalization;
using System.Numerics;

namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Exact implementations of the ECMAScript number formatting rules that
/// src/format.ts relies on. JS <c>toFixed</c> rounds the exact binary value
/// half-up (larger candidate) instead of .NET's default banker's rounding and
/// does not first round to a decimal string, so a port has to work from the
/// IEEE-754 bits to stay byte-identical (for example <c>(1.005).toFixed(2)</c>
/// is <c>"1.00"</c>, not <c>"1.01"</c>). Kept internal; the public surface is
/// <see cref="Formats"/>.
/// </summary>
internal static class JsNumber
{
    /// <summary>ECMAScript <c>Number.prototype.toFixed(fractionDigits)</c>.</summary>
    public static string ToFixed(double value, int fractionDigits)
    {
        if (double.IsNaN(value)) return "NaN";
        if (double.IsPositiveInfinity(value)) return "Infinity";
        if (double.IsNegativeInfinity(value)) return "-Infinity";

        string sign = string.Empty;
        if (value < 0)
        {
            sign = "-";
            value = -value;
        }

        // Spec step 5: from 1e21 on, toFixed falls back to ToString (exponent form).
        if (value >= 1e21)
        {
            return sign + ToJsString(value);
        }

        ulong mantissa = 0;
        int exponent = 0;
        if (value > 0)
        {
            Decompose(value, out mantissa, out exponent);
        }

        // n = round_half_up(value * 10^digits), computed exactly.
        BigInteger numerator = new BigInteger(mantissa) * BigInteger.Pow(10, fractionDigits);
        BigInteger rounded;
        if (exponent >= 0)
        {
            rounded = numerator << exponent;
        }
        else
        {
            BigInteger denominator = BigInteger.One << -exponent;
            rounded = BigInteger.DivRem(numerator, denominator, out BigInteger remainder);
            if (remainder * 2 >= denominator)
            {
                rounded += 1;
            }
        }

        string digits = rounded.ToString(CultureInfo.InvariantCulture);
        if (fractionDigits == 0)
        {
            return sign + digits;
        }

        if (digits.Length <= fractionDigits)
        {
            digits = digits.PadLeft(fractionDigits + 1, '0');
        }

        int split = digits.Length - fractionDigits;
        return sign + digits[..split] + "." + digits[split..];
    }

    /// <summary>ECMAScript <c>Math.round</c>: nearest integer, ties toward +Infinity.</summary>
    public static double JsRound(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return value;
        if (Math.Abs(value) >= 4503599627370496.0) return value; // already an integer
        double floor = Math.Floor(value);
        double fraction = value - floor;
        double rounded = fraction >= 0.5 ? floor + 1.0 : floor;
        return rounded == 0.0 ? 0.0 : rounded; // normalise -0 to 0 (String(-0) is "0")
    }

    /// <summary>
    /// Approximates ECMAScript <c>ToString(number)</c> for the magnitudes where
    /// the spec switches to exponential notation (used only by toFixed's
    /// >= 1e21 fallback and by <see cref="Formats.PercentText"/> for huge values).
    /// </summary>
    public static string ToJsString(double value)
    {
        if (double.IsNaN(value)) return "NaN";
        if (double.IsPositiveInfinity(value)) return "Infinity";
        if (double.IsNegativeInfinity(value)) return "-Infinity";
        if (value == 0) return "0";
        double abs = Math.Abs(value);
        if (abs >= 1e21 || abs < 1e-6)
        {
            string text = value.ToString("R", CultureInfo.InvariantCulture);
            int e = text.IndexOfAny(['E', 'e']);
            if (e >= 0)
            {
                string mantissa = text[..e];
                string exponent = text[(e + 1)..];
                if (exponent.StartsWith('+'))
                {
                    exponent = exponent[1..];
                }
                exponent = exponent.TrimStart('0');
                if (exponent.Length == 0) exponent = "0";
                return mantissa + "e" + (text[e + 1] == '-' ? "-" : "+") + exponent;
            }
            return text;
        }

        return value.ToString("G15", CultureInfo.InvariantCulture);
    }

    /// <summary>Decomposes a positive finite double into mantissa * 2^exponent.</summary>
    private static void Decompose(double value, out ulong mantissa, out int exponent)
    {
        long bits = BitConverter.DoubleToInt64Bits(value);
        int exponentBits = (int)((bits >> 52) & 0x7FF);
        ulong fraction = (ulong)bits & 0x000F_FFFF_FFFF_FFFFUL;
        if (exponentBits == 0)
        {
            // Subnormal (value > 0 here, so fraction is non-zero).
            mantissa = fraction;
            exponent = -1074;
        }
        else
        {
            mantissa = fraction | (1UL << 52);
            exponent = exponentBits - 1075;
        }
    }
}
