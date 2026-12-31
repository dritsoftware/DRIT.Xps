using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Drawing.Vector;
using DRIT.Drawing.Vector.Commands;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Rendering.Conversion;
using static DRIT.Xps.Rendering.UnitTests.ImagePages;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>How the images of a vector scene (drawn into a box or a parallelogram, cut, adjusted, or as the tile of a texture brush) become image brushes and resource parts of an XPS page.</summary>
[TestClass]
public sealed class ImageToXpsTests
{
    private static Bitmap Four()
    {
        var bitmap = new Bitmap(2, 2);
        bitmap.SetPixel(0, 0, Red);
        bitmap.SetPixel(1, 0, Green);
        bitmap.SetPixel(0, 1, Blue);
        bitmap.SetPixel(1, 1, Yellow);
        return bitmap;
    }

    private static VectorScene Scene(int width, int height, params DrawingCommand[] commands)
    {
        var scene = new VectorScene { Width = width, Height = height };
        scene.Commands.AddRange(commands);
        return scene;
    }

    private static DrawImageCommand Draw(Image image, float x, float y, float width, float height, ImageAttributes? attributes = null, RectangleF? source = null) =>
        new(image, new RectangleF(x, y, width, height), source ?? new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel, attributes);

    private static XpsPackage Convert(VectorScene scene, out SceneImages images, out ConversionLog log, XpsFormat format = XpsFormat.Xps)
    {
        log = new ConversionLog();
        var resources = new SceneResources();
        images = resources.Images;
        var tree = XpsSceneWriter.Write(scene, scene.Width, scene.Height, log, resources);
        var package = Package(format, tree);
        var page = package.Documents[0].Pages[0];
        foreach (var part in resources.Parts())
        {
            AddResource(package, page, part.PartName, part.ContentType, part.Data);
        }

        return package;
    }

    [TestMethod]
    public void Image_IsARectangleFilledWithAnImageBrushOfAPngPart()
    {
        using var image = Four();
        var package = Convert(Scene(100, 50, Draw(image, 10, 10, 40, 30)), out var images, out var log);

        Assert.AreEqual(0, log.ToList().Count);
        var part = images.Parts.Single();
        Assert.AreEqual("image/png", part.ContentType);
        using var decoded = new Bitmap(new MemoryStream(part.Data));
        Assert.AreEqual(2, decoded.Width);
        Assert.AreEqual(Red.ToArgb(), decoded.GetPixel(0, 0).ToArgb());
        Assert.AreEqual(1, package.Documents[0].Pages[0].Relationships.Count);
    }

    [TestMethod]
    public void RenderedImage_ShowsTheColoursWhereTheImageHasThem()
    {
        using var image = Four();
        var package = Convert(Scene(100, 50, Draw(image, 10, 10, 40, 40)), out _, out _);

        using var page = Rendered.Page(package, 100);

        Assert.IsTrue(page.IsWhite(5, 25), "left of the image");
        Assert.IsTrue(page.IsWhite(60, 25), "right of the image");
        Assert.IsTrue(page.Is(12, 12, 255, 0, 0, 90), "upper left is red");
        Assert.IsTrue(page.Is(47, 12, 0, 160, 0, 90), "upper right is green");
        Assert.IsTrue(page.Is(12, 47, 0, 0, 255, 90), "lower left is blue");
        Assert.IsTrue(page.Is(47, 47, 255, 255, 0, 90), "lower right is yellow");
    }

    [TestMethod]
    public void Source_ShowsOnlyThePartOfTheImageThatItNames()
    {
        using var image = Four();
        var package = Convert(Scene(100, 50, Draw(image, 10, 10, 40, 40, source: new RectangleF(1, 0, 1, 2))), out _, out _);

        using var page = Rendered.Page(package, 100);

        Assert.IsTrue(page.Is(30, 14, 0, 160, 0, 40), "green at the top");
        Assert.IsTrue(page.Is(30, 46, 255, 255, 0, 40), "yellow below");
        Assert.IsTrue(page.IsWhite(55, 30));
    }

