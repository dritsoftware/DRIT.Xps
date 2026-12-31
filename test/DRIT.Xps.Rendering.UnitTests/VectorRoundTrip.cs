using DRIT.Drawing;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>Renders a page to SVG or EMF, rasterizes the result again with <c>DRIT.Drawing</c> and measures how far it is from the direct raster rendering.</summary>
internal static class VectorRoundTrip
{
    internal static byte[] Render(XpsPackage package, XpsImageSaveFormat format, int width, XpsRenderDiagnostics? diagnostics = null, int pageIndex = 0, int fallbackDpi = 150) =>
        package.RenderToImage(new XpsImageSaveOptions(format) { Width = width, PageIndex = pageIndex, Diagnostics = diagnostics, RasterFallbackDpi = fallbackDpi });

    /// <summary>The bytes of an SVG or EMF drawn on a white bitmap of <paramref name="width"/> x <paramref name="height"/>.</summary>
    internal static Bitmap Rasterize(byte[] bytes, XpsImageSaveFormat format, int width, int height)
    {
        using var stream = new MemoryStream(bytes);
        if (format == XpsImageSaveFormat.Svg)
        {
            using var svg = new SvgImage(stream);
            using var drawn = svg.RenderToBitmap(width, height);
            return OnWhite(drawn);
        }

        using var metafile = new Metafile(stream);
        var bitmap = new Bitmap(width, height);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(DRIT.Drawing.Colors.Color.White);
            g.DrawImage(metafile, new DRIT.Drawing.Geometry.RectangleF(0, 0, width, height));
        }

        return bitmap;
    }

    /// <summary>The record types of an EMF in order (the header is 1, the end is 14, EMR_SELECTCLIPPATH is 67, EMR_ALPHABLEND is 114, EMR_COMMENT is 70).</summary>
    internal static List<uint> EmfRecordTypes(byte[] emf)
    {
        var types = new List<uint>();
        for (var pos = 0; pos + 8 <= emf.Length;)
        {
            var type = BitConverter.ToUInt32(emf, pos);
            var size = BitConverter.ToUInt32(emf, pos + 4);
            types.Add(type);
            if (size < 8 || type == 14) break;
            pos += (int)size;
        }

        return types;
    }

    private static Bitmap OnWhite(Bitmap source)
    {
        var bitmap = new Bitmap(source.Width, source.Height);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(DRIT.Drawing.Colors.Color.White);
        g.DrawImage(source, 0, 0);
        return bitmap;
    }

    /// <summary>
    /// The share of pixels that differ by more than <paramref name="threshold"/> levels in some channel even after a one pixel tolerance (a pixel is equal when a pixel of its 3 x 3 neighbourhood in the other image is equal
    /// within the threshold), measured both ways, the larger share kept: the measure of <c>tools/rendering/compare.py</c>.
    /// </summary>
    internal static double TolerantDifference(Bitmap a, Bitmap b, int threshold = 48)
    {
        if (a.Width != b.Width || a.Height != b.Height) return 1.0;
        var pa = Pixels(a);
        var pb = Pixels(b);
        return Math.Max(OneWay(pa, pb, a.Width, a.Height, threshold), OneWay(pb, pa, a.Width, a.Height, threshold));
    }

    private static byte[] Pixels(Bitmap bitmap)
    {
        var pixels = new byte[bitmap.Width * bitmap.Height * 3];
        var i = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var c = bitmap.GetPixel(x, y);
                pixels[i++] = c.R;
                pixels[i++] = c.G;
                pixels[i++] = c.B;
            }
        }

        return pixels;
    }

    private static double OneWay(byte[] a, byte[] b, int width, int height, int threshold)
    {
        var different = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var o = (y * width + x) * 3;
                var found = false;
                for (var dy = -1; dy <= 1 && !found; dy++)
                {
                    var yy = y + dy;
                    if (yy < 0 || yy >= height) continue;
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var xx = x + dx;
                        if (xx < 0 || xx >= width) continue;
                        var p = (yy * width + xx) * 3;
                        if (Math.Abs(a[o] - b[p]) <= threshold && Math.Abs(a[o + 1] - b[p + 1]) <= threshold && Math.Abs(a[o + 2] - b[p + 2]) <= threshold)
                        {
                            found = true;
                            break;
                        }
                    }
                }

                if (!found) different++;
            }
        }

        return different / (double)(width * height);
    }
}
