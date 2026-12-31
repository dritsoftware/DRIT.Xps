using System;

namespace DRIT.Xps.Rendering;

/// <summary>
/// Options for rendering pages of an XPS or OpenXPS package to an image. The names and rules are those of <c>ImageSaveOptions</c> of <c>DRIT.Pdf</c>,
/// so that code that renders PDF pages renders XPS pages the same way.
/// </summary>
public sealed class XpsImageSaveOptions
{
    /// <summary>The default of <see cref="MaxPixels"/>: 100 megapixels (a 10,000 x 10,000 image takes 400 MB as a bitmap).</summary>
    public const long DefaultMaxPixels = 100_000_000;

    /// <summary>Creates options for <paramref name="format"/>.</summary>
    public XpsImageSaveOptions(XpsImageSaveFormat format) => Format = format;

    /// <summary>The output image format.</summary>
    public XpsImageSaveFormat Format { get; }

    /// <summary>
    /// Zero-based index of the page to render, counted over all pages of all documents of the package in reading order. Defaults to 0.
    /// </summary>
    public int PageIndex { get; set; }

    /// <summary>
    /// The number of pages to render, starting at <see cref="PageIndex"/>. A value of 0 or less means all remaining pages. Defaults to 1. Several pages
    /// can only be saved to a file name (one numbered file per page), not to a stream or as one byte array.
    /// </summary>
    public int PageCount { get; set; } = 1;

    /// <summary>
    /// The width of the image in pixels; the height follows the aspect ratio of the page unless <see cref="Height"/> is set too. 0 derives the size from
    /// <see cref="Height"/> or, when that is 0 as well, from <see cref="Dpi"/>. Defaults to 1200.
    /// </summary>
    public int Width { get; set; } = 1200;

    /// <summary>
    /// The height of the image in pixels; 0 (the default) leaves it to the aspect ratio of the page. With a <see cref="Width"/> as well the page is scaled to
    /// fit inside that box, keeping its proportions: the image is no larger than either.
    /// </summary>
    public int Height { get; set; }

    /// <summary>The resolution used when both <see cref="Width"/> and <see cref="Height"/> are 0: one XPS unit is 1/96 inch. Defaults to 96.</summary>
    public int Dpi { get; set; } = 96;

    /// <summary>Whether the page starts transparent instead of white. Only a format with an alpha channel (PNG, TIFF) keeps it. Defaults to <see langword="false"/>.</summary>
    public bool TransparentBackground { get; set; }

    /// <summary>JPEG quality, 1 to 100 (values outside are clamped). Ignored for the other formats. Defaults to 85.</summary>
    public int JpegQuality { get; set; } = 85;

    /// <summary>Which part of the page is rendered. Defaults to <see cref="XpsPageBox.Page"/>.</summary>
    public XpsPageBox PageBox { get; set; } = XpsPageBox.Page;

    /// <summary>
    /// The largest image that is rendered, in pixels (width times height). A request for more is refused with an <see cref="ArgumentException"/> before any memory is
    /// allocated. Defaults to <see cref="DefaultMaxPixels"/>.
    /// </summary>
    public long MaxPixels { get; set; } = DefaultMaxPixels;

    /// <summary>
    /// Draw text (glyph runs). <see langword="true"/> by default. When <see langword="false"/> the runs are left out and reported as
    /// <see cref="XpsRenderDiagnosticCodes.GlyphsNotDrawn"/>, which gives the layout of a page without its text.
    /// </summary>
    public bool RenderText { get; set; } = true;

    /// <summary>
    /// Draw images (image brushes). <see langword="true"/> by default. When <see langword="false"/> the brushes are left out and reported as
    /// <see cref="XpsRenderDiagnosticCodes.BrushNotDrawn"/>.
    /// </summary>
    public bool RenderImages { get; set; } = true;

    /// <summary>
    /// For the vector formats: the resolution, in pixels per inch of the page (1/96 inch is one XPS unit), of the parts that the format cannot express and that are
    /// therefore written as bitmaps (a group with opacity in EMF, a gradient that SVG cannot describe, anything translucent in a WMF). 1 to 1,200; defaults to 150. Ignored for the raster formats.
    /// </summary>
    public int RasterFallbackDpi { get; set; } = 150;

