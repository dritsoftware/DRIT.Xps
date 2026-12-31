using System.Diagnostics;
using System.Text;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model;
using static DRIT.Xps.Rendering.UnitTests.ImagePages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// Image brushes: the 2 x 2 test image (red and green above, blue and yellow below) drawn through every combination of viewbox, viewport, tile mode, transform
/// and opacity, checked on exact pixels. With the image enlarged, the pixels in the outer quarter of each edge are the pure colour of the nearest pixel of the image
/// (the interpolation only blends between the centres of the image's pixels), so the corners of a tile can be tested without knowing the interpolation.
/// </summary>
[TestClass]
public sealed class ImageBrushTests
{
    private static void AssertColour(Rendered r, int x, int y, Color expected, int tolerance = 12)
    {
        var (cr, cg, cb) = Rgb(r, x, y);
        Assert.IsTrue(
            Math.Abs(cr - expected.R) <= tolerance && Math.Abs(cg - expected.G) <= tolerance && Math.Abs(cb - expected.B) <= tolerance,
            "pixel " + x + "," + y + " is " + cr + "," + cg + "," + cb + ", expected " + expected.R + "," + expected.G + "," + expected.B);
    }

    private static void AssertWhite(Rendered r, int x, int y) => Assert.IsTrue(r.IsWhite(x, y, 6), "pixel " + x + "," + y + " is " + Rgb(r, x, y));

    private static bool HasCode(Rendered r, string code) => r.Diagnostics.Items.Any(d => d.Code == code);

    // ---- viewbox and viewport ---------------------------------------------------------------

    [TestMethod]
    public void WholeImage_FillsTheViewport_AndTheCornersHaveTheColoursOfTheCorners()
    {
        using var r = Render(Filled(RectData(10, 10, 40, 20), Brush("0,0,2,2", "10,10,40,20")));

        AssertColour(r, 11, 11, Red);
        AssertColour(r, 48, 11, Green);
        AssertColour(r, 11, 28, Blue);
        AssertColour(r, 48, 28, Yellow);
        Assert.AreEqual(0, r.Diagnostics.Count);
    }

    [TestMethod]
    public void TheImage_IsDrawnExactlyInsideTheViewport_NothingOutsideInTileModeNone()
    {
        using var r = Render(Filled(RectData(0, 0, 100, 50), Brush("0,0,2,2", "10,10,40,20")));

        Assert.AreEqual((10, 10, 49, 29), r.InkBounds());
        AssertColour(r, 10, 10, Red);
        AssertColour(r, 49, 29, Yellow);
        AssertWhite(r, 9, 10);
        AssertWhite(r, 50, 29);
    }

    [TestMethod]
    public void TheShape_ClipsTheBrush_ToItsOwnOutline()
    {
        // a triangle over the whole tile: the corner of the tile outside the triangle stays blank
        using var r = Render(Filled("M 10,10 L 50,10 L 10,30 Z", Brush("0,0,2,2", "10,10,40,20")));

        AssertColour(r, 12, 12, Red);
        AssertWhite(r, 48, 28);
        AssertWhite(r, 45, 25);
    }

    [TestMethod]
    public void ViewboxCrop_ShowsOnlyThatPartOfTheImage()
    {
        // the right column of the image: green above, yellow below
        using var r = Render(Filled(RectData(10, 10, 40, 20), Brush("1,0,1,2", "10,10,40,20")));

        AssertColour(r, 40, 12, Green);
        AssertColour(r, 48, 12, Green);
        AssertColour(r, 40, 28, Yellow);
        AssertColour(r, 48, 28, Yellow);
        // the crop is not a barrier for the interpolation: the pixels at its left edge take some of the red of the column beside it, as in WPF and MuPDF
        var (cr, cg, _) = Rgb(r, 12, 12);
        Assert.IsTrue(cr is > 60 and < 160 && cg is > 80 and < 130, cr + "," + cg);
    }

    [TestMethod]
    public void ViewboxLargerThanTheImage_LeavesTheSurroundingTransparent()
    {
        using var r = Render(Filled(RectData(0, 0, 40, 40), Brush("-1,-1,4,4", "0,0,40,40")) + "", 100, 50);

        AssertWhite(r, 5, 5);
        AssertWhite(r, 35, 35);
        AssertColour(r, 12, 12, Red);
        AssertColour(r, 28, 12, Green);
        AssertColour(r, 12, 28, Blue);
        AssertColour(r, 28, 28, Yellow);
        Assert.AreEqual((10, 10, 29, 29), r.InkBounds());
    }

