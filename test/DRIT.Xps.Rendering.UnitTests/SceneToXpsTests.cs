using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Drawing.Pens;
using DRIT.Drawing.Vector;
using DRIT.Drawing.Vector.Commands;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Rendering.Conversion;
using DRIT.Xps.Serialization.GraphicsWriter;
using DRIT.Xps.Validation;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;
using DrawingColor = DRIT.Drawing.Colors.Color;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>How the commands of a vector scene (paths, pens, transformations, clips, saved states, layers) become the visual tree of an XPS page.</summary>
[TestClass]
public sealed class SceneToXpsTests
{
    private static readonly DrawingColor RedColor = DrawingColor.FromArgb(255, 255, 0, 0);

    private static VectorScene Scene(int width, int height, params DrawingCommand[] commands)
    {
        var scene = new VectorScene { Width = width, Height = height };
        scene.Commands.AddRange(commands);
        return scene;
    }

    private static XpsFixedPageVisualTree Write(VectorScene scene, out ConversionLog log, double? width = null, double? height = null)
    {
        log = new ConversionLog();
        return XpsSceneWriter.Write(scene, width ?? scene.Width, height ?? scene.Height, log, new SceneResources());
    }

    private static GraphicsPath Rectangle(float x, float y, float width, float height)
    {
        var path = new GraphicsPath();
        path.AddRectangle(new RectangleF(x, y, width, height));
        return path;
    }

    private static FillPathCommand Fill(GraphicsPath path, DrawingColor? color = null, FillMode mode = FillMode.Alternate) =>
        new(new SolidBrush(color ?? RedColor), path, mode);

    private static SetClipCommand Clip(Region region) => new(region, CombineMode.Replace);

    private static IReadOnlyList<XpsPoint> Points(XpsPathGeometry geometry, int figure = 0) => ((XpsPolyLineSegment)geometry.Figures[figure].Segments[0]).Points;

    // ---- paths and brushes ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void FilledRectangle_IsAPathWithASolidFillAndTheEvenOddRule()
    {
        var tree = Write(Scene(100, 50, Fill(Rectangle(10, 20, 30, 15))), out var log);

        Assert.AreEqual(100, tree.Width);
        Assert.AreEqual(50, tree.Height);
        var path = (XpsPathNode)tree.Children.Single();
        Assert.AreEqual(XpsFillRule.EvenOdd, path.Data!.FillRule);
        Assert.AreEqual(new XpsPoint(10, 20), path.Data.Figures[0].StartPoint);
        Assert.IsTrue(path.Data.Figures[0].IsClosed);
        CollectionAssert.AreEqual(new[] { new XpsPoint(40, 20), new XpsPoint(40, 35), new XpsPoint(10, 35) }, Points(path.Data).ToArray());
        Assert.AreEqual(XpsColor.FromArgb(255, 255, 0, 0), ((XpsSolidColorBrush)path.Fill!).Color);
        Assert.IsNull(path.Stroke);
        Assert.IsNull(path.RenderTransform);
        Assert.AreEqual(0, log.ToList().Count);
    }

    [TestMethod]
    public void WindingFillMode_IsTheNonZeroRule()
    {
        var tree = Write(Scene(100, 50, Fill(Rectangle(0, 0, 10, 10), mode: FillMode.Winding)), out _);

        Assert.AreEqual(XpsFillRule.NonZero, ((XpsPathNode)tree.Children.Single()).Data!.FillRule);
    }

    [TestMethod]
    public void CurvesAndOpenSubpaths_KeepTheirSegmentsAndClosing()
    {
        var path = new GraphicsPath();
        path.AddLine(0, 0, 10, 0);
        path.AddBezier(new PointF(10, 0), new PointF(20, 0), new PointF(20, 10), new PointF(10, 10));
        path.StartFigure();
        path.AddLine(50, 50, 60, 60);
        path.AddLine(60, 60, 50, 70);
        path.CloseFigure();

        var tree = Write(Scene(100, 100, Fill(path)), out _);

        var geometry = ((XpsPathNode)tree.Children.Single()).Data!;
        Assert.AreEqual(2, geometry.Figures.Count);
        var first = geometry.Figures[0];
        Assert.IsFalse(first.IsClosed);
        Assert.IsInstanceOfType(first.Segments[0], typeof(XpsPolyLineSegment));
        var bezier = (XpsPolyBezierSegment)first.Segments[1];
        Assert.AreEqual(3, bezier.Points.Count);
        Assert.AreEqual(new XpsPoint(10, 10), bezier.Points[2]);
        Assert.IsTrue(geometry.Figures[1].IsClosed);
    }

