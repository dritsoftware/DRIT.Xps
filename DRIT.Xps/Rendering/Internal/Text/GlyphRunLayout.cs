using System;
using System.Collections.Generic;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// The glyphs of a run and where each one goes, from <c>Indices</c> and <c>UnicodeString</c> and the rules of the standard (XPS 1.0.1, section 12.1):
/// advance widths and offsets are hundredths of the em size; without an advance the font's own is used (the horizontal one, or for sideways text the
/// vertical one: top origin plus descender), plus 2% of the em with bold simulation; right-to-left runs (odd bidi level) start at the right end and go left,
/// and a positive <c>uOffset</c> then points left; <c>vOffset</c> is positive upwards. The result is in run space: the origin of the run is (0, 0),
/// x to the right and y down, in page units.
/// </summary>
internal static class GlyphRunLayout
{
    /// <summary>More glyphs than this in one run are not drawn (a hostile page could ask for millions).</summary>
    internal const int MaxGlyphs = 200_000;

    internal readonly struct Placed
    {
        internal Placed(int glyph, double x, double y)
        {
            Glyph = glyph;
            X = x;
            Y = y;
        }

        /// <summary>The glyph id.</summary>
        internal int Glyph { get; }

        /// <summary>Where the origin of the glyph goes (the left end of its advance box for left-to-right and right-to-left text alike), in run space.</summary>
        internal double X { get; }

        internal double Y { get; }
    }

    internal sealed class Result
    {
        internal List<Placed> Glyphs { get; } = new();

        /// <summary>Glyph ids that the font does not have (skipped).</summary>
        internal int OutOfRange { get; set; }

        /// <summary>Characters that the font has no glyph for (drawn with the glyph of index 0, the "not defined" glyph).</summary>
        internal int Unmapped { get; set; }

        /// <summary>The indices text had errors; the entries that could be read were used.</summary>
        internal bool IndicesHadErrors { get; set; }

        /// <summary>More glyphs than <see cref="MaxGlyphs"/>; the rest was dropped.</summary>
        internal bool Truncated { get; set; }
    }

    /// <summary>The text of a <c>UnicodeString</c> (a leading <c>{}</c> is the escape that lets a string start with a brace).</summary>
    internal static string TextOf(string? unicodeString)
    {
        if (string.IsNullOrEmpty(unicodeString))
        {
            return string.Empty;
        }

        return unicodeString!.StartsWith("{}", StringComparison.Ordinal) ? unicodeString.Substring(2) : unicodeString;
    }

    internal static Result Layout(XpsGlyphsNode node, FontEntry font, double em)
    {
        var result = new Result();
        var text = TextOf(node.UnicodeString);
        var sideways = node.IsSideways;
        var rightToLeft = (node.BidiLevel & 1) == 1;
        var bold = (node.StyleSimulations & XpsStyleSimulations.BoldSimulation) != 0;
        var boldAdvance = bold ? 0.02 * em : 0.0;

        var parsed = XpsGlyphIndices.Parse(node.Indices);
        result.IndicesHadErrors = !parsed.IsValid;

        var pen = 0.0;
        var glyphOrdinal = 0;
        void Place(int glyph, double? advanceWidth, double uOffset, double vOffset)
        {
            if (glyph < 0 || glyph >= font.GlyphCount)
            {
                result.OutOfRange++;
            }

            double advance;
            if (advanceWidth is { } w)
            {
                advance = Math.Max(0.0, w) / 100.0 * em;
            }
            else if (glyph < 0 || glyph >= font.GlyphCount)
            {
                advance = 0.0;
            }
            else if (sideways)
            {
                advance = (font.TopOrigin + font.Descender) / font.UnitsPerEm * em + boldAdvance;
            }
            else
            {
                advance = font.Advance(glyph) / font.UnitsPerEm * em + boldAdvance;
            }

            var u = uOffset / 100.0 * em;
            var v = vOffset / 100.0 * em;
            if (glyph >= 0 && glyph < font.GlyphCount)
            {
                if (rightToLeft)
                {
                    // The glyph is right-aligned at the pen by its own advance (WPF and MuPDF both do this, and the standard's figure for right-to-left
                    // text shows it for glyphs whose advance is the font's); an advance in the indices only moves the pen on. Where the two differ (a
                    // glyph with a wider or narrower advance than its own), the glyph is not centred in its box.
                    var own = font.Advance(glyph) / font.UnitsPerEm * em + boldAdvance;
                    result.Glyphs.Add(new Placed(glyph, pen - own - u, -v));
                }
                else
                {
                    result.Glyphs.Add(new Placed(glyph, pen + u, -v));
                }
            }

            pen += rightToLeft ? -advance : advance;
            glyphOrdinal++;
        }

        if (parsed.Entries.Count == 0)
        {
            // no indices: one glyph per code point, from the character map of the font
            var i = 0;
            while (i < text.Length)
            {
                if (glyphOrdinal >= MaxGlyphs)
                {
                    result.Truncated = true;
                    break;
                }

                var codePoint = CodePointAt(text, i, out var units);
                i += units;
                Place(MapOrNotDefined(font, codePoint, result), null, 0, 0);
            }

            return result;
        }

        // with indices: an entry that starts a cluster takes its code units from the text, the other glyphs of the cluster take none
        var cursor = 0;
        var glyphsLeftInCluster = 0;
        var clusterText = -1;
        foreach (var entry in parsed.Entries)
        {
            if (glyphOrdinal >= MaxGlyphs)
            {
                result.Truncated = true;
                break;
            }

            if (glyphsLeftInCluster == 0)
            {
                clusterText = cursor;
                cursor += Math.Max(1, entry.ClusterCodeUnitCount);
                glyphsLeftInCluster = Math.Max(1, entry.ClusterGlyphCount);
            }

            glyphsLeftInCluster--;

            int glyph;
            if (entry.GlyphIndex is { } given)
            {
                glyph = given;
            }
            else if (clusterText >= 0 && clusterText < text.Length)
            {
                glyph = MapOrNotDefined(font, CodePointAt(text, clusterText, out _), result);
            }
            else
            {
                glyph = 0;
                result.Unmapped++;
            }

            Place(glyph, entry.AdvanceWidth, entry.UOffset, entry.VOffset);
        }

        // Indices that stop before the text does (Office writes ";;,95" for "is html ": entries for the first characters, the rest left to the font): the
        // characters that no entry took are drawn from the character map with the advances of the font, as WPF and MuPDF do
        var next = cursor;
        while (glyphsLeftInCluster == 0 && next < text.Length)
        {
            if (glyphOrdinal >= MaxGlyphs)
            {
                result.Truncated = true;
                break;
            }

            var codePoint = CodePointAt(text, next, out var units);
            next += units;
            Place(MapOrNotDefined(font, codePoint, result), null, 0, 0);
        }

        return result;
    }

    private static int MapOrNotDefined(FontEntry font, int codePoint, Result result)
    {
        if (font.Map(codePoint) is { } mapped)
        {
            return mapped;
        }

        result.Unmapped++;
        return 0;
    }

    private static int CodePointAt(string text, int index, out int units)
    {
        var c = text[index];
        if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            units = 2;
            return char.ConvertToUtf32(c, text[index + 1]);
        }

        units = 1;
        return c;
    }
}
