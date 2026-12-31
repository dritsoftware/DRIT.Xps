using System.Diagnostics;
using System.Text;
using DRIT.Drawing;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Rendering.Internal;
using static DRIT.Xps.Rendering.UnitTests.ImagePages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// Compositing in the renderer: the opacity of a group applies to the group as one object, opacity masks scale the alpha of an element pixel by pixel, visual brushes
/// repeat a drawn visual, and aliased edges. The pages are 100 x 50 units at one pixel per unit with black on white, so the value of a pixel is 255 times what is left of
/// the white: 191 is black at a quarter, 127 is black at a half.
/// </summary>
[TestClass]
public sealed class CompositingTests
{
    private const string Black = "#FF000000";

    private static string Rect(double x, double y, double w, double h, string fill = Black, string attributes = "") =>
        "<Path Data=\"" + RectData(x, y, w, h) + "\" Fill=\"" + fill + "\" " + attributes + "/>";

    private static string AlphaRamp(string start, string end, string from = "00", string to = "FF", string attributes = "") =>
        "<LinearGradientBrush MappingMode=\"Absolute\" StartPoint=\"" + start + "\" EndPoint=\"" + end + "\" " + attributes + "><LinearGradientBrush.GradientStops>"
        + "<GradientStop Color=\"#" + from + "000000\" Offset=\"0\"/><GradientStop Color=\"#" + to + "000000\" Offset=\"1\"/></LinearGradientBrush.GradientStops></LinearGradientBrush>";

    private static string Visual(string visual, string viewbox, string viewport, string mode = "None", string attributes = "") =>
        "<VisualBrush Viewbox=\"" + viewbox + "\" ViewboxUnits=\"Absolute\" Viewport=\"" + viewport + "\" ViewportUnits=\"Absolute\" TileMode=\"" + mode + "\" " + attributes
        + "><VisualBrush.Visual>" + visual + "</VisualBrush.Visual></VisualBrush>";

    private static string Canvas(string content, string attributes = "") => "<Canvas " + attributes + ">" + content + "</Canvas>";

    // a path (written as one self-closing element) with the mask as its OpacityMask
    private static string Masked(string path, string mask) => path.Substring(0, path.Length - 2) + "><Path.OpacityMask>" + mask + "</Path.OpacityMask></Path>";

    // a canvas with the mask as its OpacityMask
    private static string MaskedCanvas(string content, string mask, string attributes = "") =>
        "<Canvas " + attributes + "><Canvas.OpacityMask>" + mask + "</Canvas.OpacityMask>" + content + "</Canvas>";

    private static void AssertGrey(Rendered r, int x, int y, double expected, double tolerance = 3)
    {
        var c = r.At(x, y);
        Assert.IsTrue(
            Math.Abs(c.R - expected) <= tolerance && Math.Abs(c.G - expected) <= tolerance && Math.Abs(c.B - expected) <= tolerance && c.A == 255,
            "pixel " + x + "," + y + " is " + c.R + "," + c.G + "," + c.B + ", expected " + expected.ToString("0.0"));
    }

    private static bool HasCode(Rendered r, string code) => r.Diagnostics.Items.Any(d => d.Code == code);

    // ---- opacity of a group ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void NestedGroups_MultiplyTheirOpacities_AndTheOverlapIsNotDarker()
    {
        using var r = Render(Canvas(Canvas(Rect(10, 10, 30, 30) + Rect(25, 25, 30, 20), "Opacity=\"0.5\"") + Rect(70, 10, 20, 20), "Opacity=\"0.5\""));

        AssertGrey(r, 15, 15, 191);
        AssertGrey(r, 30, 30, 191);
        AssertGrey(r, 50, 40, 191);
        AssertGrey(r, 80, 20, 127); // only in the outer group
        Assert.AreEqual(0, r.Diagnostics.Count);
    }