    [TestMethod]
    public void FullyTransparentFill_WritesNothing()
    {
        var tree = Write(Scene(100, 50, Fill(Rectangle(0, 0, 10, 10), DrawingColor.FromArgb(0, 255, 0, 0))), out _);

        Assert.AreEqual(0, tree.Children.Count);
    }

    [TestMethod]
    public void ColourAlpha_IsTheAlphaOfTheBrush()
    {
        var tree = Write(Scene(100, 50, Fill(Rectangle(0, 0, 10, 10), DrawingColor.FromArgb(128, 10, 20, 30))), out _);

        var color = ((XpsSolidColorBrush)((XpsPathNode)tree.Children.Single()).Fill!).Color;
        Assert.AreEqual(128 / 255f, color.A, 1e-6);
        Assert.AreEqual(10 / 255f, color.R, 1e-6);
    }


    [TestMethod]
    public void ImageWithoutPixels_IsReportedAsNotWritten()
    {
        using var bitmap = new Bitmap(1, 1);
        var scene = Scene(100, 50, new DrawImageCommand(bitmap, new RectangleF(0, 0, 10, 10), new RectangleF(0, 0, 0, 0), GraphicsUnit.Pixel, null));

        var tree = Write(scene, out var log);

        Assert.AreEqual(0, tree.Children.Count);
        Assert.AreEqual(0, log.ToList().Count, "a source without area draws nothing, and nothing is lost");
    }

    [TestMethod]
    public void CoordinateThatIsNotANumber_LeavesTheShapeOutAndReportsIt()
    {
        var path = new GraphicsPath();
        path.AddLine(0, 0, float.NaN, 10);

        var tree = Write(Scene(100, 50, Fill(path)), out var log);

        Assert.AreEqual(0, tree.Children.Count);
        Assert.AreEqual(XpsConversionDiagnosticCodes.InvalidGeometrySkipped, log.ToList().Single().Code);
    }

    [TestMethod]
    public void AliasedSmoothing_IsAliasedEdgeModeOnlyAfterTheSceneSaidSo()
    {
        var tree = Write(Scene(100, 50,
            Fill(Rectangle(0, 0, 10, 10)),
            new SetHintCommand(SmoothingMode.None),
            Fill(Rectangle(20, 0, 10, 10)),
            new SetHintCommand(SmoothingMode.AntiAlias),
            Fill(Rectangle(40, 0, 10, 10))), out _);

        CollectionAssert.AreEqual(new[] { false, true, false }, tree.Children.Cast<XpsPathNode>().Select(p => p.UseAliasedEdgeMode).ToArray());
    }

    // ---- pens -----------------------------------------------------------------------------------------------------------------------

    private static GraphicsPath Line()
    {
        var path = new GraphicsPath();
        path.AddLine(0, 0, 50, 0);
        return path;
    }

    [TestMethod]
    public void Pen_IsTheStrokeOfThePath()
    {
        var pen = new Pen(DrawingColor.FromArgb(255, 0, 128, 0), 3f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Square,
            LineJoin = LineJoin.Bevel,
            MiterLimit = 4f,
        };

        var tree = Write(Scene(100, 50, new DrawPathCommand(pen, Line())), out _);

        var path = (XpsPathNode)tree.Children.Single();
        Assert.IsNull(path.Fill);
        Assert.AreEqual(3.0, path.StrokeThickness);
        Assert.AreEqual(XpsLineCap.Round, path.StrokeStartLineCap);
        Assert.AreEqual(XpsLineCap.Square, path.StrokeEndLineCap);
        Assert.AreEqual(XpsLineJoin.Bevel, path.StrokeLineJoin);
        Assert.AreEqual(4.0, path.StrokeMiterLimit);
        Assert.AreEqual(XpsColor.FromArgb(255, 0, 128, 0), ((XpsSolidColorBrush)path.Stroke!).Color);
        Assert.IsNull(path.StrokeDashArray);
    }

    [TestMethod]
    public void DashedPen_CarriesItsPatternInUnitsOfTheThickness()
    {
        var pen = new Pen(RedColor, 2f) { DashStyle = DashStyle.Dash, DashCap = DashCap.Round, DashOffset = 0.5f };

        var tree = Write(Scene(100, 50, new DrawPathCommand(pen, Line())), out _);

        var path = (XpsPathNode)tree.Children.Single();
        CollectionAssert.AreEqual(new double[] { 3, 1 }, path.StrokeDashArray!.ToArray());
        Assert.AreEqual(XpsDashCap.Round, path.StrokeDashCap);
        Assert.AreEqual(0.5, path.StrokeDashOffset);
    }

