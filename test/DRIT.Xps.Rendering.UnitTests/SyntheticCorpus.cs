using DRIT.Drawing.Font;
using DRIT.Drawing.Font.Core;
using DRIT.Drawing.Font.Glyphs;
using DRIT.Drawing.Font.Sources;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Options;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// The pages of <c>test/corpus/rendering</c>: small packages that use paths only (fills, strokes, clips, transforms, no text, images or gradients), so that the
/// comparison with MuPDF (<c>tools/rendering</c>) measures what the renderer can draw. They are made here, written deterministically and committed; a test
/// fails when a committed file differs from what this code produces, and <c>DRIT_XPS_WRITE_CORPUS=1</c> rewrites them.
/// </summary>
internal static class SyntheticCorpus
{
    internal const string WriteVariable = "DRIT_XPS_WRITE_CORPUS";

    internal static IReadOnlyDictionary<string, Func<XpsPackage>> Files { get; } = new Dictionary<string, Func<XpsPackage>>(StringComparer.Ordinal)
    {
        ["paths-fills.xps"] = Fills,
        ["paths-strokes.xps"] = Strokes,
        ["paths-clips-transforms.xps"] = ClipsAndTransforms,
        ["text-latin.xps"] = TextLatin,
        ["text-direction-style.xps"] = TextDirectionAndStyle,
        ["images-basic.xps"] = ImagesBasic,
        ["images-tiles.xps"] = ImagesTiles,
        ["gradients.xps"] = Gradients,
        ["compositing.xps"] = Compositing,
    };

    internal static byte[] Write(XpsPackage package)
    {
        using var stream = new MemoryStream();
        package.Save(stream, new XpsWriteOptions { DeterministicOutput = true });
        return stream.ToArray();
    }

    private static XpsPathGeometry Geometry(params XpsPathFigure[] figures)
    {
        var geometry = new XpsPathGeometry();
        foreach (var figure in figures)
        {
            geometry.Figures.Add(figure);
        }

        return geometry;
    }

