using System;
using System.Collections.Generic;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Geometry;

namespace DRIT.Xps.Rendering.Internal.Gradients;

/// <summary>
/// A gradient as solid bands, for a format that has no gradient of its own that can be relied on (EMF and WMF: GDI and GDI+ draw their gradient records in ways that differ from each other and
/// from the standard). A linear gradient is strips across its axis; a radial gradient with its focus at the centre is discs, the outer one first (each painted over the one before). The
/// colours are those of the brush that the SVG output uses (all the stops of the pre-processing, spread method included), so a gradient is the same in every format; the bands are as many as
/// the colours change by (two levels of one channel each at most, 256 to a period), each a little longer than its share so that no seam shows between two anti-aliased edges. The caller paints
/// them with the shape of the element as the clip.
/// </summary>
internal static class GradientBands
{
    /// <summary>The most bands one gradient may have (a gradient that repeats many times over a large shape is a bitmap instead).</summary>
    internal const int MaxBands = 1500;

    /// <summary>The most periods of a repeating gradient that are written.</summary>
    internal const int MaxPeriods = 32;

    /// <summary>A band: a colour and the area it covers, in the coordinates of the element.</summary>
    internal sealed class Band : IDisposable
    {
        internal Band(Color color, GraphicsPath shape)
        {
            Color = color;
            Shape = shape;
        }

        internal Color Color { get; }

        internal GraphicsPath Shape { get; }

        public void Dispose() => Shape.Dispose();
    }

    /// <summary>The bands of a linear gradient over <paramref name="bounds"/> (in the coordinates of the element), or false with the <paramref name="reason"/>.</summary>
    internal static bool TryLinear(LinearGradientBrush brush, RectangleF bounds, out List<Band> bands, out string reason)
    {
        bands = new List<Band>();
        reason = string.Empty;
        var blend = brush.InterpolationColors;
        if (!Usable(blend, out reason))
        {
            return false;
        }

        using var toBrush = brush.Transform.Clone();
        if (!toBrush.IsInvertible)
        {
            reason = "the brush transform cannot be inverted";
            return false;
        }

        using var fromBrush = toBrush.Clone();
        fromBrush.Invert();
        var corners = new[] { new PointF(bounds.Left, bounds.Top), new PointF(bounds.Right, bounds.Top), new PointF(bounds.Right, bounds.Bottom), new PointF(bounds.Left, bounds.Bottom) };
        fromBrush.TransformPoints(corners);

        // the axis, and the unit steps along it (t) and across it (n), in the space of the brush
        double ax = brush.Point2.X - brush.Point1.X, ay = brush.Point2.Y - brush.Point1.Y;
        var lengthSquared = ax * ax + ay * ay;
        if (!(lengthSquared > 1e-12))
        {
            reason = "the gradient has no length";
            return false;
        }

        var length = Math.Sqrt(lengthSquared);
        double nx = -ay / length, ny = ax / length;
        double tMin = double.MaxValue, tMax = double.MinValue, nMin = double.MaxValue, nMax = double.MinValue;
        foreach (var c in corners)
        {
            var t = ((c.X - brush.Point1.X) * ax + (c.Y - brush.Point1.Y) * ay) / lengthSquared;
            var n = (c.X - brush.Point1.X) * nx + (c.Y - brush.Point1.Y) * ny;
            tMin = Math.Min(tMin, t);
            tMax = Math.Max(tMax, t);
            nMin = Math.Min(nMin, n);
            nMax = Math.Max(nMax, n);
        }

        nMin -= 1;
        nMax += 1;
        if (!Breakpoints(blend, brush.WrapMode, tMin, tMax, out var points, out var step, out reason))
        {
            return false;
        }

        var spans = Spans(blend, brush.WrapMode, points);
        for (var i = 0; i < spans.Count; i++)
        {
            var (from, to, color) = spans[i];
            if (i < spans.Count - 1)
            {
                to += step * 0.6; // a little over the next band
            }

            var quad = new[]
            {
                new PointF((float)(brush.Point1.X + from * ax + nMin * nx), (float)(brush.Point1.Y + from * ay + nMin * ny)),
                new PointF((float)(brush.Point1.X + to * ax + nMin * nx), (float)(brush.Point1.Y + to * ay + nMin * ny)),
                new PointF((float)(brush.Point1.X + to * ax + nMax * nx), (float)(brush.Point1.Y + to * ay + nMax * ny)),
                new PointF((float)(brush.Point1.X + from * ax + nMax * nx), (float)(brush.Point1.Y + from * ay + nMax * ny)),
            };
            toBrush.TransformPoints(quad);
            var shape = new GraphicsPath();
            shape.AddPolygon(quad);
            bands.Add(new Band(color, shape));
        }

        return true;
    }

