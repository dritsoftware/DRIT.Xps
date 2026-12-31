using System.Diagnostics;
using System.Text;
using DRIT.Xps.Model;
using static DRIT.Xps.Rendering.UnitTests.ImagePages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// Gradient brushes against the formulas of section 18.3 of the standard: a pixel is sampled at its centre, so the expected colour of the pixel in column x of a
/// horizontal gradient is the colour at the offset (x + 0.5) / length. The page is 100 x 50 units at one pixel per unit.
/// </summary>
[TestClass]
public sealed class GradientTests
{
    private const string Whole = "M 0,0 L 100,0 L 100,50 L 0,50 Z";

    private static string Stops(params (string Color, double Offset)[] stops) =>
        string.Concat(stops.Select(s => "<GradientStop Color=\"" + s.Color + "\" Offset=\"" + TextPages.Number(s.Offset) + "\"/>"));

    private static string Linear(string start, string end, string stops, string attributes = "") =>
        "<LinearGradientBrush MappingMode=\"Absolute\" StartPoint=\"" + start + "\" EndPoint=\"" + end + "\" " + attributes + "><LinearGradientBrush.GradientStops>" + stops + "</LinearGradientBrush.GradientStops></LinearGradientBrush>";

    private static string Radial(string center, double rx, double ry, string origin, string stops, string attributes = "") =>
        "<RadialGradientBrush MappingMode=\"Absolute\" Center=\"" + center + "\" RadiusX=\"" + TextPages.Number(rx) + "\" RadiusY=\"" + TextPages.Number(ry) + "\" GradientOrigin=\"" + origin + "\" "
        + attributes + "><RadialGradientBrush.GradientStops>" + stops + "</RadialGradientBrush.GradientStops></RadialGradientBrush>";

    private static Rendered Fill(string brush, string data = Whole, double width = 100, double height = 50, string pathAttributes = "") =>
        Rendered.Page(Page("<Path Data=\"" + data + "\" " + pathAttributes + "><Path.Fill>" + brush + "</Path.Fill></Path>", width, height, (DefaultPart, FourColours(), "image/png")), (int)width);

    private static (double R, double G, double B) RedToBlue(double t) => (255 * (1 - t), 0, 255 * t);

    private static void AssertAt(Rendered r, int x, int y, (double R, double G, double B) expected, double tolerance = 2.6)
    {
        var c = r.At(x, y);
        Assert.IsTrue(
            Math.Abs(c.R - expected.R) <= tolerance && Math.Abs(c.G - expected.G) <= tolerance && Math.Abs(c.B - expected.B) <= tolerance,
            "pixel " + x + "," + y + " is " + c.R + "," + c.G + "," + c.B + ", expected " + expected.R.ToString("0.0") + "," + expected.G.ToString("0.0") + "," + expected.B.ToString("0.0"));
    }

    private const string RedBlue = "#FFFF0000";
    private const string BlueColor = "#FF0000FF";

    private static string TwoStops => Stops((RedBlue, 0), (BlueColor, 1));

    // ---- linear ---------------------------------------------------------------------------------------

    [TestMethod]
    public void Linear_IsTheColourAtTheOffsetOfEachPixelCentre()
    {
        using var r = Fill(Linear("0,0", "100,0", TwoStops));

        foreach (var x in new[] { 0, 10, 24, 49, 50, 75, 99 })
        {
            AssertAt(r, x, 25, RedToBlue((x + 0.5) / 100));
        }

        Assert.AreEqual(0, r.Diagnostics.Count);
    }

    [TestMethod]
    public void Linear_IsConstantAcrossTheLine()
    {
        using var r = Fill(Linear("0,0", "100,0", TwoStops));

        Assert.AreEqual(r.At(40, 2), r.At(40, 47));
    }

    [TestMethod]
    public void Linear_Pad_FillsBeforeTheStartAndAfterTheEndWithTheEndColours()
    {
        using var r = Fill(Linear("20,0", "80,0", TwoStops, "SpreadMethod=\"Pad\""));

        AssertAt(r, 5, 25, RedToBlue(0));
        AssertAt(r, 19, 25, RedToBlue(0), 5);
        AssertAt(r, 95, 25, RedToBlue(1));
        AssertAt(r, 50, 25, RedToBlue(0.5), 3);
    }

