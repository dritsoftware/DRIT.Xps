using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using DRIT.Xps.Model;
using DRIT.Xps.Packaging.Opc;
using DRIT.Xps.Serialization.GraphicsReader;

namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// Reads XPS FixedPage XML into the <see cref="XpsFixedPageDto"/> DTO graph.
/// Strict structural checks are applied: missing required attributes and unexpected
/// element positions are recorded in the caller-supplied diagnostics
/// collection rather than thrown as exceptions.
/// </summary>
internal sealed class XpsGraphicsDtoReader
{
    private static readonly XNamespace Ns =
        "http://schemas.microsoft.com/xps/2005/06";

    // x: namespace used for x:Key and x:Uid in XPS packages
    private static readonly XNamespace XNs =
        "http://schemas.microsoft.com/winfx/2006/xaml";

    // xml: namespace for xml:lang
    private static readonly XNamespace XmlNs = XNamespace.Xml;

    // the namespace XPS packages use for x:Key (the Microsoft XAML namespace above is accepted too)
    private static readonly XNamespace XKey =
        "http://schemas.microsoft.com/xps/2005/06/resourcedictionary-key";

    // the loader of the call in progress (a reader can be used from several threads)
    [ThreadStatic]
    private static XpsRemoteDictionaryLoader? t_loader;

    // -------------------------------------------------------------------------
    // Public entry points
    // -------------------------------------------------------------------------

    /// <summary>
    /// Parses <paramref name="xml"/> as a FixedPage document and returns the
    /// populated DTO.  Parse and structural diagnostics are appended to
    /// <paramref name="diagnostics"/> when provided.
    /// </summary>
    public XpsFixedPageDto ReadFixedPage(string xml, IList<string>? diagnostics = null) =>
        ReadFixedPageCore(xml, null, diagnostics);

    /// <summary>
    /// As <see cref="ReadFixedPage(string, IList{string}?)"/>, and loads the remote resource dictionaries
    /// (<c>&lt;ResourceDictionary Source="..."/&gt;</c>) the page names: <paramref name="loadRemoteDictionary"/> receives the
    /// <c>Source</c> as written and returns the XML of that part (or <c>null</c> when there is none).
    /// </summary>
    public XpsFixedPageDto ReadFixedPage(string xml, XpsRemoteDictionaryLoader loadRemoteDictionary, IList<string>? diagnostics = null)
    {
        if (loadRemoteDictionary is null) throw new ArgumentNullException(nameof(loadRemoteDictionary));
        return ReadFixedPageCore(xml, loadRemoteDictionary, diagnostics);
    }

    /// <summary>
    /// Reads <paramref name="page"/> of a package read by <see cref="XpsPackageReader"/>; the remote resource dictionaries it
    /// names are loaded from the parts of <paramref name="document"/>.
    /// </summary>
    public XpsFixedPageDto ReadFixedPage(XpsPackage document, XpsFixedPage page, IList<string>? diagnostics = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (page is null) throw new ArgumentNullException(nameof(page));
        if (string.IsNullOrWhiteSpace(page.RawXml))
        {
            return ReadFixedPageCore(string.Empty, null, diagnostics);
        }

        return ReadFixedPageCore(page.RawXml!, source =>
            document.TryGetPartBytes(source, page, out var bytes) ? XpsXmlText.Decode(bytes) : null, diagnostics);
    }

    private XpsFixedPageDto ReadFixedPageCore(string xml, XpsRemoteDictionaryLoader? loader, IList<string>? diagnostics)
    {
        var previous = t_loader;
        t_loader = loader;
        try
        {
            return ReadFixedPageCore(xml, diagnostics);
        }
        finally
        {
            t_loader = previous;
        }
    }

