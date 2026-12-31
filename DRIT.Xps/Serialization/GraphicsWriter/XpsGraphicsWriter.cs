using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Validation;

namespace DRIT.Xps.Serialization.GraphicsWriter;

/// <summary>
/// Serializes a <see cref="XpsFixedPageVisualTree"/> back into XPS FixedPage XML.
/// <para>
/// Architecture: curated model → XML (direct).
/// </para>
/// <list type="bullet">
///   <item><description>Attributes at their XPS spec default values are elided, except those the schema requires
///     (<c>ViewportUnits</c>, <c>ViewboxUnits</c> and <c>MappingMode</c>, always written).</description></item>
///   <item><description><see cref="XpsSolidColorBrush"/> with full opacity is emitted as an
///     inline color attribute; all other brush types use property-element form.</description></item>
///   <item><description><see cref="XpsPathGeometry"/> without a geometry transform is emitted
///     as an abbreviated path string; geometry with a transform uses structured element form.
///     </description></item>
///   <item><description>Numeric values are formatted with invariant culture, as the shortest text that reads back as the same
///     number; a tree that has a number that is not finite (and other values that cannot be written validly) is refused:
///     see <see cref="Validate"/>.</description></item>
///   <item><description>Attribute order within each element is deterministic.</description></item>
/// </list>
/// </summary>
/// <remarks>
/// <b>Experimental.</b> The graphics layer (<see cref="DRIT.Xps.Serialization.GraphicsReader.XpsGraphicsReader"/>, this writer and the types of
/// <c>DRIT.Xps.Model.Graphics</c>) is not connected to the package model: a page is carried as its XML
/// (<see cref="DRIT.Xps.Model.XpsFixedPage.RawXml"/>), which is how a package is read and written without loss. To work with a page's content, read it
/// with the reader, change the tree, write it with this writer and put the text back into <c>RawXml</c>; the three steps are the supported path,
/// and the shape of the types may still change before 1.0.
/// </remarks>
public sealed class XpsGraphicsWriter
{
    private static readonly XNamespace Ns =
        "http://schemas.microsoft.com/xps/2005/06";

    // the namespace XPS gives x:Key (and the prefix x that the page declares)
    private static readonly XNamespace XNs =
        "http://schemas.microsoft.com/xps/2005/06/resourcedictionary-key";

    // xml:lang
    private static readonly XNamespace XmlNs =
        "http://www.w3.org/XML/1998/namespace";

    // XPS spec default values used for attribute elision
    private const double DefaultOpacity          = 1.0;
    private const double DefaultStrokeThickness  = 1.0;
    private const double DefaultStrokeDashOffset = 0.0;
    private const double DefaultStrokeMiterLimit = 10.0;

    // ── Entry point ───────────────────────────────────────────────────────────

    /// <summary>
    /// Serializes <paramref name="tree"/> to an XPS FixedPage XML string.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="tree"/> has an error found by <see cref="Validate"/> (a number that is not finite, a colour channel out of
    /// range, an enum value that is not a member, a node, brush, segment or resource of a type that cannot be written).
    /// </exception>
    public string WriteFixedPage(XpsFixedPageVisualTree tree) => WriteFixedPage(tree, XpsFormat.Xps);

    /// <summary>
    /// Serializes <paramref name="tree"/> to a FixedPage XML string in the markup family <paramref name="format"/>: the same elements and attributes,
    /// in the namespace of XPS 1.0 or of OpenXPS (ECMA-388). Use the <see cref="DRIT.Xps.Model.XpsPackage.Format"/> of the package the page is for.
    /// </summary>
    /// <exception cref="InvalidOperationException">As <see cref="WriteFixedPage(XpsFixedPageVisualTree)"/>.</exception>
    public string WriteFixedPage(XpsFixedPageVisualTree tree, XpsFormat format)
    {
        var errors = new List<string>();
        foreach (var issue in Validate(tree))
        {
            if (issue.Severity == ValidationSeverity.Error) errors.Add(issue.Message);
        }

        if (errors.Count > 0)
        {
            throw new InvalidOperationException("The visual tree cannot be written as valid XPS: " + string.Join("; ", errors));
        }

        var element = BuildFixedPage(tree);
        if (format == XpsFormat.OpenXps)
        {
            XpsXml.Retarget(element, XpsNamespaces.Xps2005, XpsNamespaces.OpenXps);
        }

        var settings = new XmlWriterSettings
        {
            Indent             = false,
            OmitXmlDeclaration = true,
            Encoding           = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };

        var sb = new StringBuilder();
        using (var writer = XmlWriter.Create(sb, settings))
            element.WriteTo(writer);

        return sb.ToString();
    }

