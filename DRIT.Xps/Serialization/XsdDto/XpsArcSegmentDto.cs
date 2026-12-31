namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>ArcSegment</c> element (XSD type <c>CT_ArcSegment</c>).
/// </summary>
internal sealed class XpsArcSegmentDto : XpsPathSegmentDto
{
    // R; arc endpoint as "x,y" string (ST_Point)
    public string? Point { get; set; }

    // R; ellipse radii as "rx,ry" string (ST_Size); both values must be positive
    public string? Size { get; set; }

    // R; clockwise rotation of the ellipse x-axis, in degrees
    public double? RotationAngle { get; set; }

    // R; true = use the large arc (≥ 180°), false = use the small arc
    public bool? IsLargeArc { get; set; }

    // R; Clockwise | Counterclockwise
    public string? SweepDirection { get; set; }
}
