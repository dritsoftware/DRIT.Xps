namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// A brush that paints with a radial gradient emanating from a focal point.
/// Maps to the <c>RadialGradientBrush</c> element (XSD type <c>CT_RadialGradientBrush</c>).
/// </summary>
public sealed class XpsRadialGradientBrush : XpsGradientBrush
{
    /// <summary>
    /// Center of the gradient ellipse.
    /// Coordinates are interpreted per <see cref="XpsGradientBrush.MappingMode"/>.
    /// XPS default when absent: <c>(0.5, 0.5)</c>.
    /// </summary>
    public XpsPoint Center { get; set; } = new XpsPoint(0.5, 0.5);

    /// <summary>
    /// Horizontal radius of the gradient ellipse.
    /// XPS default when absent: <c>0.5</c>.
    /// </summary>
    public double RadiusX { get; set; } = 0.5;

    /// <summary>
    /// Vertical radius of the gradient ellipse.
    /// XPS default when absent: <c>0.5</c>.
    /// </summary>
    public double RadiusY { get; set; } = 0.5;

    /// <summary>
    /// Focal point (origin) of the gradient; maps to 0.0 on each gradient stop's offset axis.
    /// Coordinates are interpreted per <see cref="XpsGradientBrush.MappingMode"/>.
    /// XPS default when absent: <c>(0.5, 0.5)</c>.
    /// </summary>
    public XpsPoint GradientOrigin { get; set; } = new XpsPoint(0.5, 0.5);
}
