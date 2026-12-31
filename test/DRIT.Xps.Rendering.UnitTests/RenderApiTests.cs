using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>The public rendering API: formats, sizes, options, page ranges, async, drawing into a surface of the caller's.</summary>
[TestClass]
public sealed class RenderApiTests
{
    private static readonly XpsBrush Red = Solid(255, 0, 0);

    private static XpsPackage OnePage() => Package(t => t.Children.Add(Rect(10, 10, 30, 20, Red)), 100, 50);

    private static XpsPackage ThreePages()
    {
        var pages = new[]
        {
            Tree(100, 50),
            Tree(50, 100),
            Tree(200, 200),
        };
        pages[0].Children.Add(Rect(0, 0, 100, 50, Red));
        pages[1].Children.Add(Rect(0, 0, 50, 100, Solid(0, 255, 0)));
        pages[2].Children.Add(Rect(0, 0, 200, 200, Solid(0, 0, 255)));
        return Package(XpsFormat.Xps, pages);
    }

    private static string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "DRIT.Xps.Rendering.UnitTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    // ---- formats ---------------------------------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow(XpsImageSaveFormat.Png, new byte[] { 0x89, 0x50, 0x4E, 0x47 })]
    [DataRow(XpsImageSaveFormat.Jpeg, new byte[] { 0xFF, 0xD8, 0xFF })]
    [DataRow(XpsImageSaveFormat.Bmp, new byte[] { 0x42, 0x4D })]
    [DataRow(XpsImageSaveFormat.Gif, new byte[] { 0x47, 0x49, 0x46, 0x38 })]
    public void EveryFormat_IsEncodedAndDecodesAtTheRightSize(XpsImageSaveFormat format, byte[] signature)
    {
        var bytes = OnePage().RenderToImage(new XpsImageSaveOptions(format) { Width = 200 });

        CollectionAssert.AreEqual(signature, bytes.Take(signature.Length).ToArray());
        using var bitmap = new Bitmap(new MemoryStream(bytes));
        Assert.AreEqual((200, 100), (bitmap.Width, bitmap.Height));
        var inside = bitmap.GetPixel(40, 40);
        Assert.IsTrue(inside.R > 200 && inside.G < 60 && inside.B < 60, "the rectangle is red in " + format + ": " + inside);
        Assert.IsTrue(bitmap.GetPixel(150, 80).R > 240, "the page is white elsewhere");
    }