    [TestMethod]
    public void ThePathsOwnOpacity_AndTheOpacityOfItsCanvas_ApplyToTheFillAndStrokeAsOneObject()
    {
        var body = Canvas(
            "<Path Data=\"" + RectData(20, 10, 60, 30) + "\" Fill=\"#FFFF0000\" Stroke=\"" + Black + "\" StrokeThickness=\"4\" Opacity=\"0.5\"/>", "Opacity=\"0.5\"");
        using var r = Render(body);

        AssertGrey(r, 21, 25, 191); // the stroke over the fill: a quarter of black, nothing of the red below it
        Assert.IsTrue(r.Is(40, 25, 255, 191, 191, 3), "the fill alone is a quarter red, was " + r.At(40, 25));
    }

    [TestMethod]
    public void AGroup_DrawnAtDoubleScale_HasTheSameOpacity()
    {
        using var r = Rendered.Page(Page(Canvas(Rect(10, 10, 30, 30) + Rect(25, 25, 30, 20), "Opacity=\"0.5\"")), 200);

        AssertGrey(r, 60, 60, 127);
        AssertGrey(r, 80, 80, 127);
    }

    [TestMethod]
    public void AGroup_WithATransformAndAClip_IsComposedInThatSpace()
    {
        var body = Canvas(Rect(0, 0, 50, 40) + Rect(10, 10, 50, 40), "Opacity=\"0.5\" RenderTransform=\"1,0,0,1,30,0\" Clip=\"" + RectData(0, 0, 40, 25) + "\"");
        using var r = Render(body);

        AssertGrey(r, 45, 5, 127); // the first rectangle, moved by 30
        AssertGrey(r, 50, 15, 127); // the overlap: not darker
        Assert.IsTrue(r.IsWhite(75, 15), "right of the clip, which moved by 30 too (30 to 70)");
        Assert.IsTrue(r.IsWhite(45, 30), "below the clip");
    }

    // ---- opacity masks ------------------------------------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(25)]
    [DataRow(50)]
    [DataRow(99)]
    public void ALinearGradientMask_ScalesTheAlphaAlongTheRamp(int x)
    {
        using var r = Render(Masked(Rect(0, 0, 100, 50), AlphaRamp("0,0", "100,0")));

        AssertGrey(r, x, 25, 255 * (1 - (x + 0.5) / 100), 4);
        Assert.AreEqual(0, r.Diagnostics.Count);
    }

    [TestMethod]
    public void ASolidMask_ScalesTheAlpha_AndMultipliesWithTheOpacity()
    {
        using var half = Render(Masked(Rect(10, 10, 30, 30), "<SolidColorBrush Color=\"#80000000\"/>"));
        using var quarter = Render(Masked(Rect(10, 10, 30, 30, attributes: "Opacity=\"0.5\""), "<SolidColorBrush Color=\"#80000000\"/>"));

        AssertGrey(half, 20, 20, 127, 2);
        AssertGrey(quarter, 20, 20, 191, 2);
        Assert.AreEqual(0, half.Diagnostics.Count);
    }

    [TestMethod]
    public void AMaskOnACanvas_AppliesToTheGroupAsOneObject()
    {
        var mask = AlphaRamp("0,0", "100,0", "80", "80");
        using var r = Render(MaskedCanvas(Rect(10, 10, 30, 30) + Rect(25, 25, 30, 20), mask));

        AssertGrey(r, 15, 15, 127, 2);
        AssertGrey(r, 30, 30, 127, 2); // the overlap is not darker
    }

    [TestMethod]
    public void AnImageMask_UsesTheAlphaOfTheImage()
    {
        var image = Image(2, 2, (x, y) => x == 0 && y == 0 ? Color.FromArgb(255, 9, 9, 9) : Color.FromArgb(0, 9, 9, 9));
        var mask = Brush("0,0,2,2", "0,0,100,50", source: "/Resources/Images/mask.png");
        using var r = Rendered.Page(Page(Masked(Rect(0, 0, 100, 50), mask), 100, 50, ("/Resources/Images/mask.png", image, "image/png")), 100);

        AssertGrey(r, 10, 8, 0, 3); // the opaque corner
        AssertGrey(r, 80, 8, 255, 3);
        AssertGrey(r, 10, 40, 255, 3);
        AssertGrey(r, 80, 40, 255, 3);
    }

