using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Drawing.Pens;
using DRIT.Drawing.Vector;
using DRIT.Drawing.Vector.Commands;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Rendering.Conversion;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;
using DrawingColor = DRIT.Drawing.Colors.Color;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>How the gradient and hatch brushes of a vector scene become XPS brushes, and what they look like when the page is drawn.</summary>
[TestClass]
public sealed class BrushToXpsTests
{
    private static readonly DrawingColor Red = DrawingColor.FromArgb(255, 255, 0, 0);
    private static readonly DrawingColor Blue = DrawingColor.FromArgb(255, 0, 0, 255);
    private static readonly DrawingColor Green = DrawingColor.FromArgb(255, 0, 255, 0);

    private static GraphicsPath Box(float x, float y, float width, float height)
    {
        var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(x, y, width, height));
        return path;
    }

    private static VectorScene Scene(int width, int height, params DrawingCommand[] commands)
    {
        var scene = new VectorScene { Width = width, Height = height };
        scene.Commands.AddRange(commands);
        return scene;
    }

    private static XpsPackage Convert(VectorScene scene, out XpsFixedPageVisualTree tree, out ConversionLog log)
    {
        log = new ConversionLog();
        var resources = new SceneResources();
        tree = XpsSceneWriter.Write(scene, scene.Width, scene.Height, log, resources);
        var package = Package(tree);
        foreach (var part in resources.Parts())
        {
            AddResource(package, package.Documents[0].Pages[0], part.PartName, part.ContentType, part.Data);
        }

        return package;
    }

    private static T OnlyFill<T>(XpsFixedPageVisualTree tree)
        where T : XpsBrush => (T)((XpsPathNode)tree.Children.Single()).Fill!;

    private static Bitmap Raster(int width, int height, Brush brush)
    {
        var bitmap = new Bitmap(width, height);
        using var graphics = DRIT.Drawing.Graphics.FromImage(bitmap);
        graphics.Clear(DrawingColor.White);
        graphics.FillRectangle(brush, new Rectangle(0, 0, width, height));
        return bitmap;
    }

    // the mean difference of the colours of two pictures of the same size, per channel
    private static double Difference(Rendered page, Bitmap raster)
    {
        double total = 0;
        for (var y = 0; y < raster.Height; y++)
        {
            for (var x = 0; x < raster.Width; x++)
            {
                var a = page.At(x, y);
                var b = raster.GetPixel(x, y);
                total += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
            }
        }

        return total / (raster.Width * raster.Height * 3.0);
    }

    [TestMethod]
    public void LinearGradient_IsALinearGradientBrushWithItsPointsAndColours()
    {
        using var brush = new LinearGradientBrush(new PointF(10, 0), new PointF(90, 0), Red, Blue);

        Convert(Scene(100, 20, new FillPathCommand(brush, Box(0, 0, 100, 20), FillMode.Winding)), out var tree, out var log);

        var fill = OnlyFill<XpsLinearGradientBrush>(tree);
        Assert.AreEqual(0, log.ToList().Count);
        Assert.AreEqual(new XpsPoint(10, 0), fill.StartPoint);
        Assert.AreEqual(new XpsPoint(90, 0), fill.EndPoint);
        Assert.AreEqual(XpsBrushMappingMode.Absolute, fill.MappingMode);
        Assert.AreEqual(2, fill.GradientStops.Count);
        Assert.AreEqual(0.0, fill.GradientStops[0].Offset);
        Assert.AreEqual(1.0, fill.GradientStops[1].Offset);
    }

    [TestMethod]
    public void RenderedLinearGradient_ShowsWhatTheLibraryDraws()
    {
        using var brush = new LinearGradientBrush(new PointF(10, 0), new PointF(90, 0), Red, Blue);
        var package = Convert(Scene(100, 20, new FillPathCommand(brush, Box(0, 0, 100, 20), FillMode.Winding)), out _, out _);

        using var page = Rendered.Page(package, 100);
        using var raster = Raster(100, 20, brush);

        Assert.IsTrue(Difference(page, raster) < 4, "mean difference " + Difference(page, raster));
    }

    [TestMethod]
    public void LinearGradient_WrapModesAreTheSpreadMethods()
    {
        foreach (var (wrap, spread) in new[] { (WrapMode.Tile, XpsSpreadMethod.Repeat), (WrapMode.TileFlipX, XpsSpreadMethod.Reflect), (WrapMode.Clamp, XpsSpreadMethod.Pad) })
        {
            using var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(10, 0), Red, Blue) { WrapMode = wrap };

            Convert(Scene(100, 20, new FillPathCommand(brush, Box(0, 0, 100, 20), FillMode.Winding)), out var tree, out _);

            Assert.AreEqual(spread, OnlyFill<XpsLinearGradientBrush>(tree).SpreadMethod, wrap.ToString());
        }
    }

    [TestMethod]
    public void ColourBlend_BecomesTheStops()
    {
        using var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(100, 0), Red, Blue);
        brush.InterpolationColors = new ColorBlend { Colors = new[] { Red, Green, Blue }, Positions = new[] { 0f, 0.25f, 1f } };

        Convert(Scene(100, 20, new FillPathCommand(brush, Box(0, 0, 100, 20), FillMode.Winding)), out var tree, out _);

        var stops = OnlyFill<XpsLinearGradientBrush>(tree).GradientStops;
        Assert.AreEqual(3, stops.Count);
        Assert.AreEqual(0.25, stops[1].Offset, 1e-6);
        Assert.AreEqual(1f, stops[1].Color.G, 1e-3);
    }

    [TestMethod]
    public void BlendFactors_BecomeStopsOfTheMixedColours()
    {
        using var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(100, 0), DrawingColor.FromArgb(255, 0, 0, 0), DrawingColor.FromArgb(255, 200, 200, 200));
        brush.Blend = new Blend { Factors = new[] { 0f, 1f, 1f }, Positions = new[] { 0f, 0.5f, 1f } };

        Convert(Scene(100, 20, new FillPathCommand(brush, Box(0, 0, 100, 20), FillMode.Winding)), out var tree, out _);

        var stops = OnlyFill<XpsLinearGradientBrush>(tree).GradientStops;
        Assert.AreEqual(3, stops.Count);
        Assert.AreEqual(200 / 255f, stops[1].Color.R, 1e-2);
        Assert.AreEqual(200 / 255f, stops[2].Color.R, 1e-2);
    }

    [TestMethod]
    public void BlendFactors_OfABrushWithGammaCorrection_AreMixedAsLight()
    {
        using var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(100, 0), DrawingColor.FromArgb(255, 0, 0, 0), DrawingColor.FromArgb(255, 255, 255, 255)) { GammaCorrection = true };
        brush.Blend = new Blend { Factors = new[] { 0f, 0.5f, 1f }, Positions = new[] { 0f, 0.5f, 1f } };

        Convert(Scene(100, 20, new FillPathCommand(brush, Box(0, 0, 100, 20), FillMode.Winding)), out var tree, out _);

        var stops = OnlyFill<XpsLinearGradientBrush>(tree).GradientStops;
        Assert.AreEqual(Math.Pow(0.5, 1 / 2.2), stops[1].Color.R, 1e-2, "half of the light is 73 % of the stored value, not 50 %");
    }

    [TestMethod]
    public void BrushTransformation_IsTheTransformOfTheBrush()
    {
        using var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(10, 0), Red, Blue);
        brush.ScaleTransform(5, 1);

        Convert(Scene(100, 20, new FillPathCommand(brush, Box(0, 0, 100, 20), FillMode.Winding)), out var tree, out _);

        Assert.AreEqual(new XpsMatrix(5, 0, 0, 1, 0, 0), OnlyFill<XpsLinearGradientBrush>(tree).Transform!.Matrix);
    }

    [TestMethod]
    public void RadialGradient_IsARadialGradientBrush_AndCentreIsTheFirstColour()
    {
        using var brush = new RadialGradientBrush(new PointF(50, 50), 40, 40, new ColorBlend { Colors = new[] { Red, Blue }, Positions = new[] { 0f, 1f } });
        var package = Convert(Scene(100, 100, new FillPathCommand(brush, Box(0, 0, 100, 100), FillMode.Winding)), out var tree, out var log);

        var fill = OnlyFill<XpsRadialGradientBrush>(tree);
        Assert.AreEqual(0, log.ToList().Count);
        Assert.AreEqual(40, fill.RadiusX);
        using var page = Rendered.Page(package, 100);
        Assert.IsTrue(page.Is(50, 50, 255, 0, 0, 12), "red in the middle");
        Assert.IsTrue(page.Is(5, 50, 0, 0, 255, 12), "blue outside the radius");
    }

    [TestMethod]
    public void PathGradient_RunsFromTheCentreColourToTheSurroundColour()
    {
        using var path = new GraphicsPath();
        path.AddEllipse(new RectangleF(10, 10, 80, 80));
        using var brush = new PathGradientBrush(path) { CenterColor = Red, SurroundColors = new[] { Blue } };
        var package = Convert(Scene(100, 100, new FillPathCommand(brush, Box(0, 0, 100, 100), FillMode.Winding)), out var tree, out var log);

        var fill = OnlyFill<XpsRadialGradientBrush>(tree);
        Assert.AreEqual(0, log.ToList().Count);
        Assert.AreEqual(40, fill.RadiusX, 1e-3);
        using var page = Rendered.Page(package, 100);
        Assert.IsTrue(page.Is(53, 50, 255, 0, 0, 15), "red at the centre point of the brush (the library takes the centroid of the ellipse, not its middle)");
        Assert.IsTrue(page.Is(12, 50, 0, 0, 255, 60));
    }

    [TestMethod]
    public void Hatch_IsAnImageBrushOfTheTileAndMatchesTheLibrary()
    {
        using var brush = new HatchBrush(HatchStyle.DiagonalCross, Red, DrawingColor.White);
        var package = Convert(Scene(32, 32, new FillPathCommand(brush, Box(0, 0, 32, 32), FillMode.Winding)), out var tree, out var log);

        var fill = OnlyFill<XpsImageBrush>(tree);
        Assert.AreEqual(0, log.ToList().Count);
        Assert.AreEqual(XpsTileMode.Tile, fill.TileMode);
        Assert.AreEqual(new XpsRect(0, 0, 8, 8), fill.Viewport);
        using var page = Rendered.Page(package, 32);
        using var raster = Raster(32, 32, brush);
        Assert.IsTrue(Difference(page, raster) < 6, "mean difference " + Difference(page, raster));
    }

    [TestMethod]
    public void Hatch_KeepsItsSizeInDevicePixelsWhateverTheTransformationIs()
    {
        using var brush = new HatchBrush(HatchStyle.Horizontal, Red, DrawingColor.White);
        var plain = Convert(Scene(32, 32, new FillPathCommand(brush, Box(0, 0, 32, 32), FillMode.Winding)), out _, out _);
        var scaled = Convert(Scene(32, 32, new SetTransformCommand(new Matrix(4, 0, 0, 4, 0, 0)), new FillPathCommand(brush, Box(0, 0, 8, 8), FillMode.Winding)), out _, out _);

        using var first = Rendered.Page(plain, 32);
        using var second = Rendered.Page(scaled, 32);

        for (var y = 0; y < 32; y++)
        {
            Assert.AreEqual(first.IsWhite(5, y, 40), second.IsWhite(5, y, 40), "row " + y);
        }
    }

    [TestMethod]
    public void Hatch_StartsAtTheRenderingOriginOfTheScene()
    {
        using var brush = new HatchBrush(HatchStyle.Vertical, Red, DrawingColor.White);
        var package = Convert(Scene(32, 32, new SetRenderingOriginCommand(new Point(3, 0)), new FillPathCommand(brush, Box(0, 0, 32, 32), FillMode.Winding)), out _, out _);

        using var page = Rendered.Page(package, 32);

        for (var x = 0; x < 32; x++)
        {
            Assert.AreEqual(x % 8 != 3, page.IsWhite(x, 10, 40), "column " + x);
        }
    }

    [TestMethod]
    public void HatchTile_IsMadeOnceForTheSameStyleAndColours()
    {
        using var first = new HatchBrush(HatchStyle.Vertical, Red, DrawingColor.White);
        using var second = new HatchBrush(HatchStyle.Vertical, Red, DrawingColor.White);
        using var other = new HatchBrush(HatchStyle.Vertical, Blue, DrawingColor.White);
        var log = new ConversionLog();
        var resources = new SceneResources();
        XpsSceneWriter.Write(Scene(32, 32,
            new FillPathCommand(first, Box(0, 0, 8, 8), FillMode.Winding),
            new FillPathCommand(second, Box(8, 0, 8, 8), FillMode.Winding),
            new FillPathCommand(other, Box(16, 0, 8, 8), FillMode.Winding)), 32, 32, log, resources);

        Assert.AreEqual(2, resources.Parts().Count);
    }

    [TestMethod]
    public void PenWithAGradient_StrokesWithTheGradient()
    {
        using var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(100, 0), Red, Blue);
        using var pen = new Pen(brush, 6);
        var path = new GraphicsPath();
        path.AddLine(0, 10, 100, 10);

        Convert(Scene(100, 20, new DrawPathCommand(pen, path)), out var tree, out var log);

        Assert.AreEqual(0, log.ToList().Count);
        Assert.IsInstanceOfType<XpsLinearGradientBrush>(((XpsPathNode)tree.Children.Single()).Stroke);
    }

    [TestMethod]
    public void GradientWithNoLength_IsOneColourAndReported()
    {
        using var brush = new LinearGradientBrush(new PointF(5, 5), new PointF(5, 5), Red, Blue);

        Convert(Scene(100, 20, new FillPathCommand(brush, Box(0, 0, 100, 20), FillMode.Winding)), out var tree, out var log);

        Assert.IsInstanceOfType<XpsSolidColorBrush>(((XpsPathNode)tree.Children.Single()).Fill);
        Assert.AreEqual(XpsConversionDiagnosticCodes.BrushApproximated, log.ToList().Single().Code);
    }
}
