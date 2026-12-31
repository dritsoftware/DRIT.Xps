namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// Abstract DTO base for all XPS path-segment types.
/// </summary>
internal abstract class XpsPathSegmentDto
{
    // O; default true — whether the segment contributes to stroke rendering
    public bool? IsStroked { get; set; }
}
