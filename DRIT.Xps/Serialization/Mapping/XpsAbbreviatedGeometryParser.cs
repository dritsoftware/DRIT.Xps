using System.Collections.Generic;
using System.Globalization;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Serialization.Mapping;

/// <summary>
/// Parses XPS abbreviated path-geometry data (the SDDLF mini-language)
/// into an <see cref="XpsPathGeometry"/> object graph.
/// Supports commands: F, M/m, L/l, H/h, V/v, C/c, S/s, Q/q, T/t, A/a, Z/z.
/// </summary>
internal static class XpsAbbreviatedGeometryParser
{
    // ── Public entry point ────────────────────────────────────────────────────

    /// <summary>
    /// Parses abbreviated path data into a <see cref="XpsPathGeometry"/>.
    /// Issues are recorded in <paramref name="ctx"/>.
    /// </summary>
    public static XpsPathGeometry Parse(string data, MappingContext ctx)
    {
        var geometry = new XpsPathGeometry();
        int pos = 0;
        XpsPoint current = XpsPoint.Zero; // where the previous figure ended: a relative move starts from there
        SkipWhiteAndComma(data, ref pos);

        // Optional fill-rule prefix: F0 (EvenOdd) or F1 (NonZero)
        if (pos < data.Length && data[pos] == 'F')
        {
            pos++;
            SkipWhite(data, ref pos);
            if (pos < data.Length)
            {
                if (data[pos] == '0') { geometry.FillRule = XpsFillRule.EvenOdd; pos++; }
                else if (data[pos] == '1') { geometry.FillRule = XpsFillRule.NonZero; pos++; }
            }
        }

        // Parse one or more figures (each starts with M or m)
        while (pos < data.Length)
        {
            SkipWhiteAndComma(data, ref pos);
            if (pos >= data.Length) break;

            char c = data[pos];
            if (c == 'M' || c == 'm')
            {
                pos++;
                current = ParseFigure(data, ref pos, c == 'm', current, geometry, ctx);
            }
            else
            {
                ctx.AddWarning("ABBREV_GEOM_EXPECTED_M",
                    $"Expected figure start 'M' but found '{c}' at position {pos}; remaining path data skipped");
                break;
            }
        }
        return geometry;
    }

    // ── Figure parsing ────────────────────────────────────────────────────────

