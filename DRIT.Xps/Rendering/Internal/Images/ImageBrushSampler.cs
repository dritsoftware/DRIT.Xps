using System;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// What colour an <c>ImageBrush</c> gives at a device pixel. The brush maps the viewbox (a region of the image in 1/96 inch of the image's own resolution) to the
/// viewport (a tile in brush space; the brush transform and the element's transform take brush space to the device); the tile mode repeats, mirrors or does not
/// repeat the tile. All of that is one affine mapping from a device point to a point of the tile, followed by folding the tile coordinates, so a tile of a billion
/// pixels or of a billionth costs the same as any other: nothing is built per tile. Colours are interpolated bilinearly on a version of the image that is reduced
/// to about the size it is drawn at, and pixels on the edge of the tile or of the image are the average of 16 samples, which anti-aliases them.
/// </summary>
internal sealed class ImageBrushSampler : IBrushSampler
{
    private readonly ImageEntry _image;
    private readonly XpsTileMode _mode;
    private readonly bool _flipX;
    private readonly bool _flipY;
    private readonly double _axx, _axy, _cx; // tile x coordinate = _axx * X + _axy * Y + _cx
    private readonly double _ayx, _ayy, _cy;
    private readonly double _vbLeft, _vbTop, _vbWidth, _vbHeight;
    private readonly double _scaleX, _scaleY; // image pixels per unit of viewbox
    private readonly double _marginTileX, _marginTileY; // half a device pixel, in tile units
    private readonly double _marginPixelX, _marginPixelY; // half a device pixel, in image pixels
    private readonly MipLevel _level = null!;
    private readonly double _levelX, _levelY; // level pixels per image pixel
    private readonly bool _wrapX, _wrapY; // the interpolation wraps around at the edge of the image (a repeated tile that is the whole image)

    /// <summary>Interpolate between the four nearest pixels (otherwise the nearest pixel is taken).</summary>
    internal bool Smooth { get; set; } = true;

    /// <param name="brush">The brush.</param>
    /// <param name="image">Its decoded image.</param>
    /// <param name="deviceFromElement">The transform from the coordinate space of the element that is filled to the device.</param>
    internal ImageBrushSampler(XpsImageBrush brush, ImageEntry image, Affine deviceFromElement)
    {
        _image = image;
        _mode = brush.TileMode;
        _flipX = _mode == XpsTileMode.FlipX || _mode == XpsTileMode.FlipXY;
        _flipY = _mode == XpsTileMode.FlipY || _mode == XpsTileMode.FlipXY;

        var viewport = brush.Viewport;
        var viewbox = brush.Viewbox;
        if (!(viewport.Width > 0) || !(viewport.Height > 0) || !(viewbox.Width > 0) || !(viewbox.Height > 0))
        {
            return; // nothing to show: IsUsable stays false
        }

        var local = brush.Transform is { } t && !t.Matrix.IsIdentity ? Affine.From(t.Matrix) : Affine.Identity;
        var deviceFromBrush = Affine.Compose(local, deviceFromElement);
        if (!deviceFromBrush.IsUsable)
        {
            return;
        }

        // brush space from the device: the inverse (row vector convention: x' = x * M11 + y * M21 + Dx)
        var det = deviceFromBrush.Determinant;
        var i11 = deviceFromBrush.M22 / det;
        var i12 = -deviceFromBrush.M12 / det;
        var i21 = -deviceFromBrush.M21 / det;
        var i22 = deviceFromBrush.M11 / det;
        var idx = (deviceFromBrush.M21 * deviceFromBrush.Dy - deviceFromBrush.M22 * deviceFromBrush.Dx) / det;
        var idy = (deviceFromBrush.M12 * deviceFromBrush.Dx - deviceFromBrush.M11 * deviceFromBrush.Dy) / det;

        // tile coordinates: ((bx - viewport.Left) / viewport.Width, ...) with bx = X * i11 + Y * i21 + idx, by = X * i12 + Y * i22 + idy
        _axx = i11 / viewport.Width;
        _axy = i21 / viewport.Width;
        _cx = (idx - viewport.Left) / viewport.Width;
        _ayx = i12 / viewport.Height;
        _ayy = i22 / viewport.Height;
        _cy = (idy - viewport.Top) / viewport.Height;

        _vbLeft = viewbox.Left;
        _vbTop = viewbox.Top;
        _vbWidth = viewbox.Width;
        _vbHeight = viewbox.Height;
        _scaleX = image.DpiX / 96.0;
        _scaleY = image.DpiY / 96.0;

        // A tile that is the whole image and is repeated along an axis (not mirrored along it) is a texture that wraps: the pixels beyond its edge are the ones at
        // the opposite edge, so the interpolation at the edge blends with them, as WPF does. In every other case the edge pixels are repeated.
        var wholeImage = Math.Abs(_vbLeft) < 0.01 && Math.Abs(_vbTop) < 0.01
            && Math.Abs(_vbWidth * _scaleX - image.Width) < 0.01 * Math.Max(1, image.Width) && Math.Abs(_vbHeight * _scaleY - image.Height) < 0.01 * Math.Max(1, image.Height);
        _wrapX = wholeImage && (_mode == XpsTileMode.Tile || _mode == XpsTileMode.FlipY);
        _wrapY = wholeImage && (_mode == XpsTileMode.Tile || _mode == XpsTileMode.FlipX);

        _marginTileX = (Math.Abs(_axx) + Math.Abs(_axy)) * 0.5;
        _marginTileY = (Math.Abs(_ayx) + Math.Abs(_ayy)) * 0.5;

        // image pixels per device pixel along each device axis
        var dpxdX = _vbWidth * _scaleX * _axx;
        var dpxdY = _vbWidth * _scaleX * _axy;
        var dpydX = _vbHeight * _scaleY * _ayx;
        var dpydY = _vbHeight * _scaleY * _ayy;
        _marginPixelX = (Math.Abs(dpxdX) + Math.Abs(dpxdY)) * 0.5;
        _marginPixelY = (Math.Abs(dpydX) + Math.Abs(dpydY)) * 0.5;

        // the size the image is drawn at decides which reduced version is sampled: about one image pixel per device pixel
        var footprint = Math.Max(Math.Sqrt(dpxdX * dpxdX + dpydX * dpydX), Math.Sqrt(dpxdY * dpxdY + dpydY * dpydY));
        var level = 0;
        if (footprint >= 2 && !double.IsInfinity(footprint))
        {
            level = Math.Min(image.LevelCount - 1, (int)Math.Floor(Math.Log(footprint, 2)));
        }

        _level = image.Level(level);
        _levelX = (double)_level.Width / image.Width;
        _levelY = (double)_level.Height / image.Height;
        IsUsable = true;
    }

