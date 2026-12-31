using System;
using System.Collections.Generic;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Validation;

namespace DRIT.Xps.Serialization.GraphicsWriter;

/// <summary>
/// Finds what in a visual tree cannot be written as valid XPS: numbers that are not finite, colour channels out of range, enum
/// values that are not members, nodes, brushes, segments and resources of a type the writer does not know, and what would be
/// left out silently.
/// </summary>
internal sealed class XpsGraphicsValidator
{
    private readonly List<ValidationIssue> _issues = new();

    internal static IReadOnlyList<ValidationIssue> Validate(XpsFixedPageVisualTree tree)
    {
        var validator = new XpsGraphicsValidator();
        validator.Page(tree);
        return validator._issues;
    }

    private void Error(string code, string message) =>
        _issues.Add(new ValidationIssue { Severity = ValidationSeverity.Error, Code = code, Message = message });

    private void Warning(string code, string message) =>
        _issues.Add(new ValidationIssue { Severity = ValidationSeverity.Warning, Code = code, Message = message });

    private void Number(string where, double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            Error("NUMBER_NOT_FINITE", where + " is " + value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "; XPS numbers must be finite");
    }

    private void Enum<T>(string where, T value) where T : struct, System.Enum
    {
        if (!System.Enum.IsDefined(typeof(T), value))
            Error("ENUM_NOT_DEFINED", where + " is " + (int)(object)value + ", which is not a member of " + typeof(T).Name);
    }

    private void Rect(string where, XpsRect rect)
    {
        Number(where + ".Left", rect.Left);
        Number(where + ".Top", rect.Top);
        Number(where + ".Width", rect.Width);
        Number(where + ".Height", rect.Height);
    }

    private void Point(string where, XpsPoint point)
    {
        Number(where + ".X", point.X);
        Number(where + ".Y", point.Y);
    }

    private void Matrix(string where, XpsMatrixTransform? transform)
    {
        if (transform is null) return;
        var m = transform.Matrix;
        Number(where + ".M11", m.M11);
        Number(where + ".M12", m.M12);
        Number(where + ".M21", m.M21);
        Number(where + ".M22", m.M22);
        Number(where + ".DX", m.DX);
        Number(where + ".DY", m.DY);
    }

    // ── Page and nodes ────────────────────────────────────────────────────────

    private void Page(XpsFixedPageVisualTree tree)
    {
        Number("FixedPage.Width", tree.Width);
        Number("FixedPage.Height", tree.Height);
        if (tree.NavigateUri is not null)
            Error("NAVIGATEURI_ON_FIXEDPAGE", "FixedPage cannot be a hyperlink: the schema has FixedPage.NavigateUri on Canvas, Path and Glyphs only. Put it on a Canvas that holds the page content");
        if (tree.ContentBox is XpsRect contentBox) Rect("FixedPage.ContentBox", contentBox);
        if (tree.BleedBox is XpsRect bleedBox) Rect("FixedPage.BleedBox", bleedBox);
        if (tree.Resources is not null) Dictionary("FixedPage.Resources", tree.Resources);
        foreach (var child in tree.Children) Node(child);
    }

