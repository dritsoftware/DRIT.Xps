using DRIT.Drawing.Drawing2D;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Rendering.Internal;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>The parts of the renderer on their own: arcs, colours, the image size rules, geometry, transforms.</summary>
[TestClass]
public sealed class RendererComponentTests
{
    // ---- arcs ------------------------------------------------------------------------------------------------------

    private static IEnumerable<(double X, double Y)> Sample(double x0, double y0, List<(XpsPoint C1, XpsPoint C2, XpsPoint End)> curves)
    {
        var (px, py) = (x0, y0);
        foreach (var (c1, c2, end) in curves)
        {
            for (var i = 0; i <= 8; i++)
            {
                var t = i / 8.0;
                var u = 1 - t;
                yield return (
                    u * u * u * px + 3 * u * u * t * c1.X + 3 * u * t * t * c2.X + t * t * t * end.X,
                    u * u * u * py + 3 * u * u * t * c1.Y + 3 * u * t * t * c2.Y + t * t * t * end.Y);
            }

            (px, py) = (end.X, end.Y);
        }
    }

    private static double Length(IEnumerable<(double X, double Y)> points)
    {
        var list = points.ToList();
        var length = 0.0;
        for (var i = 1; i < list.Count; i++)
        {
            length += Math.Sqrt(Math.Pow(list[i].X - list[i - 1].X, 2) + Math.Pow(list[i].Y - list[i - 1].Y, 2));
        }

        return length;
    }

    [TestMethod]
    public void Arc_HalfCircle_LiesOnTheCircle_AndEndsExactlyOnTheEndPoint()
    {
        var curves = ArcConverter.ToBeziers(30, 25, 20, 20, 0, false, true, 70, 25)!;

        Assert.AreEqual(2, curves.Count, "a half turn is two quarter pieces");
        Assert.AreEqual((70.0, 25.0), (curves[^1].End.X, curves[^1].End.Y));
        foreach (var (x, y) in Sample(30, 25, curves))
        {
            Assert.AreEqual(20.0, Math.Sqrt((x - 50) * (x - 50) + (y - 25) * (y - 25)), 0.01, "distance from the centre at (" + x + ", " + y + ")");
        }
    }

    [TestMethod]
    public void Arc_SweepDirection_DecidesWhichSideTheArcBulgesTo()
    {
        // y points down: from the left end to the right end, clockwise passes over the top (smaller y), counter-clockwise under the bottom
        var clockwise = Sample(30, 25, ArcConverter.ToBeziers(30, 25, 20, 20, 0, false, true, 70, 25)!).ToList();
        var counter = Sample(30, 25, ArcConverter.ToBeziers(30, 25, 20, 20, 0, false, false, 70, 25)!).ToList();

        Assert.IsTrue(clockwise.Min(p => p.Y) < 6, "clockwise reaches the top of the circle (y = 5)");
        Assert.IsTrue(clockwise.Max(p => p.Y) <= 25.001);
        Assert.IsTrue(counter.Max(p => p.Y) > 44, "counter-clockwise reaches the bottom (y = 45)");
        Assert.IsTrue(counter.Min(p => p.Y) >= 24.999);
    }

    [TestMethod]
    public void Arc_LargeArcFlag_PicksTheLongWayRound()
    {
        // two points 10 apart on a circle of radius 10: the short arc is 60 degrees, the long one 300
        var small = Length(Sample(0, 0, ArcConverter.ToBeziers(0, 0, 10, 10, 0, false, true, 10, 0)!));
        var large = Length(Sample(0, 0, ArcConverter.ToBeziers(0, 0, 10, 10, 0, true, true, 10, 0)!));

        Assert.AreEqual(2 * Math.PI * 10 / 6, small, 0.05);
        Assert.AreEqual(2 * Math.PI * 10 * 5 / 6, large, 0.2);
    }