    private XpsFixedPageDto ReadFixedPageCore(string xml, IList<string>? diagnostics)
    {
        var dto = new XpsFixedPageDto();

        XDocument doc;
        try
        {
            doc = XpsXml.Parse(xml);
        }
        catch (InvalidDataException)
        {
            // a DTD or hostile nesting is a refusal, not a recoverable parse problem
            throw;
        }
        catch (Exception ex)
        {
            diagnostics?.Add("FixedPage XML parse failure: " + ex.Message);
            return dto;
        }

        var root = doc.Root;
        if (root is not null)
        {
            // an OpenXPS page is read as the same markup in the other namespace
            XpsXml.Retarget(root, XpsNamespaces.OpenXps, Ns.NamespaceName);
        }

        if (root is null || root.Name != Ns + "FixedPage")
        {
            diagnostics?.Add("Root element must be <FixedPage> in the XPS namespace.");
            return dto;
        }

        ReadFixedPageElement(root, dto, diagnostics);
        return dto;
    }

    // -------------------------------------------------------------------------
    // FixedPage
    // -------------------------------------------------------------------------

    private void ReadFixedPageElement(
        XElement el, XpsFixedPageDto dto, IList<string>? diag)
    {
        dto.Width = RequireDoubleAttribute(el, "Width", "FixedPage", diag);
        dto.Height = RequireDoubleAttribute(el, "Height", "FixedPage", diag);

        dto.Language = (string?)el.Attribute(XmlNs + "lang");
        if (dto.Language is null)
            diag?.Add("FixedPage: required attribute xml:lang is missing.");

        dto.ContentBox = (string?)el.Attribute("ContentBox");
        dto.BleedBox = (string?)el.Attribute("BleedBox");
        // not part of the schema on the page itself; read so that writing the page again reports it instead of dropping it
        dto.NavigateUri = ReadNavigateUri(el);

        foreach (var child in el.Elements())
        {
            if (child.Name == Ns + "FixedPage.Resources")
            {
                dto.Resources = ReadResourceDictionary(child, diag);
            }
            else
            {
                var node = TryReadVisualNode(child, diag);
                if (node is not null)
                    dto.Children.Add(node);
                else if (child.Name.NamespaceName == Ns.NamespaceName)
                    diag?.Add($"FixedPage: unexpected child element <{child.Name.LocalName}>.");
            }
        }
    }

    // FixedPage.NavigateUri is the attribute of the standard; a plain NavigateUri is what earlier versions of this library wrote, still read
    private static string? ReadNavigateUri(XElement el) =>
        (string?)el.Attribute("FixedPage.NavigateUri") ?? (string?)el.Attribute("NavigateUri");

    // -------------------------------------------------------------------------
    // Visual nodes
    // -------------------------------------------------------------------------

    private XpsVisualNodeDto? TryReadVisualNode(XElement el, IList<string>? diag)
    {
        if (el.Name.NamespaceName != Ns.NamespaceName)
            return null;

        return el.Name.LocalName switch
        {
            "Canvas" => ReadCanvas(el, diag),
            "Path" => ReadPath(el, diag),
            "Glyphs" => ReadGlyphs(el, diag),
            _ => null
        };
    }

    private void ReadVisualNodeCommon(
        XElement el, string elementName, XpsVisualNodeDto dto, IList<string>? diag)
    {
        dto.RenderTransformAttribute = (string?)el.Attribute("RenderTransform");
        dto.ClipAttribute = (string?)el.Attribute("Clip");
        dto.Opacity = TryParseDoubleAttribute(el, "Opacity");
        dto.OpacityMaskAttribute = (string?)el.Attribute("OpacityMask");
        dto.Name = (string?)el.Attribute("Name");
        dto.NavigateUri = ReadNavigateUri(el);
        // the attribute of the standard is RenderOptions.EdgeMode="Aliased"; UseAliasedEdgeMode is what earlier versions of this library wrote (a name that is not in the schema), still read
        var edgeMode = (string?)el.Attribute("RenderOptions.EdgeMode");
        dto.UseAliasedEdgeMode = edgeMode is not null
            ? string.Equals(edgeMode.Trim(), "Aliased", StringComparison.OrdinalIgnoreCase)
            : TryParseBoolAttribute(el, "UseAliasedEdgeMode");
        dto.AutomationName = (string?)el.Attribute("AutomationProperties.Name");
        dto.AutomationHelpText = (string?)el.Attribute("AutomationProperties.HelpText");

        // Property elements that are common to all visual node types
        foreach (var child in el.Elements())
        {
            var prop = GetPropertyElementName(child, elementName);
            if (prop is null) continue; // not a property element for this parent

            switch (prop)
            {
                case "RenderTransform":
                    dto.RenderTransformElement = ReadMatrixTransformFromContainer(
                        child, $"{elementName}.RenderTransform", diag);
                    break;

                case "Clip":
                    dto.ClipElement = ReadPathGeometryFromContainer(
                        child, $"{elementName}.Clip", diag);
                    break;

                case "OpacityMask":
                    dto.OpacityMaskElement = ReadBrushFromContainer(
                        child, $"{elementName}.OpacityMask", diag);
                    break;
            }
        }
    }

