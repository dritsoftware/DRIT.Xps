using System;
using System.Collections.Generic;
using System.Text;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// The parsed form of the <c>Indices</c> attribute of a <c>Glyphs</c> element, and the reverse.
/// </summary>
/// <remarks>
/// The grammar is the one of the standard (XPS 1.0, section 5.1.3):
/// <code>
/// GlyphIndices   = *1GlyphMapping *( ";" *1GlyphMapping )
/// GlyphMapping   = *1([ClusterMapping] GlyphIndex) [GlyphMetrics]
/// ClusterMapping = "(" ClusterCodeUnitCount [":" ClusterGlyphCount] ")"
/// GlyphMetrics   = "," *1AdvanceWidth ["," *1uOffset ["," vOffset]]
/// </code>
/// Advance widths and offsets are in hundredths of the em size. This parser also accepts an optional fourth value after the offsets (it is kept in
/// <see cref="XpsGlyphIndexEntry.Flags"/>). Text that breaks the grammar is not an exception: <see cref="Errors"/> lists what was wrong, and
/// <see cref="Entries"/> holds what could be read, so that a consumer can decide how strict to be.
/// </remarks>
public sealed class XpsGlyphIndices
{
    private const int MaxGlyphIndex = 65535;
    private const int MaxDigits = 9;

    private XpsGlyphIndices(IReadOnlyList<XpsGlyphIndexEntry> entries, IReadOnlyList<string> errors)
    {
        Entries = entries;
        Errors = errors;
    }

    /// <summary>The glyph specifications in the order of the markup; empty when the attribute is absent or empty.</summary>
    public IReadOnlyList<XpsGlyphIndexEntry> Entries { get; }

    /// <summary>What does not follow the grammar, one message per problem, each naming the (one-based) entry. Empty when the text is valid.</summary>
    public IReadOnlyList<string> Errors { get; }

    /// <summary><see langword="true"/> when the text followed the grammar.</summary>
    public bool IsValid => Errors.Count == 0;

    /// <summary>The sum of the code unit counts of all entries: it must not exceed the number of UTF-16 code units of <c>UnicodeString</c>.</summary>
    public long TotalCodeUnits
    {
        get
        {
            long total = 0;
            foreach (var entry in Entries)
            {
                total += entry.ClusterCodeUnitCount;
            }

            return total;
        }
    }

    /// <summary>
    /// Parses the text of an <c>Indices</c> attribute. <see langword="null"/>, empty text and white space give no entries (the glyphs then come from <c>UnicodeString</c>).
    /// </summary>
    public static XpsGlyphIndices Parse(string? indices)
    {
        var entries = new List<XpsGlyphIndexEntry>();
        var errors = new List<string>();
        if (indices is null || indices.Trim().Length == 0)
        {
            return new XpsGlyphIndices(entries, errors);
        }

        var start = 0;
        while (true)
        {
            var end = indices.IndexOf(';', start);
            var stop = end < 0 ? indices.Length : end;
            entries.Add(ParseEntry(indices, start, stop, entries.Count + 1, errors));
            if (end < 0)
            {
                break;
            }

            start = end + 1;
        }

        return new XpsGlyphIndices(entries, errors);
    }

    /// <summary>
    /// Writes <paramref name="entries"/> as the text of an <c>Indices</c> attribute; <see cref="Parse"/> reads the text back as the same entries.
    /// </summary>
    /// <exception cref="ArgumentException">An entry has a glyph index outside 0 to 65535, a cluster count below 1, a number that is not finite, or a negative advance width.</exception>
    public static string Format(IEnumerable<XpsGlyphIndexEntry> entries)
    {
        if (entries is null) throw new ArgumentNullException(nameof(entries));

        var sb = new StringBuilder();
        var first = true;
        foreach (var entry in entries)
        {
            if (entry is null) throw new ArgumentException("An entry is null.", nameof(entries));
            if (!first) sb.Append(';');
            first = false;
            Append(sb, entry);
        }

        return sb.ToString();
    }

    private static void Append(StringBuilder sb, XpsGlyphIndexEntry entry)
    {
        if (entry.ClusterCodeUnitCount < 1 || entry.ClusterGlyphCount < 1)
        {
            throw new ArgumentException("A cluster count must be at least 1.");
        }

        if (entry.GlyphIndex is int glyph && (glyph < 0 || glyph > MaxGlyphIndex))
        {
            throw new ArgumentException("A glyph index must be in 0 to 65535, not " + glyph + ".");
        }

        if (entry.ClusterCodeUnitCount != 1 || entry.ClusterGlyphCount != 1)
        {
            sb.Append('(').Append(entry.ClusterCodeUnitCount);
            if (entry.ClusterGlyphCount != 1)
            {
                sb.Append(':').Append(entry.ClusterGlyphCount);
            }

            sb.Append(')');
        }

        if (entry.GlyphIndex is int index)
        {
            sb.Append(index);
        }

        var fields = entry.Flags is not null ? 4 : entry.VOffset != 0 ? 3 : entry.UOffset != 0 ? 2 : entry.AdvanceWidth is not null ? 1 : 0;
        for (var field = 1; field <= fields; field++)
        {
            sb.Append(',');
            switch (field)
            {
                case 1 when entry.AdvanceWidth is double advance:
                    if (advance < 0) throw new ArgumentException("An advance width cannot be negative.");
                    sb.Append(Number(advance));
                    break;
                case 2 when entry.UOffset != 0:
                    sb.Append(Number(entry.UOffset));
                    break;
                case 3 when entry.VOffset != 0:
                    sb.Append(Number(entry.VOffset));
                    break;
                case 4:
                    sb.Append(entry.Flags!.Value);
                    break;
            }
        }
    }