    /// <summary>False when the brush shows nothing at all (an empty viewport or viewbox, a transform that cannot be inverted).</summary>
    public bool IsUsable { get; }

    /// <summary>
    /// The premultiplied colour (each channel 0 to 255, alpha included) of the brush at the device pixel (<paramref name="x"/>, <paramref name="y"/>); all zero where
    /// the brush is transparent. The pixel is the square from (x, y) to (x + 1, y + 1).
    /// </summary>
    public void Sample(int x, int y, out float b, out float g, out float r, out float a)
    {
        var cx = x + 0.5;
        var cy = y + 0.5;
        var kind = Classify(cx, cy, out var px, out var py);
        if (kind == 0)
        {
            b = g = r = a = 0;
            return;
        }

        if (kind == 1)
        {
            Interpolate(px, py, out b, out g, out r, out a);
            return;
        }

        // on an edge: the average of 16 samples over the pixel
        float sb = 0, sg = 0, sr = 0, sa = 0;
        for (var j = 0; j < 4; j++)
        {
            for (var i = 0; i < 4; i++)
            {
                if (Locate(x + (i + 0.5) / 4, y + (j + 0.5) / 4, out var u, out var v))
                {
                    Interpolate(u, v, out var pb, out var pg, out var pr, out var pa);
                    sb += pb;
                    sg += pg;
                    sr += pr;
                    sa += pa;
                }
            }
        }

        b = sb / 16;
        g = sg / 16;
        r = sr / 16;
        a = sa / 16;
    }

