using System.Collections.Generic;

namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>PathGeometry</c> element (XSD type <c>CT_PathGeometry</c>).
/// </summary>
internal sealed class XpsPathGeometryDto
{
    // O; abbreviated SDDLF path string (attribute form of Figures)
    public string? FiguresAttribute { get; set; }

    // O; NonZero|EvenOdd; default EvenOdd
    public string? FillRule { get; set; }

    // O (attribute form): inline matrix string "m11,m12,m21,m22,dx,dy" or "{StaticResource key}"
    public string? TransformAttribute { get; set; }
    // O (property-element form): <PathGeometry.Transform><MatrixTransform …/></PathGeometry.Transform>
    public XpsMatrixTransformDto? TransformElement { get; set; }

    // Property-element form: one or more PathFigure children
    // (only populated when FiguresAttribute is absent/unused)
    public IList<XpsPathFigureDto> Figures { get; } = new List<XpsPathFigureDto>();
}