    /// <summary>
    /// For <see cref="XpsImageSaveFormat.Emf"/>, <see cref="XpsImageSaveFormat.Wmf"/> and <see cref="XpsImageSaveFormat.Svg"/>: write the glyph runs that can be as text (a text record with the font name,
    /// a <c>text</c> element) instead of as outlines, so that the text of the picture can be selected and edited. A run is written as text when the font of the page is installed on this machine under its own
    /// name with the same glyph widths (a program that opens the file needs the font too), and the run is upright, left-to-right text with the glyphs of the character map; the position of every letter
    /// is that of the page (the advances are written with the text: <c>dx</c> of a record, the <c>x</c> list of a <c>text</c> element). Every other run is written as outlines and reported as
    /// <see cref="XpsRenderDiagnosticCodes.TextWrittenAsOutlines"/>; so is text in a WMF that has characters of more than one byte, or is under a rotation. <see langword="false"/> (the default) writes every run as outlines, which look the same
    /// everywhere. Ignored for the raster formats.
    /// </summary>
    public bool TextAsText { get; set; }

    /// <summary>
    /// Experimental, not recommended. For <see cref="XpsImageSaveFormat.Emf"/>: write EMF+ records next to the classic ones (a "dual" metafile), and keep a colour with alpha as a colour with alpha
    /// instead of an image. The clip, duplicate-shape and stroke-alpha defects that GDI+ showed in the EMF+ writer of <c>DRIT.Drawing</c> are fixed, but on the corpus the files are still further from the original than the classic ones (median 1.8 % against 1.95 %, 90th percentile 14.8 % against 10.6 %) and the player of the library does not finish 19 of them. <see langword="false"/>
    /// (the default) writes classic records only, which every reader of EMF draws the same way. Ignored for the other formats.
    /// </summary>
    public bool EmfPlus { get; set; }

    /// <summary>Collects what the rendering did not draw or approximated; <see langword="null"/> (the default) collects nothing.</summary>
    public XpsRenderDiagnostics? Diagnostics { get; set; }

    internal XpsImageSaveOptions CloneFor(int pageIndex) => new(Format)
    {
        PageIndex = pageIndex,
        PageCount = 1,
        Width = Width,
        Height = Height,
        Dpi = Dpi,
        TransparentBackground = TransparentBackground,
        JpegQuality = JpegQuality,
        PageBox = PageBox,
        MaxPixels = MaxPixels,
        RenderText = RenderText,
        RenderImages = RenderImages,
        RasterFallbackDpi = RasterFallbackDpi,
        TextAsText = TextAsText,
        EmfPlus = EmfPlus,
        Diagnostics = Diagnostics,
    };

    // the values that cannot be rendered are refused where they are used, with the name of the property
    internal void Validate()
    {
        if (!Enum.IsDefined(typeof(XpsImageSaveFormat), Format)) throw new ArgumentOutOfRangeException(nameof(Format), Format, "Not an image format.");
        if (!Enum.IsDefined(typeof(XpsPageBox), PageBox)) throw new ArgumentOutOfRangeException(nameof(PageBox), PageBox, "Not a page box.");
        if (PageIndex < 0) throw new ArgumentOutOfRangeException(nameof(PageIndex), PageIndex, "The page index cannot be negative.");
        if (Width < 0) throw new ArgumentOutOfRangeException(nameof(Width), Width, "The width cannot be negative.");
        if (Height < 0) throw new ArgumentOutOfRangeException(nameof(Height), Height, "The height cannot be negative.");
        if (Width == 0 && Height == 0 && Dpi < 1) throw new ArgumentOutOfRangeException(nameof(Dpi), Dpi, "The resolution must be at least 1 dpi when no width or height is set.");
        if (RasterFallbackDpi < 1 || RasterFallbackDpi > 1200) throw new ArgumentOutOfRangeException(nameof(RasterFallbackDpi), RasterFallbackDpi, "The fallback resolution must be 1 to 1,200 dpi.");
        if (MaxPixels < 1) throw new ArgumentOutOfRangeException(nameof(MaxPixels), MaxPixels, "The pixel limit must be at least 1.");
    }
}
