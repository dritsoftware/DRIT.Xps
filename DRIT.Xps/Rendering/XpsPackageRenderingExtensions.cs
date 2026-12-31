using System;
using System.IO;
using DRIT.Xps.Model;
using DRIT.Xps.Rendering.Internal;

namespace DRIT.Xps.Rendering;

/// <summary>
/// Extension methods on <see cref="XpsPackage"/> that render pages to images, the counterpart of <c>DocumentRenderingExtensions</c> of <c>DRIT.Pdf</c>.
/// Import <c>DRIT.Xps.Rendering</c> to bring them into scope. For several renderings of one package, or to draw into a surface of your own, use <see cref="XpsRenderer"/>.
/// </summary>
public static class XpsPackageRenderingExtensions
{
    /// <summary>Renders the page that <paramref name="options"/> selects and returns the encoded image.</summary>
    public static byte[] RenderToImage(this XpsPackage package, XpsImageSaveOptions options)
    {
        if (package is null) throw new ArgumentNullException(nameof(package));
        using var renderer = new XpsRenderer(package);
        return renderer.RenderToImage(options);
    }

    /// <summary>
    /// Renders one page and writes the encoded image to <paramref name="stream"/>, which stays open. A stream holds one image: asking for several pages
    /// (<see cref="XpsImageSaveOptions.PageCount"/> above 1, or 0 with more than one page left) throws <see cref="NotSupportedException"/>; save a page range to a file name.
    /// </summary>
    public static void Save(this XpsPackage package, Stream stream, XpsImageSaveOptions options)
    {
        if (package is null) throw new ArgumentNullException(nameof(package));
        if (stream is null) throw new ArgumentNullException(nameof(stream));
        if (options is null) throw new ArgumentNullException(nameof(options));
        options.Validate();

        var (start, count) = PageList.Range(package, options.PageIndex, options.PageCount);
        if (count != 1)
        {
            throw new NotSupportedException("Saving several pages to one stream is not supported. Use Save(path, options) for a page range.");
        }

        using var renderer = new XpsRenderer(package);
        renderer.SaveImage(stream, options.CloneFor(start));
    }

    /// <summary>
    /// Renders the pages that <paramref name="options"/> selects to files. One page goes to <paramref name="path"/> itself; several pages go to one file each, named
    /// <c>name_p1.png</c>, <c>name_p2.png</c> and so on (the page number counts from 1) in the folder of <paramref name="path"/>, with its extension or the default one of the
    /// format. The extension is not used to choose the format: <paramref name="options"/> does.
    /// </summary>
    public static void Save(this XpsPackage package, string path, XpsImageSaveOptions options)
    {
        if (package is null) throw new ArgumentNullException(nameof(package));
        if (path is null) throw new ArgumentNullException(nameof(path));
        if (options is null) throw new ArgumentNullException(nameof(options));
        options.Validate();

        var (start, count) = PageList.Range(package, options.PageIndex, options.PageCount);
        using var renderer = new XpsRenderer(package);
        if (count == 1)
        {
            renderer.SaveImage(path, options.CloneFor(start));
            return;
        }

        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory))
        {
            directory = Directory.GetCurrentDirectory();
        }

        Directory.CreateDirectory(directory);
        var baseName = Path.GetFileNameWithoutExtension(path);
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = "page";
        }

        var extension = Path.GetExtension(path);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ImageEncoder.DefaultExtension(options.Format);
        }

        for (var offset = 0; offset < count; offset++)
        {
            var pageIndex = start + offset;
            renderer.SaveImage(Path.Combine(directory, baseName + "_p" + (pageIndex + 1) + extension), options.CloneFor(pageIndex));
        }
    }
}