    [TestMethod]
    public void Source_InPoints_IsCutAtThePixelsOfTheImageResolution()
    {
        using var image = Four();
        image.SetResolution(72, 72);
        // one point is one pixel at 72 dpi: the right column of the image
        var command = new DrawImageCommand(image, new RectangleF(10, 10, 40, 40), new RectangleF(1, 0, 1, 2), GraphicsUnit.Point, null);

        var package = Convert(Scene(100, 50, command), out _, out _);
        using var page = Rendered.Page(package, 100);

        Assert.IsTrue(page.Is(30, 14, 0, 160, 0, 40));
        Assert.IsTrue(page.Is(30, 46, 255, 255, 0, 40));
    }

    [TestMethod]
    public void Source_OutsideTheImage_IsCutAndTheDestinationShrinksWithIt()
    {
        using var image = Four();
        // the source reaches one pixel beyond the right edge: half of the destination is not drawn
        var package = Convert(Scene(100, 50, Draw(image, 10, 10, 40, 40, source: new RectangleF(1, 0, 2, 2))), out _, out var log);

        using var page = Rendered.Page(package, 100);

        Assert.AreEqual(0, log.ToList().Count);
        Assert.IsTrue(page.Is(25, 14, 0, 160, 0, 40));
        Assert.IsTrue(page.IsWhite(40, 30), "where the source has no pixels");
    }

    [TestMethod]
    public void AffineImage_IsMirroredAndShearedByThePointsOfTheParallelogram()
    {
        using var image = Four();
        // upper left of the image at (50, 10), upper right at (10, 10), lower left at (50, 50): mirrored horizontally
        var command = new DrawImageAffineCommand(image, new[] { new PointF(50, 10), new PointF(10, 10), new PointF(50, 50) }, new RectangleF(0, 0, 2, 2), GraphicsUnit.Pixel, null);

        var package = Convert(Scene(100, 50, command), out _, out _);
        using var page = Rendered.Page(package, 100);

        Assert.IsTrue(page.Is(47, 14, 255, 0, 0, 90), "red is at the right");
        Assert.IsTrue(page.Is(12, 14, 0, 160, 0, 90), "green is at the left");
        Assert.IsTrue(page.Is(47, 46, 0, 0, 255, 90), "blue below red");
    }

    [TestMethod]
    public void Image_UnderAWorldTransformation_IsMovedWithIt()
    {
        using var image = Four();
        var package = Convert(Scene(100, 50, new SetTransformCommand(new Matrix(1, 0, 0, 1, 50, 0)), Draw(image, 0, 10, 40, 30)), out _, out _);

        using var page = Rendered.Page(package, 100);

        Assert.IsTrue(page.IsWhite(20, 25), "where it is without the transformation");
        Assert.IsTrue(page.Is(57, 14, 255, 0, 0, 90));
    }

    [TestMethod]
    public void Image_IsClippedByTheClipOfTheScene()
    {
        using var image = Four();
        using var region = new Region(new RectangleF(0, 0, 30, 50));
        var package = Convert(Scene(100, 50, new SetClipCommand(region, CombineMode.Replace), Draw(image, 10, 10, 40, 40)), out _, out _);

        using var page = Rendered.Page(package, 100);

        Assert.IsTrue(page.Is(12, 14, 255, 0, 0, 90));
        Assert.IsTrue(page.IsWhite(45, 14), "right of the clip");
    }

    [TestMethod]
    public void SameImageDrawnAgain_IsOnePart_AndOtherPixelsAreAnotherPart()
    {
        using var image = Four();
        using var other = new Bitmap(2, 2);
        Convert(Scene(100, 50, Draw(image, 0, 0, 10, 10), Draw(image, 20, 0, 10, 10), Draw(other, 40, 0, 10, 10)), out var images, out _);

        Assert.AreEqual(2, images.Parts.Count);
        Assert.AreEqual(2, images.Parts.Select(p => p.PartName).Distinct().Count());
    }

