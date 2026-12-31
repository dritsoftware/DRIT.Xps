using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using DRIT.Drawing;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model.Graphics;
using DrawingGraphics = DRIT.Drawing.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// Visual brushes. On a bitmap the visual is drawn once into a tile bitmap at the size the tile has on the device and the tile is then used like the image of an
/// image brush (the same sampler, so the tile modes, the brush transform and the edges are exactly those of image brushes). On a vector target (a recording
/// <see cref="RecordingGraphics"/>) the visual is replayed once per tile inside a clip, which keeps it vector, as long as there are at most
/// <see cref="MaxReplayTiles"/> tiles; more tiles fall back to the tile bitmap.
/// </summary>
internal sealed partial class DrawingVisitor
{
    /// <summary>The most tiles that are replayed on a vector target; beyond it the brush is drawn from a tile bitmap.</summary>
    internal const int MaxReplayTiles = 256;

    /// <summary>The largest side of a tile bitmap in pixels.</summary>
    internal const int MaxTileSide = 4096;

    /// <summary>The most pixels a tile bitmap has.</summary>
    internal const long MaxTilePixels = 16_000_000;

    /// <summary>How many visual brushes may be inside each other (the visual of a brush has a brush with a visual ...).</summary>
    internal const int MaxVisualBrushDepth = 8;

    private const int MaxCachedTiles = 8;
    private const long MaxCachedTileBytes = 128L * 1024 * 1024;

    private readonly Dictionary<(XpsVisualBrush Brush, int Width, int Height), ImageEntry> _tiles = new();
    private long _tileBytes;

    private sealed class NothingSampler : IBrushSampler
    {
        internal static readonly NothingSampler Instance = new();

        public bool IsUsable => false;

        public void Sample(int x, int y, out float b, out float g, out float r, out float a) => b = g = r = a = 0;
    }

    private static bool Finite(XpsRect r) =>
        !(double.IsNaN(r.Left) || double.IsNaN(r.Top) || double.IsNaN(r.Width) || double.IsNaN(r.Height)
          || Math.Abs(r.Left) > Affine.Limit || Math.Abs(r.Top) > Affine.Limit || Math.Abs(r.Width) > Affine.Limit || Math.Abs(r.Height) > Affine.Limit);

    // false (and a note) when the visual of the brush leads back to the brush or the brushes are nested too deep
    private bool CanEnter(XpsVisualBrush brush)
    {
        if (_activeVisuals.Contains(brush.Visual!) || _visualDepth >= MaxVisualBrushDepth)
        {
            Note(XpsRenderDiagnosticCodes.BrushNotDrawn, "VisualBrush", "A visual brush whose visual uses a visual brush that leads back to it, or that is nested in more than " + MaxVisualBrushDepth + " visual brushes, was not drawn.");
            return false;
        }

        return true;
    }

    // ---- the tile bitmap -------------------------------------------------------------------------------------------------

