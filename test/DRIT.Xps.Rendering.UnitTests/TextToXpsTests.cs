using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Text;
using DRIT.Drawing.Vector;
using DRIT.Drawing.Vector.Commands;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Rendering.Conversion;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;
using DrawingFont = DRIT.Drawing.Text.Font;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>How the text of a vector scene becomes glyph runs of an embedded subset font, or the outlines of the letters.</summary>
[TestClass]
public sealed class TextToXpsTests
{
    private static readonly PrivateFontCollection Fonts = Load();

    private static PrivateFontCollection Load()
    {
        var collection = new PrivateFontCollection();
        collection.AddFontFile(Path.Combine(AppContext.BaseDirectory, "Fonts", "XpsBox.ttf"));
        return collection;
    }

    private static DrawingFont BoxFont(float size = 100, FontStyle style = FontStyle.Regular) => new(Fonts.Families[0], size, style, GraphicsUnit.Pixel);

    private static StringFormat Line(StringAlignment alignment = StringAlignment.Near)
    {
        var format = StringFormat.GenericTypographic;
        format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
        format.Alignment = alignment;
        return format;
    }

    private static DrawStringCommand Text(string text, DrawingFont font, float x, float y, float width = 1000, StringAlignment alignment = StringAlignment.Near) =>
        new(text, font, new SolidBrush(Color.FromArgb(255, 0, 0, 0)), new RectangleF(x, y, width, font.Size * 2), Line(alignment));

    private static VectorScene Scene(int width, int height, params DrawingCommand[] commands)
    {
        var scene = new VectorScene { Width = width, Height = height };
        scene.Commands.AddRange(commands);
        return scene;
    }

    private static XpsPackage Convert(VectorScene scene, XpsMetafileTextMode mode, out SceneResources resources, out ConversionLog log, XpsFormat format = XpsFormat.Xps)
    {
        log = new ConversionLog();
        resources = new SceneResources(mode);
        var tree = XpsSceneWriter.Write(scene, scene.Width, scene.Height, log, resources);
        var package = Package(format, tree);
        var page = package.Documents[0].Pages[0];
        foreach (var part in resources.Parts())
        {
            AddResource(package, page, part.PartName, part.ContentType, part.Data);
        }

        return package;
    }

    private static XpsGlyphsNode OnlyGlyphs(XpsPackage package)
    {
        var tree = package.Documents[0].Pages[0].RawXml;
        Assert.IsNotNull(tree);
        var parsed = new DRIT.Xps.Serialization.GraphicsReader.XpsGraphicsReader().ReadFixedPage(tree!).Tree;
        return parsed.Children.OfType<XpsGlyphsNode>().Single();
    }

    [TestMethod]
    public void Text_IsAGlyphRunOfAnEmbeddedFont_WithTheAdvancesOfTheFont()
    {
        var scene = Scene(400, 200, Text("AB", BoxFont(), 20, 10));

        var package = Convert(scene, XpsMetafileTextMode.Glyphs, out var resources, out var log);

        Assert.AreEqual(0, log.ToList().Count);
        var glyphs = OnlyGlyphs(package);
        Assert.AreEqual("AB", glyphs.UnicodeString);
        Assert.AreEqual(100, glyphs.FontRenderingEmSize, 1e-9);
        Assert.AreEqual(20, glyphs.OriginX, 1e-6);
        Assert.AreEqual(2, XpsGlyphIndices.Parse(glyphs.Indices).Entries.Count);
        Assert.AreEqual("../../../Resources/Fonts/", glyphs.FontUri[..25]);
        var part = resources.Parts().Single();
        Assert.AreEqual("application/vnd.ms-package.obfuscated-opentype", part.ContentType);
    }

    [TestMethod]
    public void Font_IsASubsetWithTheGlyphsOfTheTextAtTheirIndices()
    {
        var original = TextPages.FontFile("XpsBox.ttf");
        var scene = Scene(400, 200, Text("A", BoxFont(), 0, 0));

        Convert(scene, XpsMetafileTextMode.Glyphs, out var resources, out _);

        var part = resources.Parts().Single();
        var font = XpsFontObfuscation.Deobfuscate(part.Data, part.PartName);
        Assert.IsTrue(TrueTypeSubset.TryRead(font, out var subset), "the subset is a TrueType font again");
        Assert.IsTrue(TrueTypeSubset.TryRead(original, out var whole));
        Assert.IsTrue(subset!.GlyphCount <= whole!.GlyphCount);
        Assert.IsTrue(font.Length <= original.Length);
    }