    /// <summary>
    /// Finds what in <paramref name="tree"/> cannot be written as valid XPS (errors: <see cref="WriteFixedPage(XpsFixedPageVisualTree)"/> refuses them) and
    /// what would be left out (warnings). Nothing is changed.
    /// </summary>
    public IReadOnlyList<ValidationIssue> Validate(XpsFixedPageVisualTree tree)
    {
        if (tree is null) throw new ArgumentNullException(nameof(tree));
        return XpsGraphicsValidator.Validate(tree);
    }

    // ── FixedPage ─────────────────────────────────────────────────────────────

    private XElement BuildFixedPage(XpsFixedPageVisualTree tree)
    {
        var el = new XElement(Ns + "FixedPage",
            // Namespace declarations
            new XAttribute(XNamespace.Xmlns + "x", XNs.NamespaceName),
            new XAttribute("Width",  FormatDouble(tree.Width)),
            new XAttribute("Height", FormatDouble(tree.Height)));

        // xml:lang is required on every FixedPage; "und" (undetermined) when the tree has no language
        el.Add(new XAttribute(XmlNs + "lang", string.IsNullOrWhiteSpace(tree.Language) ? "und" : tree.Language));
        if (tree.ContentBox is XpsRect cb)
            el.Add(new XAttribute("ContentBox", FormatRect(cb)));
        if (tree.BleedBox is XpsRect bb)
            el.Add(new XAttribute("BleedBox", FormatRect(bb)));

        if (tree.Resources is not null)
            el.Add(BuildResourceDictionaryElement("FixedPage.Resources", tree.Resources));

        foreach (var child in tree.Children)
        {
            var childEl = BuildVisualNode(child);
            if (childEl is not null) el.Add(childEl);
        }

        return el;
    }

    // ── Visual nodes ──────────────────────────────────────────────────────────

    private XElement? BuildVisualNode(XpsVisualNode node)
    {
        using var nesting = NestingGuard.Enter();
        return node switch
        {
            XpsCanvasNode canvas => BuildCanvas(canvas),
            XpsPathNode path     => BuildPath(path),
            XpsGlyphsNode glyphs => BuildGlyphs(glyphs),
            _ => null,
        };
    }

    private XElement BuildCanvas(XpsCanvasNode node)
    {
        var el = new XElement(Ns + "Canvas");

        // Shared visual-node base attributes/elements (written before children)
        AppendVisualNodeBaseAttributes(el, node);

        // Canvas.Uid is not part of the XPS schema (no namespace makes x:Uid valid), so it is not written; Validate says so.
        if (node.SnapsToDevicePixels)
            el.Add(new XAttribute("SnapsToDevicePixels", "true"));

        // the schema's order: Canvas.Resources, Canvas.RenderTransform, Canvas.Clip, Canvas.OpacityMask, then the children
        if (node.Resources is not null)
            el.Add(BuildResourceDictionaryElement("Canvas.Resources", node.Resources));

        AppendVisualNodeBasePropertyElements(el, "Canvas", node);

        foreach (var child in node.Children)
        {
            var childEl = BuildVisualNode(child);
            if (childEl is not null) el.Add(childEl);
        }

        return el;
    }

