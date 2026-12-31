namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// What the drawing pass needs to know when its target is a recording surface that will be written as SVG or EMF: which format (it decides what can stay vector) and the
/// scale of a bitmap that stands in for what cannot (canvas pixels to fallback pixels).
/// </summary>
internal sealed class VectorOutput
{
    internal VectorOutput(XpsImageSaveFormat format, double rasterScale, bool textAsText = false, bool emfPlus = false)
    {
        Format = format;
        TextAsText = textAsText && format is XpsImageSaveFormat.Emf or XpsImageSaveFormat.Wmf or XpsImageSaveFormat.Svg;
        EmfPlus = emfPlus && format == XpsImageSaveFormat.Emf;
        RasterScale = rasterScale > 0 && !double.IsInfinity(rasterScale) ? rasterScale : 1.0;
    }

    internal XpsImageSaveFormat Format { get; }

    /// <summary>Fallback pixels per canvas pixel.</summary>
    internal double RasterScale { get; }

    /// <summary>Whether EMF+ records are written next to the classic ones.</summary>
    internal bool EmfPlus { get; }

    /// <summary>
    /// Whether a colour with alpha is drawn into a layer that carries the alpha (and so is written as an image with alpha). A classic EMF has no alpha in its brushes and pens: the colour would be
    /// mixed with white, which is wrong wherever something is under it. A WMF does the same inside its writer; SVG and EMF+ have alpha.
    /// </summary>
    internal bool TranslucencyIsLayer => Format == XpsImageSaveFormat.Emf && !EmfPlus;

    /// <summary>Whether a glyph run that can be is written as text (a text record of an EMF or WMF, a <c>text</c> element of an SVG) and not as outlines.</summary>
    internal bool TextAsText { get; }

    internal bool IsSvg => Format == XpsImageSaveFormat.Svg;

    internal bool IsWmf => Format == XpsImageSaveFormat.Wmf;

    /// <summary>
    /// Whether a gradient is written as solid bands that the shape clips (EMF and WMF: neither has a gradient that can be relied on). Linear gradients with opaque stops are strips; radial ones
    /// with the focus at the centre are discs (not in a WMF, whose clip is a rectangle: discs under it would be thousands of rectangles). A gradient that does not suit is a bitmap.
    /// </summary>
    internal bool BandedGradients => !IsSvg;

    /// <summary>
    /// Whether the format has a gradient that follows XPS (spread methods, stops with alpha, any number of stops, radial with a focus). SVG has. A classic EMF has gradient fills of its own that
    /// GDI and GDI+ draw in ways that differ from each other and from the standard (checked with GDI+), so a gradient there is solid bands (<see cref="BandedGradients"/>) or a bitmap.
    /// </summary>
    internal bool NativeGradients => IsSvg;

    /// <summary>Whether the format has a repeating image pattern. SVG has (a <c>pattern</c>); an EMF has only a pattern brush of whole pixels without alpha, so a tiled image there is placed once per tile.</summary>
    internal bool NativePatterns => IsSvg;
}