    [TestMethod]
    public void TheResolutionOfTheImage_ScalesTheViewbox()
    {
        // 192 dpi: the 2 x 2 pixels are 1 x 1 units of 1/96 inch
        var image = ("/Resources/Images/test.png", WithPngDpi(FourColours(), 192), "image/png");

        using var whole = Render(Filled(RectData(0, 0, 40, 40), Brush("0,0,1,1", "0,0,40,40")), 100, 50, image);
        using var larger = Render(Filled(RectData(0, 0, 40, 40), Brush("0,0,2,2", "0,0,40,40")), 100, 50, image);

        AssertColour(whole, 5, 5, Red);
        AssertColour(whole, 35, 5, Green);
        AssertColour(whole, 35, 35, Yellow);
        // the viewbox of 2 units is twice the image: the image fills the top left quarter
        AssertColour(larger, 2, 2, Red);
        AssertColour(larger, 17, 2, Green);
        AssertColour(larger, 2, 17, Blue);
        AssertColour(larger, 17, 17, Yellow);
        AssertWhite(larger, 30, 30);
    }

    [TestMethod]
    public void AnImageWithoutAResolution_Is96Dpi()
    {
        // a bitmap that the encoder saved at 96 dpi: the viewbox 0,0,2,2 is the whole image
        using var r = Render(Filled(RectData(0, 0, 20, 20), Brush("0,0,2,2", "0,0,20,20")));

        AssertColour(r, 2, 2, Red);
        AssertColour(r, 17, 17, Yellow);
    }

    // ---- tile modes -----------------------------------------------------------------------------

    // The four pixels of a 20 x 20 tile (of the 2 x 2 image) that sit on the centres of the image's pixels, 5 and 15 from the tile's corner, give the colours of the
    // image's pixels (to within the half pixel by which the pixel centre is off the texel centre); this is the part of a tile that no interpolation setting changes.
    private static void AssertTile(Rendered r, int x, int y, Color topLeft, Color topRight, Color bottomLeft, Color bottomRight)
    {
        AssertColour(r, x + 5, y + 5, topLeft, 30);
        AssertColour(r, x + 15, y + 5, topRight, 30);
        AssertColour(r, x + 5, y + 15, bottomLeft, 30);
        AssertColour(r, x + 15, y + 15, bottomRight, 30);
    }

    [TestMethod]
    public void TileModeTile_RepeatsTheTile()
    {
        using var r = Render(Filled(RectData(0, 0, 60, 20), Brush("0,0,2,2", "0,0,20,20", "Tile")));

        for (var i = 0; i < 3; i++)
        {
            AssertTile(r, i * 20, 0, Red, Green, Blue, Yellow);
        }
    }

    [TestMethod]
    public void TileModeTile_WithAViewportOneAndAHalfTilesWide_CutsTheLastTile()
    {
        using var r = Render(Filled(RectData(0, 0, 30, 20), Brush("0,0,2,2", "0,0,20,20", "Tile")));

        AssertTile(r, 0, 0, Red, Green, Blue, Yellow);
        AssertColour(r, 25, 5, Red, 30);
        AssertColour(r, 25, 15, Blue, 30);
        Assert.AreEqual((0, 0, 29, 19), r.InkBounds());
    }

    [TestMethod]
    public void TileModeTile_InterpolatesAcrossTheSeamBetweenTiles()
    {
        // the tile is a texture that wraps: at the seam the right edge of one tile blends with the left edge of the next (WPF does the same)
        using var r = Render(Filled(RectData(0, 0, 60, 20), Brush("0,0,2,2", "0,0,20,20", "Tile")));

        var (cr, cg, _) = Rgb(r, 20, 5); // the first pixel of the second tile, a green-to-red blend
        Assert.IsTrue(cr is > 100 and < 200 && cg is > 30 and < 130, cr + "," + cg);
    }