    private XElement BuildPath(XpsPathNode node)
    {
        var el = new XElement(Ns + "Path");

        AppendVisualNodeBaseAttributes(el, node);

        if (node.SnapsToDevicePixels)
            el.Add(new XAttribute("SnapsToDevicePixels", "true"));

        // Stroke attributes (elide defaults)
        if (node.StrokeThickness != DefaultStrokeThickness)
            el.Add(new XAttribute("StrokeThickness", FormatDouble(node.StrokeThickness)));
        if (node.StrokeDashOffset != DefaultStrokeDashOffset)
            el.Add(new XAttribute("StrokeDashOffset", FormatDouble(node.StrokeDashOffset)));
        if (node.StrokeMiterLimit != DefaultStrokeMiterLimit)
            el.Add(new XAttribute("StrokeMiterLimit", FormatDouble(node.StrokeMiterLimit)));
        if (node.StrokeDashCap != XpsDashCap.Flat)
            el.Add(new XAttribute("StrokeDashCap",      node.StrokeDashCap.ToString()));
        if (node.StrokeStartLineCap != XpsLineCap.Flat)
            el.Add(new XAttribute("StrokeStartLineCap", node.StrokeStartLineCap.ToString()));
        if (node.StrokeEndLineCap != XpsLineCap.Flat)
            el.Add(new XAttribute("StrokeEndLineCap",   node.StrokeEndLineCap.ToString()));
        if (node.StrokeLineJoin != XpsLineJoin.Miter)
            el.Add(new XAttribute("StrokeLineJoin",     node.StrokeLineJoin.ToString()));

        if (node.StrokeDashArray is { Count: > 0 } dashes)
            el.Add(new XAttribute("StrokeDashArray", FormatDoubleList(dashes)));

        // Geometry/fill/stroke — try inline attribute form first
        if (node.Data is not null)
        {
            if (TryFormatGeometryAbbreviated(node.Data, out string? abbrev))
                el.Add(new XAttribute("Data", abbrev!));
        }

        if (TryFormatBrushAttribute(node.Fill, out string? fillAttr))
            el.Add(new XAttribute("Fill", fillAttr!));
        if (TryFormatBrushAttribute(node.Stroke, out string? strokeAttr))
            el.Add(new XAttribute("Stroke", strokeAttr!));

        // Property-element forms (complex brushes / structured geometry), in the schema's order:
        // Path.RenderTransform, Path.Clip, Path.OpacityMask, Path.Fill, Path.Stroke, Path.Data
        AppendVisualNodeBasePropertyElements(el, "Path", node);

        if (!TryFormatBrushAttribute(node.Fill, out _) && node.Fill is not null)
            el.Add(BuildBrushPropertyElement("Path.Fill", node.Fill));
        if (!TryFormatBrushAttribute(node.Stroke, out _) && node.Stroke is not null)
            el.Add(BuildBrushPropertyElement("Path.Stroke", node.Stroke));

        if (node.Data is not null && !TryFormatGeometryAbbreviated(node.Data, out _))
            el.Add(BuildGeometryPropertyElement("Path.Data", node.Data));

        return el;
    }

    private XElement BuildGlyphs(XpsGlyphsNode node)
    {
        var el = new XElement(Ns + "Glyphs");

        AppendVisualNodeBaseAttributes(el, node);

        el.Add(new XAttribute("FontUri",             node.FontUri));
        el.Add(new XAttribute("FontRenderingEmSize", FormatDouble(node.FontRenderingEmSize)));
        el.Add(new XAttribute("OriginX",             FormatDouble(node.OriginX)));
        el.Add(new XAttribute("OriginY",             FormatDouble(node.OriginY)));

        if (node.UnicodeString is not null)
        {
            // a UnicodeString that starts with '{' is written with a "{}" prefix, else it is a markup extension [M5.7]
            var text = node.UnicodeString.StartsWith("{", StringComparison.Ordinal) ? "{}" + node.UnicodeString : node.UnicodeString;
            el.Add(new XAttribute("UnicodeString", text));
        }
        if (node.Indices is not null)
            el.Add(new XAttribute("Indices", node.Indices));
        if (node.StyleSimulations != XpsStyleSimulations.None)
            el.Add(new XAttribute("StyleSimulations", node.StyleSimulations.ToString()));
        if (node.BidiLevel != 0)
            el.Add(new XAttribute("BidiLevel", node.BidiLevel.ToString(CultureInfo.InvariantCulture)));
        if (node.IsSideways)
            el.Add(new XAttribute("IsSideways", "true"));
        if (node.Language is not null)
            el.Add(new XAttribute(XmlNs + "lang", node.Language));

        if (TryFormatBrushAttribute(node.Fill, out string? fillAttr))
            el.Add(new XAttribute("Fill", fillAttr!));

        AppendVisualNodeBasePropertyElements(el, "Glyphs", node);

        if (!TryFormatBrushAttribute(node.Fill, out _) && node.Fill is not null)
            el.Add(BuildBrushPropertyElement("Glyphs.Fill", node.Fill));

        return el;
    }

