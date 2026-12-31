using System;
using System.Collections.Generic;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// Converts an elliptical arc given by its end points (the form of the XPS <c>ArcSegment</c>, the same as SVG's) into cubic Bézier curves: the centre
/// and the angles are found as in the SVG implementation notes (F.6.5), and the arc is split into pieces of at most a quarter turn.
/// </summary>
internal static class ArcConverter
{
    /// <summary>
    /// The curves (two control points and the end point each) of the arc from (<paramref name="x0"/>, <paramref name="y0"/>) to (<paramref name="x1"/>, <paramref name="y1"/>),
    /// or <see langword="null"/> when the arc is not an arc: a radius of 0 (the segment is a line) or the same start and end point (nothing is drawn).
    /// Radii that are too small are scaled up until the arc reaches the end point, as the standard says. <paramref name="clockwise"/> is the sweep direction in a
    /// coordinate system whose y axis points down.
    /// </summary>
    internal static List<(XpsPoint C1, XpsPoint C2, XpsPoint End)>? ToBeziers(
        double x0, double y0, double rx, double ry, double rotationDegrees, bool largeArc, bool clockwise, double x1, double y1)
    {
        rx = Math.Abs(rx);
        ry = Math.Abs(ry);
        if (double.IsNaN(rx) || double.IsNaN(ry) || rx == 0 || ry == 0 || double.IsInfinity(rx) || double.IsInfinity(ry))
        {
            return null;
        }

        if (x0 == x1 && y0 == y1)
        {
            return null;
        }

        var phi = rotationDegrees * Math.PI / 180.0;
        var cosPhi = Math.Cos(phi);
        var sinPhi = Math.Sin(phi);

        // the end points in the frame of the ellipse, centred on the midpoint of the chord
        var dx2 = (x0 - x1) / 2.0;
        var dy2 = (y0 - y1) / 2.0;
        var x1p = cosPhi * dx2 + sinPhi * dy2;
        var y1p = -sinPhi * dx2 + cosPhi * dy2;

        // radii that are too small for the chord are enlarged until the ellipse just reaches both points
        var lambda = (x1p * x1p) / (rx * rx) + (y1p * y1p) / (ry * ry);
        if (lambda > 1)
        {
            var scale = Math.Sqrt(lambda);
            rx *= scale;
            ry *= scale;
        }

        var rx2 = rx * rx;
        var ry2 = ry * ry;
        var numerator = rx2 * ry2 - rx2 * y1p * y1p - ry2 * x1p * x1p;
        var denominator = rx2 * y1p * y1p + ry2 * x1p * x1p;
        var coefficient = denominator == 0 ? 0 : Math.Sqrt(Math.Max(0, numerator / denominator));
        if (largeArc == clockwise)
        {
            coefficient = -coefficient;
        }

        var cxp = coefficient * rx * y1p / ry;
        var cyp = -coefficient * ry * x1p / rx;
        var cx = cosPhi * cxp - sinPhi * cyp + (x0 + x1) / 2.0;
        var cy = sinPhi * cxp + cosPhi * cyp + (y0 + y1) / 2.0;

        var ux = (x1p - cxp) / rx;
        var uy = (y1p - cyp) / ry;
        var vx = (-x1p - cxp) / rx;
        var vy = (-y1p - cyp) / ry;
        var theta1 = Math.Atan2(uy, ux);
        var delta = Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
        if (!clockwise && delta > 0)
        {
            delta -= 2 * Math.PI;
        }
        else if (clockwise && delta < 0)
        {
            delta += 2 * Math.PI;
        }

        // pieces of at most a quarter turn; a Bézier approximates a quarter circle to about 0.03% of the radius
        var pieces = Math.Max(1, (int)Math.Ceiling(Math.Abs(delta) / (Math.PI / 2) - 1e-9));
        var step = delta / pieces;
        var k = 4.0 / 3.0 * Math.Tan(step / 4.0);
        var result = new List<(XpsPoint, XpsPoint, XpsPoint)>(pieces);
        var angle = theta1;
        for (var i = 0; i < pieces; i++)
        {
            var next = angle + step;
            var cosA = Math.Cos(angle);
            var sinA = Math.Sin(angle);
            var cosB = Math.Cos(next);
            var sinB = Math.Sin(next);

            // control points on the unit circle, then onto the ellipse
            var p1x = cosA - k * sinA;
            var p1y = sinA + k * cosA;
            var p2x = cosB + k * sinB;
            var p2y = sinB - k * cosB;

            XpsPoint Map(double ex, double ey) => new(
                cx + rx * cosPhi * ex - ry * sinPhi * ey,
                cy + rx * sinPhi * ex + ry * cosPhi * ey);

            var end = i == pieces - 1 ? new XpsPoint(x1, y1) : Map(cosB, sinB);
            result.Add((Map(p1x, p1y), Map(p2x, p2y), end));
            angle = next;
        }

        return result;
    }
}