    private XpsCanvasDto ReadCanvas(XElement el, IList<string>? diag)
    {
        var dto = new XpsCanvasDto();
        ReadVisualNodeCommon(el, "Canvas", dto, diag);

        dto.SnapsToDevicePixels = TryParseBoolAttribute(el, "SnapsToDevicePixels");
        dto.Uid = (string?)el.Attribute(XNs + "Uid") ?? (string?)el.Attribute(XKey + "Uid");

        foreach (var child in el.Elements())
        {
            if (GetPropertyElementName(child, "Canvas") is string prop)
            {
                switch (prop)
                {
                    case "Resources":
                        dto.Resources = ReadResourceDictionary(child, diag);
                        break;
                    // RenderTransform, Clip, OpacityMask already handled in common
                }
            }
            else
            {
                var node = TryReadVisualNode(child, diag);
                if (node is not null)
                    dto.Children.Add(node);
                else if (child.Name.NamespaceName == Ns.NamespaceName)
                    diag?.Add($"Canvas: unexpected child element <{child.Name.LocalName}>.");
            }
        }

        return dto;
    }

    private XpsPathDto ReadPath(XElement el, IList<string>? diag)
    {
        var dto = new XpsPathDto();
        ReadVisualNodeCommon(el, "Path", dto, diag);

        dto.DataAttribute = (string?)el.Attribute("Data");
        dto.FillAttribute = (string?)el.Attribute("Fill");
        dto.StrokeAttribute = (string?)el.Attribute("Stroke");
        dto.StrokeThickness = TryParseDoubleAttribute(el, "StrokeThickness");
        dto.StrokeDashArray = (string?)el.Attribute("StrokeDashArray");
        dto.StrokeDashOffset = TryParseDoubleAttribute(el, "StrokeDashOffset");
        dto.StrokeDashCap = (string?)el.Attribute("StrokeDashCap");
        dto.StrokeStartLineCap = (string?)el.Attribute("StrokeStartLineCap");
        dto.StrokeEndLineCap = (string?)el.Attribute("StrokeEndLineCap");
        dto.StrokeLineJoin = (string?)el.Attribute("StrokeLineJoin");
        dto.StrokeMiterLimit = TryParseDoubleAttribute(el, "StrokeMiterLimit");
        dto.SnapsToDevicePixels = TryParseBoolAttribute(el, "SnapsToDevicePixels");

        foreach (var child in el.Elements())
        {
            if (GetPropertyElementName(child, "Path") is string prop)
            {
                switch (prop)
                {
                    case "Data":
                        dto.DataElement = ReadPathGeometryFromContainer(
                            child, "Path.Data", diag);
                        break;
                    case "Fill":
                        dto.FillElement = ReadBrushFromContainer(child, "Path.Fill", diag);
                        break;
                    case "Stroke":
                        dto.StrokeElement = ReadBrushFromContainer(child, "Path.Stroke", diag);
                        break;
                    // RenderTransform, Clip, OpacityMask handled in common
                }
            }
        }

        return dto;
    }