    // ── Visual node shared attributes / property elements ─────────────────────

    private static void AppendVisualNodeBaseAttributes(XElement el, XpsVisualNode node)
    {
        if (node.Name is not null)
            el.Add(new XAttribute("Name", node.Name));
        // the schema names the hyperlink attribute after the class that attaches it; isXPS and WPF refuse a plain NavigateUri
        if (node.NavigateUri is not null)
            el.Add(new XAttribute("FixedPage.NavigateUri", node.NavigateUri));
        if (node.Opacity != DefaultOpacity)
            el.Add(new XAttribute("Opacity", FormatDouble(node.Opacity)));
        if (node.UseAliasedEdgeMode)
            el.Add(new XAttribute("RenderOptions.EdgeMode", "Aliased"));
        if (node.AutomationName is not null)
            el.Add(new XAttribute("AutomationProperties.Name", node.AutomationName));
        if (node.AutomationHelpText is not null)
            el.Add(new XAttribute("AutomationProperties.HelpText", node.AutomationHelpText));

        // RenderTransform and Clip as attributes when they fit the abbreviated form
        if (node.RenderTransform is not null && !node.RenderTransform.Matrix.IsIdentity)
            el.Add(new XAttribute("RenderTransform", node.RenderTransform.Matrix.ToString()));

        if (node.Clip is not null && TryFormatGeometryAbbreviated(node.Clip, out string? clipAbbrev))
            el.Add(new XAttribute("Clip", clipAbbrev!));

        if (node.OpacityMask is not null && TryFormatBrushAttribute(node.OpacityMask, out string? maskAttr))
            el.Add(new XAttribute("OpacityMask", maskAttr!));
    }

    private void AppendVisualNodeBasePropertyElements(
        XElement el, string elementName, XpsVisualNode node)
    {
        if (node.RenderTransform is not null && !node.RenderTransform.Matrix.IsIdentity)
        {
            // Already emitted as attribute; property-element form not needed unless
            // the attribute form was suppressed (it never is, since all matrix transforms
            // have an inline string form).  No-op here.
        }

        // Clip as property-element when it cannot fit the abbreviated form.
        if (node.Clip is not null && !TryFormatGeometryAbbreviated(node.Clip, out _))
            el.Add(BuildGeometryPropertyElement($"{elementName}.Clip", node.Clip));

        // OpacityMask as property-element when it isn't a simple color.
        if (node.OpacityMask is not null && !TryFormatBrushAttribute(node.OpacityMask, out _))
            el.Add(BuildBrushPropertyElement($"{elementName}.OpacityMask", node.OpacityMask));
    }

    // ── Resource dictionary ───────────────────────────────────────────────────

    private XElement BuildResourceDictionaryElement(string propertyName, XpsResourceDictionary dict)
    {
        var propEl = new XElement(Ns + propertyName);
        var dictEl = new XElement(Ns + "ResourceDictionary");

        // a remote dictionary is written as the reference to its part; the part holds the entries
        if (!string.IsNullOrWhiteSpace(dict.Source))
        {
            dictEl.Add(new XAttribute("Source", dict.Source));
            propEl.Add(dictEl);
            return propEl;
        }

        foreach (KeyValuePair<string, object> pair in dict.Entries)
        {
            string key = pair.Key;
            object value = pair.Value;
            XElement? entryEl = value switch
            {
                XpsBrush brush                 => BuildBrushElement(brush),
                XpsMatrixTransform xform       => BuildMatrixTransformElement(xform),
                XpsPathGeometry geom           => BuildPathGeometryElement(geom),
                XpsVisualNode vnode            => BuildVisualNode(vnode),
                _ => null,
            };

            if (entryEl is null) continue;

            entryEl.Add(new XAttribute(XNs + "Key", key));
            dictEl.Add(entryEl);
        }

        propEl.Add(dictEl);
        return propEl;
    }

