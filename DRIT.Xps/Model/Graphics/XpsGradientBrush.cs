using System.Collections.Generic;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Abstract base for brushes that paint with a gradient ramp between two or more
/// color stops (<see cref="XpsLinearGradientBrush"/> and <see cref="XpsRadialGradientBrush"/>).
/// </summary>
public abstract class XpsGradientBrush : XpsBrush
{
    /// <summary>
    /// Behavior when the gradient does not fully cover the painted area.
    /// XPS default: <see cref="XpsSpreadMethod.Pad"/>.
    /// </summary>
    public XpsSpreadMethod SpreadMethod { get; set; } = XpsSpreadMethod.Pad;

    /// <summary>
    /// Coordinate space for the gradient key points (StartPoint/EndPoint or Center/GradientOrigin).
    /// Required in markup; always written. Default: <see cref="XpsBrushMappingMode.Absolute"/>.
    /// </summary>
    public XpsBrushMappingMode MappingMode { get; set; } =
        XpsBrushMappingMode.Absolute;

    /// <summary>
    /// Color space used for stop-to-stop interpolation.
    /// XPS default: <see cref="XpsColorInterpolationMode.SRgbLinearInterpolation"/>.
    /// </summary>
    public XpsColorInterpolationMode ColorInterpolationMode { get; set; } =
        XpsColorInterpolationMode.SRgbLinearInterpolation;

    /// <summary>
    /// Optional transform applied to the gradient coordinate space.
    /// </summary>
    public XpsMatrixTransform? Transform { get; set; }

    /// <summary>
    /// Ordered list of gradient stops defining the color ramp.
    /// At least one stop is required (validated by the mapper).
    /// </summary>
    public IList<XpsGradientStop> GradientStops { get; } = new List<XpsGradientStop>();
}