    private void Node(XpsVisualNode node)
    {
        using var nesting = NestingGuard.Enter();

        var name = node.GetType().Name;
        Number(name + ".Opacity", node.Opacity);
        if (node.Opacity < 0 || node.Opacity > 1)
            Error("OPACITY_OUT_OF_RANGE", name + ".Opacity is " + node.Opacity.ToString(System.Globalization.CultureInfo.InvariantCulture) + "; it must be between 0 and 1");
        Matrix(name + ".RenderTransform", node.RenderTransform);
        if (node.Clip is not null) Geometry(name + ".Clip", node.Clip);
        if (node.OpacityMask is not null) Brush(name + ".OpacityMask", node.OpacityMask);

        switch (node)
        {
            case XpsCanvasNode canvas:
                if (canvas.Uid is not null)
                    Warning("UID_NOT_WRITTEN", "Canvas.Uid ('" + canvas.Uid + "') is not part of the XPS schema and is not written");
                if (canvas.Resources is not null) Dictionary("Canvas.Resources", canvas.Resources);
                foreach (var child in canvas.Children) Node(child);
                break;

            case XpsPathNode path:
                Number("Path.StrokeThickness", path.StrokeThickness);
                if (path.StrokeThickness < 0) Error("NUMBER_OUT_OF_RANGE", "Path.StrokeThickness is negative");
                Number("Path.StrokeDashOffset", path.StrokeDashOffset);
                Number("Path.StrokeMiterLimit", path.StrokeMiterLimit);
                if (path.StrokeMiterLimit < 1) Error("NUMBER_OUT_OF_RANGE", "Path.StrokeMiterLimit must be at least 1");
                if (path.StrokeDashArray is not null)
                {
                    foreach (var dash in path.StrokeDashArray)
                    {
                        Number("Path.StrokeDashArray item", dash);
                        if (dash < 0) Error("NUMBER_OUT_OF_RANGE", "Path.StrokeDashArray has a negative item");
                    }
                }

                Enum("Path.StrokeDashCap", path.StrokeDashCap);
                Enum("Path.StrokeStartLineCap", path.StrokeStartLineCap);
                Enum("Path.StrokeEndLineCap", path.StrokeEndLineCap);
                Enum("Path.StrokeLineJoin", path.StrokeLineJoin);
                if (path.Data is not null) Geometry("Path.Data", path.Data);
                if (path.Fill is not null) Brush("Path.Fill", path.Fill);
                if (path.Stroke is not null) Brush("Path.Stroke", path.Stroke);
                break;

            case XpsGlyphsNode glyphs:
                if (string.IsNullOrWhiteSpace(glyphs.FontUri)) Error("GLYPHS_FONTURI_MISSING", "Glyphs.FontUri is required");
                Number("Glyphs.FontRenderingEmSize", glyphs.FontRenderingEmSize);
                if (glyphs.FontRenderingEmSize <= 0) Error("NUMBER_OUT_OF_RANGE", "Glyphs.FontRenderingEmSize must be positive");
                Number("Glyphs.OriginX", glyphs.OriginX);
                Number("Glyphs.OriginY", glyphs.OriginY);
                Enum("Glyphs.StyleSimulations", glyphs.StyleSimulations);
                if (glyphs.Fill is not null) Brush("Glyphs.Fill", glyphs.Fill);
                break;

            default:
                Error("UNKNOWN_VISUAL_NODE", "The visual node type " + name + " cannot be written");
                break;
        }
    }

    // ── Resources ─────────────────────────────────────────────────────────────

    private void Dictionary(string where, XpsResourceDictionary dictionary)
    {
        if (!string.IsNullOrWhiteSpace(dictionary.Source) && dictionary.Entries.Count > 0)
            Warning("REMOTE_DICTIONARY_WITH_ENTRIES",
                where + " names a remote dictionary (Source) and has inline entries; a remote dictionary is written empty, the inline entries are left out");

        foreach (var pair in dictionary.Entries)
        {
            if (string.IsNullOrWhiteSpace(pair.Key)) Error("RESOURCE_KEY_MISSING", where + " has an entry without a key");
            switch (pair.Value)
            {
                case XpsBrush brush: Brush(where + "[" + pair.Key + "]", brush); break;
                case XpsMatrixTransform transform: Matrix(where + "[" + pair.Key + "]", transform); break;
                case XpsPathGeometry geometry: Geometry(where + "[" + pair.Key + "]", geometry); break;
                case XpsVisualNode node: Node(node); break;
                default:
                    Error("UNKNOWN_RESOURCE", where + "[" + pair.Key + "] is a " + pair.Value?.GetType().Name + ", which cannot be written as a resource");
                    break;
            }
        }
    }

    // ── Brushes and colours ───────────────────────────────────────────────────

    private void Brush(string where, XpsBrush brush)
    {
        Number(where + ".Opacity", brush.Opacity);
        if (brush.Opacity < 0 || brush.Opacity > 1)
            Error("OPACITY_OUT_OF_RANGE", where + ".Opacity is " + brush.Opacity.ToString(System.Globalization.CultureInfo.InvariantCulture) + "; it must be between 0 and 1");

        switch (brush)
        {
            case XpsSolidColorBrush solid:
                Color(where + ".Color", solid.Color);
                break;

            case XpsLinearGradientBrush linear:
                Point(where + ".StartPoint", linear.StartPoint);
                Point(where + ".EndPoint", linear.EndPoint);
                Gradient(where, linear);
                break;

            case XpsRadialGradientBrush radial:
                Point(where + ".Center", radial.Center);
                Point(where + ".GradientOrigin", radial.GradientOrigin);
                Number(where + ".RadiusX", radial.RadiusX);
                Number(where + ".RadiusY", radial.RadiusY);
                Gradient(where, radial);
                break;

            case XpsImageBrush image:
                if (string.IsNullOrWhiteSpace(image.ImageSource)) Error("IMAGEBRUSH_SOURCE_MISSING", where + ".ImageSource is required");
                Rect(where + ".Viewport", image.Viewport);
                Rect(where + ".Viewbox", image.Viewbox);
                Enum(where + ".ViewportUnits", image.ViewportUnits);
                Enum(where + ".ViewboxUnits", image.ViewboxUnits);
                Enum(where + ".TileMode", image.TileMode);
                Matrix(where + ".Transform", image.Transform);
                break;

            case XpsVisualBrush visual:
                Rect(where + ".Viewport", visual.Viewport);
                Rect(where + ".Viewbox", visual.Viewbox);
                Enum(where + ".ViewportUnits", visual.ViewportUnits);
                Enum(where + ".ViewboxUnits", visual.ViewboxUnits);
                Enum(where + ".TileMode", visual.TileMode);
                Matrix(where + ".Transform", visual.Transform);
                if (visual.Visual is not null) Node(visual.Visual);
                break;

            default:
                Error("UNKNOWN_BRUSH", where + " is a " + brush.GetType().Name + ", which cannot be written");
                break;
        }
    }

