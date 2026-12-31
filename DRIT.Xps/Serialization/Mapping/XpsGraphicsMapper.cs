using System;
using System.Collections.Generic;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Serialization.XsdDto;
using DRIT.Xps.Validation;

namespace DRIT.Xps.Serialization.Mapping;

/// <summary>
/// Maps XSD-shaped DTOs (<see cref="XpsFixedPageDto"/> and its children)
/// into the curated <see cref="XpsFixedPageVisualTree"/> model graph.
/// <para>
/// Responsibilities:
/// <list type="bullet">
///   <item><description>Apply XPS spec defaults for absent optional attributes.</description></item>
///   <item><description>Resolve dual-form properties (attribute vs. property-element).</description></item>
///   <item><description>Resolve <c>{StaticResource key}</c> references via the scope chain.</description></item>
///   <item><description>Emit <see cref="ValidationIssue"/> entries for missing required
///     attributes, unresolvable references, and constraint violations.</description></item>
/// </list>
/// </para>
/// </summary>
internal sealed class XpsGraphicsMapper
{
    // ── Entry point ───────────────────────────────────────────────────────────

    /// <summary>
    /// Maps a <see cref="XpsFixedPageDto"/> into a <see cref="XpsFixedPageVisualTree"/>.
    /// </summary>
    public MapResult<XpsFixedPageVisualTree> MapFixedPage(XpsFixedPageDto dto)
    {
        var ctx = new MappingContext();
        var tree = MapFixedPageCore(dto, ctx);
        return new MapResult<XpsFixedPageVisualTree>(tree, ctx.GetIssues());
    }

    // ── FixedPage ─────────────────────────────────────────────────────────────

    private static XpsFixedPageVisualTree MapFixedPageCore(XpsFixedPageDto dto, MappingContext ctx)
    {
        if (dto.Width is null)
            ctx.AddWarning("FIXEDPAGE_MISSING_WIDTH", "FixedPage/@Width is required but missing");
        if (dto.Height is null)
            ctx.AddWarning("FIXEDPAGE_MISSING_HEIGHT", "FixedPage/@Height is required but missing");

        var resources = MapResourceDictionary(dto.Resources, ctx);
        ctx.PushScope(resources);

        var tree = new XpsFixedPageVisualTree
        {
            Width       = dto.Width  ?? 0,
            Height      = dto.Height ?? 0,
            Language    = dto.Language,
            NavigateUri = dto.NavigateUri,
            Resources   = resources,
        };

        if (dto.ContentBox is not null)
        {
            if (XpsPrimitiveParser.TryParseRect(dto.ContentBox, out XpsRect cb))
                tree.ContentBox = cb;
            else
                ctx.AddWarning("FIXEDPAGE_INVALID_CONTENTBOX",
                    $"Cannot parse FixedPage/@ContentBox '{dto.ContentBox}'");
        }
        if (dto.BleedBox is not null)
        {
            if (XpsPrimitiveParser.TryParseRect(dto.BleedBox, out XpsRect bb))
                tree.BleedBox = bb;
            else
                ctx.AddWarning("FIXEDPAGE_INVALID_BLEEDBOX",
                    $"Cannot parse FixedPage/@BleedBox '{dto.BleedBox}'");
        }

        foreach (var child in dto.Children)
        {
            var node = MapVisualNode(child, ctx);
            if (node is not null) tree.Children.Add(node);
        }

        ctx.PopScope(resources);
        return tree;
    }

    // ── Visual nodes ──────────────────────────────────────────────────────────

    private static XpsVisualNode? MapVisualNode(XpsVisualNodeDto dto, MappingContext ctx)
    {
        using var nesting = NestingGuard.Enter();
        return dto switch
        {
            XpsCanvasDto canvas => MapCanvas(canvas, ctx),
            XpsPathDto   path   => MapPath(path, ctx),
            XpsGlyphsDto glyphs => MapGlyphs(glyphs, ctx),
            _ => LogUnknownDto(dto, ctx),
        };
    }

    private static XpsVisualNode? LogUnknownDto(XpsVisualNodeDto dto, MappingContext ctx)
    {
        ctx.AddWarning("UNKNOWN_VISUAL_NODE_DTO",
            $"Unsupported visual node DTO type '{dto.GetType().Name}'; skipped");
        return null;
    }