    [TestMethod]
    public void PenOfNoWidth_IsOneDevicePixelWhateverTheTransformation()
    {
        var pen = new Pen(RedColor, 0f);

        var tree = Write(Scene(100, 50,
            new SetTransformCommand(new Matrix(4, 0, 0, 4, 0, 0)),
            new DrawPathCommand(pen, Line())), out _);

        Assert.AreEqual(0.25, ((XpsPathNode)tree.Children.Single()).StrokeThickness, 1e-9);
    }

    [TestMethod]
    public void CompoundPen_IsAFilledOutlineOfItsStripes()
    {
        var pen = new Pen(RedColor, 12f) { CompoundArray = new[] { 0f, 1f / 3f, 2f / 3f, 1f } };

        var tree = Write(Scene(100, 50, new DrawPathCommand(pen, Line())), out var log);

        var path = (XpsPathNode)tree.Children.Single();
        Assert.IsNull(path.Stroke);
        Assert.AreEqual(XpsColor.FromArgb(255, 255, 0, 0), ((XpsSolidColorBrush)path.Fill!).Color);
        Assert.IsNotNull(path.Data);
        Assert.AreEqual(0, log.ToList().Count);
    }

    [TestMethod]
    public void AnchorCap_IsAFlatCapAndReported()
    {
        var pen = new Pen(RedColor, 2f) { StartCap = LineCap.ArrowAnchor };

        var tree = Write(Scene(100, 50, new DrawPathCommand(pen, Line())), out var log);

        Assert.AreEqual(XpsLineCap.Flat, ((XpsPathNode)tree.Children.Single()).StrokeStartLineCap);
        Assert.AreEqual(XpsConversionDiagnosticCodes.LineCapApproximated, log.ToList().Single().Code);
    }

    // ---- transformations and saved states -------------------------------------------------------------------------------------------

    [TestMethod]
    public void WorldTransformation_IsTheRenderTransformOfThePath()
    {
        var tree = Write(Scene(100, 50,
            new SetTransformCommand(new Matrix(2, 0, 0, 3, 5, 7)),
            Fill(Rectangle(1, 1, 4, 4))), out _);

        var path = (XpsPathNode)tree.Children.Single();
        Assert.AreEqual(new XpsMatrix(2, 0, 0, 3, 5, 7), path.RenderTransform!.Matrix);
        Assert.AreEqual(new XpsPoint(1, 1), path.Data!.Figures[0].StartPoint); // the geometry stays in its own coordinates
    }

    [TestMethod]
    public void TransformationCommands_ComposeInTheOrderOfTheirMatrixOrder()
    {
        var tree = Write(Scene(100, 50,
            new TranslateTransformCommand(10, 0, MatrixOrder.Prepend),
            new ScaleTransformCommand(2, 2, MatrixOrder.Prepend),
            Fill(Rectangle(0, 0, 1, 1)),
            new ResetTransformCommand(),
            new ScaleTransformCommand(2, 2, MatrixOrder.Append),
            new TranslateTransformCommand(10, 0, MatrixOrder.Append),
            Fill(Rectangle(0, 0, 1, 1))), out _);

        var matrices = tree.Children.Cast<XpsPathNode>().Select(p => p.RenderTransform!.Matrix).ToArray();
        Assert.AreEqual(new XpsMatrix(2, 0, 0, 2, 10, 0), matrices[0]); // scale first, then translate
        Assert.AreEqual(new XpsMatrix(2, 0, 0, 2, 10, 0), matrices[1]);
    }

    [TestMethod]
    public void RestoringAState_RestoresTheTransformationAndTheClip()
    {
        var save = new SaveStateCommand();
        using var region = new Region(new RectangleF(10, 10, 20, 20));
        var tree = Write(Scene(100, 50,
            save,
            new SetTransformCommand(new Matrix(2, 0, 0, 2, 0, 0)),
            Clip(region),
            Fill(Rectangle(0, 0, 5, 5)),
            new RestoreStateCommand(save),
            Fill(Rectangle(0, 0, 5, 5))), out _);

        Assert.AreEqual(2, tree.Children.Count);
        var clipped = (XpsCanvasNode)tree.Children[0];
        Assert.IsNotNull(clipped.Clip);
        Assert.IsNotNull(((XpsPathNode)clipped.Children.Single()).RenderTransform);
        var plain = (XpsPathNode)tree.Children[1];
        Assert.IsNull(plain.RenderTransform);
    }