    // ── Brush property element ────────────────────────────────────────────────

    private XElement BuildBrushPropertyElement(string propertyName, XpsBrush brush)
    {
        var propEl = new XElement(Ns + propertyName);
        propEl.Add(BuildBrushElement(brush));
        return propEl;
    }

    private XElement BuildBrushElement(XpsBrush brush) =>
        brush switch
        {
            XpsSolidColorBrush solid   => BuildSolidColorBrushElement(solid),
            XpsLinearGradientBrush lgb => BuildLinearGradientBrushElement(lgb),
            XpsRadialGradientBrush rgb => BuildRadialGradientBrushElement(rgb),
            XpsImageBrush img          => BuildImageBrushElement(img),
            XpsVisualBrush vb          => BuildVisualBrushElement(vb),
            _ => throw new InvalidOperationException("The brush type " + brush.GetType().Name + " cannot be written."),
        };

    private static XElement BuildSolidColorBrushElement(XpsSolidColorBrush brush)
    {
        var el = new XElement(Ns + "SolidColorBrush",
            new XAttribute("Color", brush.Color.ToString()));
        if (brush.Opacity != DefaultOpacity)
            el.Add(new XAttribute("Opacity", FormatDouble(brush.Opacity)));
        return el;
    }

    private XElement BuildLinearGradientBrushElement(XpsLinearGradientBrush brush)
    {
        var el = new XElement(Ns + "LinearGradientBrush",
            new XAttribute("StartPoint", brush.StartPoint.ToString()),
            new XAttribute("EndPoint",   brush.EndPoint.ToString()));

        AppendGradientBrushSharedAttributes(el, brush);
        AppendGradientBrushTransformAndStops(el, "LinearGradientBrush", brush);
        return el;
    }

    private XElement BuildRadialGradientBrushElement(XpsRadialGradientBrush brush)
    {
        var el = new XElement(Ns + "RadialGradientBrush");

        // Elide defaults
        if (brush.Center != new XpsPoint(0.5, 0.5))
            el.Add(new XAttribute("Center", brush.Center.ToString()));
        if (brush.GradientOrigin != new XpsPoint(0.5, 0.5))
            el.Add(new XAttribute("GradientOrigin", brush.GradientOrigin.ToString()));
        if (brush.RadiusX != 0.5)
            el.Add(new XAttribute("RadiusX", FormatDouble(brush.RadiusX)));
        if (brush.RadiusY != 0.5)
            el.Add(new XAttribute("RadiusY", FormatDouble(brush.RadiusY)));

        AppendGradientBrushSharedAttributes(el, brush);
        AppendGradientBrushTransformAndStops(el, "RadialGradientBrush", brush);
        return el;
    }

    private static void AppendGradientBrushSharedAttributes(XElement el, XpsGradientBrush brush)
    {
        if (brush.Opacity != DefaultOpacity)
            el.Add(new XAttribute("Opacity", FormatDouble(brush.Opacity)));
        if (brush.SpreadMethod != XpsSpreadMethod.Pad)
            el.Add(new XAttribute("SpreadMethod", brush.SpreadMethod.ToString()));
        el.Add(new XAttribute("MappingMode", brush.MappingMode.ToString())); // required
        if (brush.ColorInterpolationMode != XpsColorInterpolationMode.SRgbLinearInterpolation)
            el.Add(new XAttribute("ColorInterpolationMode", brush.ColorInterpolationMode.ToString()));
    }

