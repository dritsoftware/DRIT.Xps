using System.Text;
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

/// <summary>An EMF made of a page keeps the text as text (a text record with the name of the font) when the font is installed here, and as outlines otherwise.</summary>
[TestClass]
public sealed class TextAsTextTests
{
    private static FontFamily Installed()
    {
        var family = new FontFamily(GenericFontFamilies.SansSerif);
        if (InstalledFontCollection.Default.FindFamily(family.Name) is null)
        {
            Assert.Inconclusive("No installed font to write text in.");
        }

        return family;
    }

    private static StringFormat Line()
    {
        var format = StringFormat.GenericTypographic;
        format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
        return format;
    }

    // a page with one line of text in a font that is installed (the embedded subset of it is what the page carries)
    private static XpsPackage PageWithText(FontFamily family, string text, float size = 40)
    {
        using var font = new DrawingFont(family, size, FontStyle.Regular, GraphicsUnit.Pixel);
        var scene = new VectorScene { Width = 600, Height = 120 };
        scene.Commands.Add(new DrawStringCommand(text, font, new SolidBrush(Color.FromArgb(255, 0, 0, 0)), new RectangleF(20, 20, 560, size * 2), Line()));
        return Convert(scene);
    }

    private static XpsPackage Convert(VectorScene scene)
    {
        var log = new ConversionLog();
        var resources = new SceneResources(XpsMetafileTextMode.Glyphs);
        var tree = XpsSceneWriter.Write(scene, scene.Width, scene.Height, log, resources);
        var package = Package(XpsFormat.Xps, tree);
        var page = package.Documents[0].Pages[0];
        foreach (var part in resources.Parts())
        {
            AddResource(package, page, part.PartName, part.ContentType, part.Data);
        }

        return package;
    }

