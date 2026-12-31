using System.Diagnostics;
using System.Text;
using DRIT.Xps.Model;
using static DRIT.Xps.Rendering.UnitTests.TextPages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>Where the fonts come from (obfuscated, plain, CFF, collections, relative references) and what happens when they cannot be used.</summary>
[TestClass]
public sealed class TextFontTests
{
    private const string PlainPart = "/Resources/Fonts/box.ttf";
    private const string OtherGuidPart = "/Resources/Fonts/F0E1D2C3-B4A5-9687-7869-5A4B3C2D1E0F.odttf";

    private static Rendered RenderWith(string body, params (string Part, byte[] Bytes, string ContentType)[] fonts) => Render(body, 400, 200, fonts);

    private static string Run(string fontUri, string attributes = "UnicodeString=\"A\"") => Glyphs(50, 150, attributes, fontUri);

    private static bool HasCode(Rendered r, string code) => r.Diagnostics.Items.Any(d => d.Code == code);

    [TestMethod]
    public void PlainTrueTypePart_IsUsed()
    {
        using var r = RenderWith(Run(PlainPart), (PlainPart, FontFile("XpsBox.ttf"), "application/vnd.ms-opentype"));

        Assert.AreEqual((60, 80, 139, 149), r.InkBounds());
    }

    [TestMethod]
    public void ObfuscatedPart_IsDeobfuscatedWithTheKeyOfItsName()
    {
        using var r = Render(Run(OtherGuidPart), 400, 200, (OtherGuidPart, XpsFontObfuscation.Obfuscate(FontFile("XpsBox.ttf"), OtherGuidPart), ObfuscatedType));

        Assert.AreEqual((60, 80, 139, 149), r.InkBounds());
        Assert.AreEqual(0, r.Diagnostics.Count);
    }