    private static void ApplyVisualNodeBase(XpsVisualNodeDto dto, XpsVisualNode node, MappingContext ctx)
    {
        node.RenderTransform = MapTransformDual(dto.RenderTransformElement, dto.RenderTransformAttribute, ctx);
        node.Clip            = MapPathGeometryDual(dto.ClipElement, dto.ClipAttribute, ctx);
        node.Opacity         = dto.Opacity ?? 1.0;
        node.OpacityMask     = MapBrushDual(dto.OpacityMaskElement, dto.OpacityMaskAttribute, ctx);
        node.Name            = dto.Name;
        node.NavigateUri     = dto.NavigateUri;
        node.UseAliasedEdgeMode = dto.UseAliasedEdgeMode ?? false;
        node.AutomationName  = dto.AutomationName;
        node.AutomationHelpText = dto.AutomationHelpText;
    }

    private static XpsCanvasNode MapCanvas(XpsCanvasDto dto, MappingContext ctx)
    {
        var resources = MapResourceDictionary(dto.Resources, ctx);
        ctx.PushScope(resources);

        var node = new XpsCanvasNode
        {
            SnapsToDevicePixels = dto.SnapsToDevicePixels ?? false,
            Uid       = dto.Uid,
            Resources = resources,
        };
        ApplyVisualNodeBase(dto, node, ctx);

        foreach (var child in dto.Children)
        {
            var childNode = MapVisualNode(child, ctx);
            if (childNode is not null) node.Children.Add(childNode);
        }

        ctx.PopScope(resources);
        return node;
    }

    private static XpsPathNode MapPath(XpsPathDto dto, MappingContext ctx)
    {
        var node = new XpsPathNode
        {
            Data             = MapPathGeometryDual(dto.DataElement, dto.DataAttribute, ctx),
            Fill             = MapBrushDual(dto.FillElement, dto.FillAttribute, ctx),
            Stroke           = MapBrushDual(dto.StrokeElement, dto.StrokeAttribute, ctx),
            StrokeThickness  = dto.StrokeThickness ?? 1.0,
            StrokeDashOffset = dto.StrokeDashOffset ?? 0.0,
            StrokeMiterLimit = dto.StrokeMiterLimit ?? 10.0,
            SnapsToDevicePixels = dto.SnapsToDevicePixels ?? false,
        };

        if (!string.IsNullOrEmpty(dto.StrokeDashArray))
        {
            var dashes = XpsPrimitiveParser.ParseDoubles(dto.StrokeDashArray, out int malformedDashes);
            if (malformedDashes > 0)
                ctx.AddWarning("STROKEDASHARRAY_INVALID",
                    $"Path/@StrokeDashArray '{dto.StrokeDashArray}': {malformedDashes} value(s) are not numbers and were left out");
            node.StrokeDashArray = dashes.Count > 0 ? dashes : null;
        }

        node.StrokeDashCap      = ParseEnum<XpsDashCap>(dto.StrokeDashCap, XpsDashCap.Flat, "StrokeDashCap", ctx);
        node.StrokeStartLineCap = ParseEnum<XpsLineCap>(dto.StrokeStartLineCap, XpsLineCap.Flat, "StrokeStartLineCap", ctx);
        node.StrokeEndLineCap   = ParseEnum<XpsLineCap>(dto.StrokeEndLineCap, XpsLineCap.Flat, "StrokeEndLineCap", ctx);
        node.StrokeLineJoin     = ParseEnum<XpsLineJoin>(dto.StrokeLineJoin, XpsLineJoin.Miter, "StrokeLineJoin", ctx);

        ApplyVisualNodeBase(dto, node, ctx);
        return node;
    }