    private static byte[] Emf(XpsPackage package, bool textAsText, XpsRenderDiagnostics? diagnostics = null) =>
        package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { TextAsText = textAsText, Diagnostics = diagnostics, Width = 600 });

    // the dx array of the only EMR_EXTTEXTOUTW (84): the text structure begins 36 bytes into the record; it has the number of characters 8 bytes and the offset of the advances 36 bytes into it
    private static int[] TextRecordAdvances(byte[] emf)
    {
        for (var at = 0; at + 8 <= emf.Length;)
        {
            var type = BitConverter.ToInt32(emf, at);
            var size = BitConverter.ToInt32(emf, at + 4);
            if (type == 84)
            {
                var chars = BitConverter.ToInt32(emf, at + 36 + 8);
                var offset = BitConverter.ToInt32(emf, at + 36 + 36);
                return Enumerable.Range(0, chars).Select(i => BitConverter.ToInt32(emf, at + offset + i * 4)).ToArray();
            }

            if (size < 8) break;
            at += size;
        }

        throw new AssertFailedException("no text record");
    }

    private static bool ContainsAnsi(byte[] bytes, string text)
    {
        var needle = Encoding.ASCII.GetBytes(text);
        for (var i = 0; i + needle.Length <= bytes.Length; i++)
        {
            var j = 0;
            while (j < needle.Length && bytes[i + j] == needle[j]) j++;
            if (j == needle.Length) return true;
        }

        return false;
    }

    private static bool Contains(byte[] bytes, string text)
    {
        var needle = Encoding.Unicode.GetBytes(text);
        for (var i = 0; i + needle.Length <= bytes.Length; i++)
        {
            var j = 0;
            while (j < needle.Length && bytes[i + j] == needle[j]) j++;
            if (j == needle.Length) return true;
        }

        return false;
    }

    [TestMethod]
    public void Emf_HoldsTheTextAsATextRecord_WhenTheFontIsInstalled()
    {
        var package = PageWithText(Installed(), "Hello world");
        var diagnostics = new XpsRenderDiagnostics();

        var emf = Emf(package, textAsText: true, diagnostics);

        Assert.IsTrue(Contains(emf, "Hello world"), "the string is in the file");
        Assert.IsTrue(VectorRoundTrip.EmfRecordTypes(emf).Contains(84), "EMR_EXTTEXTOUTW");
        Assert.AreEqual(0, diagnostics.Items.Count(d => d.Code == XpsRenderDiagnosticCodes.TextWrittenAsOutlines));
    }

    [TestMethod]
    public void Emf_HoldsOutlines_ByDefault()
    {
        var package = PageWithText(Installed(), "Hello world");

        var emf = Emf(package, textAsText: false);

        Assert.IsFalse(Contains(emf, "Hello"), "no string");
        Assert.IsFalse(VectorRoundTrip.EmfRecordTypes(emf).Contains(84));
    }

    [TestMethod]
    public void TextAsText_DrawsWhereTheOutlinesAre()
    {
        var package = PageWithText(Installed(), "Hamburgefonstiv 123");
        var asText = Emf(package, textAsText: true);
        var asOutlines = Emf(package, textAsText: false);
        Assert.IsTrue(Contains(asText, "Hamburgefonstiv 123"));

        using var text = VectorRoundTrip.Rasterize(asText, XpsImageSaveFormat.Emf, 600, 120);
        using var outlines = VectorRoundTrip.Rasterize(asOutlines, XpsImageSaveFormat.Emf, 600, 120);

        var difference = VectorRoundTrip.TolerantDifference(text, outlines);
        Assert.IsTrue(difference < 0.01, "differs in " + difference.ToString("P2") + " of the pixels");
    }

    [TestMethod]
    public void AFontThatIsNotInstalled_IsWrittenAsOutlines_AndReported()
    {
        var fonts = new PrivateFontCollection();
        fonts.AddFontFile(Path.Combine(AppContext.BaseDirectory, "Fonts", "XpsBox.ttf"));
        var package = PageWithText(fonts.Families[0], "AB", 60);
        var diagnostics = new XpsRenderDiagnostics();

        var emf = Emf(package, textAsText: true, diagnostics);

        Assert.IsFalse(Contains(emf, "AB"));
        var note = diagnostics.Items.Single(d => d.Code == XpsRenderDiagnosticCodes.TextWrittenAsOutlines);
        StringAssert.Contains(note.Message, "not installed");
    }

    [TestMethod]
    public void TranslucentText_IsWrittenAsOutlines_AndReported()
    {
        var package = PageWithText(Installed(), "Hello world");
        var page = package.Documents[0].Pages[0];
        page.RawXml = page.RawXml!.Replace("#FF000000", "#80000000");
        var diagnostics = new XpsRenderDiagnostics();

        var emf = Emf(package, textAsText: true, diagnostics);

        Assert.IsFalse(Contains(emf, "Hello"));
        StringAssert.Contains(diagnostics.Items.Single(d => d.Code == XpsRenderDiagnosticCodes.TextWrittenAsOutlines).Message, "translucent");
    }

    [TestMethod]
    public void TextAsText_IsIgnoredByTheRasterFormats()
    {
        var package = PageWithText(Installed(), "Hello world");

        var png = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { TextAsText = true });

        Assert.IsTrue(png.Length > 100);
    }

    [TestMethod]
    public void Wmf_HoldsTheTextAsATextRecord_WhenAsked()
    {
        var package = PageWithText(Installed(), "Hello world");

        var asText = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Wmf) { TextAsText = true, Width = 600 });
        var asOutlines = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Wmf) { Width = 600 });

        Assert.IsTrue(ContainsAnsi(asText, "Hello world"));
        Assert.IsFalse(ContainsAnsi(asOutlines, "Hello world"));
        using var text = VectorRoundTrip.Rasterize(asText, XpsImageSaveFormat.Wmf, 600, 120);
        using var outlines = VectorRoundTrip.Rasterize(asOutlines, XpsImageSaveFormat.Wmf, 600, 120);
        var difference = VectorRoundTrip.TolerantDifference(text, outlines);
        Assert.IsTrue(difference < 0.02, "differs in " + difference.ToString("P2") + " of the pixels");
    }

    [TestMethod]
    public void Svg_HoldsTheTextAsATextElement_WhenAsked()
    {
        var package = PageWithText(Installed(), "Hello world");

        var asText = Encoding.UTF8.GetString(package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { TextAsText = true }));
        var asOutlines = Encoding.UTF8.GetString(package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg)));

        StringAssert.Contains(asText, ">Hello world<");
        Assert.IsFalse(asOutlines.Contains("<text"));
    }

    [TestMethod]
    public void Svg_TextIsWhereTheOutlinesAre()
    {
        var package = PageWithText(Installed(), "Hamburgefonstiv 123");

        var asText = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { TextAsText = true, Width = 600 });
        var asOutlines = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = 600 });

        using var text = VectorRoundTrip.Rasterize(asText, XpsImageSaveFormat.Svg, 600, 120);
        using var outlines = VectorRoundTrip.Rasterize(asOutlines, XpsImageSaveFormat.Svg, 600, 120);
        var difference = VectorRoundTrip.TolerantDifference(text, outlines);
        // text drawn as text lands on the whole pixels that GDI+ puts it on, outlines are where the glyphs are: up to half a pixel apart
        Assert.IsTrue(difference < 0.06, "differs in " + difference.ToString("P2") + " of the pixels");
    }

    [TestMethod]
    public void WordsThatThePageSpacesApart_StayOneStringWithTheGapInItsAdvances()
    {
        var package = PageWithText(Installed(), "Hello world");
        var page = package.Documents[0].Pages[0];
        var xml = page.RawXml!;
        var start = xml.IndexOf("Indices=\"", StringComparison.Ordinal) + 9;
        var end = xml.IndexOf('"', start);
        var entries = XpsGlyphIndices.Parse(xml.Substring(start, end - start)).Entries;
        var widened = string.Join(";", entries.Select((e, i) => e.GlyphIndex + "," + System.Convert.ToString(
            (e.AdvanceWidth ?? 0) + (i == 5 ? 60 : 0), System.Globalization.CultureInfo.InvariantCulture)));
        page.RawXml = xml.Substring(0, start) + widened + xml.Substring(end);

        var emf = Emf(package, textAsText: true);

        Assert.IsTrue(Contains(emf, "Hello world"), "one string");
        var dx = TextRecordAdvances(emf);
        Assert.IsTrue(dx[5] > 1.4 * dx[4], "the gap after 'Hello' is the page's (" + dx[5] + " after the space, " + dx[4] + " after the o)");
    }
}