    // Returns the current point after the figure: its start point when it was closed, else where its last segment ended.
    private static XpsPoint ParseFigure(
        string data, ref int pos, bool relativeStart, XpsPoint origin,
        XpsPathGeometry geometry, MappingContext ctx)
    {
        var figure = new XpsPathFigure();
        XpsPoint currentPos = origin;
        XpsPoint lastControlPoint = XpsPoint.Zero;

        // After M the implicit command is L; after m it is l.
        char lastCmdRaw = relativeStart ? 'l' : 'L';

        // Read the mandatory starting point.
        if (!ReadPoint(data, ref pos, out XpsPoint start))
        {
            ctx.AddError("ABBREV_GEOM_MISSING_STARTPOINT",
                $"Move command requires a start point near position {pos}");
            geometry.Figures.Add(figure);
            return origin;
        }
        if (relativeStart)
            start = Offset(currentPos, start);
        figure.StartPoint = start;
        currentPos = start;

        // Parse segments until the next M, EOF, or Z.
        while (pos < data.Length)
        {
            SkipWhiteAndComma(data, ref pos);
            if (pos >= data.Length) break;

            char c = data[pos];

            if (c == 'M' || c == 'm') break;            // new figure

            if (c == 'Z' || c == 'z')
            {
                figure.IsClosed = true;
                pos++;
                break;
            }

            char activeCmd;
            bool relative;
            bool explicitCommand = IsSegmentCommandChar(c);
            char prevCmdRaw = lastCmdRaw;

            if (explicitCommand)
            {
                lastCmdRaw = c;
                pos++;
                activeCmd = char.ToUpperInvariant(c);
                relative   = char.IsLower(c);
            }
            else if (char.IsDigit(c) || c == '-' || c == '+' || c == '.')
            {
                // Implicit repetition of the last segment command.
                activeCmd = char.ToUpperInvariant(lastCmdRaw);
                relative   = char.IsLower(lastCmdRaw);
            }
            else
            {
                ctx.AddWarning("ABBREV_GEOM_UNKNOWN_CHAR",
                    $"Unexpected character '{c}' at position {pos} in path data; skipped");
                pos++;
                continue;
            }

            int argumentsStart = pos;
            switch (activeCmd)
            {
                case 'L':
                    ParseLineTo(data, ref pos, relative, ref currentPos, figure);
                    break;
                case 'H':
                    ParseHorizontalTo(data, ref pos, relative, ref currentPos, figure);
                    break;
                case 'V':
                    ParseVerticalTo(data, ref pos, relative, ref currentPos, figure);
                    break;
                case 'C':
                    ParseCubicTo(data, ref pos, relative, ref currentPos, ref lastControlPoint, figure);
                    break;
                case 'S':
                    ParseSmoothCubicTo(data, ref pos, relative, ref currentPos,
                        ref lastControlPoint, prevCmdRaw, figure);
                    break;
                case 'Q':
                    ParseQuadraticTo(data, ref pos, relative, ref currentPos,
                        ref lastControlPoint, figure);
                    break;
                case 'T':
                    ParseSmoothQuadraticTo(data, ref pos, relative, ref currentPos,
                        ref lastControlPoint, prevCmdRaw, figure);
                    break;
                case 'A':
                    ParseArcTo(data, ref pos, relative, ref currentPos, figure, ctx);
                    break;
                default:
                    ctx.AddWarning("ABBREV_GEOM_UNKNOWN_CMD",
                        $"Unknown path command '{activeCmd}'");
                    break;
            }

            if (pos == argumentsStart)
            {
                // The command could not read a complete argument set. A command letter has already moved the position, but an
                // implicit repetition has not: left alone, the same digits would be offered to the same command forever.
                ctx.AddWarning("ABBREV_GEOM_INCOMPLETE",
                    $"Path command '{activeCmd}' has incomplete arguments near position {pos}; skipped to the next command");
                if (!explicitCommand)
                {
                    SkipToNextCommand(data, ref pos);
                    if (pos == argumentsStart) pos++;
                }
            }
        }

        geometry.Figures.Add(figure);
        return figure.IsClosed ? figure.StartPoint : currentPos;
    }

    private static void SkipToNextCommand(string data, ref int pos)
    {
        while (pos < data.Length)
        {
            char c = data[pos];
            if (c == 'M' || c == 'm' || c == 'Z' || c == 'z' || IsSegmentCommandChar(c)) return;
            pos++;
        }
    }

    // ── Segment parsers ───────────────────────────────────────────────────────

    private static void ParseLineTo(
        string data, ref int pos, bool relative,
        ref XpsPoint currentPos, XpsPathFigure figure)
    {
        var points = new List<XpsPoint>();
        while (true)
        {
            int savedPos = pos;
            if (!ReadPoint(data, ref pos, out XpsPoint pt)) { pos = savedPos; break; }
            currentPos = relative ? Offset(currentPos, pt) : pt;
            points.Add(currentPos);
        }
        if (points.Count > 0)
            figure.Segments.Add(new XpsPolyLineSegment { Points = points });
    }

    private static void ParseHorizontalTo(
        string data, ref int pos, bool relative,
        ref XpsPoint currentPos, XpsPathFigure figure)
    {
        var points = new List<XpsPoint>();
        while (true)
        {
            int savedPos = pos;
            if (!ReadDouble(data, ref pos, out double x)) { pos = savedPos; break; }
            currentPos = new XpsPoint(relative ? currentPos.X + x : x, currentPos.Y);
            points.Add(currentPos);
        }
        if (points.Count > 0)
            figure.Segments.Add(new XpsPolyLineSegment { Points = points });
    }

