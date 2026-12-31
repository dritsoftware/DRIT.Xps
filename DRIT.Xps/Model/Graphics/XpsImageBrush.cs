namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// A brush that paints a tiled image resource.
/// Maps to the <c>ImageBrush</c> element (XSD type <c>CT_ImageBrush</c>).
/// </summary>
public sealed class XpsImageBrush : XpsBrush
{
    /// <summary>
    /// Part URI of the image resource within the XPS package.
    /// </summary>
    public string ImageSource { get; set; } = string.Empty;

    /// <summary>
    /// Rectangle defining the tile in the target coordinate space.
    /// Coordinates are interpreted per <see cref="ViewportUnits"/>.
    /// </summary>
    public XpsRect Viewport { get; set; }

    /// <summary>
    /// Coordinate space for <see cref="Viewport"/>.
    /// Required in markup; always written. Default: <see cref="XpsBrushMappingMode.Absolute"/>.
    /// </summary>
    public XpsBrushMappingMode ViewportUnits { get; set; } =
        XpsBrushMappingMode.Absolute;

    /// <summary>
    /// Rectangle within the source image that is mapped to the tile.
    /// </summary>
    public XpsRect Viewbox { get; set; }

    /// <summary>
    /// Coordinate space for <see cref="Viewbox"/>.
    /// Required in markup; always written. The only legal value is <see cref="XpsViewboxUnits.Absolute"/>.
    /// </summary>
    public XpsViewboxUnits ViewboxUnits { get; set; } = XpsViewboxUnits.Absolute;

    /// <summary>
    /// How the tile is repeated to fill an area larger than a single tile.
    /// XPS default: <see cref="XpsTileMode.None"/>.
    /// </summary>
    public XpsTileMode TileMode { get; set; } = XpsTileMode.None;

    /// <summary>
    /// Optional transform applied to the tile coordinate space.
    /// </summary>
    public XpsMatrixTransform? Transform { get; set; }
}