    private void AppendGradientBrushTransformAndStops(
        XElement el, string brushName, XpsGradientBrush brush)
    {
        if (brush.Transform is not null && !brush.Transform.Matrix.IsIdentity)
        {
            var xformEl = new XElement(Ns + $"{brushName}.Transform");
            xformEl.Add(BuildMatrixTransformElement(brush.Transform));
            el.Add(xformEl);
        }

        var stopsEl = new XElement(Ns + $"{brushName}.GradientStops");
        foreach (var stop in brush.GradientStops)
            stopsEl.Add(BuildGradientStopElement(stop));
        el.Add(stopsEl);
    }

    private static XElement BuildGradientStopElement(XpsGradientStop stop) =>
        new XElement(Ns + "GradientStop",
            new XAttribute("Color",  stop.Color.ToString()),
            new XAttribute("Offset", FormatDouble(stop.Offset)));

    private XElement BuildImageBrushElement(XpsImageBrush brush)
    {
        var el = new XElement(Ns + "ImageBrush",
            new XAttribute("ImageSource", brush.ImageSource),
            new XAttribute("Viewport",    FormatRect(brush.Viewport)),
            new XAttribute("Viewbox",     FormatRect(brush.Viewbox)));

        if (brush.Opacity != DefaultOpacity)
            el.Add(new XAttribute("Opacity", FormatDouble(brush.Opacity)));
        el.Add(new XAttribute("ViewportUnits", brush.ViewportUnits.ToString())); // required
        el.Add(new XAttribute("ViewboxUnits", brush.ViewboxUnits.ToString())); // required
        if (brush.TileMode != XpsTileMode.None)
            el.Add(new XAttribute("TileMode", brush.TileMode.ToString()));

        if (brush.Transform is not null && !brush.Transform.Matrix.IsIdentity)
        {
            var xformEl = new XElement(Ns + "ImageBrush.Transform");
            xformEl.Add(BuildMatrixTransformElement(brush.Transform));
            el.Add(xformEl);
        }

        return el;
    }

    private XElement BuildVisualBrushElement(XpsVisualBrush brush)
    {
        var el = new XElement(Ns + "VisualBrush",
            new XAttribute("Viewport", FormatRect(brush.Viewport)),
            new XAttribute("Viewbox",  FormatRect(brush.Viewbox)));

        if (brush.Opacity != DefaultOpacity)
            el.Add(new XAttribute("Opacity", FormatDouble(brush.Opacity)));
        el.Add(new XAttribute("ViewportUnits", brush.ViewportUnits.ToString())); // required
        el.Add(new XAttribute("ViewboxUnits", brush.ViewboxUnits.ToString())); // required
        if (brush.TileMode != XpsTileMode.None)
            el.Add(new XAttribute("TileMode", brush.TileMode.ToString()));

        if (brush.Transform is not null && !brush.Transform.Matrix.IsIdentity)
        {
            var xformEl = new XElement(Ns + "VisualBrush.Transform");
            xformEl.Add(BuildMatrixTransformElement(brush.Transform));
            el.Add(xformEl);
        }

        if (brush.Visual is not null)
        {
            var visualEl = new XElement(Ns + "VisualBrush.Visual");
            var innerEl = BuildVisualNode(brush.Visual);
            if (innerEl is not null) visualEl.Add(innerEl);
            el.Add(visualEl);
        }

        return el;
    }

    // ── Transform ─────────────────────────────────────────────────────────────

    private static XElement BuildMatrixTransformElement(XpsMatrixTransform xform) =>
        new XElement(Ns + "MatrixTransform",
            new XAttribute("Matrix", xform.Matrix.ToString()));

    // ── Geometry property element ─────────────────────────────────────────────

    private XElement BuildGeometryPropertyElement(string propertyName, XpsPathGeometry geom)
    {
        var propEl = new XElement(Ns + propertyName);
        propEl.Add(BuildPathGeometryElement(geom));
        return propEl;
    }

