using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// The page written as SVG and as EMF: that the files are what they should be (well-formed, the elements that keep a feature vector, the records that a metafile has), that
/// <c>DRIT.Drawing</c> draws them again as the direct rendering does within a tolerance, and, where a real renderer is installed (a browser for SVG, GDI+ for EMF), that it does too.
/// What a format cannot express is a bitmap and reported as <see cref="XpsRenderDiagnosticCodes.RasterFallback"/>; a feature never just disappears (the round trips would show it).
/// </summary>
[TestClass]
public sealed class VectorOutputTests
{
    private const int Width = 400;

    private static string RepositoryFolder()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "test", "corpus")))
        {
            directory = directory.Parent;
        }

        Assert.IsNotNull(directory, "the repository was not found above " + AppContext.BaseDirectory);
        return directory!.FullName;
    }

    private static XpsPackage Corpus(string name) => XpsPackage.Load(Path.Combine(RepositoryFolder(), "test", "corpus", "rendering", name + ".xps"));

    private static Bitmap Direct(XpsPackage package)
    {
        var png = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = Width });
        return new Bitmap(new MemoryStream(png));
    }

    private static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');

    private static int Count(string text, string part)
    {
        var count = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    // ---- SVG: the file ---------------------------------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow("paths-fills")]
    [DataRow("paths-strokes")]
    [DataRow("paths-clips-transforms")]
    [DataRow("text-latin")]
    [DataRow("text-direction-style")]
    [DataRow("images-basic")]
    [DataRow("images-tiles")]
    [DataRow("gradients")]
    [DataRow("compositing")]
    public void EveryPageOfTheCorpus_IsWrittenAsWellFormedSvg(string name)
    {
        var svg = Text(VectorRoundTrip.Render(Corpus(name), XpsImageSaveFormat.Svg, Width));

        var document = XDocument.Parse(svg);
        Assert.AreEqual("svg", document.Root!.Name.LocalName);
        Assert.AreEqual(Width.ToString(), (string?)document.Root.Attribute("width"));
        Assert.IsTrue(Count(svg, "<path") > 0, "something is drawn");
    }

    [TestMethod]
    public void Paths_AreSvgPaths_WithoutBitmaps()
    {
        var svg = Text(VectorRoundTrip.Render(Corpus("paths-fills"), XpsImageSaveFormat.Svg, Width));

        Assert.IsFalse(svg.Contains("<image"));
        Assert.IsFalse(svg.Contains("<pattern"));
        Assert.IsTrue(Count(svg, "<path") >= 8);
    }

    [TestMethod]
    public void AClip_IsAClipPathWithTheGeometryOfTheClip_NotItsScanLines()
    {
        var svg = Text(VectorRoundTrip.Render(Corpus("paths-clips-transforms"), XpsImageSaveFormat.Svg, Width));

        Assert.IsTrue(Count(svg, "<clipPath") >= 4);
        Assert.IsTrue(svg.Contains("<clipPath id=\"clip1\""));
        Assert.IsFalse(svg.Contains("height=\"1\" />"), "no clip is a stack of one pixel high rectangles");
        Assert.IsTrue(svg.Length < 8000, "a page of a few clips is a few kilobytes, was " + svg.Length);
    }

    [TestMethod]
    public void AClipInsideAClip_IsAChainOfClipPaths()
    {
        var body = "<Canvas Clip=\"M 10,10 L 90,10 L 90,90 L 10,90 Z\"><Canvas Clip=\"M 50,0 L 100,50 L 50,100 L 0,50 Z\"><Path Data=\"M 0,0 L 100,0 L 100,100 L 0,100 Z\" Fill=\"#FF000000\"/></Canvas></Canvas>";
        var package = SyntheticPages.PackageFromXml(SyntheticPages.PageXml(body, 100, 100), 100, 100);
        var svg = Text(package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = 100 }));

        var chain = XDocument.Parse(svg).Descendants().Where(e => e.Name.LocalName == "clipPath" && e.Attribute("clip-path") is not null).ToList();
        Assert.AreEqual(1, chain.Count, "one clip path refers to the other: SVG defines that as their intersection");
        Assert.IsTrue(svg.Contains("<g clip-path=\"url(#clip"), "the group that is clipped");
    }

    [TestMethod]
    public void AGroupWithOpacity_IsAGroupWithOpacity_AndAMaskIsAMask_NeitherIsABitmap()
    {
        var body = "<Canvas Opacity=\"0.5\"><Path Data=\"M 10,10 L 60,10 L 60,60 L 10,60 Z\" Fill=\"#FF000000\"/><Path Data=\"M 30,30 L 80,30 L 80,80 L 30,80 Z\" Fill=\"#FF000000\"/></Canvas>"
            + "<Path Data=\"M 0,0 L 100,0 L 100,100 L 0,100 Z\" Fill=\"#FFFF0000\"><Path.OpacityMask><LinearGradientBrush MappingMode=\"Absolute\" StartPoint=\"0,0\" EndPoint=\"100,0\"><LinearGradientBrush.GradientStops>"
            + "<GradientStop Color=\"#00000000\" Offset=\"0\"/><GradientStop Color=\"#FF000000\" Offset=\"1\"/></LinearGradientBrush.GradientStops></LinearGradientBrush></Path.OpacityMask></Path>";
        var package = SyntheticPages.PackageFromXml(SyntheticPages.PageXml(body, 100, 100), 100, 100);
        var diagnostics = new XpsRenderDiagnostics();
        var svg = Text(package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = 100, Diagnostics = diagnostics }));

        Assert.AreEqual(1, Count(svg, "<g opacity=\"0.5\""));
        Assert.AreEqual(1, Count(svg, "<mask"));
        Assert.IsFalse(svg.Contains("<image"), "a mask that is a gradient is not a bitmap");
        Assert.AreEqual(0, diagnostics.Count);
    }

    [TestMethod]
    public void TiledImages_ArePatterns_AndImagesPlacedOnce_AreImages()
    {
        var svg = Text(VectorRoundTrip.Render(Corpus("images-tiles"), XpsImageSaveFormat.Svg, Width));

        Assert.IsTrue(Count(svg, "<pattern") >= 8, "one pattern for each tiled image and each mirrored tile");
        Assert.IsTrue(svg.Length < 100_000, "a pattern holds the image once, however often it repeats, was " + svg.Length);
    }

    [TestMethod]
    public void LinearAndRadialGradients_AreSvgGradients_AndWhatSvgCannotDescribeIsABitmapThatSaysSo()
    {
        var diagnostics = new XpsRenderDiagnostics();
        var svg = Text(VectorRoundTrip.Render(Corpus("gradients"), XpsImageSaveFormat.Svg, Width, diagnostics));

        Assert.IsTrue(Count(svg, "<linearGradient") >= 10);
        Assert.IsTrue(Count(svg, "<radialGradient") >= 6);
        var fallbacks = diagnostics.Items.Where(d => d.Code == XpsRenderDiagnosticCodes.RasterFallback).ToList();
        Assert.AreEqual(2, fallbacks.Sum(f => f.Count), "the radial gradients whose origin is on or outside the ellipse (cones), no other");
        Assert.AreEqual(2, Count(svg, "<image"), "and each is one bitmap");
        Assert.IsTrue(fallbacks.All(f => f.Message.Contains("origin")), string.Join("; ", fallbacks.Select(f => f.Message)));
    }

    [TestMethod]
    public void TheResolutionOfAFallbackBitmap_IsRasterFallbackDpi()
    {
        var package = Corpus("gradients");
        var low = VectorRoundTrip.Render(package, XpsImageSaveFormat.Svg, Width, fallbackDpi: 48);
        var high = VectorRoundTrip.Render(package, XpsImageSaveFormat.Svg, Width, fallbackDpi: 288);

        // the pixels of the bitmaps, not the bytes of the file (the encoder of the drawing library makes smooth gradients small at any size)
        var lowPixels = EmbeddedPngPixels(low);
        var highPixels = EmbeddedPngPixels(high);
        Assert.IsTrue(lowPixels > 0 && highPixels > 4 * lowPixels, "the bitmaps are larger: " + lowPixels + " and " + highPixels + " pixels");
    }

    // the sum of width x height of the PNG pictures an SVG holds as data URLs
    private static long EmbeddedPngPixels(byte[] svg)
    {
        long total = 0;
        var text = Encoding.UTF8.GetString(svg);
        const string marker = "data:image/png;base64,";
        for (var at = text.IndexOf(marker, StringComparison.Ordinal); at >= 0; at = text.IndexOf(marker, at + marker.Length, StringComparison.Ordinal))
        {
            var start = at + marker.Length;
            var end = text.IndexOf('"', start);
            var header = System.Convert.FromBase64String(text.Substring(start, 32 > end - start ? end - start : 32));
            total += (long)(header[16] << 24 | header[17] << 16 | header[18] << 8 | header[19]) * (header[20] << 24 | header[21] << 16 | header[22] << 8 | header[23]);
        }

        return total;
    }

    [TestMethod]
    public void ATransparentBackground_HasNoBackgroundRectangle()
    {
        var package = SyntheticPages.PackageFromXml(SyntheticPages.PageXml("<Path Data=\"M 10,10 L 20,10 L 20,20 Z\" Fill=\"#FF000000\"/>", 100, 100), 100, 100);
        var opaque = Text(package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = 100 }));
        var transparent = Text(package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = 100, TransparentBackground = true }));

        Assert.IsTrue(opaque.Contains("<rect x=\"0\" y=\"0\" width=\"100\" height=\"100\" fill=\"rgb(255,255,255)\""));
        Assert.IsFalse(transparent.Contains("<rect"));
    }

    [TestMethod]
    public void AliasedEdges_AreCrispEdges_InSvg_AndOnlyOnTheElementsThatAskedForThem()
    {
        var package = SyntheticPages.PackageFromXml(
            SyntheticPages.PageXml("<Path Data=\"M 10,10 L 20,10 L 20,20 Z\" Fill=\"#FF000000\" RenderOptions.EdgeMode=\"Aliased\"/><Path Data=\"M 30,10 L 40,10 L 40,20 Z\" Fill=\"#FF000000\"/>"
                + "<Path Data=\"M 50,10 L 60,10 L 60,20 Z\" Stroke=\"#FF000000\" StrokeThickness=\"2\" RenderOptions.EdgeMode=\"Aliased\"/>", 100, 100), 100, 100);
        var diagnostics = new XpsRenderDiagnostics();
        var svg = Text(package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = 100, Diagnostics = diagnostics }));

        Assert.AreEqual(2, Count(svg, "shape-rendering=\"crispEdges\""), "the filled triangle and the stroked one, not the one in between");
        Assert.AreEqual(0, diagnostics.Count, "SVG expresses it, so nothing is reported");
    }

    [DataTestMethod]
    [DataRow(XpsImageSaveFormat.Emf)]
    [DataRow(XpsImageSaveFormat.Wmf)]
    public void AliasedEdges_AreSaidNotToBeExpressed_InAMetafile(XpsImageSaveFormat format)
    {
        var package = SyntheticPages.PackageFromXml(
            SyntheticPages.PageXml("<Path Data=\"M 10,10 L 20,10 L 20,20 Z\" Fill=\"#FF000000\" RenderOptions.EdgeMode=\"Aliased\"/><Path Data=\"M 30,10 L 40,10 L 40,20 Z\" Fill=\"#FF000000\" RenderOptions.EdgeMode=\"Aliased\"/>", 100, 100), 100, 100);
        var diagnostics = new XpsRenderDiagnostics();
        package.RenderToImage(new XpsImageSaveOptions(format) { Width = 100, Diagnostics = diagnostics });

        var entry = diagnostics.Items.Single();
        Assert.AreEqual(XpsRenderDiagnosticCodes.EdgeModeIgnored, entry.Code);
        Assert.AreEqual(2, entry.Count);
    }

    [TestMethod]
    public void ThreeThousandShapes_AreAFewHundredKilobytes_InBothFormats()
    {
        var body = new StringBuilder();
        for (var i = 0; i < 3000; i++)
        {
            var x = i % 60 * 10;
            var y = i / 60 * 10;
            body.Append("<Path Data=\"M " + x + "," + y + " L " + (x + 8) + "," + y + " L " + (x + 8) + "," + (y + 8) + " L " + x + "," + (y + 8) + " Z\" Fill=\"#FF"
                + (i * 37 % 256).ToString("X2") + (i * 91 % 256).ToString("X2") + "40\" Stroke=\"#FF000000\" StrokeThickness=\"0.5\"/>");
        }

        var package = SyntheticPages.PackageFromXml(SyntheticPages.PageXml(body.ToString(), 600, 500), 600, 500);
        var watch = Stopwatch.StartNew();
        var svg = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = 600 });
        var emf = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Width = 600 });

        Assert.IsTrue(svg.Length < 800_000, "SVG was " + svg.Length);
        Assert.IsTrue(emf.Length < 1_200_000, "EMF was " + emf.Length);
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(20), "took " + watch.Elapsed);
        Assert.AreEqual(6000, Count(Text(svg), "<path"), "a fill and a stroke for every shape, one element each");
    }

    // ---- SVG: drawn again by DRIT.Drawing --------------------------------------------------------------------------------------

    // the share of pixels that differ, per page (measured, then rounded up with a margin): the drawing library's own reader draws a pattern with the nearest pixel and a gradient with the
    // evaluator of its brush, so the numbers are a check that nothing is lost, not a measure of the SVG (a browser is the measure, below)
    [DataTestMethod]
    [DataRow("paths-fills", 0.02)]
    [DataRow("paths-strokes", 0.04)]
    [DataRow("paths-clips-transforms", 0.02)]
    [DataRow("text-latin", 0.05)]
    [DataRow("text-direction-style", 0.04)]
    [DataRow("images-basic", 0.05)]
    [DataRow("images-tiles", 0.15)]
    [DataRow("gradients", 0.04)]
    [DataRow("compositing", 0.08)]
    public void Svg_DrawnAgain_IsTheDirectRendering(string name, double allowed)
    {
        var package = Corpus(name);
        using var direct = Direct(package);
        var bytes = VectorRoundTrip.Render(package, XpsImageSaveFormat.Svg, Width);

        using var again = VectorRoundTrip.Rasterize(bytes, XpsImageSaveFormat.Svg, direct.Width, direct.Height);

        var difference = VectorRoundTrip.TolerantDifference(direct, again);
        Assert.IsTrue(difference <= allowed, name + ": " + (100 * difference).ToString("0.00") + "% of the pixels differ, at most " + (100 * allowed) + "% is allowed");
    }

    // ---- EMF: the file -----------------------------------------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow("paths-fills")]
    [DataRow("paths-strokes")]
    [DataRow("paths-clips-transforms")]
    [DataRow("text-latin")]
    [DataRow("images-basic")]
    [DataRow("images-tiles")]
    [DataRow("gradients")]
    [DataRow("compositing")]
    public void EveryPageOfTheCorpus_IsWrittenAsAnEmf_ThatEndsProperly(string name)
    {
        var bytes = VectorRoundTrip.Render(Corpus(name), XpsImageSaveFormat.Emf, Width);

        var types = VectorRoundTrip.EmfRecordTypes(bytes);
        Assert.AreEqual(1u, types[0], "EMR_HEADER");
        Assert.AreEqual(14u, types[types.Count - 1], "EMR_EOF");
        Assert.AreEqual((uint)bytes.Length, BitConverter.ToUInt32(bytes, 48), "the size in the header");
        Assert.AreEqual((uint)types.Count, BitConverter.ToUInt32(bytes, 52), "the number of records in the header");
        Assert.IsFalse(types.Contains(70), "classic records only, no EMF+ comments");
    }

    [TestMethod]
    public void AnEmf_HasThePhysicalSizeOfThePage()
    {
        // 816 x 1056 units are 8.5 x 11 inch; the frame of the header is in 0.01 mm
        var package = SyntheticPages.PackageFromXml(SyntheticPages.PageXml("<Path Data=\"M 10,10 L 20,10 L 20,20 Z\" Fill=\"#FF000000\"/>", 816, 1056), 816, 1056);
        var bytes = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Width = 800 });

        var frameWidth = BitConverter.ToInt32(bytes, 32) - BitConverter.ToInt32(bytes, 24);
        var frameHeight = BitConverter.ToInt32(bytes, 36) - BitConverter.ToInt32(bytes, 28);
        Assert.AreEqual(21590, frameWidth, 220);
        Assert.AreEqual(27940, frameHeight, 280);
    }

    [TestMethod]
    public void AClipInAnEmf_IsAClipPath_ForEveryLevel()
    {
        var body = "<Canvas Clip=\"M 10,10 L 90,10 L 90,90 L 10,90 Z\"><Canvas Clip=\"M 50,0 L 100,50 L 50,100 L 0,50 Z\"><Path Data=\"M 0,0 L 100,0 L 100,100 L 0,100 Z\" Fill=\"#FF000000\"/></Canvas></Canvas>";
        var package = SyntheticPages.PackageFromXml(SyntheticPages.PageXml(body, 100, 100), 100, 100);
        var bytes = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Width = 100 });

        var types = VectorRoundTrip.EmfRecordTypes(bytes);
        Assert.AreEqual(3, types.Count(t => t == 67), "EMR_SELECTCLIPPATH: the clip of the page's canvas, the clip inside it that intersects, and the reset after the canvas ends");
    }

    [TestMethod]
    public void AGroupWithOpacityInAnEmf_IsOneImage_AndAGroupThatChangesNothingIsNot()
    {
        var overlapping = "<Canvas Opacity=\"0.5\"><Path Data=\"M 10,10 L 60,10 L 60,60 L 10,60 Z\" Fill=\"#FF000000\"/><Path Data=\"M 30,30 L 80,30 L 80,80 L 30,80 Z\" Fill=\"#FF000000\"/></Canvas>";
        var plain = "<Canvas><Path Data=\"M 10,10 L 60,10 L 60,60 L 10,60 Z\" Fill=\"#FF000000\"/><Path Data=\"M 30,30 L 80,30 L 80,80 L 30,80 Z\" Fill=\"#FF000000\"/></Canvas>";

        var layered = VectorRoundTrip.EmfRecordTypes(SyntheticPages.PackageFromXml(SyntheticPages.PageXml(overlapping, 100, 100), 100, 100)
            .RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Width = 100 }));
        var flat = VectorRoundTrip.EmfRecordTypes(SyntheticPages.PackageFromXml(SyntheticPages.PageXml(plain, 100, 100), 100, 100)
            .RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Width = 100 }));

        Assert.AreEqual(1, layered.Count(t => t == 114), "one EMR_ALPHABLEND: an EMF has no group opacity");
        Assert.AreEqual(0, flat.Count(t => t == 114));
    }

    // a rectangle filled with a gradient (a rectangle, because a WMF can only clip to one)
    internal static string GradientRectangle(string brush) =>
        "<Path Data=\"M 10,10 L 90,10 L 90,60 L 10,60 Z\"><Path.Fill>" + brush + "</Path.Fill></Path>";

    internal static string Linear(string stops, string spread = "Pad", string points = "StartPoint=\"10,0\" EndPoint=\"90,0\"") =>
        "<LinearGradientBrush MappingMode=\"Absolute\" SpreadMethod=\"" + spread + "\" " + points + "><LinearGradientBrush.GradientStops>" + stops + "</LinearGradientBrush.GradientStops></LinearGradientBrush>";

    internal const string RedToBlue = "<GradientStop Color=\"#FFFF0000\" Offset=\"0\"/><GradientStop Color=\"#FF0000FF\" Offset=\"1\"/>";

    internal static string Radial(string stops) =>
        "<RadialGradientBrush MappingMode=\"Absolute\" Center=\"50,35\" GradientOrigin=\"50,35\" RadiusX=\"40\" RadiusY=\"25\"><RadialGradientBrush.GradientStops>" + stops + "</RadialGradientBrush.GradientStops></RadialGradientBrush>";

    [TestMethod]
    public void ALinearGradient_IsSolidBands_InAnEmf_NotABitmap()
    {
        var diagnostics = new XpsRenderDiagnostics();
        var bytes = SyntheticPages.PackageFromXml(SyntheticPages.PageXml(GradientRectangle(Linear(RedToBlue)), 100, 100), 100, 100)
            .RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Width = 100, Diagnostics = diagnostics });

        var types = VectorRoundTrip.EmfRecordTypes(bytes);
        Assert.AreEqual(0, diagnostics.Count, "nothing is a bitmap, so nothing is reported");
        Assert.AreEqual(0, types.Count(t => t == 81 || t == 114), "no EMR_STRETCHDIBITS and no EMR_ALPHABLEND");
        Assert.IsTrue(types.Count(t => t == 39) >= 100, "a brush for each band: " + types.Count(t => t == 39));
        Assert.IsTrue(bytes.Length < 150_000, "EMF was " + bytes.Length + " bytes (a bitmap of that area at 150 dpi is more)");
    }

    [TestMethod]
    public void ARadialGradientWithItsFocusAtTheCentre_IsDiscs_InAnEmf()
    {
        var diagnostics = new XpsRenderDiagnostics();
        var bytes = SyntheticPages.PackageFromXml(SyntheticPages.PageXml(GradientRectangle(Radial(RedToBlue)), 100, 100), 100, 100)
            .RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Width = 100, Diagnostics = diagnostics });

        var types = VectorRoundTrip.EmfRecordTypes(bytes);
        Assert.AreEqual(0, diagnostics.Count);
        Assert.AreEqual(0, types.Count(t => t == 81 || t == 114));
        Assert.IsTrue(types.Count(t => t == 39) >= 100);
    }

    [TestMethod]
    public void AGradientThatRepeatsManyTimes_OrHasTransparentStops_IsABitmap_AndSaysWhy()
    {
        var repeated = new XpsRenderDiagnostics();
        SyntheticPages.PackageFromXml(SyntheticPages.PageXml(GradientRectangle(Linear(RedToBlue, "Repeat", "StartPoint=\"10,0\" EndPoint=\"10.5,0\"")), 100, 100), 100, 100)
            .RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Width = 100, Diagnostics = repeated });
        var transparent = new XpsRenderDiagnostics();
        SyntheticPages.PackageFromXml(SyntheticPages.PageXml(GradientRectangle(Linear("<GradientStop Color=\"#80FF0000\" Offset=\"0\"/><GradientStop Color=\"#FF0000FF\" Offset=\"1\"/>")), 100, 100), 100, 100)
            .RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Width = 100, Diagnostics = transparent });

        Assert.IsTrue(repeated.Items.Single(d => d.Code == XpsRenderDiagnosticCodes.RasterFallback).Message.Contains("repeats"));
        Assert.IsTrue(transparent.Items.Single(d => d.Code == XpsRenderDiagnosticCodes.RasterFallback).Message.Contains("transparent"));
    }

    [TestMethod]
    public void TheGradientPage_IsMostlyBands_InAnEmf_AndSmallerThanItWas()
    {
        var diagnostics = new XpsRenderDiagnostics();
        var bytes = VectorRoundTrip.Render(Corpus("gradients"), XpsImageSaveFormat.Emf, Width, diagnostics);

        var fallbacks = diagnostics.Items.Where(d => d.Code == XpsRenderDiagnosticCodes.RasterFallback).Sum(d => d.Count);
        Assert.IsTrue(fallbacks >= 1 && fallbacks <= 10, "only what cannot be bands: transparent stops, a focus away from the centre, cones (" + fallbacks + ")");
        Assert.IsTrue(bytes.Length < 2_000_000, "EMF was " + bytes.Length + " bytes (4 MB when every gradient was a bitmap)");
    }

    // ---- EMF: drawn again by DRIT.Drawing's player (the clip, the pens and the images; its player does not do the rest) ----------------

    [DataTestMethod]
    [DataRow("paths-fills", 0.06)]
    [DataRow("paths-strokes", 0.09)]
    [DataRow("paths-clips-transforms", 0.02)]
    [DataRow("text-latin", 0.06)]
    [DataRow("text-direction-style", 0.04)]
    public void Emf_DrawnAgain_IsTheDirectRendering(string name, double allowed)
    {
        var package = Corpus(name);
        using var direct = Direct(package);
        var bytes = VectorRoundTrip.Render(package, XpsImageSaveFormat.Emf, Width);

        using var again = VectorRoundTrip.Rasterize(bytes, XpsImageSaveFormat.Emf, direct.Width, direct.Height);

        var difference = VectorRoundTrip.TolerantDifference(direct, again);
        Assert.IsTrue(difference <= allowed, name + ": " + (100 * difference).ToString("0.00") + "% of the pixels differ, at most " + (100 * allowed) + "% is allowed");
    }

    // ---- the options -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TheVectorFormats_AreSavedToFiles()
    {
        var package = Corpus("paths-fills");
        var folder = Path.Combine(Path.GetTempPath(), "xps-vector-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            package.Save(Path.Combine(folder, "page.svg"), new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = Width });
            package.Save(Path.Combine(folder, "page.emf"), new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Width = Width });
            package.Save(Path.Combine(folder, "all"), new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = Width, PageCount = 0 });

            Assert.IsTrue(File.ReadAllText(Path.Combine(folder, "page.svg")).Contains("<svg"));
            var emf = File.ReadAllBytes(Path.Combine(folder, "page.emf"));
            Assert.AreEqual(0x464D4520u, BitConverter.ToUInt32(emf, 40), "the signature of the header of an EMF");
            Assert.IsTrue(File.Exists(Path.Combine(folder, "all")), "a single page goes to the file name as it is");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [TestMethod]
    public void TheDefaultExtensionsOfTheVectorFormats_AreSvgAndEmf()
    {
        Assert.AreEqual(".svg", Rendering.Internal.ImageEncoder.DefaultExtension(XpsImageSaveFormat.Svg));
        Assert.AreEqual(".emf", Rendering.Internal.ImageEncoder.DefaultExtension(XpsImageSaveFormat.Emf));
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(1201)]
    public void RasterFallbackDpi_MustBeInRange(int dpi)
    {
        var package = Corpus("paths-fills");

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { RasterFallbackDpi = dpi }));
    }

    [TestMethod]
    public void TheVectorFormats_KeepTheLimitOnTheCanvas()
    {
        var package = Corpus("paths-fills");

        Assert.ThrowsException<ArgumentException>(() => package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = 10_000, MaxPixels = 1000 }));
    }

    [TestMethod]
    public void ARenderingToAVectorImage_CanBeCancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var renderer = new XpsRenderer(Corpus("paths-fills"));

        Assert.ThrowsException<OperationCanceledException>(() => renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg), cts.Token));
    }

    // ---- a real renderer (where there is one) -------------------------------------------------------------------------------------

    private static string? FindBrowser()
    {
        var named = Environment.GetEnvironmentVariable("DRIT_SVG_BROWSER");
        if (!string.IsNullOrEmpty(named) && File.Exists(named)) return named;
        foreach (var path in new[]
        {
            @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
            @"C:\Program Files\Google\Chrome\Application\chrome.exe", "/usr/bin/chromium", "/usr/bin/google-chrome",
        })
        {
            if (File.Exists(path)) return path;
        }

        return null;
    }

    [DataTestMethod]
    [DataRow("paths-clips-transforms", 0.01)]
    [DataRow("images-basic", 0.01)]
    [DataRow("gradients", 0.03)]
    [DataRow("compositing", 0.02)]
    public void Svg_DrawnByABrowser_IsTheDirectRendering(string name, double allowed)
    {
        var browser = FindBrowser();
        if (browser is null)
        {
            OracleGate.Unavailable(Oracle.SvgBrowser, "No browser was found (set DRIT_SVG_BROWSER to the path of Edge or Chrome).");
            return;
        }

        var package = Corpus(name);
        using var direct = Direct(package);
        var work = Path.Combine(Path.GetTempPath(), "xps-svg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var svgPath = Path.Combine(work, "page.svg");
            File.WriteAllBytes(svgPath, VectorRoundTrip.Render(package, XpsImageSaveFormat.Svg, Width));
            var htmlPath = Path.Combine(work, "page.html");
            File.WriteAllText(htmlPath, "<html><body style=\"margin:0;background:white\"><img src=\"" + new Uri(svgPath).AbsoluteUri + "\" width=\"" + direct.Width + "\" height=\"" + direct.Height + "\" style=\"display:block\"></body></html>");
            var shot = Path.Combine(work, "shot.png");
            using (var process = Process.Start(new ProcessStartInfo(browser,
                "--headless=new --disable-gpu --hide-scrollbars --force-device-scale-factor=1 --window-size=" + direct.Width + "," + (direct.Height + 120) + " --screenshot=\"" + shot + "\" \"" + new Uri(htmlPath).AbsoluteUri + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            })!)
            {
                if (!process.WaitForExit(60_000))
                {
                    process.Kill();
                }
            }

            if (!File.Exists(shot))
            {
                OracleGate.Unavailable(Oracle.SvgBrowser, "The browser made no screenshot.");
                return;
            }

            using var all = new Bitmap(shot);
            using var cropped = new Bitmap(direct.Width, direct.Height);
            using (var g = DRIT.Drawing.Graphics.FromImage(cropped))
            {
                g.DrawImage(all, 0, 0);
            }

            var difference = VectorRoundTrip.TolerantDifference(direct, cropped);
            Assert.IsTrue(difference <= allowed, name + " in a browser: " + (100 * difference).ToString("0.00") + "% of the pixels differ, at most " + (100 * allowed) + "% is allowed");
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (IOException) { }
        }
    }

    [TestMethod]
    public void AliasedEdges_AreDrawnWithoutAntiAliasing_ByABrowser()
    {
        var browser = FindBrowser();
        if (browser is null)
        {
            OracleGate.Unavailable(Oracle.SvgBrowser, "No browser was found (set DRIT_SVG_BROWSER to the path of Edge or Chrome).");
            return;
        }

        // two black triangles with a long diagonal edge: the left one asks for aliased edges, the right one does not
        var package = SyntheticPages.PackageFromXml(
            SyntheticPages.PageXml("<Path Data=\"M 5,5 L 95,5 L 5,95 Z\" Fill=\"#FF000000\" RenderOptions.EdgeMode=\"Aliased\"/><Path Data=\"M 105,5 L 195,5 L 105,95 Z\" Fill=\"#FF000000\"/>", 200, 100), 200, 100);
        var work = Path.Combine(Path.GetTempPath(), "xps-crisp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var svgPath = Path.Combine(work, "page.svg");
            File.WriteAllBytes(svgPath, package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = 200 }));
            var htmlPath = Path.Combine(work, "page.html");
            File.WriteAllText(htmlPath, "<html><body style=\"margin:0;background:white\"><img src=\"" + new Uri(svgPath).AbsoluteUri + "\" width=\"200\" height=\"100\" style=\"display:block\"></body></html>");
            var shot = Path.Combine(work, "shot.png");
            using (var process = Process.Start(new ProcessStartInfo(browser,
                "--headless=new --disable-gpu --hide-scrollbars --force-device-scale-factor=1 --window-size=200,220 --screenshot=\"" + shot + "\" \"" + new Uri(htmlPath).AbsoluteUri + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            })!)
            {
                if (!process.WaitForExit(60_000))
                {
                    process.Kill();
                }
            }

            if (!File.Exists(shot))
            {
                OracleGate.Unavailable(Oracle.SvgBrowser, "The browser made no screenshot.");
                return;
            }

            using var image = new Bitmap(shot);
            int Grey(int x0, int x1)
            {
                var count = 0;
                for (var y = 0; y < 100; y++)
                {
                    for (var x = x0; x < x1; x++)
                    {
                        var c = image.GetPixel(x, y);
                        if (c.R > 40 && c.R < 215) count++;
                    }
                }

                return count;
            }

            var aliased = Grey(0, 100);
            var smooth = Grey(100, 200);
            Assert.IsTrue(smooth > 40, "the anti-aliased triangle has grey pixels along its diagonal: " + smooth);
            Assert.AreEqual(0, aliased, "crispEdges: a browser draws the edges of the aliased triangle without grey pixels");
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (IOException) { }
        }
    }

    [DataTestMethod]
    [DataRow("paths-fills", 0.05)]
    [DataRow("paths-strokes", 0.04)]
    [DataRow("paths-clips-transforms", 0.02)]
    [DataRow("text-latin", 0.05)]
    [DataRow("images-basic", 0.03)]
    [DataRow("images-tiles", 0.06)]
    [DataRow("gradients", 0.04)]
    [DataRow("compositing", 0.09)]
    public void Emf_PlayedByGdiPlus_IsTheDirectRendering(string name, double allowed)
    {
        var repository = RepositoryFolder();
        var probe = Path.Combine(repository, "tools", "rendering", "ProbeGdi", "bin", "Release", "net8.0-windows", "ProbeGdi.dll");
        if (!OperatingSystem.IsWindows() || !File.Exists(probe))
        {
            OracleGate.Unavailable(Oracle.GdiPlus, "GDI+ is the player of Windows: build tools/rendering/ProbeGdi (dotnet build -c Release) to run this check.");
            return;
        }

        var package = Corpus(name);
        using var direct = Direct(package);
        var work = Path.Combine(Path.GetTempPath(), "xps-emf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var emf = Path.Combine(work, "page.emf");
            File.WriteAllBytes(emf, VectorRoundTrip.Render(package, XpsImageSaveFormat.Emf, Width));
            var png = Path.Combine(work, "page.png");
            using (var process = Process.Start(new ProcessStartInfo("dotnet", "\"" + probe + "\" \"" + emf + "\" \"" + png + "\" " + direct.Width + " " + direct.Height)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            })!)
            {
                process.WaitForExit(120_000);
            }

            if (!File.Exists(png))
            {
                OracleGate.Unavailable(Oracle.GdiPlus, "GDI+ made no image.");
                return;
            }

            using var played = new Bitmap(png);
            var difference = VectorRoundTrip.TolerantDifference(direct, played);
            var numbers = Environment.GetEnvironmentVariable("DRIT_WMF_DUMP");
            if (!string.IsNullOrEmpty(numbers))
            {
                File.AppendAllText(Path.Combine(numbers, "numbers-emf.txt"), name + " " + (100 * difference).ToString("0.00") + "%" + Environment.NewLine);
            }

            Assert.IsTrue(difference <= allowed, name + " in GDI+: " + (100 * difference).ToString("0.00") + "% of the pixels differ, at most " + (100 * allowed) + "% is allowed");
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (IOException) { }
        }
    }
}
