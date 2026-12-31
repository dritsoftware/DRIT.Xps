using System;
using System.IO;
using System.Threading;
using DRIT.Drawing;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Drawing.Vector.Emf;
using DRIT.Drawing.Vector.Svg;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Serialization.GraphicsReader;
using DrawingGraphics = DRIT.Drawing.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>Renders one page: reads its markup, finds the size, draws, encodes.</summary>
internal static class PageRenderer
{
    /// <summary>The resolution an EMF or WMF is written at: its coordinates are whole numbers.</summary>
    internal const int EmfDpi = 600;

    /// <summary>Renders the page that <paramref name="options"/> selects and writes the encoded image to <paramref name="stream"/>.</summary>
    internal static void Render(XpsPackage package, XpsImageSaveOptions options, Stream stream, PackageCaches caches, CancellationToken cancellation)
    {
        options.Validate();
        var page = PageList.Get(package, options.PageIndex, nameof(options));
        cancellation.ThrowIfCancellationRequested();

        var (pageWidth, pageHeight) = PageLayout.PageSize(page);
        var tree = ReadTree(package, page, options.PageIndex, options.Diagnostics);
        var region = Region(tree, pageWidth, pageHeight, options.PageBox, options.PageIndex, options.Diagnostics);
        var layout = PageLayout.Compute(region, options);
        if (ImageEncoder.IsVector(options.Format))
        {
            RenderVector(page, tree, layout, options, stream, caches, cancellation);
            return;
        }

        using var bitmap = new Bitmap(layout.PixelWidth, layout.PixelHeight);
        using (var graphics = DrawingGraphics.FromImage(bitmap))
        {
            graphics.Clear(options.TransparentBackground && ImageEncoder.HasAlpha(options.Format) ? Color.Transparent : Color.White);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            // a pixel is the square [i, i+1) of the page, as in XPS and WPF: shapes lie where their coordinates say (the default of the drawing library puts pixel i at i)
            graphics.PixelOffsetMode = PixelOffsetMode.Half;

            // page units to pixels: the region's corner to the origin, then the scale
            graphics.ScaleTransform((float)layout.ScaleX, (float)layout.ScaleY);
            graphics.TranslateTransform((float)-layout.Left, (float)-layout.Top);
            var total = Affine.Compose(Affine.Translation(-layout.Left, -layout.Top), Affine.Scaling(layout.ScaleX, layout.ScaleY));

            new DrawingVisitor(graphics, new RenderResources(page, caches, options.RenderText, options.RenderImages), options.PageIndex, options.Diagnostics, cancellation).DrawPage(tree, total);
            graphics.Flush();
        }

        cancellation.ThrowIfCancellationRequested();
        ImageEncoder.Save(bitmap, stream, options.Format, options.JpegQuality);
    }

    // the page recorded on a vector image (the canvas is layout.PixelWidth x layout.PixelHeight units, with the resolution that makes it the size of the page), then written
    private static void RenderVector(
        XpsFixedPage page, XpsFixedPageVisualTree tree, PageLayout layout, XpsImageSaveOptions options, Stream stream, PackageCaches caches, CancellationToken cancellation)
    {
        // The canvas pixels are 1/dpi inch, so that an EMF has the size of the page; a fallback bitmap has RasterFallbackDpi. An EMF has whole-number coordinates, so it is written at
        // 600 dpi whatever Width says (a page that would not fit 16-bit coordinates at that resolution is written coarser, down to the size that was asked for); SVG has the size asked for.
        // A WMF has whole numbers too, and 16-bit ones: 30,000 units is its limit as well.
        var scaleX = layout.ScaleX;
        var scaleY = layout.ScaleY;
        var canvasWidth = layout.PixelWidth;
        var canvasHeight = layout.PixelHeight;
        if (options.Format == XpsImageSaveFormat.Emf || options.Format == XpsImageSaveFormat.Wmf)
        {
            var fine = Math.Min(EmfDpi / 96.0, 30000.0 / Math.Max(layout.Width, layout.Height));
            if (fine > Math.Max(scaleX, scaleY))
            {
                scaleX = scaleY = fine;
                canvasWidth = (int)Math.Max(1, Math.Round(layout.Width * fine));
                canvasHeight = (int)Math.Max(1, Math.Round(layout.Height * fine));
            }
        }

        var dpi = 96.0 * scaleX;
        var rasterScale = options.RasterFallbackDpi / dpi;
        using var image = new SvgImage(canvasWidth, canvasHeight, (float)dpi, (float)(96.0 * scaleY))
        {
            // the layers that an EMF cannot keep are rasterized: its dpi counts canvas pixels as 1/96 inch
            LayerRasterizeDpi = (float)(options.RasterFallbackDpi * 96.0 / dpi),
            EmfOutputMode = options.EmfPlus ? EmfOutputMode.EmfPlusDual : EmfOutputMode.Classic,
        };
        using (var graphics = image.CreateGraphics())
        {
            if (!options.TransparentBackground)
            {
                graphics.Clear(Color.White);
            }

            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.ScaleTransform((float)scaleX, (float)scaleY);
            graphics.TranslateTransform((float)-layout.Left, (float)-layout.Top);
            var total = Affine.Compose(Affine.Translation(-layout.Left, -layout.Top), Affine.Scaling(scaleX, scaleY));

            var visitor = new DrawingVisitor(graphics, new RenderResources(page, caches, options.RenderText, options.RenderImages), options.PageIndex, options.Diagnostics, cancellation);
            visitor.UseVector(new VectorOutput(options.Format, rasterScale, options.TextAsText, options.EmfPlus));
            visitor.DrawPage(tree, total);
            graphics.Flush();
        }

        cancellation.ThrowIfCancellationRequested();
        if (options.Format == XpsImageSaveFormat.Svg && options.TextAsText)
        {
            image.Save(stream, new SvgEncoderParameters { TextMode = SvgTextMode.Text });
        }
        else
        {
            image.Save(stream, options.Format == XpsImageSaveFormat.Svg ? ImageFormat.Svg : options.Format == XpsImageSaveFormat.Wmf ? ImageFormat.Wmf : ImageFormat.Emf);
        }

        // A WMF has no alpha: what is translucent (a colour, an image, a group) is a bitmap drawn over the page as it is so far. The drawing pass cannot know, the writer does.
        if (options.Format == XpsImageSaveFormat.Wmf && options.Diagnostics is { } diagnostics)
        {
            for (var i = 0; i < image.WmfRasterizedParts; i++)
            {
                diagnostics.Add(XpsRenderDiagnosticCodes.RasterFallback, options.PageIndex, "wmf",
                    "A part of the page (translucent colour, gradient or pattern, image with alpha or under a rotation, text, group with opacity) was written to the WMF as a bitmap drawn over the page, because a WMF has no alpha.");
            }
        }
    }