    [TestMethod]
    public void Linear_Repeat_StartsAgainAtTheEnd()
    {
        using var r = Fill(Linear("40,0", "60,0", TwoStops, "SpreadMethod=\"Repeat\""));

        foreach (var x in new[] { 3, 12, 41, 55, 63, 77, 95 })
        {
            var t = (x + 0.5 - 40) / 20;
            AssertAt(r, x, 25, RedToBlue(t - Math.Floor(t)), 3);
        }
    }

    [TestMethod]
    public void Linear_Reflect_RunsBackAtTheEnd()
    {
        using var r = Fill(Linear("40,0", "60,0", TwoStops, "SpreadMethod=\"Reflect\""));

        foreach (var x in new[] { 3, 12, 41, 55, 63, 77, 95 })
        {
            var t = Math.Abs((x + 0.5 - 40) / 20) % 2;
            AssertAt(r, x, 25, RedToBlue(t > 1 ? 2 - t : t), 3);
        }
    }

    [TestMethod]
    public void Linear_Diagonal_ProjectsEachPixelOntoTheLine()
    {
        using var r = Fill(Linear("0,0", "100,50", TwoStops));

        foreach (var (x, y) in new[] { (10, 5), (50, 25), (80, 10), (30, 40), (90, 45) })
        {
            var t = ((x + 0.5) * 100 + (y + 0.5) * 50) / (100.0 * 100 + 50 * 50);
            AssertAt(r, x, y, RedToBlue(Math.Min(1, Math.Max(0, t))), 3);
        }
    }

    [TestMethod]
    public void Linear_StartAndEndTheSame_IsTheLastColour()
    {
        using var r = Fill(Linear("50,25", "50,25", TwoStops));

        AssertAt(r, 10, 10, RedToBlue(1));
        AssertAt(r, 90, 40, RedToBlue(1));
    }

    // ---- stops ----------------------------------------------------------------------------------------

    [TestMethod]
    public void ThreeStops_BlendBetweenTheClosestEnclosingOnes()
    {
        using var r = Fill(Linear("0,0", "100,0", Stops((RedBlue, 0), ("#FF00FF00", 0.5), (BlueColor, 1))));

        AssertAt(r, 24, 25, (255 * 0.5 + 0 * 0.5, 255 * 0.5 + 0, 0), 3); // t = 0.245: 49% of the way from red to green
        AssertAt(r, 49, 25, (255 * 0.01, 255 * 0.99, 0), 3);
        AssertAt(r, 75, 25, (0, 255 * 0.495, 255 * 0.505), 3);
    }

    [TestMethod]
    public void StopsInAnyOrder_AreSortedByOffset()
    {
        using var sorted = Fill(Linear("0,0", "100,0", Stops((RedBlue, 0), ("#FF00FF00", 0.5), (BlueColor, 1))));
        using var shuffled = Fill(Linear("0,0", "100,0", Stops((BlueColor, 1), (RedBlue, 0), ("#FF00FF00", 0.5))));

        for (var x = 0; x < 100; x += 7)
        {
            Assert.AreEqual(sorted.At(x, 10), shuffled.At(x, 10), "column " + x);
        }
    }

    [TestMethod]
    public void TwoStopsAtTheSameOffset_MakeAHardEdge()
    {
        using var r = Fill(Linear("0,0", "100,0", Stops((RedBlue, 0), (RedBlue, 0.5), (BlueColor, 0.5), (BlueColor, 1))));

        AssertAt(r, 48, 25, RedToBlue(0), 3);
        AssertAt(r, 51, 25, RedToBlue(1), 3);
    }

    [TestMethod]
    public void MoreThanTwoStopsAtOneOffset_KeepOnlyTheFirstAndTheLast()
    {
        // red 0, green 0.5, yellow 0.5, blue 0.5, white 1: the yellow and the blue... only green (first) and blue (last) stay at 0.5
        using var r = Fill(Linear("0,0", "100,0", Stops((RedBlue, 0), ("#FF00FF00", 0.5), ("#FFFFFF00", 0.5), (BlueColor, 0.5), ("#FFFFFFFF", 1))));

        AssertAt(r, 40, 25, (255 * 0.2, 255 * 0.8, 0), 4); // t = 0.405 of the way to 0.5: green end
        AssertAt(r, 60, 25, (255 * 0.2, 255 * 0.2, 255), 4); // from blue (0.5) towards white (1)
    }