    [TestMethod]
    public void AnImageMask_WithBrushOpacity_ScalesTheAlphaOfTheImage()
    {
        var image = Image(2, 2, (x, y) => Color.FromArgb(255, 9, 9, 9));
        var mask = Brush("0,0,2,2", "0,0,100,50", source: "/Resources/Images/mask.png", attributes: "Opacity=\"0.5\"");
        using var r = Rendered.Page(Page(Masked(Rect(0, 0, 100, 50), mask), 100, 50, ("/Resources/Images/mask.png", image, "image/png")), 100);

        AssertGrey(r, 50, 25, 127, 2);
    }

    [TestMethod]
    public void AMask_IsInTheCoordinatesOfTheElement_SoItMovesWithItsTransform()
    {
        var mask = AlphaRamp("0,0", "50,0");
        using var r = Render(Canvas(Masked(Rect(0, 0, 50, 50), mask), "RenderTransform=\"1,0,0,1,50,0\""));

        AssertGrey(r, 50, 25, 255 * (1 - 0.5 / 50), 4);
        AssertGrey(r, 75, 25, 255 * (1 - 25.5 / 50), 4);
        AssertGrey(r, 99, 25, 255 * (1 - 49.5 / 50), 4);
        Assert.IsTrue(r.IsWhite(20, 25));
    }

    [TestMethod]
    public void AMask_KeepsItsPlace_WhenTheElementIsClippedAwayFromTheOrigin()
    {
        var body = Canvas(Masked(Rect(0, 0, 100, 50), AlphaRamp("0,0", "100,0")), "Clip=\"" + RectData(40, 0, 40, 50) + "\"");
        using var r = Render(body);

        AssertGrey(r, 50, 25, 255 * (1 - 50.5 / 100), 4);
        AssertGrey(r, 70, 25, 255 * (1 - 70.5 / 100), 4);
        Assert.IsTrue(r.IsWhite(30, 25));
        Assert.IsTrue(r.IsWhite(90, 25));
    }

    [TestMethod]
    public void MasksInsideMasks_Multiply()
    {
        var halfRamp = AlphaRamp("0,0", "100,0", "80", "80");
        using var r = Render(MaskedCanvas(Masked(Rect(10, 10, 60, 30), halfRamp), halfRamp));

        AssertGrey(r, 30, 20, 255 * (1 - 0.25), 3);
    }

    [TestMethod]
    public void AMaskThatIsTransparentEverywhere_HidesTheElement()
    {
        using var r = Render(Masked(Rect(10, 10, 30, 30), AlphaRamp("0,0", "100,0", "00", "00")) + Rect(60, 10, 20, 20));

        Assert.AreEqual(20 * 20, r.InkCount(), "only the second rectangle");
    }

