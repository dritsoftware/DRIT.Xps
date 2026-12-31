using System;
using System.Collections.Generic;
using System.Globalization;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Serialization.Mapping;

/// <summary>
/// Low-level parsers for XPS primitive string types.
/// All numeric parsing uses <see cref="CultureInfo.InvariantCulture"/>.
/// </summary>
internal static class XpsPrimitiveParser
{
    private const string StaticResourcePrefix = "{StaticResource ";

    // ── Resource reference ────────────────────────────────────────────────────

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a
    /// <c>{StaticResource key}</c> reference and extracts the key.
    /// </summary>
    public static bool TryParseResourceReference(string? value, out string key)
    {
        if (value != null
            && value.StartsWith(StaticResourcePrefix, StringComparison.Ordinal)
            && value.Length > StaticResourcePrefix.Length
            && value[value.Length - 1] == '}')
        {
            key = value
                .Substring(StaticResourcePrefix.Length, value.Length - StaticResourcePrefix.Length - 1)
                .Trim();
            return key.Length > 0;
        }
        key = string.Empty;
        return false;
    }

    // ── ST_Color ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Parses an XPS <c>ST_Color</c> value: <c>#RRGGBB</c>, <c>#AARRGGBB</c>, <c>sc#r,g,b</c>, <c>sc#a,r,g,b</c> or
    /// <c>ContextColor ProfileURI Alpha,Chan0,...,ChanN</c> (an ICC colour). White space around the value and a malformed number make it invalid.
    /// </summary>
    public static bool TryParseColor(string? value, out XpsColor result)
    {
        result = default;
        if (value == null) return false;

        if (value.StartsWith("sc#", StringComparison.Ordinal))
        {
            var channels = new List<float>();
            foreach (var token in value.Substring(3).Split(','))
            {
                if (!XpsNumber.TryParseChannel(token.Trim(), out float channel)) return false;
                channels.Add(channel);
            }

            if (channels.Count == 3)
            {
                result = XpsColor.FromScRgb(1f, channels[0], channels[1], channels[2]);
                return true;
            }

            if (channels.Count == 4)
            {
                result = XpsColor.FromScRgb(channels[0], channels[1], channels[2], channels[3]);
                return true;
            }

            return false;
        }

        if (value.StartsWith("ContextColor", StringComparison.Ordinal))
        {
            var rest = value.Substring("ContextColor".Length);
            if (rest.Length == 0 || !char.IsWhiteSpace(rest[0])) return false;

            rest = rest.Trim();
            var space = rest.IndexOfAny(new[] { ' ', '\t', '\r', '\n' });
            if (space <= 0) return false;

            var profile = rest.Substring(0, space);
            var values = new List<float>();
            foreach (var token in rest.Substring(space).Split(','))
            {
                if (!XpsNumber.TryParseChannel(token.Trim(), out float channel)) return false;
                values.Add(channel);
            }

            if (values.Count < 2) return false; // an alpha and at least one channel

            result = XpsColor.FromContext(profile, values[0], values.GetRange(1, values.Count - 1));
            return true;
        }

        if (value.Length > 0 && value[0] == '#')
        {
            string hex = value.Substring(1);
            if ((hex.Length != 6 && hex.Length != 8) || !IsHex(hex)) return false;

            uint number = Convert.ToUInt32(hex, 16);
            result = hex.Length == 6
                ? XpsColor.FromArgb(0xFF, (byte)(number >> 16), (byte)(number >> 8), (byte)number)
                : XpsColor.FromArgb((byte)(number >> 24), (byte)(number >> 16), (byte)(number >> 8), (byte)number);
            return true;
        }

        return false;
    }

    private static bool IsHex(string text)
    {
        foreach (char c in text)
        {
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
        }

        return true;
    }

    // ── ST_Point ──────────────────────────────────────────────────────────────

    /// <summary>Parses an XPS <c>ST_Point</c> value: <c>x,y</c>.</summary>
    public static bool TryParsePoint(string? value, out XpsPoint result)
    {
        if (TryParseComponents(value, 2, out double[] parts))
        {
            result = new XpsPoint(parts[0], parts[1]);
            return true;
        }
        result = default;
        return false;
    }