    [TestMethod]
    public void StopsBeyondZeroAndOne_AreReplacedByInterpolatedOnesAtTheEnds()
    {
        // red at -0.5, green at 0.5, blue at 1.5: at 0 the colour is half way from red to green; at 1 half way from green to blue
        using var r = Fill(Linear("0,0", "100,0", Stops((RedBlue, -0.5), ("#FF00FF00", 0.5), (BlueColor, 1.5))));

        AssertAt(r, 0, 25, (127.5, 127.5, 0), 3);
        AssertAt(r, 99, 25, (0, 127.5, 127.5), 3);
        AssertAt(r, 49, 25, (0, 255, 0), 4);
    }

    [TestMethod]
    public void StopsThatDoNotReachTheEnds_ExtendTheirEndColours()
    {
        using var r = Fill(Linear("0,0", "100,0", Stops((RedBlue, 0.3), (BlueColor, 0.7))));

        AssertAt(r, 10, 25, RedToBlue(0));
        AssertAt(r, 90, 25, RedToBlue(1));
        AssertAt(r, 49, 25, RedToBlue((0.495 - 0.3) / 0.4), 3);
    }

    [TestMethod]
    public void OneStop_IsASolidColour()
    {
        using var r = Fill(Linear("0,0", "100,0", Stops(("#FF00AA00", 0.4))));

        AssertAt(r, 5, 25, (0, 170, 0));
        AssertAt(r, 95, 25, (0, 170, 0));
    }

    [TestMethod]
    public void NoStops_DrawNothing_AndDoNotThrow()
    {
        using var r = Fill(Linear("0,0", "100,0", string.Empty));

        Assert.IsNull(r.InkBounds());
    }

    // ---- colour blending ---------------------------------------------------------------------------

    [TestMethod]
    public void SRgbInterpolation_BlendsTheEncodedValues()
    {
        using var r = Fill(Linear("0,0", "100,0", Stops(("#FF000000", 0), ("#FFFFFFFF", 1))));

        AssertAt(r, 49, 25, (127.5, 127.5, 127.5), 3);
    }

    [TestMethod]
    public void ScRgbInterpolation_BlendsTheLinearValues_ThenEncodes()
    {
        using var r = Fill(Linear("0,0", "100,0", Stops(("#FF000000", 0), ("#FFFFFFFF", 1)), "ColorInterpolationMode=\"ScRgbLinearInterpolation\""));

        // half way in linear light is 0.5 linear, which is 188 in sRGB
        AssertAt(r, 49, 25, (188, 188, 188), 3);
    }

    [TestMethod]
    public void ScRgbStops_AreConvertedToSRgbForDisplay()
    {
        using var r = Fill(Linear("0,0", "100,0", Stops(("sc#1,0.5,0.5,0.5", 0), ("sc#1,0.5,0.5,0.5", 1))));

        AssertAt(r, 50, 25, (188, 188, 188), 2);
    }

    [TestMethod]
    public void ASolidScRgbColour_IsEncodedWithTheSRgbCurve()
    {
        using var r = Rendered.Page(Page("<Path Data=\"" + Whole + "\" Fill=\"sc#1,0.5,0.5,0.5\"/>"), 100);

        AssertAt(r, 50, 25, (188, 188, 188), 1);
    }

    [TestMethod]
    public void Alpha_IsBlendedLinearlyAlongWithTheColour()
    {
        // opaque red to transparent blue: half way the colour is purple at half alpha, over white
        using var r = Fill(Linear("0,0", "100,0", Stops((RedBlue, 0), ("#000000FF", 1))));

        var c = r.At(49, 25);
        var t = 0.495;
        var alpha = 1 - t;
        var red = 255 * (1 - t);
        var blue = 255 * t;
        Assert.AreEqual(red * alpha + 255 * (1 - alpha), c.R, 3);
        Assert.AreEqual(0 * alpha + 255 * (1 - alpha), c.G, 3);
        Assert.AreEqual(blue * alpha + 255 * (1 - alpha), c.B, 3);
    }

    [TestMethod]
    public void BrushOpacity_ScalesTheAlpha()
    {
        using var r = Fill(Linear("0,0", "100,0", Stops((RedBlue, 0), (RedBlue, 1)), "Opacity=\"0.5\""));

        AssertAt(r, 50, 25, (255, 127.5, 127.5), 3);
    }

