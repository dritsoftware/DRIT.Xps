using DRIT.Drawing.Imaging;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Rendering.Conversion;
using DrawingGraphics = DRIT.Drawing.Graphics;
using Picture = DRIT.Drawing.Imaging.Metafile;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>A Windows metafile becomes a one-page XPS package whose picture is the picture that the metafile player draws.</summary>
[TestClass]
public sealed class MetafileImportTests
{
    // a red rectangle with a blue frame at (20, 10) - (80, 40) on a 100 x 50 picture (96 units to the inch: one unit is one pixel)
    private static byte[] RedRectangle() => new TinyWmf()
        .WindowOrg(0, 0).WindowExt(100, 50)
        .SolidBrush(255, 0, 0).SolidPen(0, 0, 255, 2)
        .Select(0).Select(1)
        .Rectangle(20, 10, 80, 40)
        .ToBytes(100, 50);

    private static Bitmap PlayerRaster(byte[] metafile, int width, int height)
    {
        using var picture = new Picture(new MemoryStream(metafile));
        var bitmap = new Bitmap(width, height);
        using var g = DrawingGraphics.FromImage(bitmap);
        g.Clear(DRIT.Drawing.Colors.Color.White);
        g.DrawImage(picture, new DRIT.Drawing.Geometry.RectangleF(0, 0, width, height));
        return bitmap;
    }

    [TestMethod]
    public void Metafile_IsOneDocumentWithOnePageOfTheSizeOfThePicture()
    {
        var result = XpsMetafileImporter.Import(RedRectangle());

        Assert.AreEqual(100, result.PageWidth, 1e-6);
        Assert.AreEqual(50, result.PageHeight, 1e-6);
        var page = result.Package.Documents.Single().Pages.Single();
        Assert.AreEqual(100, page.Width, 1e-6);
        Assert.AreEqual(50, page.Height, 1e-6);
        Assert.AreEqual(XpsFormat.Xps, result.Package.Format);
        Assert.AreEqual(0, result.Diagnostics.Count);
    }

    [TestMethod]
    public void PageSize_ScalesThePictureAndAGivenWidthKeepsTheAspectRatio()
    {
        var result = XpsMetafileImporter.Import(RedRectangle(), new XpsMetafileImportOptions { PageWidth = 200 });

        Assert.AreEqual(200, result.PageWidth, 1e-6);
        Assert.AreEqual(100, result.PageHeight, 1e-6);
        using var page = Rendered.Page(result.Package, 200);
        Assert.IsTrue(page.Is(100, 50, 255, 0, 0, 2), "the middle of the rectangle");
        Assert.IsTrue(page.IsWhite(10, 10), "outside the rectangle");
    }

    [TestMethod]
    public void RenderedPage_MatchesWhatThePlayerDrawsOfTheMetafile()
    {
        var bytes = RedRectangle();
        var result = XpsMetafileImporter.Import(bytes);

        using var xps = Rendered.Page(result.Package, 100);
        using var expected = PlayerRaster(bytes, 100, 50);

        var different = 0;
        for (var y = 0; y < 50; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                var a = xps.At(x, y);
                var e = expected.GetPixel(x, y);
                if (Math.Abs(a.R - e.R) > 40 || Math.Abs(a.G - e.G) > 40 || Math.Abs(a.B - e.B) > 40)
                {
                    different++;
                }
            }
        }

