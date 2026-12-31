namespace DRIT.Xps.Rendering;

/// <summary>The image format a page is rendered to.</summary>
/// <remarks>
/// <see cref="Svg"/>, <see cref="Emf"/> and <see cref="Wmf"/> are vector formats: the page is written as drawing commands (paths, text as outlines, images, gradients), and what a format
/// cannot express is drawn into a bitmap at <see cref="XpsImageSaveOptions.RasterFallbackDpi"/> and reported as <see cref="XpsRenderDiagnosticCodes.RasterFallback"/>.
/// </remarks>
public enum XpsImageSaveFormat
{
    /// <summary>PNG, lossless, with an alpha channel.</summary>
    Png = 0,

    /// <summary>JPEG, lossy, no alpha channel (the page is always drawn on white).</summary>
    Jpeg = 1,

    /// <summary>TIFF, uncompressed, with an alpha channel.</summary>
    Tiff = 2,

    /// <summary>Windows bitmap.</summary>
    Bmp = 3,

    /// <summary>GIF, 256 colours.</summary>
    Gif = 4,

    /// <summary>SVG 1.1, text. Paths, text (as outlines), images, linear and radial gradients, clips, groups with opacity and opacity masks stay vector.</summary>
    Svg = 5,

    /// <summary>
    /// Enhanced Metafile (classic records, which every reader of EMF draws the same way). A group with opacity, an opacity mask, and a colour with alpha are written as images with alpha
    /// (<c>EMR_ALPHABLEND</c>): a classic EMF has none of them. Text is outlines, or text records with <see cref="XpsImageSaveOptions.TextAsText"/>.
    /// </summary>
    Emf = 6,

    /// <summary>
    /// Windows Metafile (placeable WMF, 16-bit coordinates). Paths, strokes and text outlines are opaque polygons, clips are rectangles or regions, an opaque image is one 24-bit copy. A WMF has
    /// no alpha, gradients or groups: what needs them is drawn into a bitmap over the page as it is so far and written as an opaque image (reported as <see cref="XpsRenderDiagnosticCodes.RasterFallback"/>).
    /// </summary>
    Wmf = 7,
}