    private static void ParseVerticalTo(
        string data, ref int pos, bool relative,
        ref XpsPoint currentPos, XpsPathFigure figure)
    {
        var points = new List<XpsPoint>();
        while (true)
        {
            int savedPos = pos;
            if (!ReadDouble(data, ref pos, out double y)) { pos = savedPos; break; }
            currentPos = new XpsPoint(currentPos.X, relative ? currentPos.Y + y : y);
            points.Add(currentPos);
        }
        if (points.Count > 0)
            figure.Segments.Add(new XpsPolyLineSegment { Points = points });
    }

    private static void ParseCubicTo(
        string data, ref int pos, bool relative,
        ref XpsPoint currentPos, ref XpsPoint lastControlPoint,
        XpsPathFigure figure)
    {
        var allPoints = new List<XpsPoint>();
        while (true)
        {
            int savedPos = pos;
            if (!ReadPoint(data, ref pos, out XpsPoint cp1)
             || !ReadPoint(data, ref pos, out XpsPoint cp2)
             || !ReadPoint(data, ref pos, out XpsPoint ep))
            {
                pos = savedPos; break;
            }
            if (relative) { cp1 = Offset(currentPos, cp1); cp2 = Offset(currentPos, cp2); ep = Offset(currentPos, ep); }
            lastControlPoint = cp2;
            currentPos = ep;
            allPoints.Add(cp1); allPoints.Add(cp2); allPoints.Add(ep);
        }
        if (allPoints.Count > 0)
            figure.Segments.Add(new XpsPolyBezierSegment { Points = allPoints });
    }

    private static void ParseSmoothCubicTo(
        string data, ref int pos, bool relative,
        ref XpsPoint currentPos, ref XpsPoint lastControlPoint,
        char prevCmdRaw, XpsPathFigure figure)
    {
        bool canReflect = prevCmdRaw is 'C' or 'c' or 'S' or 's';
        var allPoints = new List<XpsPoint>();
        while (true)
        {
            int savedPos = pos;
            if (!ReadPoint(data, ref pos, out XpsPoint cp2)
             || !ReadPoint(data, ref pos, out XpsPoint ep))
            {
                pos = savedPos; break;
            }
            if (relative) { cp2 = Offset(currentPos, cp2); ep = Offset(currentPos, ep); }
            var cp1 = canReflect ? Reflect(lastControlPoint, currentPos) : currentPos;
            lastControlPoint = cp2;
            currentPos = ep;
            allPoints.Add(cp1); allPoints.Add(cp2); allPoints.Add(ep);
            canReflect = true;  // subsequent smooth cubics within the same S command can reflect
        }
        if (allPoints.Count > 0)
            figure.Segments.Add(new XpsPolyBezierSegment { Points = allPoints });
    }

    private static void ParseQuadraticTo(
        string data, ref int pos, bool relative,
        ref XpsPoint currentPos, ref XpsPoint lastControlPoint,
        XpsPathFigure figure)
    {
        var allPoints = new List<XpsPoint>();
        while (true)
        {
            int savedPos = pos;
            if (!ReadPoint(data, ref pos, out XpsPoint cp)
             || !ReadPoint(data, ref pos, out XpsPoint ep))
            {
                pos = savedPos; break;
            }
            if (relative) { cp = Offset(currentPos, cp); ep = Offset(currentPos, ep); }
            lastControlPoint = cp;
            currentPos = ep;
            allPoints.Add(cp); allPoints.Add(ep);
        }
        if (allPoints.Count > 0)
            figure.Segments.Add(new XpsPolyQuadraticBezierSegment { Points = allPoints });
    }

    private static void ParseSmoothQuadraticTo(
        string data, ref int pos, bool relative,
        ref XpsPoint currentPos, ref XpsPoint lastControlPoint,
        char prevCmdRaw, XpsPathFigure figure)
    {
        bool canReflect = prevCmdRaw is 'Q' or 'q' or 'T' or 't';
        var allPoints = new List<XpsPoint>();
        while (true)
        {
            int savedPos = pos;
            if (!ReadPoint(data, ref pos, out XpsPoint ep)) { pos = savedPos; break; }
            if (relative) ep = Offset(currentPos, ep);
            var cp = canReflect ? Reflect(lastControlPoint, currentPos) : currentPos;
            lastControlPoint = cp;
            currentPos = ep;
            allPoints.Add(cp); allPoints.Add(ep);
            canReflect = true;
        }
        if (allPoints.Count > 0)
            figure.Segments.Add(new XpsPolyQuadraticBezierSegment { Points = allPoints });
    }

