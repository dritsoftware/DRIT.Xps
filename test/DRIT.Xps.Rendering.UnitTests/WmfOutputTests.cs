using System.Diagnostics;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// The page written as a placeable WMF: that the file is what a WMF must be (the headers agree with the records, the coordinates are 16 bit, the records are the ones that keep a
/// feature vector), what it says when it cannot keep something, and, where Windows is, that GDI+ (the player of Windows) draws it as the direct rendering within a tolerance.
/// </summary>
[TestClass]
public sealed class WmfOutputTests
{
    private const int Width = 400;

    private const ushort MetaPolygon = 0x0324;
    private const ushort MetaPolyPolygon = 0x0538;
    private const ushort MetaStretchDib = 0x0F43;
    private const ushort MetaIntersectClipRect = 0x0416;
    private const ushort MetaCreateRegion = 0x06FF;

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

    private static byte[] Wmf(XpsPackage package, int width = Width, XpsRenderDiagnostics? diagnostics = null, int fallbackDpi = 150) =>
        package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Wmf) { Width = width, Diagnostics = diagnostics, RasterFallbackDpi = fallbackDpi });

    private static XpsPackage Synthetic(string body, int width = 100, int height = 100) =>
        SyntheticPages.PackageFromXml(SyntheticPages.PageXml(body, width, height), width, height);

    /// <summary>The records of a placeable WMF in order: (function, size in 16-bit words, offset of the record).</summary>
    private static List<(ushort Function, uint Words, int Offset)> Records(byte[] wmf)
    {
        var records = new List<(ushort, uint, int)>();
        for (var pos = 22 + 18; pos + 6 <= wmf.Length;)
        {
            var words = BitConverter.ToUInt32(wmf, pos);
            var function = BitConverter.ToUInt16(wmf, pos + 4);
            records.Add((function, words, pos));
            if (words < 3 || function == 0) break;
            pos += (int)words * 2;
        }

        return records;
    }

    private static int Count(byte[] wmf, ushort function) => Records(wmf).Count(r => r.Function == function);

    // ---- the file --------------------------------------------------------------------------------------------------------------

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
    public void EveryPageOfTheCorpus_IsWrittenAsAWmf_WhoseHeadersAgreeWithItsRecords(string name)
    {
        var bytes = Wmf(Corpus(name));

        Assert.AreEqual(0x9AC6CDD7u, BitConverter.ToUInt32(bytes, 0), "the placeable key");
        ushort checksum = 0;
        for (var i = 0; i < 10; i++) checksum ^= BitConverter.ToUInt16(bytes, i * 2);
        Assert.AreEqual(checksum, BitConverter.ToUInt16(bytes, 20), "the checksum of the placeable header");
        Assert.AreEqual(9, BitConverter.ToUInt16(bytes, 22 + 2), "the header size in words");
        Assert.AreEqual(0x0300, BitConverter.ToUInt16(bytes, 22 + 4), "the version");
        Assert.AreEqual((uint)((bytes.Length - 22) / 2), BitConverter.ToUInt32(bytes, 22 + 6), "the size of the metafile in words");

        var records = Records(bytes);
        Assert.AreEqual(0, records[^1].Function, "META_EOF is last");
        Assert.AreEqual(3u, records[^1].Words);
        Assert.AreEqual((uint)records.Max(r => (long)r.Words), BitConverter.ToUInt32(bytes, 22 + 12), "the largest record");
        Assert.AreEqual(bytes.Length, records[^1].Offset + 6, "the records end the file");
        foreach (var record in records)
        {
            Assert.IsTrue(record.Offset + record.Words * 2 <= bytes.Length, "a record that runs past the end of the file");
        }
    }

    [TestMethod]
    public void AWmf_HasThePhysicalSizeOfThePage_InItsPlaceableHeader()
    {
        // 816 x 1056 units are 8.5 x 11 inch
        var bytes = Wmf(Synthetic("<Path Data=\"M 10,10 L 20,10 L 20,20 Z\" Fill=\"#FF000000\"/>", 816, 1056), 800);

        var right = BitConverter.ToInt16(bytes, 10);
        var bottom = BitConverter.ToInt16(bytes, 12);
        var inch = BitConverter.ToUInt16(bytes, 14);
        Assert.AreEqual(8.5, right / (double)inch, 0.02);
        Assert.AreEqual(11.0, bottom / (double)inch, 0.02);
        Assert.AreEqual(600, inch, "whole-number coordinates need a fine canvas");
    }

    [TestMethod]
    public void APageTooLargeForSixteenBitCoordinates_IsWrittenCoarser()
    {
        // 100 x 100 inch at 600 dpi would be 60,000 units
        var bytes = Wmf(Synthetic("<Path Data=\"M 10,10 L 2000,10 L 2000,2000 Z\" Fill=\"#FF000000\"/>", 9600, 9600), 800);

        var right = BitConverter.ToInt16(bytes, 10);
        var inch = BitConverter.ToUInt16(bytes, 14);
        Assert.IsTrue(right > 20000 && right <= 32767, "the canvas is " + right + " units");
        Assert.AreEqual(100.0, right / (double)inch, 0.5, "and still 100 inches");
    }

    [TestMethod]
    public void OpaqueShapesAndStrokes_ArePolygons_NotBitmaps()
    {
        var bytes = Wmf(Synthetic(
            "<Path Data=\"M 10,10 L 60,10 L 60,60 L 10,60 Z\" Fill=\"#FF3366CC\" Stroke=\"#FF000000\" StrokeThickness=\"3\"/>"
            + "<Path Data=\"M 20,80 C 30,60 60,100 90,70\" Stroke=\"#FFCC3300\" StrokeThickness=\"2\" StrokeDashArray=\"3 2\"/>"));

        Assert.IsTrue(Count(bytes, MetaPolygon) + Count(bytes, MetaPolyPolygon) >= 3, "polygons");
        Assert.AreEqual(0, Count(bytes, MetaStretchDib), "a page of opaque shapes has no bitmap");
        Assert.IsTrue(bytes.Length < 50_000, "it is " + bytes.Length + " bytes");
    }

    [TestMethod]
    public void ATranslucentShape_IsABitmapOverThePage_AndTheOpaqueOnesAreNot()
    {
        var diagnostics = new XpsRenderDiagnostics();
        var bytes = Wmf(Corpus("paths-fills"), diagnostics: diagnostics);

        Assert.AreEqual(2, Count(bytes, MetaStretchDib), "the two translucent shapes of the page");
        Assert.IsTrue(Count(bytes, MetaPolygon) + Count(bytes, MetaPolyPolygon) > 5, "and the rest is polygons");
        var report = diagnostics.Items.Single(i => i.Code == XpsRenderDiagnosticCodes.RasterFallback);
        Assert.AreEqual(2, report.Count, "each bitmap is counted");
    }

    [TestMethod]
    public void ARectangleClip_IsOneClipRectangle_AndAnyOtherClipIsAppliedToTheShapes()
    {
        var rectangle = Wmf(Synthetic("<Canvas Clip=\"M 10,10 L 60,10 L 60,60 L 10,60 Z\"><Path Data=\"M 0,0 L 100,0 L 100,100 L 0,100 Z\" Fill=\"#FF3366CC\"/></Canvas>"));
        var round = Wmf(Synthetic("<Canvas Clip=\"M 10,50 A 40,40 0 1 1 90,50 A 40,40 0 1 1 10,50 Z\"><Path Data=\"M 0,0 L 100,0 L 100,100 L 0,100 Z\" Fill=\"#FF3366CC\"/></Canvas>"));

        Assert.AreEqual(1, Count(rectangle, MetaIntersectClipRect), "a rectangle");
        Assert.AreEqual(1, Count(round, MetaIntersectClipRect), "the bounds of the clip: players take the coordinates of a region object as device pixels, so there is none");
        Assert.AreEqual(0, Count(round, MetaCreateRegion));
        Assert.IsTrue(Count(round, MetaPolyPolygon) >= 1, "the fill is the polygons of its intersection with the clip");
    }

    [TestMethod]
    public void AGroupWithOpacity_IsOneOpaqueImage_AndAGroupThatChangesNothingIsNot()
    {
        const string overlapping = "<Path Data=\"M 10,10 L 70,10 L 70,70 L 10,70 Z\" Fill=\"#FFCC0000\"/><Path Data=\"M 40,40 L 90,40 L 90,90 L 40,90 Z\" Fill=\"#FF0000CC\"/>";
        var layered = Wmf(Synthetic("<Canvas Opacity=\"0.5\">" + overlapping + "</Canvas>"));
        var flat = Wmf(Synthetic("<Canvas>" + overlapping + "</Canvas>"));

        Assert.AreEqual(1, Count(layered, MetaStretchDib), "one image for the group");
        Assert.AreEqual(0, Count(flat, MetaStretchDib), "a group that changes nothing stays vector");
    }

    [TestMethod]
    public void ALinearGradientOnARectangle_IsSolidBands_InAWmf_NotABitmap()
    {
        var diagnostics = new XpsRenderDiagnostics();
        var bytes = Wmf(Synthetic(VectorOutputTests.GradientRectangle(VectorOutputTests.Linear(VectorOutputTests.RedToBlue))), 100, diagnostics);

        Assert.AreEqual(0, diagnostics.Count, "nothing is a bitmap");
        Assert.AreEqual(0, Count(bytes, MetaStretchDib));
        Assert.IsTrue(Count(bytes, MetaPolygon) >= 100, "a polygon for each band: " + Count(bytes, MetaPolygon));
        Assert.AreEqual(1, Count(bytes, MetaIntersectClipRect), "the rectangle is the clip of all of them");
        Assert.IsTrue(bytes.Length < 80_000, "WMF was " + bytes.Length + " bytes");
    }

    [TestMethod]
    public void AGradientInAShapeThatIsNotARectangle_OrARadialOne_IsABitmapInAWmf_AndSaysWhy()
    {
        var triangle = new XpsRenderDiagnostics();
        var bytes = Wmf(Synthetic("<Path Data=\"M 10,10 L 90,10 L 50,60 Z\"><Path.Fill>" + VectorOutputTests.Linear(VectorOutputTests.RedToBlue) + "</Path.Fill></Path>"), 100, triangle);
        var radial = new XpsRenderDiagnostics();
        Wmf(Synthetic(VectorOutputTests.GradientRectangle(VectorOutputTests.Radial(VectorOutputTests.RedToBlue))), 100, radial);

        Assert.AreEqual(1, Count(bytes, MetaStretchDib));
        Assert.IsTrue(triangle.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.RasterFallback && d.Message.Contains("rectangle")));
        Assert.IsTrue(radial.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.RasterFallback && d.Message.Contains("rectangle")));
    }

    [TestMethod]
    public void TheGradientPage_IsMostlyBands_InAWmf()
    {
        var diagnostics = new XpsRenderDiagnostics();
        var bytes = Wmf(Corpus("gradients"), diagnostics: diagnostics);

        Assert.IsTrue(diagnostics.Items.Any(i => i.Code == XpsRenderDiagnosticCodes.RasterFallback), "what cannot be bands is reported");
        Assert.IsTrue(Count(bytes, MetaStretchDib) is > 0 and < 30, "bitmaps: " + Count(bytes, MetaStretchDib) + " (a bitmap for each of the 28 gradients before)");
        Assert.IsTrue(Count(bytes, MetaPolygon) > 1000, "the bands");
    }

    [TestMethod]
    public void TheFallbackDpi_ChangesTheBitmaps()
    {
        var package = Corpus("gradients");
        var low = Wmf(package, fallbackDpi: 48);
        var high = Wmf(package, fallbackDpi: 288);

        Assert.IsTrue(high.Length > 2 * low.Length, "the bitmaps are larger: " + low.Length + " and " + high.Length);
    }

    [TestMethod]
    public void TheDefaultExtensionOfTheFormat_IsWmf()
    {
        Assert.AreEqual(".wmf", Rendering.Internal.ImageEncoder.DefaultExtension(XpsImageSaveFormat.Wmf));
    }

    [TestMethod]
    public void ThreeThousandShapes_AreAFewHundredKilobytes_AndFast()
    {
        var body = new System.Text.StringBuilder();
        for (var i = 0; i < 3000; i++)
        {
            var x = i % 60 * 10;
            var y = i / 60 * 10;
            body.Append("<Path Data=\"M " + x + "," + y + " L " + (x + 8) + "," + y + " L " + (x + 8) + "," + (y + 8) + " L " + x + "," + (y + 8) + " Z\" Fill=\"#FF"
                + (i * 37 % 256).ToString("X2") + (i * 91 % 256).ToString("X2") + "40\" Stroke=\"#FF000000\" StrokeThickness=\"0.5\"/>");
        }

        var watch = Stopwatch.StartNew();
        var bytes = Wmf(Synthetic(body.ToString(), 600, 500), 600);

        Assert.IsTrue(bytes.Length < 1_200_000, "WMF was " + bytes.Length);
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(20), "took " + watch.Elapsed);
        Assert.AreEqual(0, Count(bytes, MetaStretchDib), "all of it is vector");
    }

    [TestMethod]
    public void ThreeHundredTranslucentShapes_AreBitmapsOverThePage_InReasonableTime()
    {
        var body = new System.Text.StringBuilder();
        for (var i = 0; i < 300; i++)
        {
            var x = i % 20 * 28;
            var y = i / 20 * 28;
            body.Append("<Path Data=\"M " + x + "," + y + " L " + (x + 40) + "," + y + " L " + (x + 40) + "," + (y + 40) + " L " + x + "," + (y + 40) + " Z\" Fill=\"#80"
                + (i * 37 % 256).ToString("X2") + (i * 91 % 256).ToString("X2") + "40\"/>");
        }

        var diagnostics = new XpsRenderDiagnostics();
        var watch = Stopwatch.StartNew();
        var bytes = Wmf(Synthetic(body.ToString(), 600, 500), 600, diagnostics);

        Assert.AreEqual(300, Count(bytes, MetaStretchDib));
        Assert.AreEqual(300, diagnostics.Items.Single(i => i.Code == XpsRenderDiagnosticCodes.RasterFallback).Count);
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(30), "took " + watch.Elapsed);
    }

    // ---- GDI+ ------------------------------------------------------------------------------------------------------------------

    private static string? Probe()
    {
        var probe = Path.Combine(RepositoryFolder(), "tools", "rendering", "ProbeGdi", "bin", "Release", "net8.0-windows", "ProbeGdi.dll");
        return OperatingSystem.IsWindows() && File.Exists(probe) ? probe : null;
    }

    private static Bitmap? PlayInGdiPlus(string probe, byte[] wmf, int width, int height, string name, byte[]? directPng = null)
    {
        directPng ??= Array.Empty<byte>();
        var work = Path.Combine(Path.GetTempPath(), "xps-wmf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var file = Path.Combine(work, "page.wmf");
            File.WriteAllBytes(file, wmf);
            var png = Path.Combine(work, "page.png");
            using (var process = Process.Start(new ProcessStartInfo("dotnet", "\"" + probe + "\" \"" + file + "\" \"" + png + "\" " + width + " " + height)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            })!)
            {
                process.WaitForExit(120_000);
            }

            var dump = Environment.GetEnvironmentVariable("DRIT_WMF_DUMP");
            if (!string.IsNullOrEmpty(dump) && File.Exists(png))
            {
                Directory.CreateDirectory(dump);
                File.Copy(file, Path.Combine(dump, name + ".wmf"), true);
                File.Copy(png, Path.Combine(dump, name + "-gdi.png"), true);
                File.WriteAllBytes(Path.Combine(dump, name + "-direct.png"), directPng);
            }

            return File.Exists(png) ? new Bitmap(new MemoryStream(File.ReadAllBytes(png))) : null;
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (IOException) { }
        }
    }

    [DataTestMethod]
    [DataRow("paths-fills", 0.02)]
    [DataRow("paths-strokes", 0.03)]
    [DataRow("paths-clips-transforms", 0.02)]
    [DataRow("text-latin", 0.05)]
    [DataRow("text-direction-style", 0.04)]
    [DataRow("images-basic", 0.02)]
    [DataRow("images-tiles", 0.04)]
    [DataRow("gradients", 0.03)]
    [DataRow("compositing", 0.02)]
    public void Wmf_PlayedByGdiPlus_IsTheDirectRendering(string name, double allowed)
    {
        var probe = Probe();
        if (probe is null)
        {
            OracleGate.Unavailable(Oracle.GdiPlus, "GDI+ is the player of Windows: build tools/rendering/ProbeGdi (dotnet build -c Release) to run this check.");
            return;
        }

        var package = Corpus(name);
        using var direct = Direct(package);
        using var played = PlayInGdiPlus(probe, Wmf(package), direct.Width, direct.Height, name,
            package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = Width }));
        if (played is null)
        {
            OracleGate.Unavailable(Oracle.GdiPlus, "GDI+ made no image.");
            return;
        }

        var difference = VectorRoundTrip.TolerantDifference(direct, played);
        var numbers = Environment.GetEnvironmentVariable("DRIT_WMF_DUMP");
        if (!string.IsNullOrEmpty(numbers))
        {
            File.AppendAllText(Path.Combine(numbers, "numbers.txt"), name + " " + (100 * difference).ToString("0.00") + "%" + Environment.NewLine);
        }

        Assert.IsTrue(difference <= allowed, name + " in GDI+: " + (100 * difference).ToString("0.00") + "% of the pixels differ, at most " + (100 * allowed) + "% is allowed");
    }
}
