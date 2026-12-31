using System;
using System.Collections.Generic;
using System.Threading;
using DRIT.Drawing;
using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Pens;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Serialization;
using DrawingGraphics = DRIT.Drawing.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// Walks the visual tree of one page and draws it on a <see cref="DrawingGraphics"/>. Every canvas does a save, multiplies its transform into the graphics
/// transform, intersects its clip and restores afterwards, so no state leaks from one element to the next. What the renderer cannot draw yet is reported to
/// the diagnostics and skipped, never drawn wrongly without a word.
/// </summary>
internal sealed partial class DrawingVisitor
{
    private readonly DrawingGraphics _graphics;
    private readonly RenderResources _res;
    private readonly int _pageIndex;
    private readonly XpsRenderDiagnostics? _diagnostics;
    private readonly CancellationToken _cancellation;
    private readonly LayerBudget _budget;
    private readonly HashSet<XpsVisualNode> _activeVisuals;
    private int _visualDepth;
    private VectorOutput? _vector;
    private readonly Dictionary<XpsVisualNode, Box?> _boxes = new();

    internal DrawingVisitor(DrawingGraphics graphics, RenderResources resources, int pageIndex, XpsRenderDiagnostics? diagnostics, CancellationToken cancellation)
        : this(graphics, resources, pageIndex, diagnostics, cancellation, new LayerBudget(), new HashSet<XpsVisualNode>(), 0)
    {
    }

    internal DrawingVisitor(
        DrawingGraphics graphics, RenderResources resources, int pageIndex, XpsRenderDiagnostics? diagnostics, CancellationToken cancellation, LayerBudget budget)
        : this(graphics, resources, pageIndex, diagnostics, cancellation, budget, new HashSet<XpsVisualNode>(), 0)
    {
    }

    // a visitor for the tile of a visual brush: it shares the layer budget and the visuals that are being drawn with the visitor that needs the tile
    private DrawingVisitor(
        DrawingGraphics graphics, RenderResources resources, int pageIndex, XpsRenderDiagnostics? diagnostics, CancellationToken cancellation,
        LayerBudget budget, HashSet<XpsVisualNode> activeVisuals, int visualDepth)
    {
        _graphics = graphics;
        _res = resources;
        _pageIndex = pageIndex;
        _diagnostics = diagnostics;
        _cancellation = cancellation;
        _budget = budget;
        _activeVisuals = activeVisuals;
        _visualDepth = visualDepth;
    }

    /// <summary>Draws the children of the page; <paramref name="total"/> is the transform that the graphics already has (page units to device).</summary>
    internal void DrawPage(XpsFixedPageVisualTree tree, Affine total)
    {
        foreach (var child in tree.Children)
        {
            Draw(child, total, 1.0);
        }
    }

    /// <summary>Tells the visitor that its graphics records a vector image that will be written as <paramref name="output"/> (what cannot be expressed is then replayed or bitmapped, and reported).</summary>
    internal void UseVector(VectorOutput output) => _vector = output;

    private void Note(string code, string key, string message) => _diagnostics?.Add(code, _pageIndex, key, message);