    private static XpsGlyphsNode MapGlyphs(XpsGlyphsDto dto, MappingContext ctx)
    {
        if (dto.FontUri is null)
            ctx.AddWarning("GLYPHS_MISSING_FONTURI", "Glyphs/@FontUri is required but missing");
        if (dto.FontRenderingEmSize is null)
            ctx.AddWarning("GLYPHS_MISSING_EMSIZEX", "Glyphs/@FontRenderingEmSize is required but missing");
        if (dto.OriginX is null)
            ctx.AddWarning("GLYPHS_MISSING_ORIGINX", "Glyphs/@OriginX is required but missing");
        if (dto.OriginY is null)
            ctx.AddWarning("GLYPHS_MISSING_ORIGINY", "Glyphs/@OriginY is required but missing");

        var node = new XpsGlyphsNode
        {
            FontUri             = dto.FontUri ?? string.Empty,
            FontRenderingEmSize = dto.FontRenderingEmSize ?? 0,
            OriginX             = dto.OriginX ?? 0,
            OriginY             = dto.OriginY ?? 0,
            UnicodeString       = StripBraceEscape(dto.UnicodeString),
            Indices             = dto.Indices,
            Fill                = MapBrushDual(dto.FillElement, dto.FillAttribute, ctx),
            StyleSimulations    = ParseEnum<XpsStyleSimulations>(dto.StyleSimulations, XpsStyleSimulations.None, "StyleSimulations", ctx),
            BidiLevel           = dto.BidiLevel ?? 0,
            IsSideways          = dto.IsSideways ?? false,
            Language            = dto.Language,
        };
        ApplyVisualNodeBase(dto, node, ctx);
        return node;
    }

    // ── Geometry ──────────────────────────────────────────────────────────────

    private static XpsPathGeometry? MapPathGeometryDual(
        XpsPathGeometryDto? element, string? attribute, MappingContext ctx)
    {
        if (element is not null)
            return MapPathGeometryFromDto(element, ctx);

        if (attribute is null) return null;

        if (XpsPrimitiveParser.TryParseResourceReference(attribute, out string key))
        {
            if (ctx.TryResolve<XpsPathGeometry>(key, out XpsPathGeometry? resolved))
                return resolved;
            ctx.AddWarning("UNRESOLVED_GEOMETRY_REF",
                $"Unresolved geometry resource reference: '{{{key}}}'");
            return null;
        }

        return XpsAbbreviatedGeometryParser.Parse(attribute, ctx);
    }

    private static XpsPathGeometry MapPathGeometryFromDto(XpsPathGeometryDto dto, MappingContext ctx)
    {
        var geom = new XpsPathGeometry
        {
            FillRule  = ParseEnum<XpsFillRule>(dto.FillRule, XpsFillRule.EvenOdd, "FillRule", ctx),
            Transform = MapTransformDual(dto.TransformElement, dto.TransformAttribute, ctx),
        };

        if (dto.Figures.Count > 0)
        {
            // Structured property-element form.
            foreach (var figDto in dto.Figures)
                geom.Figures.Add(MapPathFigure(figDto, ctx));
        }
        else if (!string.IsNullOrEmpty(dto.FiguresAttribute))
        {
            // Abbreviated path string form (figures only — FillRule already applied above).
            var parsed = XpsAbbreviatedGeometryParser.Parse(dto.FiguresAttribute!, ctx); // not empty: checked above (netstandard2.0 has no null annotation on IsNullOrEmpty)
            foreach (var fig in parsed.Figures)
                geom.Figures.Add(fig);
            // The abbreviated parser may produce its own FillRule from F0/F1; respect it.
            if (dto.FillRule is null)
                geom.FillRule = parsed.FillRule;
        }

        return geom;
    }

    private static XpsPathFigure MapPathFigure(XpsPathFigureDto dto, MappingContext ctx)
    {
        if (dto.StartPoint is null)
            ctx.AddWarning("PATHFIGURE_MISSING_STARTPOINT", "PathFigure/@StartPoint is required but missing");

        var figure = new XpsPathFigure
        {
            IsClosed = dto.IsClosed ?? false,
            IsFilled = dto.IsFilled ?? true,
        };

        if (XpsPrimitiveParser.TryParsePoint(dto.StartPoint, out XpsPoint sp))
            figure.StartPoint = sp;
        else if (dto.StartPoint is not null)
            ctx.AddWarning("PATHFIGURE_INVALID_STARTPOINT",
                $"Cannot parse PathFigure/@StartPoint '{dto.StartPoint}'");

        foreach (var segDto in dto.Segments)
        {
            var seg = MapPathSegment(segDto, ctx);
            if (seg is not null) figure.Segments.Add(seg);
        }
        return figure;
    }

    private static XpsPathSegment? MapPathSegment(XpsPathSegmentDto dto, MappingContext ctx) =>
        dto switch
        {
            XpsPolyLineSegmentDto ls           => MapPolyLineSegment(ls, ctx),
            XpsPolyBezierSegmentDto bs         => MapPolyBezierSegment(bs, ctx),
            XpsPolyQuadraticBezierSegmentDto qs => MapPolyQuadraticBezierSegment(qs, ctx),
            XpsArcSegmentDto arc               => MapArcSegment(arc, ctx),
            _ => null,
        };

