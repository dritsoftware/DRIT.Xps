using System.Collections.Generic;

namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>LinearGradientBrush</c> element (XSD type <c>CT_LinearGradientBrush</c>).
/// </summary>
internal sealed class XpsLinearGradientBrushDto : XpsBrushDto
{
    // R; gradient start point "x,y"; default when absent is "0,0"
    public string? StartPoint { get; set; }

    // R; gradient end point "x,y"; default when absent is "1,0"
    public string? EndPoint { get; set; }

    // O; Pad|Reflect|Repeat; default Pad
    public string? SpreadMethod { get; set; }

    // O; Absolute|RelativeToBoundingBox; default RelativeToBoundingBox
    public string? MappingMode { get; set; }

    // O; ScRgbLinearInterpolation|SRgbLinearInterpolation; default SRgbLinearInterpolation
    public string? ColorInterpolationMode { get; set; }

    // O (attribute form): inline matrix string or "{StaticResource key}"
    public string? TransformAttribute { get; set; }
    // O (property-element form): <LinearGradientBrush.Transform><MatrixTransform …/>
    public XpsMatrixTransformDto? TransformElement { get; set; }

    // R; one or more GradientStop elements inside LinearGradientBrush.GradientStops
    public IList<XpsGradientStopDto> GradientStops { get; } = new List<XpsGradientStopDto>();
}
