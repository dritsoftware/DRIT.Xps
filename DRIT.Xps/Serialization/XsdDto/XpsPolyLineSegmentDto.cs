namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>PolyLineSegment</c> element (XSD type <c>CT_PolyLineSegment</c>).
/// </summary>
internal sealed class XpsPolyLineSegmentDto : XpsPathSegmentDto
{
    // R; space-separated "x,y" pairs (ST_Points)
    public string? Points { get; set; }
}