    /// <summary>
    /// The bands of a radial gradient whose focus is at the centre (the brush that <c>VectorGradient</c> makes: the unit circle, moved and stretched by the brush transform), discs from the
    /// outside in; or false with the <paramref name="reason"/>.
    /// </summary>
    internal static bool TryRadial(PathGradientBrush brush, RectangleF bounds, out List<Band> bands, out string reason)
    {
        bands = new List<Band>();
        reason = string.Empty;
        var focus = brush.FocusScales;
        if (Math.Abs(focus.X) > 1e-6 || Math.Abs(focus.Y) > 1e-6)
        {
            reason = "the focus is not at the centre";
            return false;
        }

        var blend = brush.InterpolationColors;
        if (blend is null || !Usable(blend, out reason))
        {
            if (reason.Length == 0)
            {
                reason = "the gradient has no colours";
            }

            return false;
        }

        using var toBrush = brush.Transform.Clone();
        if (!toBrush.IsInvertible)
        {
            reason = "the brush transform cannot be inverted";
            return false;
        }

        using var fromBrush = toBrush.Clone();
        fromBrush.Invert();
        var corners = new[] { new PointF(bounds.Left, bounds.Top), new PointF(bounds.Right, bounds.Top), new PointF(bounds.Right, bounds.Bottom), new PointF(bounds.Left, bounds.Bottom) };
        fromBrush.TransformPoints(corners);
        var centre = brush.CenterPoint;
        double rMax = 0;
        foreach (var c in corners)
        {
            rMax = Math.Max(rMax, Math.Sqrt((c.X - centre.X) * (c.X - centre.X) + (c.Y - centre.Y) * (c.Y - centre.Y)));
        }

        if (!Breakpoints(blend, brush.WrapMode, 0, rMax, out var points, out _, out reason))
        {
            return false;
        }

        // from the centre out, then painted from the outside in: each disc reaches the outer edge of its band (and a little over the next, which is painted after it, so it is under it)
        var spans = Spans(blend, brush.WrapMode, points);
        for (var i = spans.Count - 1; i >= 0; i--)
        {
            var (_, to, color) = spans[i];
            var radius = (float)to;
            var shape = new GraphicsPath();
            shape.AddEllipse(centre.X - radius, centre.Y - radius, 2 * radius, 2 * radius);
            shape.Transform(toBrush);
            bands.Add(new Band(color, shape));
        }

        return true;
    }

    // ---- the stops --------------------------------------------------------------------------------------------------------------

    private static bool Usable(ColorBlend blend, out string reason)
    {
        reason = string.Empty;
        if (blend.Colors.Length == 0)
        {
            reason = "the gradient has no colours";
            return false;
        }

        foreach (var color in blend.Colors)
        {
            if (color.A != 255)
            {
                reason = "the gradient has transparent stops, which bands cannot blend";
                return false;
            }
        }

        return true;
    }