    [TestMethod]
    public void TileModeFlipX_MirrorsEveryOtherTileHorizontally()
    {
        using var r = Render(Filled(RectData(0, 0, 60, 20), Brush("0,0,2,2", "0,0,20,20", "FlipX")));

        AssertTile(r, 0, 0, Red, Green, Blue, Yellow);
        AssertTile(r, 20, 0, Green, Red, Yellow, Blue); // mirrored
        AssertTile(r, 40, 0, Red, Green, Blue, Yellow); // the third tile is the original again
    }

    [TestMethod]
    public void TileModeFlipY_MirrorsEveryOtherTileVertically()
    {
        using var r = Render(Filled(RectData(0, 0, 20, 60), Brush("0,0,2,2", "0,0,20,20", "FlipY")), 100, 70);

        AssertTile(r, 0, 0, Red, Green, Blue, Yellow);
        AssertTile(r, 0, 20, Blue, Yellow, Red, Green); // mirrored
        AssertTile(r, 0, 40, Red, Green, Blue, Yellow);
    }

    [TestMethod]
    public void TileModeFlipXY_MirrorsBothWays()
    {
        using var r = Render(Filled(RectData(0, 0, 40, 40), Brush("0,0,2,2", "0,0,20,20", "FlipXY")));

        AssertTile(r, 0, 0, Red, Green, Blue, Yellow);
        AssertTile(r, 20, 0, Green, Red, Yellow, Blue);
        AssertTile(r, 0, 20, Blue, Yellow, Red, Green);
        AssertTile(r, 20, 20, Yellow, Blue, Green, Red);
    }

    [TestMethod]
    public void TheTiles_AreAlignedByTheViewportsPosition()
    {
        // tiles start at x = 5, 25, 45: the first full tile is 5..25, and the part of the tile before it (x 0..5) is the right edge of a tile
        using var r = Render(Filled(RectData(0, 0, 60, 20), Brush("0,0,2,2", "5,0,20,20", "Tile")));

        AssertTile(r, 5, 0, Red, Green, Blue, Yellow);
        AssertTile(r, 25, 0, Red, Green, Blue, Yellow);
        AssertColour(r, 0, 5, Green, 40);
    }

    [TestMethod]
    public void TileModeNone_DrawsOnlyTheFirstTile()
    {
        using var r = Render(Filled(RectData(0, 0, 60, 20), Brush("0,0,2,2", "0,0,20,20", "None")));

        Assert.AreEqual((0, 0, 19, 19), r.InkBounds());
    }

    // ---- opacity, transforms ---------------------------------------------------------------------

    [TestMethod]
    public void BrushOpacity_BlendsWithWhatIsBehind()
    {
        using var r = Render(Filled(RectData(10, 10, 40, 20), Brush("0,0,2,2", "10,10,40,20", attributes: "Opacity=\"0.5\"")));

        var (cr, cg, cb) = Rgb(r, 12, 12);
        Assert.IsTrue(cr >= 250 && cg is > 120 and < 135 && cb is > 120 and < 135, cr + "," + cg + "," + cb);
    }

    [TestMethod]
    public void ElementOpacity_AppliesToTheImage()
    {
        using var r = Render("<Canvas Opacity=\"0.5\">" + Filled(RectData(10, 10, 40, 20), Brush("0,0,2,2", "10,10,40,20")) + "</Canvas>");

        var (cr, cg, cb) = Rgb(r, 12, 12);
        Assert.IsTrue(cr >= 250 && cg is > 120 and < 135 && cb is > 120 and < 135, cr + "," + cg + "," + cb);
    }

    [TestMethod]
    public void BrushTransform_MovesTheTile()
    {
        using var r = Render(Filled(RectData(0, 0, 100, 50), Brush("0,0,2,2", "0,0,20,20", attributes: "Transform=\"1,0,0,1,30,10\"")));

        Assert.AreEqual((30, 10, 49, 29), r.InkBounds());
        AssertColour(r, 32, 12, Red);
    }

    [TestMethod]
    public void BrushTransform_Rotation_TurnsTheImage()
    {
        // a quarter turn clockwise about the origin, then 40 right: (x, y) -> (40 - y, x): the tile lands at x 20..40, y 0..20
        using var r = Render(Filled(RectData(0, 0, 100, 50), Brush("0,0,2,2", "0,0,20,20", attributes: "Transform=\"0,1,-1,0,40,0\"")));

        Assert.AreEqual((20, 0, 39, 19), r.InkBounds());
        AssertColour(r, 38, 2, Red);
        AssertColour(r, 22, 2, Blue);
        AssertColour(r, 22, 18, Yellow);
        AssertColour(r, 38, 18, Green);
    }

