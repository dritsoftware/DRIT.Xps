using System;
using System.Collections.Generic;

namespace DRIT.Xps.Rendering;

/// <summary>
/// The codes of <see cref="XpsRenderDiagnostic.Code"/>: what a rendering did not draw, or drew differently from the standard.
/// </summary>
public static class XpsRenderDiagnosticCodes
{
    /// <summary>The page markup has a problem that the reader reported (a missing attribute, an unresolved resource, an invalid value). The page is drawn as far as it could be read.</summary>
    public const string PageIssue = "PageIssue";

    /// <summary>A brush that the renderer cannot draw: a visual brush whose visual leads back to the brush, or a brush kind that is not known. The fill or stroke that uses it is not drawn.</summary>
    public const string BrushNotDrawn = "BrushNotDrawn";

    /// <summary>A glyph run was not drawn because text rendering is switched off (<see cref="XpsImageSaveOptions.RenderText"/>).</summary>
    public const string GlyphsNotDrawn = "GlyphsNotDrawn";

    /// <summary>An opacity mask was ignored because its brush cannot be drawn (the image is missing, a colour cannot be converted) or it is too large: the element is drawn as if it had none.</summary>
    public const string OpacityMaskNotDrawn = "OpacityMaskNotDrawn";

    /// <summary>The page has more layers (opacity of groups, opacity masks) than can be drawn at once or in total, so the opacity of some group was applied to each element of it separately: where they overlap, the result is darker than it should be.</summary>
    public const string OpacityApproximated = "OpacityApproximated";

    /// <summary>
    /// In a vector format: a part of the page that the format cannot express was written as a bitmap (the message says what and why). The bitmap has the resolution of
    /// <see cref="XpsImageSaveOptions.RasterFallbackDpi"/>.
    /// </summary>
    public const string RasterFallback = "RasterFallback";

    /// <summary>In a vector format: an element asked for aliased edges (<c>RenderOptions.EdgeMode</c>), which EMF and WMF cannot express (the program that plays the file decides how smooth the edges are). SVG expresses it (<c>shape-rendering="crispEdges"</c>) and does not report it.</summary>
    public const string EdgeModeIgnored = "EdgeModeIgnored";

    /// <summary>A brush was drawn with an approximation: the tile of a visual brush is too large and was drawn at a lower resolution.</summary>
    public const string BrushApproximated = "BrushApproximated";

    /// <summary>A colour with a colour profile (a context colour) could not be converted - the profile is of a kind that is not handled, or has too few channels - so it was not drawn (in a gradient, the stop was left out).</summary>
    public const string ColorNotDrawn = "ColorNotDrawn";

    /// <summary>A stroke feature was approximated (a square dash cap is drawn flat).</summary>
    public const string StrokeApproximated = "StrokeApproximated";

    /// <summary>The page has no content or bleed box, so the whole page was rendered.</summary>
    public const string BoxNotDefined = "BoxNotDefined";

    /// <summary>An element was skipped because it cannot be drawn (a transform that cannot be inverted, a number that is not finite).</summary>
    public const string ElementSkipped = "ElementSkipped";

    /// <summary>With <see cref="XpsImageSaveOptions.TextAsText"/>: a glyph run could not be written as text (the message says why) and was written as outlines, which look the same but are not text.</summary>
    public const string TextWrittenAsOutlines = "TextWrittenAsOutlines";

    /// <summary>The font of a glyph run is not in the package or cannot be read: the run was not drawn (there is no fallback to another font).</summary>
    public const string FontUnavailable = "FontUnavailable";

    /// <summary>A glyph run names a glyph that the font does not have (the glyph was left out) or a character that its character map does not cover (the "not defined" glyph was drawn).</summary>
    public const string GlyphMissing = "GlyphMissing";

    /// <summary>A colour with a colour profile (a context colour) was drawn without applying the profile: gray and RGB channels are taken as they are (RGB as sRGB), CMYK is converted as a typical SWOP profile would, so the colour can differ from a colour-managed renderer's.</summary>
    public const string ColorApproximated = "ColorApproximated";

    /// <summary>The image of an image brush is not in the package or cannot be decoded (a damaged file, a format without a codec, a size over the limits): the brush was not drawn.</summary>
    public const string ImageUnavailable = "ImageUnavailable";

    /// <summary>An image was drawn with an approximation: the colour profile that came with it was not applied.</summary>
    public const string ImageApproximated = "ImageApproximated";

    /// <summary>Text was drawn with an approximation: bold simulation with a translucent fill, indices with errors, a run too long to draw completely.</summary>
    public const string TextApproximated = "TextApproximated";
}

/// <summary>One kind of thing that a rendering did not draw (or approximated) on one page, with how many times it happened.</summary>
public sealed class XpsRenderDiagnostic
{
    internal XpsRenderDiagnostic(string code, int pageIndex, string message)
    {
        Code = code;
        PageIndex = pageIndex;
        Message = message;
        Count = 1;
    }

    /// <summary>One of <see cref="XpsRenderDiagnosticCodes"/>.</summary>
    public string Code { get; }

    /// <summary>The zero-based index of the page (over all pages of all documents).</summary>
    public int PageIndex { get; }

    /// <summary>A description of the first occurrence.</summary>
    public string Message { get; }

    /// <summary>How many times it happened on the page.</summary>
    public int Count { get; internal set; }

    /// <inheritdoc />
    public override string ToString() => "page " + (PageIndex + 1) + ": " + Code + " (" + Count + "x): " + Message;
}

/// <summary>
/// Collects what a rendering did not draw or drew differently from the standard. Pass an instance in
/// <see cref="XpsImageSaveOptions.Diagnostics"/>; the renderer adds to it and never clears it. An instance may be shared by renderings on several threads.
/// </summary>
public sealed class XpsRenderDiagnostics
{
    private readonly object _gate = new();
    private readonly List<XpsRenderDiagnostic> _items = new();
    private readonly Dictionary<string, XpsRenderDiagnostic> _index = new(StringComparer.Ordinal);

    /// <summary>A snapshot of the entries, in the order they first occurred.</summary>
    public IReadOnlyList<XpsRenderDiagnostic> Items
    {
        get
        {
            lock (_gate)
            {
                return _items.ToArray();
            }
        }
    }

    /// <summary>The number of entries (kinds of problem per page), not of occurrences.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _items.Count;
            }
        }
    }

    /// <summary>Removes all entries.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _items.Clear();
            _index.Clear();
        }
    }

    // one entry per page, code and key: the key tells apart what the code groups (the kind of brush, the code of a reader issue)
    internal void Add(string code, int pageIndex, string key, string message)
    {
        var id = pageIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + code + "|" + key;
        lock (_gate)
        {
            if (_index.TryGetValue(id, out var existing))
            {
                existing.Count++;
                return;
            }

            var entry = new XpsRenderDiagnostic(code, pageIndex, message);
            _index[id] = entry;
            _items.Add(entry);
        }
    }
}
