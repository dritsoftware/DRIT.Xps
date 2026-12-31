using System.Collections.Generic;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// An XPS <c>Path</c> element: a geometric shape optionally filled and stroked.
/// Maps to XSD type <c>CT_Path</c>.
/// </summary>
public sealed class XpsPathNode : XpsVisualNode
{
    // ---- Geometry --------------------------------------------------------------

    /// <summary>
    /// Geometry of the shape.  <see langword="null"/> if absent (nothing is rendered).
    /// </summary>
    public XpsPathGeometry? Data { get; set; }

    // ---- Fill ------------------------------------------------------------------

    /// <summary>
    /// Brush used to fill the area enclosed by <see cref="Data"/>.
    /// <see langword="null"/> means no fill is applied.
    /// </summary>
    public XpsBrush? Fill { get; set; }

    // ---- Stroke ----------------------------------------------------------------

    /// <summary>
    /// Brush used to stroke the outline of <see cref="Data"/>.
    /// <see langword="null"/> means no stroke is applied.
    /// </summary>
    public XpsBrush? Stroke { get; set; }

    /// <summary>Stroke line width in XPS units.  XPS default: <c>1.0</c>.</summary>
    public double StrokeThickness { get; set; } = 1.0;

    /// <summary>
    /// Dash pattern as a sequence of dash and gap lengths, relative to
    /// <see cref="StrokeThickness"/>.  <see langword="null"/> means a solid stroke.
    /// </summary>
    public IReadOnlyList<double>? StrokeDashArray { get; set; }

    /// <summary>
    /// Offset into the dash pattern at which rendering begins.
    /// XPS default: <c>0.0</c>.
    /// </summary>
    public double StrokeDashOffset { get; set; }

    /// <summary>Cap shape at each end of a dash.  XPS default: <see cref="XpsDashCap.Flat"/>.</summary>
    public XpsDashCap StrokeDashCap { get; set; } = XpsDashCap.Flat;

    /// <summary>Cap at the path start.  XPS default: <see cref="XpsLineCap.Flat"/>.</summary>
    public XpsLineCap StrokeStartLineCap { get; set; } = XpsLineCap.Flat;

    /// <summary>Cap at the path end.  XPS default: <see cref="XpsLineCap.Flat"/>.</summary>
    public XpsLineCap StrokeEndLineCap { get; set; } = XpsLineCap.Flat;

    /// <summary>Join style at segment corners.  XPS default: <see cref="XpsLineJoin.Miter"/>.</summary>
    public XpsLineJoin StrokeLineJoin { get; set; } = XpsLineJoin.Miter;

    /// <summary>
    /// Maximum ratio of miter length to half stroke width before the join reverts
    /// to a bevel.  XPS default: <c>10.0</c>.
    /// </summary>
    public double StrokeMiterLimit { get; set; } = 10.0;

    // ---- Rendering hints -------------------------------------------------------

    /// <summary>
    /// When <see langword="true"/>, edges snap to device pixels.
    /// XPS default: <see langword="false"/>.
    /// </summary>
    public bool SnapsToDevicePixels { get; set; }
}
