namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>Path</c> element (XSD type <c>CT_Path</c>).
/// </summary>
internal sealed class XpsPathDto : XpsVisualNodeDto
{
    // ---- Geometry (Data) -------------------------------------------------------
    // Attribute form: abbreviated path string (SDDLF mini-language) or "{StaticResource key}"
    public string? DataAttribute { get; set; }
    // Property-element form: <Path.Data><PathGeometry …/></Path.Data>
    public XpsPathGeometryDto? DataElement { get; set; }

    // ---- Fill ------------------------------------------------------------------
    // Attribute form: sRGB color string or "{StaticResource key}"
    public string? FillAttribute { get; set; }
    // Property-element form: <Path.Fill><[Brush]/></Path.Fill>
    public XpsBrushDto? FillElement { get; set; }

    // ---- Stroke ----------------------------------------------------------------
    // Attribute form: sRGB color string or "{StaticResource key}"
    public string? StrokeAttribute { get; set; }
    // Property-element form: <Path.Stroke><[Brush]/></Path.Stroke>
    public XpsBrushDto? StrokeElement { get; set; }

    // ---- Stroke styling --------------------------------------------------------
    // O; default 1.0
    public double? StrokeThickness { get; set; }
    // O; space-separated doubles; null = solid (no dash)
    public string? StrokeDashArray { get; set; }
    // O; default 0.0
    public double? StrokeDashOffset { get; set; }
    // O; Flat|Round|Square|Triangle; default Flat
    public string? StrokeDashCap { get; set; }
    // O; Flat|Round|Square|Triangle; default Flat
    public string? StrokeStartLineCap { get; set; }
    // O; Flat|Round|Square|Triangle; default Flat
    public string? StrokeEndLineCap { get; set; }
    // O; Miter|Bevel|Round; default Miter
    public string? StrokeLineJoin { get; set; }
    // O; default 10.0
    public double? StrokeMiterLimit { get; set; }

    // ---- Rendering hints -------------------------------------------------------
    // O; default false
    public bool? SnapsToDevicePixels { get; set; }
}
