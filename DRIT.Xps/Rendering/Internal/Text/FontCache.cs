using System;
using System.Collections.Generic;
using System.Globalization;
using DRIT.Drawing.Font.Core;
using DRIT.Drawing.Font.Glyphs;
using DRIT.Drawing.Font.Rendering;
using DRIT.Drawing.Font.Sources;
using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// The fonts of one package, opened once: the part that a <c>FontUri</c> names is found, de-obfuscated when it is an <c>.odttf</c> part, opened through
/// <c>DRIT.Drawing</c> and kept. A font that cannot be opened is kept too (as a failure with its reason), so a page with a thousand runs in a broken
/// font reports once and does not try a thousand times. The total size of the font files that are kept is limited; when the limit is reached the cache is
/// emptied (entries that a render is still using stay valid).
/// </summary>
internal sealed class FontCache
{
    internal const long MaxCachedBytes = 256L * 1024 * 1024;

    private const string ObfuscatedContentType = "application/vnd.ms-package.obfuscated-opentype";

    private readonly XpsPackage _package;
    private readonly object _gate = new();
    private readonly Dictionary<string, FontEntry> _byPartAndFace = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FontEntry> _byReference = new(StringComparer.Ordinal);
    private long _bytes;

    internal FontCache(XpsPackage package) => _package = package;

    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return _byPartAndFace.Count;
            }
        }
    }

    /// <summary>The font that <paramref name="fontUri"/> names, as seen from <paramref name="page"/>; never <see langword="null"/>: check <see cref="FontEntry.Problem"/>.</summary>
    internal FontEntry Get(string fontUri, XpsFixedPage page)
    {
        var referenceKey = (page.PartUri ?? string.Empty) + "|" + fontUri;
        lock (_gate)
        {
            if (_byReference.TryGetValue(referenceKey, out var known))
            {
                return known;
            }

            var entry = Open(fontUri, page);
            _byReference[referenceKey] = entry;
            return entry;
        }
    }

    // called with the lock held: opening is cheap next to drawing, and two threads that ask for the same font must not both decode it
    private FontEntry Open(string fontUri, XpsFixedPage page)
    {
        var face = 0;
        var hash = fontUri.IndexOf('#');
        if (hash >= 0)
        {
            var fragment = fontUri.Substring(hash + 1);
            if (fragment.Length > 0 && !int.TryParse(fragment, NumberStyles.None, CultureInfo.InvariantCulture, out face))
            {
                return FontEntry.Failed("The font reference '" + fontUri + "' has a face index that is not a number.");
            }
        }

        if (!_package.TryResolvePartName(fontUri, page, out var partName))
        {
            return FontEntry.Failed("The font part '" + fontUri + "' is not in the package.");
        }

        var key = partName + "#" + face.ToString(CultureInfo.InvariantCulture);
        if (_byPartAndFace.TryGetValue(key, out var existing))
        {
            return existing;
        }

        FontEntry entry;
        try
        {
            entry = Decode(partName, face);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            entry = FontEntry.Failed("The font part '" + partName + "' could not be read as a font (" + ex.GetType().Name + ": " + ex.Message + ").");
        }

        if (_bytes + entry.Size > MaxCachedBytes)
        {
            _byPartAndFace.Clear();
            _byReference.Clear();
            _bytes = 0;
        }

        _bytes += entry.Size;
        _byPartAndFace[key] = entry;
        return entry;
    }

    private FontEntry Decode(string partName, int face)
    {
        var bytes = _package.UnknownParts[partName];
        _package.PartContentTypes.TryGetValue(partName, out var contentType);

        var obfuscated = partName.EndsWith(".odttf", StringComparison.OrdinalIgnoreCase)
            || string.Equals(contentType, ObfuscatedContentType, StringComparison.OrdinalIgnoreCase);
        if (obfuscated)
        {
            if (!XpsFontObfuscation.TryDeobfuscate(bytes, partName, out bytes))
            {
                return FontEntry.Failed("The font part '" + partName + "' is obfuscated but its name does not hold the key (a GUID).");
            }
        }

        var faces = DRIT.Drawing.Font.FontFactory.OpenCollection(new ByteContentStreamSource(bytes));
        if (face < 0 || face >= faces.Count)
        {
            return FontEntry.Failed("The font part '" + partName + "' has " + faces.Count + " face(s); face " + face + " was asked for.");
        }

        return FontEntry.Opened(faces[face], bytes.Length);
    }
}

/// <summary>One opened font (or the reason it could not be opened) with the outlines of the glyphs that were asked for, in font units.</summary>
internal sealed class FontEntry
{
    private readonly object _gate = new();
    private readonly Dictionary<int, GlyphOutline> _outlines = new();
    private readonly GlyphOutlineRenderer? _renderer;

