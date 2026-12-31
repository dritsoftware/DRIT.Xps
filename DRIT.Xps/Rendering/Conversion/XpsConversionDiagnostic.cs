using System.Collections.Generic;
using System.Globalization;

namespace DRIT.Xps.Rendering.Conversion;

/// <summary>
/// Something that a conversion to XPS left out or drew differently from the source, with how often it happened. The diagnostics of a metafile import
/// hold the approximations of the metafile player (<c>EmfPlusFallbackToEmf</c>, <c>RasterOperationApproximated</c>, ...) and those of the XPS writer
/// (the codes of <see cref="XpsConversionDiagnosticCodes"/>), each code once.
/// </summary>
public sealed class XpsConversionDiagnostic
{
    internal XpsConversionDiagnostic(string code, int count, string message)
    {
        Code = code;
        Count = count;
        Message = message;
    }

    /// <summary>A stable name for the kind of approximation.</summary>
    public string Code { get; }

    /// <summary>How many times it happened.</summary>
    public int Count { get; }

    /// <summary>A sentence that says what was not done and what was done instead.</summary>
    public string Message { get; }

    /// <inheritdoc />
    public override string ToString() => Code + " (" + Count.ToString(CultureInfo.InvariantCulture) + "x): " + Message;
}

/// <summary>The codes of the diagnostics that the XPS writer of a conversion adds (the metafile player adds its own).</summary>
public static class XpsConversionDiagnosticCodes
{
    /// <summary>An image of the source was not written (images are not converted yet).</summary>
    public const string ImageNotWritten = "ImageNotWritten";

    /// <summary>Text of the source was not written (the font could not be used, or its outlines could not be made).</summary>
    public const string TextNotWritten = "TextNotWritten";

    /// <summary>Text was written as the outlines of its letters and not as glyphs of an embedded font: the font does not allow embedding or is not a TrueType font, or the text needs a layout that the conversion does not do (right-to-left, combining marks, wrapping).</summary>
    public const string TextWrittenAsOutlines = "TextWrittenAsOutlines";

    /// <summary>A brush that is not a solid colour (gradient, hatch, texture) was written as one colour.</summary>
    public const string BrushApproximated = "BrushApproximated";

    /// <summary>A clip that cannot be written as shapes that are intersected and cut out was written as the rectangles of its pixels.</summary>
    public const string ClipApproximated = "ClipApproximated";

    /// <summary>A line cap that XPS does not have (an anchor or a custom cap) was written as a flat cap.</summary>
    public const string LineCapApproximated = "LineCapApproximated";

    /// <summary>A pen that is drawn inside its outline (inset alignment) was drawn centred on it.</summary>
    public const string PenAlignmentIgnored = "PenAlignmentIgnored";

    /// <summary>The transformation of a pen (an elliptical pen) was ignored.</summary>
    public const string PenTransformIgnored = "PenTransformIgnored";

    /// <summary>The mask of a layer that is not a solid colour was ignored.</summary>
    public const string LayerMaskNotWritten = "LayerMaskNotWritten";

    /// <summary>A shape with a coordinate that is not a finite number was left out.</summary>
    public const string InvalidGeometrySkipped = "InvalidGeometrySkipped";

    /// <summary>The page is one picture of what the metafile draws, because the metafile has raster operations that XPS cannot do (<see cref="XpsMetafileRasterMode.Flatten"/>).</summary>
    public const string RasterOperationsFlattened = "RasterOperationsFlattened";

    /// <summary>More layers or clips were nested than a page of XPS can hold; the surplus ones were left out.</summary>
    public const string NestingLimitReached = "NestingLimitReached";

    internal static readonly IReadOnlyDictionary<string, string> Descriptions = new Dictionary<string, string>
    {
        [ImageNotWritten] = "An image of the source was not written to the XPS page (it has no pixels that can be written, or more than the renderer decodes).",
        [TextNotWritten] = "Text of the source was not written to the XPS page (the font could not be used or the outlines of the letters could not be made).",
        [RasterOperationsFlattened] = "The page is one picture of what the metafile draws (it has raster operations that XPS cannot do), not vector shapes.",
        [TextWrittenAsOutlines] = "Text was written as the outlines of its letters, not as glyphs of an embedded font.",
        [BrushApproximated] = "A brush that is not a solid colour (gradient, hatch, texture) was written as one colour.",
        [ClipApproximated] = "A clip that is not made of shapes that are intersected and cut out was written as the rectangles of its pixels.",
        [LineCapApproximated] = "A line cap that XPS does not have (an anchor or a custom cap) was written as a flat cap.",
        [PenAlignmentIgnored] = "A pen that is drawn inside its outline was drawn centred on it.",
        [PenTransformIgnored] = "The transformation of a pen (an elliptical pen) was ignored.",
        [LayerMaskNotWritten] = "The mask of a layer that is not a solid colour was ignored.",
        [InvalidGeometrySkipped] = "A shape with a coordinate that is not a finite number was left out.",
        [NestingLimitReached] = "More layers or clips were nested than a page of XPS can hold; the surplus ones were left out.",
    };
}

/// <summary>Counts diagnostics by code, in the order of their first occurrence.</summary>
internal sealed class ConversionLog
{
    private readonly List<string> _order = new();
    private readonly Dictionary<string, int> _counts = new(System.StringComparer.Ordinal);
    private readonly Dictionary<string, string> _messages = new(System.StringComparer.Ordinal);

    internal void Add(string code, string? message = null, int times = 1)
    {
        if (_counts.TryGetValue(code, out var count))
        {
            _counts[code] = count + times;
            return;
        }

        _order.Add(code);
        _counts[code] = times;
        _messages[code] = message ?? (XpsConversionDiagnosticCodes.Descriptions.TryGetValue(code, out var text) ? text : code);
    }

    internal IReadOnlyList<XpsConversionDiagnostic> ToList()
    {
        var result = new List<XpsConversionDiagnostic>(_order.Count);
        foreach (var code in _order)
        {
            result.Add(new XpsConversionDiagnostic(code, _counts[code], _messages[code]));
        }

        return result;
    }
}
