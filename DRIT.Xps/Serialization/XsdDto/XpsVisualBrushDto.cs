namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>VisualBrush</c> element (XSD type <c>CT_VisualBrush</c>).
/// </summary>
/// <remarks>
/// The Visual source may be supplied in attribute form (a <c>{StaticResource key}</c>
/// reference stored in <see cref="VisualAttribute"/>) or in property-element form
/// (a Canvas, Path, or Glyphs child stored in <see cref="VisualElement"/>).
/// The two forms are mutually exclusive.
/// </remarks>
internal sealed class XpsVisualBrushDto : XpsBrushDto
{
    // O (attribute form): "{StaticResource key}" reference to a named visual
    public string? VisualAttribute { get; set; }
    // O (property-element form): <VisualBrush.Visual><Canvas|Path|Glyphs …/>
    public XpsVisualNodeDto? VisualElement { get; set; }

    // R; "left,top,width,height" tile viewport rectangle
    public string? Viewport { get; set; }

    // O; Absolute|RelativeToBoundingBox; default RelativeToBoundingBox
    public string? ViewportUnits { get; set; }

    // R; "left,top,width,height" source viewbox rectangle
    public string? Viewbox { get; set; }

    // O; ObjectBoundingBox (only legal value in XPS 1.0); default ObjectBoundingBox
    public string? ViewboxUnits { get; set; }

    // O; None|Tile|FlipX|FlipY|FlipXY; default None
    public string? TileMode { get; set; }

    // O (attribute form): inline matrix string or "{StaticResource key}"
    public string? TransformAttribute { get; set; }
    // O (property-element form): <VisualBrush.Transform><MatrixTransform …/>
    public XpsMatrixTransformDto? TransformElement { get; set; }
}
