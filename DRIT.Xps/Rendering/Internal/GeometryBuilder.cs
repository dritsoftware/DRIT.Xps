using System;
using System.Collections.Generic;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Geometry;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// Turns an <see cref="XpsPathGeometry"/> into <c>DRIT.Drawing</c> paths: one for filling (the figures that are filled), one for stroking (the segments that are
/// stroked). Arcs and quadratic curves become cubic Béziers. The geometry's own transform is applied here; the transform of the element is the graphics'.
/// </summary>
internal static class GeometryBuilder
{
    private const byte Start = (byte)PathPointType.Start;
    private const byte Line = (byte)PathPointType.Line;
    private const byte Bezier = (byte)PathPointType.Bezier;
    private const byte Close = (byte)PathPointType.CloseSubpath;

    /// <summary>What the builder found that the caller should report.</summary>
    internal sealed class Report
    {
        /// <summary>A figure was left out because a coordinate is not finite or too large to be drawn.</summary>
        internal bool SkippedFigure;
    }

    /// <summary>
    /// The area that a fill or a clip covers: every figure with <c>IsFilled</c>, closed, with the fill rule of the geometry. <paramref name="extra"/> is applied
    /// to the points after the geometry's own transform.
    /// </summary>
    internal static GraphicsPath BuildFill(XpsPathGeometry geometry, Report? report = null, Affine? extra = null)
    {
        var points = new List<PointF>();
        var types = new List<byte>();
        foreach (var figure in geometry.Figures)
        {
            if (!figure.IsFilled)
            {
                continue;
            }

            var ops = Flatten(geometry, figure, report, extra);
            if (ops is null || ops.Count == 0)
            {
                continue;
            }

            var first = points.Count;
            points.Add(ops.Start);
            types.Add(Start);
            AppendOps(points, types, ops.Ops);
            if (types.Count > first)
            {
                types[types.Count - 1] |= Close;
            }
        }

        return new GraphicsPath(points.ToArray(), types.ToArray(), geometry.FillRule == XpsFillRule.NonZero ? FillMode.Winding : FillMode.Alternate);
    }

    /// <summary>
    /// The lines that a stroke follows: consecutive stroked segments form one open subpath (closed, joined at the start, when the figure is closed and every
    /// segment is stroked); a segment with <c>IsStroked</c> false ends the subpath, and the next stroked segment starts a new one at its own start.
    /// </summary>
    internal static GraphicsPath BuildStroke(XpsPathGeometry geometry, Report? report = null, Affine? extra = null)
    {
        var points = new List<PointF>();
        var types = new List<byte>();
        foreach (var figure in geometry.Figures)
        {
            var built = Flatten(geometry, figure, report, extra);
            if (built is null || built.Count == 0)
            {
                continue; // a figure without segments draws nothing
            }

            var ops = built.Ops;
            var allStroked = true;
            foreach (var op in ops)
            {
                allStroked &= op.Stroked;
            }

            if (allStroked)
            {
                points.Add(built.Start);
                types.Add(Start);
                AppendOps(points, types, ops);
                if (figure.IsClosed)
                {
                    types[types.Count - 1] |= Close;
                }

                continue;
            }

            // a run of stroked segments is a subpath of its own
            var current = built.Start;
            var open = false;
            foreach (var op in ops)
            {
                if (!op.Stroked)
                {
                    open = false;
                    current = op.End;
                    continue;
                }

                if (!open)
                {
                    points.Add(current);
                    types.Add(Start);
                    open = true;
                }

                AppendOps(points, types, new[] { op });
                current = op.End;
            }

            if (figure.IsClosed && open && (current.X != built.Start.X || current.Y != built.Start.Y))
            {
                // the closing segment is stroked as a line back to the start
                points.Add(built.Start);
                types.Add(Line);
            }
        }

        return new GraphicsPath(points.ToArray(), types.ToArray(), FillMode.Alternate);
    }

    // one segment in absolute coordinates: a line (C1 = C2 = End is not used) or a cubic Bézier
    private readonly struct Op
    {
        internal Op(bool cubic, PointF c1, PointF c2, PointF end, bool stroked)
        {
            Cubic = cubic;
            C1 = c1;
            C2 = c2;
            End = end;
            Stroked = stroked;
        }

        internal bool Cubic { get; }

        internal PointF C1 { get; }

        internal PointF C2 { get; }

        internal PointF End { get; }

        internal bool Stroked { get; }
    }

    private sealed class Figure
    {
        internal PointF Start;
        internal List<Op> Ops = new();
        internal int Count => Ops.Count;
    }

    private static void AppendOps(List<PointF> points, List<byte> types, IEnumerable<Op> ops)
    {
        foreach (var op in ops)
        {
            if (op.Cubic)
            {
                points.Add(op.C1);
                types.Add(Bezier);
                points.Add(op.C2);
                types.Add(Bezier);
                points.Add(op.End);
                types.Add(Bezier);
            }
            else
            {
                points.Add(op.End);
                types.Add(Line);
            }
        }
    }

