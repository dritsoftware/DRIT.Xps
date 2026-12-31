namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// A brush that paints a tiled rendering of a visual sub-tree.
/// Maps to the <c>VisualBrush</c> element (XSD type <c>CT_VisualBrush</c>).
/// </summary>
/// <remarks>
/// The <see cref="Visual"/> property holds the resolved visual node.  Resource
/// references (<c>VisualBrush/@Visual = "{StaticResource key}"</c>) are resolved
/// by the mapper before the curated model is returned to callers.
/// </remarks>
public sealed class XpsVisualBrush : XpsBrush
{
    /// <summary>
    /// The visual sub-tree that provides the tile content.
    /// <see langword="null"/> if the Visual was absent (which is valid; the tile is empty).
    /// </summary>
    public XpsVisualNode? Visual { get; set; }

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
    /// Rectangle within the visual content that is mapped to the tile.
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
