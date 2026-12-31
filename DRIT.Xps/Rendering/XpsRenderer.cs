using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using DRIT.Drawing.Geometry;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Rendering.Internal;
using DrawingGraphics = DRIT.Drawing.Graphics;

namespace DRIT.Xps.Rendering;

/// <summary>
/// Renders the pages of an <see cref="XpsPackage"/> (XPS or OpenXPS) to images with <c>DRIT.Drawing</c>. The package, not the page, is the unit because the
/// fonts, images and resource dictionaries that a page uses are parts of the package. Pages are counted over all documents in reading order, from 0.
/// </summary>
/// <remarks>
/// <para>
/// What the renderer cannot draw yet is not drawn and is reported to <see cref="XpsImageSaveOptions.Diagnostics"/>; the first version draws paths (fills and
/// strokes with solid colours, clips, transforms) and does not draw text, images, gradients, opacity masks or visual brushes.
/// </para>
/// <para>
/// A renderer may be used from several threads at once as long as the package is not changed meanwhile; every call has its own surface.
/// </para>
/// </remarks>
public sealed class XpsRenderer : IDisposable
{
    private readonly XpsPackage _package;
    private readonly PackageCaches _caches;
    private bool _disposed;

    /// <summary>Creates a renderer for <paramref name="package"/>. The package is not copied: render it again after changing it and the changes show.</summary>
    public XpsRenderer(XpsPackage package)
    {
        _package = package ?? throw new ArgumentNullException(nameof(package));
        _caches = new PackageCaches(package);
    }

    /// <summary>The number of pages of all documents of the package.</summary>
    public int PageCount
    {
        get
        {
            ThrowIfDisposed();
            return PageList.Pages(_package).Count;
        }
    }

    /// <summary>The size of page <paramref name="pageIndex"/> in XPS units (1/96 inch).</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no such page.</exception>
    /// <exception cref="InvalidOperationException">The page has no usable size.</exception>
    public XpsSize GetPageSize(int pageIndex)
    {
        ThrowIfDisposed();
        var (width, height) = PageLayout.PageSize(PageList.Get(_package, pageIndex, nameof(pageIndex)));
        return new XpsSize(width, height);
    }

    /// <summary>Renders the page that <paramref name="options"/> selects and returns the encoded image. <see cref="XpsImageSaveOptions.PageCount"/> is ignored: the result is one page.</summary>
    /// <exception cref="ArgumentOutOfRangeException">An option is outside its range, or the page does not exist.</exception>
    /// <exception cref="ArgumentException">The image would be larger than <see cref="XpsImageSaveOptions.MaxPixels"/>.</exception>
    public byte[] RenderToImage(XpsImageSaveOptions options) => RenderToImage(options, CancellationToken.None);

    /// <summary>Renders a page and writes the encoded image to <paramref name="stream"/>, which stays open.</summary>
    public void SaveImage(Stream stream, XpsImageSaveOptions options) => SaveImage(stream, options, CancellationToken.None);

    /// <summary>Renders a page and writes the encoded image to the file at <paramref name="path"/>, which is created or replaced. A file is not left behind when the rendering fails.</summary>
    public void SaveImage(string path, XpsImageSaveOptions options)
    {
        if (path is null) throw new ArgumentNullException(nameof(path));
        var bytes = RenderToImage(options);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>Renders a page on a thread-pool thread. The token cancels the rendering between elements.</summary>
    public Task<byte[]> RenderToImageAsync(XpsImageSaveOptions options, CancellationToken cancellationToken = default)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        cancellationToken.ThrowIfCancellationRequested();
        return Task.Run(() => RenderToImage(options, cancellationToken), cancellationToken);
    }

    /// <summary>Renders a page on a thread-pool thread and writes the encoded image to <paramref name="stream"/>, which stays open.</summary>
    public async Task SaveImageAsync(Stream stream, XpsImageSaveOptions options, CancellationToken cancellationToken = default)
    {
        if (stream is null) throw new ArgumentNullException(nameof(stream));
        var bytes = await RenderToImageAsync(options, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        await stream.WriteAsync(bytes, 0, bytes.Length, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Draws page <paramref name="pageIndex"/> into <paramref name="destination"/>, a rectangle in the current coordinates of <paramref name="target"/>, stretched to fill
    /// it, so a page can be placed on a surface the caller owns (a bitmap, a vector image, a page of a report). Everything outside the rectangle is left alone and the state
    /// of <paramref name="target"/> (transform, clip) is as before the call.
    /// </summary>
    /// <param name="target">The surface to draw on.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="destination">Where the page goes; it must have a positive width and height.</param>
    /// <param name="diagnostics">Collects what was not drawn; may be <see langword="null"/>.</param>
    public void Render(DrawingGraphics target, int pageIndex, RectangleF destination, XpsRenderDiagnostics? diagnostics = null)
    {
        ThrowIfDisposed();
        if (target is null) throw new ArgumentNullException(nameof(target));
        PageRenderer.DrawInto(_package, pageIndex, target, destination, XpsPageBox.Page, diagnostics, _caches, CancellationToken.None);
    }

    /// <summary>Releases what the renderer holds. It holds nothing yet: the caches of fonts and images arrive with text and images.</summary>
    public void Dispose() => _disposed = true;

    internal byte[] RenderToImage(XpsImageSaveOptions options, CancellationToken cancellation)
    {
        using var stream = new MemoryStream();
        SaveImage(stream, options, cancellation);
        return stream.ToArray();
    }

    internal void SaveImage(Stream stream, XpsImageSaveOptions options, CancellationToken cancellation)
    {
        ThrowIfDisposed();
        if (stream is null) throw new ArgumentNullException(nameof(stream));
        if (options is null) throw new ArgumentNullException(nameof(options));
        PageRenderer.Render(_package, options, stream, _caches, cancellation);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(XpsRenderer));
    }
}
