using System;
using System.Collections.Generic;
using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Drawing.Pens;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Rendering.Internal.Gradients;
using DrawingGraphics = DRIT.Drawing.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// Pattern brushes on a vector target. A linear gradient, a radial gradient whose origin is inside its ellipse, an image that is tiled and an image that is placed once stay vector: they are
/// brushes of the drawing library that the writers know (a gradient, a pattern with the image), or the image is placed with a clip. What a format cannot express is drawn into a bitmap of
/// the resolution <see cref="VectorOutput.RasterScale"/> says and reported as <see cref="XpsRenderDiagnosticCodes.RasterFallback"/>.
/// </summary>
internal sealed partial class DrawingVisitor
{
    /// <summary>The most pixels of the image that a pattern brush may hold (a mirrored tile has 2 or 4 times as many).</summary>
    internal const long MaxPatternPixels = 16_000_000;

    private void NoteFallback(string what, string reason) =>
        Note(XpsRenderDiagnosticCodes.RasterFallback, what + ": " + reason,
            "A part of the page (" + what + ") was written as a bitmap at the resolution of RasterFallbackDpi instead of as vector, because " + reason + ".");

    // ---- gradients -------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The gradient as a brush of the drawing library with <paramref name="opacity"/> in its alpha, or <see langword="null"/>: <paramref name="nothing"/> when it paints nothing (it has no
    /// stops, or a transform that cannot be inverted), otherwise <paramref name="reason"/> says why a vector format cannot hold it.
    /// </summary>
    private Brush? VectorGradient(XpsGradientBrush brush, double opacity, Affine total, out bool nothing, out string reason)
    {
        nothing = false;
        reason = string.Empty;
        if (GradientSampler(brush, total) is not GradientBrushSampler sampler || !sampler.IsUsable)
        {
            nothing = true;
            return null;
        }

        var stops = sampler.VectorStops;
        Color ColorOf((double Offset, float A, float R, float G, float B) stop) =>
            Color.FromArgb(ToChannel(stop.A * opacity), ToChannel(stop.R), ToChannel(stop.G), ToChannel(stop.B));

        var first = ColorOf(stops[0]);
        var last = ColorOf(stops[stops.Count - 1]);
        if (sampler.IsConstant)
        {
            return new SolidBrush(last);
        }

        var wrap = sampler.SpreadMethod == XpsSpreadMethod.Repeat ? WrapMode.Tile : sampler.SpreadMethod == XpsSpreadMethod.Reflect ? WrapMode.TileFlipX : WrapMode.Clamp;
        var local = brush.Transform is { } t && !t.Matrix.IsIdentity ? Affine.From(t.Matrix) : Affine.Identity;
        var blend = new ColorBlend(stops.Count);
        for (var i = 0; i < stops.Count; i++)
        {
            blend.Colors[i] = ColorOf(stops[i]);
            blend.Positions[i] = (float)stops[i].Offset;
        }

        if (brush is XpsLinearGradientBrush linear)
        {
            var result = new LinearGradientBrush(
                new PointF((float)linear.StartPoint.X, (float)linear.StartPoint.Y), new PointF((float)linear.EndPoint.X, (float)linear.EndPoint.Y), first, last)
            {
                WrapMode = wrap,
                InterpolationColors = blend,
            };
            result.Transform = local.ToMatrix();
            return result;
        }

        if (brush is XpsRadialGradientBrush radial)
        {
            if (!sampler.TryGetFocalPosition(out var fx, out var fy))
            {
                reason = "the gradient origin is on or outside the ellipse, which makes a cone that SVG and EMF cannot draw";
                return null;
            }

            // the ellipse is the unit circle moved to the centre and stretched by the radii (then the brush transform); the focus is a position in that circle
            var points = new[] { new PointF(1, 0), new PointF(0, 1), new PointF(-1, 0), new PointF(0, -1) };
            var result = new PathGradientBrush(points, wrap)
            {
                CenterPoint = new PointF(0, 0),
                CenterColor = first,
                SurroundColors = new[] { last },
                FocusScales = new PointF((float)fx, (float)fy),
                InterpolationColors = blend,
            };
            result.Transform = Affine.Compose(Affine.Compose(Affine.Scaling(radial.RadiusX, radial.RadiusY), Affine.Translation(radial.Center.X, radial.Center.Y)), local).ToMatrix();
            return result;
        }

        reason = "the brush is not a gradient that is known";
        return null;
    }

