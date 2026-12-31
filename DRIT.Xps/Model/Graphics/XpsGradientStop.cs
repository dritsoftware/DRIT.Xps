namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// A single color stop along a gradient ramp.
/// Maps to the <c>GradientStop</c> element (XSD type <c>CT_GradientStop</c>).
/// </summary>
public sealed class XpsGradientStop
{
    /// <summary>Color at this stop.</summary>
    public XpsColor Color { get; set; }

    /// <summary>
    /// Position of this stop along the gradient axis, in the range [0.0, 1.0].
    /// </summary>
    public double Offset { get; set; }
}