    private static XpsPolyLineSegment MapPolyLineSegment(XpsPolyLineSegmentDto dto, MappingContext ctx)
    {
        var points = XpsPrimitiveParser.ParsePoints(dto.Points, out int malformed);
        WarnMalformedPoints("PolyLineSegment", dto.Points, malformed, ctx);
        if (points.Count == 0)
            ctx.AddWarning("POLYLINESEGMENT_NO_POINTS", "PolyLineSegment has no parseable points");
        return new XpsPolyLineSegment { Points = points, IsStroked = dto.IsStroked ?? true };
    }

    private static XpsPolyBezierSegment MapPolyBezierSegment(XpsPolyBezierSegmentDto dto, MappingContext ctx)
    {
        var points = XpsPrimitiveParser.ParsePoints(dto.Points, out int malformed);
        WarnMalformedPoints("PolyBezierSegment", dto.Points, malformed, ctx);
        if (points.Count % 3 != 0)
        {
            ctx.AddError("POLYBEZIERSEGMENT_INVALID_POINT_COUNT",
                $"PolyBezierSegment requires a multiple of 3 points; got {points.Count}");
            int keep = (points.Count / 3) * 3;
            points = new List<XpsPoint>(points).GetRange(0, keep);
        }
        return new XpsPolyBezierSegment { Points = points, IsStroked = dto.IsStroked ?? true };
    }

    private static XpsPolyQuadraticBezierSegment MapPolyQuadraticBezierSegment(
        XpsPolyQuadraticBezierSegmentDto dto, MappingContext ctx)
    {
        var points = XpsPrimitiveParser.ParsePoints(dto.Points, out int malformed);
        WarnMalformedPoints("PolyQuadraticBezierSegment", dto.Points, malformed, ctx);
        if (points.Count % 2 != 0)
        {
            ctx.AddError("POLYQUADRATICSEGMENT_INVALID_POINT_COUNT",
                $"PolyQuadraticBezierSegment requires a multiple of 2 points; got {points.Count}");
            int keep = (points.Count / 2) * 2;
            points = new List<XpsPoint>(points).GetRange(0, keep);
        }
        return new XpsPolyQuadraticBezierSegment { Points = points, IsStroked = dto.IsStroked ?? true };
    }

    private static XpsArcSegment? MapArcSegment(XpsArcSegmentDto dto, MappingContext ctx)
    {
        if (dto.Point is null)
        { ctx.AddWarning("ARCSEGMENT_MISSING_POINT", "ArcSegment/@Point is required but missing"); }
        if (dto.Size is null)
        { ctx.AddWarning("ARCSEGMENT_MISSING_SIZE", "ArcSegment/@Size is required but missing"); }
        if (dto.SweepDirection is null)
        { ctx.AddWarning("ARCSEGMENT_MISSING_SWEEP", "ArcSegment/@SweepDirection is required but missing"); }
        if (dto.IsLargeArc is null)
        { ctx.AddWarning("ARCSEGMENT_MISSING_LARGEARC", "ArcSegment/@IsLargeArc is required but missing"); }

        if (!XpsPrimitiveParser.TryParsePoint(dto.Point, out XpsPoint point))
        {
            ctx.AddError("ARCSEGMENT_INVALID_POINT", $"Cannot parse ArcSegment/@Point '{dto.Point}'");
            return null;
        }
        if (!XpsPrimitiveParser.TryParseSize(dto.Size, out XpsSize size))
        {
            ctx.AddError("ARCSEGMENT_INVALID_SIZE", $"Cannot parse ArcSegment/@Size '{dto.Size}'");
            return null;
        }

        return new XpsArcSegment
        {
            Point          = point,
            Size           = size,
            RotationAngle  = dto.RotationAngle ?? 0,
            IsLargeArc     = dto.IsLargeArc ?? false,
            SweepDirection = ParseEnum<XpsSweepDirection>(dto.SweepDirection,
                XpsSweepDirection.Clockwise, "SweepDirection", ctx),
            IsStroked      = dto.IsStroked ?? true,
        };
    }

    // ── Transforms ────────────────────────────────────────────────────────────