    // ── ST_Size ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Parses an XPS <c>ST_Size</c> value: <c>rx,ry</c> (both values must be positive).
    /// </summary>
    public static bool TryParseSize(string? value, out XpsSize result)
    {
        if (TryParseComponents(value, 2, out double[] parts) && parts[0] > 0 && parts[1] > 0)
        {
            result = new XpsSize(parts[0], parts[1]);
            return true;
        }
        result = default;
        return false;
    }

    // ── ST_RscRefAbsRect ──────────────────────────────────────────────────────

    /// <summary>
    /// Parses an XPS <c>ST_RscRefAbsRect</c> value: <c>left,top,width,height</c>.
    /// </summary>
    public static bool TryParseRect(string? value, out XpsRect result)
    {
        if (TryParseComponents(value, 4, out double[] parts))
        {
            result = new XpsRect(parts[0], parts[1], parts[2], parts[3]);
            return true;
        }
        result = default;
        return false;
    }

    // ── ST_Matrix ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Parses an XPS <c>ST_Matrix</c> value: <c>m11,m12,m21,m22,dx,dy</c>.
    /// </summary>
    public static bool TryParseMatrix(string? value, out XpsMatrix result)
    {
        if (TryParseComponents(value, 6, out double[] parts))
        {
            result = new XpsMatrix(parts[0], parts[1], parts[2], parts[3], parts[4], parts[5]);
            return true;
        }
        result = default;
        return false;
    }

    private static bool TryParseComponents(string? value, int count, out double[] parts)
    {
        parts = Array.Empty<double>();
        if (value == null)
            return false;

        string[] tokens = value.Split(',');
        if (tokens.Length != count)
            return false;

        var parsed = new double[count];
        for (int index = 0; index < count; index++)
        {
            // white space around a comma is tolerated; a number is not (NaN, Infinity, an overflow, an empty token)
            if (!XpsNumber.TryParse(tokens[index].Trim(), out parsed[index]))
                return false;
        }
        parts = parsed;
        return true;
    }

    // ── ST_Points ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Parses a <c>ST_Points</c> string: whitespace-separated <c>x,y</c> pairs (white space around the comma is tolerated).
    /// Returns an empty list when <paramref name="value"/> is null or whitespace.
    /// </summary>
    public static IReadOnlyList<XpsPoint> ParsePoints(string? value) => ParsePoints(value, out _);

    /// <summary>
    /// As <see cref="ParsePoints(string?)"/>, and reports how many tokens were not a point (they are left out).
    /// </summary>
    public static IReadOnlyList<XpsPoint> ParsePoints(string? value, out int malformed)
    {
        malformed = 0;
        if (string.IsNullOrWhiteSpace(value)) return Array.Empty<XpsPoint>();

        var result = new List<XpsPoint>();
        foreach (var token in NormalizeCommas(value!).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (TryParsePoint(token, out XpsPoint pt))
                result.Add(pt);
            else
                malformed++;
        }
        return result;
    }

    // "1, 2 3 ,4" -> "1,2 3,4": a comma binds the numbers around it
    private static string NormalizeCommas(string value)
    {
        if (value.IndexOf(',') < 0) return value;

        var sb = new System.Text.StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsWhiteSpace(c))
            {
                int next = i;
                while (next < value.Length && char.IsWhiteSpace(value[next])) next++;
                bool afterComma = sb.Length > 0 && sb[sb.Length - 1] == ',';
                bool beforeComma = next < value.Length && value[next] == ',';
                if (!afterComma && !beforeComma) sb.Append(' ');
                i = next - 1;
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    // ── Dash array ────────────────────────────────────────────────────────────

    /// <summary>
    /// Parses a whitespace-separated list of doubles (used for <c>StrokeDashArray</c>).
    /// Returns an empty list when <paramref name="value"/> is null or whitespace.
    /// </summary>
    public static IReadOnlyList<double> ParseDoubles(string? value) => ParseDoubles(value, out _);

    /// <summary>
    /// As <see cref="ParseDoubles(string?)"/>, and reports how many tokens were not a number (they are left out).
    /// </summary>
    public static IReadOnlyList<double> ParseDoubles(string? value, out int malformed)
    {
        malformed = 0;
        if (string.IsNullOrWhiteSpace(value)) return Array.Empty<double>();

        var result = new List<double>();
        foreach (var token in value!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (XpsNumber.TryParse(token, out double d))
                result.Add(d);
            else
                malformed++;
        }
        return result;
    }
}