    [TestMethod]
    public void PageUnit_ScalesTheCoordinatesOfThePath()
    {
        var tree = Write(Scene(200, 200,
            new SetHintCommand(GraphicsUnit.Inch),
            Fill(Rectangle(0, 0, 1, 1))), out _);

        Assert.AreEqual(new XpsMatrix(96, 0, 0, 96, 0, 0), ((XpsPathNode)tree.Children.Single()).RenderTransform!.Matrix);
    }

    [TestMethod]
    public void SceneResolution_IsScaledToXpsUnits()
    {
        var scene = Scene(200, 100, Fill(Rectangle(0, 0, 100, 50)));
        scene.DpiX = 192;
        scene.DpiY = 192;

        var tree = Write(scene, out _, 100, 50);

        Assert.AreEqual(new XpsMatrix(0.5, 0, 0, 0.5, 0, 0), ((XpsPathNode)tree.Children.Single()).RenderTransform!.Matrix);
    }

    // ---- clips ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RectangleClip_IsACanvasAroundThePathsItClips_AndPathsUnderTheSameClipShareIt()
    {
        using var region = new Region(new RectangleF(10, 10, 30, 20));
        var tree = Write(Scene(100, 50,
            Clip(region),
            Fill(Rectangle(0, 0, 50, 50)),
            new SetTransformCommand(new Matrix(1, 0, 0, 1, 3, 3)),
            Fill(Rectangle(0, 0, 5, 5))), out _);

        var canvas = (XpsCanvasNode)tree.Children.Single();
        Assert.AreEqual(2, canvas.Children.Count);
        Assert.IsNull(canvas.RenderTransform); // the clip is in device coordinates: the transformation is on the paths, not on the canvas
        var clip = canvas.Clip!;
        Assert.AreEqual(new XpsPoint(10, 10), clip.Figures[0].StartPoint);
        CollectionAssert.AreEqual(new[] { new XpsPoint(40, 10), new XpsPoint(40, 30), new XpsPoint(10, 30) }, Points(clip).ToArray());
    }

    [TestMethod]
    public void ChangingTheClip_StartsANewCanvas_AndNoClipIsNoCanvas()
    {
        using var first = new Region(new RectangleF(0, 0, 20, 20));
        using var second = new Region(new RectangleF(30, 0, 20, 20));
        using var none = new Region();
        none.MakeInfinite();
        var tree = Write(Scene(100, 50,
            Clip(first), Fill(Rectangle(0, 0, 5, 5)),
            Clip(second), Fill(Rectangle(30, 0, 5, 5)),
            Clip(none), Fill(Rectangle(60, 0, 5, 5))), out _);

        Assert.AreEqual(3, tree.Children.Count);
        Assert.IsInstanceOfType(tree.Children[0], typeof(XpsCanvasNode));
        Assert.IsInstanceOfType(tree.Children[1], typeof(XpsCanvasNode));
        Assert.IsInstanceOfType(tree.Children[2], typeof(XpsPathNode));
    }

    [TestMethod]
    public void ClipThatContainsThePage_IsLeftOut()
    {
        using var region = new Region(new RectangleF(-5, -5, 500, 500));

        var tree = Write(Scene(100, 50, Clip(region), Fill(Rectangle(0, 0, 10, 10))), out _);

        Assert.IsInstanceOfType(tree.Children.Single(), typeof(XpsPathNode));
    }

    [TestMethod]
    public void ClipOfNothing_DrawsNothing()
    {
        using var region = new Region();
        region.MakeEmpty();

        var tree = Write(Scene(100, 50, Clip(region), Fill(Rectangle(0, 0, 10, 10))), out _);

        Assert.AreEqual(0, tree.Children.Count);
    }

    [TestMethod]
    public void IntersectedShapes_AreNestedCanvases()
    {
        using var region = new Region(new RectangleF(0, 0, 40, 40));
        using var triangle = new GraphicsPath();
        triangle.AddPolygon(new[] { new PointF(0, 0), new PointF(30, 0), new PointF(0, 30) });
        region.Intersect(triangle);

        var tree = Write(Scene(100, 50, Clip(region), Fill(Rectangle(0, 0, 50, 50))), out _);

        var outer = (XpsCanvasNode)tree.Children.Single();
        var inner = (XpsCanvasNode)outer.Children.Single();
        Assert.IsInstanceOfType(inner.Children.Single(), typeof(XpsPathNode));
        Assert.IsNotNull(outer.Clip);
        Assert.IsNotNull(inner.Clip);
    }