    private void Gradient(string where, XpsGradientBrush brush)
    {
        Enum(where + ".SpreadMethod", brush.SpreadMethod);
        Enum(where + ".MappingMode", brush.MappingMode);
        Enum(where + ".ColorInterpolationMode", brush.ColorInterpolationMode);
        Matrix(where + ".Transform", brush.Transform);
        if (brush.GradientStops.Count < 2)
            Warning("GRADIENT_STOPS", where + " has " + brush.GradientStops.Count + " gradient stop(s); XPS requires at least two");
        foreach (var stop in brush.GradientStops)
        {
            Number(where + ".GradientStop.Offset", stop.Offset);
            Color(where + ".GradientStop.Color", stop.Color);
        }
    }

    private void Color(string where, XpsColor color)
    {
        switch (color.ColorSpace)
        {
            case XpsColorSpace.SRgb:
                foreach (var (channel, value) in new[] { ("A", color.A), ("R", color.R), ("G", color.G), ("B", color.B) })
                {
                    if (float.IsNaN(value) || value < 0f || value > 1f)
                        Error("COLOR_CHANNEL_OUT_OF_RANGE", where + "." + channel + " is " + value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "; an sRGB channel is between 0 and 1");
                }

                break;

            case XpsColorSpace.ScRgb:
                foreach (var (channel, value) in new[] { ("A", color.A), ("R", color.R), ("G", color.G), ("B", color.B) })
                {
                    if (float.IsNaN(value) || float.IsInfinity(value))
                        Error("COLOR_CHANNEL_NOT_FINITE", where + "." + channel + " is not a finite number");
                }

                break;

            case XpsColorSpace.Context:
                if (string.IsNullOrWhiteSpace(color.ProfileUri)) Error("COLOR_PROFILE_MISSING", where + " is a context colour without a profile");
                if (color.Channels is null || color.Channels.Count == 0) Error("COLOR_CHANNELS_MISSING", where + " is a context colour without channels");
                else
                    foreach (var value in color.Channels)
                        if (float.IsNaN(value) || float.IsInfinity(value)) Error("COLOR_CHANNEL_NOT_FINITE", where + " has a channel that is not a finite number");
                break;

            default:
                Error("ENUM_NOT_DEFINED", where + ".ColorSpace is not a member of XpsColorSpace");
                break;
        }
    }

    // ── Geometry ──────────────────────────────────────────────────────────────

    private void Geometry(string where, XpsPathGeometry geometry)
    {
        Enum(where + ".FillRule", geometry.FillRule);
        Matrix(where + ".Transform", geometry.Transform);
        foreach (var figure in geometry.Figures)
        {
            Point(where + ".StartPoint", figure.StartPoint);
            foreach (var segment in figure.Segments)
            {
                switch (segment)
                {
                    case XpsPolyLineSegment line: Points(where, line.Points); break;
                    case XpsPolyBezierSegment bezier: Points(where, bezier.Points); break;
                    case XpsPolyQuadraticBezierSegment quadratic: Points(where, quadratic.Points); break;
                    case XpsArcSegment arc:
                        Point(where + ".Arc.Point", arc.Point);
                        Number(where + ".Arc.Size.Width", arc.Size.Width);
                        Number(where + ".Arc.Size.Height", arc.Size.Height);
                        Number(where + ".Arc.RotationAngle", arc.RotationAngle);
                        Enum(where + ".Arc.SweepDirection", arc.SweepDirection);
                        break;
                    default:
                        Error("UNKNOWN_SEGMENT", where + " has a segment of type " + segment?.GetType().Name + ", which cannot be written");
                        break;
                }
            }
        }
    }

    private void Points(string where, IReadOnlyList<XpsPoint> points)
    {
        foreach (var point in points) Point(where + ".Point", point);
    }
}
