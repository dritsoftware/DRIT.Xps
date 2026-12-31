using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using DRIT.Drawing.Drawing2D;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.Conversion;

/// <summary>Turns the paths of a scene into XPS geometry.</summary>
internal static class SceneGeometry
{
    private const byte TypeMask = 0x07;
    private const byte StartType = 0;
    private const byte LineType = 1;
    private const byte BezierType = 3;
    private const byte CloseFlag = 0x80;

    /// <summary>
    /// The geometry of <paramref name="path"/> with its coordinates multiplied by <paramref name="scaleX"/> and <paramref name="scaleY"/>: one figure per subpath, a poly line or poly Bézier
    /// segment per run of points of the same kind. Null when the path has nothing to draw (no segment) or a coordinate is not a finite number (<paramref name="invalid"/> tells which).
    /// </summary>
    internal static XpsPathGeometry? FromPath(GraphicsPath path, double scaleX, double scaleY, XpsFillRule fillRule, out bool invalid)
    {
        invalid = false;
        var points = path.PathPoints;
        var types = path.PathTypes;
        var geometry = new XpsPathGeometry { FillRule = fillRule };
        XpsPathFigure? figure = null;
        var line = new List<XpsPoint>();
        var bezier = new List<XpsPoint>();
        var start = default(XpsPoint);

        void Flush()
        {
            if (figure is null)
            {
                line.Clear();
                bezier.Clear();
                return;
            }

            if (line.Count > 0)
            {
                figure.Segments.Add(new XpsPolyLineSegment { Points = line.ToArray() });
                line.Clear();
            }

            if (bezier.Count >= 3)
            {
                var whole = bezier.Count - bezier.Count % 3;
                figure.Segments.Add(new XpsPolyBezierSegment { Points = bezier.GetRange(0, whole).ToArray() });
            }

            bezier.Clear();
        }

        void Finish()
        {
            Flush();
            if (figure is not null && figure.Segments.Count > 0)
            {
                geometry.Figures.Add(figure);
            }

            figure = null;
        }

        for (var i = 0; i < points.Length && i < types.Length; i++)
        {
            var x = points[i].X * scaleX;
            var y = points[i].Y * scaleY;
            if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y))
            {
                invalid = true;
                return null;
            }

            var p = new XpsPoint(x, y);
            var kind = (byte)(types[i] & TypeMask);
            if (kind == StartType)
            {
                Finish();
                figure = new XpsPathFigure { StartPoint = p };
                start = p;
            }
            else
            {
                if (figure is null)
                {
                    // a subpath that continues after a closed one starts again where that one started
                    figure = new XpsPathFigure { StartPoint = start };
                }

                if (kind == LineType)
                {
                    if (bezier.Count > 0)
                    {
                        Flush();
                    }

                    line.Add(p);
                }
                else if (kind == BezierType)
                {
                    if (line.Count > 0)
                    {
                        Flush();
                    }

                    bezier.Add(p);
                }
            }

