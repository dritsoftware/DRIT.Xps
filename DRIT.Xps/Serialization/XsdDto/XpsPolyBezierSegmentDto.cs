namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>PolyBezierSegment</c> element (XSD type <c>CT_PolyBezierSegment</c>).
/// </summary>
/// <remarks>
/// XPS constraint: the <c>Points</c> list must contain a multiple of 3 entries
/// (two control points + one endpoint per cubic Bézier curve).
/// </remarks>
internal sealed class XpsPolyBezierSegmentDto : XpsPathSegmentDto
{
    // R; space-separated "x,y" pairs; count must be a multiple of 3 (ST_Points)
    public string? Points { get; set; }
}