    [TestMethod]
    public void RenderedGlyphs_AreWhereTheBoxOfTheFontPutsThem()
    {
        // em 100: glyph A is a box of x 10..90 and y 0..70 above the baseline
        var scene = Scene(300, 150, Text("A", BoxFont(), 20, 10));
        var package = Convert(scene, XpsMetafileTextMode.Glyphs, out _, out _);
        using var glyphs = Rendered.Page(package, 300);
        var outlines = Convert(scene, XpsMetafileTextMode.Outlines, out _, out _);
        using var shapes = Rendered.Page(outlines, 300);

        Assert.IsTrue(glyphs.InkCount() > 1000, "the box is drawn");
        var difference = 0;
        for (var y = 0; y < glyphs.Height; y++)
        {
            for (var x = 0; x < glyphs.Width; x++)
            {
                if (glyphs.IsWhite(x, y, 40) != shapes.IsWhite(x, y, 40))
                {
                    difference++;
                }
            }
        }

        Assert.IsTrue(difference < glyphs.InkCount() / 20, "glyphs and outlines show the same ink (differing pixels: " + difference + " of " + glyphs.InkCount() + ")");
    }

    [TestMethod]
    public void Outlines_AreFilledPathsAndHaveNoFontPart()
    {
        var scene = Scene(300, 150, Text("A", BoxFont(), 20, 10));

        var package = Convert(scene, XpsMetafileTextMode.Outlines, out var resources, out var log);

        Assert.AreEqual(0, resources.Parts().Count);
        Assert.AreEqual(0, log.ToList().Count);
        var tree = new DRIT.Xps.Serialization.GraphicsReader.XpsGraphicsReader().ReadFixedPage(package.Documents[0].Pages[0].RawXml!).Tree;
        Assert.IsInstanceOfType<XpsPathNode>(tree.Children.Single());
    }

    private static DrawStringCommand Spaced(string text, DrawingFont font, float x, float y, params float[] advances) =>
        new(text, font, new SolidBrush(Color.FromArgb(255, 0, 0, 0)), new RectangleF(x, y, 1000, font.Size * 2), Line(StringAlignment.Center), advances);

    [TestMethod]
    public void TextWithTheAdvancesOfARecord_KeepsThePlaceOfEveryLetterInAGlyphRun()
    {
        var scene = Scene(600, 200, Spaced("ABA", BoxFont(), 20, 10, 130, 90, 100));

        var glyphs = OnlyGlyphs(Convert(scene, XpsMetafileTextMode.Glyphs, out _, out var log));

        Assert.AreEqual(0, log.ToList().Count);
        Assert.AreEqual(20, glyphs.OriginX, 1e-6, "the line starts at the left of the rectangle, whatever the alignment of the format");
        var advances = XpsGlyphIndices.Parse(glyphs.Indices).Entries.Select(e => e.AdvanceWidth!.Value).ToArray();
        CollectionAssert.AreEqual(new[] { 130.0, 90.0, 100.0 }, advances.Select(a => Math.Round(a, 3)).ToArray());
    }

    [TestMethod]
    public void TextWithTheAdvancesOfARecord_KeepsThePlaceOfEveryLetterAsOutlines()
    {
        // two letters that the font would put 100 apart, 250 apart on the page
        var wide = Convert(Scene(700, 150, Spaced("AA", BoxFont(), 20, 10, 250, 100)), XpsMetafileTextMode.Outlines, out _, out _);
        var plain = Convert(Scene(700, 150, Spaced("AA", BoxFont(), 20, 10, 100, 100)), XpsMetafileTextMode.Outlines, out _, out _);
        using var spaced = Rendered.Page(wide, 700);
        using var close = Rendered.Page(plain, 700);

        // the box of the A is x 10..90 of its em: the second one starts at 20 + 250 + 10 on the wide page and at 20 + 100 + 10 on the close one
        Assert.IsFalse(spaced.IsWhite(20 + 250 + 50, 40, 40), "the second letter is at its own place");
        Assert.IsTrue(spaced.IsWhite(20 + 100 + 50, 40, 40), "and not where the font puts it");
        Assert.IsFalse(close.IsWhite(20 + 100 + 50, 40, 40));
    }