    [TestMethod]
    public void ElementTransform_AppliesToTheBrush()
    {
        using var r = Render("<Canvas RenderTransform=\"2,0,0,2,0,0\">" + Filled(RectData(5, 5, 20, 10), Brush("0,0,2,2", "5,5,20,10")) + "</Canvas>");

        Assert.AreEqual((10, 10, 49, 29), r.InkBounds());
        AssertColour(r, 12, 12, Red);
        AssertColour(r, 47, 27, Yellow);
    }

    [TestMethod]
    public void RotatedElement_DrawsTheImageRotated()
    {
        // 45 degrees about (50, 25): the tile (a square of 20) becomes a diamond; its centre is inked and the corners of its bounding box are not
        var body = "<Canvas RenderTransform=\"0.7071,0.7071,-0.7071,0.7071,50,25\">"
            + Filled(RectData(-10, -10, 20, 20), Brush("0,0,2,2", "-10,-10,20,20")) + "</Canvas>";
        using var r = Render(body);

        Assert.IsFalse(r.IsWhite(50, 25));
        AssertWhite(r, 38, 13);
        AssertWhite(r, 62, 37);
        var bounds = r.InkBounds()!.Value;
        Assert.IsTrue(bounds.Left is >= 35 and <= 37 && bounds.Right is >= 63 and <= 65, bounds.ToString());
    }

    [TestMethod]
    public void AClip_CutsTheImage()
    {
        var body = "<Canvas><Canvas.Clip><PathGeometry Figures=\"M 0,0 L 30,0 L 30,50 L 0,50 Z\"/></Canvas.Clip>"
            + Filled(RectData(10, 10, 40, 20), Brush("0,0,2,2", "10,10,40,20")) + "</Canvas>";
        using var r = Render(body);

        Assert.AreEqual((10, 10, 29, 29), r.InkBounds());
    }

    // ---- what the image is --------------------------------------------------------------------

    [TestMethod]
    public void TransparentPixelsOfTheImage_ShowWhatIsBehind()
    {
        var image = Image(2, 2, (x, y) => x == 1 && y == 0 ? Color.FromArgb(0, 0, 0, 0) : Red);
        var body = "<Path Data=\"" + RectData(0, 0, 100, 50) + "\" Fill=\"#FF000000\"/>" + Filled(RectData(10, 10, 40, 20), Brush("0,0,2,2", "10,10,40,20"));
        using var r = Render(body, 100, 50, (DefaultPart, image, "image/png"));

        AssertColour(r, 12, 12, Red);
        AssertColour(r, 48, 12, Color.Black); // the transparent pixel: the black rectangle shows
        AssertColour(r, 30, 20, Color.FromArgb(255, 190, 0, 0), 60); // between: blended towards transparent
    }

    [TestMethod]
    public void SemiTransparentImage_BlendsWithThePage()
    {
        var image = Image(1, 1, (x, y) => Color.FromArgb(128, 0, 0, 0));
        using var r = Render(Filled(RectData(10, 10, 20, 20), Brush("0,0,1,1", "10,10,20,20")), 100, 50, (DefaultPart, image, "image/png"));

        var (cr, _, _) = Rgb(r, 20, 20);
        Assert.IsTrue(cr is > 120 and < 135, cr.ToString());
    }

    [DataTestMethod]
    [DataRow("Png")]
    [DataRow("Bmp")]
    [DataRow("Tiff")]
    [DataRow("Gif")]
    public void LosslessFormats_GiveTheExactColours(string format)
    {
        var image = format switch
        {
            "Png" => FourColours(ImageFormat.Png),
            "Bmp" => FourColours(ImageFormat.Bmp),
            "Tiff" => FourColours(ImageFormat.Tiff),
            _ => FourColours(ImageFormat.Gif),
        };
        using var r = Render(Filled(RectData(10, 10, 40, 20), Brush("0,0,2,2", "10,10,40,20")), 100, 50, (DefaultPart, image, "image/x"));

        AssertColour(r, 11, 11, Red, 24);
        AssertColour(r, 48, 11, Green, 24);
        AssertColour(r, 11, 28, Blue, 24);
        AssertColour(r, 48, 28, Yellow, 24);
        Assert.AreEqual(0, r.Diagnostics.Count, string.Join("; ", r.Diagnostics.Items));
    }