    [TestMethod]
    public void Arc_Rotation_TurnsTheEllipse()
    {
        // an ellipse with radii 20 and 10 turned by 90 degrees is 10 wide and 20 high; its centre is at (50, 25): from the top (50, 5) to the right (60, 25)
        var curves = ArcConverter.ToBeziers(50, 5, 20, 10, 90, false, true, 60, 25)!;

        Assert.AreEqual(1, curves.Count, "a quarter turn is one piece");
        foreach (var (x, y) in Sample(50, 5, curves))
        {
            var e = Math.Pow((x - 50) / 10, 2) + Math.Pow((y - 25) / 20, 2);
            Assert.AreEqual(1.0, e, 0.005, "on the ellipse at (" + x + ", " + y + ")");
            Assert.IsTrue(x >= 49.999 && y <= 25.001, "in the top right quarter");
        }
    }

    [TestMethod]
    public void Arc_RadiiThatAreTooSmall_AreEnlargedUntilTheArcReachesTheEndPoint()
    {
        var curves = ArcConverter.ToBeziers(0, 0, 1, 1, 0, false, true, 10, 0)!;

        foreach (var (x, y) in Sample(0, 0, curves))
        {
            Assert.AreEqual(5.0, Math.Sqrt((x - 5) * (x - 5) + y * y), 0.01, "a semicircle of radius 5");
        }
    }

    [TestMethod]
    public void Arc_ThreeQuartersOfATurn_IsThreePieces_AndPiecesShareTheirTangent()
    {
        var curves = ArcConverter.ToBeziers(70, 25, 20, 20, 0, true, true, 50, 45)!;

        Assert.AreEqual(3, curves.Count);
        var start = (X: 70.0, Y: 25.0);
        for (var i = 1; i < curves.Count; i++)
        {
            var previous = curves[i - 1];
            var join = (X: previous.End.X, Y: previous.End.Y);
            var incoming = (X: join.X - previous.C2.X, Y: join.Y - previous.C2.Y);
            var outgoing = (X: curves[i].C1.X - join.X, Y: curves[i].C1.Y - join.Y);
            var cross = incoming.X * outgoing.Y - incoming.Y * outgoing.X;
            var dot = incoming.X * outgoing.X + incoming.Y * outgoing.Y;
            Assert.AreEqual(0.0, cross, 1e-6, "the tangent does not bend where two pieces meet");
            Assert.IsTrue(dot > 0, "and does not turn back");
        }

        _ = start;
    }

    [TestMethod]
    public void Arc_ThatIsNotAnArc_IsNull()
    {
        Assert.IsNull(ArcConverter.ToBeziers(0, 0, 0, 10, 0, false, true, 10, 10), "no horizontal radius: a line");
        Assert.IsNull(ArcConverter.ToBeziers(0, 0, 10, 0, 0, false, true, 10, 10), "no vertical radius: a line");
        Assert.IsNull(ArcConverter.ToBeziers(5, 5, 10, 10, 0, false, true, 5, 5), "the same point: nothing");
        Assert.IsNull(ArcConverter.ToBeziers(0, 0, double.NaN, 10, 0, false, true, 10, 10));
        Assert.IsNull(ArcConverter.ToBeziers(0, 0, double.PositiveInfinity, 10, 0, false, true, 10, 10));
    }

    [TestMethod]
    public void Arc_NegativeRadii_AreTakenAsTheirMagnitude()
    {
        var positive = Sample(30, 25, ArcConverter.ToBeziers(30, 25, 20, 20, 0, false, true, 70, 25)!).ToList();
        var negative = Sample(30, 25, ArcConverter.ToBeziers(30, 25, -20, -20, 0, false, true, 70, 25)!).ToList();

        CollectionAssert.AreEqual(positive, negative);
    }

    // ---- colours ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Colour_SRgb_KeepsItsChannels_AndAlphaIsScaledByTheOpacity()
    {
        Assert.IsTrue(ColorConverter.TryConvert(XpsColor.FromArgb(255, 10, 20, 30), 1.0, out var opaque));
        Assert.AreEqual((255, 10, 20, 30), (opaque.A, opaque.R, opaque.G, opaque.B));

        Assert.IsTrue(ColorConverter.TryConvert(XpsColor.FromArgb(128, 10, 20, 30), 0.5, out var half));
        Assert.AreEqual(64, half.A, 1);
        Assert.AreEqual((10, 20, 30), (half.R, half.G, half.B));

        Assert.IsTrue(ColorConverter.TryConvert(XpsColor.FromArgb(255, 1, 2, 3), 2.0, out var over), "an opacity above 1 is 1");
        Assert.AreEqual(255, over.A);
        Assert.IsTrue(ColorConverter.TryConvert(XpsColor.FromArgb(255, 1, 2, 3), -1.0, out var under), "an opacity below 0 is 0");
        Assert.AreEqual(0, under.A);
        Assert.IsTrue(ColorConverter.TryConvert(XpsColor.FromArgb(255, 1, 2, 3), double.NaN, out var nan), "NaN is 0");
        Assert.AreEqual(0, nan.A);
    }