    // The gradient as solid bands, each filled under the clip of the shape (see GradientBands). False, with the reason, when the gradient does not suit (the caller draws a bitmap).
    private bool TryPaintBanded(XpsGradientBrush gradient, double opacity, Affine total, Action<DrawingGraphics, Brush> paint, Func<GraphicsPath?> area, out string reason)
    {
        using var native = VectorGradient(gradient, opacity, total, out var nothing, out reason);
        if (nothing)
        {
            return true;
        }

        if (native is null)
        {
            reason = reason.Length > 0 ? reason : "the gradient is not known";
            return false;
        }

        if (native is SolidBrush)
        {
            paint(_graphics, native); // all stops are one colour
            return true;
        }

        using var shape = area();
        if (shape is null || shape.PointCount < 3)
        {
            reason = "the shape of the element is not known";
            return false;
        }

        var bounds = shape.GetBounds();
        List<GradientBands.Band> bands;
        if (native is LinearGradientBrush linear)
        {
            // A WMF has a clip that is a rectangle: strips under a shape that is another shape would be a rectangle for each row of it
            if (_vector is { IsWmf: true } && !IsAxisAlignedRectangle(shape, total))
            {
                reason = "the shape is not a rectangle, and a WMF can only clip to a rectangle";
                return false;
            }

            if (!GradientBands.TryLinear(linear, bounds, out bands, out reason))
            {
                return false;
            }
        }
        else if (native is PathGradientBrush radial)
        {
            if (_vector is { IsWmf: true })
            {
                reason = "a WMF can only clip to a rectangle, and discs under it would be a rectangle for each row";
                return false;
            }

            if (!GradientBands.TryRadial(radial, bounds, out bands, out reason))
            {
                return false;
            }
        }
        else
        {
            reason = "the gradient is not one that has bands";
            return false;
        }

        try
        {
            var state = _graphics.Save();
            try
            {
                // the shape is in the coordinates that the bands are drawn in, which is what a clip is given in
                _graphics.SetClip(shape, CombineMode.Intersect);

                foreach (var band in bands)
                {
                    using var solid = new SolidBrush(band.Color);
                    _graphics.FillPath(solid, band.Shape);
                }
            }
            finally
            {
                _graphics.Restore(state);
            }
        }
        finally
        {
            foreach (var band in bands)
            {
                band.Dispose();
            }
        }

        return true;
    }

    // a rectangle with sides along the axes of the page (the path, and the transform to the page, keep them so)
    private static bool IsAxisAlignedRectangle(GraphicsPath path, Affine total)
    {
        if (Math.Abs(total.M12) > 1e-9 || Math.Abs(total.M21) > 1e-9)
        {
            return false;
        }

        var p = path.PathPoints;
        var n = p.Length;
        if (n == 5 && p[4].X == p[0].X && p[4].Y == p[0].Y)
        {
            n = 4;
        }

        if (n != 4)
        {
            return false;
        }

        foreach (var type in path.PathTypes)
        {
            var kind = type & (byte)PathPointType.PathTypeMask;
            if (kind != (byte)PathPointType.Start && kind != (byte)PathPointType.Line)
            {
                return false;
            }
        }

        const float e = 0.001f;
        var a = Math.Abs(p[0].X - p[1].X) < e && Math.Abs(p[1].Y - p[2].Y) < e && Math.Abs(p[2].X - p[3].X) < e && Math.Abs(p[3].Y - p[0].Y) < e;
        var b = Math.Abs(p[0].Y - p[1].Y) < e && Math.Abs(p[1].X - p[2].X) < e && Math.Abs(p[2].Y - p[3].Y) < e && Math.Abs(p[3].X - p[0].X) < e;
        return a || b;
    }

    private static int ToChannel(double value) => (int)Math.Round(Math.Min(1.0, Math.Max(0.0, value)) * 255.0);