    /// <summary>
    /// The sampler of a visual brush (<see langword="null"/> when it cannot be drawn: the reason is noted; one that is not usable paints nothing).
    /// </summary>
    private IBrushSampler? VisualSampler(XpsVisualBrush brush, Affine total)
    {
        var visual = brush.Visual;
        if (visual is null)
        {
            return NothingSampler.Instance; // no visual: the tile is empty
        }

        var viewport = brush.Viewport;
        var viewbox = brush.Viewbox;
        if (!(viewport.Width > 0) || !(viewport.Height > 0) || !(viewbox.Width > 0) || !(viewbox.Height > 0) || !Finite(viewport) || !Finite(viewbox))
        {
            return NothingSampler.Instance;
        }

        var local = brush.Transform is { } t && !t.Matrix.IsIdentity ? Affine.From(t.Matrix) : Affine.Identity;
        var deviceFromBrush = Affine.Compose(local, total);
        if (!deviceFromBrush.IsUsable)
        {
            return NothingSampler.Instance;
        }

        if (!CanEnter(brush))
        {
            return null;
        }

        // the size of the tile on the device: the lengths of the images of the viewport's sides
        var lengthX = viewport.Width * Math.Sqrt(deviceFromBrush.M11 * deviceFromBrush.M11 + deviceFromBrush.M12 * deviceFromBrush.M12);
        var lengthY = viewport.Height * Math.Sqrt(deviceFromBrush.M21 * deviceFromBrush.M21 + deviceFromBrush.M22 * deviceFromBrush.M22);
        var width = (int)Math.Min(MaxTileSide, Math.Max(4, Math.Ceiling(lengthX - 1e-6)));
        var height = (int)Math.Min(MaxTileSide, Math.Max(4, Math.Ceiling(lengthY - 1e-6)));
        if ((long)width * height > MaxTilePixels)
        {
            var shrink = Math.Sqrt((double)MaxTilePixels / ((double)width * height));
            width = Math.Max(4, (int)(width * shrink));
            height = Math.Max(4, (int)(height * shrink));
            Note(XpsRenderDiagnosticCodes.BrushApproximated, "tile", "A visual brush has a tile larger than " + MaxTilePixels + " pixels on the device: the tile was drawn at a lower resolution.");
        }
        else if (lengthX > MaxTileSide || lengthY > MaxTileSide)
        {
            Note(XpsRenderDiagnosticCodes.BrushApproximated, "tile", "A visual brush has a tile more than " + MaxTileSide + " pixels wide or high on the device: the tile was drawn at a lower resolution.");
        }

        if (!_tiles.TryGetValue((brush, width, height), out var entry))
        {
            entry = RenderTile(brush, visual, width, height);
            if (_tiles.Count >= MaxCachedTiles || _tileBytes + entry.Size > MaxCachedTileBytes)
            {
                _tiles.Clear();
                _tileBytes = 0;
            }

            _tiles[(brush, width, height)] = entry;
            _tileBytes += entry.Size;
        }

        // the tile is an image whose pixels are 1/scale viewbox units: its viewbox is the whole of it
        var image = new XpsImageBrush
        {
            Viewport = viewport,
            ViewportUnits = brush.ViewportUnits,
            Viewbox = new XpsRect(0, 0, viewbox.Width, viewbox.Height),
            TileMode = brush.TileMode,
            Transform = brush.Transform,
        };
        return new ImageBrushSampler(image, entry, total) { Smooth = !IsPixelAligned(deviceFromBrush, viewport, lengthX, lengthY, width, height) };
    }

    // A tile that lies on the pixel grid (a whole number of pixels wide and high, not turned, starting on a pixel edge) is copied pixel for pixel: interpolating
    // between its pixels would blur what the visual drew crisply. Any other placement is interpolated.
    private static bool IsPixelAligned(Affine deviceFromBrush, XpsRect viewport, double lengthX, double lengthY, int width, int height)
    {
        const double Tolerance = 1e-4;
        if (Math.Abs(lengthX - width) > Tolerance || Math.Abs(lengthY - height) > Tolerance)
        {
            return false;
        }

        if (Math.Abs(deviceFromBrush.M12) > Tolerance * Math.Abs(deviceFromBrush.M11) || Math.Abs(deviceFromBrush.M21) > Tolerance * Math.Abs(deviceFromBrush.M22))
        {
            return false;
        }

        var (x, y) = deviceFromBrush.Apply(viewport.Left, viewport.Top);
        return Math.Abs(x - Math.Round(x)) < Tolerance && Math.Abs(y - Math.Round(y)) < Tolerance;
    }

