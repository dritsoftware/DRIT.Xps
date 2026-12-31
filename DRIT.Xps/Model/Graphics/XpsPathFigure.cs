using System.Collections.Generic;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// A connected sequence of geometry segments forming one sub-path within an
/// <see cref="XpsPathGeometry"/>.
/// Maps to the <c>PathFigure</c> element (XSD type <c>CT_PathFigure</c>).
/// </summary>
public sealed class XpsPathFigure
{
    /// <summary>Start coordinate of the figure.</summary>
    public XpsPoint StartPoint { get; set; }

    /// <summary>
    /// Whether the figure is automatically closed by a straight-line segment
    /// from the last segment endpoint back to <see cref="StartPoint"/>.
    /// XPS default: <see langword="false"/>.
    /// </summary>
    public bool IsClosed { get; set; }

    /// <summary>
    /// Whether the interior of the figure is considered for fill operations.
    /// XPS default: <see langword="true"/>.
    /// </summary>
    public bool IsFilled { get; set; } = true;

    /// <summary>
    /// Ordered list of segments composing this figure.
    /// </summary>
    public IList<XpsPathSegment> Segments { get; } = new List<XpsPathSegment>();
}