    [TestMethod]
    public void CenteredAndRightAlignedText_StartsWhereTheAdvancesPutIt()
    {
        var font = BoxFont();
        var near = OnlyGlyphs(Convert(Scene(1000, 150, Text("AA", font, 100, 0, 600)), XpsMetafileTextMode.Glyphs, out _, out _));
        var center = OnlyGlyphs(Convert(Scene(1000, 150, Text("AA", font, 100, 0, 600, StringAlignment.Center)), XpsMetafileTextMode.Glyphs, out _, out _));
        var far = OnlyGlyphs(Convert(Scene(1000, 150, Text("AA", font, 100, 0, 600, StringAlignment.Far)), XpsMetafileTextMode.Glyphs, out _, out _));

        var width = 0.0;
        foreach (var entry in XpsGlyphIndices.Parse(near.Indices).Entries)
        {
            width += entry.AdvanceWidth!.Value / 100.0 * 100.0;
        }

        Assert.AreEqual(100, near.OriginX, 1e-3);
        Assert.AreEqual(100 + (600 - width) / 2, center.OriginX, 0.05);
        Assert.AreEqual(100 + 600 - width, far.OriginX, 0.05);
    }

    [TestMethod]
    public void Baseline_IsTheCellAscentBelowTheTopOfTheLayoutRectangle()
    {
        var font = BoxFont();
        var family = font.FontFamily;
        var glyphs = OnlyGlyphs(Convert(Scene(300, 150, Text("A", font, 0, 20)), XpsMetafileTextMode.Glyphs, out _, out _));

        var expected = 20 + family.GetCellAscent(FontStyle.Regular) / (double)family.GetEmHeight(FontStyle.Regular) * 100;
        Assert.AreEqual(expected, glyphs.OriginY, 1e-3);
    }

    [TestMethod]
    public void WorldTransformation_RotatesTheRun()
    {
        var scene = Scene(300, 300,
            new SetTransformCommand(new DRIT.Drawing.Drawing2D.Matrix(0, 1, -1, 0, 200, 0)),
            Text("A", BoxFont(), 10, 10));

        var glyphs = OnlyGlyphs(Convert(scene, XpsMetafileTextMode.Glyphs, out _, out _));

        Assert.AreEqual(new XpsMatrix(0, 1, -1, 0, 200, 0), glyphs.RenderTransform!.Matrix);
    }

    [TestMethod]
    public void Underline_IsARectangleUnderTheRun()
    {
        var scene = Scene(300, 150, Text("AA", BoxFont(style: FontStyle.Underline), 20, 10));

        var package = Convert(scene, XpsMetafileTextMode.Glyphs, out _, out _);

        var tree = new DRIT.Xps.Serialization.GraphicsReader.XpsGraphicsReader().ReadFixedPage(package.Documents[0].Pages[0].RawXml!).Tree;
        Assert.AreEqual(1, tree.Children.OfType<XpsGlyphsNode>().Count());
        Assert.AreEqual(1, tree.Children.OfType<XpsPathNode>().Count());
    }

    [TestMethod]
    public void TextThatNeedsShaping_IsWrittenAsOutlines_AndReported()
    {
        var scene = Scene(300, 150, Text("\u05D0\u05D1", BoxFont(), 20, 10));

        Convert(scene, XpsMetafileTextMode.Glyphs, out var resources, out var log);

        Assert.AreEqual(0, resources.Parts().Count);
        Assert.AreEqual(XpsConversionDiagnosticCodes.TextWrittenAsOutlines, log.ToList().Single().Code);
    }

    [TestMethod]
    public void CharacterThatTheFontLacks_IsWrittenAsOutlines_AndReported()
    {
        var scene = Scene(300, 150, Text("A\u00E9", BoxFont(), 20, 10));

        Convert(scene, XpsMetafileTextMode.Glyphs, out _, out var log);

        Assert.AreEqual(XpsConversionDiagnosticCodes.TextWrittenAsOutlines, log.ToList().Single().Code);
    }