    private static string Number(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new ArgumentException("A glyph metric must be a finite number.");
        }

        return XpsNumber.Format(value);
    }

    private static XpsGlyphIndexEntry ParseEntry(string text, int start, int stop, int number, List<string> errors)
    {
        var position = start;
        var codeUnits = 1;
        var glyphCount = 1;

        void Error(string message) => errors.Add("Indices entry " + number + ": " + message);

        if (position < stop && text[position] == '(')
        {
            var close = text.IndexOf(')', position, stop - position);
            if (close < 0)
            {
                Error("the cluster mapping is not closed with ')'.");
                return new XpsGlyphIndexEntry();
            }

            var inner = text.Substring(position + 1, close - position - 1);
            var colon = inner.IndexOf(':');
            var units = colon < 0 ? inner : inner.Substring(0, colon);
            if (!TryCount(units, out codeUnits) || codeUnits < 1)
            {
                Error("the cluster code unit count '" + units + "' is not a whole number of at least 1.");
                codeUnits = 1;
            }

            if (colon >= 0)
            {
                var glyphs = inner.Substring(colon + 1);
                if (!TryCount(glyphs, out glyphCount) || glyphCount < 1)
                {
                    Error("the cluster glyph count '" + glyphs + "' is not a whole number of at least 1.");
                    glyphCount = 1;
                }
            }

            position = close + 1;
        }

        var indexStart = position;
        while (position < stop && text[position] >= '0' && text[position] <= '9')
        {
            position++;
        }

        int? glyphIndex = null;
        if (position > indexStart)
        {
            if (position - indexStart > MaxDigits || !int.TryParse(text.Substring(indexStart, position - indexStart), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed) || parsed > MaxGlyphIndex)
            {
                Error("the glyph index '" + text.Substring(indexStart, position - indexStart) + "' is larger than 65535.");
            }
            else
            {
                glyphIndex = parsed;
            }
        }

        double? advance = null;
        double uOffset = 0, vOffset = 0;
        int? flags = null;

        if (position < stop)
        {
            if (text[position] != ',')
            {
                Error("unexpected character '" + text[position] + "' where a glyph index, ',' or the end of the entry was expected.");
                return new XpsGlyphIndexEntry(glyphIndex, null, 0, 0, codeUnits, glyphCount);
            }

            var metrics = text.Substring(position + 1, stop - position - 1).Split(',');
            if (metrics.Length > 4)
            {
                Error("the glyph metrics have " + metrics.Length + " values; at most 4 are defined (advance width, u offset, v offset, flags).");
            }

            if (metrics.Length >= 1 && metrics[0].Length > 0)
            {
                if (!TryMetric(metrics[0], allowMinus: false, out var value))
                {
                    Error("the advance width '" + metrics[0] + "' is not a number (a sign other than '+' is not allowed).");
                }
                else
                {
                    advance = value;
                }
            }

            if (metrics.Length >= 2 && metrics[1].Length > 0)
            {
                if (!TryMetric(metrics[1], allowMinus: true, out uOffset))
                {
                    Error("the u offset '" + metrics[1] + "' is not a number.");
                    uOffset = 0;
                }
            }

            if (metrics.Length >= 3 && metrics[2].Length > 0)
            {
                if (!TryMetric(metrics[2], allowMinus: true, out vOffset))
                {
                    Error("the v offset '" + metrics[2] + "' is not a number.");
                    vOffset = 0;
                }
            }

            if (metrics.Length >= 4 && metrics[3].Length > 0)
            {
                if (TryCount(metrics[3], out var parsedFlags))
                {
                    flags = parsedFlags;
                }
                else
                {
                    Error("the flags value '" + metrics[3] + "' is not a whole number.");
                }
            }
        }

        return new XpsGlyphIndexEntry(glyphIndex, advance, uOffset, vOffset, codeUnits, glyphCount, flags);
    }

    private static bool TryCount(string text, out int value)
    {
        value = 0;
        if (text.Length == 0 || text.Length > MaxDigits)
        {
            return false;
        }

        foreach (var c in text)
        {
            if (c < '0' || c > '9')
            {
                return false;
            }
        }

        return int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    private static bool TryMetric(string text, bool allowMinus, out double value)
    {
        value = 0;
        if (text.Length > 0 && text[0] == '-' && !allowMinus)
        {
            return false;
        }

        return XpsNumber.TryParse(text, out value);
    }
}
