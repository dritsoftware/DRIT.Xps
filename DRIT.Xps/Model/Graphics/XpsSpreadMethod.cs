namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Controls how a gradient brush tiles beyond its defined gradient span.
/// Maps to XSD type <c>ST_SpreadMethod</c>.
/// </summary>
public enum XpsSpreadMethod
{
    /// <summary>
    /// The terminal gradient color fills the remaining area.  XPS default.
    /// </summary>
    Pad,

    /// <summary>
    /// The gradient is alternately reflected to fill the area.
    /// </summary>
    Reflect,

    /// <summary>
    /// The gradient is repeated to fill the area.
    /// </summary>
    Repeat,
}