    // the figure's segments in absolute (transformed) coordinates; null when a coordinate cannot be drawn
    private static Figure? Flatten(XpsPathGeometry geometry, XpsPathFigure figure, Report? report, Affine? extra)
    {
        // the geometry's own transform, then the transform the caller wants applied on top (the clip is put in device space this way)
        var transform = geometry.Transform is { } t && !t.Matrix.IsIdentity ? Affine.From(t.Matrix) : (Affine?)null;
        if (extra is { } outer)
        {
            transform = transform is { } inner ? Affine.Compose(inner, outer) : outer;
        }

        var result = new Figure();
        var current = Map(figure.StartPoint, transform);
        if (!IsDrawable(current))
        {
            Skip(report);
            return null;
        }

        result.Start = current;
        var currentLocal = figure.StartPoint;
        foreach (var segment in figure.Segments)
        {
            switch (segment)
            {
                case XpsPolyLineSegment line:
                    foreach (var p in line.Points)
                    {
                        var end = Map(p, transform);
                        if (!IsDrawable(end))
                        {
                            Skip(report);
                            return null;
                        }

                        result.Ops.Add(new Op(false, default, default, end, line.IsStroked));
                        currentLocal = p;
                    }

                    break;

                case XpsPolyBezierSegment bezier:
                    for (var i = 0; i + 2 < bezier.Points.Count; i += 3)
                    {
                        var c1 = Map(bezier.Points[i], transform);
                        var c2 = Map(bezier.Points[i + 1], transform);
                        var end = Map(bezier.Points[i + 2], transform);
                        if (!IsDrawable(c1) || !IsDrawable(c2) || !IsDrawable(end))
                        {
                            Skip(report);
                            return null;
                        }

                        result.Ops.Add(new Op(true, c1, c2, end, bezier.IsStroked));
                        currentLocal = bezier.Points[i + 2];
                    }

                    break;

                case XpsPolyQuadraticBezierSegment quadratic:
                    for (var i = 0; i + 1 < quadratic.Points.Count; i += 2)
                    {
                        // a quadratic curve with control point Q from P0 to P is the cubic with controls P0 + 2/3 (Q - P0) and P + 2/3 (Q - P)
                        var q = quadratic.Points[i];
                        var p = quadratic.Points[i + 1];
                        var c1Local = new XpsPoint(currentLocal.X + 2.0 / 3.0 * (q.X - currentLocal.X), currentLocal.Y + 2.0 / 3.0 * (q.Y - currentLocal.Y));
                        var c2Local = new XpsPoint(p.X + 2.0 / 3.0 * (q.X - p.X), p.Y + 2.0 / 3.0 * (q.Y - p.Y));
                        var c1 = Map(c1Local, transform);
                        var c2 = Map(c2Local, transform);
                        var end = Map(p, transform);
                        if (!IsDrawable(c1) || !IsDrawable(c2) || !IsDrawable(end))
                        {
                            Skip(report);
                            return null;
                        }

                        result.Ops.Add(new Op(true, c1, c2, end, quadratic.IsStroked));
                        currentLocal = p;
                    }

                    break;

                case XpsArcSegment arc:
                {
                    var target = arc.Point;
                    var curves = ArcConverter.ToBeziers(
                        currentLocal.X, currentLocal.Y, arc.Size.Width, arc.Size.Height, arc.RotationAngle, arc.IsLargeArc,
                        arc.SweepDirection == XpsSweepDirection.Clockwise, target.X, target.Y);
                    if (curves is null)
                    {
                        // no radii or the same point: a line to the end point (or nothing, for the same point)
                        var end = Map(target, transform);
                        if (!IsDrawable(end))
                        {
                            Skip(report);
                            return null;
                        }

                        if (target.X != currentLocal.X || target.Y != currentLocal.Y)
                        {
                            result.Ops.Add(new Op(false, default, default, end, arc.IsStroked));
                        }
                    }
                    else
                    {
                        foreach (var (c1Local, c2Local, endLocal) in curves)
                        {
                            var c1 = Map(c1Local, transform);
                            var c2 = Map(c2Local, transform);
                            var end = Map(endLocal, transform);
                            if (!IsDrawable(c1) || !IsDrawable(c2) || !IsDrawable(end))
                            {
                                Skip(report);
                                return null;
                            }

                            result.Ops.Add(new Op(true, c1, c2, end, arc.IsStroked));
                        }
                    }

                    currentLocal = target;
                    break;
                }
            }
        }

        return result;
    }

    private static void Skip(Report? report)
    {
        if (report is not null)
        {
            report.SkippedFigure = true;
        }
    }

    private static PointF Map(XpsPoint p, Affine? transform)
    {
        if (transform is not { } t)
        {
            return new PointF((float)p.X, (float)p.Y);
        }

        return new PointF((float)(p.X * t.M11 + p.Y * t.M21 + t.Dx), (float)(p.X * t.M12 + p.Y * t.M22 + t.Dy));
    }

    private static bool IsDrawable(PointF p) =>
        !float.IsNaN(p.X) && !float.IsNaN(p.Y) && Math.Abs(p.X) <= Affine.Limit && Math.Abs(p.Y) <= Affine.Limit;
}