    private static XpsMatrixTransform? MapTransformDual(
        XpsMatrixTransformDto? element, string? attribute, MappingContext ctx)
    {
        if (element is not null)
            return MapMatrixTransformFromDto(element, ctx);

        if (attribute is null) return null;

        if (XpsPrimitiveParser.TryParseResourceReference(attribute, out string key))
        {
            if (ctx.TryResolve<XpsMatrixTransform>(key, out XpsMatrixTransform? resolved))
                return resolved;
            ctx.AddWarning("UNRESOLVED_TRANSFORM_REF",
                $"Unresolved transform resource reference: '{{{key}}}'");
            return null;
        }

        if (XpsPrimitiveParser.TryParseMatrix(attribute, out XpsMatrix matrix))
            return new XpsMatrixTransform { Matrix = matrix };

        ctx.AddWarning("INVALID_TRANSFORM_ATTR",
            $"Cannot parse transform attribute value: '{attribute}'");
        return null;
    }

    private static XpsMatrixTransform? MapMatrixTransformFromDto(XpsMatrixTransformDto dto, MappingContext ctx)
    {
        if (!XpsPrimitiveParser.TryParseMatrix(dto.Matrix, out XpsMatrix matrix))
        {
            ctx.AddWarning("INVALID_MATRIXTRANSFORM",
                $"Cannot parse MatrixTransform/@Matrix '{dto.Matrix}'");
            return null;
        }
        return new XpsMatrixTransform { Matrix = matrix };
    }

    // ── Brushes ───────────────────────────────────────────────────────────────

    private static XpsBrush? MapBrushDual(XpsBrushDto? element, string? attribute, MappingContext ctx)
    {
        if (element is not null)
            return MapBrushFromDto(element, ctx);

        if (attribute is null) return null;

        if (XpsPrimitiveParser.TryParseResourceReference(attribute, out string key))
        {
            if (ctx.TryResolve<XpsBrush>(key, out XpsBrush? resolved))
                return resolved;
            ctx.AddWarning("UNRESOLVED_BRUSH_REF",
                $"Unresolved brush resource reference: '{{{key}}}'");
            return null;
        }

        // Shorthand: an inline color string produces a SolidColorBrush.
        if (XpsPrimitiveParser.TryParseColor(attribute, out XpsColor color))
            return new XpsSolidColorBrush { Color = color };

        ctx.AddWarning("INVALID_BRUSH_ATTR",
            $"Cannot parse brush attribute value: '{attribute}'");
        return null;
    }

    private static XpsBrush? MapBrushFromDto(XpsBrushDto dto, MappingContext ctx) =>
        dto switch
        {
            XpsSolidColorBrushDto solid      => MapSolidColorBrush(solid, ctx),
            XpsLinearGradientBrushDto linear => MapLinearGradientBrush(linear, ctx),
            XpsRadialGradientBrushDto radial => MapRadialGradientBrush(radial, ctx),
            XpsImageBrushDto image           => MapImageBrush(image, ctx),
            XpsVisualBrushDto visual         => MapVisualBrush(visual, ctx),
            _ => LogUnknownBrushDto(dto, ctx),
        };

    private static XpsBrush? LogUnknownBrushDto(XpsBrushDto dto, MappingContext ctx)
    {
        ctx.AddWarning("UNKNOWN_BRUSH_DTO",
            $"Unsupported brush DTO type '{dto.GetType().Name}'; skipped");
        return null;
    }

    private static XpsSolidColorBrush MapSolidColorBrush(XpsSolidColorBrushDto dto, MappingContext ctx)
    {
        if (!XpsPrimitiveParser.TryParseColor(dto.Color, out XpsColor color))
        {
            ctx.AddWarning("SOLIDCOLOR_INVALID_COLOR",
                $"Invalid SolidColorBrush/@Color '{dto.Color}'; using black");
            color = XpsColor.Black;
        }
        return new XpsSolidColorBrush
        {
            Color   = color,
            Opacity = dto.Opacity ?? 1.0,
        };
    }

