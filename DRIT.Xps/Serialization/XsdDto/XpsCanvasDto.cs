using System.Collections.Generic;

namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>Canvas</c> element (XSD type <c>CT_Canvas</c>).
/// </summary>
internal sealed class XpsCanvasDto : XpsVisualNodeDto
{
    // O; default false
    public bool? SnapsToDevicePixels { get; set; }

    // O; x:Uid attribute
    public string? Uid { get; set; }

    // O; Canvas.Resources property element
    public XpsResourceDictionaryDto? Resources { get; set; }

    // Visual children: Canvas | Path | Glyphs (order-preserving)
    public IList<XpsVisualNodeDto> Children { get; } = new List<XpsVisualNodeDto>();
}
