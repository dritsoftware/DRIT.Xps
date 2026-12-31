namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Coordinate space used to interpret the <c>Viewbox</c> of a tile brush.
/// Maps to XSD type <c>ST_ViewUnits</c>; the attribute is required.
/// </summary>
/// <remarks>
/// In XPS the only legal value is <see cref="Absolute"/>: the viewbox is in the local coordinate space of the element being painted.
/// </remarks>
public enum XpsViewboxUnits
{
    /// <summary>
    /// Viewbox coordinates are in the local coordinate space of the element being painted.
    /// The only legal value.
    /// </summary>
    Absolute,
}
