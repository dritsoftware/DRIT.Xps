using System;
using System.Collections.Generic;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// A sequence of straight-line segments connecting successive points.
/// Maps to the <c>PolyLineSegment</c> element (XSD type <c>CT_PolyLineSegment</c>).
/// </summary>
public sealed class XpsPolyLineSegment : XpsPathSegment
{
    /// <summary>
    /// Ordered list of endpoint coordinates.  Each point defines the end of one
    /// straight-line segment from the preceding point (or the figure start point).
    /// </summary>
    public IReadOnlyList<XpsPoint> Points { get; set; } = Array.Empty<XpsPoint>();
}
