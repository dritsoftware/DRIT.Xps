using System;
using System.Globalization;

namespace DRIT.Xps;

/// <summary>
/// The number grammar of XPS markup (an optional sign, digits with an optional fraction, an optional exponent: no white space, no
/// <c>NaN</c> or <c>Infinity</c>, no thousands separators) and the formatting that reads back as the same number.
/// </summary>
internal static class XpsNumber
{
    /// <summary>
    /// Parses <paramref name="text"/> when it is exactly one number of the XPS grammar and finite.
    /// </summary>
    internal static bool TryParse(string? text, out double value)
    {
        value = 0;
        if (text is null || !IsNumber(text, allowExponent: true))
        {
            return false;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) || double.IsNaN(parsed) || double.IsInfinity(parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    /// <summary>
    /// Parses a colour channel: a number without an exponent (the standard forbids exponent forms for scRGB and context colours).
    /// </summary>
    internal static bool TryParseChannel(string? text, out float value)
    {
        value = 0;
        if (text is null || !IsNumber(text, allowExponent: false) || !TryParse(text, out var parsed))
        {
            return false;
        }

        value = (float)parsed;
        return !float.IsInfinity(value);
    }

    private static bool IsNumber(string text, bool allowExponent)
    {
        var i = 0;
        if (i < text.Length && (text[i] == '+' || text[i] == '-'))
        {
            i++;
        }

        var digits = 0;
        while (i < text.Length && text[i] >= '0' && text[i] <= '9')
        {
            i++;
            digits++;
        }

        if (i < text.Length && text[i] == '.')
        {
            i++;
            while (i < text.Length && text[i] >= '0' && text[i] <= '9')
            {
                i++;
                digits++;
            }
        }

        if (digits == 0)
        {
            return false;
        }

        if (allowExponent && i < text.Length && (text[i] == 'e' || text[i] == 'E'))
        {
            i++;
            if (i < text.Length && (text[i] == '+' || text[i] == '-'))
            {
                i++;
            }

            var exponentDigits = 0;
            while (i < text.Length && text[i] >= '0' && text[i] <= '9')
            {
                i++;
                exponentDigits++;
            }

            if (exponentDigits == 0)
            {
                return false;
            }
        }

        return i == text.Length;
    }

    /// <summary>The shortest text that reads back as the same <see cref="double"/>.</summary>
    internal static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>The shortest text that reads back as the same <see cref="float"/>.</summary>
    internal static string Format(float value) => value.ToString("R", CultureInfo.InvariantCulture);
}
