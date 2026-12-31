using System.Collections.Generic;

namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>GradientStop</c> element (XSD type <c>CT_GradientStop</c>).
/// Used as a child of both <see cref="XpsLinearGradientBrushDto"/> and
/// <see cref="XpsRadialGradientBrushDto"/>.
/// </summary>
internal sealed class XpsGradientStopDto
{
    // R; sRGB / scRGB color string (ST_Color)
    public string? Color { get; set; }

    // R; gradient position in [0.0, 1.0]
    public double? Offset { get; set; }
}