    private static XpsLinearGradientBrush MapLinearGradientBrush(
        XpsLinearGradientBrushDto dto, MappingContext ctx)
    {
        var brush = new XpsLinearGradientBrush { Opacity = dto.Opacity ?? 1.0 };
        ApplyGradientBrushShared(dto.SpreadMethod, dto.MappingMode, dto.ColorInterpolationMode,
            dto.TransformElement, dto.TransformAttribute, dto.GradientStops, brush, ctx);

        if (XpsPrimitiveParser.TryParsePoint(dto.StartPoint, out XpsPoint sp))
            brush.StartPoint = sp;
        else if (dto.StartPoint is not null)
            ctx.AddWarning("LGBRUSH_INVALID_STARTPOINT",
                $"Cannot parse LinearGradientBrush/@StartPoint '{dto.StartPoint}'");

        if (XpsPrimitiveParser.TryParsePoint(dto.EndPoint, out XpsPoint ep))
            brush.EndPoint = ep;
        else if (dto.EndPoint is not null)
            ctx.AddWarning("LGBRUSH_INVALID_ENDPOINT",
                $"Cannot parse LinearGradientBrush/@EndPoint '{dto.EndPoint}'");

        return brush;
    }

    private static XpsRadialGradientBrush MapRadialGradientBrush(
        XpsRadialGradientBrushDto dto, MappingContext ctx)
    {
        var brush = new XpsRadialGradientBrush { Opacity = dto.Opacity ?? 1.0 };
        ApplyGradientBrushShared(dto.SpreadMethod, dto.MappingMode, dto.ColorInterpolationMode,
            dto.TransformElement, dto.TransformAttribute, dto.GradientStops, brush, ctx);

        if (dto.RadiusX is not null) brush.RadiusX = dto.RadiusX.Value;
        if (dto.RadiusY is not null) brush.RadiusY = dto.RadiusY.Value;

        if (XpsPrimitiveParser.TryParsePoint(dto.Center, out XpsPoint center))
            brush.Center = center;
        else if (dto.Center is not null)
            ctx.AddWarning("RGBRUSH_INVALID_CENTER",
                $"Cannot parse RadialGradientBrush/@Center '{dto.Center}'");

        if (XpsPrimitiveParser.TryParsePoint(dto.GradientOrigin, out XpsPoint origin))
            brush.GradientOrigin = origin;
        else if (dto.GradientOrigin is not null)
            ctx.AddWarning("RGBRUSH_INVALID_ORIGIN",
                $"Cannot parse RadialGradientBrush/@GradientOrigin '{dto.GradientOrigin}'");

        return brush;
    }

    private static void ApplyGradientBrushShared(
        string? spreadMethod, string? mappingMode, string? colorInterpolationMode,
        XpsMatrixTransformDto? transformElement, string? transformAttribute,
        IList<XpsGradientStopDto> stopDtos,
        XpsGradientBrush brush, MappingContext ctx)
    {
        brush.SpreadMethod          = ParseEnum<XpsSpreadMethod>(spreadMethod, XpsSpreadMethod.Pad, "SpreadMethod", ctx);
        if (mappingMode is null)
            ctx.AddWarning("GRADIENTBRUSH_MISSING_MAPPINGMODE", "GradientBrush/@MappingMode is required but missing");
        brush.MappingMode           = ParseEnum<XpsBrushMappingMode>(mappingMode, XpsBrushMappingMode.Absolute, "MappingMode", ctx);
        brush.ColorInterpolationMode = ParseEnum<XpsColorInterpolationMode>(colorInterpolationMode,
            XpsColorInterpolationMode.SRgbLinearInterpolation, "ColorInterpolationMode", ctx);
        brush.Transform = MapTransformDual(transformElement, transformAttribute, ctx);

        foreach (var stopDto in stopDtos)
            brush.GradientStops.Add(MapGradientStop(stopDto, ctx));
    }

    private static XpsGradientStop MapGradientStop(XpsGradientStopDto dto, MappingContext ctx)
    {
        if (!XpsPrimitiveParser.TryParseColor(dto.Color, out XpsColor color))
        {
            ctx.AddWarning("GRADIENTSTOP_INVALID_COLOR",
                $"Invalid GradientStop/@Color '{dto.Color}'; using black");
            color = XpsColor.Black;
        }
        if (dto.Offset is null)
            ctx.AddWarning("GRADIENTSTOP_MISSING_OFFSET", "GradientStop/@Offset is required but missing");
        return new XpsGradientStop { Color = color, Offset = dto.Offset ?? 0 };
    }