    [DataTestMethod]
    [DataRow(0f, 0)]
    [DataRow(1f, 255)]
    [DataRow(0.5f, 188)]       // 1.055 * 0.5 ^ (1 / 2.4) - 0.055 = 0.7354
    [DataRow(0.0031308f, 10)]  // the linear segment ends: 12.92 * 0.0031308 = 0.0404
    [DataRow(0.001f, 3)]       // 12.92 * 0.001 = 0.0129
    [DataRow(0.2f, 124)]
    [DataRow(-0.5f, 0)]        // darker than black
    [DataRow(1.7f, 255)]       // brighter than white
    public void Colour_ScRgb_UsesTheSrgbTransferFunction(float linear, int expected)
    {
        Assert.IsTrue(ColorConverter.TryConvert(XpsColor.FromScRgb(1, linear, linear, linear), 1.0, out var c));

        Assert.AreEqual(expected, c.R, 1);
        Assert.AreEqual(c.R, c.G);
        Assert.AreEqual(c.R, c.B);
        Assert.AreEqual(255, c.A, "alpha is not transformed");
    }

    [TestMethod]
    public void Colour_ScRgb_AlphaIsLinear()
    {
        Assert.IsTrue(ColorConverter.TryConvert(XpsColor.FromScRgb(0.5f, 1, 1, 1), 1.0, out var c));

        Assert.AreEqual(128, c.A, 1);
    }

    [TestMethod]
    public void Colour_WithAProfile_IsJudgedByItsChannels_AndSaidToBeApproximated()
    {
        Assert.IsTrue(ColorConverter.TryConvert(XpsColor.FromContext("/p.icc", 1, new[] { 0.1f, 0.2f, 0.3f }), 1.0, null, null, out var rgb, out var approximated));
        Assert.IsTrue(approximated);
        Assert.AreEqual(DRIT.Drawing.Colors.Color.FromArgb(255, 26, 51, 77), rgb);
        Assert.IsFalse(ColorConverter.TryConvert(XpsColor.FromContext("/p.icc", 1, new[] { 0.1f, 0.2f }), 1.0, null, null, out _, out _), "two channels are no colour space we know");
    }

    // ---- image size rules ----------------------------------------------------------------------------------------------