    // the colour at the position u of the stops (0 to 1)
    private static Color At(ColorBlend blend, double u)
    {
        var n = Math.Min(blend.Colors.Length, blend.Positions.Length);
        if (n == 1 || u <= blend.Positions[0])
        {
            return blend.Colors[0];
        }

        if (u >= blend.Positions[n - 1])
        {
            return blend.Colors[n - 1];
        }

        for (var i = 1; i < n; i++)
        {
            double p0 = blend.Positions[i - 1], p1 = blend.Positions[i];
            if (u > p1)
            {
                continue;
            }

            var k = Math.Abs(p1 - p0) < 1e-9 ? 0 : (u - p0) / (p1 - p0);
            Color a = blend.Colors[i - 1], b = blend.Colors[i];
            return Color.FromArgb(255, Lerp(a.R, b.R, k), Lerp(a.G, b.G, k), Lerp(a.B, b.B, k));
        }

        return blend.Colors[n - 1];
    }

    private static int Lerp(int a, int b, double k) => (int)Math.Round(a + (b - a) * k);

    // the position in the stops of the parameter t of the brush (the spread method)
    private static double Wrap(double t, WrapMode wrap)
    {
        if (wrap == WrapMode.Clamp)
        {
            return Math.Max(0, Math.Min(1, t));
        }

        var floor = Math.Floor(t);
        var frac = t - floor;
        var odd = ((long)floor & 1) != 0;
        return wrap == WrapMode.Tile ? frac : odd ? 1 - frac : frac;
    }

    // Where the colour changes from one band to the next over [tMin, tMax]: every 1/steps inside the part where it changes (0 to 1 when the brush clamps, whole periods when it repeats).
    // The steps are as many as the colours change by (two levels of a channel each, at most), at most 256 to a period.
    private static bool Breakpoints(ColorBlend blend, WrapMode wrap, double tMin, double tMax, out List<double> points, out double step, out string reason)
    {
        points = new List<double>();
        reason = string.Empty;
        double change = 0;
        var n = Math.Min(blend.Colors.Length, blend.Positions.Length);
        for (var i = 1; i < n; i++)
        {
            Color a = blend.Colors[i - 1], b = blend.Colors[i];
            change += Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
        }

        var steps = (int)Math.Max(8, Math.Min(256, Math.Ceiling(change / 2)));
        step = 1.0 / steps;
        if (wrap == WrapMode.Clamp)
        {
            points.Add(tMin);
            for (var k = 0; k <= steps; k++)
            {
                var p = k * step;
                if (p > tMin && p < tMax)
                {
                    points.Add(p);
                }
            }

            points.Add(tMax);
            return Distinct(points, out reason);
        }

        var first = Math.Floor(tMin);
        var last = Math.Ceiling(tMax);
        if (last - first > MaxPeriods || (last - first) * steps > MaxBands)
        {
            reason = "the gradient repeats " + (last - first) + " times over the shape: more bands than are worth writing";
            return false;
        }

        for (var k = 0; k <= (last - first) * steps; k++)
        {
            points.Add(first + k * step);
        }

        return Distinct(points, out reason);
    }

    private static bool Distinct(List<double> points, out string reason)
    {
        reason = string.Empty;
        points.Sort();
        for (var i = points.Count - 1; i > 0; i--)
        {
            if (points[i] - points[i - 1] < 1e-9)
            {
                points.RemoveAt(i);
            }
        }

        if (points.Count < 2)
        {
            reason = "the gradient covers nothing";
            return false;
        }

        return true;
    }

    // the bands between the breakpoints, each with the colour at its middle; neighbours of one colour are one band
    private static List<(double From, double To, Color Color)> Spans(ColorBlend blend, WrapMode wrap, List<double> points)
    {
        var spans = new List<(double, double, Color)>();
        for (var i = 0; i + 1 < points.Count; i++)
        {
            var color = At(blend, Wrap((points[i] + points[i + 1]) / 2, wrap));
            if (spans.Count > 0 && spans[spans.Count - 1].Item3.ToArgb() == color.ToArgb())
            {
                spans[spans.Count - 1] = (spans[spans.Count - 1].Item1, points[i + 1], color);
            }
            else
            {
                spans.Add((points[i], points[i + 1], color));
            }
        }

        return spans;
    }
}