    private static XpsImageBrush MapImageBrush(XpsImageBrushDto dto, MappingContext ctx)
    {
        if (dto.ImageSource is null)
            ctx.AddWarning("IMAGEBRUSH_MISSING_SOURCE", "ImageBrush/@ImageSource is required but missing");
        if (dto.Viewport is null)
            ctx.AddWarning("IMAGEBRUSH_MISSING_VIEWPORT", "ImageBrush/@Viewport is required but missing");
        if (dto.Viewbox is null)
            ctx.AddWarning("IMAGEBRUSH_MISSING_VIEWBOX", "ImageBrush/@Viewbox is required but missing");
        if (dto.ViewportUnits is null)
            ctx.AddWarning("IMAGEBRUSH_MISSING_VIEWPORTUNITS", "ImageBrush/@ViewportUnits is required but missing");
        if (dto.ViewboxUnits is null)
            ctx.AddWarning("IMAGEBRUSH_MISSING_VIEWBOXUNITS", "ImageBrush/@ViewboxUnits is required but missing");

        var brush = new XpsImageBrush
        {
            ImageSource  = dto.ImageSource ?? string.Empty,
            ViewportUnits = ParseEnum<XpsBrushMappingMode>(dto.ViewportUnits,
                XpsBrushMappingMode.Absolute, "ViewportUnits", ctx),
            ViewboxUnits = ParseEnum<XpsViewboxUnits>(dto.ViewboxUnits,
                XpsViewboxUnits.Absolute, "ViewboxUnits", ctx),
            TileMode  = ParseEnum<XpsTileMode>(dto.TileMode, XpsTileMode.None, "TileMode", ctx),
            Opacity   = dto.Opacity ?? 1.0,
            Transform = MapTransformDual(dto.TransformElement, dto.TransformAttribute, ctx),
        };

        if (XpsPrimitiveParser.TryParseRect(dto.Viewport, out XpsRect viewport))
            brush.Viewport = viewport;
        else if (dto.Viewport is not null)
            ctx.AddWarning("IMAGEBRUSH_INVALID_VIEWPORT",
                $"Cannot parse ImageBrush/@Viewport '{dto.Viewport}'");

        if (XpsPrimitiveParser.TryParseRect(dto.Viewbox, out XpsRect viewbox))
            brush.Viewbox = viewbox;
        else if (dto.Viewbox is not null)
            ctx.AddWarning("IMAGEBRUSH_INVALID_VIEWBOX",
                $"Cannot parse ImageBrush/@Viewbox '{dto.Viewbox}'");

        return brush;
    }

    private static XpsVisualBrush MapVisualBrush(XpsVisualBrushDto dto, MappingContext ctx)
    {
        if (dto.Viewport is null)
            ctx.AddWarning("VISUALBRUSH_MISSING_VIEWPORT", "VisualBrush/@Viewport is required but missing");
        if (dto.Viewbox is null)
            ctx.AddWarning("VISUALBRUSH_MISSING_VIEWBOX", "VisualBrush/@Viewbox is required but missing");
        if (dto.ViewportUnits is null)
            ctx.AddWarning("VISUALBRUSH_MISSING_VIEWPORTUNITS", "VisualBrush/@ViewportUnits is required but missing");
        if (dto.ViewboxUnits is null)
            ctx.AddWarning("VISUALBRUSH_MISSING_VIEWBOXUNITS", "VisualBrush/@ViewboxUnits is required but missing");

        var brush = new XpsVisualBrush
        {
            ViewportUnits = ParseEnum<XpsBrushMappingMode>(dto.ViewportUnits,
                XpsBrushMappingMode.Absolute, "ViewportUnits", ctx),
            ViewboxUnits = ParseEnum<XpsViewboxUnits>(dto.ViewboxUnits,
                XpsViewboxUnits.Absolute, "ViewboxUnits", ctx),
            TileMode  = ParseEnum<XpsTileMode>(dto.TileMode, XpsTileMode.None, "TileMode", ctx),
            Opacity   = dto.Opacity ?? 1.0,
            Transform = MapTransformDual(dto.TransformElement, dto.TransformAttribute, ctx),
        };

        if (XpsPrimitiveParser.TryParseRect(dto.Viewport, out XpsRect viewport))
            brush.Viewport = viewport;
        else if (dto.Viewport is not null)
            ctx.AddWarning("VISUALBRUSH_INVALID_VIEWPORT",
                $"Cannot parse VisualBrush/@Viewport '{dto.Viewport}'");

        if (XpsPrimitiveParser.TryParseRect(dto.Viewbox, out XpsRect viewbox))
            brush.Viewbox = viewbox;
        else if (dto.Viewbox is not null)
            ctx.AddWarning("VISUALBRUSH_INVALID_VIEWBOX",
                $"Cannot parse VisualBrush/@Viewbox '{dto.Viewbox}'");

        // Visual source: element form takes priority over attribute form.
        if (dto.VisualElement is not null)
        {
            brush.Visual = MapVisualNode(dto.VisualElement, ctx);
        }
        else if (dto.VisualAttribute is not null)
        {
            if (XpsPrimitiveParser.TryParseResourceReference(dto.VisualAttribute, out string key))
            {
                if (ctx.TryResolve<XpsVisualNode>(key, out XpsVisualNode? resolvedVisual))
                    brush.Visual = resolvedVisual;
                else
                    ctx.AddWarning("UNRESOLVED_VISUAL_REF",
                        $"Unresolved VisualBrush/@Visual resource reference: '{{{key}}}'");
            }
            else
            {
                ctx.AddWarning("VISUALBRUSH_INVALID_VISUAL_ATTR",
                    $"Cannot parse VisualBrush/@Visual attribute: '{dto.VisualAttribute}'");
            }
        }

        return brush;
    }

