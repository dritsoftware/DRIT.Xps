using System.Collections.Generic;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Defines a 2-D geometric shape as an ordered collection of <see cref="XpsPathFigure"/>
/// instances.
/// Maps to the <c>PathGeometry</c> element (XSD type <c>CT_PathGeometry</c>).
/// </summary>
/// <remarks>
/// Abbreviated path data (the SDDLF mini-language from <c>PathGeometry/@Figures</c>
/// or <c>Path/@Data</c>) is expanded into explicit <see cref="Figures"/> by the
/// mapper; the curated model always uses the explicit form.
/// </remarks>
public sealed class XpsPathGeometry
{
    /// <summary>
    /// Rule determining which enclosed regions are filled.
    /// XPS default: <see cref="XpsFillRule.EvenOdd"/>.
    /// </summary>
    public XpsFillRule FillRule { get; set; } = XpsFillRule.EvenOdd;

    /// <summary>
    /// Optional transform applied to the geometry before it is used for hit-testing
    /// or rendering (e.g. for clip paths).
    /// </summary>
    public XpsMatrixTransform? Transform { get; set; }

    /// <summary>
    /// Ordered list of figures that jointly define this geometry.
    /// </summary>
    public IList<XpsPathFigure> Figures { get; } = new List<XpsPathFigure>();
}