    [TestMethod]
    public void TwoImagesWithTheSamePixels_AreOnePart()
    {
        using var first = Four();
        using var second = Four();
        Convert(Scene(100, 50, Draw(first, 0, 0, 10, 10), Draw(second, 20, 0, 10, 10)), out var images, out _);

        Assert.AreEqual(1, images.Parts.Count);
    }

    [TestMethod]
    public void ColourMatrix_IsBakedIntoThePixelsOfThePart()
    {
        using var image = Four();
        using var attributes = new ImageAttributes();
        // red to blue and blue to red
        attributes.SetColorMatrix(new ColorMatrix(new[]
        {
            new float[] { 0, 0, 1, 0, 0 },
            new float[] { 0, 1, 0, 0, 0 },
            new float[] { 1, 0, 0, 0, 0 },
            new float[] { 0, 0, 0, 1, 0 },
            new float[] { 0, 0, 0, 0, 1 },
        }));

        Convert(Scene(100, 50, Draw(image, 0, 0, 10, 10, attributes)), out var images, out _);

        using var decoded = new Bitmap(new MemoryStream(images.Parts.Single().Data));
        Assert.AreEqual(Blue.ToArgb(), decoded.GetPixel(0, 0).ToArgb());
        Assert.AreEqual(Red.ToArgb(), decoded.GetPixel(0, 1).ToArgb());
    }

    [TestMethod]
    public void ColourKey_MakesThePixelsTransparent()
    {
        using var image = Four();
        using var attributes = new ImageAttributes();
        attributes.SetColorKey(Red, Red);

        var package = Convert(Scene(100, 50, Draw(image, 10, 10, 40, 40, attributes)), out _, out _);
        using var page = Rendered.Page(package, 100);

        Assert.IsTrue(page.IsWhite(11, 11), "the key colour is not drawn");
        Assert.IsTrue(page.Is(47, 47, 255, 255, 0, 90));
    }

    [TestMethod]
    public void Part_HasNoResolution_SoThatAReaderTakesTheUnitsOfXps()
    {
        using var image = Four();
        image.SetResolution(300, 300);
        Convert(Scene(100, 50, Draw(image, 0, 0, 10, 10)), out var images, out _);

        Assert.IsFalse(System.Text.Encoding.Latin1.GetString(images.Parts.Single().Data).Contains("pHYs"));
    }

    [TestMethod]
    public void ImageWithAResolution_IsDrawnOverTheBoxOfItsDestinationAndNotOfItsSize()
    {
        using var image = Four();
        image.SetResolution(300, 300);
        var package = Convert(Scene(100, 50, Draw(image, 10, 10, 40, 40)), out _, out _);

        using var page = Rendered.Page(package, 100);

        Assert.IsTrue(page.Is(12, 12, 255, 0, 0, 90));
        Assert.IsTrue(page.Is(47, 47, 255, 255, 0, 90));
    }

    [TestMethod]
    public void TextureBrush_RepeatsTheImageAsItsWrapModeSays()
    {
        using var image = Four();
        using var brush = new TextureBrush(image, WrapMode.Tile);
        var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(0, 0, 8, 8));

        var package = Convert(Scene(8, 8, new FillPathCommand(brush, path, FillMode.Winding)), out var images, out var log);
        using var page = Rendered.Page(package, 8);