        Assert.IsTrue(different <= 60, different + " of 5000 pixels differ"); // the edge pixels of the frame
        Assert.IsTrue(xps.Is(50, 25, 255, 0, 0, 2));
    }

    [TestMethod]
    public void ClipRecord_ClipsWhatFollows()
    {
        var bytes = new TinyWmf()
            .WindowOrg(0, 0).WindowExt(100, 50)
            .SolidBrush(0, 128, 0).Select(0)
            .IntersectClipRect(0, 0, 50, 50)
            .Rectangle(0, 0, 100, 50)
            .ToBytes(100, 50);

        using var page = Rendered.Page(XpsMetafileImporter.Import(bytes).Package, 100);

        Assert.IsTrue(page.Is(25, 25, 0, 128, 0, 2), "inside the clip");
        Assert.IsTrue(page.IsWhite(75, 25), "outside the clip");
    }

    [TestMethod]
    public void OpenXpsFormat_IsWrittenInItsOwnNamespace()
    {
        var result = XpsMetafileImporter.Import(RedRectangle(), new XpsMetafileImportOptions { Format = XpsFormat.OpenXps });

        Assert.AreEqual(XpsFormat.OpenXps, result.Package.Format);
        Assert.IsTrue(result.Package.Documents.Single().Pages.Single().RawXml!.Contains("schemas.openxps.org", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Package_SurvivesSavingAndLoading()
    {
        var result = XpsMetafileImporter.Import(RedRectangle());

        var reloaded = SyntheticPages.SavedAndReloaded(result.Package);

        using var page = Rendered.Page(reloaded, 100);
        Assert.IsTrue(page.Is(50, 25, 255, 0, 0, 2));
    }

    [TestMethod]
    public void StreamAndFileOverloads_GiveTheSamePage()
    {
        var bytes = RedRectangle();
        var path = Path.Combine(Path.GetTempPath(), "DRIT.Xps.Rendering.UnitTests", Guid.NewGuid().ToString("N") + ".wmf");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        try
        {
            var fromBytes = XpsMetafileImporter.Import(bytes).Package.Documents.Single().Pages.Single().RawXml;
            Assert.AreEqual(fromBytes, XpsMetafileImporter.Import(new MemoryStream(bytes)).Package.Documents.Single().Pages.Single().RawXml);
            Assert.AreEqual(fromBytes, XpsMetafileImporter.ImportFile(path).Package.Documents.Single().Pages.Single().RawXml);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void BadInput_IsRefusedWithTheRightException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => XpsMetafileImporter.Import((byte[])null!));
        Assert.ThrowsException<ArgumentNullException>(() => XpsMetafileImporter.Import((Stream)null!));
        Assert.ThrowsException<ArgumentNullException>(() => XpsMetafileImporter.ImportFile(null!));
        Assert.ThrowsException<InvalidDataException>(() => XpsMetafileImporter.Import(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => XpsMetafileImporter.Import(RedRectangle(), new XpsMetafileImportOptions { PageWidth = -1 }));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => XpsMetafileImporter.Import(RedRectangle(), new XpsMetafileImportOptions { PageHeight = 70000 }));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => XpsMetafileImporter.Import(RedRectangle(), new XpsMetafileImportOptions { PageWidth = double.NaN }));
    }

    private static byte[] WithXorPicture() => new TinyWmf()
        .WindowOrg(0, 0).WindowExt(100, 50)
        .SolidBrush(0, 128, 0).Select(0).Rectangle(0, 0, 100, 50)
        .StretchDib(10, 10, 40, 40, 2, 2, (x, y) => (x + y) % 2 == 0 ? ((byte)255, (byte)0, (byte)0) : ((byte)0, (byte)0, (byte)255), 0x00660046)
        .ToBytes(100, 50);

    [TestMethod]
    public void RasterOperationOnTheDestination_IsApproximatedByDefault_AndReported()
    {
        var result = XpsMetafileImporter.Import(WithXorPicture());

        Assert.IsTrue(result.Diagnostics.Any(d => d.Code == "RasterOperationApproximated"));
        Assert.IsFalse(result.Diagnostics.Any(d => d.Code == XpsConversionDiagnosticCodes.RasterOperationsFlattened));
        Assert.IsTrue(result.Package.Documents.Single().Pages.Single().RawXml!.Contains("<Path", StringComparison.Ordinal));
    }

    [TestMethod]
    public void RasterOperationOnTheDestination_CanFlattenThePageToOnePicture()
    {
        var result = XpsMetafileImporter.Import(WithXorPicture(), new XpsMetafileImportOptions { RasterOperations = XpsMetafileRasterMode.Flatten });

        Assert.IsTrue(result.Diagnostics.Any(d => d.Code == XpsConversionDiagnosticCodes.RasterOperationsFlattened));
        Assert.IsFalse(result.Diagnostics.Any(d => d.Code == "RasterOperationApproximated"));
        var xml = result.Package.Documents.Single().Pages.Single().RawXml!;
        Assert.AreEqual(1, xml.Split(new[] { "<Path " }, StringSplitOptions.None).Length - 1);
        Assert.IsTrue(xml.Contains("ImageBrush", StringComparison.Ordinal));
        using var page = Rendered.Page(result.Package, 100);
        Assert.IsTrue(page.Is(70, 30, 0, 128, 0, 6), "the green rectangle outside the picture");
    }

    [TestMethod]
    public void Flatten_LeavesAMetafileWithoutSuchOperationsAlone()
    {
        var result = XpsMetafileImporter.Import(RedRectangle(), new XpsMetafileImportOptions { RasterOperations = XpsMetafileRasterMode.Flatten });

        Assert.AreEqual(0, result.Diagnostics.Count);
        Assert.IsFalse(result.Package.Documents.Single().Pages.Single().RawXml!.Contains("ImageBrush", StringComparison.Ordinal));
    }
}