    private XElement BuildPathGeometryElement(XpsPathGeometry geom)
    {
        var el = new XElement(Ns + "PathGeometry");

        if (geom.FillRule != XpsFillRule.EvenOdd)
            el.Add(new XAttribute("FillRule", geom.FillRule.ToString()));

        if (geom.Transform is not null && !geom.Transform.Matrix.IsIdentity)
        {
            var xformEl = new XElement(Ns + "PathGeometry.Transform");
            xformEl.Add(BuildMatrixTransformElement(geom.Transform));
            el.Add(xformEl);
        }

        foreach (var fig in geom.Figures)
            el.Add(BuildPathFigureElement(fig));

        return el;
    }

    private XElement BuildPathFigureElement(XpsPathFigure figure)
    {
        var el = new XElement(Ns + "PathFigure",
            new XAttribute("StartPoint", figure.StartPoint.ToString()));

        if (figure.IsClosed)
            el.Add(new XAttribute("IsClosed", "true"));
        if (!figure.IsFilled)
            el.Add(new XAttribute("IsFilled", "false"));

        foreach (var seg in figure.Segments)
        {
            var segEl = BuildSegmentElement(seg);
            if (segEl is not null) el.Add(segEl);
        }

        return el;
    }

    private static XElement? BuildSegmentElement(XpsPathSegment seg) =>
        seg switch
        {
            XpsPolyLineSegment ls           => BuildPolyLineSegmentElement(ls),
            XpsPolyBezierSegment bs         => BuildPolyBezierSegmentElement(bs),
            XpsPolyQuadraticBezierSegment qs => BuildPolyQuadraticBezierSegmentElement(qs),
            XpsArcSegment arc               => BuildArcSegmentElement(arc),
            _ => null,
        };

    private static XElement BuildPolyLineSegmentElement(XpsPolyLineSegment seg)
    {
        var el = new XElement(Ns + "PolyLineSegment",
            new XAttribute("Points", FormatPoints(seg.Points)));
        if (!seg.IsStroked)
            el.Add(new XAttribute("IsStroked", "false"));
        return el;
    }

    private static XElement BuildPolyBezierSegmentElement(XpsPolyBezierSegment seg)
    {
        var el = new XElement(Ns + "PolyBezierSegment",
            new XAttribute("Points", FormatPoints(seg.Points)));
        if (!seg.IsStroked)
            el.Add(new XAttribute("IsStroked", "false"));
        return el;
    }

    private static XElement BuildPolyQuadraticBezierSegmentElement(XpsPolyQuadraticBezierSegment seg)
    {
        var el = new XElement(Ns + "PolyQuadraticBezierSegment",
            new XAttribute("Points", FormatPoints(seg.Points)));
        if (!seg.IsStroked)
            el.Add(new XAttribute("IsStroked", "false"));
        return el;
    }

    private static XElement BuildArcSegmentElement(XpsArcSegment seg)
    {
        // RotationAngle is required by the schema, also when it is 0
        var el = new XElement(Ns + "ArcSegment",
            new XAttribute("Point",          seg.Point.ToString()),
            new XAttribute("Size",           seg.Size.ToString()),
            new XAttribute("RotationAngle",  FormatDouble(seg.RotationAngle)),
            new XAttribute("SweepDirection", seg.SweepDirection.ToString()),
            new XAttribute("IsLargeArc",     seg.IsLargeArc ? "true" : "false"));

        if (!seg.IsStroked)
            el.Add(new XAttribute("IsStroked", "false"));

        return el;
    }

    // ── Abbreviated geometry ──────────────────────────────────────────────────

    /// <summary>
    /// Attempts to serialize <paramref name="geom"/> as an abbreviated path string.
    /// Succeeds when the geometry has no geometry-level transform and all segments
    /// are one of the four supported segment types.
    /// Returns <see langword="false"/> when structured element form must be used.
    /// </summary>
    private static bool TryFormatGeometryAbbreviated(
        XpsPathGeometry geom, out string? abbreviated)
    {
        // A geometry-level transform cannot be expressed in abbreviated form.
        if (geom.Transform is not null && !geom.Transform.Matrix.IsIdentity)
        {
            abbreviated = null;
            return false;
        }

        // Neither can IsFilled="false": the abbreviated syntax has no such flag, and the figure would come back filled.
        foreach (var figure in geom.Figures)
        {
            if (!figure.IsFilled)
            {
                abbreviated = null;
                return false;
            }
        }

        var sb = new StringBuilder();

        // Fill-rule prefix (F0 = EvenOdd [default], F1 = NonZero)
        if (geom.FillRule == XpsFillRule.NonZero)
            sb.Append("F1 ");

        bool first = true;
        foreach (var figure in geom.Figures)
        {
            if (!first) sb.Append(' ');
            first = false;

            // Move command
            sb.Append('M');
            sb.Append(figure.StartPoint.ToString());

            foreach (var seg in figure.Segments)
            {
                sb.Append(' ');
                if (!AppendSegmentAbbreviated(sb, seg))
                {
                    abbreviated = null;
                    return false;
                }
            }

            if (figure.IsClosed)
                sb.Append(" Z");
        }

        abbreviated = sb.ToString();
        return true;
    }

