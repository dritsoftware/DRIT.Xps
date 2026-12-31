using System;
using System.Collections.Generic;
using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Serialization;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// Group opacity and opacity masks: an element whose opacity is below 1, or that has an opacity mask, is drawn as one object into a layer of the drawing library
/// and the layer is composited with the opacity and the alpha of the mask. A layer is only made where it makes a difference: the opacity of a path that has one
/// paint, of a glyph run, or of a canvas that holds one such element is folded into the colours, which is exact and cheaper.
/// </summary>
internal sealed partial class DrawingVisitor
{
    /// <summary>The most pixels an opacity mask is rendered over (a mask is a bitmap of the size of the layer's area).</summary>
    internal const long MaxMaskPixels = 64_000_000;

    private enum LayerOutcome
    {
        /// <summary>A layer is open: draw the element into it.</summary>
        Open,

        /// <summary>No layer is needed after all (the mask could not be used and the opacity is 1).</summary>
        NotNeeded,

        /// <summary>The layer budget is spent: draw the element with its opacity folded into the colours.</summary>
        Unavailable,

        /// <summary>Nothing of the element can be seen (nothing in the clip, or a mask that is transparent everywhere): do not draw it.</summary>
        Invisible,
    }

    // ---- which elements need a layer -------------------------------------------------------------------------------------

    private static bool HasFill(XpsPathNode path) => path.Fill is not null;

    private static bool HasStroke(XpsPathNode path) => path.Stroke is not null && path.StrokeThickness > 0;

    /// <summary>True when the element is painted by one fill (or stroke), so that scaling the alpha of its colours is the same as the opacity of the element as a whole.</summary>
    private static bool IsSingleObject(XpsVisualNode node) => node switch
    {
        XpsGlyphsNode => true,
        XpsPathNode path => !(HasFill(path) && HasStroke(path)),
        XpsCanvasNode canvas => canvas.Children.Count == 0 || (canvas.Children.Count == 1 && IsSingleObject(canvas.Children[0])),
        _ => true,
    };

    private static double Clamp01(double value) => double.IsNaN(value) ? 1.0 : Math.Min(1.0, Math.Max(0.0, value));

    // ---- opening a layer ---------------------------------------------------------------------------------------------------

    private LayerOutcome OpenLayer(XpsVisualNode node, Affine total, double opacity, XpsBrush? mask, out LayerScope scope)
    {
        scope = default;

        // the area the element can change: its content, grown by what anti-aliasing and the cut of the hint can lose, then the clip
        var content = Local(node);
        if (content is { } found && found.IsNone)
        {
            return LayerOutcome.Invisible;
        }

        RectangleF? hint = null;
        if (content is { } box)
        {
            var margin = 2.0 / Math.Max(total.Scale, 1e-6);
            hint = new RectangleF((float)(box.Left - margin), (float)(box.Top - margin), (float)(box.Right - box.Left + 2 * margin), (float)(box.Bottom - box.Top + 2 * margin));
        }

        var area = DeviceArea(hint, total);
        if (area.Width <= 0 || area.Height <= 0)
        {
            return LayerOutcome.Invisible;
        }

        var pixels = (long)Math.Ceiling(area.Width) * (long)Math.Ceiling(area.Height);
        List<IDisposable>? owned = null;
        Brush? maskBrush = null;
        if (mask is not null)
        {
            owned = new List<IDisposable>();
            switch (BuildMask(mask, total, area, owned, out maskBrush))
            {
                case MaskState.Transparent:
                    DisposeAll(owned);
                    return LayerOutcome.Invisible;
                case MaskState.Unusable:
                    DisposeAll(owned);
                    owned = null;
                    maskBrush = null;
                    Note(XpsRenderDiagnosticCodes.OpacityMaskNotDrawn, "mask", "An opacity mask was ignored (its brush could not be drawn): the element is drawn as if it had none.");
                    break;
            }
        }

        var options = new LayerOptions { Opacity = (float)opacity, OpacityMask = maskBrush, Bounds = hint };
        if (options.IsTransparent)
        {
            DisposeAll(owned);
            return LayerOutcome.NotNeeded;
        }

        if (!LayerScope.TryBegin(_graphics, _budget, options, pixels, owned, out scope))
        {
            Note(XpsRenderDiagnosticCodes.OpacityApproximated, "layers", "The page has more layers (opacity of groups, opacity masks) than can be drawn at once or in total: the opacity was applied to each element of the group, so where they overlap the result is darker than the standard says, and masks were left out.");
            return LayerOutcome.Unavailable;
        }

        return LayerOutcome.Open;
    }