    private void Draw(XpsVisualNode node, Affine parent, double opacity)
    {
        _cancellation.ThrowIfCancellationRequested();
        using var depth = NestingGuard.Enter();

        var hasTransform = node.RenderTransform is { } t && !t.Matrix.IsIdentity;
        var local = hasTransform ? Affine.From(node.RenderTransform!.Matrix) : Affine.Identity;
        var total = hasTransform ? Affine.Compose(local, parent) : parent;
        if (!total.IsUsable)
        {
            Note(XpsRenderDiagnosticCodes.ElementSkipped, "transform", "An element has a transform that cannot be inverted or has values that are not usable: it was not drawn.");
            return;
        }

        // the opacity of the element and of a solid opacity mask (its alpha) are one number; any other mask needs a layer
        var layerOpacity = Clamp01(node.Opacity);
        var mask = node.OpacityMask;
        if (mask is XpsSolidColorBrush solidMask)
        {
            if (ColorConverter.TryConvert(solidMask.Color, Clamp01(solidMask.Opacity), _res.Profiles, _res.Page, out var maskColor, out var approximated))
            {
                layerOpacity *= maskColor.A / 255.0;
                if (approximated)
                {
                    Note(XpsRenderDiagnosticCodes.ColorApproximated, "context", ContextColorMessage);
                }
            }
            else
            {
                Note(XpsRenderDiagnosticCodes.OpacityMaskNotDrawn, "mask", "An opacity mask has a colour that cannot be converted: the mask was ignored and the element is drawn as if it had none.");
            }

            mask = null;
        }

        if (opacity * layerOpacity <= 0)
        {
            return; // fully transparent
        }

        var state = _graphics.Save();
        var layer = default(LayerScope);
        try
        {
            if (hasTransform)
            {
                using var matrix = local.ToMatrix();
                _graphics.MultiplyTransform(matrix, MatrixOrder.Prepend);
            }

            if (node.Clip is { } clip)
            {
                // The clip is in the coordinate space of the element. The clip region of the drawing library is in world coordinates (as in GDI+),
                // so the path is handed over as it is and the transform of the graphics, which is the one of the element, applies to it.
                var report = new GeometryBuilder.Report();
                using var path = GeometryBuilder.BuildFill(clip, report);
                if (report.SkippedFigure)
                {
                    Note(XpsRenderDiagnosticCodes.ElementSkipped, "geometry", "A figure of a clip has coordinates that are not usable and was left out.");
                }

                if (path.PointCount == 0)
                {
                    return; // an empty clip shows nothing
                }

                _graphics.SetClip(path, CombineMode.Intersect);
            }

            if (node.UseAliasedEdgeMode)
            {
                _graphics.SmoothingMode = SmoothingMode.None; // for the element and what is below it; Restore brings the mode back
                if (_vector is { IsSvg: false })
                {
                    // SVG has shape-rendering="crispEdges"; a metafile is drawn by the player, which decides whether its edges are smooth (GDI draws polygons aliased, GDI+ anti-aliases)
                    Note(XpsRenderDiagnosticCodes.EdgeModeIgnored, "edgemode", "An element asked for aliased edges, which EMF and WMF cannot express: the program that plays the file decides whether the edges are smooth.");
                }
            }

            // The opacity applies to the element as one object: a layer, where folding it into the colours would not give the same (several parts that overlap).
            var inherited = opacity;
            if (mask is not null || (layerOpacity < 1.0 && !IsSingleObject(node)))
            {
                switch (OpenLayer(node, total, layerOpacity, mask, out layer))
                {
                    case LayerOutcome.Invisible:
                        return;
                    case LayerOutcome.Unavailable:
                        inherited *= layerOpacity;
                        break;
                }
            }
            else
            {
                inherited *= layerOpacity;
            }

            switch (node)
            {
                case XpsCanvasNode canvas:
                    foreach (var child in canvas.Children)
                    {
                        Draw(child, total, inherited);
                    }

                    break;

                case XpsPathNode path:
                    DrawPath(path, total, inherited);
                    break;

                case XpsGlyphsNode glyphs:
                    DrawGlyphs(glyphs, total, inherited);
                    break;
            }
        }
        finally
        {
            layer.Dispose(); // before the state is restored: the layer ends in the state it began in
            _graphics.Restore(state);
        }
    }