    private XpsGlyphsDto ReadGlyphs(XElement el, IList<string>? diag)
    {
        var dto = new XpsGlyphsDto();
        ReadVisualNodeCommon(el, "Glyphs", dto, diag);

        dto.FontUri = RequireStringAttribute(el, "FontUri", "Glyphs", diag);
        dto.FontRenderingEmSize = RequireDoubleAttribute(
            el, "FontRenderingEmSize", "Glyphs", diag);
        dto.OriginX = RequireDoubleAttribute(el, "OriginX", "Glyphs", diag);
        dto.OriginY = RequireDoubleAttribute(el, "OriginY", "Glyphs", diag);

        dto.UnicodeString = (string?)el.Attribute("UnicodeString");
        dto.Indices = (string?)el.Attribute("Indices");
        dto.FillAttribute = (string?)el.Attribute("Fill");
        dto.StyleSimulations = (string?)el.Attribute("StyleSimulations");
        dto.BidiLevel = TryParseIntAttribute(el, "BidiLevel");
        dto.IsSideways = TryParseBoolAttribute(el, "IsSideways");
        dto.Language = (string?)el.Attribute(XmlNs + "lang");

        foreach (var child in el.Elements())
        {
            if (GetPropertyElementName(child, "Glyphs") is string prop && prop == "Fill")
                dto.FillElement = ReadBrushFromContainer(child, "Glyphs.Fill", diag);
        }

        return dto;
    }

    // -------------------------------------------------------------------------
    // PathGeometry
    // -------------------------------------------------------------------------

    private XpsPathGeometryDto? ReadPathGeometryFromContainer(
        XElement container, string context, IList<string>? diag)
    {
        var geomEl = container.Elements(Ns + "PathGeometry").FirstOrDefault();
        if (geomEl is null)
        {
            diag?.Add($"{context}: expected <PathGeometry> child not found.");
            return null;
        }
        return ReadPathGeometry(geomEl, diag);
    }

    private XpsPathGeometryDto ReadPathGeometry(XElement el, IList<string>? diag)
    {
        var dto = new XpsPathGeometryDto();
        dto.FiguresAttribute = (string?)el.Attribute("Figures");
        dto.FillRule = (string?)el.Attribute("FillRule");
        dto.TransformAttribute = (string?)el.Attribute("Transform");

        foreach (var child in el.Elements())
        {
            if (child.Name == Ns + "PathGeometry.Transform")
            {
                dto.TransformElement = ReadMatrixTransformFromContainer(
                    child, "PathGeometry.Transform", diag);
            }
            else if (child.Name == Ns + "PathFigure")
            {
                dto.Figures.Add(ReadPathFigure(child, diag));
            }
        }

        return dto;
    }

    private XpsPathFigureDto ReadPathFigure(XElement el, IList<string>? diag)
    {
        var dto = new XpsPathFigureDto();
        dto.StartPoint = RequireStringAttribute(el, "StartPoint", "PathFigure", diag);
        dto.IsClosed = TryParseBoolAttribute(el, "IsClosed");
        dto.IsFilled = TryParseBoolAttribute(el, "IsFilled");

        foreach (var child in el.Elements())
        {
            var segment = TryReadSegment(child, diag);
            if (segment is not null)
                dto.Segments.Add(segment);
            else if (child.Name.NamespaceName == Ns.NamespaceName)
                diag?.Add($"PathFigure: unexpected child element <{child.Name.LocalName}>.");
        }

        return dto;
    }

    private XpsPathSegmentDto? TryReadSegment(XElement el, IList<string>? diag)
    {
        if (el.Name.NamespaceName != Ns.NamespaceName) return null;

        return el.Name.LocalName switch
        {
            "PolyLineSegment" => ReadPolyLineSegment(el, diag),
            "PolyBezierSegment" => ReadPolyBezierSegment(el, diag),
            "PolyQuadraticBezierSegment" => ReadPolyQuadraticBezierSegment(el, diag),
            "ArcSegment" => ReadArcSegment(el, diag),
            _ => null
        };
    }

    private static XpsPolyLineSegmentDto ReadPolyLineSegment(
        XElement el, IList<string>? diag)
    {
        var dto = new XpsPolyLineSegmentDto();
        dto.Points = RequireStringAttribute(el, "Points", "PolyLineSegment", diag);
        dto.IsStroked = TryParseBoolAttribute(el, "IsStroked");
        return dto;
    }