    private FontEntry(IFont? font, long size, string? problem)
    {
        Font = font;
        Size = size;
        Problem = problem;
        if (font is not null)
        {
            _renderer = new GlyphOutlineRenderer(font);
            UnitsPerEm = font.Metrics.UnitsPerEM > 0 ? font.Metrics.UnitsPerEM : 1000;
            GlyphCount = font.NumGlyphs;
            var typoAscender = font.Metrics.TypoAscender;
            if (typoAscender > 0)
            {
                TopOrigin = typoAscender;
                Descender = Math.Abs(font.Metrics.TypoDescender);
            }
            else
            {
                TopOrigin = font.Metrics.Ascender;
                Descender = Math.Abs(font.Metrics.Descender);
            }
        }
    }

    internal static FontEntry Failed(string problem) => new(null, 0, problem);

    internal static FontEntry Opened(IFont font, long size) => new(font, size, null);

    internal IFont? Font { get; }

    /// <summary>The size of the font file, for the cache limit.</summary>
    internal long Size { get; }

    /// <summary>Why the font cannot be used; <see langword="null"/> when it can.</summary>
    internal string? Problem { get; }

    internal double UnitsPerEm { get; } = 1000;

    internal int GlyphCount { get; }

    /// <summary>The y origin of a sideways glyph (the top of the unturned glyph), in font units: the typographic ascender, or the ascender of the horizontal header.</summary>
    internal double TopOrigin { get; }

    /// <summary>The (positive) descender in font units: the sideways default advance is <see cref="TopOrigin"/> plus this.</summary>
    internal double Descender { get; }

    /// <summary>The advance of a glyph in font units.</summary>
    internal double Advance(int glyph)
    {
        lock (_gate)
        {
            return Font!.Metrics.GetGlyphWidth(new GlyphUInt32Id((uint)glyph));
        }
    }

    /// <summary>The glyph that a code point maps to in the character map of the font, or <see langword="null"/> when it has none.</summary>
    internal int? Map(int codePoint)
    {
        lock (_gate)
        {
            return Font!.Encoding.TryGetGlyph((uint)codePoint, out var glyph) ? (int)glyph : null;
        }
    }

    /// <summary>The outline of a glyph in font units (y up), cached; an empty outline for a glyph without contours.</summary>
    internal GlyphOutline Outline(int glyph)
    {
        lock (_gate)
        {
            if (_outlines.TryGetValue(glyph, out var known))
            {
                return known;
            }

            var painter = new CollectingPainter();
            try
            {
                _renderer!.RenderGlyph(new GlyphUInt32Id((uint)glyph), painter);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                painter = new CollectingPainter(); // a glyph that cannot be read is an empty glyph
            }

            var outline = painter.ToOutline();
            _outlines[glyph] = outline;
            return outline;
        }
    }

    private sealed class CollectingPainter : IGlyphOutlinePainter
    {
        private readonly List<double> _xy = new();
        private readonly List<byte> _types = new();
        private int _figureStart = -1;

        public void MoveTo(MoveTo cmd)
        {
            Close();
            _figureStart = _types.Count;
            Add(cmd.X, cmd.Y, 0);
        }

        public void LineTo(LineTo cmd)
        {
            EnsureFigure(cmd.X, cmd.Y);
            Add(cmd.X, cmd.Y, 1);
        }

        public void CurveTo(CurveTo cmd)
        {
            EnsureFigure(cmd.X1, cmd.Y1);
            Add(cmd.X1, cmd.Y1, 3);
            Add(cmd.X2, cmd.Y2, 3);
            Add(cmd.X3, cmd.Y3, 3);
        }

        public void ClosePath() => Close();

        private void EnsureFigure(double x, double y)
        {
            if (_figureStart < 0)
            {
                _figureStart = _types.Count;
                Add(x, y, 0);
            }
        }

        private void Add(double x, double y, byte type)
        {
            _xy.Add(x);
            _xy.Add(y);
            _types.Add(type);
        }

        // a figure that is a lone point has no area: it is dropped; every other figure is closed
        private void Close()
        {
            if (_figureStart < 0)
            {
                return;
            }

            if (_types.Count - _figureStart < 2)
            {
                _types.RemoveRange(_figureStart, _types.Count - _figureStart);
                _xy.RemoveRange(_figureStart * 2, _xy.Count - _figureStart * 2);
            }
            else
            {
                _types[_types.Count - 1] |= 128;
            }

            _figureStart = -1;
        }

        internal GlyphOutline ToOutline()
        {
            Close();
            return new GlyphOutline(_xy.ToArray(), _types.ToArray());
        }
    }
}

/// <summary>The points and point types (<c>PathPointType</c> values, with 128 on the last point of a closed figure) of one glyph in font units, y up.</summary>
internal sealed class GlyphOutline
{
    internal GlyphOutline(double[] xy, byte[] types)
    {
        Xy = xy;
        Types = types;
    }

    internal double[] Xy { get; }

    internal byte[] Types { get; }

    internal int PointCount => Types.Length;
}
