using System.Collections.Generic;

namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>FixedPage</c> root element (XSD type <c>CT_FixedPage</c>).
/// </summary>
internal sealed class XpsFixedPageDto
{
    // R; page width in XPS units (1/96 inch)
    public double? Width { get; set; }

    // R; page height in XPS units (1/96 inch)
    public double? Height { get; set; }

    // O; "left,top,width,height" rectangle string (ST_RscRefAbsRect)
    public string? ContentBox { get; set; }

    // O; "left,top,width,height" rectangle string (ST_RscRefAbsRect)
    public string? BleedBox { get; set; }

    // R; BCP-47 language tag from xml:lang
    public string? Language { get; set; }

    // O
    public string? NavigateUri { get; set; }

    // O; FixedPage.Resources property element
    public XpsResourceDictionaryDto? Resources { get; set; }

    // Visual children: Canvas | Path | Glyphs elements (order-preserving)
    public IList<XpsVisualNodeDto> Children { get; } = new List<XpsVisualNodeDto>();
}