    [TestMethod]
    public void ElementOpacity_ScalesTheAlpha()
    {
        using var r = Rendered.Page(Page("<Canvas Opacity=\"0.5\"><Path Data=\"" + Whole + "\"><Path.Fill>" + Linear("0,0", "100,0", Stops((RedBlue, 0), (RedBlue, 1))) + "</Path.Fill></Path></Canvas>"), 100);

        AssertAt(r, 50, 25, (255, 127.5, 127.5), 3);
    }

    // ---- radial ---------------------------------------------------------------------------------------

    private static (double R, double G, double B) Ramp(double t) => RedToBlue(Math.Min(1, Math.Max(0, t)));

    [TestMethod]
    public void Radial_ColoursByTheRadiusOfTheSmallestEllipseThatContainsThePixel()
    {
        using var r = Fill(Radial("50,25", 40, 40, "50,25", TwoStops));

        AssertAt(r, 50, 25, Ramp(Math.Sqrt(0.5 * 0.5 * 2) / 40), 4);
        foreach (var (x, y) in new[] { (60, 25), (50, 5), (70, 25), (30, 25), (80, 25), (50, 45) })
        {
            var d = Math.Sqrt((x + 0.5 - 50) * (x + 0.5 - 50) + (y + 0.5 - 25) * (y + 0.5 - 25));
            AssertAt(r, x, y, Ramp(d / 40), 3);
        }

        AssertAt(r, 95, 25, Ramp(1)); // beyond the circumference: the last colour (Pad)
    }

    [TestMethod]
    public void Radial_WithDifferentRadii_IsAnEllipse()
    {
        using var r = Fill(Radial("50,25", 40, 20, "50,25", TwoStops));

        AssertAt(r, 70, 25, Ramp(20.5 / 40), 3);
        AssertAt(r, 50, 35, Ramp(10.5 / 20), 3);
        AssertAt(r, 50, 45, Ramp(20.5 / 20), 3);
    }

    // The smallest t at which the point lies inside the ellipse of that t (centre and radii interpolated from the origin), found by walking t: an oracle that does
    // not use the formula of the sampler.
    private static double SmallestT(double px, double py, (double X, double Y) origin, (double X, double Y) center, double rx, double ry)
    {
        for (var i = 0; i <= 20000; i++)
        {
            var t = i / 20000.0;
            var cx = origin.X + (center.X - origin.X) * t;
            var cy = origin.Y + (center.Y - origin.Y) * t;
            var u = rx * t == 0 ? double.PositiveInfinity : (px - cx) / (rx * t);
            var v = ry * t == 0 ? double.PositiveInfinity : (py - cy) / (ry * t);
            if (u * u + v * v <= 1)
            {
                return t;
            }
        }

        return double.NaN; // outside
    }

    [TestMethod]
    public void Radial_FocalOriginInsideTheEllipse_MatchesTheDefinition()
    {
        using var r = Fill(Radial("50,25", 40, 40, "30,20", TwoStops));

        AssertAt(r, 30, 20, Ramp(0.0), 8); // at the origin: the first colour
        foreach (var (x, y) in new[] { (50, 25), (70, 25), (20, 40), (45, 5), (85, 30), (30, 30), (10, 20) })
        {
            var t = SmallestT(x + 0.5, y + 0.5, (30, 20), (50, 25), 40, 40);
            AssertAt(r, x, y, Ramp(t), 3);
        }
    }

    [TestMethod]
    public void Radial_OriginOutsideTheEllipse_IsACone_AndTheOutsideIsTheLastColour()
    {
        // centre 50,25 radius 12, origin at 95,25: the gradient fills a cone from the origin to the circle
        using var r = Fill(Radial("50,25", 12, 12, "95,25", TwoStops));

        var inside = 0;
        foreach (var (x, y) in new[] { (55, 25), (60, 25), (50, 25), (70, 25), (80, 25), (62, 22), (45, 20), (40, 25) })
        {
            var t = SmallestT(x + 0.5, y + 0.5, (95, 25), (50, 25), 12, 12);
            if (double.IsNaN(t))
            {
                AssertAt(r, x, y, Ramp(1), 3);
                continue;
            }

            inside++;
            AssertAt(r, x, y, Ramp(t), 4);
        }

        Assert.IsTrue(inside >= 3, "points were inside the cone: " + inside);
        AssertAt(r, 20, 5, Ramp(1)); // outside the cone altogether
        AssertAt(r, 70, 5, Ramp(1));
    }

