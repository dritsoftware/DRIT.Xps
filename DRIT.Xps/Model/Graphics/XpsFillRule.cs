namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Controls which enclosed regions are considered "inside" a PathGeometry.
/// Maps to XSD type <c>ST_FillRule</c>.
/// </summary>
public enum XpsFillRule
{
    /// <summary>
    /// Regions are filled if the winding number for a point is non-zero.
    /// </summary>
    NonZero,

    /// <summary>
    /// Regions are filled if the winding number for a point is odd.
    /// XPS default when the attribute is absent.
    /// </summary>
    EvenOdd,
}
