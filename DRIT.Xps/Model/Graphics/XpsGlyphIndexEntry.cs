namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// One glyph specification of the <c>Indices</c> attribute of a <c>Glyphs</c> element (the grammar <c>GlyphMapping</c> of the standard): the glyph, the number
/// of characters and glyphs of its cluster, and its placement. Lengths are in <b>hundredths of the font em size</b>, as written in the markup.
/// </summary>
public sealed class XpsGlyphIndexEntry
{
    /// <summary>Creates an entry.</summary>
    /// <param name="glyphIndex">The glyph in the font, or <see langword="null"/> when the markup leaves it out (the glyph is then found from the character through the font's character map).</param>
    /// <param name="advanceWidth">The advance in hundredths of an em, or <see langword="null"/> for the font's own advance.</param>
    /// <param name="uOffset">The offset along the direction of advance, in hundredths of an em.</param>
    /// <param name="vOffset">The offset across the direction of advance, in hundredths of an em.</param>
    /// <param name="clusterCodeUnitCount">The number of UTF-16 code units of the cluster (1 when the markup has no cluster mapping).</param>
    /// <param name="clusterGlyphCount">The number of glyphs of the cluster (1 when the markup has no cluster mapping or leaves the count out).</param>
    /// <param name="flags">A fourth value after the offsets, when the markup has one; it is kept and does not affect drawing.</param>
    public XpsGlyphIndexEntry(
        int? glyphIndex = null,
        double? advanceWidth = null,
        double uOffset = 0,
        double vOffset = 0,
        int clusterCodeUnitCount = 1,
        int clusterGlyphCount = 1,
        int? flags = null)
    {
        GlyphIndex = glyphIndex;
        AdvanceWidth = advanceWidth;
        UOffset = uOffset;
        VOffset = vOffset;
        ClusterCodeUnitCount = clusterCodeUnitCount;
        ClusterGlyphCount = clusterGlyphCount;
        Flags = flags;
    }

    /// <summary>The glyph (0 to 65535) in the font; <see langword="null"/> when the markup does not give it.</summary>
    public int? GlyphIndex { get; }

    /// <summary>The advance width in hundredths of an em; <see langword="null"/> when the markup does not give it (use the font's advance).</summary>
    public double? AdvanceWidth { get; }

    /// <summary>The offset along the direction of advance, in hundredths of an em (0 when absent).</summary>
    public double UOffset { get; }

    /// <summary>The offset across the direction of advance, in hundredths of an em (0 when absent).</summary>
    public double VOffset { get; }

    /// <summary>The number of UTF-16 code units of the cluster this glyph starts (1 when absent).</summary>
    public int ClusterCodeUnitCount { get; }

    /// <summary>The number of glyphs of the cluster this glyph starts (1 when absent).</summary>
    public int ClusterGlyphCount { get; }

    /// <summary>The optional fourth value of the glyph metrics; it has no effect on drawing.</summary>
    public int? Flags { get; }
}