    // ---- images ----------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The image of an image brush as a pattern brush of the drawing library, or <see langword="null"/> when the brush does not suit one (<paramref name="reason"/>): it must be tiled (a pattern
    /// repeats), its viewbox must be whole pixels inside the image, and the tile may not be too large. A tile that is mirrored along an axis is drawn mirrored into a tile of twice the size.
    /// </summary>
    private Brush? VectorImagePattern(XpsImageBrush brush, ImageEntry image, out string reason)
    {
        reason = string.Empty;
        if (brush.TileMode == XpsTileMode.None)
        {
            reason = "an image that is not tiled is not a pattern";
            return null;
        }

        var viewbox = brush.Viewbox;
        var viewport = brush.Viewport;
        if (!(viewbox.Width > 0) || !(viewbox.Height > 0) || !(viewport.Width > 0) || !(viewport.Height > 0) || !Finite(viewbox) || !Finite(viewport))
        {
            reason = "the viewbox or the viewport is empty";
            return null;
        }

        // the viewbox in pixels of the image
        var scaleX = image.DpiX / 96.0;
        var scaleY = image.DpiY / 96.0;
        double left = viewbox.Left * scaleX, top = viewbox.Top * scaleY, width = viewbox.Width * scaleX, height = viewbox.Height * scaleY;
        const double Tolerance = 1e-3;
        var x = (int)Math.Round(left);
        var y = (int)Math.Round(top);
        var w = (int)Math.Round(width);
        var h = (int)Math.Round(height);
        if (Math.Abs(left - x) > Tolerance || Math.Abs(top - y) > Tolerance || Math.Abs(width - w) > Tolerance || Math.Abs(height - h) > Tolerance)
        {
            reason = "the viewbox is not whole pixels of the image";
            return null;
        }

        if (x < 0 || y < 0 || w < 1 || h < 1 || x + w > image.Width || y + h > image.Height)
        {
            reason = "the viewbox reaches outside the image";
            return null;
        }

        var flipX = brush.TileMode == XpsTileMode.FlipX || brush.TileMode == XpsTileMode.FlipXY;
        var flipY = brush.TileMode == XpsTileMode.FlipY || brush.TileMode == XpsTileMode.FlipXY;
        var tileWidth = flipX ? 2L * w : w;
        var tileHeight = flipY ? 2L * h : h;
        if (tileWidth * tileHeight > MaxPatternPixels)
        {
            reason = "the tile is larger than " + MaxPatternPixels + " pixels";
            return null;
        }

        var bitmap = image.Crop(x, y, w, h, flipX, flipY);
        var pattern = new TextureBrush(bitmap, WrapMode.Tile);

        // a pixel of the pattern is a tile pixel; the tile (twice the size when mirrored) is the viewport (twice the size)
        var local = brush.Transform is { } t && !t.Matrix.IsIdentity ? Affine.From(t.Matrix) : Affine.Identity;
        var sx = viewport.Width / w;
        var sy = viewport.Height / h;
        pattern.Transform = Affine.Compose(Affine.Compose(Affine.Scaling(sx, sy), Affine.Translation(viewport.Left, viewport.Top)), local).ToMatrix();
        return pattern;
    }

    /// <summary>The hatch brush that drew the tile of an image brush (8 x 8 whole pixels of the image, repeated without mirroring), or null when the tile is not one.</summary>
    private static Brush? HatchOfTile(XpsImageBrush brush, ImageEntry image)
    {
        if (brush.TileMode != XpsTileMode.Tile)
        {
            return null;
        }

        var viewbox = brush.Viewbox;
        var scaleX = image.DpiX / 96.0;
        var scaleY = image.DpiY / 96.0;
        double left = viewbox.Left * scaleX, top = viewbox.Top * scaleY, width = viewbox.Width * scaleX, height = viewbox.Height * scaleY;
        var x = (int)Math.Round(left);
        var y = (int)Math.Round(top);
        if (Math.Abs(left - x) > 1e-3 || Math.Abs(top - y) > 1e-3 || Math.Abs(width - 8) > 1e-3 || Math.Abs(height - 8) > 1e-3
            || x < 0 || y < 0 || x + 8 > image.Width || y + 8 > image.Height)
        {
            return null;
        }

        using var tile = image.Crop(x, y, 8, 8, false, false);
        var hatch = HatchTile.Match(tile);
        if (hatch is null)
        {
            return null;
        }

        // a metafile brush has no alpha: the foreground is opaque, and so is the background unless the hatch is one of the six that GDI has (they can have a transparent background;
        // the others are written as a pattern of pixels)
        var gdi = hatch.HatchStyle is HatchStyle.Horizontal or HatchStyle.Vertical or HatchStyle.ForwardDiagonal or HatchStyle.BackwardDiagonal or HatchStyle.Cross or HatchStyle.DiagonalCross;
        if (hatch.ForegroundColor.A != 255 || (!gdi && hatch.BackgroundColor.A != 255))
        {
            hatch.Dispose();
            return null;
        }

        return hatch;
    }