    private static XpsPolyBezierSegmentDto ReadPolyBezierSegment(
        XElement el, IList<string>? diag)
    {
        var dto = new XpsPolyBezierSegmentDto();
        dto.Points = RequireStringAttribute(el, "Points", "PolyBezierSegment", diag);
        dto.IsStroked = TryParseBoolAttribute(el, "IsStroked");
        return dto;
    }

    private static XpsPolyQuadraticBezierSegmentDto ReadPolyQuadraticBezierSegment(
        XElement el, IList<string>? diag)
    {
        var dto = new XpsPolyQuadraticBezierSegmentDto();
        dto.Points = RequireStringAttribute(
            el, "Points", "PolyQuadraticBezierSegment", diag);
        dto.IsStroked = TryParseBoolAttribute(el, "IsStroked");
        return dto;
    }

    private static XpsArcSegmentDto ReadArcSegment(XElement el, IList<string>? diag)
    {
        var dto = new XpsArcSegmentDto();
        dto.Point = RequireStringAttribute(el, "Point", "ArcSegment", diag);
        dto.Size = RequireStringAttribute(el, "Size", "ArcSegment", diag);
        dto.RotationAngle = RequireDoubleAttribute(el, "RotationAngle", "ArcSegment", diag);
        dto.IsLargeArc = RequireBoolAttribute(el, "IsLargeArc", "ArcSegment", diag);
        dto.SweepDirection = RequireStringAttribute(
            el, "SweepDirection", "ArcSegment", diag);
        dto.IsStroked = TryParseBoolAttribute(el, "IsStroked");
        return dto;
    }

    // -------------------------------------------------------------------------
    // Brushes
    // -------------------------------------------------------------------------

    private XpsBrushDto? ReadBrushFromContainer(
        XElement container, string context, IList<string>? diag)
    {
        var brushEl = container.Elements()
            .FirstOrDefault(e => e.Name.NamespaceName == Ns.NamespaceName);

        if (brushEl is null)
        {
            diag?.Add($"{context}: brush property element has no recognized child.");
            return null;
        }

        return brushEl.Name.LocalName switch
        {
            "SolidColorBrush" => ReadSolidColorBrush(brushEl, diag),
            "LinearGradientBrush" => ReadLinearGradientBrush(brushEl, diag),
            "RadialGradientBrush" => ReadRadialGradientBrush(brushEl, diag),
            "ImageBrush" => ReadImageBrush(brushEl, diag),
            "VisualBrush" => ReadVisualBrush(brushEl, diag),
            _ => LogUnknownBrush(brushEl, context, diag)
        };
    }

    private static XpsBrushDto? LogUnknownBrush(
        XElement el, string context, IList<string>? diag)
    {
        diag?.Add($"{context}: unrecognized brush element <{el.Name.LocalName}>.");
        return null;
    }

    private static XpsSolidColorBrushDto ReadSolidColorBrush(
        XElement el, IList<string>? diag)
    {
        var dto = new XpsSolidColorBrushDto();
        dto.Color = RequireStringAttribute(el, "Color", "SolidColorBrush", diag);
        dto.Opacity = TryParseDoubleAttribute(el, "Opacity");
        return dto;
    }

    private XpsLinearGradientBrushDto ReadLinearGradientBrush(
        XElement el, IList<string>? diag)
    {
        var dto = new XpsLinearGradientBrushDto();
        dto.StartPoint = RequireStringAttribute(el, "StartPoint", "LinearGradientBrush", diag);
        dto.EndPoint = RequireStringAttribute(el, "EndPoint", "LinearGradientBrush", diag);
        dto.SpreadMethod = (string?)el.Attribute("SpreadMethod");
        dto.MappingMode = (string?)el.Attribute("MappingMode");
        dto.ColorInterpolationMode = (string?)el.Attribute("ColorInterpolationMode");
        dto.Opacity = TryParseDoubleAttribute(el, "Opacity");
        dto.TransformAttribute = (string?)el.Attribute("Transform");

        foreach (var child in el.Elements())
        {
            if (child.Name == Ns + "LinearGradientBrush.Transform")
                dto.TransformElement = ReadMatrixTransformFromContainer(
                    child, "LinearGradientBrush.Transform", diag);
            else if (child.Name == Ns + "LinearGradientBrush.GradientStops")
                ReadGradientStopsInto(child, dto.GradientStops, diag);
        }

        if (dto.GradientStops.Count == 0)
            diag?.Add("LinearGradientBrush: at least one GradientStop is required.");

        return dto;
    }

