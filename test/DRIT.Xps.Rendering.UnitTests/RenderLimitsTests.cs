using System.Diagnostics;
using System.Text;
using DRIT.Xps.Model;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>Hostile pages: the renderer finishes in reasonable time, does not crash, and says what it left out.</summary>
[TestClass]
public sealed class RenderLimitsTests
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(20);

    private static Rendered RenderWithin(string body, double width = 100, double height = 50, int pixels = 200)
    {
        var package = PackageFromXml(PageXml(body, width, height), width, height);
        var watch = Stopwatch.StartNew();
        var rendered = Rendered.Page(package, pixels);
        Assert.IsTrue(watch.Elapsed < Budget, "took " + watch.Elapsed);
        return rendered;
    }

    private const string Black = "Fill=\"#FF000000\"";

    [TestMethod]
    public void CoordinatesBeyondWhatCanBeDrawn_AreSkippedAndReported_AndTheRestIsDrawn()
    {
        using var r = RenderWithin(
            "<Path Data=\"M 0,0 L 1e30,0 L 0,10 Z\" " + Black + "/>"
            + "<Path Data=\"M 10,10 L 50,10 L 50,40 L 10,40 Z\" " + Black + "/>");

        Assert.IsTrue(r.Diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.ElementSkipped));
        Assert.IsTrue(r.Is(60, 50, 0, 0, 0), "the second path is drawn");
    }

    [TestMethod]
    public void TransformWithHugeValues_SkipsTheElement()
    {
        using var r = RenderWithin(
            "<Path Data=\"M 0,0 L 10,0 L 10,10 Z\" RenderTransform=\"1e12,0,0,1e12,0,0\" " + Black + "/>"
            + "<Path Data=\"M 10,10 L 50,10 L 50,40 L 10,40 Z\" " + Black + "/>");

        Assert.IsTrue(r.Diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.ElementSkipped));
        Assert.IsTrue(r.Is(60, 50, 0, 0, 0));
    }

    [TestMethod]
    public void VeryLargeScale_WithinTheLimit_FinishesQuickly()
    {
        using var r = RenderWithin("<Path Data=\"M 0,0 L 10,0 L 10,10 Z\" RenderTransform=\"1e8,0,0,1e8,-1e8,-1e8\" " + Black + "/>");

        Assert.IsTrue(r.Width == 200);
    }

    [TestMethod]
    public void ThicknessOfAThousandMillionUnits_FinishesQuickly()
    {
        using var r = RenderWithin("<Path Data=\"M 10,10 L 90,40\" Stroke=\"#FF000000\" StrokeThickness=\"1e9\"/>");

        Assert.IsTrue(r.Is(100, 50, 0, 0, 0), "the stroke covers the page");
    }

    [TestMethod]
    public void DashPatternThatWouldMakeMillionsOfDashes_IsDrawnSolid()
    {
        using var r = RenderWithin("<Path Data=\"M 0,25 L 1e6,25\" Stroke=\"#FF000000\" StrokeThickness=\"2\" StrokeDashArray=\"0.01 0.01\"/>");

        Assert.IsTrue(r.Diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.StrokeApproximated));
        Assert.IsTrue(r.Is(100, 50, 0, 0, 0, 20));
    }

    [TestMethod]
    public void HugeCircleRadius_Finishes()
    {
        using var r = RenderWithin("<Path Data=\"M 0,25 A 1e9,1e9 0 0 1 100,25\" Stroke=\"#FF000000\" StrokeThickness=\"2\"/>");

        Assert.IsTrue(r.Width == 200);
    }

    [TestMethod]
    public void ArcSegmentsWithEveryDegenerateParameter_DoNotThrow()
    {
        var body = new StringBuilder();
        foreach (var arc in new[] { "0,0 0 0 1 50,25", "10,0 0 0 1 50,25", "-5,-5 0 1 0 50,25", "1e-12,1e-12 45 1 1 50,25", "20,20 0 0 1 10,25", "1e300,1 0 0 1 50,25" })
        {
            body.Append("<Path Data=\"M 10,25 A " + arc + "\" Stroke=\"#FF000000\" StrokeThickness=\"2\"/>");
        }

        using var r = RenderWithin(body.ToString());

        Assert.IsTrue(r.Width == 200);
    }

    [TestMethod]
    public void ThousandsOfPaths_RenderInReasonableTime()
    {
        var body = new StringBuilder();
        for (var i = 0; i < 5000; i++)
        {
            var x = i % 100;
            var y = i / 100 % 50;
            body.Append("<Path Data=\"M " + x + "," + y + " L " + (x + 1) + "," + y + " L " + (x + 1) + "," + (y + 1) + " Z\" Fill=\"#80000000\" Stroke=\"#FF0000FF\" StrokeThickness=\"0.2\"/>");
        }

        var watch = Stopwatch.StartNew();
        using var r = RenderWithin(body.ToString(), pixels: 400);

        Assert.IsTrue(r.InkCount() > 1000);
        Console.WriteLine("5000 paths: " + watch.Elapsed);
    }

    [TestMethod]
    public void DeeplyNestedCanvases_WithClipsAndTransforms_Finish()
    {
        var body = new StringBuilder();
        for (var i = 0; i < 200; i++)
        {
            body.Append("<Canvas RenderTransform=\"1,0,0,1,0.1,0.1\"><Canvas.Clip><PathGeometry Figures=\"M 0,0 L 100,0 L 100,50 L 0,50 Z\"/></Canvas.Clip>");
        }

        body.Append("<Path Data=\"M 10,10 L 50,10 L 50,40 L 10,40 Z\" " + Black + "/>");
        for (var i = 0; i < 200; i++)
        {
            body.Append("</Canvas>");
        }

        using var r = RenderWithin(body.ToString());

        // 200 translations of 0.1 move the rectangle by 20 units: it is at 30..70 x 30..60, which is device 60..140 x 60..120
        Assert.IsTrue(r.Is(100, 80, 0, 0, 0, 10));
        Assert.IsTrue(r.IsWhite(40, 40));
    }

    [TestMethod]
    public void NestingBeyondTheLimit_IsRefusedByTheReader_NotACrash()
    {
        var body = new StringBuilder();
        for (var i = 0; i < 300; i++)
        {
            body.Append("<Canvas>");
        }

        for (var i = 0; i < 300; i++)
        {
            body.Append("</Canvas>");
        }

        var package = PackageFromXml(PageXml(body.ToString()));

        Assert.ThrowsException<InvalidDataException>(() => Rendered.Page(package, 100));
    }

    [TestMethod]
    public void PathDataThatIsNotPathData_DoesNotStopThePage()
    {
        using var r = RenderWithin(
            "<Path Data=\"M 5 5 L L L 9,\" " + Black + "/>"
            + "<Path Data=\"zzzz\" " + Black + "/>"
            + "<Path Data=\"M 10,10 L 50,10 L 50,40 L 10,40 Z\" " + Black + "/>");

        Assert.IsTrue(r.Is(60, 50, 0, 0, 0));
    }

    [TestMethod]
    public void ClipThatIsAHugeShape_Finishes()
    {
        using var r = RenderWithin(
            "<Canvas><Canvas.Clip><PathGeometry Figures=\"M -1e8,-1e8 L 1e8,-1e8 L 1e8,1e8 L -1e8,1e8 Z\"/></Canvas.Clip>"
            + "<Path Data=\"M 10,10 L 50,10 L 50,40 L 10,40 Z\" " + Black + "/></Canvas>");

        Assert.IsTrue(r.Is(60, 50, 0, 0, 0));
    }
}