    // the visual drawn into a bitmap of width x height pixels that shows the viewbox; premultiplied pixels as an image entry
    private ImageEntry RenderTile(XpsVisualBrush brush, XpsVisualNode visual, int width, int height)
    {
        var viewbox = brush.Viewbox;
        var toTile = Affine.Compose(Affine.Translation(-viewbox.Left, -viewbox.Top), Affine.Scaling(width / viewbox.Width, height / viewbox.Height));
        using var bitmap = new Bitmap(width, height);
        using (var g = DrawingGraphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using (var matrix = toTile.ToMatrix())
            {
                g.Transform = matrix;
            }

            _activeVisuals.Add(visual);
            _visualDepth++;
            try
            {
                var inner = new DrawingVisitor(g, _res, _pageIndex, _diagnostics, _cancellation, _budget, _activeVisuals, _visualDepth);
                inner.Draw(visual, toTile, 1.0);
            }
            finally
            {
                _visualDepth--;
                _activeVisuals.Remove(visual);
            }

            g.Flush();
        }

        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var pixels = new byte[width * 4 * height];
        try
        {
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, y * width * 4, width * 4);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = pixels[i + 3];
            if (a != 255)
            {
                pixels[i] = (byte)((pixels[i] * a + 127) / 255);
                pixels[i + 1] = (byte)((pixels[i + 1] * a + 127) / 255);
                pixels[i + 2] = (byte)((pixels[i + 2] * a + 127) / 255);
            }
        }

