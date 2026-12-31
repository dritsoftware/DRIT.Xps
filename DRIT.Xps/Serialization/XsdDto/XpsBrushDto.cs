namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// Abstract DTO base for all XPS brush types.
/// </summary>
internal abstract class XpsBrushDto
{
    // O; default 1.0 — multiplied with any per-channel alpha already present in colors
    public double? Opacity { get; set; }
}