    private static (int, int) Size(double pageWidth, double pageHeight, Action<XpsImageSaveOptions> configure)
    {
        var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png);
        configure(options);
        var layout = PageLayout.Compute((0, 0, pageWidth, pageHeight), options);
        return (layout.PixelWidth, layout.PixelHeight);
    }

    [DataTestMethod]
    [DataRow(816, 1056, 800, 0, 0, 800, 1035)]    // a width: the height follows the aspect ratio (1035.29)
    [DataRow(200, 100, 1200, 0, 0, 1200, 600)]
    [DataRow(100, 300, 90, 0, 0, 90, 270)]
    [DataRow(612, 792, 1, 0, 0, 1, 1)]            // never below one pixel
    [DataRow(1000, 1, 50, 0, 0, 50, 1)]
    [DataRow(3, 2, 5, 0, 0, 5, 3)]                // 3.33 rounds to 3
    [DataRow(2, 3, 5, 0, 0, 5, 8)]                // 7.5 rounds away from zero
    [DataRow(200, 100, 0, 300, 0, 600, 300)]      // a height: the width follows
    [DataRow(200, 100, 400, 100, 0, 200, 100)]    // both: the page fits inside the box (the height limits)
    [DataRow(200, 100, 100, 400, 0, 100, 50)]     // both: the width limits
    [DataRow(200, 100, 400, 200, 0, 400, 200)]    // both, same proportions
    [DataRow(200, 100, 0, 0, 192, 400, 200)]      // neither: the resolution, one unit is 1/96 inch
    [DataRow(816, 1056, 0, 0, 96, 816, 1056)]
    [DataRow(816, 1056, 0, 0, 300, 2550, 3300)]
    public void ImageSize_FollowsTheRulesOfDrawingAPdfPage(double pageWidth, double pageHeight, int width, int height, int dpi, int expectedWidth, int expectedHeight)
    {
        var size = Size(pageWidth, pageHeight, o => { o.Width = width; o.Height = height; if (dpi > 0) o.Dpi = dpi; });

        Assert.AreEqual((expectedWidth, expectedHeight), size);
    }

    [TestMethod]
    public void ImageSize_LargerThanMaxPixels_IsRefusedBeforeAnythingIsAllocated()
    {
        var exception = Assert.ThrowsException<ArgumentException>(() => Size(100, 100, o => { o.Width = 50_000; o.MaxPixels = 1_000_000; }));

        StringAssert.Contains(exception.Message, "MaxPixels");
        StringAssert.Contains(exception.Message, "50000");
        Assert.ThrowsException<ArgumentException>(() => Size(100, 100, o => { o.Width = int.MaxValue; }), "a size that does not fit an int");
        Assert.ThrowsException<ArgumentException>(() => Size(1, 1_000_000, o => { o.Width = 100_000; }), "the height follows from the aspect ratio and is huge");
    }

    [TestMethod]
    public void ImageSize_AtTheLimit_IsAllowed()
    {
        Assert.AreEqual((1000, 1000), Size(100, 100, o => { o.Width = 1000; o.MaxPixels = 1_000_000; }));
    }

    [TestMethod]
    public void Region_OfTheContentBox_IsClippedToThePage_AndFallsBackToTheWholePage()
    {
        var box = new XpsRect(10, 20, 100, 50);

        Assert.AreEqual((0.0, 0.0, 200.0, 100.0), PageLayout.Region(200, 100, XpsPageBox.Page, box, out var used));
        Assert.IsTrue(used);
        Assert.AreEqual((10.0, 20.0, 100.0, 50.0), PageLayout.Region(200, 100, XpsPageBox.Content, box, out used));
        Assert.IsTrue(used);
        Assert.AreEqual((0.0, 20.0, 110.0, 80.0), PageLayout.Region(200, 100, XpsPageBox.Bleed, new XpsRect(-10, 20, 120, 200), out _), "a box that sticks out of the page is cut at its edge");
        Assert.AreEqual((0.0, 0.0, 200.0, 100.0), PageLayout.Region(200, 100, XpsPageBox.Content, null, out used));
        Assert.IsFalse(used, "no box: the whole page, and the caller is told");
        Assert.AreEqual((0.0, 0.0, 200.0, 100.0), PageLayout.Region(200, 100, XpsPageBox.Content, new XpsRect(300, 300, 10, 10), out used));
        Assert.IsFalse(used, "a box outside the page");
        Assert.AreEqual((0.0, 0.0, 200.0, 100.0), PageLayout.Region(200, 100, XpsPageBox.Content, new XpsRect(10, 10, 0, 50), out used));
        Assert.IsFalse(used, "an empty box");
    }

    [TestMethod]
    public void PageSize_ThatCannotBeRendered_IsRefused()
    {
        foreach (var (w, h) in new[] { (0.0, 10.0), (10.0, 0.0), (-1.0, 10.0), (double.NaN, 10.0), (10.0, double.PositiveInfinity), (1e8, 10.0) })
        {
            Assert.ThrowsException<InvalidOperationException>(() => PageLayout.PageSize(new XpsFixedPage { Width = w, Height = h }), w + " x " + h);
        }
    }

    // ---- transforms ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Affine_Compose_AppliesTheFirstArgumentFirst()
    {
        var scale = Affine.Scaling(2, 3);
        var move = Affine.Translation(10, 20);

        var scaleThenMove = Affine.Compose(scale, move); // x -> 2x + 10
        var moveThenScale = Affine.Compose(move, scale); // x -> 2 (x + 10)

        Assert.AreEqual((12.0, 26.0), (1 * scaleThenMove.M11 + scaleThenMove.Dx, 2 * scaleThenMove.M22 + scaleThenMove.Dy));
        Assert.AreEqual((22.0, 66.0), (1 * moveThenScale.M11 + moveThenScale.Dx, 2 * moveThenScale.M22 + moveThenScale.Dy));
    }

    [TestMethod]
    public void Affine_Compose_AgreesWithTheDrawingLibrariesPrependOrder()
    {
        using var graphics = DRIT.Drawing.Graphics.FromImage(new DRIT.Drawing.Imaging.Bitmap(10, 10));
        var outer = new Affine(0.5, 1, -1, 0.5, 7, 3);
        var inner = new Affine(2, 0.25, 0, 1.5, -4, 9);
        using (var m = outer.ToMatrix()) graphics.MultiplyTransform(m, MatrixOrder.Prepend);
        using (var m = inner.ToMatrix()) graphics.MultiplyTransform(m, MatrixOrder.Prepend);

        var expected = Affine.Compose(inner, outer);
        var actual = Affine.From(graphics.Transform);

        Assert.AreEqual(expected.M11, actual.M11, 1e-5);
        Assert.AreEqual(expected.M12, actual.M12, 1e-5);
        Assert.AreEqual(expected.M21, actual.M21, 1e-5);
        Assert.AreEqual(expected.M22, actual.M22, 1e-5);
        Assert.AreEqual(expected.Dx, actual.Dx, 1e-5);
        Assert.AreEqual(expected.Dy, actual.Dy, 1e-5);
    }

    [TestMethod]
    public void Affine_IsUsable_RefusesWhatCannotBeDrawn()
    {
        Assert.IsTrue(Affine.Identity.IsUsable);
        Assert.IsTrue(new Affine(1e-3, 0, 0, 1e-3, 0, 0).IsUsable, "a small scale is fine");
        Assert.IsFalse(new Affine(0, 0, 0, 0, 0, 0).IsUsable, "collapsed");
        Assert.IsFalse(new Affine(1, 2, 2, 4, 0, 0).IsUsable, "singular");
        Assert.IsFalse(new Affine(double.NaN, 0, 0, 1, 0, 0).IsUsable);
        Assert.IsFalse(new Affine(1, 0, 0, 1, double.PositiveInfinity, 0).IsUsable);
        Assert.IsFalse(new Affine(1e12, 0, 0, 1, 0, 0).IsUsable, "beyond what a single-precision rasteriser can place");
        Assert.AreEqual(6.0, new Affine(2, 0, 0, 18, 0, 0).Scale, 1e-12, "the square root of the area scale");
    }

    // ---- geometry --------------------------------------------------------------------------------------------------

    private static XpsPathGeometry Square(bool closed = true, bool filled = true)
    {
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(0, 0), IsClosed = closed, IsFilled = filled };
        figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(10, 0), new XpsPoint(10, 10), new XpsPoint(0, 10) } });
        var geometry = new XpsPathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    private static int Subpaths(GraphicsPath path) => path.PathTypes.Count(t => (t & (byte)PathPointType.PathTypeMask) == (byte)PathPointType.Start);

    [TestMethod]
    public void Fill_HasOneClosedSubpathPerFilledFigure_WithTheFillRuleOfTheGeometry()
    {
        var geometry = Square();
        geometry.Figures.Add(Square(filled: false).Figures[0]);
        geometry.Figures.Add(Square(closed: false).Figures[0]);
        geometry.FillRule = XpsFillRule.NonZero;

        using var path = GeometryBuilder.BuildFill(geometry);

        Assert.AreEqual(2, Subpaths(path), "the figure that is not filled is left out");
        Assert.AreEqual(FillMode.Winding, path.FillMode);
        Assert.AreEqual(2, path.PathTypes.Count(t => (t & (byte)PathPointType.CloseSubpath) != 0), "every subpath is closed, whether the figure says so or not");
        geometry.FillRule = XpsFillRule.EvenOdd;
        using var evenOdd = GeometryBuilder.BuildFill(geometry);
        Assert.AreEqual(FillMode.Alternate, evenOdd.FillMode);
    }

    [TestMethod]
    public void Stroke_OfAClosedFigure_IsOneClosedSubpath_AndOfAnOpenOneIsNot()
    {
        using var closed = GeometryBuilder.BuildStroke(Square(closed: true));
        using var open = GeometryBuilder.BuildStroke(Square(closed: false));

        Assert.AreEqual(1, Subpaths(closed));
        Assert.IsTrue((closed.PathTypes[^1] & (byte)PathPointType.CloseSubpath) != 0);
        Assert.AreEqual(1, Subpaths(open));
        Assert.IsTrue((open.PathTypes[^1] & (byte)PathPointType.CloseSubpath) == 0);
    }

    [TestMethod]
    public void Stroke_IsSplitWhereASegmentIsNotStroked()
    {
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(0, 0) };
        figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(10, 0) } });
        figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(20, 0) }, IsStroked = false });
        figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(30, 0), new XpsPoint(40, 0) } });
        var geometry = new XpsPathGeometry();
        geometry.Figures.Add(figure);

        using var path = GeometryBuilder.BuildStroke(geometry);

        Assert.AreEqual(2, Subpaths(path));
        var points = path.PathPoints;
        Assert.AreEqual(5, points.Length);
        Assert.AreEqual((0f, 10f), (points[0].X, points[1].X));
        Assert.AreEqual((20f, 30f, 40f), (points[2].X, points[3].X, points[4].X), "the second run starts where the unstroked segment ended");
    }

    [TestMethod]
    public void Quadratic_BecomesTheCubicWithTheSameShape()
    {
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(0, 0) };
        figure.Segments.Add(new XpsPolyQuadraticBezierSegment { Points = new[] { new XpsPoint(30, 60), new XpsPoint(60, 0) } });
        var geometry = new XpsPathGeometry();
        geometry.Figures.Add(figure);

        using var path = GeometryBuilder.BuildStroke(geometry);

        var p = path.PathPoints;
        Assert.AreEqual(4, p.Length);
        Assert.AreEqual((20f, 40f), (p[1].X, p[1].Y), "P0 + 2/3 (Q - P0)");
        Assert.AreEqual((40f, 40f), (p[2].X, p[2].Y), "P + 2/3 (Q - P)");
        Assert.AreEqual((60f, 0f), (p[3].X, p[3].Y));
    }

    [TestMethod]
    public void GeometryTransform_IsAppliedToTheOutline_AndTheExtraTransformAfterIt()
    {
        var geometry = Square();
        geometry.Transform = new XpsMatrixTransform { Matrix = new XpsMatrix(2, 0, 0, 2, 0, 0) };

        using var scaled = GeometryBuilder.BuildFill(geometry);
        using var moved = GeometryBuilder.BuildFill(geometry, null, Affine.Translation(5, 7));

        Assert.AreEqual((20f, 20f), (scaled.PathPoints[2].X, scaled.PathPoints[2].Y));
        Assert.AreEqual((25f, 27f), (moved.PathPoints[2].X, moved.PathPoints[2].Y), "scaled by the geometry first, then moved");
    }

    [TestMethod]
    public void ArcSegment_EndsOnItsEndPoint()
    {
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(0, 0) };
        figure.Segments.Add(new XpsArcSegment { Point = new XpsPoint(10, 10), Size = new XpsSize(1, 1) }); 
        var geometry = new XpsPathGeometry();
        geometry.Figures.Add(figure);

        using var path = GeometryBuilder.BuildStroke(geometry);

        Assert.IsTrue(path.PointCount >= 2);
        Assert.AreEqual((10f, 10f), (path.PathPoints[^1].X, path.PathPoints[^1].Y), "the arc ends on its end point");
    }

    [TestMethod]
    public void Figure_WithCoordinatesBeyondWhatCanBeDrawn_IsLeftOutAndReported()
    {
        var geometry = Square();
        var huge = new XpsPathFigure { StartPoint = new XpsPoint(0, 0), IsClosed = true };
        huge.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(1e30, 0), new XpsPoint(0, 10) } });
        geometry.Figures.Add(huge);
        var report = new GeometryBuilder.Report();

        using var path = GeometryBuilder.BuildFill(geometry, report);

        Assert.IsTrue(report.SkippedFigure);
        Assert.AreEqual(1, Subpaths(path), "the other figure is still there");
    }
}
