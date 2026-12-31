using System;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// Which part of a page is rendered and how large the image is. All lengths of the page are in XPS units (1/96 inch); the image size follows the rules of
/// <c>ImageSaveOptions</c> of <c>DRIT.Pdf</c>: a width gives the height by the aspect ratio, a width and a height fit the page inside the box, neither uses the resolution.
/// </summary>
internal readonly struct PageLayout
{
    private PageLayout(double left, double top, double width, double height, int pixelWidth, int pixelHeight)
    {
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
    }

    /// <summary>The rendered part of the page.</summary>
    internal double Left { get; }

    internal double Top { get; }

    internal double Width { get; }

    internal double Height { get; }

    internal int PixelWidth { get; }

    internal int PixelHeight { get; }

    internal double ScaleX => PixelWidth / Width;

    internal double ScaleY => PixelHeight / Height;

    /// <summary>The size of the page in XPS units, for a page whose size was read; refuses a page without a usable size.</summary>
    internal static (double Width, double Height) PageSize(XpsFixedPage page)
    {
        if (!IsUsable(page.Width) || !IsUsable(page.Height))
        {
            throw new InvalidOperationException("The page has no usable size (" + page.Width + " x " + page.Height + ").");
        }

        return (page.Width, page.Height);
    }

    private static bool IsUsable(double value) => value > 0 && !double.IsInfinity(value) && value < 1e7;

    /// <summary>
    /// The part of the page that <paramref name="box"/> selects: the whole page when the page has no such box or when the box lies outside the page.
    /// <paramref name="boxUsed"/> is false when the box was asked for and the whole page was taken instead.
    /// </summary>
    internal static (double Left, double Top, double Width, double Height) Region(double pageWidth, double pageHeight, XpsPageBox box, XpsRect? rect, out bool boxUsed)
    {
        boxUsed = true;
        if (box == XpsPageBox.Page)
        {
            return (0, 0, pageWidth, pageHeight);
        }

        if (rect is XpsRect r)
        {
            var left = Math.Max(0, r.Left);
            var top = Math.Max(0, r.Top);
            var right = Math.Min(pageWidth, r.Right);
            var bottom = Math.Min(pageHeight, r.Bottom);
            if (right > left && bottom > top)
            {
                return (left, top, right - left, bottom - top);
            }
        }

        boxUsed = false;
        return (0, 0, pageWidth, pageHeight);
    }

    /// <summary>Computes the image size for a region and checks it against <see cref="XpsImageSaveOptions.MaxPixels"/> before anything is allocated.</summary>
    internal static PageLayout Compute((double Left, double Top, double Width, double Height) region, XpsImageSaveOptions options)
    {
        double pixelWidth, pixelHeight;
        if (options.Width > 0 && options.Height > 0)
        {
            var fit = Math.Min(options.Width / region.Width, options.Height / region.Height);
            pixelWidth = Math.Round(region.Width * fit, MidpointRounding.AwayFromZero);
            pixelHeight = Math.Round(region.Height * fit, MidpointRounding.AwayFromZero);
        }
        else if (options.Width > 0)
        {
            pixelWidth = options.Width;
            pixelHeight = Math.Round(options.Width * region.Height / region.Width, MidpointRounding.AwayFromZero);
        }
        else if (options.Height > 0)
        {
            pixelHeight = options.Height;
            pixelWidth = Math.Round(options.Height * region.Width / region.Height, MidpointRounding.AwayFromZero);
        }
        else
        {
            var scale = options.Dpi / 96.0;
            pixelWidth = Math.Round(region.Width * scale, MidpointRounding.AwayFromZero);
            pixelHeight = Math.Round(region.Height * scale, MidpointRounding.AwayFromZero);
        }

        pixelWidth = Math.Max(1, pixelWidth);
        pixelHeight = Math.Max(1, pixelHeight);

        if (pixelWidth > int.MaxValue || pixelHeight > int.MaxValue || pixelWidth * pixelHeight > options.MaxPixels)
        {
            throw new ArgumentException(
                "The image would be " + pixelWidth.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " x " + pixelHeight.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                + " pixels, more than MaxPixels (" + options.MaxPixels + "). Ask for a smaller size or raise the limit.",
                nameof(options));
        }

        return new PageLayout(region.Left, region.Top, region.Width, region.Height, (int)pixelWidth, (int)pixelHeight);
    }
}
