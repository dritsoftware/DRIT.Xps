using System.Collections.Generic;

namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>RadialGradientBrush</c> element (XSD type <c>CT_RadialGradientBrush</c>).
/// </summary>
internal sealed class XpsRadialGradientBrushDto : XpsBrushDto
{
    // R; center of the ellipse "x,y"; default "0.5,0.5"
    public string? Center { get; set; }

    // R; horizontal radius; default 0.5
    public double? RadiusX { get; set; }

    // R; vertical radius; default 0.5
    public double? RadiusY { get; set; }

    // R; focal point "x,y"; default "0.5,0.5"
    public string? GradientOrigin { get; set; }

    // O; Pad|Reflect|Repeat; default Pad
    public string? SpreadMethod { get; set; }

    // O; Absolute|RelativeToBoundingBox; default RelativeToBoundingBox
    public string? MappingMode { get; set; }

    // O; ScRgbLinearInterpolation|SRgbLinearInterpolation; default SRgbLinearInterpolation
    public string? ColorInterpolationMode { get; set; }

    // O (attribute form): inline matrix string or "{StaticResource key}"
    public string? TransformAttribute { get; set; }
    // O (property-element form): <RadialGradientBrush.Transform><MatrixTransform …/>
    public XpsMatrixTransformDto? TransformElement { get; set; }

    // R; one or more GradientStop elements inside RadialGradientBrush.GradientStops
    public IList<XpsGradientStopDto> GradientStops { get; } = new List<XpsGradientStopDto>();
}