    private void DrawGlyphs(XpsGlyphsNode node, Affine total, double opacity)
    {
        if (!_res.TextEnabled)
        {
            Note(XpsRenderDiagnosticCodes.GlyphsNotDrawn, "glyphs", "A glyph run was not drawn: text rendering is switched off (RenderText).");
            return;
        }

        var patternFill = IsPattern(node.Fill) ? node.Fill : null;
        var color = patternFill is null ? Resolve(node.Fill, opacity) : Color.Black;
        if (color is not Color fill)
        {
            return;
        }

        var em = node.FontRenderingEmSize;
        if (double.IsNaN(em) || double.IsInfinity(em) || em <= 0)
        {
            return; // a run with no size shows nothing
        }

        if (em > Affine.Limit)
        {
            Note(XpsRenderDiagnosticCodes.ElementSkipped, "glyphs", "A glyph run has a font size that is not usable and was not drawn.");
            return;
        }

        if (string.IsNullOrEmpty(node.FontUri))
        {
            Note(XpsRenderDiagnosticCodes.FontUnavailable, "font", "A glyph run has no font reference and was not drawn.");
            return;
        }

        var font = _res.Fonts.Get(node.FontUri, _res.Page);
        if (font.Problem is not null)
        {
            Note(XpsRenderDiagnosticCodes.FontUnavailable, node.FontUri, font.Problem + " The runs that use it were not drawn.");
            return;
        }

        var layout = GlyphRunLayout.Layout(node, font, em);
        if (layout.OutOfRange > 0)
        {
            Note(XpsRenderDiagnosticCodes.GlyphMissing, "range", "A glyph run names glyph ids that the font does not have: those glyphs were left out.");
        }

        if (layout.Unmapped > 0)
        {
            Note(XpsRenderDiagnosticCodes.GlyphMissing, "unmapped", "A glyph run has characters that the font has no glyph for: the \"not defined\" glyph was drawn for them.");
        }

        if (layout.IndicesHadErrors)
        {
            Note(XpsRenderDiagnosticCodes.TextApproximated, "indices", "The Indices of a glyph run have errors: the entries that could be read were used.");
        }

        if (layout.Truncated)
        {
            Note(XpsRenderDiagnosticCodes.TextApproximated, "truncated", "A glyph run has more than " + GlyphRunLayout.MaxGlyphs + " glyphs: the rest was not drawn.");
        }

        var bold = (node.StyleSimulations & XpsStyleSimulations.BoldSimulation) != 0;
        if (bold && fill.A < 255)
        {
            Note(XpsRenderDiagnosticCodes.TextApproximated, "bold", "Bold simulation with a translucent fill: the widened outline overlaps the fill, so the edges are darker than they should be.");
        }

        _cancellation.ThrowIfCancellationRequested();
        using var path = GlyphRunDrawer.BuildPath(node, font, em, layout, out var skipped);
        if (skipped)
        {
            Note(XpsRenderDiagnosticCodes.ElementSkipped, "glyphs", "A glyph run has coordinates that are not usable and was not drawn.");
            return;
        }

        if (path is null)
        {
            return;
        }

        if (patternFill is not null)
        {
            var bounds = path.GetBounds(_graphics.Transform);
            var grow = (float)(GlyphRunDrawer.BoldGrowth * em * total.Scale * 2 + 2);
            bounds.Inflate(grow, grow);
            PaintPattern(patternFill, opacity, total, bounds, (g, c) => GlyphRunDrawer.Fill(g, path, c, bold, em), () => path.Clone(), (g, b) => GlyphRunDrawer.Fill(g, path, b, bold, em));
            return;
        }

        if (_vector is { TextAsText: true } && !bold)
        {
            var why = GlyphRunText.TryDraw(_graphics, node, font, layout, em, fill, total);
            if (why is null)
            {
                return;
            }

            Note(XpsRenderDiagnosticCodes.TextWrittenAsOutlines, "glyphs", "A glyph run was written as outlines, not as text: " + why + ".");
        }

        using var alphaLayer = OpenAlphaLayer(node, total, ref fill);
        GlyphRunDrawer.Fill(_graphics, path, fill, bold, em);
    }

    /// <summary>
    /// Where the format has no alpha of its own (a classic EMF): opens a layer with the alpha of <paramref name="color"/> as its opacity and makes the colour opaque, so that what is drawn next is
    /// one image that is blended with the page. Returns a scope that is not open when the colour is opaque, the format has alpha, or no layer could be made (the colour is then left as it is).
    /// </summary>
    private LayerScope OpenAlphaLayer(XpsVisualNode node, Affine total, ref Color color)
    {
        if (_vector is not { TranslucencyIsLayer: true } || color.A == 255 || color.A == 0)
        {
            return default;
        }

        if (OpenLayer(node, total, color.A / 255.0, null, out var scope) != LayerOutcome.Open)
        {
            return default;
        }

        color = Color.FromArgb(255, color.R, color.G, color.B);
        return scope;
    }

