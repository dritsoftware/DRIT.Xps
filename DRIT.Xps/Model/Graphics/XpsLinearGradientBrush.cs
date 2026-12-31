namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// A brush that paints with a linear gradient between two or more color stops.
/// Maps to the <c>LinearGradientBrush</c> element (XSD type <c>CT_LinearGradientBrush</c>).
/// </summary>
public sealed class XpsLinearGradientBrush : XpsGradientBrush
{
    /// <summary>
    /// Start point of the gradient axis.
    /// Coordinates are interpreted per <see cref="XpsGradientBrush.MappingMode"/>.
    /// XPS default when absent: <c>(0, 0)</c>.
    /// </summary>
    public XpsPoint StartPoint { get; set; }

    /// <summary>
    /// End point of the gradient axis.
    /// Coordinates are interpreted per <see cref="XpsGradientBrush.MappingMode"/>.
    /// XPS default when absent: <c>(1, 0)</c>.
    /// </summary>
    public XpsPoint EndPoint { get; set; } = new XpsPoint(1, 0);
}