    private static XpsPathFigure Poly(bool closed, params (double X, double Y)[] points)
    {
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(points[0].X, points[0].Y), IsClosed = closed };
        figure.Segments.Add(new XpsPolyLineSegment { Points = points.Skip(1).Select(p => new XpsPoint(p.X, p.Y)).ToArray() });
        return figure;
    }

    private static XpsPathFigure Circle(double cx, double cy, double r)
    {
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(cx - r, cy), IsClosed = true };
        figure.Segments.Add(new XpsArcSegment { Point = new XpsPoint(cx + r, cy), Size = new XpsSize(r, r), SweepDirection = XpsSweepDirection.Clockwise });
        figure.Segments.Add(new XpsArcSegment { Point = new XpsPoint(cx - r, cy), Size = new XpsSize(r, r), SweepDirection = XpsSweepDirection.Clockwise });
        return figure;
    }

    private static XpsPathFigure Star(double cx, double cy, double r)
    {
        var points = Enumerable.Range(0, 5).Select(i => (cx + r * Math.Sin(i * 4 * Math.PI / 5), cy - r * Math.Cos(i * 4 * Math.PI / 5))).ToArray();
        return Poly(true, points);
    }

    private static XpsPathNode Filled(XpsPathGeometry geometry, XpsBrush fill, XpsFillRule rule = XpsFillRule.EvenOdd)
    {
        geometry.FillRule = rule;
        return new XpsPathNode { Data = geometry, Fill = fill };
    }

    private static XpsPackage Fills() => Package(t =>
    {
        t.Children.Add(Rect(20, 20, 100, 70, Solid(200, 40, 40)));
        t.Children.Add(Rect(60, 50, 100, 70, Solid(40, 90, 200, 160)));
        t.Children.Add(Filled(Geometry(Circle(250, 70, 45)), Solid(30, 140, 60)));
        t.Children.Add(Filled(Geometry(Star(80, 210, 60)), Solid(120, 0, 120), XpsFillRule.EvenOdd));
        t.Children.Add(Filled(Geometry(Star(220, 210, 60)), Solid(255, 140, 0), XpsFillRule.NonZero));

        var curve = new XpsPathFigure { StartPoint = new XpsPoint(300, 120), IsClosed = true };
        curve.Segments.Add(new XpsPolyBezierSegment { Points = new[] { new XpsPoint(380, 100), new XpsPoint(390, 200), new XpsPoint(320, 250) } });
        curve.Segments.Add(new XpsPolyQuadraticBezierSegment { Points = new[] { new XpsPoint(290, 190), new XpsPoint(300, 120) } });
        t.Children.Add(Filled(Geometry(curve), Solid(0, 130, 160)));

        var holed = Geometry(Poly(true, (20, 250), (140, 250), (140, 290), (20, 290)), Poly(true, (40, 262), (120, 262), (120, 278), (40, 278)));
        t.Children.Add(Filled(holed, Solid(60, 60, 60)));
        t.Children.Add(Filled(Geometry(Poly(true, (160, 270), (200, 255), (240, 270), (200, 290))), Solid(0, 0, 0, 90)));
    }, 400, 300);

    private static XpsPackage Strokes() => Package(t =>
    {
        // caps (flat, round, square) on thick lines
        var caps = new[] { XpsLineCap.Flat, XpsLineCap.Round, XpsLineCap.Square, XpsLineCap.Triangle };
        for (var i = 0; i < caps.Length; i++)
        {
            t.Children.Add(new XpsPathNode
            {
                Data = Geometry(Poly(false, (30, 30 + i * 28), (150, 30 + i * 28))), Stroke = Solid(0, 0, 0), StrokeThickness = 14,
                StrokeStartLineCap = caps[i], StrokeEndLineCap = caps[i],
            });
        }

        // joins: miter, round, bevel on the same zigzag, and a miter that is too long for its limit
        var joins = new[] { XpsLineJoin.Miter, XpsLineJoin.Round, XpsLineJoin.Bevel };
        for (var i = 0; i < joins.Length; i++)
        {
            t.Children.Add(new XpsPathNode
            {
                Data = Geometry(Poly(false, (200 + i * 65, 130), (225 + i * 65, 40), (250 + i * 65, 130))), Stroke = Solid(30, 90, 160), StrokeThickness = 12,
                StrokeLineJoin = joins[i],
            });
        }

        t.Children.Add(new XpsPathNode
        {
            Data = Geometry(Poly(false, (200, 200), (380, 215), (200, 230))), Stroke = Solid(160, 30, 30), StrokeThickness = 8,
            StrokeLineJoin = XpsLineJoin.Miter, StrokeMiterLimit = 3,
        });

        // thickness: hairlines and a ladder of widths
        for (var i = 0; i < 6; i++)
        {
            t.Children.Add(new XpsPathNode { Data = Geometry(Poly(false, (30 + i * 10, 160), (30 + i * 10, 230))), Stroke = Solid(0, 0, 0), StrokeThickness = i == 0 ? 0.25 : i });
        }

        // dashes with the three kinds of caps, and a dashed closed shape
        var dashCaps = new[] { XpsDashCap.Flat, XpsDashCap.Round, XpsDashCap.Triangle };
        for (var i = 0; i < dashCaps.Length; i++)
        {
            t.Children.Add(new XpsPathNode
            {
                Data = Geometry(Poly(false, (30, 255 + i * 14), (180, 255 + i * 14))), Stroke = Solid(0, 100, 0), StrokeThickness = 5,
                StrokeDashArray = new[] { 3.0, 2.0 }, StrokeDashCap = dashCaps[i],
            });
        }

        t.Children.Add(new XpsPathNode
        {
            Data = Geometry(Poly(true, (230, 250), (370, 250), (370, 290), (230, 290))), Stroke = Solid(120, 0, 120), StrokeThickness = 4,
            StrokeDashArray = new[] { 4.0, 2.0 }, StrokeDashOffset = 1.5,
        });

        // a curve stroked thick, filled and stroked
        var arc = new XpsPathFigure { StartPoint = new XpsPoint(200, 270), IsFilled = false };
        arc.Segments.Add(new XpsArcSegment { Point = new XpsPoint(215, 270), Size = new XpsSize(8, 8), SweepDirection = XpsSweepDirection.Clockwise, IsLargeArc = true });
        t.Children.Add(new XpsPathNode { Data = Geometry(arc), Stroke = Solid(0, 0, 0), StrokeThickness = 3 });
    }, 400, 300);

    private static XpsPackage ClipsAndTransforms() => Package(t =>
    {
        // nested canvases: translate, scale and rotate, with a rectangle in each
        var outer = new XpsCanvasNode { RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(1.5, 0, 0, 1.5, 20, 20) } };
        var inner = new XpsCanvasNode { RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(0.9, 0.3, -0.3, 0.9, 60, 10) } };
        inner.Children.Add(Rect(0, 0, 60, 40, Solid(200, 60, 40)));
        inner.Children.Add(new XpsPathNode { Data = Geometry(Poly(true, (0, 0), (60, 0), (60, 40), (0, 40))), Stroke = Solid(0, 0, 0), StrokeThickness = 3 });
        outer.Children.Add(Rect(0, 0, 50, 30, Solid(40, 90, 200)));
        outer.Children.Add(inner);
        t.Children.Add(outer);

        // a clip that is a triangle, one that is a circle, one rotated rectangle, each over a large fill
        XpsCanvasNode Clipped(XpsPathGeometry clip, XpsBrush fill, double x, double y)
        {
            var canvas = new XpsCanvasNode { Clip = clip, RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(1, 0, 0, 1, x, y) } };
            canvas.Children.Add(Rect(-20, -20, 140, 140, fill));
            canvas.Children.Add(new XpsPathNode { Data = Geometry(Poly(false, (0, 0), (100, 100))), Stroke = Solid(255, 255, 255), StrokeThickness = 6 });
            return canvas;
        }

        t.Children.Add(Clipped(Geometry(Poly(true, (50, 0), (100, 90), (0, 90))), Solid(30, 140, 60), 230, 20));
        t.Children.Add(Clipped(Geometry(Circle(50, 50, 45)), Solid(120, 0, 120), 20, 180));
        var turned = new XpsCanvasNode { RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(Math.Cos(Math.PI / 6), Math.Sin(Math.PI / 6), -Math.Sin(Math.PI / 6), Math.Cos(Math.PI / 6), 230, 190) } };
        var turnedInner = new XpsCanvasNode { Clip = Geometry(Poly(true, (0, 0), (100, 0), (100, 60), (0, 60))) };
        turnedInner.Children.Add(Rect(-50, -50, 300, 300, Solid(255, 140, 0)));
        turnedInner.Children.Add(new XpsPathNode { Data = Geometry(Poly(false, (0, 0), (100, 60))), Stroke = Solid(0, 0, 0), StrokeThickness = 4 });
        turned.Children.Add(turnedInner);
        t.Children.Add(turned);

        // an element with its own transform, an element with a clip and opacity
        var scaledStroke = new XpsPathNode
        {
            Data = Geometry(Poly(false, (10, 5), (40, 5), (40, 25))), Stroke = Solid(0, 0, 0), StrokeThickness = 2,
            RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(3, 0, 0, 1, 150, 200) },
        };
        t.Children.Add(scaledStroke);
        var faded = Rect(160, 130, 80, 40, Solid(0, 0, 0));
        faded.Opacity = 0.4;
        faded.Clip = Geometry(Poly(true, (170, 130), (240, 130), (240, 170), (160, 170)));
        t.Children.Add(faded);
    }, 400, 300);

    // ---- text pages: XpsTestSans (Lato, reduced to ASCII and renamed; Fonts/Lato-OFL.txt), glyph indices and advances as a producer writes them ----

    private const string TextFontPart = "/Resources/Fonts/6A0C4A2E-1B7D-4F31-9C55-0D2E8B7A1F43.odttf";

    private static readonly Lazy<IFont> TextFont = new(() => FontFactory.OpenCollection(new ByteContentStreamSource(TextPages.FontFile("XpsTestSans.ttf")))[0]);

    /// <summary>The indices of <paramref name="text"/> in the text font: glyph ids from the character map and advances in hundredths of the em (no kerning).</summary>
    private static string IndicesOf(string text)
    {
        var font = TextFont.Value;
        var entries = new List<XpsGlyphIndexEntry>();
        foreach (var c in text)
        {
            var glyph = font.Encoding.DecodeToGid(c) as GlyphUInt32Id ?? GlyphUInt32Id.NotDefId;
            var advance = font.Metrics.GetGlyphWidth(glyph) / font.Metrics.UnitsPerEM * 100.0;
            entries.Add(new XpsGlyphIndexEntry((int)glyph.Value, Math.Round(advance, 3)));
        }

        return XpsGlyphIndices.Format(entries);
    }

    private static XpsGlyphsNode Run(string text, double x, double y, double em, XpsBrush fill, string? indices = null) => new()
    {
        FontUri = TextFontPart, FontRenderingEmSize = em, OriginX = x, OriginY = y, UnicodeString = text, Indices = indices ?? IndicesOf(text), Fill = fill,
    };

    private static XpsPackage WithTextFont(XpsPackage package)
    {
        AddResource(package, package.Documents[0].Pages[0], TextFontPart, TextPages.ObfuscatedType, DRIT.Xps.Model.XpsFontObfuscation.Obfuscate(TextPages.FontFile("XpsTestSans.ttf"), TextFontPart));
        return package;
    }

    private static XpsPackage TextLatin() => WithTextFont(Package(t =>
    {
        t.Children.Add(Run("Hamburgefonstiv 0123456789", 20, 50, 32, Solid(0, 0, 0)));
        t.Children.Add(Run("The quick brown fox jumps over the lazy dog.", 20, 90, 16, Solid(30, 30, 30)));
        t.Children.Add(Run("Pack my box with five dozen liquor jugs. (9 pt)", 20, 110, 12, Solid(30, 30, 30)));
        t.Children.Add(Run("Sphinx of black quartz, judge my vow: tiny 7 pt text", 20, 126, 9.33, Solid(30, 30, 30)));
        t.Children.Add(Run("Coloured, translucent", 20, 165, 28, Solid(200, 30, 30, 128)));
        t.Children.Add(Run("overlap", 120, 175, 40, Solid(30, 60, 200, 128)));

        // a turned and a scaled canvas, and text cut by a clip
        var turned = new XpsCanvasNode { RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(Math.Cos(Math.PI / 6), Math.Sin(Math.PI / 6), -Math.Sin(Math.PI / 6), Math.Cos(Math.PI / 6), 330, 160) } };
        turned.Children.Add(Run("Turned thirty degrees", 0, 0, 20, Solid(0, 110, 60)));
        t.Children.Add(turned);

        var scaled = new XpsCanvasNode { RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(2.2, 0, 0, 0.8, 20, 260) } };
        scaled.Children.Add(Run("Stretched", 0, 20, 24, Solid(120, 0, 120)));
        t.Children.Add(scaled);

        var clipped = new XpsCanvasNode { Clip = Geometry(Poly(true, (260, 250), (380, 250), (380, 275), (260, 275))) };
        clipped.Children.Add(Run("Clipped by a rectangle", 250, 270, 26, Solid(0, 0, 0)));
        t.Children.Add(clipped);

        var faded = Run("Opacity of the element", 20, 330, 24, Solid(0, 0, 0));
        faded.Opacity = 0.35;
        t.Children.Add(faded);
    }, 600, 400));

    private static XpsPackage TextDirectionAndStyle() => WithTextFont(Package(t =>
    {
        t.Children.Add(Run("Left to right", 20, 40, 24, Solid(0, 0, 0)));

        // right to left: the origin is the right end; the glyphs are given in the order they are laid out (first = rightmost)
        var rtl = Run("Right to left", 580, 80, 24, Solid(0, 0, 0));
        rtl.BidiLevel = 1;
        t.Children.Add(rtl);

        // offsets: marks over base letters (uOffset, vOffset in hundredths of the em; the marks have the advances of the letters under them, so the pen
        // stays in step); a positive vOffset moves up, a positive uOffset moves right in left-to-right text and left in right-to-left text
        t.Children.Add(Run("aeiou", 20, 130, 36, Solid(0, 0, 0)));
        t.Children.Add(Run("'''''", 20, 130, 36, Solid(180, 0, 0), IndicesOverBase("'''''", "aeiou", 10, 60)));
        var rtlBase = Run("aeiou", 580, 130, 36, Solid(0, 0, 0));
        rtlBase.BidiLevel = 1;
        t.Children.Add(rtlBase);
        var marksRtl = Run("'''''", 580, 130, 36, Solid(0, 0, 180), IndicesOverBase("'''''", "aeiou", 10, 60));
        marksRtl.BidiLevel = 1;
        t.Children.Add(marksRtl);

        // style simulations
        t.Children.Add(Run("Regular text", 20, 190, 26, Solid(0, 0, 0)));
        var bold = Run("Bold simulation", 20, 225, 26, Solid(0, 0, 0), IndicesOf("Bold simulation"));
        bold.StyleSimulations = XpsStyleSimulations.BoldSimulation;
        t.Children.Add(bold);
        var italic = Run("Italic simulation", 20, 260, 26, Solid(0, 0, 0));
        italic.StyleSimulations = XpsStyleSimulations.ItalicSimulation;
        t.Children.Add(italic);
        var both = Run("Bold italic", 20, 295, 26, Solid(0, 0, 0));
        both.StyleSimulations = XpsStyleSimulations.BoldItalicSimulation;
        t.Children.Add(both);

        // sideways text in a canvas turned a quarter turn clockwise: the letters stand up again, the run runs down the page
        var column = new XpsCanvasNode { RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(0, 1, -1, 0, 540, 150) } };
        var sideways = Run("Sideways", 0, 0, 22, Solid(0, 100, 0));
        sideways.IsSideways = true;
        column.Children.Add(sideways);
        t.Children.Add(column);

        t.Children.Add(Run("Sized 8 / 11 / 14 / 20 / 28", 20, 340, 8, Solid(0, 0, 0)));
        t.Children.Add(Run("11", 150, 340, 11, Solid(0, 0, 0)));
        t.Children.Add(Run("14", 185, 340, 14, Solid(0, 0, 0)));
        t.Children.Add(Run("20", 225, 340, 20, Solid(0, 0, 0)));
        t.Children.Add(Run("28", 280, 340, 28, Solid(0, 0, 0)));
    }, 600, 400));

    // the glyphs of `marks` with the advances of the letters of `baseText` (so the pen stays in step with them) and the given offsets
    private static string IndicesOverBase(string marks, string baseText, double uOffset, double vOffset)
    {
        var font = TextFont.Value;
        var entries = new List<XpsGlyphIndexEntry>();
        for (var i = 0; i < marks.Length; i++)
        {
            var glyph = font.Encoding.DecodeToGid(marks[i]) as GlyphUInt32Id ?? GlyphUInt32Id.NotDefId;
            var under = font.Encoding.DecodeToGid(baseText[i]) as GlyphUInt32Id ?? GlyphUInt32Id.NotDefId;
            var advance = font.Metrics.GetGlyphWidth(under) / font.Metrics.UnitsPerEM * 100.0;
            entries.Add(new XpsGlyphIndexEntry((int)glyph.Value, Math.Round(advance, 3), uOffset, vOffset));
        }

        return XpsGlyphIndices.Format(entries);
    }

    // ---- image pages: images made by the encoders of DRIT.Drawing from formulas, so that the pages are deterministic ----

    private const string PhotoPart = "/Resources/Images/photo.png";
    private const string PhotoJpegPart = "/Resources/Images/photo.jpg";
    private const string CutoutPart = "/Resources/Images/cutout.png";
    private const string DensePart = "/Resources/Images/dense.png";
    private const string PatternPart = "/Resources/Images/pattern.png";

    private static DRIT.Drawing.Colors.Color PhotoPixel(int x, int y)
    {
        double Wave(double v) => 128 + 127 * Math.Sin(v);
        var r = Wave(x / 17.0 + y / 41.0);
        var g = Wave(x / 29.0 - y / 13.0);
        var b = Wave((x + y) / 23.0 + 2);
        var dx = x - 80;
        var dy = y - 60;
        if (dx * dx + dy * dy < 900)
        {
            return DRIT.Drawing.Colors.Color.FromArgb(255, 250, 240, 60);
        }

        if (x % 16 < 2 || y % 16 < 2)
        {
            r *= 0.6;
            g *= 0.6;
            b *= 0.6;
        }

        return DRIT.Drawing.Colors.Color.FromArgb(255, (int)r, (int)g, (int)b);
    }

    // 16 x 16: four coloured quarters, a white diagonal in the first, so that a mirrored tile can be told from the original
    private static DRIT.Drawing.Colors.Color PatternPixel(int x, int y)
    {
        if (x < 8 && y < 8 && x == y)
        {
            return DRIT.Drawing.Colors.Color.White;
        }

        return (x < 8, y < 8) switch
        {
            (true, true) => DRIT.Drawing.Colors.Color.FromArgb(255, 220, 30, 30),
            (false, true) => DRIT.Drawing.Colors.Color.FromArgb(255, 30, 160, 60),
            (true, false) => DRIT.Drawing.Colors.Color.FromArgb(255, 30, 60, 220),
            _ => DRIT.Drawing.Colors.Color.FromArgb(255, 240, 200, 20),
        };
    }

    private static byte[] Encode(int width, int height, Func<int, int, DRIT.Drawing.Colors.Color> pixel, DRIT.Drawing.Imaging.ImageFormat format)
    {
        using var bitmap = new DRIT.Drawing.Imaging.Bitmap(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, pixel(x, y));
            }
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, format);
        return stream.ToArray();
    }

    private static XpsImageBrush ImageBrush(string source, XpsRect viewbox, XpsRect viewport, XpsTileMode mode = XpsTileMode.None, double opacity = 1) => new()
    {
        ImageSource = source, Viewbox = viewbox, Viewport = viewport, TileMode = mode, Opacity = opacity,
    };

    private static XpsPathNode Shape(XpsPathGeometry geometry, XpsBrush? fill = null, XpsBrush? stroke = null, double thickness = 1) =>
        new() { Data = geometry, Fill = fill, Stroke = stroke, StrokeThickness = thickness };

    private static XpsPackage WithImages(XpsPackage package, params (string Part, byte[] Bytes, string Type)[] images)
    {
        foreach (var (part, bytes, type) in images)
        {
            AddResource(package, package.Documents[0].Pages[0], part, type, bytes);
        }

        return package;
    }

    private static XpsPackage ImagesBasic() => WithImages(Package(t =>
    {
        t.Children.Add(Shape(Geometry(Poly(true, (0, 0), (600, 0), (600, 400), (0, 400))), Solid(235, 235, 245)));

        // the photograph at its own size, enlarged and reduced, as PNG and as JPEG
        t.Children.Add(Shape(Geometry(Poly(true, (20, 20), (180, 20), (180, 140), (20, 140))), ImageBrush(PhotoPart, new XpsRect(0, 0, 160, 120), new XpsRect(20, 20, 160, 120))));
        t.Children.Add(Shape(Geometry(Poly(true, (200, 20), (440, 20), (440, 200), (200, 200))), ImageBrush(PhotoPart, new XpsRect(0, 0, 160, 120), new XpsRect(200, 20, 240, 180))));
        t.Children.Add(Shape(Geometry(Poly(true, (460, 20), (520, 20), (520, 65), (460, 65))), ImageBrush(PhotoPart, new XpsRect(0, 0, 160, 120), new XpsRect(460, 20, 60, 45))));
        t.Children.Add(Shape(Geometry(Poly(true, (20, 160), (180, 160), (180, 280), (20, 280))), ImageBrush(PhotoJpegPart, new XpsRect(0, 0, 160, 120), new XpsRect(20, 160, 160, 120))));

        // a crop; a very dense image shown small; an image with a transparent cut-out over a coloured shape; the photograph with a brush opacity
        t.Children.Add(Shape(Geometry(Poly(true, (200, 220), (320, 220), (320, 300), (200, 300))), ImageBrush(PhotoPart, new XpsRect(40, 30, 80, 60), new XpsRect(200, 220, 120, 80))));
        t.Children.Add(Shape(Geometry(Poly(true, (340, 220), (420, 220), (420, 280), (340, 280))), ImageBrush(DensePart, new XpsRect(0, 0, 320, 240), new XpsRect(340, 220, 80, 60))));
        t.Children.Add(Shape(Geometry(Poly(true, (440, 90), (580, 90), (580, 190), (440, 190))), Solid(200, 40, 40)));
        t.Children.Add(Shape(Geometry(Poly(true, (450, 100), (570, 100), (570, 180), (450, 180))), ImageBrush(CutoutPart, new XpsRect(0, 0, 120, 80), new XpsRect(450, 100, 120, 80))));
        t.Children.Add(Shape(Geometry(Poly(true, (440, 220), (580, 220), (580, 300), (440, 300))), ImageBrush(PhotoPart, new XpsRect(0, 0, 160, 120), new XpsRect(440, 220, 140, 80), opacity: 0.5)));

        // an ellipse, a stroke and a turned canvas filled with the image: the edges are anti-aliased
        t.Children.Add(Shape(Geometry(Circle(100, 340, 45)), ImageBrush(PhotoPart, new XpsRect(0, 0, 160, 120), new XpsRect(55, 295, 90, 90))));
        t.Children.Add(Shape(Geometry(Poly(false, (200, 345), (320, 345))), null, ImageBrush(PhotoPart, new XpsRect(0, 0, 160, 120), new XpsRect(200, 320, 120, 50)), 18));
        var turned = new XpsCanvasNode { RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(Math.Cos(Math.PI / 9), Math.Sin(Math.PI / 9), -Math.Sin(Math.PI / 9), Math.Cos(Math.PI / 9), 400, 310) } };
        turned.Children.Add(Shape(Geometry(Poly(true, (0, 0), (110, 0), (110, 70), (0, 70))), ImageBrush(PhotoPart, new XpsRect(0, 0, 160, 120), new XpsRect(0, 0, 110, 70))));
        t.Children.Add(turned);
    }, 600, 400),
        (PhotoPart, Encode(160, 120, PhotoPixel, DRIT.Drawing.Imaging.ImageFormat.Png), "image/png"),
        (PhotoJpegPart, Encode(160, 120, PhotoPixel, DRIT.Drawing.Imaging.ImageFormat.Jpeg), "image/jpeg"),
        (CutoutPart, Encode(120, 80, (x, y) => (x - 60) * (x - 60) / 2000.0 + (y - 40) * (y - 40) / 700.0 < 1 ? DRIT.Drawing.Colors.Color.FromArgb(0, 0, 0, 0) : PhotoPixel(x, y), DRIT.Drawing.Imaging.ImageFormat.Png), "image/png"),
        (DensePart, Encode(320, 240, (x, y) => (x + y) % 2 == 0 ? DRIT.Drawing.Colors.Color.Black : DRIT.Drawing.Colors.Color.White, DRIT.Drawing.Imaging.ImageFormat.Png), "image/png"));

    private static XpsPackage ImagesTiles() => WithTextFont(WithImages(Package(t =>
    {
        t.Children.Add(Shape(Geometry(Poly(true, (0, 0), (600, 0), (600, 400), (0, 400))), Solid(250, 250, 250)));

        // the four tile modes on rectangles 3.25 tiles wide and 2.5 tiles high (the tile is 40 x 40 units)
        var modes = new[] { XpsTileMode.Tile, XpsTileMode.FlipX, XpsTileMode.FlipY, XpsTileMode.FlipXY };
        for (var i = 0; i < modes.Length; i++)
        {
            var x = 20 + i * 145.0;
            t.Children.Add(Shape(Geometry(Poly(true, (x, 20), (x + 130, 20), (x + 130, 120), (x, 120))), ImageBrush(PatternPart, new XpsRect(0, 0, 16, 16), new XpsRect(x + 3, 23, 40, 40), modes[i])));
        }

        // a viewport larger than the shape, with None: only the middle of the tile shows
        t.Children.Add(Shape(Geometry(Poly(true, (20, 140), (140, 140), (140, 240), (20, 240))), ImageBrush(PatternPart, new XpsRect(0, 0, 16, 16), new XpsRect(40, 150, 80, 80))));

        // a brush transform: rotated 30 degrees and tiled over a circle; skewed over a rectangle; a stroked circle
        var rotated = ImageBrush(PatternPart, new XpsRect(0, 0, 16, 16), new XpsRect(0, 0, 32, 32), XpsTileMode.Tile);
        rotated.Transform = new XpsMatrixTransform { Matrix = new XpsMatrix(Math.Cos(Math.PI / 6), Math.Sin(Math.PI / 6), -Math.Sin(Math.PI / 6), Math.Cos(Math.PI / 6), 180, 150) };
        t.Children.Add(Shape(Geometry(Circle(230, 190, 55)), rotated));
        var skewed = ImageBrush(PatternPart, new XpsRect(0, 0, 16, 16), new XpsRect(0, 0, 24, 24), XpsTileMode.FlipXY);
        skewed.Transform = new XpsMatrixTransform { Matrix = new XpsMatrix(1, 0, 0.5, 1, 340, 150) };
        t.Children.Add(Shape(Geometry(Poly(true, (320, 150), (440, 150), (440, 250), (320, 250))), skewed));
        t.Children.Add(Shape(Geometry(Circle(520, 190, 45)), null, ImageBrush(PatternPart, new XpsRect(0, 0, 16, 16), new XpsRect(470, 140, 20, 20), XpsTileMode.FlipX), 16));

        // a tile smaller than a pixel (the average colour), one reduced to a quarter, one enlarged ten times
        t.Children.Add(Shape(Geometry(Poly(true, (20, 270), (120, 270), (120, 330), (20, 330))), ImageBrush(PatternPart, new XpsRect(0, 0, 16, 16), new XpsRect(20, 270, 0.5, 0.5), XpsTileMode.Tile)));
        t.Children.Add(Shape(Geometry(Poly(true, (140, 270), (240, 270), (240, 330), (140, 330))), ImageBrush(PatternPart, new XpsRect(0, 0, 16, 16), new XpsRect(140, 270, 4, 4), XpsTileMode.Tile)));
        t.Children.Add(Shape(Geometry(Poly(true, (260, 270), (360, 270), (360, 330), (260, 330))), ImageBrush(PatternPart, new XpsRect(0, 0, 16, 16), new XpsRect(260, 270, 160, 160), XpsTileMode.Tile)));

        // text filled with an image
        t.Children.Add(new XpsGlyphsNode
        {
            FontUri = TextFontPart, FontRenderingEmSize = 54, OriginX = 380, OriginY = 330, UnicodeString = "Image", Indices = IndicesOf("Image"),
            Fill = ImageBrush(PatternPart, new XpsRect(0, 0, 16, 16), new XpsRect(380, 285, 24, 24), XpsTileMode.FlipXY),
        });
    }, 600, 400), (PatternPart, Encode(16, 16, PatternPixel, DRIT.Drawing.Imaging.ImageFormat.Png), "image/png")));

    // ---- gradient page: a grid of cells, one gradient each (the cells of the oracle experiments of phase 4), then a stroke and text ----

    private static XpsLinearGradientBrush Lin(
        (double X, double Y) start, (double X, double Y) end, (XpsColor Color, double Offset)[] stops, XpsSpreadMethod spread = XpsSpreadMethod.Pad,
        XpsColorInterpolationMode mode = XpsColorInterpolationMode.SRgbLinearInterpolation, XpsMatrix? transform = null, double opacity = 1)
    {
        var brush = new XpsLinearGradientBrush
        {
            StartPoint = new XpsPoint(start.X, start.Y), EndPoint = new XpsPoint(end.X, end.Y), SpreadMethod = spread, ColorInterpolationMode = mode, Opacity = opacity,
        };
        foreach (var (color, offset) in stops)
        {
            brush.GradientStops.Add(new XpsGradientStop { Color = color, Offset = offset });
        }

        brush.Transform = transform is { } m ? new XpsMatrixTransform { Matrix = m } : null;
        return brush;
    }

    private static XpsRadialGradientBrush Rad(
        (double X, double Y) center, double rx, double ry, (double X, double Y) origin, (XpsColor Color, double Offset)[] stops, XpsSpreadMethod spread = XpsSpreadMethod.Pad,
        XpsMatrix? transform = null)
    {
        var brush = new XpsRadialGradientBrush
        {
            Center = new XpsPoint(center.X, center.Y), RadiusX = rx, RadiusY = ry, GradientOrigin = new XpsPoint(origin.X, origin.Y), SpreadMethod = spread,
        };
        foreach (var (color, offset) in stops)
        {
            brush.GradientStops.Add(new XpsGradientStop { Color = color, Offset = offset });
        }

        brush.Transform = transform is { } m ? new XpsMatrixTransform { Matrix = m } : null;
        return brush;
    }

    private static XpsColor Rgb(byte r, byte g, byte b, byte a = 255) => XpsColor.FromArgb(a, r, g, b);

    private static XpsPackage Gradients() => WithTextFont(Package(t =>
    {
        var redBlue = new[] { (Rgb(255, 0, 0), 0.0), (Rgb(0, 0, 255), 1.0) };
        var cells = new List<XpsBrush>
        {
            Lin((20, 0), (80, 0), redBlue),
            Lin((40, 0), (60, 0), redBlue, XpsSpreadMethod.Reflect),
            Lin((40, 0), (60, 0), redBlue, XpsSpreadMethod.Repeat),
            Lin((10, 10), (90, 90), new[] { (Rgb(255, 255, 0), 0.0), (Rgb(0, 0, 255), 1.0) }),
            Lin((0, 0), (90, 0), new[] { (Rgb(255, 0, 0), 0.0), (Rgb(0, 0, 255, 0), 1.0) }),
            Lin((0, 0), (90, 0), new[] { (Rgb(255, 0, 0), 0.0), (Rgb(0, 128, 0, 128), 0.5), (Rgb(0, 0, 255), 1.0) }),
            Lin((0, 0), (90, 0), new[] { (Rgb(0, 0, 0), 0.0), (Rgb(255, 255, 255), 1.0) }),
            Lin((0, 0), (90, 0), new[] { (Rgb(0, 0, 0), 0.0), (Rgb(255, 255, 255), 1.0) }, mode: XpsColorInterpolationMode.ScRgbLinearInterpolation),
            Lin((0, 0), (90, 0), new[] { (XpsColor.FromScRgb(1, 0, 0, 0), 0.0), (XpsColor.FromScRgb(1, 1, 1, 1), 0.5), (XpsColor.FromScRgb(1, 0, 0, 1), 1.0) }),
            Lin((0, 0), (90, 0), new[] { (Rgb(255, 0, 0), 0.0), (Rgb(255, 0, 0), 0.5), (Rgb(0, 0, 255), 0.5), (Rgb(0, 0, 255), 1.0) }),
            Lin((0, 0), (90, 0), new[] { (Rgb(0, 0, 255), 1.0), (Rgb(255, 0, 0), 0.0), (Rgb(0, 255, 0), 0.5) }),
            Lin((0, 0), (90, 0), new[] { (Rgb(255, 0, 0), -0.5), (Rgb(0, 255, 0), 0.5), (Rgb(0, 0, 255), 1.5) }),
            Lin((0, 0), (90, 0), new[] { (Rgb(255, 0, 0), 0.3), (Rgb(0, 0, 255), 0.7) }),
            Rad((45, 45), 40, 40, (45, 45), redBlue),
            Rad((45, 45), 40, 22, (45, 45), redBlue),
            Rad((45, 45), 40, 40, (27, 36), redBlue),
            Rad((45, 45), 36, 36, (81, 45), redBlue),
            Rad((45, 45), 18, 18, (85, 45), redBlue),
            Rad((45, 45), 18, 18, (45, 45), redBlue, XpsSpreadMethod.Reflect),
            Rad((45, 45), 18, 18, (45, 45), redBlue, XpsSpreadMethod.Repeat),
            Rad((45, 45), 22, 22, (31, 45), redBlue, XpsSpreadMethod.Repeat),
            Lin((0, 0), (40, 0), redBlue, XpsSpreadMethod.Repeat, transform: new XpsMatrix(0.866, 0.5, -0.5, 0.866, 20, 0)),
            Lin((0, 0), (45, 0), redBlue, XpsSpreadMethod.Reflect, transform: new XpsMatrix(1, 0, 0.7, 1, 0, 0)),
            Rad((0, 0), 40, 18, (0, 0), redBlue, transform: new XpsMatrix(0.866, 0.5, -0.5, 0.866, 45, 45)),
            Lin((0, 0), (90, 0), redBlue, opacity: 0.5),
        };
        t.Children.Add(Shape(Geometry(Poly(true, (0, 0), (600, 0), (600, 560), (0, 560))), Solid(245, 245, 235)));
        for (var i = 0; i < cells.Count; i++)
        {
            var canvas = new XpsCanvasNode { RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(1, 0, 0, 1, 5 + i % 6 * 100, 5 + i / 6 * 100) } };
            canvas.Children.Add(Shape(Geometry(Poly(true, (0, 0), (90, 0), (90, 90), (0, 90))), cells[i]));
            t.Children.Add(canvas);
        }

        // a stroke, a circle (anti-aliased edge) and text filled with gradients
        t.Children.Add(Shape(Geometry(Poly(false, (20, 440), (280, 440))), null, Lin((20, 0), (280, 0), new[] { (Rgb(255, 128, 0), 0.0), (Rgb(0, 128, 255), 1.0) }), 24));
        t.Children.Add(Shape(Geometry(Circle(340, 460, 40)), Rad((340, 460), 40, 40, (325, 445), new[] { (Rgb(255, 255, 255), 0.0), (Rgb(0, 100, 0), 1.0) })));
        t.Children.Add(new XpsGlyphsNode
        {
            FontUri = TextFontPart, FontRenderingEmSize = 54, OriginX = 400, OriginY = 485, UnicodeString = "Grad", Indices = IndicesOf("Grad"),
            Fill = Lin((400, 0), (560, 0), new[] { (Rgb(200, 0, 0), 0.0), (Rgb(255, 200, 0), 0.5), (Rgb(0, 0, 200), 1.0) }),
        });
    }, 610, 560));

    // ---- compositing page: a grid of cells over a striped backdrop (so that transparency shows): groups, masks, visual brushes, aliased edges ----

    private const string MaskPart = "/Resources/Images/mask.png";

    private static XpsCanvasNode Group(double opacity, params XpsVisualNode[] children)
    {
        var canvas = new XpsCanvasNode { Opacity = opacity };
        foreach (var child in children)
        {
            canvas.Children.Add(child);
        }

        return canvas;
    }

    private static T WithMask<T>(T node, XpsBrush mask) where T : XpsVisualNode
    {
        node.OpacityMask = mask;
        return node;
    }

    private static XpsMatrixTransform Matrix(double m11, double m12, double m21, double m22, double dx, double dy) => new() { Matrix = new XpsMatrix(m11, m12, m21, m22, dx, dy) };

    // a 20 x 20 tile: a red disc and a blue cross on a pale ground
    private static XpsCanvasNode TileVisual()
    {
        var canvas = new XpsCanvasNode();
        canvas.Children.Add(Shape(Geometry(Poly(true, (0, 0), (20, 0), (20, 20), (0, 20))), Solid(250, 245, 210)));
        canvas.Children.Add(Shape(Geometry(Circle(10, 10, 6)), Solid(210, 30, 30)));
        canvas.Children.Add(Shape(Geometry(Poly(false, (0, 0), (20, 20))), null, Solid(30, 60, 200), 2));
        return canvas;
    }

    private static XpsVisualBrush VisualOf(XpsVisualNode visual, XpsRect viewbox, XpsRect viewport, XpsTileMode mode = XpsTileMode.Tile, XpsMatrix? transform = null, double opacity = 1) => new()
    {
        Visual = visual, Viewbox = viewbox, Viewport = viewport, TileMode = mode, Opacity = opacity, Transform = transform is { } m ? new XpsMatrixTransform { Matrix = m } : null,
    };

    private static XpsPackage Compositing() => WithTextFont(WithImages(Package(t =>
    {
        var cell = Geometry(Poly(true, (0, 0), (90, 0), (90, 90), (0, 90)));
        var cells = new List<Action<XpsCanvasNode>>();

        // groups: the overlap of a group with opacity is not darker
        cells.Add(c => c.Children.Add(Group(0.5, Rect(10, 10, 50, 50, Solid(220, 30, 30)), Rect(35, 35, 50, 50, Solid(30, 160, 60)))));
        cells.Add(c => c.Children.Add(new XpsPathNode
        {
            Data = Geometry(Poly(true, (20, 20), (70, 20), (70, 70), (20, 70))), Fill = Solid(220, 30, 30), Stroke = Solid(0, 0, 0), StrokeThickness = 14, Opacity = 0.5,
        }));
        cells.Add(c => c.Children.Add(Group(0.5, Group(0.5, Rect(10, 10, 45, 45, Solid(220, 30, 30)), Rect(30, 30, 45, 45, Solid(30, 60, 220))), Rect(50, 5, 35, 35, Solid(30, 160, 60)))));
        cells.Add(c =>
        {
            var group = Group(0.7, Shape(Geometry(Circle(45, 45, 30)), Solid(250, 140, 0)), Shape(Geometry(Star(45, 45, 38)), null, Solid(60, 0, 100), 6));
            group.RenderTransform = Matrix(0.9, 0.3, -0.3, 0.9, 10, 0);
            c.Children.Add(group);
        });

        // opacity masks
        cells.Add(c => c.Children.Add(WithMask(Rect(0, 0, 90, 90, Solid(0, 0, 0)), Lin((0, 0), (90, 0), new[] { (Rgb(0, 0, 0, 0), 0.0), (Rgb(0, 0, 0, 255), 1.0) }))));
        cells.Add(c => c.Children.Add(WithMask(
            Group(1, Rect(0, 0, 90, 45, Solid(220, 30, 30)), Shape(Geometry(Circle(45, 55, 30)), Solid(30, 160, 60))),
            Rad((45, 45), 45, 45, (45, 45), new[] { (Rgb(0, 0, 0, 255), 0.0), (Rgb(0, 0, 0, 0), 1.0) }))));
        cells.Add(c => c.Children.Add(WithMask(
            Shape(Geometry(Poly(true, (0, 0), (90, 0), (90, 90), (0, 90))), Lin((0, 0), (90, 90), new[] { (Rgb(255, 255, 0), 0.0), (Rgb(0, 0, 255), 1.0) })),
            ImageBrush(MaskPart, new XpsRect(0, 0, 64, 64), new XpsRect(0, 0, 90, 90)))));
        cells.Add(c => c.Children.Add(WithMask(
            new XpsPathNode { Data = Geometry(Poly(true, (15, 15), (75, 15), (75, 75), (15, 75))), Fill = Solid(220, 30, 30), Stroke = Solid(0, 0, 0), StrokeThickness = 12 },
            Lin((0, 0), (90, 90), new[] { (Rgb(0, 0, 0, 255), 0.0), (Rgb(0, 0, 0, 20), 1.0) }))));
        cells.Add(c =>
        {
            var group = WithMask(Group(0.6, Rect(10, 10, 50, 50, Solid(220, 30, 30)), Rect(35, 35, 50, 50, Solid(30, 60, 220))), Lin((0, 0), (90, 0), new[] { (Rgb(0, 0, 0, 255), 0.0), (Rgb(0, 0, 0, 40), 1.0) }));
            c.Children.Add(group);
        });
        cells.Add(c =>
        {
            var group = WithMask(Group(1, Rect(0, 0, 90, 90, Solid(30, 130, 60))), Lin((0, 0), (90, 0), new[] { (Rgb(0, 0, 0, 255), 0.0), (Rgb(0, 0, 0, 0), 1.0) }));
            group.RenderTransform = Matrix(0.8, 0.45, -0.45, 0.8, 35, 0);
            c.Children.Add(group);
        });

        // visual brushes
        cells.Add(c => c.Children.Add(Shape(Geometry(Poly(true, (0, 0), (90, 0), (90, 90), (0, 90))), VisualOf(TileVisual(), new XpsRect(0, 0, 20, 20), new XpsRect(0, 0, 20, 20)))));
        cells.Add(c => c.Children.Add(Shape(Geometry(Poly(true, (0, 0), (90, 0), (90, 90), (0, 90))), VisualOf(TileVisual(), new XpsRect(0, 0, 20, 20), new XpsRect(0, 0, 30, 30), XpsTileMode.FlipXY))));
        cells.Add(c => c.Children.Add(Shape(Geometry(Poly(true, (0, 0), (90, 0), (90, 90), (0, 90))), VisualOf(TileVisual(), new XpsRect(0, 0, 20, 20), new XpsRect(0, 0, 17.5, 17.5), XpsTileMode.Tile, new XpsMatrix(0.866, 0.5, -0.5, 0.866, 20, 0)))));
        cells.Add(c => c.Children.Add(WithMask(
            Shape(Geometry(Poly(true, (0, 0), (90, 0), (90, 90), (0, 90))), Lin((0, 0), (90, 0), new[] { (Rgb(255, 255, 0), 0.0), (Rgb(0, 0, 255), 1.0) })),
            VisualOf(Group(1, Rect(0, 0, 10, 20, Solid(0, 0, 0))), new XpsRect(0, 0, 20, 20), new XpsRect(0, 0, 20, 20)))));
        cells.Add(c =>
        {
            c.Children.Add(Shape(Geometry(Circle(24, 45, 20)), Solid(0, 0, 0)));
            c.Children.Add(Shape(Geometry(Circle(66, 45, 20)), Solid(0, 0, 0)).WithAliasedEdges());
            c.Children.Add(Shape(Geometry(Poly(false, (5, 80), (85, 70))), null, Solid(0, 0, 0), 1.5));
            c.Children.Add(Shape(Geometry(Poly(false, (5, 88), (85, 78))), null, Solid(0, 0, 0), 1.5).WithAliasedEdges());
        });
        cells.Add(c => c.Children.Add(Shape(Geometry(Poly(false, (10, 45), (80, 45))), null, VisualOf(TileVisual(), new XpsRect(0, 0, 20, 20), new XpsRect(0, 0, 20, 20)), 30)));
        cells.Add(c =>
        {
            var inner = Group(1, Shape(Geometry(Poly(true, (0, 0), (40, 0), (40, 40), (0, 40))), VisualOf(TileVisual(), new XpsRect(0, 0, 20, 20), new XpsRect(0, 0, 10, 10))));
            c.Children.Add(Shape(Geometry(Poly(true, (0, 0), (90, 0), (90, 90), (0, 90))), VisualOf(inner, new XpsRect(0, 0, 40, 40), new XpsRect(0, 0, 45, 45))));
        });
        cells.Add(c => c.Children.Add(Shape(Geometry(Poly(true, (0, 0), (90, 0), (90, 90), (0, 90))), VisualOf(TileVisual(), new XpsRect(0, 0, 20, 20), new XpsRect(20, 20, 50, 50), XpsTileMode.None))));
        cells.Add(c =>
        {
            var image = Shape(Geometry(Poly(true, (0, 0), (60, 0), (60, 60), (0, 60))), ImageBrush(PatternPart, new XpsRect(0, 0, 16, 16), new XpsRect(0, 0, 60, 60)));
            c.Children.Add(Group(0.5, image, Shape(Geometry(Circle(55, 55, 28)), Solid(220, 30, 30))));
        });

        // text, masks of masks, an opacity with a clip
        cells.Add(c =>
        {
            c.Children.Add(Group(0.5, Rect(10, 20, 70, 30, Solid(220, 30, 30)), new XpsGlyphsNode
            {
                FontUri = TextFontPart, FontRenderingEmSize = 54, OriginX = 8, OriginY = 62, UnicodeString = "Ag", Indices = IndicesOf("Ag"), Fill = Solid(0, 0, 0),
            }));
        });
        cells.Add(c => c.Children.Add(WithMask(
            new XpsGlyphsNode { FontUri = TextFontPart, FontRenderingEmSize = 60, OriginX = 4, OriginY = 62, UnicodeString = "Ag", Indices = IndicesOf("Ag"), Fill = Solid(0, 0, 0) },
            Lin((0, 0), (90, 0), new[] { (Rgb(0, 0, 0, 255), 0.0), (Rgb(0, 0, 0, 0), 1.0) }))));
        cells.Add(c =>
        {
            var ramp = Lin((0, 0), (90, 0), new[] { (Rgb(0, 0, 0, 255), 0.0), (Rgb(0, 0, 0, 60), 1.0) });
            var inner = WithMask(Rect(5, 10, 80, 30, Solid(220, 30, 30)), Lin((0, 0), (0, 90), new[] { (Rgb(0, 0, 0, 255), 0.0), (Rgb(0, 0, 0, 255), 0.3), (Rgb(0, 0, 0, 0), 0.5) }));
            c.Children.Add(WithMask(Group(1, inner, Rect(5, 50, 80, 30, Solid(30, 60, 220))), ramp));
        });
        cells.Add(c => c.Children.Add(Shape(Geometry(Poly(true, (0, 0), (90, 0), (90, 90), (0, 90))), VisualOf(TileVisual(), new XpsRect(0, 0, 20, 20), new XpsRect(0, 0, 20, 20), XpsTileMode.Tile, null, 0.5)).WithOpacity(0.6)));
        cells.Add(c =>
        {
            var group = Group(0.5, Rect(5, 5, 60, 60, Solid(220, 30, 30)), Rect(25, 25, 60, 60, Solid(30, 60, 220)));
            group.Clip = Geometry(Circle(45, 45, 38));
            c.Children.Add(group);
        });

        t.Children.Add(Shape(Geometry(Poly(true, (0, 0), (610, 0), (610, 610), (0, 610))), Solid(245, 245, 235)));
        for (var i = 0; i < cells.Count; i++)
        {
            var canvas = new XpsCanvasNode { RenderTransform = Matrix(1, 0, 0, 1, 5 + i % 6 * 100, 5 + i / 6 * 100) };
            for (var stripe = 0; stripe < 6; stripe++)
            {
                canvas.Children.Add(Rect(stripe * 15, 0, 15, 90, stripe % 2 == 0 ? Solid(170, 200, 240) : Solid(250, 235, 150)));
            }

            cells[i](canvas);
            t.Children.Add(canvas);
        }
    }, 610, 410), (MaskPart, Encode(64, 64, (x, y) =>
    {
        var dx = (x - 31.5) / 32;
        var dy = (y - 31.5) / 32;
        var d = Math.Sqrt(dx * dx + dy * dy);
        return DRIT.Drawing.Colors.Color.FromArgb((int)Math.Max(0, Math.Min(255, 255 * (1.15 - d) / 0.4)), 0, 0, 0);
    }, DRIT.Drawing.Imaging.ImageFormat.Png), "image/png"), (PatternPart, Encode(16, 16, PatternPixel, DRIT.Drawing.Imaging.ImageFormat.Png), "image/png")));

    private static XpsPathNode WithAliasedEdges(this XpsPathNode node)
    {
        node.UseAliasedEdgeMode = true;
        return node;
    }

    private static T WithOpacity<T>(this T node, double opacity) where T : XpsVisualNode
    {
        node.Opacity = opacity;
        return node;
    }
}