    [TestMethod]
    public void Tiff_IsEncodedAndDecodesAtTheRightSize()
    {
        var bytes = OnePage().RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Tiff) { Width = 200 });

        Assert.IsTrue((bytes[0] == 0x49 && bytes[1] == 0x49 && bytes[2] == 0x2A) || (bytes[0] == 0x4D && bytes[1] == 0x4D && bytes[3] == 0x2A), "a TIFF header");
        using var bitmap = new Bitmap(new MemoryStream(bytes));
        Assert.AreEqual((200, 100), (bitmap.Width, bitmap.Height));
        Assert.IsTrue(bitmap.GetPixel(40, 40).R > 200);
    }

    [DataTestMethod]
    [DataRow(XpsImageSaveFormat.Png, 0)]
    [DataRow(XpsImageSaveFormat.Tiff, 0)]
    [DataRow(XpsImageSaveFormat.Jpeg, 255)]
    [DataRow(XpsImageSaveFormat.Bmp, 255)]
    [DataRow(XpsImageSaveFormat.Gif, 255)]
    public void TransparentBackground_IsKeptOnlyByTheFormatsWithAlpha(XpsImageSaveFormat format, int expectedAlpha)
    {
        var bytes = OnePage().RenderToImage(new XpsImageSaveOptions(format) { Width = 100, TransparentBackground = true });

        using var bitmap = new Bitmap(new MemoryStream(bytes));
        var empty = bitmap.GetPixel(80, 40);
        Assert.AreEqual(expectedAlpha, empty.A, "alpha of the empty part of a " + format);
        if (expectedAlpha == 255)
        {
            Assert.IsTrue(empty.R > 240 && empty.G > 240 && empty.B > 240, "white, not black: " + empty);
        }
    }

    [TestMethod]
    public void JpegQuality_ChangesTheSize_AndIsClamped()
    {
        var package = Package(t =>
        {
            for (var i = 0; i < 40; i++)
            {
                t.Children.Add(Line(i * 2.5, 0, 100 - i * 2.5, 50, Solid((byte)(i * 6), (byte)(255 - i * 6), 90), 0.7));
            }
        });

        int Length(int quality) => package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Jpeg) { Width = 400, JpegQuality = quality }).Length;

        Assert.IsTrue(Length(10) < Length(95), "lower quality is smaller");
        Assert.AreEqual(Length(1), Length(-50), "below 1 is 1");
        Assert.AreEqual(Length(100), Length(1000), "above 100 is 100");
    }

    [TestMethod]
    public void Rendering_IsDeterministic()
    {
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 300 };

        CollectionAssert.AreEqual(OnePage().RenderToImage(options), OnePage().RenderToImage(options));
    }

    [TestMethod]
    public void OpenXpsPage_RendersLikeTheSamePageInXps()
    {
        XpsPackage Build(XpsFormat format) => Package(t => t.Children.Add(Rect(10, 10, 30, 20, Red)), 100, 50, format);
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 300 };

        CollectionAssert.AreEqual(Build(XpsFormat.Xps).RenderToImage(options), Build(XpsFormat.OpenXps).RenderToImage(options));
    }

    [TestMethod]
    public void PackageThatWasSavedAndLoaded_RendersLikeTheOriginal()
    {
        var original = OnePage();
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 300 };

        CollectionAssert.AreEqual(original.RenderToImage(options), SavedAndReloaded(original).RenderToImage(options));
    }

    // ---- sizes and options -----------------------------------------------------------------------------------------

    [TestMethod]
    public void WidthAndHeight_FitThePageInsideTheBox()
    {
        var bytes = OnePage().RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 300, Height = 100 });

        using var bitmap = new Bitmap(new MemoryStream(bytes));
        Assert.AreEqual((200, 100), (bitmap.Width, bitmap.Height), "the page is 2:1; the box limits the height");
    }

    [DataTestMethod]
    [DataRow(-1, 0, 96, 1, "Width")]
    [DataRow(100, -1, 96, 1, "Height")]
    [DataRow(0, 0, 0, 1, "Dpi")]
    [DataRow(0, 0, -5, 1, "Dpi")]
    [DataRow(100, 0, 96, 0, "MaxPixels")]
    public void Options_OutsideTheirRange_AreRefusedByName(int width, int height, int dpi, long maxPixels, string name)
    {
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = width, Height = height, Dpi = dpi, MaxPixels = maxPixels };

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => OnePage().RenderToImage(options));

        Assert.AreEqual(name, exception.ParamName);
    }

    [TestMethod]
    public void Options_WithAnUndefinedFormatOrBox_AreRefused()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => OnePage().RenderToImage(new XpsImageSaveOptions((XpsImageSaveFormat)99)));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => OnePage().RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { PageBox = (XpsPageBox)9 }));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => OnePage().RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { PageIndex = -1 }));
    }

    [TestMethod]
    public void ImageLargerThanMaxPixels_IsRefused_AndSoIsADefaultThatIsTooLarge()
    {
        var package = Package(t => { }, 100, 50);

        Assert.ThrowsException<ArgumentException>(() => package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 20000, MaxPixels = 1000 }));
        Assert.ThrowsException<ArgumentException>(() => package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 40000 }), "40,000 x 20,000 is 800 megapixels, more than the default limit");
        Assert.AreEqual(XpsImageSaveOptions.DefaultMaxPixels, new XpsImageSaveOptions(XpsImageSaveFormat.Png).MaxPixels);
    }

    [TestMethod]
    public void NullArguments_AreRefused()
    {
        var package = OnePage();
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png);

        Assert.ThrowsException<ArgumentNullException>(() => new XpsRenderer(null!));
        Assert.ThrowsException<ArgumentNullException>(() => ((XpsPackage)null!).RenderToImage(options));
        Assert.ThrowsException<ArgumentNullException>(() => package.RenderToImage(null!));
        Assert.ThrowsException<ArgumentNullException>(() => package.Save((Stream)null!, options));
        Assert.ThrowsException<ArgumentNullException>(() => package.Save(new MemoryStream(), (XpsImageSaveOptions)null!));
        Assert.ThrowsException<ArgumentNullException>(() => package.Save((string)null!, options));
        using var renderer = new XpsRenderer(package);
        Assert.ThrowsException<ArgumentNullException>(() => renderer.SaveImage((Stream)null!, options));
        Assert.ThrowsException<ArgumentNullException>(() => renderer.SaveImage((string)null!, options));
        Assert.ThrowsException<ArgumentNullException>(() => renderer.Render(null!, 0, new RectangleF(0, 0, 10, 10)));
    }

    // ---- pages -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Renderer_CountsAndSizesThePagesOfAllDocuments()
    {
        var package = ThreePages();
        var second = new XpsFixedDocument();
        second.Pages.Add(new XpsFixedPage { Width = 300, Height = 400 });
        package.Documents.Add(second);

        using var renderer = new XpsRenderer(package);

        Assert.AreEqual(4, renderer.PageCount);
        Assert.AreEqual(new XpsSize(50, 100), renderer.GetPageSize(1));
        Assert.AreEqual(new XpsSize(300, 400), renderer.GetPageSize(3));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => renderer.GetPageSize(4));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => renderer.GetPageSize(-1));
        using var fourth = Rendered.Page(package, 30, 3);
        Assert.AreEqual((30, 40), (fourth.Width, fourth.Height), "a page without content is white at the size of the page");
        Assert.AreEqual(0, fourth.InkCount());
    }

    [TestMethod]
    public void PageIndex_PicksThePage()
    {
        var package = ThreePages();

        using var first = Rendered.Page(package, 20, 0);
        using var second = Rendered.Page(package, 20, 1);
        using var third = Rendered.Page(package, 20, 2);

        Assert.IsTrue(first.Is(10, 5, 255, 0, 0));
        Assert.IsTrue(second.Is(10, 20, 0, 255, 0));
        Assert.IsTrue(third.Is(10, 10, 0, 0, 255));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { PageIndex = 3 }));
    }

    [TestMethod]
    public void PackageWithoutPages_CannotBeRendered()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => new XpsPackage().RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png)));
        Assert.ThrowsException<InvalidOperationException>(() => new XpsPackage().Save(new MemoryStream(), new XpsImageSaveOptions(XpsImageSaveFormat.Png)));
    }

    [TestMethod]
    public void PageWithoutAUsableSize_CannotBeRendered()
    {
        var package = Package(t => { });
        package.Documents[0].Pages[0].Width = 0;

        Assert.ThrowsException<InvalidOperationException>(() => package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png)));
    }

    [TestMethod]
    public void ChangesToThePackage_ShowInTheNextRendering()
    {
        var package = OnePage();
        using var renderer = new XpsRenderer(package);
        var before = renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 100 });

        var tree = Tree(100, 50);
        tree.Children.Add(Rect(60, 10, 30, 20, Solid(0, 0, 255)));
        package.Documents[0].Pages[0].RawXml = new Serialization.GraphicsWriter.XpsGraphicsWriter().WriteFixedPage(tree);

        var after = renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 100 });
        using var bitmap = new Bitmap(new MemoryStream(after));
        Assert.IsFalse(before.SequenceEqual(after));
        Assert.IsTrue(bitmap.GetPixel(70, 20).B > 200 && bitmap.GetPixel(20, 20).R > 240 && bitmap.GetPixel(20, 20).G > 240);
    }

    // ---- saving ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void SaveToStream_WritesOneImage_AndLeavesTheStreamOpen()
    {
        using var stream = new MemoryStream();

        ThreePages().Save(stream, new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 50, PageIndex = 1 });

        Assert.IsTrue(stream.CanWrite);
        using var bitmap = new Bitmap(new MemoryStream(stream.ToArray()));
        Assert.AreEqual((50, 100), (bitmap.Width, bitmap.Height), "the second page, 1:2");
    }

    [TestMethod]
    public void SaveToStream_OfSeveralPages_IsNotSupported()
    {
        var package = ThreePages();

        Assert.ThrowsException<NotSupportedException>(() => package.Save(new MemoryStream(), new XpsImageSaveOptions(XpsImageSaveFormat.Png) { PageCount = 2 }));
        Assert.ThrowsException<NotSupportedException>(() => package.Save(new MemoryStream(), new XpsImageSaveOptions(XpsImageSaveFormat.Png) { PageCount = 0 }), "0 is all the remaining pages: three");
        package.Save(new MemoryStream(), new XpsImageSaveOptions(XpsImageSaveFormat.Png) { PageCount = 0, PageIndex = 2 });
    }

    [TestMethod]
    public void SaveToPath_OfOnePage_WritesThatFile()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "page.png");

            ThreePages().Save(path, new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 40, PageIndex = 2 });

            using var bitmap = new Bitmap(path);
            Assert.AreEqual((40, 40), (bitmap.Width, bitmap.Height));
            Assert.AreEqual(1, Directory.GetFiles(folder).Length);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void SaveToPath_OfSeveralPages_WritesOneNumberedFileEach()
    {
        var folder = NewFolder();
        try
        {
            ThreePages().Save(Path.Combine(folder, "doc.png"), new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 20, PageCount = 0 });
            ThreePages().Save(Path.Combine(folder, "tail"), new XpsImageSaveOptions(XpsImageSaveFormat.Jpeg) { Width = 20, PageIndex = 1, PageCount = 5 });

            CollectionAssert.AreEquivalent(
                new[] { "doc_p1.png", "doc_p2.png", "doc_p3.png", "tail_p2.jpg", "tail_p3.jpg" },
                Directory.GetFiles(folder).Select(Path.GetFileName).ToArray());
            using var second = new Bitmap(Path.Combine(folder, "doc_p2.png"));
            Assert.AreEqual((20, 40), (second.Width, second.Height));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void SaveToPath_WithBadOptions_LeavesNoFileBehind()
    {
        var folder = NewFolder();
        try
        {
            var path = Path.Combine(folder, "page.png");

            Assert.ThrowsException<ArgumentOutOfRangeException>(() => ThreePages().Save(path, new XpsImageSaveOptions(XpsImageSaveFormat.Png) { PageIndex = 7 }));
            Assert.ThrowsException<ArgumentException>(() => ThreePages().Save(path, new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 60000 }));

            Assert.AreEqual(0, Directory.GetFiles(folder).Length);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // ---- async and threads -----------------------------------------------------------------------------------------

    [TestMethod]
    public async Task Async_GivesTheSameBytesAsSync()
    {
        var package = ThreePages();
        using var renderer = new XpsRenderer(package);
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 80, PageIndex = 1 };

        var asynchronous = await renderer.RenderToImageAsync(options);
        using var stream = new MemoryStream();
        await renderer.SaveImageAsync(stream, options);

        CollectionAssert.AreEqual(renderer.RenderToImage(options), asynchronous);
        CollectionAssert.AreEqual(asynchronous, stream.ToArray());
    }

    [TestMethod]
    public async Task Async_WithACancelledToken_ThrowsBeforeRendering()
    {
        using var renderer = new XpsRenderer(OnePage());
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png);

        await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => renderer.RenderToImageAsync(options, cancelled.Token));
        await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => renderer.SaveImageAsync(new MemoryStream(), options, cancelled.Token));
    }

    [TestMethod]
    public void Rendering_ObservesTheCancellationTokenBetweenElements()
    {
        using var renderer = new XpsRenderer(Package(t =>
        {
            for (var i = 0; i < 20; i++)
            {
                t.Children.Add(Rect(i * 4, 0, 3, 50, Red));
            }
        }));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.ThrowsException<OperationCanceledException>(() => renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png), cancelled.Token));
    }

    [TestMethod]
    public void Renderer_CanBeUsedFromSeveralThreadsAtOnce()
    {
        var package = ThreePages();
        using var renderer = new XpsRenderer(package);
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 120, PageIndex = 0 };
        var expected = renderer.RenderToImage(options);

        var results = Enumerable.Range(0, 8).Select(_ => Task.Run(() => renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 120, PageIndex = 0 }))).ToArray();
        Task.WaitAll(results);

        foreach (var result in results)
        {
            CollectionAssert.AreEqual(expected, result.Result);
        }
    }

    [TestMethod]
    public void DisposedRenderer_IsRefused()
    {
        var renderer = new XpsRenderer(OnePage());
        renderer.Dispose();

        Assert.ThrowsException<ObjectDisposedException>(() => renderer.PageCount);
        Assert.ThrowsException<ObjectDisposedException>(() => renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png)));
        renderer.Dispose(); // a second time is fine
    }

    // ---- page boxes ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ContentBox_SelectsTheRegionAndSizesTheImageByIt()
    {
        var package = PackageFromXml(PageXml(
            "<Path Data=\"M 10,10 L 60,10 L 60,40 L 10,40 Z\" Fill=\"#FFFF0000\"/>"
            + "<Path Data=\"M 0,0 L 5,0 L 5,5 L 0,5 Z\" Fill=\"#FF0000FF\"/>",
            attributes: "ContentBox=\"10,10,50,30\""));

        using var content = Rendered.Page(package, 100, 0, o => o.PageBox = XpsPageBox.Content);
        using var whole = Rendered.Page(package, 100);

        Assert.AreEqual((100, 60), (content.Width, content.Height), "the box is 50 x 30");
        Assert.AreEqual(100 * 60, content.InkCount(), "the red rectangle fills the box, and the blue square outside it is not there");
        Assert.AreEqual((100, 50), (whole.Width, whole.Height));
        Assert.AreEqual(0, content.Diagnostics.Count);
    }

    [TestMethod]
    public void PageBoxThatTheDocumentDoesNotHave_RendersTheWholePage_AndSaysSo()
    {
        using var r = Rendered.Page(OnePage(), 100, 0, o => o.PageBox = XpsPageBox.Bleed);

        Assert.AreEqual((100, 50), (r.Width, r.Height));
        Assert.AreEqual(1, r.Diagnostics.Items.Count(d => d.Code == XpsRenderDiagnosticCodes.BoxNotDefined));
    }

    // ---- diagnostics of the page ----------------------------------------------------------------------------------

    [TestMethod]
    public void MarkupProblems_AreReported_AndTheRestOfThePageIsDrawn()
    {
        // a path with a resource reference that does not exist, and a good one
        var package = PackageFromXml(PageXml(
            "<Path Data=\"M 0,0 L 10,0 L 10,10 L 0,10 Z\" Fill=\"{StaticResource missing}\"/>"
            + "<Path Data=\"M 20,0 L 40,0 L 40,20 L 20,20 Z\" Fill=\"#FF000000\"/>"));

        using var r = Rendered.Page(package, 100);

        Assert.IsTrue(r.Diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.PageIssue), string.Join("; ", r.Diagnostics.Items));
        Assert.IsTrue(r.Is(30, 10, 0, 0, 0));
    }

    [TestMethod]
    public void PageThatIsNotXml_RendersWhite_AndSaysSo()
    {
        var package = PackageFromXml("<FixedPage");

        using var r = Rendered.Page(package, 100);

        Assert.AreEqual((100, 50), (r.Width, r.Height));
        Assert.AreEqual(0, r.InkCount());
        Assert.IsTrue(r.Diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.PageIssue));
    }

    [TestMethod]
    public void Diagnostics_AreSharedAcrossPagesAndCanBeCleared()
    {
        var package = Package(XpsFormat.Xps, TreeWithGlyphs(), TreeWithGlyphs());
        var diagnostics = new XpsRenderDiagnostics();

        foreach (var index in new[] { 0, 1, 1 })
        {
            package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 20, PageIndex = index, Diagnostics = diagnostics });
        }

        Assert.AreEqual(2, diagnostics.Count, "one entry per page and kind");
        CollectionAssert.AreEqual(new[] { 0, 1 }, diagnostics.Items.Select(d => d.PageIndex).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, diagnostics.Items.Select(d => d.Count).ToArray());
        StringAssert.Contains(diagnostics.Items[0].ToString(), "FontUnavailable");
        diagnostics.Clear();
        Assert.AreEqual(0, diagnostics.Count);

        static XpsFixedPageVisualTree TreeWithGlyphs()
        {
            var tree = Tree();
            // the font is not in the package: that is reported once per page and kind
            tree.Children.Add(new XpsGlyphsNode { FontUri = "/f.odttf", FontRenderingEmSize = 10, OriginX = 5, OriginY = 20, UnicodeString = "A", Fill = Solid(0, 0, 0) });
            return tree;
        }
    }

    // ---- drawing into a surface of the caller's -------------------------------------------------------------------

    [TestMethod]
    public void Render_PlacesThePageInTheDestinationRectangle()
    {
        var package = Package(t => t.Children.Add(Rect(0, 0, 100, 50, Red)), 100, 50);
        using var renderer = new XpsRenderer(package);
        using var target = new Bitmap(200, 100);
        using (var graphics = DRIT.Drawing.Graphics.FromImage(target))
        {
            graphics.Clear(Color.White);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            renderer.Render(graphics, 0, new RectangleF(20, 10, 100, 50));
        }

        Assert.IsTrue(target.GetPixel(20, 10).R == 255 && target.GetPixel(20, 10).G == 0, "first pixel of the destination");
        Assert.IsTrue(target.GetPixel(119, 59).G == 0, "last pixel of the destination");
        Assert.IsTrue(target.GetPixel(19, 10).G == 255 && target.GetPixel(120, 30).G == 255 && target.GetPixel(60, 9).G == 255 && target.GetPixel(60, 60).G == 255, "nothing outside");
    }

    [TestMethod]
    public void Render_StretchesThePageToTheRectangle_AndKeepsTheStateOfTheTarget()
    {
        var package = Package(t => t.Children.Add(Rect(0, 0, 100, 50, Red)), 100, 50);
        using var renderer = new XpsRenderer(package);
        using var target = new Bitmap(200, 100);
        using var graphics = DRIT.Drawing.Graphics.FromImage(target);
        graphics.Clear(Color.White);
        graphics.ScaleTransform(2, 2); // the caller's own coordinates: the destination is in them
        graphics.SetClip(new RectangleF(0, 0, 45, 30), CombineMode.Intersect); // the clip is in the same coordinates (as in GDI+): 90 x 60 pixels
        var transformBefore = graphics.Transform.Elements;
        var clipBefore = graphics.ClipBounds;

        renderer.Render(graphics, 0, new RectangleF(10, 5, 40, 40)); // 80 x 80 pixels, the page is stretched from 2:1 to 1:1

        CollectionAssert.AreEqual(transformBefore, graphics.Transform.Elements);
        Assert.AreEqual(clipBefore, graphics.ClipBounds);
        Assert.IsTrue(target.GetPixel(20, 10).G == 0 && target.GetPixel(89, 59).G == 0, "inside, in device pixels (the destination is x 20 to 99, y 10 to 89)");
        Assert.IsTrue(target.GetPixel(19, 10).G == 255 && target.GetPixel(20, 9).G == 255, "outside");
        Assert.IsTrue(target.GetPixel(90, 30).G == 255 && target.GetPixel(60, 60).G == 255, "beyond the clip of the caller nothing is drawn, though the destination goes on");
    }

    [TestMethod]
    public void Render_IntoARotatedTarget_RotatesThePage()
    {
        var package = Package(t => t.Children.Add(Rect(0, 0, 100, 50, Red)), 100, 50);
        using var renderer = new XpsRenderer(package);
        using var target = new Bitmap(100, 100);
        using var graphics = DRIT.Drawing.Graphics.FromImage(target);
        graphics.Clear(Color.White);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var turn = new Matrix(0, 1, -1, 0, 80, 10)) // a quarter turn, then moved: the 50 x 25 destination becomes 25 wide and 50 high
        {
            graphics.MultiplyTransform(turn);
        }

        renderer.Render(graphics, 0, new RectangleF(0, 0, 50, 25));

        Assert.IsTrue(target.GetPixel(70, 30).G == 0, "inside the turned rectangle (x 55..80, y 10..60)");
        Assert.IsTrue(target.GetPixel(50, 30).G == 255 && target.GetPixel(70, 70).G == 255, "outside it");
    }

    [TestMethod]
    public void Render_WithAnUnusableDestination_IsRefused()
    {
        using var renderer = new XpsRenderer(OnePage());
        using var target = new Bitmap(10, 10);
        using var graphics = DRIT.Drawing.Graphics.FromImage(target);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => renderer.Render(graphics, 0, new RectangleF(0, 0, 0, 10)));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => renderer.Render(graphics, 0, new RectangleF(0, 0, 10, -1)));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => renderer.Render(graphics, 5, new RectangleF(0, 0, 10, 10)));
    }
}