    private XpsRadialGradientBrushDto ReadRadialGradientBrush(
        XElement el, IList<string>? diag)
    {
        var dto = new XpsRadialGradientBrushDto();
        dto.Center = RequireStringAttribute(el, "Center", "RadialGradientBrush", diag);
        dto.RadiusX = RequireDoubleAttribute(el, "RadiusX", "RadialGradientBrush", diag);
        dto.RadiusY = RequireDoubleAttribute(el, "RadiusY", "RadialGradientBrush", diag);
        dto.GradientOrigin = RequireStringAttribute(
            el, "GradientOrigin", "RadialGradientBrush", diag);
        dto.SpreadMethod = (string?)el.Attribute("SpreadMethod");
        dto.MappingMode = (string?)el.Attribute("MappingMode");
        dto.ColorInterpolationMode = (string?)el.Attribute("ColorInterpolationMode");
        dto.Opacity = TryParseDoubleAttribute(el, "Opacity");
        dto.TransformAttribute = (string?)el.Attribute("Transform");

        foreach (var child in el.Elements())
        {
            if (child.Name == Ns + "RadialGradientBrush.Transform")
                dto.TransformElement = ReadMatrixTransformFromContainer(
                    child, "RadialGradientBrush.Transform", diag);
            else if (child.Name == Ns + "RadialGradientBrush.GradientStops")
                ReadGradientStopsInto(child, dto.GradientStops, diag);
        }

        if (dto.GradientStops.Count == 0)
            diag?.Add("RadialGradientBrush: at least one GradientStop is required.");

        return dto;
    }

    private static void ReadGradientStopsInto(
        XElement container,
        IList<XpsGradientStopDto> target,
        IList<string>? diag)
    {
        foreach (var child in container.Elements(Ns + "GradientStop"))
        {
            var stop = new XpsGradientStopDto();
            stop.Color = RequireStringAttribute(child, "Color", "GradientStop", diag);
            stop.Offset = RequireDoubleAttribute(child, "Offset", "GradientStop", diag);
            target.Add(stop);
        }
    }

    private static XpsImageBrushDto ReadImageBrush(XElement el, IList<string>? diag)
    {
        var dto = new XpsImageBrushDto();
        dto.ImageSource = RequireStringAttribute(el, "ImageSource", "ImageBrush", diag);
        dto.Viewport = RequireStringAttribute(el, "Viewport", "ImageBrush", diag);
        dto.ViewportUnits = (string?)el.Attribute("ViewportUnits");
        dto.Viewbox = RequireStringAttribute(el, "Viewbox", "ImageBrush", diag);
        dto.ViewboxUnits = (string?)el.Attribute("ViewboxUnits");
        dto.TileMode = (string?)el.Attribute("TileMode");
        dto.Opacity = TryParseDoubleAttribute(el, "Opacity");
        dto.TransformAttribute = (string?)el.Attribute("Transform");

        foreach (var child in el.Elements())
        {
            if (child.Name == Ns + "ImageBrush.Transform")
                dto.TransformElement = ReadMatrixTransformFromContainer(
                    child, "ImageBrush.Transform", diag);
        }

        return dto;
    }

    private XpsVisualBrushDto ReadVisualBrush(XElement el, IList<string>? diag)
    {
        var dto = new XpsVisualBrushDto();
        dto.VisualAttribute = (string?)el.Attribute("Visual");
        dto.Viewport = RequireStringAttribute(el, "Viewport", "VisualBrush", diag);
        dto.ViewportUnits = (string?)el.Attribute("ViewportUnits");
        dto.Viewbox = RequireStringAttribute(el, "Viewbox", "VisualBrush", diag);
        dto.ViewboxUnits = (string?)el.Attribute("ViewboxUnits");
        dto.TileMode = (string?)el.Attribute("TileMode");
        dto.Opacity = TryParseDoubleAttribute(el, "Opacity");
        dto.TransformAttribute = (string?)el.Attribute("Transform");

        foreach (var child in el.Elements())
        {
            if (child.Name == Ns + "VisualBrush.Visual")
            {
                var visualEl = child.Elements()
                    .FirstOrDefault(e => e.Name.NamespaceName == Ns.NamespaceName);
                if (visualEl is not null)
                    dto.VisualElement = TryReadVisualNode(visualEl, diag);
            }
            else if (child.Name == Ns + "VisualBrush.Transform")
            {
                dto.TransformElement = ReadMatrixTransformFromContainer(
                    child, "VisualBrush.Transform", diag);
            }
        }

        return dto;
    }