        var dpiX = 96.0 * width / viewbox.Width;
        var dpiY = 96.0 * height / viewbox.Height;
        return ImageEntry.Decoded(width, height, dpiX, dpiY, pixels, false);
    }

    // ---- replay on a vector target -----------------------------------------------------------------------------------------

    /// <summary>
    /// Fills <paramref name="area"/> (in the coordinates of the element) with the visual of the brush replayed once per tile. False when this cannot be done (too
    /// many tiles): the caller then draws the brush from a tile bitmap.
    /// </summary>
    private bool TryReplayVisual(XpsVisualBrush brush, double opacity, Affine total, Func<GraphicsPath?> area)
    {
        var visual = brush.Visual;
        if (visual is null)
        {
            return true; // paints nothing
        }

        return TryReplayTiles(
            brush.Viewport, brush.Viewbox, brush.TileMode, brush.Transform, opacity, total, area,
            enter: () => CanEnter(brush),
            draw: visualTotal =>
            {
                _activeVisuals.Add(visual);
                _visualDepth++;
                try
                {
                    Draw(visual, visualTotal, 1.0);
                }
                finally
                {
                    _visualDepth--;
                    _activeVisuals.Remove(visual);
                }
            });
    }

    /// <summary>
    /// Draws what <paramref name="draw"/> draws in the coordinates of the viewbox once for every tile of a brush that the area touches, each time clipped to the area and to its tile (a
    /// tile of a flipped axis mirrored on every other tile). <paramref name="draw"/> is called with the graphics set up for the viewbox coordinates and gets the transform from them to
    /// the device. False when there are too many tiles (the caller does something else); true when it has drawn or when there is nothing to draw.
    /// </summary>
    private bool TryReplayTiles(
        XpsRect viewport, XpsRect viewbox, XpsTileMode mode, XpsMatrixTransform? brushTransform, double opacity, Affine total, Func<GraphicsPath?> area,
        Func<bool> enter, Action<Affine> draw)
    {
        if (!(viewport.Width > 0) || !(viewport.Height > 0) || !(viewbox.Width > 0) || !(viewbox.Height > 0) || !Finite(viewport) || !Finite(viewbox))
        {
            return true; // paints nothing
        }

        var local = brushTransform is { } t && !t.Matrix.IsIdentity ? Affine.From(t.Matrix) : Affine.Identity;
        if (!Affine.Compose(local, total).IsUsable || !local.TryInvert(out var brushFromElement))
        {
            return true;
        }

        using var shape = area();
        if (shape is null || shape.PointCount == 0)
        {
            return true;
        }

        // the tiles that the area touches: its bounds in the space of the brush, in units of the viewport
        int i0 = 0, i1 = 0, j0 = 0, j1 = 0;
        if (mode != XpsTileMode.None)
        {
            var bounds = shape.GetBounds();
            var corners = new[]
            {
                brushFromElement.Apply(bounds.Left, bounds.Top), brushFromElement.Apply(bounds.Right, bounds.Top),
                brushFromElement.Apply(bounds.Right, bounds.Bottom), brushFromElement.Apply(bounds.Left, bounds.Bottom),
            };
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var (x, y) in corners)
            {
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }

            var fi0 = Math.Floor((minX - viewport.Left) / viewport.Width);
            // the last tile is the one that holds the far edge, not the one that starts on it
            var fi1 = Math.Max(fi0, Math.Ceiling((maxX - viewport.Left) / viewport.Width) - 1);
            var fj0 = Math.Floor((minY - viewport.Top) / viewport.Height);
            var fj1 = Math.Max(fj0, Math.Ceiling((maxY - viewport.Top) / viewport.Height) - 1);
            if (double.IsNaN(fi0 + fi1 + fj0 + fj1) || (fi1 - fi0 + 1) * (fj1 - fj0 + 1) > MaxReplayTiles)
            {
                return false;
            }

            i0 = (int)fi0;
            i1 = (int)fi1;
            j0 = (int)fj0;
            j1 = (int)fj1;
        }

        if (!enter())
        {
            return true;
        }

        var flipX = mode == XpsTileMode.FlipX || mode == XpsTileMode.FlipXY;
        var flipY = mode == XpsTileMode.FlipY || mode == XpsTileMode.FlipXY;
        var sx = viewport.Width / viewbox.Width;
        var sy = viewport.Height / viewbox.Height;

        LayerScope layer = default;
        try
        {
            if (opacity < 1.0)
            {
                // the tiles are one object: with an opacity they are a group
                var options = new LayerOptions { Opacity = (float)opacity };
                if (!LayerScope.TryBegin(_graphics, _budget, options, RenderClip.Pixels(_graphics), null, out layer))
                {
                    Note(XpsRenderDiagnosticCodes.OpacityApproximated, "layers", "The page has more layers than can be drawn: the opacity of a brush was applied to each tile.");
                }
            }

            for (var j = j0; j <= j1; j++)
            {
                for (var i = i0; i <= i1; i++)
                {
                    _cancellation.ThrowIfCancellationRequested();
                    var tileLeft = viewport.Left + i * viewport.Width;
                    var tileTop = viewport.Top + j * viewport.Height;
                    var mirrorX = flipX && Math.Abs(i % 2) == 1;
                    var mirrorY = flipY && Math.Abs(j % 2) == 1;

                    // viewbox -> brush space: the viewbox to the tile, mirrored on every other tile of a flipped axis
                    var visualToBrush = Affine.Compose(
                        Affine.Compose(Affine.Translation(-viewbox.Left, -viewbox.Top), Affine.Scaling(mirrorX ? -sx : sx, mirrorY ? -sy : sy)),
                        Affine.Translation(tileLeft + (mirrorX ? viewport.Width : 0), tileTop + (mirrorY ? viewport.Height : 0)));
                    var visualToElement = Affine.Compose(visualToBrush, local);
                    var visualTotal = Affine.Compose(visualToElement, total);
                    if (!visualTotal.IsUsable)
                    {
                        continue;
                    }

                    var state = _graphics.Save();
                    try
                    {
                        // the clip is in the coordinates of the element (the ones the graphics has now): the shape, then the tile
                        _graphics.SetClip(shape, CombineMode.Intersect);

                        var p0 = local.Apply(tileLeft, tileTop);
                        var p1 = local.Apply(tileLeft + viewport.Width, tileTop);
                        var p2 = local.Apply(tileLeft + viewport.Width, tileTop + viewport.Height);
                        var p3 = local.Apply(tileLeft, tileTop + viewport.Height);
                        using (var tile = new GraphicsPath(
                            new[] { new PointF((float)p0.X, (float)p0.Y), new PointF((float)p1.X, (float)p1.Y), new PointF((float)p2.X, (float)p2.Y), new PointF((float)p3.X, (float)p3.Y) },
                            new byte[] { 0, 1, 1, 1 | 128 },
                            FillMode.Alternate))
                        {
                            _graphics.SetClip(tile, CombineMode.Intersect);
                        }

                        using (var matrix = visualToElement.ToMatrix())
                        {
                            _graphics.MultiplyTransform(matrix, MatrixOrder.Prepend);
                        }

                        draw(visualTotal);
                    }
                    finally
                    {
                        _graphics.Restore(state);
                    }
                }
            }
        }
        finally
        {
            layer.Dispose();
        }

        return true;
    }
}
