using System;
using System.Collections.Generic;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// A sequence of quadratic Bézier curves.
/// Maps to the <c>PolyQuadraticBezierSegment</c> element
/// (XSD type <c>CT_PolyQuadraticBezierSegment</c>).
/// </summary>
/// <remarks>
/// Each quadratic curve requires exactly two consecutive points: one control point
/// followed by the endpoint.  <see cref="Points"/> count must therefore be a
/// multiple of two; the mapper validates this constraint.
/// </remarks>
public sealed class XpsPolyQuadraticBezierSegment : XpsPathSegment
{
    /// <summary>
    /// Alternating control/endpoint coordinates in groups of two: (cp, endpoint).
    /// Count must be a multiple of 2.
    /// </summary>
    public IReadOnlyList<XpsPoint> Points { get; set; } = Array.Empty<XpsPoint>();
}
