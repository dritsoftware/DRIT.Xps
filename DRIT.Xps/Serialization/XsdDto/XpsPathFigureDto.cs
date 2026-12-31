using System.Collections.Generic;

namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>PathFigure</c> element (XSD type <c>CT_PathFigure</c>).
/// </summary>
internal sealed class XpsPathFigureDto
{
    // R; start point as "x,y" string (ST_Point)
    public string? StartPoint { get; set; }

    // O; default false
    public bool? IsClosed { get; set; }

    // O; default true
    public bool? IsFilled { get; set; }

    // Segment children: PolyLineSegment | PolyBezierSegment |
    //                   PolyQuadraticBezierSegment | ArcSegment (order-preserving)
    public IList<XpsPathSegmentDto> Segments { get; } = new List<XpsPathSegmentDto>();
}
