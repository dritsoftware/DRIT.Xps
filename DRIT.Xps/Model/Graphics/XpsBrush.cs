namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Abstract base for all XPS brush types.
/// </summary>
public abstract class XpsBrush
{
    /// <summary>
    /// Overall opacity multiplier applied on top of any per-color alpha.
    /// XPS default: <c>1.0</c> (fully opaque).
    /// </summary>
    public double Opacity { get; set; } = 1.0;
}
