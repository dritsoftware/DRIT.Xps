using System;
using System.Collections.Generic;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// A sequence of cubic Bézier curves.
/// Maps to the <c>PolyBezierSegment</c> element (XSD type <c>CT_PolyBezierSegment</c>).
/// </summary>
/// <remarks>
/// Each cubic curve requires exactly three consecutive points: two control points
/// followed by the endpoint.  <see cref="Points"/> count must therefore be a
/// multiple of three; the mapper validates this constraint.
/// </remarks>
public sealed class XpsPolyBezierSegment : XpsPathSegment
{
    /// <summary>
    /// Alternating control/endpoint coordinates in groups of three: (cp1, cp2, endpoint).
    /// Count must be a multiple of 3.
    /// </summary>
    public IReadOnlyList<XpsPoint> Points { get; set; } = Array.Empty<XpsPoint>();
}