    private static void DisposeAll(List<IDisposable>? owned)
    {
        if (owned is null)
        {
            return;
        }

        foreach (var item in owned)
        {
            item.Dispose();
        }
    }

    // the pixels of the device that the clip and the content bounds leave: what a layer would cover
    private RectangleF DeviceArea(RectangleF? hint, Affine total)
    {
        var area = RenderClip.VisibleDevice(_graphics);
        if (hint is { } h)
        {
            var corners = new[] { total.Apply(h.Left, h.Top), total.Apply(h.Right, h.Top), total.Apply(h.Right, h.Bottom), total.Apply(h.Left, h.Bottom) };
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var (x, y) in corners)
            {
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }

            if (double.IsNaN(minX) || double.IsNaN(minY) || double.IsNaN(maxX) || double.IsNaN(maxY))
            {
                return area;
            }

            var left = (float)Math.Max(minX, -1e7);
            var top = (float)Math.Max(minY, -1e7);
            var right = (float)Math.Min(maxX, 1e7);
            var bottom = (float)Math.Min(maxY, 1e7);
            area = RectangleF.Intersect(area, new RectangleF(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top)));
        }

        return area;
    }

    // ---- opacity masks -----------------------------------------------------------------------------------------------------

    private enum MaskState
    {
        /// <summary>The brush is a brush of the drawing library whose alpha is the mask.</summary>
        Ready,

        /// <summary>The mask is transparent everywhere.</summary>
        Transparent,

        /// <summary>The brush cannot be drawn (the reason has been noted): the mask is left out.</summary>
        Unusable,
    }

    /// <summary>
    /// Renders the alpha of the mask brush over the device pixels of <paramref name="area"/> (with the sampler that fills use, so a mask looks exactly like the same
    /// brush as a fill) into a bitmap, and makes the texture brush that places it pixel for pixel on the device, for the layer to use.
    /// </summary>
    private MaskState BuildMask(XpsBrush mask, Affine total, RectangleF area, List<IDisposable> owned, out Brush? brush)
    {
        brush = null;
        var scale = _vector?.RasterScale ?? 1.0;
        if (_vector is not null)
        {
            // the vector formats keep a gradient and a tiled image as the mask; anything else is a bitmap (at the resolution of the fallback), and says so
            string reason;
            if (mask is XpsGradientBrush gradient)
            {
                // a layer of an EMF is drawn into a bitmap by the drawing library, whose gradients follow the same rules, so the mask can be a gradient there too
                var native = VectorGradient(gradient, Clamp01(gradient.Opacity), total, out var nothing, out reason);
                if (nothing)
                {
                    return MaskState.Transparent;
                }

                if (native is not null)
                {
                    owned.Add(native);
                    brush = native;
                    return MaskState.Ready;
                }
            }
            else if (mask is XpsImageBrush imageBrush && Clamp01(imageBrush.Opacity) >= 1.0)
            {
                var image = ResolveImage(imageBrush);
                if (image is null)
                {
                    return MaskState.Unusable;
                }

                var pattern = VectorImagePattern(imageBrush, image, out reason);
                if (pattern is not null)
                {
                    owned.Add(pattern);
                    brush = pattern;
                    return MaskState.Ready;
                }
            }
            else
            {
                reason = mask is XpsVisualBrush ? "a visual cannot be the mask of a layer in a vector format" : "the brush has an opacity of its own, which a pattern cannot have";
            }

            NoteFallback("opacity mask", reason);
        }

        var scaledTotal = scale == 1.0 ? total : Affine.Compose(total, Affine.Scaling(scale, scale));
        var sampler = mask switch
        {
            XpsImageBrush image => ImageSampler(image, scaledTotal),
            XpsGradientBrush gradient => GradientSampler(gradient, scaledTotal),
            XpsVisualBrush visual => VisualSampler(visual, scaledTotal),
            _ => null,
        };

        if (sampler is null)
        {
            return mask is XpsVisualBrush { Visual: null } ? MaskState.Transparent : MaskState.Unusable;
        }

        if (!sampler.IsUsable)
        {
            return MaskState.Transparent; // an empty viewport: the brush paints nothing
        }

        var left = (int)Math.Floor(area.Left * scale) - 1;
        var top = (int)Math.Floor(area.Top * scale) - 1;
        var width = (int)Math.Ceiling(area.Right * scale) + 1 - left;
        var height = (int)Math.Ceiling(area.Bottom * scale) + 1 - top;
        if (width <= 0 || height <= 0 || (long)width * height > MaxMaskPixels)
        {
            Note(XpsRenderDiagnosticCodes.OpacityMaskNotDrawn, "size", "An opacity mask covers more than " + MaxMaskPixels + " pixels: it was left out.");
            return MaskState.Unusable;
        }

        var brushOpacity = (float)Clamp01(mask.Opacity);
        var bitmap = new Bitmap(width, height);
        owned.Add(bitmap);
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[width * 4];
            for (var y = 0; y < height; y++)
            {
                _cancellation.ThrowIfCancellationRequested();
                for (var x = 0; x < width; x++)
                {
                    sampler.Sample(left + x, top + y, out _, out _, out _, out var a);
                    var o = x * 4;
                    row[o] = row[o + 1] = row[o + 2] = 255;
                    row[o + 3] = ToByte(a * brushOpacity);
                }

                System.Runtime.InteropServices.Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), row.Length);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        // texture pixel (i, j) is the device pixel (left + i, top + j); a pixel is sampled at its centre, which the brush takes to be at integer coordinates
        // of the texture, so the texture is moved half a pixel. The brush lives in world coordinates (as the shapes it fills do), hence the world transform's inverse.
        var texture = new TextureBrush(bitmap, WrapMode.Clamp);
        owned.Add(texture);
        using var world = _graphics.Transform;
        using var inverse = world.Clone();
        if (!inverse.IsInvertible)
        {
            return MaskState.Unusable;
        }

        inverse.Invert();
        var place = new Matrix();
        place.Translate(left + 0.5f, top + 0.5f);
        if (scale != 1.0)
        {
            place.Scale((float)(1.0 / scale), (float)(1.0 / scale), MatrixOrder.Append);
        }

        place.Multiply(inverse, MatrixOrder.Append);
        texture.Transform = place;
        brush = texture;
        return MaskState.Ready;
    }

    private static byte ToByte(float value) => value <= 0 ? (byte)0 : value >= 255 ? (byte)255 : (byte)(value + 0.5f);

    // ---- the bounds of what an element draws ---------------------------------------------------------------------------------

    /// <summary>A rectangle in the coordinates of an element (after its own transform); <see cref="None"/> is the empty one.</summary>
    private readonly struct Box
    {
        internal Box(double left, double top, double right, double bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        internal double Left { get; }

        internal double Top { get; }

        internal double Right { get; }

        internal double Bottom { get; }

        internal static Box None => new(1, 1, 0, 0);

        internal bool IsNone => Right < Left || Bottom < Top;

        internal Box Union(Box other) => IsNone ? other : other.IsNone ? this : new Box(Math.Min(Left, other.Left), Math.Min(Top, other.Top), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));

        internal Box Intersect(Box other) => IsNone || other.IsNone ? None : new Box(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));

        internal Box Grow(double amount) => IsNone ? this : new Box(Left - amount, Top - amount, Right + amount, Bottom + amount);

        internal bool IsUsable => !(double.IsNaN(Left) || double.IsNaN(Top) || double.IsNaN(Right) || double.IsNaN(Bottom))
            && Math.Abs(Left) < Affine.Limit && Math.Abs(Top) < Affine.Limit && Math.Abs(Right) < Affine.Limit && Math.Abs(Bottom) < Affine.Limit;
    }

    private static Box FromRectangle(RectangleF r) => new(r.Left, r.Top, r.Right, r.Bottom);

    /// <summary>
    /// The area an element can change, in its own coordinates, or <see langword="null"/> when it cannot be told (then the clip is the only limit). An element that
    /// draws nothing gives <see cref="Box.None"/>. Remembered per element, because the bounds of a canvas ask for those of everything below it.
    /// </summary>
    private Box? Local(XpsVisualNode node)
    {
        if (_boxes.TryGetValue(node, out var known))
        {
            return known;
        }

        Box? box;
        switch (node)
        {
            case XpsPathNode path:
                box = PathBox(path);
                break;
            case XpsGlyphsNode glyphs:
                box = GlyphBox(glyphs);
                break;
            case XpsCanvasNode canvas:
                box = CanvasBox(canvas);
                break;
            default:
                box = Box.None;
                break;
        }

        if (box is { } b && !b.IsNone && node.Clip is { } clip)
        {
            using var clipPath = GeometryBuilder.BuildFill(clip);
            box = clipPath.PointCount == 0 ? Box.None : b.Intersect(FromRectangle(clipPath.GetBounds()));
        }

        if (box is { } checkedBox && !checkedBox.IsUsable)
        {
            box = null;
        }

        _boxes[node] = box;
        return box;
    }

    private Box? CanvasBox(XpsCanvasNode canvas)
    {
        using var depth = NestingGuard.Enter();
        var all = Box.None;
        foreach (var child in canvas.Children)
        {
            var inner = Local(child);
            if (inner is null)
            {
                return null;
            }

            if (inner.Value.IsNone)
            {
                continue;
            }

            var box = inner.Value;
            if (child.RenderTransform is { } t && !t.Matrix.IsIdentity)
            {
                var m = Affine.From(t.Matrix);
                var corners = new[] { m.Apply(box.Left, box.Top), m.Apply(box.Right, box.Top), m.Apply(box.Right, box.Bottom), m.Apply(box.Left, box.Bottom) };
                box = new Box(
                    Math.Min(Math.Min(corners[0].X, corners[1].X), Math.Min(corners[2].X, corners[3].X)),
                    Math.Min(Math.Min(corners[0].Y, corners[1].Y), Math.Min(corners[2].Y, corners[3].Y)),
                    Math.Max(Math.Max(corners[0].X, corners[1].X), Math.Max(corners[2].X, corners[3].X)),
                    Math.Max(Math.Max(corners[0].Y, corners[1].Y), Math.Max(corners[2].Y, corners[3].Y)));
            }

            all = all.Union(box);
        }

        return all;
    }

    private static Box? PathBox(XpsPathNode node)
    {
        var geometry = node.Data;
        if (geometry is null || geometry.Figures.Count == 0)
        {
            return Box.None;
        }

        var all = Box.None;
        if (HasFill(node))
        {
            using var fill = GeometryBuilder.BuildFill(geometry);
            if (fill.PointCount > 0)
            {
                all = all.Union(FromRectangle(fill.GetBounds()));
            }
        }

        if (HasStroke(node))
        {
            using var stroke = GeometryBuilder.BuildStroke(geometry);
            if (stroke.PointCount > 1)
            {
                // half the thickness, and a miter reaches up to the limit times that; square caps reach 0.71 of the thickness
                all = all.Union(FromRectangle(stroke.GetBounds()).Grow(node.StrokeThickness * Math.Max(1.5, double.IsNaN(node.StrokeMiterLimit) ? 10 : node.StrokeMiterLimit)));
            }
        }

        return all;
    }

    private Box? GlyphBox(XpsGlyphsNode node)
    {
        if (!_res.TextEnabled || node.Fill is null)
        {
            return Box.None;
        }

        var em = node.FontRenderingEmSize;
        if (double.IsNaN(em) || double.IsInfinity(em) || em <= 0 || em > Affine.Limit || string.IsNullOrEmpty(node.FontUri))
        {
            return Box.None;
        }

        var font = _res.Fonts.Get(node.FontUri, _res.Page);
        if (font.Problem is not null)
        {
            return Box.None;
        }

        var layout = GlyphRunLayout.Layout(node, font, em);
        using var path = GlyphRunDrawer.BuildPath(node, font, em, layout, out var skipped);
        if (skipped)
        {
            return null;
        }

        return path is null || path.PointCount == 0 ? Box.None : FromRectangle(path.GetBounds()).Grow(GlyphRunDrawer.BoldGrowth * em * 2);
    }
}