    [TestMethod]
    public void AMaskWithAMissingImage_IsLeftOut_AndSaid()
    {
        using var r = Render(Masked(Rect(10, 10, 30, 30), Brush("0,0,2,2", "0,0,100,50", source: "/Resources/Images/none.png")));

        AssertGrey(r, 20, 20, 0, 2);
        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.ImageUnavailable));
        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.OpacityMaskNotDrawn));
    }

    [TestMethod]
    public void AMask_OnAPathWithFillAndStroke_AppliesToBoth()
    {
        var body = Masked(
            "<Path Data=\"" + RectData(20, 10, 60, 30) + "\" Fill=\"#FFFF0000\" Stroke=\"" + Black + "\" StrokeThickness=\"4\"/>", AlphaRamp("0,0", "100,0", "80", "80"));
        using var r = Render(body);

        AssertGrey(r, 21, 25, 127, 3); // half black, no red beneath it
    }

    // ---- edge mode -------------------------------------------------------------------------------------------------------------

    private static int PartialPixels(Rendered r)
    {
        var count = 0;
        for (var y = 0; y < r.Height; y++)
        {
            for (var x = 0; x < r.Width; x++)
            {
                var c = r.At(x, y);
                if (c.R != 0 && c.R != 255)
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static string FractionalRect(string attributes = "") => "<Path Data=\"M 10.5,10.5 L 40.5,10.5 L 40.5,30.5 L 10.5,30.5 Z\" Fill=\"" + Black + "\" " + attributes + "/>";

    [TestMethod]
    public void AliasedEdges_HaveNoPartialPixels()
    {
        using var smooth = Render(FractionalRect());
        using var aliased = Render(FractionalRect("RenderOptions.EdgeMode=\"Aliased\""));

        Assert.IsTrue(PartialPixels(smooth) > 0, "the default edge mode is anti-aliased");
        Assert.AreEqual(0, PartialPixels(aliased));
    }

    [TestMethod]
    public void AliasedEdgeMode_OfACanvas_AppliesToItsChildren_AndNotToItsSiblings()
    {
        var body = Canvas(FractionalRect(), "RenderOptions.EdgeMode=\"Aliased\"") + "<Path Data=\"M 50.5,10.5 L 80.5,10.5 L 80.5,30.5 L 50.5,30.5 Z\" Fill=\"" + Black + "\"/>";
        using var r = Render(body);

        var left = 0;
        var right = 0;
        for (var y = 0; y < r.Height; y++)
        {
            for (var x = 0; x < r.Width; x++)
            {
                var c = r.At(x, y);
                if (c.R != 0 && c.R != 255)
                {
                    if (x < 45) left++; else right++;
                }
            }
        }

        Assert.AreEqual(0, left);
        Assert.IsTrue(right > 0);
    }

    [TestMethod]
    public void AliasedEdges_AlsoApplyToAnImageBrushFill()
    {
        var black = Image(2, 2, (x, y) => Color.Black);
        var body = "<Path Data=\"M 10.5,10.5 L 40.5,10.5 L 40.5,30.5 L 10.5,30.5 Z\" RenderOptions.EdgeMode=\"Aliased\"><Path.Fill>" + Brush("0,0,2,2", "0,0,100,50", source: "/Resources/Images/black.png") + "</Path.Fill></Path>";
        using var aliased = Rendered.Page(Page(body, 100, 50, ("/Resources/Images/black.png", black, "image/png")), 100);
        using var smooth = Rendered.Page(Page(body.Replace(" RenderOptions.EdgeMode=\"Aliased\"", string.Empty), 100, 50, ("/Resources/Images/black.png", black, "image/png")), 100);

        Assert.IsTrue(PartialPixels(smooth) > 0, "the default edge mode is anti-aliased");
        Assert.AreEqual(0, PartialPixels(aliased));
    }

    // ---- visual brushes ----------------------------------------------------------------------------------------------------------

    private static string Square(double x, double y, double w, double h) => Canvas(Rect(x, y, w, h));

    private static string TilePage(string brush, string data = "M 0,0 L 100,0 L 100,50 L 0,50 Z") => Filled(data, brush);

    [TestMethod]
    public void ATiledVisual_RepeatsOverTheShape()
    {
        using var r = Render(TilePage(Visual(Square(0, 0, 5, 5), "0,0,10,10", "0,0,10,10", "Tile")));

        AssertGrey(r, 2, 2, 0);
        AssertGrey(r, 7, 2, 255);
        AssertGrey(r, 12, 2, 0);
        AssertGrey(r, 52, 42, 0);
        AssertGrey(r, 57, 47, 255);
        Assert.AreEqual(50 * 25, r.InkCount(), "50 tiles of 25 pixels, exactly");
        Assert.AreEqual(0, r.Diagnostics.Count);
    }

    [TestMethod]
    public void AVisual_IsScaledFromTheViewboxToTheViewport()
    {
        using var r = Render(TilePage(Visual(Square(0, 0, 5, 5), "0,0,10,10", "0,0,20,20", "Tile")));

        AssertGrey(r, 5, 5, 0);
        AssertGrey(r, 12, 5, 255);
        AssertGrey(r, 25, 5, 0);
        Assert.AreEqual(15 * 100, r.InkCount(), "5 x 3 tiles reach the page (the last row is cut at 50), each with a 10 x 10 square");
    }

    [TestMethod]
    public void WithoutTiling_TheVisualShowsOnlyInTheViewport()
    {
        using var r = Render(TilePage(Visual(Square(0, 0, 5, 5), "0,0,10,10", "30,10,10,10", "None")));

        Assert.AreEqual(25, r.InkCount());
        AssertGrey(r, 32, 12, 0);
        AssertGrey(r, 37, 12, 255);
    }

    [TestMethod]
    public void TheViewbox_CutsTheVisual()
    {
        using var r = Render(TilePage(Visual(Rect(0, 0, 100, 100), "0,0,10,10", "30,10,10,10", "None")));

        Assert.AreEqual(100, r.InkCount(), "the 10 x 10 tile only, whatever the visual draws around it");
    }

    [TestMethod]
    public void AViewboxThatDoesNotStartAtTheOrigin_ShowsThatPartOfTheVisual()
    {
        using var r = Render(TilePage(Visual(Square(20, 20, 5, 5), "20,20,10,10", "30,10,10,10", "None")));

        Assert.AreEqual(25, r.InkCount());
        AssertGrey(r, 32, 12, 0);
        AssertGrey(r, 37, 12, 255);
    }

    [TestMethod]
    public void FlipX_MirrorsEveryOtherTile()
    {
        using var r = Render(TilePage(Visual(Square(0, 0, 5, 10), "0,0,10,10", "0,0,10,10", "FlipX"), "M 0,0 L 40,0 L 40,10 L 0,10 Z"));

        AssertGrey(r, 2, 5, 0); // tile 0: black on the left
        AssertGrey(r, 7, 5, 255);
        AssertGrey(r, 12, 5, 255); // tile 1 is mirrored: black on its right
        AssertGrey(r, 17, 5, 0);
        AssertGrey(r, 22, 5, 0); // tile 2: black on the left again
        AssertGrey(r, 27, 5, 255);
    }

    [TestMethod]
    public void ABrushTransform_MovesTheTiles()
    {
        using var r = Render(TilePage(Visual(Square(0, 0, 5, 5), "0,0,10,10", "0,0,10,10", "Tile", "Transform=\"1,0,0,1,3,0\"")));

        AssertGrey(r, 5, 2, 0);
        AssertGrey(r, 2, 2, 255);
        AssertGrey(r, 9, 2, 255);
    }

    [TestMethod]
    public void AVisualBrush_WithOpacity_BlendsWithWhatIsBehind()
    {
        using var r = Render(TilePage(Visual(Square(0, 0, 10, 10), "0,0,10,10", "0,0,10,10", "Tile", "Opacity=\"0.5\"")));

        AssertGrey(r, 5, 5, 127);
        AssertGrey(r, 55, 25, 127);
    }

    [TestMethod]
    public void TheVisualOfABrush_CanHaveAnOpacityOfItsOwn()
    {
        var visual = Canvas(Rect(0, 0, 10, 10) + Rect(5, 5, 10, 10), "Opacity=\"0.5\"");
        using var r = Render(TilePage(Visual(visual, "0,0,20,20", "0,0,20,20", "None"), "M 0,0 L 20,0 L 20,20 L 0,20 Z"));

        AssertGrey(r, 2, 2, 127);
        AssertGrey(r, 7, 7, 127); // the overlap of the group is not darker
        AssertGrey(r, 12, 12, 127);
    }

    [TestMethod]
    public void AVisualBrush_FillsTheStrokeOfAPath()
    {
        var body = "<Path Data=\"M 10,25 L 90,25\" StrokeThickness=\"10\"><Path.Stroke>" + Visual(Square(0, 0, 5, 5), "0,0,10,10", "0,0,10,10", "Tile") + "</Path.Stroke></Path>";
        using var r = Render(body);

        AssertGrey(r, 12, 22, 0);
        AssertGrey(r, 17, 22, 255);
        Assert.IsTrue(r.IsWhite(12, 15), "above the stroke");
    }

    [TestMethod]
    public void AVisualBrush_FillsGlyphs()
    {
        var body = "<Glyphs FontUri=\"" + TextPages.DefaultFontPart + "\" FontRenderingEmSize=\"40\" OriginX=\"10\" OriginY=\"40\" UnicodeString=\"A\"><Glyphs.Fill>"
            + Visual(Rect(0, 0, 10, 10, "#FFFF0000"), "0,0,10,10", "0,0,10,10", "Tile") + "</Glyphs.Fill></Glyphs>";
        using var r = TextPages.Render(body, 100, 50);

        Assert.IsTrue(r.InkCount() > 100, "the glyph is drawn");
        var red = 0;
        var other = 0;
        for (var y = 0; y < r.Height; y++)
        {
            for (var x = 0; x < r.Width; x++)
            {
                var c = r.At(x, y);
                if (c.R == 255 && c.G < 10 && c.B < 10) red++;
                else if (c.R < 250 || c.G < 250 || c.B < 250) other++;
            }
        }

        Assert.IsTrue(red > 100, "the glyph is red, the colour of the visual");
        Assert.IsTrue(other < red, "only the edges are of another colour");
    }

    [TestMethod]
    public void AVisualBrushAsAMask_ShowsTheElementWhereTheVisualIsOpaque()
    {
        var mask = Visual(Rect(0, 0, 50, 50), "0,0,100,50", "0,0,100,50", "None");
        using var r = Render(Masked(Rect(0, 0, 100, 50), mask));

        AssertGrey(r, 25, 25, 0, 2);
        AssertGrey(r, 75, 25, 255, 2);
    }

    [TestMethod]
    public void AVisualBrush_WithNothingToShow_DrawsNothing_WithoutComplaint()
    {
        using var empty = Render(TilePage(Visual(string.Empty, "0,0,10,10", "0,0,10,10", "Tile")));
        using var flat = Render(TilePage(Visual(Square(0, 0, 5, 5), "0,0,0,10", "0,0,10,10", "Tile")));

        Assert.AreEqual(0, empty.InkCount());
        Assert.AreEqual(0, flat.InkCount());
        Assert.AreEqual(0, empty.Diagnostics.Count);
        Assert.AreEqual(0, flat.Diagnostics.Count);
    }

    [TestMethod]
    public void AVisualBrushInsideAVisualBrush_Draws()
    {
        var inner = Filled(RectData(0, 0, 10, 10), Visual(Square(0, 0, 5, 5), "0,0,10,10", "0,0,10,10", "Tile"));
        using var r = Render(TilePage(Visual(inner, "0,0,10,10", "0,0,20,20", "Tile")));

        AssertGrey(r, 2, 2, 0); // the tile is twice the size: the 5 x 5 square became 10 x 10
        AssertGrey(r, 12, 2, 255);
        Assert.AreEqual(0, r.Diagnostics.Count);
    }

    [TestMethod]
    public void VisualBrushesNestedTooDeep_AreLeftOut_AndSaid()
    {
        var brush = Visual(Square(0, 0, 5, 5), "0,0,10,10", "0,0,10,10", "Tile");
        for (var i = 0; i < DrawingVisitor.MaxVisualBrushDepth + 2; i++)
        {
            brush = Visual(Filled(RectData(0, 0, 10, 10), brush), "0,0,10,10", "0,0,10,10", "Tile");
        }

        var watch = Stopwatch.StartNew();
        using var r = Render(TilePage(brush));

        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(20), "took " + watch.Elapsed);
        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.BrushNotDrawn));
    }

    [TestMethod]
    public void AVisualThatLeadsBackToItsBrush_IsLeftOut_AndTheDrawingEnds()
    {
        // a cycle cannot be written in markup (a resource is defined before it is used); a model built in code can have one
        var canvas = new XpsCanvasNode();
        var brush = new XpsVisualBrush { Visual = canvas, Viewbox = new XpsRect(0, 0, 10, 10), Viewport = new XpsRect(0, 0, 10, 10), TileMode = XpsTileMode.Tile };
        canvas.Children.Add(new XpsPathNode { Data = Geometry(0, 0, 10, 10), Fill = brush });
        var tree = SyntheticPages.Tree(100, 50);
        tree.Children.Add(new XpsPathNode { Data = Geometry(0, 0, 100, 50), Fill = brush });

        var diagnostics = new XpsRenderDiagnostics();
        using var bitmap = new Bitmap(100, 50);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            var package = SyntheticPages.Package(SyntheticPages.Tree(100, 50));
            var visitor = new DrawingVisitor(g, new RenderResources(package.Documents[0].Pages[0], new PackageCaches(package), true, true), 0, diagnostics, CancellationToken.None);
            visitor.DrawPage(tree, Affine.Identity);
        }

        Assert.IsTrue(diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.BrushNotDrawn), "the brush was not drawn inside itself");
    }

    private static XpsPathGeometry Geometry(double x, double y, double w, double h)
    {
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(x, y), IsClosed = true };
        figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(x + w, y), new XpsPoint(x + w, y + h), new XpsPoint(x, y + h) } });
        var geometry = new XpsPathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    [TestMethod]
    public void ATileTooLargeForTheDevice_IsDrawnAtALowerResolution_AndSaid()
    {
        // a transform that scales by 100,000 makes a tile of 0.1 x 0.05 units 10,000 x 5,000 pixels: more than a tile bitmap has (the page shows only its corner)
        var body = Canvas(Filled(RectData(0, 0, 0.1, 0.05), Visual(Square(0, 0, 0.5, 100), "0,0,100,100", "0,0,0.1,0.05", "None")), "RenderTransform=\"100000,0,0,100000,0,0\"");
        using var r = Render(body);

        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.BrushApproximated));
        AssertGrey(r, 25, 25, 0, 6);
        AssertGrey(r, 75, 25, 255, 6);
    }

    // ---- visual brushes on a vector target ---------------------------------------------------------------------------------------

    private static string RenderToSvg(string body, out XpsRenderDiagnostics diagnostics, double width = 100, double height = 50)
    {
        var package = Page(body, width, height);
        using var renderer = new XpsRenderer(package);
        diagnostics = new XpsRenderDiagnostics();
        var svg = new SvgImage((int)width, (int)height);
        using (var g = svg.CreateGraphics())
        {
            renderer.Render(g, 0, new RectangleF(0, 0, (float)width, (float)height), diagnostics);
        }

        using var stream = new MemoryStream();
        svg.Save(stream, ImageFormat.Svg);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static int Count(string text, string part)
    {
        var count = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    [TestMethod]
    public void OnAVectorTarget_ATiledVisualIsReplayedOncePerTile()
    {
        var svg = RenderToSvg(TilePage(Visual(Square(0, 0, 5, 5), "0,0,10,10", "0,0,10,10", "Tile"), "M 0,0 L 30,0 L 30,20 L 0,20 Z"), out var diagnostics);

        Assert.AreEqual(6, Count(svg, "M0 0L5 0L5 5L0 5Z"), "one square per tile, and no tile that only touches the shape");
        Assert.IsFalse(svg.Contains("<image"), "no bitmap");
        Assert.AreEqual(0, diagnostics.Count);
    }

    [TestMethod]
    public void OnAVectorTarget_ManyTilesFallBackToABitmap()
    {
        var svg = RenderToSvg(TilePage(Visual(Square(0, 0, 1, 1), "0,0,1,1", "0,0,1,1", "Tile")), out _);

        Assert.IsTrue(svg.Contains("<image"), "more than " + DrawingVisitor.MaxReplayTiles + " tiles are one bitmap, not " + Count(svg, "<path") + " paths");
        Assert.IsTrue(Count(svg, "<path") < DrawingVisitor.MaxReplayTiles);
    }

    [TestMethod]
    public void OnAVectorTarget_AGroupWithOpacity_IsAGroupWithOpacity()
    {
        var svg = RenderToSvg(Canvas(Rect(10, 10, 30, 30) + Rect(25, 25, 30, 20), "Opacity=\"0.5\""), out var diagnostics);

        Assert.AreEqual(1, Count(svg, "opacity=\"0.5\""), svg);
        Assert.AreEqual(0, diagnostics.Count);
    }

    // ---- bombs and limits --------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void LayersNestedBeyondTheLimit_AreDrawnWithoutThem_AndSaid()
    {
        var body = Rect(10, 10, 30, 30);
        for (var i = 0; i < 40; i++)
        {
            body = Canvas(body + Rect(5, 5, 4, 4), "Opacity=\"0.95\"");
        }

        var watch = Stopwatch.StartNew();
        using var r = Render(body);

        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(20), "took " + watch.Elapsed);
        Assert.IsTrue(HasCode(r, XpsRenderDiagnosticCodes.OpacityApproximated));
        Assert.IsTrue(r.InkCount() > 100, "the page is still drawn");
    }

    [TestMethod]
    public void ALayerPerElement_ForManyElements_StaysFast()
    {
        var body = new StringBuilder();
        for (var i = 0; i < 20_000; i++)
        {
            var x = i % 90;
            var y = (i / 90) % 40;
            body.Append("<Canvas Opacity=\"0.5\"><Path Data=\"" + RectData(x, y, 4, 4) + "\" Fill=\"" + Black + "\"/><Path Data=\"" + RectData(x + 2, y + 2, 4, 4) + "\" Fill=\"" + Black + "\"/></Canvas>");
        }

        var watch = Stopwatch.StartNew();
        using var r = Render(body.ToString());

        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(60), "took " + watch.Elapsed);
        Assert.IsTrue(r.InkCount() > 1000);
        Assert.IsFalse(HasCode(r, XpsRenderDiagnosticCodes.OpacityApproximated), "small layers do not spend the budget");
    }

    [TestMethod]
    public void ALayerMuchLargerThanThePage_CostsWhatThePageCosts()
    {
        var body = Canvas(Rect(-1_000_000, -1_000_000, 2_000_000, 2_000_000) + Rect(10, 10, 20, 20, "#FFFF0000"), "Opacity=\"0.5\"");
        var watch = Stopwatch.StartNew();
        using var r = Render(body);

        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "took " + watch.Elapsed);
        AssertGrey(r, 60, 25, 127);
    }

    [TestMethod]
    public void ManyLargeLayers_AreStoppedByThePixelBudget()
    {
        var body = new StringBuilder();
        for (var i = 0; i < 300; i++)
        {
            body.Append("<Canvas Opacity=\"0.5\"><Path Data=\"" + RectData(0, 0, 100, 50) + "\" Fill=\"" + Black + "\"/><Path Data=\"" + RectData(10, 10, 100, 50) + "\" Fill=\"" + Black + "\"/></Canvas>");
        }

        // a page of 5,000 pixels takes 10 layers of 500 pixels (a budget as small as that is set here, so that the test is quick)
        var package = Page(body.ToString());
        var tree = new Serialization.GraphicsReader.XpsGraphicsReader().ReadFixedPage(package, package.Documents[0].Pages[0]).Tree;
        var diagnostics = new XpsRenderDiagnostics();
        var budget = new LayerBudget { MaxPixels = 10 * 5000 };
        using var bitmap = new Bitmap(100, 50);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            var visitor = new DrawingVisitor(g, new RenderResources(package.Documents[0].Pages[0], new PackageCaches(package), true, true), 0, diagnostics, CancellationToken.None, budget);
            visitor.DrawPage(tree, Affine.Identity);
        }

        Assert.IsTrue(diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.OpacityApproximated), "the budget of pixels is spent");
        Assert.AreEqual(0, budget.Live, "no layer is left open");
        Assert.IsTrue(budget.Pixels <= 10 * 5000);
    }

    [TestMethod]
    public void AnElementWhoseClipLeavesNothing_IsNotDrawn_AndSpendsNoLayer()
    {
        var body = Canvas(Rect(10, 10, 30, 30) + Rect(20, 20, 30, 30), "Opacity=\"0.5\" Clip=\"" + RectData(200, 200, 10, 10) + "\"") + Rect(60, 10, 20, 20);
        using var r = Render(body);

        Assert.AreEqual(400, r.InkCount());
    }

    [TestMethod]
    public void TheCancellationOfARendering_EndsALayerThatIsOpen()
    {
        using var cts = new CancellationTokenSource();
        var body = new StringBuilder();
        body.Append("<Canvas Opacity=\"0.5\">");
        for (var i = 0; i < 2000; i++)
        {
            body.Append(Rect(i % 90, i % 40, 5, 5));
        }

        body.Append("</Canvas>");
        var package = Page(body.ToString());
        using var renderer = new XpsRenderer(package);
        cts.Cancel();

        Assert.ThrowsException<OperationCanceledException>(() => renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png), cts.Token));
    }
}