    [TestMethod]
    public void Radial_OriginOnTheEllipse_IsDefined()
    {
        using var r = Fill(Radial("50,25", 40, 40, "90,25", TwoStops));

        foreach (var (x, y) in new[] { (60, 25), (50, 25), (20, 25), (80, 20) })
        {
            var t = SmallestT(x + 0.5, y + 0.5, (90, 25), (50, 25), 40, 40);
            AssertAt(r, x, y, double.IsNaN(t) ? Ramp(1) : Ramp(t), 4);
        }
    }

    [TestMethod]
    public void Radial_Repeat_StartsAgainAtEachRadius()
    {
        using var r = Fill(Radial("50,25", 10, 10, "50,25", TwoStops, "SpreadMethod=\"Repeat\""));

        foreach (var x in new[] { 52, 58, 62, 70, 84 })
        {
            var t = (x + 0.5 - 50) / 10;
            AssertAt(r, x, 25, Ramp(t - Math.Floor(t)), 4);
        }
    }

    [TestMethod]
    public void Radial_Reflect_RunsBackAtEachRadius()
    {
        using var r = Fill(Radial("50,25", 10, 10, "50,25", TwoStops, "SpreadMethod=\"Reflect\""));

        foreach (var x in new[] { 52, 58, 62, 70, 84 })
        {
            var t = (x + 0.5 - 50) / 10 % 2;
            AssertAt(r, x, 25, Ramp(t > 1 ? 2 - t : t), 4);
        }
    }

    [TestMethod]
    public void Radial_WithoutRadius_IsTheLastColour()
    {
        using var r = Fill(Radial("50,25", 0, 10, "50,25", TwoStops));

        AssertAt(r, 30, 25, Ramp(1));
    }

    // ---- transforms, shapes -----------------------------------------------------------------------

    [TestMethod]
    public void BrushTransform_TurnsTheGradient()
    {
        // a quarter turn: x' = -y, y' = x, so the gradient that ran along x (0..100) now runs along y
        using var r = Fill(Linear("0,0", "100,0", TwoStops, "Transform=\"0,1,-1,0,0,0\""), "M -100,0 L 100,0 L 100,100 L -100,100 Z", 100, 50);

        AssertAt(r, 10, 10, Ramp(10.5 / 100), 3);
        AssertAt(r, 80, 40, Ramp(40.5 / 100), 3);
    }

    [TestMethod]
    public void BrushTransform_Translation_MovesTheGradient()
    {
        using var r = Fill(Linear("0,0", "40,0", TwoStops, "Transform=\"1,0,0,1,30,0\""));

        AssertAt(r, 20, 25, Ramp(0));
        AssertAt(r, 50, 25, Ramp((50.5 - 30) / 40), 3);
        AssertAt(r, 90, 25, Ramp(1));
    }

    [TestMethod]
    public void ElementTransform_AppliesToTheGradient()
    {
        var body = "<Canvas RenderTransform=\"2,0,0,2,0,0\"><Path Data=\"M 0,0 L 50,0 L 50,25 L 0,25 Z\"><Path.Fill>" + Linear("0,0", "50,0", TwoStops) + "</Path.Fill></Path></Canvas>";
        using var r = Rendered.Page(Page(body), 100);

        AssertAt(r, 49, 25, Ramp(49.5 / 100), 3);
        AssertAt(r, 90, 40, Ramp(90.5 / 100), 3);
    }

    [TestMethod]
    public void TheShape_ClipsTheGradient_WithSmoothEdges()
    {
        using var r = Fill(Linear("0,0", "100,0", TwoStops), "M 20,5 L 80,5 L 50,45 Z");

        Assert.IsTrue(r.IsWhite(10, 25));
        Assert.IsFalse(r.IsWhite(50, 20));
        var edge = r.At(35, 25); // a pixel on the slanted edge: blended with the page, neither the gradient nor white
        Assert.IsTrue(edge.G is > 20 and < 235, edge.ToString());
    }

    [TestMethod]
    public void StrokeWithAGradient_ColoursTheStroke()
    {
        var body = "<Path Data=\"M 10,25 L 90,25\" StrokeThickness=\"10\"><Path.Stroke>" + Linear("10,0", "90,0", TwoStops) + "</Path.Stroke></Path>";
        using var r = Rendered.Page(Page(body), 100);

        Assert.AreEqual((10, 20, 89, 29), r.InkBounds());
        AssertAt(r, 50, 25, Ramp(0.5), 4);
    }

