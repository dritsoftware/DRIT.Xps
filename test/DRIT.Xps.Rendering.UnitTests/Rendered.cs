using DRIT.Drawing.Colors;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>A page rendered to PNG and decoded again, so a test can look at pixels and at what the renderer reported.</summary>
internal sealed class Rendered : IDisposable
{
    private Rendered(byte[] png, Bitmap bitmap, XpsRenderDiagnostics diagnostics)
    {
        Png = png;
        Bitmap = bitmap;
        Diagnostics = diagnostics;
    }

    internal byte[] Png { get; }

    internal Bitmap Bitmap { get; }

    internal XpsRenderDiagnostics Diagnostics { get; }

    internal int Width => Bitmap.Width;

    internal int Height => Bitmap.Height;

    /// <summary>Renders page <paramref name="pageIndex"/> of <paramref name="package"/> <paramref name="width"/> pixels wide.</summary>
    internal static Rendered Page(XpsPackage package, int width, int pageIndex = 0, Action<XpsImageSaveOptions>? configure = null)
    {
        var diagnostics = new XpsRenderDiagnostics();
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = width, PageIndex = pageIndex, Diagnostics = diagnostics };
        configure?.Invoke(options);
        var png = package.RenderToImage(options);
        return new Rendered(png, new Bitmap(new MemoryStream(png)), diagnostics);
    }

    /// <summary>A one-page package that <paramref name="build"/> fills, rendered at <paramref name="scale"/> pixels per XPS unit.</summary>
    internal static Rendered Of(Action<XpsFixedPageVisualTree> build, double pageWidth = 100, double pageHeight = 50, int scale = 1)
    {
        var package = SyntheticPages.Package(build, pageWidth, pageHeight);
        return Page(package, (int)(pageWidth * scale));
    }

    internal Color At(int x, int y) => Bitmap.GetPixel(x, y);

    internal bool IsWhite(int x, int y, int tolerance = 0)
    {
        var c = At(x, y);
        return c.A == 255 && c.R >= 255 - tolerance && c.G >= 255 - tolerance && c.B >= 255 - tolerance;
    }

    internal bool Is(int x, int y, byte r, byte g, byte b, int tolerance = 0)
    {
        var c = At(x, y);
        return c.A == 255 && Math.Abs(c.R - r) <= tolerance && Math.Abs(c.G - g) <= tolerance && Math.Abs(c.B - b) <= tolerance;
    }

    /// <summary>The number of pixels that are not white (alpha-aware: a transparent pixel counts as white).</summary>
    internal int InkCount(int left = 0, int top = 0, int? width = null, int? height = null)
    {
        var w = width ?? Width - left;
        var h = height ?? Height - top;
        var count = 0;
        for (var y = top; y < top + h; y++)
        {
            for (var x = left; x < left + w; x++)
            {
                var c = At(x, y);
                if (c.A > 0 && (c.R < 250 || c.G < 250 || c.B < 250))
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>The covered area in pixels of an image of black ink on white: the sum of the darkness of all pixels (an anti-aliased edge counts by its coverage).</summary>
    internal double Coverage()
    {
        var sum = 0.0;
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var c = At(x, y);
                sum += (255 - c.R) / 255.0 * (c.A / 255.0);
            }
        }

        return sum;
    }

    /// <summary>The bounding box of the pixels that are not white, or <see langword="null"/> for a blank image.</summary>
    internal (int Left, int Top, int Right, int Bottom)? InkBounds()
    {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var c = At(x, y);
                if (c.A > 0 && (c.R < 250 || c.G < 250 || c.B < 250))
                {
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        return right < 0 ? null : (left, top, right, bottom);
    }

    public void Dispose() => Bitmap.Dispose();
}