    private static bool AppendSegmentAbbreviated(StringBuilder sb, XpsPathSegment seg)
    {
        switch (seg)
        {
            case XpsPolyLineSegment ls:
                sb.Append('L');
                foreach (var pt in ls.Points)
                {
                    sb.Append(pt.ToString());
                    sb.Append(' ');
                }
                if (sb.Length > 0 && sb[sb.Length - 1] == ' ')
                    sb.Length--;
                if (!ls.IsStroked)
                {
                    // IsStroked=false is only expressible via structured element form.
                    return false;
                }
                return true;

            case XpsPolyBezierSegment bs:
                sb.Append('C');
                foreach (var pt in bs.Points)
                {
                    sb.Append(pt.ToString());
                    sb.Append(' ');
                }
                if (sb.Length > 0 && sb[sb.Length - 1] == ' ')
                    sb.Length--;
                if (!bs.IsStroked)
                    return false;
                return true;

            case XpsPolyQuadraticBezierSegment qs:
                sb.Append('Q');
                foreach (var pt in qs.Points)
                {
                    sb.Append(pt.ToString());
                    sb.Append(' ');
                }
                if (sb.Length > 0 && sb[sb.Length - 1] == ' ')
                    sb.Length--;
                if (!qs.IsStroked)
                    return false;
                return true;

            case XpsArcSegment arc:
                // A rx,ry rotation largeArcFlag sweepFlag x,y
                sb.Append('A');
                sb.Append(FormatDouble(arc.Size.Width));
                sb.Append(',');
                sb.Append(FormatDouble(arc.Size.Height));
                sb.Append(' ');
                sb.Append(FormatDouble(arc.RotationAngle));
                sb.Append(' ');
                sb.Append(arc.IsLargeArc ? '1' : '0');
                sb.Append(' ');
                sb.Append(arc.SweepDirection == XpsSweepDirection.Clockwise ? '1' : '0');
                sb.Append(' ');
                sb.Append(arc.Point.ToString());
                if (!arc.IsStroked)
                    return false;
                return true;

            default:
                return false;
        }
    }

    // ── Brush inline attribute form ───────────────────────────────────────────

    /// <summary>
    /// Attempts to represent <paramref name="brush"/> as an inline attribute string.
    /// Only <see cref="XpsSolidColorBrush"/> with full opacity qualifies for inline form.
    /// </summary>
    private static bool TryFormatBrushAttribute(XpsBrush? brush, out string? value)
    {
        if (brush is XpsSolidColorBrush solid && solid.Opacity == DefaultOpacity)
        {
            value = solid.Color.ToString();
            return true;
        }

        value = null;
        return false;
    }

    // ── Formatting helpers ────────────────────────────────────────────────────

    private static string FormatDouble(double value) => XpsNumber.Format(value);

    private static string FormatRect(XpsRect r) => r.ToString();

    private static string FormatPoints(IReadOnlyList<XpsPoint> points)
    {
        if (points.Count == 0) return string.Empty;

        var sb = new StringBuilder();
        for (int i = 0; i < points.Count; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(points[i].ToString());
        }
        return sb.ToString();
    }

    private static string FormatDoubleList(IReadOnlyList<double> values)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < values.Count; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(FormatDouble(values[i]));
        }
        return sb.ToString();
    }
}