    [TestMethod]
    public void ManyIntersectedRectangles_AreOneRectangle()
    {
        using var region = new Region(new RectangleF(0, 0, 100, 50));
        for (var i = 1; i <= 200; i++)
        {
            region.Intersect(new RectangleF(i % 7, i % 5, 100 - i % 11, 50 - i % 3));
        }

        var tree = Write(Scene(100, 50, Clip(region), Fill(Rectangle(0, 0, 100, 50))), out _);

        var canvas = (XpsCanvasNode)tree.Children.Single();
        Assert.IsInstanceOfType(canvas.Children.Single(), typeof(XpsPathNode));
        Assert.AreEqual(1, canvas.Clip!.Figures.Count);
        Assert.AreEqual(new XpsPoint(6, 4), canvas.Clip.Figures[0].StartPoint); // the tightest left and top edge
    }

    [TestMethod]
    public void RectanglesThatDoNotOverlap_ClipEverythingAway()
    {
        using var region = new Region(new RectangleF(0, 0, 10, 10));
        region.Intersect(new RectangleF(20, 20, 10, 10));

        var tree = Write(Scene(100, 50, Clip(region), Fill(Rectangle(0, 0, 100, 50))), out _);

        Assert.AreEqual(0, tree.Children.Count);
    }

    [TestMethod]
    public void ClipOfTooManyShapes_IsTheRectanglesOfItsPixels_SoThePageStaysShallow()
    {
        using var region = new Region(new RectangleF(0, 0, 100, 100));
        for (var i = 0; i < 40; i++)
        {
            using var triangle = new GraphicsPath();
            triangle.AddPolygon(new[] { new PointF(0, 0), new PointF(100 - i, 0), new PointF(0, 100 - i) });
            region.Intersect(triangle);
        }

        var tree = Write(Scene(100, 100, Clip(region), Fill(Rectangle(0, 0, 100, 100))), out var log);

        var canvas = (XpsCanvasNode)tree.Children.Single();
        Assert.IsInstanceOfType(canvas.Children.Single(), typeof(XpsPathNode));
        Assert.AreEqual(XpsConversionDiagnosticCodes.ClipApproximated, log.ToList().Single().Code);
    }

    [TestMethod]
    public void LayersNestedBeyondTheLimit_AreLeftOut_AndThePageStillWrites()
    {
        var commands = new List<DrawingCommand>();
        for (var i = 0; i < 300; i++)
        {
            commands.Add(new BeginLayerCommand(new LayerOptions { Opacity = 0.99f }));
        }

        commands.Add(Fill(Rectangle(0, 0, 10, 10)));
        for (var i = 0; i < 300; i++)
        {
            commands.Add(new EndLayerCommand());
        }

        commands.Add(Fill(Rectangle(20, 0, 10, 10)));
        var tree = Write(Scene(100, 50, commands.ToArray()), out var log);

        var depth = 0;
        XpsVisualNode node = tree.Children[0];
        while (node is XpsCanvasNode canvas && canvas.Children.Count > 0)
        {
            depth++;
            node = canvas.Children[0];
        }

        Assert.IsTrue(depth <= 100, "nested " + depth);
        Assert.IsInstanceOfType(tree.Children[^1], typeof(XpsPathNode), "the path after the layers is on the page, not in a layer");
        Assert.IsTrue(log.ToList().Any(d => d.Code == XpsConversionDiagnosticCodes.NestingLimitReached));
        Assert.IsFalse(string.IsNullOrEmpty(new XpsGraphicsWriter().WriteFixedPage(tree)));
    }

    [TestMethod]
    public void ExcludedShape_IsAHoleInTheClip()
    {
        using var region = new Region(new RectangleF(0, 0, 100, 50));
        region.Exclude(new RectangleF(40, 10, 20, 20));

        var tree = Write(Scene(100, 50, Clip(region), Fill(Rectangle(0, 0, 100, 50))), out _);

        var canvas = (XpsCanvasNode)tree.Children.Single();
        Assert.AreEqual(XpsFillRule.EvenOdd, canvas.Clip!.FillRule);
        Assert.AreEqual(2, canvas.Clip.Figures.Count); // the page and the hole
    }