    [TestMethod]
    public void Jpeg_IsDecodedAndDrawn()
    {
        var image = Image(16, 16, (x, y) => Red, ImageFormat.Jpeg);
        using var r = Render(Filled(RectData(10, 10, 40, 20), Brush("0,0,16,16", "10,10,40,20")), 100, 50, (DefaultPart, image, "image/jpeg"));

        AssertColour(r, 30, 20, Red, 40);
        Assert.AreEqual(0, r.Diagnostics.Count);
    }

    [TestMethod]
    public void ImageWithAColourProfile_IsDrawn_AndTheProfileIsReportedAsNotApplied()
    {
        using var r = Render(Filled(RectData(10, 10, 40, 20), Brush("0,0,2,2", "10,10,40,20", source: "{ColorConvertedBitmap /Resources/Images/test.png /Resources/Profiles/p.icc}")));

        AssertColour(r, 11, 11, Red);
        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.ImageApproximated));
    }

    // ---- other things an image brush fills ------------------------------------------------------

    [TestMethod]
    public void StrokeWithAnImageBrush_ColoursTheStroke()
    {
        var body = "<Path Data=\"M 10,25 L 90,25\" StrokeThickness=\"10\"><Path.Stroke>" + Brush("0,0,2,2", "0,0,100,50") + "</Path.Stroke></Path>";
        using var r = Render(body);

        Assert.AreEqual((10, 20, 89, 29), r.InkBounds());
    }

    [TestMethod]
    public void StrokeAndFill_BothWithImages()
    {
        var body = "<Path Data=\"" + RectData(20, 10, 40, 30) + "\" StrokeThickness=\"4\"><Path.Fill>" + Brush("0,0,2,2", "20,10,40,30")
            + "</Path.Fill><Path.Stroke>" + Brush("0,0,1,1", "18,8,44,34", "Tile") + "</Path.Stroke></Path>";
        using var r = Render(body);

        Assert.AreEqual((18, 8, 61, 41), r.InkBounds());
        AssertColour(r, 22, 12, Red);
    }

    [TestMethod]
    public void GlyphRunFilledWithAnImage_IsColouredByTheImage()
    {
        var green = Image(1, 1, (x, y) => Green);
        var body = "<Glyphs FontUri=\"" + TextPages.DefaultFontPart + "\" FontRenderingEmSize=\"100\" OriginX=\"50\" OriginY=\"150\" UnicodeString=\"C\"><Glyphs.Fill>"
            + Brush("0,0,1,1", "0,0,400,200") + "</Glyphs.Fill></Glyphs>";
        var package = Page(body, 400, 200, (DefaultPart, green, "image/png"));
        TextPages.AddObfuscated(package, package.Documents[0].Pages[0], TextPages.DefaultFontPart, TextPages.FontFile("XpsBox.ttf"));
        using var r = Rendered.Page(package, 400);

        AssertColour(r, 55, 100, Green); // the ring of the glyph C
        AssertWhite(r, 90, 110); // its hole
        AssertWhite(r, 20, 20);
        Assert.AreEqual((50, 70, 129, 149), r.InkBounds());
    }

    // ---- resampling -----------------------------------------------------------------------------

    [TestMethod]
    public void ADetailedImageDrawnSmall_IsAveraged_NotAliased()
    {
        var checker = Image(64, 64, (x, y) => (x + y) % 2 == 0 ? Color.Black : Color.White);
        using var r = Render(Filled(RectData(10, 10, 16, 16), Brush("0,0,64,64", "10,10,16,16")), 100, 50, (DefaultPart, checker, "image/png"));

        for (var y = 12; y < 24; y += 3)
        {
            for (var x = 12; x < 24; x += 3)
            {
                var (cr, _, _) = Rgb(r, x, y);
                Assert.IsTrue(cr is > 100 and < 156, "pixel " + x + "," + y + " is " + cr);
            }
        }
    }

    [TestMethod]
    public void AViewportOfABillionth_GivesTheAverageColour_AndFinishes()
    {
        var watch = Stopwatch.StartNew();
        using var r = Render(Filled(RectData(0, 0, 100, 50), Brush("0,0,2,2", "0,0,0.000001,0.000001", "Tile")));

        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "took " + watch.Elapsed);
        AssertColour(r, 50, 25, Color.FromArgb(255, 128, 104, 64), 6);
    }

    [TestMethod]
    public void AViewportOfAThousandMillionUnits_Finishes_AndShowsTheCornerOfTheTile()
    {
        // the page is at the top left corner of an enormous tile, where the wrapping texture blends the four pixels of the image equally
        using var r = Render(Filled(RectData(0, 0, 100, 50), Brush("0,0,2,2", "0,0,1e9,1e9", "Tile")));

        AssertColour(r, 50, 25, Color.FromArgb(255, 128, 104, 64), 6);
    }

    [TestMethod]
    public void EmptyViewportOrViewbox_DrawNothing()
    {
        using var noViewport = Render(Filled(RectData(0, 0, 100, 50), Brush("0,0,2,2", "10,10,0,20")));
        using var noViewbox = Render(Filled(RectData(0, 0, 100, 50), Brush("0,0,0,2", "10,10,40,20")));

        Assert.IsNull(noViewport.InkBounds());
        Assert.IsNull(noViewbox.InkBounds());
    }

    // ---- failures ---------------------------------------------------------------------------------

    private static string Plain(string source = DefaultPart) => Filled(RectData(10, 10, 40, 20), Brush("0,0,2,2", "10,10,40,20", source: source))
        + "<Path Data=\"M 0,0 L 5,0 L 5,5 L 0,5 Z\" Fill=\"#FF000000\"/>";

    [TestMethod]
    public void MissingImagePart_IsReported_AndTheRestOfThePageIsDrawn()
    {
        using var r = Render(Plain("/Resources/Images/nothing.png"));

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.ImageUnavailable));
        Assert.AreEqual((0, 0, 4, 4), r.InkBounds());
    }

    [TestMethod]
    public void BytesThatAreNotAnImage_AreReported_PerBrushThatUsesThem()
    {
        var garbage = new byte[3000];
        new Random(3).NextBytes(garbage);
        using var r = Render(Plain() + Plain(), 100, 50, (DefaultPart, garbage, "image/png"));

        var item = r.Diagnostics.Items.Single(d => d.Code == XpsRenderDiagnosticCodes.ImageUnavailable);
        Assert.AreEqual(2, item.Count);
        Assert.AreEqual((0, 0, 4, 4), r.InkBounds());
    }

    [TestMethod]
    public void ImageInAFormatWithoutACodec_IsReported()
    {
        // what a JPEG XR file ("II" followed by 0xBC) looks like to the codecs of DRIT.Drawing: nothing they know
        var wdp = new byte[] { 0x49, 0x49, 0xBC, 0x01, 8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        using var r = Render(Plain("/Resources/Images/test.wdp"), 100, 50, ("/Resources/Images/test.wdp", wdp, "image/vnd.ms-photo"));

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.ImageUnavailable));
        Assert.AreEqual((0, 0, 4, 4), r.InkBounds());
    }

    [DataTestMethod]
    [DataRow(9, "JBIG")]
    [DataRow(34712, "JPEG 2000")]
    [DataRow(34925, "LZMA")]
    [DataRow(50000, "Zstandard")]
    public void TiffWithACompressionNoCodecKnows_IsReportedAsNotSupported_AndTheRestIsDrawn(int compression, string name)
    {
        var tiff = WithTiffCompression(FourColours(ImageFormat.Tiff), compression);
        using var r = Render(Plain("/Resources/Images/test.tif"), 100, 50, ("/Resources/Images/test.tif", tiff, "image/tiff"));

        var item = r.Diagnostics.Items.Single(d => d.Code == XpsRenderDiagnosticCodes.ImageUnavailable);
        StringAssert.Contains(item.Message, "compression " + compression, name);
        Assert.AreEqual((0, 0, 4, 4), r.InkBounds());
    }

    [DataTestMethod]
    [DataRow(5, "LZW")]
    [DataRow(8, "Deflate")]
    [DataRow(4, "Group 4")]
    [DataRow(7, "JPEG")]
    public void TiffWhoseDataIsNotInItsDeclaredCompression_IsReported_AndTheRestIsDrawn(int compression, string name)
    {
        // the strips hold uncompressed pixels, so for a compression that the codecs do know the data is corrupt, whatever the message says
        // (PackBits is not here: any bytes are runs to it, and a file that is damaged is decoded as far as it goes)
        var tiff = WithTiffCompression(FourColours(ImageFormat.Tiff), compression);
        using var r = Render(Plain("/Resources/Images/test.tif"), 100, 50, ("/Resources/Images/test.tif", tiff, "image/tiff"));

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.ImageUnavailable), name);
        Assert.AreEqual((0, 0, 4, 4), r.InkBounds(), name);
    }

    [TestMethod]
    public void TruncatedImages_AreReported_NotACrash()
    {
        var png = Image(40, 40, (x, y) => Red);
        var jpeg = Image(40, 40, (x, y) => Red, ImageFormat.Jpeg);
        foreach (var (full, type) in new[] { (png, "image/png"), (jpeg, "image/jpeg") })
        {
            foreach (var length in new[] { 0, 5, 20, full.Length / 2, full.Length - 3 })
            {
                using var r = Render(Plain(), 100, 50, (DefaultPart, full.Take(length).ToArray(), type));

                Assert.IsTrue(r.Width == 100, type + " " + length);
            }
        }
    }

    [TestMethod]
    public void DecodeBomb_IsRefusedBeforeItIsDecoded()
    {
        // a PNG that says it is 100,000 x 100,000 pixels (40 GB as pixels)
        var png = Image(4, 4, (x, y) => Red);
        var bomb = WithPngSize(png, 100_000, 100_000);
        var watch = Stopwatch.StartNew();
        using var r = Render(Plain(), 100, 50, (DefaultPart, bomb, "image/png"));

        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "took " + watch.Elapsed);
        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.ImageUnavailable));
        Assert.AreEqual((0, 0, 4, 4), r.InkBounds());
    }

    [TestMethod]
    public void RenderImagesOff_LeavesImagesOut_AndSaysSo()
    {
        var package = Page(Plain());
        using var r = Rendered.Page(package, 100, configure: o => o.RenderImages = false);

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.BrushNotDrawn));
        Assert.AreEqual((0, 0, 4, 4), r.InkBounds());
    }

    [TestMethod]
    public void RenderImagesIsOnByDefault() => Assert.IsTrue(new XpsImageSaveOptions(XpsImageSaveFormat.Png).RenderImages);

    // ---- committed pages -----------------------------------------------------------------------

    // ---- cache, threads, size -------------------------------------------------------------------

    [TestMethod]
    public void ImageCache_DecodesAnImageOnce_AndKeepsFailuresToo()
    {
        var package = Page(Plain());
        var cache = new Internal.ImageCache(package);
        var page = package.Documents[0].Pages[0];

        var a = cache.Get(DefaultPart, page);
        var b = cache.Get(DefaultPart, page);
        var c = cache.Get("/Resources/Images/test.png", page); // another reference to the same part
        var missing1 = cache.Get("/nothing.png", page);
        var missing2 = cache.Get("/nothing.png", page);

        Assert.AreSame(a, b);
        Assert.AreSame(a, c);
        Assert.AreSame(missing1, missing2);
        Assert.IsNull(a.Problem);
        Assert.AreEqual((2, 2), (a.Width, a.Height));
        Assert.IsNotNull(missing1.Problem);
        Assert.AreEqual(1, cache.Count);
    }

    [TestMethod]
    public void ImageLevels_AreBoxAverages()
    {
        var package = Page(Plain());
        var entry = new Internal.ImageCache(package).Get(DefaultPart, package.Documents[0].Pages[0]);

        var level = entry.Level(1);

        Assert.AreEqual((1, 1), (level.Width, level.Height));
        Assert.AreEqual(128, level.Pixels[2], 1); // red: (255 + 0 + 0 + 255) / 4
        Assert.AreEqual(104, level.Pixels[1], 1); // green: (0 + 160 + 0 + 255) / 4
        Assert.AreEqual(64, level.Pixels[0], 1); // blue: (0 + 0 + 255 + 0) / 4
    }

    [TestMethod]
    public void SharedRenderer_DrawsImagesOnManyThreads()
    {
        var package = Page(Filled(RectData(10, 10, 40, 20), Brush("0,0,2,2", "10,10,40,20", "Tile")));
        using var renderer = new XpsRenderer(package);
        var failures = new List<string>();

        Parallel.For(0, 8, _ =>
        {
            for (var i = 0; i < 4; i++)
            {
                var png = renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 100 });
                using var bitmap = new Bitmap(new MemoryStream(png));
                var pixel = bitmap.GetPixel(20, 15); // the centre of the red pixel of the image
                if (pixel.R < 225 || pixel.G > 30)
                {
                    lock (failures) failures.Add(pixel.ToString());
                }
            }
        });

        Assert.AreEqual(0, failures.Count, string.Join("; ", failures));
    }

    [TestMethod]
    public void ManyBrushesOfOneImage_AreFast()
    {
        var body = new StringBuilder();
        for (var i = 0; i < 200; i++)
        {
            body.Append(Filled(RectData(i % 20 * 5, i / 20 * 5, 4, 4), Brush("0,0,2,2", "0,0,4,4", "Tile")));
        }

        var watch = Stopwatch.StartNew();
        using var r = Render(body.ToString());

        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(15), "took " + watch.Elapsed);
        Assert.IsTrue(r.InkCount() > 2000);
    }

    [TestMethod]
    public void APageOfOneBigImage_At150Dpi_RendersInReasonableTime()
    {
        // a scan: 1240 x 1754 pixels, as the whole page
        var scan = Image(1240, 1754, (x, y) => ((x / 40 + y / 40) % 2 == 0) ? Color.FromArgb(255, 235, 235, 225) : Color.FromArgb(255, 20, 20, 20));
        var package = Page(Filled(RectData(0, 0, 794, 1123), Brush("0,0,1240,1754", "0,0,794,1123")), 794, 1123, (DefaultPart, scan, "image/png"));
        using var renderer = new XpsRenderer(package);
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 1240, Diagnostics = new XpsRenderDiagnostics() };

        renderer.RenderToImage(options); // decodes the image
        var watch = Stopwatch.StartNew();
        var png = renderer.RenderToImage(options);
        watch.Stop();
        Console.WriteLine("A4 page of one image, 150 dpi, image cached: " + watch.Elapsed);

        Assert.AreEqual(0, options.Diagnostics.Count, string.Join("; ", options.Diagnostics.Items));
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(15), "took " + watch.Elapsed);
        using var bitmap = new Bitmap(new MemoryStream(png));
        Assert.AreEqual((1240, 1754), (bitmap.Width, bitmap.Height));
        Assert.AreEqual(235, bitmap.GetPixel(10, 10).R, 6);
        Assert.AreEqual(20, bitmap.GetPixel(60, 10).R, 6);
    }

    [TestMethod]
    public void Cancellation_StopsAnImagePage()
    {
        var package = Page(Filled(RectData(0, 0, 100, 50), Brush("0,0,2,2", "0,0,100,50")));
        using var renderer = new XpsRenderer(package);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsExceptionAsync<OperationCanceledException>(() => renderer.RenderToImageAsync(new XpsImageSaveOptions(XpsImageSaveFormat.Png), cts.Token)).GetAwaiter().GetResult();
    }

    private static byte[] WithPngSize(byte[] png, int width, int height)
    {
        var copy = (byte[])png.Clone();
        // IHDR is the first chunk: length(4) type(4) width(4) height(4) ... crc(4) after 13 bytes of data, starting at offset 8
        void Put(int offset, int value)
        {
            copy[offset] = (byte)(value >> 24);
            copy[offset + 1] = (byte)(value >> 16);
            copy[offset + 2] = (byte)(value >> 8);
            copy[offset + 3] = (byte)value;
        }

        Put(16, width);
        Put(20, height);
        var crc = 0xFFFFFFFFu;
        for (var i = 12; i < 12 + 4 + 13; i++)
        {
            crc ^= copy[i];
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        crc = ~crc;
        Put(29, (int)crc);
        return copy;
    }
}