    // ── Resource dictionary ───────────────────────────────────────────────────

    private static XpsResourceDictionary? MapResourceDictionary(
        XpsResourceDictionaryDto? dto, MappingContext ctx)
    {
        if (dto is null) return null;

        var dict = new XpsResourceDictionary { Source = dto.Source };

        // the dictionary is in scope while its entries are mapped, in document order: an entry may refer to an earlier entry
        ctx.PushScope(dict);
        try
        {
            MapDictionaryEntries(dto.Entries, dict.Entries, ctx);
            MapDictionaryEntries(dto.RemoteEntries, dict.RemoteEntries, ctx);
        }
        finally
        {
            ctx.PopScope(dict);
        }

        return dict;
    }

    private static void MapDictionaryEntries(
        IDictionary<string, object> source, IDictionary<string, object> target, MappingContext ctx)
    {
        foreach (KeyValuePair<string, object> pair in source)
        {
            string key = pair.Key;
            object value = pair.Value;
            object? mapped = value switch
            {
                XpsBrushDto brushDto           => MapBrushFromDto(brushDto, ctx),
                XpsMatrixTransformDto xformDto => MapMatrixTransformFromDto(xformDto, ctx),
                XpsPathGeometryDto geomDto     => MapPathGeometryFromDto(geomDto, ctx),
                XpsVisualNodeDto nodeDto       => MapVisualNode(nodeDto, ctx),
                _ => null,
            };

            if (mapped is not null)
                target[key] = mapped;
            else
                ctx.AddWarning("RESOURCE_MAP_UNKNOWN",
                    $"Resource '{key}' has unrecognized or null DTO type '{value?.GetType().Name}'; skipped");
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static void WarnMalformedPoints(string element, string? text, int malformed, MappingContext ctx)
    {
        if (malformed > 0)
            ctx.AddWarning(element.ToUpperInvariant() + "_INVALID_POINT",
                $"{element}/@Points '{text}': {malformed} token(s) are not an x,y point and were left out");
    }

    // The standard [M5.7]: a UnicodeString that starts with '{' is written with a leading "{}" (otherwise it is a markup
    // extension); a consumer ignores the prefix.
    private static string? StripBraceEscape(string? value) =>
        value is not null && value.StartsWith("{}", StringComparison.Ordinal) ? value.Substring(2) : value;

    // ── Enum parsing helper ───────────────────────────────────────────────────

    private static T ParseEnum<T>(string? value, T defaultValue, string context, MappingContext ctx)
        where T : struct, Enum
    {
        if (value is null) return defaultValue;

        // the name of a member, exactly: not a number, not a list of names, not another case
        if (Enum.TryParse<T>(value, ignoreCase: false, out T result)
            && Enum.IsDefined(typeof(T), result)
            && string.Equals(result.ToString(), value, StringComparison.Ordinal))
            return result;
        ctx.AddWarning($"INVALID_ENUM_{typeof(T).Name.ToUpperInvariant()}",
            $"Unknown {context} value '{value}'; using default '{defaultValue}'");
        return defaultValue;
    }
}
