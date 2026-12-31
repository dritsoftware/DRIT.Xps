namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Coordinate space used to interpret the <c>Viewport</c> of a tile brush or the key-point
/// coordinates of a gradient brush.
/// Maps to XSD type <c>ST_MappingMode</c>; the attribute is required.
/// </summary>
/// <remarks>
/// In XPS the only legal value is <see cref="Absolute"/> (the relative-to-bounding-box mode of WPF does not exist in XPS).
/// </remarks>
public enum XpsBrushMappingMode
{
    /// <summary>
    /// Coordinates are in the local coordinate space of the element being painted.
    /// The only legal value.
    /// </summary>
    Absolute,
}