    [TestMethod]
    public void GlyphRunFilledWithAGradient_IsColouredByIt()
    {
        var body = "<Glyphs FontUri=\"" + TextPages.DefaultFontPart + "\" FontRenderingEmSize=\"100\" OriginX=\"50\" OriginY=\"150\" UnicodeString=\"A\"><Glyphs.Fill>"
            + Linear("60,0", "140,0", TwoStops) + "</Glyphs.Fill></Glyphs>";
        var package = Page(body, 400, 200);
        TextPages.AddObfuscated(package, package.Documents[0].Pages[0], TextPages.DefaultFontPart, TextPages.FontFile("XpsBox.ttf"));
        using var r = Rendered.Page(package, 400);

        AssertAt(r, 62, 120, Ramp(0.0 + 2.5 / 80), 4);
        AssertAt(r, 137, 120, Ramp(77.5 / 80), 4);
        Assert.AreEqual((60, 80, 139, 149), r.InkBounds());
    }

    [TestMethod]
    public void EveryFillOfAPage_CanBeAGradient_WithNothingReported()
    {
        var body = new StringBuilder();
        for (var i = 0; i < 4; i++)
        {
            body.Append("<Path Data=\"" + RectData(i * 25, 0, 25, 50) + "\"><Path.Fill>" + Linear(i * 25 + ",0", (i + 1) * 25 + ",0", TwoStops) + "</Path.Fill></Path>");
        }

        using var r = Rendered.Page(Page(body.ToString()), 100);

        Assert.AreEqual(0, r.Diagnostics.Count);
        AssertAt(r, 1, 25, Ramp(1.5 / 25), 3);
        AssertAt(r, 26, 25, Ramp(1.5 / 25), 3);
    }

    // ---- limits ----------------------------------------------------------------------------------------

    [TestMethod]
    public void AThousandStops_AreFine()
    {
        var random = new Random(1);
        var stops = Enumerable.Range(0, 20_000).Select(i => ("#FF" + random.Next(0x1000000).ToString("X6"), random.NextDouble())).ToArray();
        var watch = Stopwatch.StartNew();
        using var r = Fill(Linear("0,0", "100,0", Stops(stops)));

        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(20), "took " + watch.Elapsed);
        Assert.IsNotNull(r.InkBounds());
    }

    [TestMethod]
    public void HugeAndTinyGeometry_Finishes()
    {
        using var huge = Fill(Linear("-1e9,0", "1e9,0", TwoStops));
        using var tiny = Fill(Linear("0,0", "0.000001,0", TwoStops));
        using var radialHuge = Fill(Radial("0,0", 1e12, 1e12, "5,5", TwoStops));

        AssertAt(huge, 50, 25, Ramp(0.5), 3);
        AssertAt(tiny, 50, 25, Ramp(1));
        Assert.IsNotNull(radialHuge.InkBounds());
    }

    [TestMethod]
    public void ANonInvertibleBrushTransform_DrawsNothing_AndDoesNotThrow()
    {
        using var r = Fill(Linear("0,0", "100,0", TwoStops, "Transform=\"0,0,0,0,0,0\""));

        Assert.IsNull(r.InkBounds());
    }

    [TestMethod]
    public void APageOfOneGradient_At150Dpi_RendersInReasonableTime()
    {
        var package = Page("<Path Data=\"M 0,0 L 794,0 L 794,1123 L 0,1123 Z\"><Path.Fill>" + Radial("400,500", 600, 600, "300,400", Stops((RedBlue, 0), ("#FFFFFF00", 0.5), (BlueColor, 1))) + "</Path.Fill></Path>", 794, 1123);
        using var renderer = new XpsRenderer(package);
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 1240 };

        var watch = Stopwatch.StartNew();
        renderer.RenderToImage(options);
        watch.Stop();
        Console.WriteLine("A4 page of one radial gradient, 150 dpi: " + watch.Elapsed);

        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(15), "took " + watch.Elapsed);
    }

    [TestMethod]
    public void Cancellation_StopsAGradientPage()
    {
        var package = Page("<Path Data=\"" + Whole + "\"><Path.Fill>" + Linear("0,0", "100,0", TwoStops) + "</Path.Fill></Path>");
        using var renderer = new XpsRenderer(package);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsExceptionAsync<OperationCanceledException>(() => renderer.RenderToImageAsync(new XpsImageSaveOptions(XpsImageSaveFormat.Png), cts.Token)).GetAwaiter().GetResult();
    }
}