    [TestMethod]
    public void TwoRunsInTheSameFont_ShareOneFontPart()
    {
        var scene = Scene(300, 150, Text("A", BoxFont(), 0, 0), Text("A", BoxFont(50), 0, 60));

        Convert(scene, XpsMetafileTextMode.Glyphs, out var resources, out _);

        Assert.AreEqual(1, resources.Parts().Count);
    }

    [TestMethod]
    public void FontThatForbidsEmbedding_IsNotEmbedded()
    {
        var file = TextPages.FontFile("XpsBox.ttf");
        Assert.IsTrue(TrueTypeSubset.TryRead(file, out var free));
        Assert.IsTrue(free!.MayEmbedSubset, "the test font may be embedded");

        // fsType 2 (restricted licence) in the OS/2 table
        var copy = (byte[])file.Clone();
        var os2 = OffsetOf(copy, "OS/2");
        copy[os2 + 8] = 0;
        copy[os2 + 9] = 2;
        Assert.IsTrue(TrueTypeSubset.TryRead(copy, out var restricted));
        Assert.IsFalse(restricted!.MayEmbedSubset);
    }

    [TestMethod]
    public void FontWithPostScriptOutlines_IsNotASubsetSource()
    {
        Assert.IsFalse(TrueTypeSubset.TryRead(TextPages.FontFile("XpsBox.otf"), out _));
        Assert.IsFalse(TrueTypeSubset.TryRead(TextPages.FontFile("XpsBoxes.ttc"), out _));
        Assert.IsFalse(TrueTypeSubset.TryRead(new byte[] { 1, 2, 3 }, out _));
    }

    [TestMethod]
    public void Cut_KeepsTheGlyphsAndWritesAFontThatTheLibraryCanRead()
    {
        var file = TextPages.FontFile("XpsTestSans.ttf");
        Assert.IsTrue(TrueTypeSubset.TryRead(file, out var font));
        var cut = font!.Cut(new[] { 5, 9 }, new Dictionary<int, int> { ['a'] = 5, ['b'] = 9 });

        Assert.IsTrue(TrueTypeSubset.TryRead(cut, out var reread));
        Assert.AreEqual(10, reread!.GlyphCount);
        Assert.IsTrue(cut.Length < file.Length);
        using var collection = new PrivateFontCollection();
        var path = Path.Combine(Path.GetTempPath(), "subset-" + Guid.NewGuid().ToString("N") + ".ttf");
        File.WriteAllBytes(path, cut);
        try
        {
            collection.AddFontFile(path);
            Assert.AreEqual(1, collection.Families.Length);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void TextThroughTheImporter_IsAGlyphRun_InBothFormats()
    {
        var wmf = new TinyWmf().WindowOrg(0, 0).WindowExt(200, 50).TextOut("Hi", 5, 5).ToBytes(200, 50);
        foreach (var format in new[] { XpsFormat.Xps, XpsFormat.OpenXps })
        {
            var result = XpsMetafileImporter.Import(wmf, new XpsMetafileImportOptions { Format = format });

            var page = result.Package.Documents[0].Pages[0];
            Assert.IsTrue(page.RawXml!.Contains("<Glyphs", StringComparison.Ordinal) || result.Diagnostics.Any(d => d.Code == XpsConversionDiagnosticCodes.TextWrittenAsOutlines),
                "glyphs, or outlines when the machine has no font that can be embedded: " + string.Join("; ", result.Diagnostics));
            var reloaded = SavedAndReloaded(result.Package);
            Assert.AreEqual(1, reloaded.Documents[0].Pages.Count);
        }
    }

    private static int OffsetOf(byte[] file, string tag)
    {
        var count = (file[4] << 8) | file[5];
        for (var i = 0; i < count; i++)
        {
            var at = 12 + i * 16;
            if (System.Text.Encoding.ASCII.GetString(file, at, 4) == tag)
            {
                return (file[at + 8] << 24) | (file[at + 9] << 16) | (file[at + 10] << 8) | file[at + 11];
            }
        }

        throw new InvalidOperationException(tag);
    }
}