    private void DrawPath(XpsPathNode node, Affine total, double opacity)
    {
        var geometry = node.Data;
        if (geometry is null || geometry.Figures.Count == 0)
        {
            return;
        }

        var fillPattern = IsPattern(node.Fill) ? node.Fill : null;
        var strokePattern = node.StrokeThickness > 0 && IsPattern(node.Stroke) ? node.Stroke : null;
        var fill = fillPattern is null ? Resolve(node.Fill, opacity) : null;
        var stroke = node.StrokeThickness > 0 && strokePattern is null ? Resolve(node.Stroke, opacity) : null;
        if (fill is null && stroke is null && fillPattern is null && strokePattern is null)
        {
            return;
        }

        var report = new GeometryBuilder.Report();
        if (fill is Color fillColor)
        {
            using var path = GeometryBuilder.BuildFill(geometry, report);
            if (path.PointCount > 0)
            {
                using var alphaLayer = OpenAlphaLayer(node, total, ref fillColor);
                using var brush = new SolidBrush(fillColor);
                _graphics.FillPath(brush, path);
            }
        }
        else if (fillPattern is not null)
        {
            using var path = GeometryBuilder.BuildFill(geometry, report);
            if (path.PointCount > 0)
            {
                PaintPattern(fillPattern, opacity, total, path.GetBounds(_graphics.Transform), (g, c) =>
                {
                    using var brush = new SolidBrush(c);
                    g.FillPath(brush, path);
                }, () => path.Clone(), (g, b) => g.FillPath(b, path));
            }
        }

        if (stroke is Color strokeColor)
        {
            using var path = GeometryBuilder.BuildStroke(geometry, report);
            if (path.PointCount > 1)
            {
                using var alphaLayer = OpenAlphaLayer(node, total, ref strokeColor);
                using var pen = StrokePen(node, strokeColor, total, path);
                _graphics.DrawPath(pen, path);
            }
        }
        else if (strokePattern is not null)
        {
            using var path = GeometryBuilder.BuildStroke(geometry, report);
            if (path.PointCount > 1)
            {
                // the area the stroke can cover: the path grown by the thickness (a miter reaches further: up to the limit times the half thickness)
                var bounds = path.GetBounds(_graphics.Transform);
                var grow = (float)(node.StrokeThickness * Math.Max(1.0, node.StrokeMiterLimit) * total.Scale + 2);
                bounds.Inflate(grow, grow);
                var length = ControlPolygonLength(path);
                PaintPattern(strokePattern, opacity, total, bounds, (g, c) =>
                {
                    using var pen = StrokePen(node, c, total, path, length);
                    g.DrawPath(pen, path);
                }, () =>
                {
                    // the area the stroke covers, as a path
                    var outline = path.Clone();
                    using var pen = StrokePen(node, Color.Black, total, path, length);
                    outline.Widen(pen);
                    return outline;
                }, (g, b) =>
                {
                    using var pen = StrokePen(node, Color.Black, total, path, length);
                    pen.Brush = b;
                    g.DrawPath(pen, path);
                });
            }
        }

        if (report.SkippedFigure)
        {
            Note(XpsRenderDiagnosticCodes.ElementSkipped, "geometry", "A figure of a path has coordinates that are not usable and was left out.");
        }
    }

    // the pen of a path's stroke; what had to be approximated is reported
    private Pen StrokePen(XpsPathNode node, Color color, Affine total, GraphicsPath path, double? length = null)
    {
        var approximation = new PenFactory.Approximation();
        var pen = PenFactory.Create(node, color, total.Scale, length ?? ControlPolygonLength(path), approximation);
        if (approximation.SquareDashCap)
        {
            Note(XpsRenderDiagnosticCodes.StrokeApproximated, "dashcap", "A square dash cap was drawn flat: the drawing library has no square dash cap.");
        }

        if (approximation.SolidInsteadOfDashes)
        {
            Note(XpsRenderDiagnosticCodes.StrokeApproximated, "dashes", "A dash pattern too fine (or too long a path) to draw was replaced by a solid stroke.");
        }

        return pen;
    }

    // a brush that has a colour at every pixel (an image or a gradient) rather than one colour
    private static bool IsPattern(XpsBrush? brush) => brush is XpsImageBrush || brush is XpsGradientBrush || brush is XpsVisualBrush;