    // -------------------------------------------------------------------------
    // MatrixTransform
    // -------------------------------------------------------------------------

    private static XpsMatrixTransformDto? ReadMatrixTransformFromContainer(
        XElement container, string context, IList<string>? diag)
    {
        var mtEl = container.Elements(Ns + "MatrixTransform").FirstOrDefault();
        if (mtEl is null)
        {
            diag?.Add($"{context}: expected <MatrixTransform> child not found.");
            return null;
        }
        var dto = new XpsMatrixTransformDto();
        dto.Matrix = RequireStringAttribute(mtEl, "Matrix", "MatrixTransform", diag);
        return dto;
    }

    // -------------------------------------------------------------------------
    // ResourceDictionary
    // -------------------------------------------------------------------------

    // container is the property element (FixedPage.Resources, Canvas.Resources); the standard puts a <ResourceDictionary> in it,
    // whose entries carry x:Key. The dictionary may instead name a part (Source), a remote resource dictionary.
    private XpsResourceDictionaryDto ReadResourceDictionary(
        XElement container, IList<string>? diag)
    {
        var dict = new XpsResourceDictionaryDto();

        var holder = container.Elements(Ns + "ResourceDictionary").FirstOrDefault();
        if (holder is null)
        {
            diag?.Add($"{container.Name.LocalName}: the entries must be wrapped in a <ResourceDictionary> element; they were read as if they were.");
            holder = container;
        }

        dict.Source = (string?)holder.Attribute("Source");
        ReadDictionaryEntries(holder, dict.Entries, diag);

        if (!string.IsNullOrWhiteSpace(dict.Source))
        {
            LoadRemoteDictionary(dict, diag);
        }

        return dict;
    }

    private void LoadRemoteDictionary(XpsResourceDictionaryDto dict, IList<string>? diag)
    {
        var loader = t_loader;
        if (loader is null)
        {
            diag?.Add($"ResourceDictionary: the remote dictionary '{dict.Source}' was not loaded (no loader was given); references to its entries stay unresolved.");
            return;
        }

        var text = loader(dict.Source!);
        if (text is null)
        {
            diag?.Add($"ResourceDictionary: the remote dictionary '{dict.Source}' is not in the package.");
            return;
        }

        XDocument document;
        try
        {
            document = XpsXml.Parse(text);
        }
        catch (InvalidDataException)
        {
            throw; // a DTD or hostile nesting is a refusal
        }
        catch (Exception ex)
        {
            diag?.Add($"ResourceDictionary: the remote dictionary '{dict.Source}' is not well-formed XML: {ex.Message}");
            return;
        }

        var root = document.Root;
        if (root is not null)
        {
            XpsXml.Retarget(root, XpsNamespaces.OpenXps, Ns.NamespaceName);
        }

        if (root is null || root.Name != Ns + "ResourceDictionary")
        {
            diag?.Add($"ResourceDictionary: the part '{dict.Source}' does not hold a <ResourceDictionary>.");
            return;
        }

        ReadDictionaryEntries(root, dict.RemoteEntries, diag);
    }

