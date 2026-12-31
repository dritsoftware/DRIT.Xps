namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>PolyQuadraticBezierSegment</c> element
/// (XSD type <c>CT_PolyQuadraticBezierSegment</c>).
/// </summary>
/// <remarks>
/// XPS constraint: the <c>Points</c> list must contain a multiple of 2 entries
/// (one control point + one endpoint per quadratic Bézier curve).
/// </remarks>
internal sealed class XpsPolyQuadraticBezierSegmentDto : XpsPathSegmentDto
{
    // R; space-separated "x,y" pairs; count must be a multiple of 2 (ST_Points)
    public string? Points { get; set; }
}