    // fills what `shape` draws with an image or gradient brush
    // `shape` draws the shape in a colour (for the bitmap), `paint` with a brush of the drawing library (for a vector image), `area` is the shape in the coordinates of the element (for the clip of a
    // brush that is replayed or placed on a vector image)
    private void PaintPattern(
        XpsBrush brush, double opacity, Affine total, RectangleF deviceBounds, Action<DrawingGraphics, Color> shape, Func<GraphicsPath?> area, Action<DrawingGraphics, Brush> paint)
    {
        var brushOpacity = Clamp01(brush.Opacity);
        var scale = 1.0;
        if (_vector is not null)
        {
            string reason;
            if (brush is XpsVisualBrush visualBrush)
            {
                if (TryReplayVisual(visualBrush, opacity * brushOpacity, total, area))
                {
                    return;
                }

                reason = "the visual is tiled more than " + MaxReplayTiles + " times";
            }
            else if (TryPaintVector(brush, opacity, total, paint, area, out reason))
            {
                return;
            }

            NoteFallback(brush is XpsGradientBrush ? "gradient brush" : brush is XpsImageBrush ? "image brush" : "visual brush", reason);
            scale = _vector.RasterScale;
        }

        // the bitmap works on a grid of `scale` pixels for each pixel of the graphics
        var scaled = scale == 1.0 ? total : Affine.Compose(total, Affine.Scaling(scale, scale));
        IBrushSampler? sampler = brush switch
        {
            XpsImageBrush image => ImageSampler(image, scaled),
            XpsVisualBrush visual => VisualSampler(visual, scaled),
            _ => GradientSampler((XpsGradientBrush)brush, scaled),
        };
        if (sampler is null)
        {
            return;
        }

        BrushRenderer.Paint(_graphics, sampler, opacity * brushOpacity, deviceBounds, shape, _cancellation, scale);
    }

    private IBrushSampler? ImageSampler(XpsImageBrush brush, Affine total)
    {
        var image = ResolveImage(brush);
        return image is null ? null : new ImageBrushSampler(brush, image, total);
    }

    // the stops with their colours resolved (a stop that cannot be converted is left out and reported)
    private IBrushSampler? GradientSampler(XpsGradientBrush brush, Affine total)
    {
        var stops = new List<(double Offset, ColorConverter.Resolved Color)>(brush.GradientStops.Count);
        foreach (var stop in brush.GradientStops)
        {
            if (!ColorConverter.TryResolve(stop.Color, _res.Profiles, _res.Page, out var resolved, out var approximated))
            {
                Note(XpsRenderDiagnosticCodes.ColorNotDrawn, "context", "A gradient stop has a colour that cannot be converted (a colour profile of a kind that is not handled): the stop was left out.");
                continue;
            }

            if (approximated)
            {
                Note(XpsRenderDiagnosticCodes.ColorApproximated, "context", ContextColorMessage);
            }

            stops.Add((stop.Offset, resolved));
        }

        return new GradientBrushSampler(brush, stops, total);
    }

    private const string ContextColorMessage =
        "A colour with a colour profile (a context colour) was drawn without the profile: its channels were taken as gray, RGB (as sRGB) or CMYK (as a typical SWOP profile would show it) by the data space of the profile, so it can differ from what a colour-managed renderer shows.";

    // the colour to draw with (the brush's opacity and the opacity of the elements around it applied), or null when there is nothing to draw
    private Color? Resolve(XpsBrush? brush, double opacity)
    {
        if (brush is null)
        {
            return null;
        }

        if (brush is XpsSolidColorBrush solid)
        {
            var brushOpacity = double.IsNaN(brush.Opacity) ? 1.0 : Math.Min(1.0, Math.Max(0.0, brush.Opacity));
            if (!ColorConverter.TryConvert(solid.Color, opacity * brushOpacity, _res.Profiles, _res.Page, out var color, out var approximated))
            {
                Note(XpsRenderDiagnosticCodes.ColorNotDrawn, "context", "A colour with a colour profile (a context colour) that cannot be converted (a profile of a kind that is not handled, or too few channels) was not drawn.");
                return null;
            }

            if (approximated)
            {
                Note(XpsRenderDiagnosticCodes.ColorApproximated, "context", ContextColorMessage);
            }

            return color.A == 0 ? null : color;
        }

        var kind = brush.GetType().Name.Replace("Xps", string.Empty);
        Note(XpsRenderDiagnosticCodes.BrushNotDrawn, kind, "A " + kind + " is not drawn yet: the fill or stroke that uses it was left out.");
        return null;
    }

    private static double ControlPolygonLength(GraphicsPath path)
    {
        var points = path.PathPoints;
        var types = path.PathTypes;
        var length = 0.0;
        for (var i = 1; i < points.Length; i++)
        {
            if ((types[i] & (byte)PathPointType.PathTypeMask) == (byte)PathPointType.Start)
            {
                continue;
            }

            var dx = points[i].X - points[i - 1].X;
            var dy = points[i].Y - points[i - 1].Y;
            length += Math.Sqrt((double)dx * dx + (double)dy * dy);
        }

        return length;
    }
}
