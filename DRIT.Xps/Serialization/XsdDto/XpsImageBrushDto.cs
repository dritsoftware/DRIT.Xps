namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>ImageBrush</c> element (XSD type <c>CT_ImageBrush</c>).
/// </summary>
internal sealed class XpsImageBrushDto : XpsBrushDto
{
    // R; relative URI to the image resource part
    public string? ImageSource { get; set; }

    // R; "left,top,width,height" tile viewport rectangle
    public string? Viewport { get; set; }

    // O; Absolute|RelativeToBoundingBox; default RelativeToBoundingBox
    public string? ViewportUnits { get; set; }

    // R; "left,top,width,height" source image viewbox rectangle
    public string? Viewbox { get; set; }

    // O; ObjectBoundingBox (only legal XPS 1.0 value); default ObjectBoundingBox
    public string? ViewboxUnits { get; set; }

    // O; None|Tile|FlipX|FlipY|FlipXY; default None
    public string? TileMode { get; set; }

    // O (attribute form): inline matrix string or "{StaticResource key}"
    public string? TransformAttribute { get; set; }
    // O (property-element form): <ImageBrush.Transform><MatrixTransform …/>
    public XpsMatrixTransformDto? TransformElement { get; set; }
}