    private static void ParseArcTo(
        string data, ref int pos, bool relative,
        ref XpsPoint currentPos, XpsPathFigure figure, MappingContext ctx)
    {
        while (true)
        {
            int savedPos = pos;
            if (!ReadDouble(data, ref pos, out double rx)
             || !ReadDouble(data, ref pos, out double ry)
             || !ReadDouble(data, ref pos, out double rotation)
             || !ReadFlag(data, ref pos, out bool isLargeArc)
             || !ReadFlag(data, ref pos, out bool sweepCW)
             || !ReadPoint(data, ref pos, out XpsPoint ep))
            {
                pos = savedPos; break;
            }
            if (relative) ep = Offset(currentPos, ep);

            if (rx <= 0 || ry <= 0)
            {
                ctx.AddWarning("ABBREV_GEOM_INVALID_ARC_RADII",
                    $"Arc radii must be positive (rx={rx}, ry={ry}); arc segment skipped");
                currentPos = ep;
                continue;
            }

            currentPos = ep;
            figure.Segments.Add(new XpsArcSegment
            {
                Point          = ep,
                Size           = new XpsSize(rx, ry),
                RotationAngle  = rotation,
                IsLargeArc     = isLargeArc,
                SweepDirection = sweepCW
                    ? XpsSweepDirection.Clockwise
                    : XpsSweepDirection.Counterclockwise,
            });
        }
    }

    // ── Low-level token readers ───────────────────────────────────────────────

    private static void SkipWhiteAndComma(string s, ref int pos)
    {
        while (pos < s.Length && (char.IsWhiteSpace(s[pos]) || s[pos] == ','))
            pos++;
    }

    private static void SkipWhite(string s, ref int pos)
    {
        while (pos < s.Length && char.IsWhiteSpace(s[pos]))
            pos++;
    }

    private static bool ReadDouble(string s, ref int pos, out double value)
    {
        SkipWhiteAndComma(s, ref pos);
        int start = pos;
        if (pos < s.Length && (s[pos] == '-' || s[pos] == '+')) pos++;
        while (pos < s.Length && ((s[pos] >= '0' && s[pos] <= '9') || s[pos] == '.')) pos++;
        if (pos < s.Length && (s[pos] == 'e' || s[pos] == 'E'))
        {
            pos++;
            if (pos < s.Length && (s[pos] == '+' || s[pos] == '-')) pos++;
            while (pos < s.Length && s[pos] >= '0' && s[pos] <= '9') pos++;
        }
        if (pos == start) { value = 0; return false; }
        return XpsNumber.TryParse(s.Substring(start, pos - start), out value);
    }

    private static bool ReadPoint(string s, ref int pos, out XpsPoint pt)
    {
        if (ReadDouble(s, ref pos, out double x) && ReadDouble(s, ref pos, out double y))
        {
            pt = new XpsPoint(x, y);
            return true;
        }
        pt = default;
        return false;
    }

    private static bool ReadFlag(string s, ref int pos, out bool flag)
    {
        SkipWhiteAndComma(s, ref pos);
        if (pos < s.Length && (s[pos] == '0' || s[pos] == '1'))
        {
            flag = s[pos++] == '1';
            return true;
        }
        flag = false;
        return false;
    }

    private static bool IsSegmentCommandChar(char c) =>
        c is 'L' or 'l' or 'H' or 'h' or 'V' or 'v'
          or 'C' or 'c' or 'S' or 's' or 'Q' or 'q'
          or 'T' or 't' or 'A' or 'a';

    // ── Point helpers ─────────────────────────────────────────────────────────

    private static XpsPoint Offset(XpsPoint origin, XpsPoint delta) =>
        new(origin.X + delta.X, origin.Y + delta.Y);

    private static XpsPoint Reflect(XpsPoint point, XpsPoint about) =>
        new(2 * about.X - point.X, 2 * about.Y - point.Y);
}
