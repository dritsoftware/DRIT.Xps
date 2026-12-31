namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// A brush that paints an area with a single, uniform color.
/// Maps to the <c>SolidColorBrush</c> element (XSD type <c>CT_SolidColorBrush</c>).
/// </summary>
public sealed class XpsSolidColorBrush : XpsBrush
{
    /// <summary>The color used to fill the painted area.</summary>
    public XpsColor Color { get; set; }
}