    // ---- the pattern brushes of a fill on a vector target -------------------------------------------------------------------------

    /// <summary>
    /// Paints with a gradient or an image brush on a vector target as vector. False when it cannot (the caller draws a bitmap and says so).
    /// <paramref name="paint"/> fills or strokes the shape with the brush it is given; <paramref name="area"/> is the shape for the clip of an image that is placed.
    /// </summary>
    private bool TryPaintVector(XpsBrush brush, double opacity, Affine total, Action<DrawingGraphics, Brush> paint, Func<GraphicsPath?> area, out string reason)
    {
        reason = string.Empty;
        var brushOpacity = Clamp01(brush.Opacity);
        if (brush is XpsGradientBrush gradient)
        {
            if (_vector is { NativeGradients: false })
            {
                return _vector.BandedGradients && TryPaintBanded(gradient, opacity * brushOpacity, total, paint, area, out reason);
            }

            using var native = VectorGradient(gradient, opacity * brushOpacity, total, out var nothing, out reason);
            if (nothing)
            {
                return true;
            }

            if (native is null)
            {
                return false;
            }

            paint(_graphics, native);
            return true;
        }

        if (brush is XpsImageBrush imageBrush)
        {
            var image = ResolveImage(imageBrush);
            if (image is null)
            {
                return true; // not there: said already
            }

            // an EMF has no image pattern but has hatch brushes: the tile of a hatch is written as the hatch (a WMF writes a brush like that as a bitmap, which scales with the page and is worse than the tiles)
            var pattern = _vector is { NativePatterns: false } ? (_vector.Format == XpsImageSaveFormat.Emf ? HatchOfTile(imageBrush, image) : null) : VectorImagePattern(imageBrush, image, out reason);
            if (_vector is { NativePatterns: false })
            {
                reason = "the format has no image pattern";
            }

            if (pattern is not null)
            {
                using (pattern)
                {
                    // a pattern has no opacity: the group has
                    LayerScope layer = default;
                    try
                    {
                        if (opacity * brushOpacity < 1.0 && !LayerScope.TryBegin(
                            _graphics, _budget, new LayerOptions { Opacity = (float)(opacity * brushOpacity) }, RenderClip.Pixels(_graphics), null, out layer))
                        {
                            Note(XpsRenderDiagnosticCodes.OpacityApproximated, "layers", "The page has more layers than can be drawn: the opacity of an image brush was left out.");
                        }

                        paint(_graphics, pattern);
                    }
                    finally
                    {
                        layer.Dispose();
                    }
                }

                return true;
            }

            // placed with a clip, once for each tile
            var bitmap = image.Whole;
            var viewbox = imageBrush.Viewbox;
            var imageWidth = image.Width * 96.0 / image.DpiX;
            var imageHeight = image.Height * 96.0 / image.DpiY;
            var handled = TryReplayTiles(
                imageBrush.Viewport, viewbox, imageBrush.TileMode, imageBrush.Transform, opacity * brushOpacity, total, area,
                enter: () => true,
                draw: _ => _graphics.DrawImage(bitmap, new RectangleF(0, 0, (float)imageWidth, (float)imageHeight), new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel));
            if (!handled)
            {
                reason = "the image is tiled more than " + MaxReplayTiles + " times and cannot be a pattern (" + reason + ")";
            }

            return handled;
        }

        reason = "a brush that is not known";
        return false;
    }

    // the decoded image of a brush, with what is wrong with it reported; null when there is none
    private ImageEntry? ResolveImage(XpsImageBrush brush)
    {
        if (!_res.ImagesEnabled)
        {
            Note(XpsRenderDiagnosticCodes.BrushNotDrawn, "ImageBrush", "An image brush was not drawn: image rendering is switched off (RenderImages).");
            return null;
        }

        var image = _res.Images.Get(brush.ImageSource, _res.Page);
        if (image.Problem is not null)
        {
            Note(XpsRenderDiagnosticCodes.ImageUnavailable, ImageCache.ReferenceOf(brush.ImageSource, out _), image.Problem + " The brushes that use it were not drawn.");
            return null;
        }

        if (image.ProfileIgnored)
        {
            Note(XpsRenderDiagnosticCodes.ImageApproximated, "profile", "An image came with a colour profile (ColorConvertedBitmap) that was not applied: it is drawn as it is stored.");
        }

        return image;
    }
}
