namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>Glyphs</c> element (XSD type <c>CT_Glyphs</c>).
/// </summary>
internal sealed class XpsGlyphsDto : XpsVisualNodeDto
{
    // ---- Required glyph attributes --------------------------------------------
    // R; relative URI to the font resource part
    public string? FontUri { get; set; }
    // R; em-size in XPS units
    public double? FontRenderingEmSize { get; set; }
    // R; X coordinate of the glyph run origin
    public double? OriginX { get; set; }
    // R; Y coordinate of the glyph run origin
    public double? OriginY { get; set; }

    // ---- Content -------------------------------------------------------------
    // O; Unicode character string
    public string? UnicodeString { get; set; }
    // O; raw XPS glyph-indices / advance-widths / offset string
    public string? Indices { get; set; }

    // ---- Fill ----------------------------------------------------------------
    // Attribute form: sRGB color string or "{StaticResource key}"; default #FF000000
    public string? FillAttribute { get; set; }
    // Property-element form: <Glyphs.Fill><[Brush]/></Glyphs.Fill>
    public XpsBrushDto? FillElement { get; set; }

    // ---- Text style ----------------------------------------------------------
    // O; None|ItalicSimulation|BoldSimulation|BoldItalicSimulation; default None
    public string? StyleSimulations { get; set; }
    // O; bidirectional nesting level; default 0
    public int? BidiLevel { get; set; }
    // O; default false
    public bool? IsSideways { get; set; }
    // O; BCP-47 language tag
    public string? Language { get; set; }
}