        Assert.AreEqual(1, images.Parts.Count);
        Assert.AreEqual(0, log.ToList().Count);
        Assert.IsTrue(page.Is(0, 0, 255, 0, 0, 5), "first tile, red");
        Assert.IsTrue(page.Is(1, 0, 0, 160, 0, 5), "first tile, green");
        Assert.IsTrue(page.Is(2, 0, 255, 0, 0, 5), "second tile, red again");
        Assert.IsTrue(page.Is(7, 7, 255, 255, 0, 5), "last tile, yellow");
    }

    [TestMethod]
    public void TextureBrush_FlippedTilesMirrorEveryOtherTile()
    {
        using var image = Four();
        using var brush = new TextureBrush(image, WrapMode.TileFlipX);
        var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(0, 0, 4, 2));

        var package = Convert(Scene(4, 2, new FillPathCommand(brush, path, FillMode.Winding)), out _, out _);
        using var page = Rendered.Page(package, 4);

        Assert.IsTrue(page.Is(0, 0, 255, 0, 0, 5));
        Assert.IsTrue(page.Is(2, 0, 0, 160, 0, 5), "the second tile is mirrored, so green comes first");
    }

    [TestMethod]
    public void TextureBrush_TransformMovesAndScalesTheTiles()
    {
        using var image = Four();
        using var brush = new TextureBrush(image, WrapMode.Tile);
        brush.ScaleTransform(4, 4);
        var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(0, 0, 16, 16));

        var package = Convert(Scene(16, 16, new FillPathCommand(brush, path, FillMode.Winding)), out _, out _);
        using var page = Rendered.Page(package, 16);

        Assert.IsTrue(page.Is(2, 2, 255, 0, 0, 90), "a pixel of the image is four units wide");
        Assert.IsTrue(page.Is(6, 2, 0, 160, 0, 90));
        Assert.IsTrue(page.Is(10, 2, 255, 0, 0, 90), "the tile repeats after eight units");
    }

    [TestMethod]
    public void ImagePart_IsAResourceOfThePage_InBothFormats()
    {
        using var image = Four();
        foreach (var format in new[] { XpsFormat.Xps, XpsFormat.OpenXps })
        {
            var package = Convert(Scene(100, 50, Draw(image, 0, 0, 10, 10)), out var images, out _, format);
            var reloaded = SavedAndReloaded(package);

            Assert.AreEqual(images.Parts.Single().PartName, reloaded.Documents[0].Pages[0].Relationships.Single().TargetUri, format.ToString());
        }
    }

    [TestMethod]
    public void ImageTooLarge_IsNotWritten_AndTheLogSaysSo()
    {
        using var image = new Bitmap(1, 1);
        var scene = Scene(100, 50, Draw(image, 0, 0, 10, 10));
        // an image of more than 64 million pixels is not decoded by the renderer, so it is not written either
        using var large = new Bitmap(9000, 8000, PixelFormat.Format1bppIndexed);

        Convert(Scene(100, 50, Draw(large, 0, 0, 10, 10)), out var images, out var log);

        Assert.AreEqual(0, images.Parts.Count);
        Assert.IsTrue(log.ToList().Any(d => d.Code == XpsConversionDiagnosticCodes.ImageNotWritten));
    }

    [TestMethod]
    public void MetafileWithAPicture_IsImportedWithItsPixels_AndTheFileHasNoProblem()
    {
        var wmf = new TinyWmf()
            .WindowOrg(0, 0).WindowExt(100, 50)
            .StretchDib(10, 10, 40, 40, 2, 2, (x, y) => (x, y) switch { (0, 0) => (255, 0, 0), (1, 0) => (0, 160, 0), (0, 1) => (0, 0, 255), _ => (255, 255, 0) })
            .ToBytes(100, 50);

        var result = XpsMetafileImporter.Import(wmf);

        Assert.AreEqual(0, result.Diagnostics.Count, string.Join(", ", result.Diagnostics.Select(d => d.Code)));
        using var page = Rendered.Page(result.Package, 100);
        Assert.IsTrue(page.Is(12, 12, 255, 0, 0, 90));
        Assert.IsTrue(page.Is(47, 47, 255, 255, 0, 90));
        Assert.IsTrue(page.IsWhite(60, 25));
    }
}