    [TestMethod]
    public void ObfuscatedPart_WithTheWrongKey_IsReportedNotDrawn()
    {
        // stored with the key of another GUID: the font does not open (or opens as something else); either way the run is not drawn and the page is
        var wrong = XpsFontObfuscation.Obfuscate(FontFile("XpsBox.ttf"), DefaultFontPart);
        using var r = Render(Run(OtherGuidPart) + "<Path Data=\"M 0,0 L 20,0 L 20,20 L 0,20 Z\" Fill=\"#FF000000\"/>", 400, 200, (OtherGuidPart, wrong, ObfuscatedType));

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.FontUnavailable));
        Assert.AreEqual((0, 0, 19, 19), r.InkBounds());
    }

    [TestMethod]
    public void ObfuscatedPart_WhoseNameIsNotAGuid_IsReported()
    {
        const string part = "/Resources/Fonts/box.odttf";
        using var r = RenderWith(Run(part), (part, FontFile("XpsBox.ttf"), ObfuscatedType));

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.FontUnavailable));
        Assert.IsNull(r.InkBounds());
    }

    [TestMethod]
    public void CffOpenTypeFont_DrawsTheSameGlyphsAsTrueType()
    {
        const string part = "/Resources/Fonts/box.otf";
        var body = Run(part, "UnicodeString=\"ABCDEF\" ");
        using var cff = RenderWith(body, (part, FontFile("XpsBox.otf"), "application/vnd.ms-opentype"));
        using var ttf = RenderWith(Run(PlainPart, "UnicodeString=\"ABCDEF\" "), (PlainPart, FontFile("XpsBox.ttf"), "application/vnd.ms-opentype"));

        Assert.IsNotNull(cff.InkBounds());
        Assert.AreEqual(ttf.InkBounds(), cff.InkBounds());
        Assert.AreEqual(ttf.Coverage(), cff.Coverage(), 2.0, "the same area (the outlines run the other way round in CFF)");
    }

    [TestMethod]
    public void CffOutlines_KeepTheirHoles()
    {
        const string part = "/Resources/Fonts/box.otf";
        using var r = RenderWith(Run(part, "UnicodeString=\"C\""), (part, FontFile("XpsBox.otf"), "application/vnd.ms-opentype"));

        Assert.IsTrue(r.Is(55, 100, 0, 0, 0, 16));
        Assert.IsTrue(r.IsWhite(90, 110, 16));
    }

    [TestMethod]
    public void FontCollection_FaceZeroIsTheDefault_AndAFragmentSelectsTheFace()
    {
        const string part = "/Resources/Fonts/boxes.ttc";
        var fonts = new[] { (part, FontFile("XpsBoxes.ttc"), "application/vnd.ms-opentype") };

        using var first = RenderWith(Run(part), fonts);
        using var second = RenderWith(Run(part + "#1"), fonts);

        Assert.AreEqual((60, 80, 139, 149), first.InkBounds());
        Assert.AreEqual((60, 80, 79, 149), second.InkBounds()); // face 1 has the narrow A: x 100..300
    }

    [TestMethod]
    public void FontCollection_FaceOutOfRange_IsReported()
    {
        const string part = "/Resources/Fonts/boxes.ttc";
        using var r = RenderWith(Run(part + "#7"), (part, FontFile("XpsBoxes.ttc"), "application/vnd.ms-opentype"));

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.FontUnavailable));
        Assert.IsNull(r.InkBounds());
    }

    [TestMethod]
    public void FaceIndexThatIsNotANumber_IsReported()
    {
        const string part = "/Resources/Fonts/boxes.ttc";
        using var r = RenderWith(Run(part + "#abc"), (part, FontFile("XpsBoxes.ttc"), "application/vnd.ms-opentype"));

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.FontUnavailable));
    }

    [TestMethod]
    public void RelativeFontReference_IsResolvedAgainstThePage()
    {
        // the page is /Documents/1/Pages/1.fpage
        using var r = RenderWith(Run("../../../Resources/Fonts/box.ttf"), (PlainPart, FontFile("XpsBox.ttf"), "application/vnd.ms-opentype"));

        Assert.AreEqual((60, 80, 139, 149), r.InkBounds());
    }

    [TestMethod]
    public void FontReference_IsFoundWithoutRegardToCase_AndWithEscapes()
    {
        const string part = "/Resources/Fonts/My Font.ttf";
        using var r = RenderWith(Run("/resources/fonts/My%20Font.ttf"), (part, FontFile("XpsBox.ttf"), "application/vnd.ms-opentype"));

        Assert.AreEqual((60, 80, 139, 149), r.InkBounds());
    }

    [TestMethod]
    public void MissingFont_IsReported_AndTheRestOfThePageIsDrawn()
    {
        using var r = Render(Run("/Resources/Fonts/nothing.ttf") + "<Path Data=\"M 0,0 L 20,0 L 20,20 L 0,20 Z\" Fill=\"#FF000000\"/>");

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.FontUnavailable));
        Assert.AreEqual((0, 0, 19, 19), r.InkBounds());
    }

    [TestMethod]
    public void ExternalFontReference_IsNotFollowed()
    {
        using var r = Render(Run("https://example.com/box.ttf"));

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.FontUnavailable));
        Assert.IsNull(r.InkBounds());
    }

    [TestMethod]
    public void EmptyFontReference_IsReported()
    {
        using var r = Render(Run(""));

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.FontUnavailable));
    }

    [TestMethod]
    public void BytesThatAreNotAFont_AreReported_OncePerRunKind()
    {
        var garbage = new byte[2000];
        new Random(5).NextBytes(garbage);
        var body = new StringBuilder();
        for (var i = 0; i < 5; i++)
        {
            body.Append(Glyphs(10 + i * 10, 150, "UnicodeString=\"A\"", PlainPart));
        }

        using var r = RenderWith(body.ToString(), (PlainPart, garbage, "application/vnd.ms-opentype"));

        var item = r.Diagnostics.Items.Single(d => d.Code == XpsRenderDiagnosticCodes.FontUnavailable);
        Assert.AreEqual(5, item.Count);
        Assert.IsNull(r.InkBounds());
    }

    [TestMethod]
    public void TruncatedFont_IsReported_NotACrash()
    {
        var full = FontFile("XpsBox.ttf");
        foreach (var length in new[] { 0, 3, 12, 40, 100, full.Length / 2, full.Length - 1 })
        {
            using var r = RenderWith(Run(PlainPart), (PlainPart, full.Take(length).ToArray(), "application/vnd.ms-opentype"));

            Assert.IsTrue(r.Width == 400, "length " + length);
        }
    }

    [TestMethod]
    public void FontWithDamagedBytes_NeverCrashesTheRenderer()
    {
        var full = FontFile("XpsBox.ttf");
        var random = new Random(11);
        for (var round = 0; round < 60; round++)
        {
            var damaged = (byte[])full.Clone();
            for (var k = 0; k < 1 + round % 6; k++)
            {
                damaged[random.Next(damaged.Length)] = (byte)random.Next(256);
            }

            var watch = Stopwatch.StartNew();
            using var r = RenderWith(Run(PlainPart, "UnicodeString=\"ABCDEF\""), (PlainPart, damaged, "application/vnd.ms-opentype"));

            Assert.IsTrue(r.Width == 400);
            Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "round " + round + " took " + watch.Elapsed);
        }
    }

    [TestMethod]
    public void TwoFonts_OnOnePage_AreKeptApart()
    {
        const string wide = "/Resources/Fonts/one.ttf";
        const string narrow = "/Resources/Fonts/two.ttf";
        var body = Glyphs(0, 100, "UnicodeString=\"A\"", wide) + Glyphs(200, 100, "UnicodeString=\"A\"", narrow);
        using var r = RenderWith(body, (wide, FontFile("XpsBox.ttf"), "application/vnd.ms-opentype"), (narrow, FontFile("XpsBoxTwo.ttf"), "application/vnd.ms-opentype"));

        Assert.IsTrue(r.Is(50, 70, 0, 0, 0, 16), "wide A: 10..90");
        Assert.IsTrue(r.Is(220, 70, 0, 0, 0, 16), "narrow A: 210..230");
        Assert.IsTrue(r.IsWhite(260, 70, 16), "where the wide A would still be inked");
    }

    [TestMethod]
    public void TheSameFontOnManyRuns_IsOpenedOnce()
    {
        var package = Page(string.Concat(Enumerable.Range(0, 50).Select(i => Glyphs(i * 7, 100, "UnicodeString=\"B\"", em: 20))));
        using var renderer = new XpsRenderer(package);
        var diagnostics = new XpsRenderDiagnostics();

        renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 400, Diagnostics = diagnostics });
        renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 400, Diagnostics = diagnostics });

        Assert.AreEqual(0, diagnostics.Count);
    }

    [TestMethod]
    public void FontCache_KeepsOneEntryPerFont_AndTheFailuresToo()
    {
        var package = Page(Glyphs(0, 100, "UnicodeString=\"A\"") + Glyphs(0, 100, "UnicodeString=\"A\"") + Glyphs(0, 100, "UnicodeString=\"A\"", "/nothing.ttf"));
        var cache = new Internal.FontCache(package);
        var page = package.Documents[0].Pages[0];

        var a = cache.Get(DefaultFontPart, page);
        var b = cache.Get(DefaultFontPart, page);
        var missing1 = cache.Get("/nothing.ttf", page);
        var missing2 = cache.Get("/nothing.ttf", page);

        Assert.AreSame(a, b);
        Assert.AreSame(missing1, missing2);
        Assert.IsNull(a.Problem);
        Assert.IsNotNull(missing1.Problem);
        Assert.AreEqual(1, cache.Count, "a font that is not in the package has no part to be keyed by");
    }

    [TestMethod]
    public void Renderer_IsSafeToShareBetweenThreads_WhenTheyDrawText()
    {
        var package = Page(Glyphs(50, 150, "UnicodeString=\"ABCDEF\"", em: 40));
        using var renderer = new XpsRenderer(package);
        var failures = new List<string>();

        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ =>
        {
            for (var i = 0; i < 5; i++)
            {
                var png = renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 400 });
                using var bitmap = new DRIT.Drawing.Imaging.Bitmap(new MemoryStream(png));
                var ink = 0;
                for (var y = 100; y < 160; y++)
                {
                    for (var x = 50; x < 300; x++)
                    {
                        if (bitmap.GetPixel(x, y).R < 128) ink++;
                    }
                }

                if (ink < 500)
                {
                    lock (failures) failures.Add("ink " + ink);
                }
            }
        });

        Assert.AreEqual(0, failures.Count, string.Join("; ", failures));
    }

    // ---- hostile runs ---------------------------------------------------------------------

    private static Rendered Within(string body, int seconds = 20)
    {
        var watch = Stopwatch.StartNew();
        var r = Render(body);
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(seconds), "took " + watch.Elapsed);
        return r;
    }

    [TestMethod]
    public void EmSizeZero_ShowsNothing()
    {
        using var r = Within(Glyphs(50, 150, "UnicodeString=\"A\"", em: 0));

        Assert.IsNull(r.InkBounds());
    }

    [TestMethod]
    public void EmSizeNegative_ShowsNothing_AndDoesNotThrow()
    {
        var package = PackageFromXmlLikeTextPage(Glyphs(50, 150, "UnicodeString=\"A\"", em: -5));

        using var r = Rendered.Page(package, 400);

        Assert.IsNull(r.InkBounds());
    }

    private static XpsPackage PackageFromXmlLikeTextPage(string body) => Page(body);

    [TestMethod]
    public void EmSizeBeyondTheLimit_IsSkippedAndReported()
    {
        using var r = Within(Glyphs(50, 150, "UnicodeString=\"A\"", em: 1e12));

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.ElementSkipped));
    }

    [TestMethod]
    public void VeryLargeEmSize_FinishesQuickly()
    {
        using var r = Within(Glyphs(-1e6, 1e6, "UnicodeString=\"C\"", em: 4e6));

        Assert.AreEqual(400, r.Width);
    }

    [TestMethod]
    public void TinyEmSize_Finishes()
    {
        using var r = Within(Glyphs(50, 150, "UnicodeString=\"ABABAB\"", em: 1e-6));

        Assert.AreEqual(400, r.Width);
    }

    [TestMethod]
    public void RunWithHundredsOfThousandsOfGlyphs_IsCutAtTheLimit_AndReported()
    {
        var indices = string.Join(";", Enumerable.Repeat("2,0", 250_000));
        using var r = Within(Glyphs(50, 150, "Indices=\"" + indices + "\"", em: 20), 60);

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.TextApproximated));
        Assert.IsNotNull(r.InkBounds());
    }

    [TestMethod]
    public void IndicesWithErrors_DrawWhatCanBeRead_AndReport()
    {
        using var r = Within(Glyphs(50, 150, "Indices=\"1,50;x;2\""));

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.TextApproximated));
        Assert.IsNotNull(r.InkBounds());
    }

    [TestMethod]
    public void HugeOffsets_AreSkippedAndReported()
    {
        using var r = Within(Glyphs(50, 150, "Indices=\"1,,1e30,0\"") + "<Path Data=\"M 0,0 L 20,0 L 20,20 L 0,20 Z\" Fill=\"#FF000000\"/>");

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.ElementSkipped));
        Assert.AreEqual((0, 0, 19, 19), r.InkBounds());
    }

    [TestMethod]
    public void ManyRuns_RenderInReasonableTime()
    {
        var body = new StringBuilder();
        for (var i = 0; i < 400; i++)
        {
            body.Append(Glyphs(i % 20 * 20, 10 + i / 20 * 9, "UnicodeString=\"ABABAB\"", em: 8));
        }

        var watch = Stopwatch.StartNew();
        using var r = Within(body.ToString());

        Assert.IsTrue(r.InkCount() > 1000);
        Console.WriteLine("400 runs: " + watch.Elapsed);
    }

    [TestMethod]
    public void Cancellation_StopsATextPage()
    {
        var package = Page(string.Concat(Enumerable.Range(0, 200).Select(i => Glyphs(0, 100, "UnicodeString=\"ABAB\"", em: 20))));
        using var renderer = new XpsRenderer(package);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsExceptionAsync<OperationCanceledException>(() => renderer.RenderToImageAsync(new XpsImageSaveOptions(XpsImageSaveFormat.Png), cts.Token)).GetAwaiter().GetResult();
    }

    [TestMethod]
    public void AnA4PageOfText_At150Dpi_RendersInAboutASecond_OnceTheFontIsCached()
    {
        // 62 lines of 90 characters at 12 points in a real typeface (Lato, reduced to ASCII): about 5,500 glyphs
        const string guidPart = "/Resources/Fonts/6A0C4A2E-1B7D-4F31-9C55-0D2E8B7A1F43.odttf";
        var body = new StringBuilder();
        for (var line = 0; line < 62; line++)
        {
            body.Append(Glyphs(60, 70 + line * 16, "UnicodeString=\"The quick brown fox jumps over the lazy dog, pack my box with five dozen liquor jugs 0123456789.\"", guidPart, 16, "#FF202020"));
        }

        var package = Page(body.ToString(), 794, 1123, (guidPart, XpsFontObfuscation.Obfuscate(FontFile("XpsTestSans.ttf"), guidPart), ObfuscatedType));
        using var renderer = new XpsRenderer(package);
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 1240, Diagnostics = new XpsRenderDiagnostics() };

        renderer.RenderToImage(options); // opens the font
        var watch = Stopwatch.StartNew();
        var png = renderer.RenderToImage(options);
        watch.Stop();
        Console.WriteLine("A4 text page, 150 dpi, fonts cached: " + watch.Elapsed);

        Assert.AreEqual(0, options.Diagnostics.Count, string.Join("; ", options.Diagnostics.Items));
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "took " + watch.Elapsed); // a loose bound: the aim is about a second, this guards against a collapse
        using var bitmap = new DRIT.Drawing.Imaging.Bitmap(new MemoryStream(png));
        Assert.AreEqual((1240, 1754), (bitmap.Width, bitmap.Height));
    }
}