    // 0: the pixel is outside the brush, 1: wholly inside, 2: it may cross an edge of the tile or of the image
    private int Classify(double x, double y, out double px, out double py)
    {
        px = py = 0;
        var tx = _axx * x + _axy * y + _cx;
        var ty = _ayx * x + _ayy * y + _cy;
        var maybe = false;
        if (_mode == XpsTileMode.None)
        {
            if (tx < -_marginTileX || tx > 1 + _marginTileX || ty < -_marginTileY || ty > 1 + _marginTileY)
            {
                return 0;
            }

            maybe = tx < _marginTileX || tx > 1 - _marginTileX || ty < _marginTileY || ty > 1 - _marginTileY;
            tx = Math.Min(1, Math.Max(0, tx));
            ty = Math.Min(1, Math.Max(0, ty));
        }
        else
        {
            tx = Fold(tx, _flipX);
            ty = Fold(ty, _flipY);
        }

        px = (_vbLeft + tx * _vbWidth) * _scaleX;
        py = (_vbTop + ty * _vbHeight) * _scaleY;
        if (px < -_marginPixelX || px > _image.Width + _marginPixelX || py < -_marginPixelY || py > _image.Height + _marginPixelY)
        {
            return 0;
        }

        if (px < _marginPixelX || px > _image.Width - _marginPixelX || py < _marginPixelY || py > _image.Height - _marginPixelY)
        {
            maybe = true;
        }

        // a repeated tile has seams inside the image where the folded coordinate jumps: near one, sample precisely
        if (_mode != XpsTileMode.None)
        {
            var fx = _axx * x + _axy * y + _cx;
            var fy = _ayx * x + _ayy * y + _cy;
            if (Math.Abs(fx - Math.Round(fx)) < _marginTileX || Math.Abs(fy - Math.Round(fy)) < _marginTileY)
            {
                maybe = true;
            }
        }

        return maybe ? 2 : 1;
    }

    // the image pixel coordinates of a device point, or false where the brush is transparent
    private bool Locate(double x, double y, out double px, out double py)
    {
        px = py = 0;
        var tx = _axx * x + _axy * y + _cx;
        var ty = _ayx * x + _ayy * y + _cy;
        if (_mode == XpsTileMode.None)
        {
            if (tx < 0 || tx >= 1 || ty < 0 || ty >= 1)
            {
                return false;
            }
        }
        else
        {
            tx = Fold(tx, _flipX);
            ty = Fold(ty, _flipY);
        }

        px = (_vbLeft + tx * _vbWidth) * _scaleX;
        py = (_vbTop + ty * _vbHeight) * _scaleY;
        return px >= 0 && px <= _image.Width && py >= 0 && py <= _image.Height;
    }

    // a tile coordinate folded into 0..1: repeated, or mirrored on every other tile
    private static double Fold(double t, bool flip)
    {
        var index = Math.Floor(t);
        var f = t - index;
        if (flip && Math.Abs(index % 2) == 1)
        {
            f = 1 - f;
        }

        return f;
    }

    // a pixel index brought into 0..n-1: wrapped around, or the nearest edge pixel
    private static int Index(int i, int n, bool wrap) => wrap ? ((i % n) + n) % n : Math.Min(n - 1, Math.Max(0, i));

    private void Interpolate(double px, double py, out float b, out float g, out float r, out float a)
    {
        var pixels = _level.Pixels;
        var w = _level.Width;
        var h = _level.Height;
        var u = px * _levelX;
        var v = py * _levelY;

        if (!Smooth)
        {
            var nx = Math.Min(w - 1, Math.Max(0, (int)Math.Floor(u)));
            var ny = Math.Min(h - 1, Math.Max(0, (int)Math.Floor(v)));
            var o = (ny * w + nx) * 4;
            b = pixels[o];
            g = pixels[o + 1];
            r = pixels[o + 2];
            a = pixels[o + 3];
            return;
        }

        u -= 0.5;
        v -= 0.5;
        var ix = (int)Math.Floor(u);
        var iy = (int)Math.Floor(v);
        var fx = (float)(u - ix);
        var fy = (float)(v - iy);
        var x0 = Index(ix, w, _wrapX);
        var x1 = Index(ix + 1, w, _wrapX);
        var y0 = Index(iy, h, _wrapY);
        var y1 = Index(iy + 1, h, _wrapY);

        var p00 = (y0 * w + x0) * 4;
        var p10 = (y0 * w + x1) * 4;
        var p01 = (y1 * w + x0) * 4;
        var p11 = (y1 * w + x1) * 4;
        var w00 = (1 - fx) * (1 - fy);
        var w10 = fx * (1 - fy);
        var w01 = (1 - fx) * fy;
        var w11 = fx * fy;
        b = pixels[p00] * w00 + pixels[p10] * w10 + pixels[p01] * w01 + pixels[p11] * w11;
        g = pixels[p00 + 1] * w00 + pixels[p10 + 1] * w10 + pixels[p01 + 1] * w01 + pixels[p11 + 1] * w11;
        r = pixels[p00 + 2] * w00 + pixels[p10 + 2] * w10 + pixels[p01 + 2] * w01 + pixels[p11 + 2] * w11;
        a = pixels[p00 + 3] * w00 + pixels[p10 + 3] * w10 + pixels[p01 + 3] * w01 + pixels[p11 + 3] * w11;
    }
}
