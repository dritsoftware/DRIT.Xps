namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Shape used at segment join points in a stroke.
/// Maps to XSD type <c>ST_LineJoin</c>.
/// </summary>
public enum XpsLineJoin
{
    /// <summary>
    /// Sharp corner extending to the miter limit.  XPS default.
    /// </summary>
    Miter,

    /// <summary>Beveled (clipped) corner.</summary>
    Bevel,

    /// <summary>Rounded corner.</summary>
    Round,
}
