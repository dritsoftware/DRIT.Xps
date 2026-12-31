namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>SolidColorBrush</c> element (XSD type <c>CT_SolidColorBrush</c>).
/// </summary>
internal sealed class XpsSolidColorBrushDto : XpsBrushDto
{
    // R; sRGB "#AARRGGBB" / "#RRGGBB"  or  scRGB "sc#a,r,g,b"  (ST_Color)
    public string? Color { get; set; }
}
