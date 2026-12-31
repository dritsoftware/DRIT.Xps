namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// An XPS <c>Glyphs</c> element: a run of glyphs rendered from a font resource.
/// Maps to XSD type <c>CT_Glyphs</c>.
/// </summary>
public sealed class XpsGlyphsNode : XpsVisualNode
{
    // ---- Required ---------------------------------------------------------------

    /// <summary>
    /// Part URI of the font resource within the XPS package (required in XPS markup).
    /// </summary>
    public string FontUri { get; set; } = string.Empty;

    /// <summary>
    /// Font rendering em-size in XPS units (required in XPS markup).
    /// </summary>
    public double FontRenderingEmSize { get; set; }

    /// <summary>X coordinate of the glyph run origin in XPS units (required).</summary>
    public double OriginX { get; set; }

    /// <summary>Y coordinate of the glyph run origin in XPS units (required).</summary>
    public double OriginY { get; set; }

    // ---- Content ----------------------------------------------------------------

    /// <summary>
    /// Unicode character string represented by this glyph run.
    /// May be omitted when <see cref="Indices"/> provides all positioning information.
    /// </summary>
    public string? UnicodeString { get; set; }

    /// <summary>
    /// XPS glyph-indices and advance-width/offset data in the compact index notation.
    /// May be omitted when <see cref="UnicodeString"/> is sufficient.
    /// </summary>
    public string? Indices { get; set; }

    // ---- Appearance -------------------------------------------------------------

    /// <summary>
    /// Brush used to fill the glyph outlines.
    /// <see langword="null"/> means the default (opaque black) is used by the renderer.
    /// XPS spec default: <c>#FF000000</c>.
    /// </summary>
    public XpsBrush? Fill { get; set; }

    /// <summary>
    /// Simulated style applied to glyph rendering.
    /// XPS default: <see cref="XpsStyleSimulations.None"/>.
    /// </summary>
    public XpsStyleSimulations StyleSimulations { get; set; } = XpsStyleSimulations.None;

    // ---- Bidi and orientation ---------------------------------------------------

    /// <summary>
    /// Bidirectional nesting level (even = left-to-right, odd = right-to-left).
    /// XPS default: <c>0</c>.
    /// </summary>
    public int BidiLevel { get; set; }

    /// <summary>
    /// When <see langword="true"/>, the glyph run is rendered rotated 90° clockwise
    /// (vertical layout).  XPS default: <see langword="false"/>.
    /// </summary>
    public bool IsSideways { get; set; }

    // ---- Localization -----------------------------------------------------------

    /// <summary>BCP-47 language tag for this glyph run.</summary>
    public string? Language { get; set; }
}