    [TestMethod]
    public void UnionClip_IsTheRectanglesOfItsPixels_AndReported()
    {
        using var region = new Region(new RectangleF(0, 0, 10, 10));
        region.Union(new RectangleF(20, 20, 10, 10));

        var tree = Write(Scene(100, 50, Clip(region), Fill(Rectangle(0, 0, 100, 50))), out var log);

        var canvas = (XpsCanvasNode)tree.Children.Single();
        Assert.IsTrue(canvas.Clip!.Figures.Count >= 2);
        Assert.AreEqual(XpsConversionDiagnosticCodes.ClipApproximated, log.ToList().Single().Code);
    }

    [TestMethod]
    public void TranslatedClip_MovesWithTheCommand()
    {
        using var region = new Region(new RectangleF(10, 10, 30, 20));
        var tree = Write(Scene(100, 50, Clip(region), new TranslateClipCommand(5, 7), Fill(Rectangle(0, 0, 50, 50))), out _);

        Assert.AreEqual(new XpsPoint(15, 17), ((XpsCanvasNode)tree.Children.Single()).Clip!.Figures[0].StartPoint);
    }

    // ---- layers ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Layer_IsACanvasWithItsOpacity_AndAnEmptyOneIsNotWritten()
    {
        var tree = Write(Scene(100, 50,
            new BeginLayerCommand(new LayerOptions { Opacity = 0.5f }),
            Fill(Rectangle(0, 0, 10, 10)),
            new EndLayerCommand(),
            new BeginLayerCommand(new LayerOptions { Opacity = 0.5f }),
            new EndLayerCommand(),
            Fill(Rectangle(20, 0, 10, 10))), out _);

        Assert.AreEqual(2, tree.Children.Count);
        var layer = (XpsCanvasNode)tree.Children[0];
        Assert.AreEqual(0.5, layer.Opacity, 1e-6);
        Assert.AreEqual(1, layer.Children.Count);
        Assert.IsInstanceOfType(tree.Children[1], typeof(XpsPathNode));
    }

    [TestMethod]
    public void ClipInsideALayer_IsNestedInTheLayer()
    {
        using var region = new Region(new RectangleF(0, 0, 20, 20));
        var tree = Write(Scene(100, 50,
            new BeginLayerCommand(new LayerOptions { Opacity = 0.25f }),
            Clip(region),
            Fill(Rectangle(0, 0, 50, 50)),
            new EndLayerCommand()), out _);

        var layer = (XpsCanvasNode)tree.Children.Single();
        Assert.AreEqual(0.25, layer.Opacity, 1e-6);
        var clipped = (XpsCanvasNode)layer.Children.Single();
        Assert.IsNotNull(clipped.Clip);
    }

    // ---- the page and the result ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void WrittenTree_IsValidXps_AndSurvivesWritingAndReading()
    {
        using var region = new Region(new RectangleF(5, 5, 60, 30));
        var pen = new Pen(RedColor, 2f) { DashStyle = DashStyle.Dot };
        var tree = Write(Scene(100, 50,
            Clip(region),
            new SetTransformCommand(new Matrix(1, 0.2f, 0, 1, 3, 4)),
            Fill(Rectangle(0, 0, 50, 20)),
            new DrawPathCommand(pen, Line())), out _);

        Assert.AreEqual(0, new XpsGraphicsWriter().Validate(tree).Count(i => i.Severity == ValidationSeverity.Error));
        var reloaded = SavedAndReloaded(Package(tree));
        Assert.AreEqual(1, reloaded.Documents.Single().Pages.Count);
    }

    [TestMethod]
    public void RenderedPage_ShowsTheShapesWhereTheSceneHasThem_ClippedAndTransformed()
    {
        using var region = new Region(new RectangleF(0, 0, 50, 50));
        region.Exclude(new RectangleF(20, 20, 10, 10));
        var tree = Write(Scene(100, 50,
            Clip(region),
            new SetTransformCommand(new Matrix(1, 0, 0, 1, 10, 0)),
            Fill(Rectangle(0, 0, 80, 50))), out _);

        using var page = Rendered.Page(Package(tree), 100);

        Assert.IsTrue(page.Is(15, 5, 255, 0, 0), "inside the clip");
        Assert.IsTrue(page.IsWhite(5, 5), "left of the shifted rectangle");
        Assert.IsTrue(page.IsWhite(25, 25), "the hole of the clip");
        Assert.IsTrue(page.IsWhite(70, 5), "right of the clip");
    }
}