            if ((types[i] & CloseFlag) != 0 && figure is not null)
            {
                figure.IsClosed = true;
                Finish();
            }
        }

        Finish();
        return geometry.Figures.Count == 0 ? null : geometry;
    }

    /// <summary>The geometry of a rectangle.</summary>
    internal static XpsPathGeometry Rectangle(double left, double top, double right, double bottom, XpsFillRule fillRule)
    {
        var geometry = new XpsPathGeometry { FillRule = fillRule };
        geometry.Figures.Add(RectangleFigure(left, top, right, bottom));
        return geometry;
    }

    /// <summary>A closed figure that runs around the rectangle.</summary>
    internal static XpsPathFigure RectangleFigure(double left, double top, double right, double bottom)
    {
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(left, top), IsClosed = true };
        figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(right, top), new XpsPoint(right, bottom), new XpsPoint(left, bottom) } });
        return figure;
    }

    /// <summary>
    /// The geometry that holds everything on the page except the inside of <paramref name="hole"/>: the page rectangle and the hole drawn with the even-odd rule.
    /// </summary>
    internal static XpsPathGeometry Complement(XpsPathGeometry hole, double pageWidth, double pageHeight)
    {
        var geometry = new XpsPathGeometry { FillRule = XpsFillRule.EvenOdd };
        geometry.Figures.Add(RectangleFigure(-1, -1, pageWidth + 1, pageHeight + 1));
        foreach (var figure in hole.Figures)
        {
            geometry.Figures.Add(figure);
        }

        return geometry;
    }

    /// <summary>A geometry shifted by a distance.</summary>
    internal static XpsPathGeometry Translate(XpsPathGeometry source, double dx, double dy)
    {
        var geometry = new XpsPathGeometry { FillRule = source.FillRule };
        foreach (var figure in source.Figures)
        {
            var copy = new XpsPathFigure { StartPoint = Shift(figure.StartPoint, dx, dy), IsClosed = figure.IsClosed, IsFilled = figure.IsFilled };
            foreach (var segment in figure.Segments)
            {
                switch (segment)
                {
                    case XpsPolyLineSegment l:
                        copy.Segments.Add(new XpsPolyLineSegment { IsStroked = l.IsStroked, Points = ShiftAll(l.Points, dx, dy) });
                        break;
                    case XpsPolyBezierSegment b:
                        copy.Segments.Add(new XpsPolyBezierSegment { IsStroked = b.IsStroked, Points = ShiftAll(b.Points, dx, dy) });
                        break;
                }
            }

            geometry.Figures.Add(copy);
        }

        return geometry;
    }

    /// <summary>True when the path is an axis-aligned rectangle (four points, or five when the last repeats the first) and gives its sides.</summary>
    internal static bool TryGetRectangle(GraphicsPath path, out double left, out double top, out double right, out double bottom)
    {
        left = top = right = bottom = 0;
        var points = path.PathPoints;
        var n = points.Length;
        if (n == 5 && points[4].X == points[0].X && points[4].Y == points[0].Y)
        {
            n = 4;
        }

        if (n != 4)
        {
            return false;
        }

        left = Math.Min(Math.Min(points[0].X, points[1].X), Math.Min(points[2].X, points[3].X));
        right = Math.Max(Math.Max(points[0].X, points[1].X), Math.Max(points[2].X, points[3].X));
        top = Math.Min(Math.Min(points[0].Y, points[1].Y), Math.Min(points[2].Y, points[3].Y));
        bottom = Math.Max(Math.Max(points[0].Y, points[1].Y), Math.Max(points[2].Y, points[3].Y));
        for (var i = 0; i < 4; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % 4];
            if (a.X != b.X && a.Y != b.Y)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A string that is equal for two geometries when they have the same fill rule and the same points.</summary>
    internal static string Key(XpsPathGeometry geometry)
    {
        var text = new StringBuilder(64);
        text.Append(geometry.FillRule == XpsFillRule.NonZero ? 'N' : 'E');
        foreach (var figure in geometry.Figures)
        {
            text.Append(figure.IsClosed ? "[c" : "[o");
            Append(text, figure.StartPoint);
            foreach (var segment in figure.Segments)
            {
                var isBezier = segment is XpsPolyBezierSegment;
                text.Append(isBezier ? 'B' : 'L');
                var list = segment is XpsPolyBezierSegment bz ? bz.Points : ((XpsPolyLineSegment)segment).Points;
                foreach (var p in list)
                {
                    Append(text, p);
                }
            }

            text.Append(']');
        }

        return text.ToString();
    }

    private static void Append(StringBuilder text, XpsPoint p)
    {
        text.Append(' ').Append(p.X.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(p.Y.ToString("R", CultureInfo.InvariantCulture));
    }

    private static XpsPoint Shift(XpsPoint p, double dx, double dy) => new(p.X + dx, p.Y + dy);

    private static XpsPoint[] ShiftAll(IReadOnlyList<XpsPoint> points, double dx, double dy)
    {
        var result = new XpsPoint[points.Count];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = Shift(points[i], dx, dy);
        }

        return result;
    }
}