    /// <summary>
    /// Draws the region of page <paramref name="pageIndex"/> that <paramref name="box"/> selects into <paramref name="destination"/>, a rectangle in the current
    /// coordinates of <paramref name="target"/>, stretched to fill it. The state of the graphics is as it was before the call.
    /// </summary>
    internal static void DrawInto(XpsPackage package, int pageIndex, DrawingGraphics target, RectangleF destination, XpsPageBox box, XpsRenderDiagnostics? diagnostics, PackageCaches caches, CancellationToken cancellation)
    {
        var page = PageList.Get(package, pageIndex, nameof(pageIndex));
        if (!(destination.Width > 0) || !(destination.Height > 0) || float.IsInfinity(destination.Width) || float.IsInfinity(destination.Height))
        {
            throw new ArgumentOutOfRangeException(nameof(destination), destination, "The destination rectangle must have a positive width and height.");
        }

        var (pageWidth, pageHeight) = PageLayout.PageSize(page);
        var tree = ReadTree(package, page, pageIndex, diagnostics);
        var region = Region(tree, pageWidth, pageHeight, box, pageIndex, diagnostics);

        var state = target.Save();
        try
        {
            var scaleX = destination.Width / region.Width;
            var scaleY = destination.Height / region.Height;
            var outer = Affine.From(target.Transform);

            // a pixel is the square [i, i+1) of the target, as in XPS and WPF (restored with the state)
            target.PixelOffsetMode = PixelOffsetMode.Half;

            // the destination is in the current coordinates of the target, which is what a clip is given in
            target.SetClip(destination, CombineMode.Intersect);

            target.TranslateTransform(destination.X, destination.Y);
            target.ScaleTransform((float)scaleX, (float)scaleY);
            target.TranslateTransform((float)-region.Left, (float)-region.Top);

            var local = Affine.Compose(
                Affine.Compose(Affine.Translation(-region.Left, -region.Top), Affine.Scaling(scaleX, scaleY)),
                Affine.Translation(destination.X, destination.Y));
            var visitor = new DrawingVisitor(target, new RenderResources(page, caches, true, true), pageIndex, diagnostics, cancellation);
            if (target is RecordingGraphics)
            {
                // a vector image: written as SVG or EMF later, which is not known here; SVG is assumed (the more capable), the fallback bitmaps have 150 dpi
                var pageScale = Affine.Compose(local, outer).Scale;
                visitor.UseVector(new VectorOutput(XpsImageSaveFormat.Svg, 150.0 / 96.0 / Math.Max(pageScale, 1e-6)));
            }

            visitor.DrawPage(tree, Affine.Compose(local, outer));
        }
        finally
        {
            target.Restore(state);
        }
    }


    private static (double Left, double Top, double Width, double Height) Region(
        XpsFixedPageVisualTree tree, double pageWidth, double pageHeight, XpsPageBox box, int pageIndex, XpsRenderDiagnostics? diagnostics)
    {
        XpsRect? rect = box == XpsPageBox.Content ? tree.ContentBox : box == XpsPageBox.Bleed ? tree.BleedBox : null;
        var region = PageLayout.Region(pageWidth, pageHeight, box, rect, out var used);
        if (!used)
        {
            diagnostics?.Add(XpsRenderDiagnosticCodes.BoxNotDefined, pageIndex, box.ToString(), "The page has no usable " + box + " box: the whole page was rendered.");
        }

        return region;
    }

    // the visual tree of the page; what the reader had to say about the markup goes to the diagnostics
    private static XpsFixedPageVisualTree ReadTree(XpsPackage package, XpsFixedPage page, int pageIndex, XpsRenderDiagnostics? diagnostics)
    {
        if (string.IsNullOrWhiteSpace(page.RawXml))
        {
            return new XpsFixedPageVisualTree { Width = page.Width, Height = page.Height };
        }

        var result = new XpsGraphicsReader().ReadFixedPage(package, page);
        if (diagnostics is not null)
        {
            foreach (var message in result.Diagnostics)
            {
                diagnostics.Add(XpsRenderDiagnosticCodes.PageIssue, pageIndex, message, message);
            }

            foreach (var issue in result.Issues)
            {
                diagnostics.Add(XpsRenderDiagnosticCodes.PageIssue, pageIndex, issue.Code, issue.Code + ": " + issue.Message);
            }
        }

        return result.Tree;
    }
}