    private void ReadDictionaryEntries(XElement holder, IDictionary<string, object> entries, IList<string>? diag)
    {
        foreach (var child in holder.Elements())
        {
            if (child.Name.NamespaceName != Ns.NamespaceName) continue;

            var key = (string?)child.Attribute(XKey + "Key") ?? (string?)child.Attribute(XNs + "Key");
            if (key is null)
            {
                diag?.Add(
                    $"ResourceDictionary: entry <{child.Name.LocalName}> is missing x:Key; skipped.");
                continue;
            }

            object? entry = child.Name.LocalName switch
            {
                "SolidColorBrush" => ReadSolidColorBrush(child, diag),
                "LinearGradientBrush" => ReadLinearGradientBrush(child, diag),
                "RadialGradientBrush" => ReadRadialGradientBrush(child, diag),
                "ImageBrush" => ReadImageBrush(child, diag),
                "VisualBrush" => ReadVisualBrush(child, diag),
                "MatrixTransform" => ReadMatrixTransformDirect(child, diag),
                "PathGeometry" => ReadPathGeometry(child, diag),
                "Canvas" => ReadCanvas(child, diag),
                "Path" => ReadPath(child, diag),
                "Glyphs" => ReadGlyphs(child, diag),
                _ => LogUnknownResourceEntry(child, diag)
            };

            if (entry is not null)
                entries[key] = entry;
        }
    }

    private static XpsMatrixTransformDto ReadMatrixTransformDirect(
        XElement el, IList<string>? diag)
    {
        var dto = new XpsMatrixTransformDto();
        dto.Matrix = RequireStringAttribute(el, "Matrix", "MatrixTransform", diag);
        return dto;
    }

    private static object? LogUnknownResourceEntry(XElement el, IList<string>? diag)
    {
        diag?.Add($"ResourceDictionary: unrecognized entry element <{el.Name.LocalName}>; skipped.");
        return null;
    }

    // -------------------------------------------------------------------------
    // Attribute helpers
    // -------------------------------------------------------------------------

    /// <summary>Returns the property name if <paramref name="child"/> is a property
    /// element of <paramref name="parentLocalName"/> (e.g. "Canvas.Resources" → "Resources"),
    /// or <c>null</c> otherwise.</summary>
    private static string? GetPropertyElementName(XElement child, string parentLocalName)
    {
        if (child.Name.NamespaceName != Ns.NamespaceName) return null;
        var local = child.Name.LocalName;
        var prefix = parentLocalName + ".";
        return local.StartsWith(prefix, StringComparison.Ordinal)
            ? local.Substring(prefix.Length)
            : null;
    }

    private static double? RequireDoubleAttribute(
        XElement el, string attrName, string context, IList<string>? diag)
    {
        var raw = (string?)el.Attribute(attrName);
        if (raw is null)
        {
            diag?.Add($"{context}: required attribute {attrName} is missing.");
            return null;
        }
        if (XpsNumber.TryParse(raw, out var v))
            return v;
        diag?.Add($"{context}: attribute {attrName} value \"{raw}\" is not a valid number.");
        return null;
    }

    private static string? RequireStringAttribute(
        XElement el, string attrName, string context, IList<string>? diag)
    {
        var value = (string?)el.Attribute(attrName);
        if (value is null)
            diag?.Add($"{context}: required attribute {attrName} is missing.");
        return value;
    }

    private static bool? RequireBoolAttribute(
        XElement el, string attrName, string context, IList<string>? diag)
    {
        var raw = (string?)el.Attribute(attrName);
        if (raw is null)
        {
            diag?.Add($"{context}: required attribute {attrName} is missing.");
            return null;
        }
        if (bool.TryParse(raw, out var v)) return v;
        diag?.Add($"{context}: attribute {attrName} value \"{raw}\" is not a valid boolean.");
        return null;
    }

    private static double? TryParseDoubleAttribute(XElement el, string attrName)
    {
        var raw = (string?)el.Attribute(attrName);
        if (raw is null) return null;
        return XpsNumber.TryParse(raw, out var v)
            ? v
            : null;
    }

    private static bool? TryParseBoolAttribute(XElement el, string attrName)
    {
        var raw = (string?)el.Attribute(attrName);
        if (raw is null) return null;
        return bool.TryParse(raw, out var v) ? v : null;
    }

    private static int? TryParseIntAttribute(XElement el, string attrName)
    {
        var raw = (string?)el.Attribute(attrName);
        if (raw is null) return null;
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
            ? v
            : null;
    }
}
