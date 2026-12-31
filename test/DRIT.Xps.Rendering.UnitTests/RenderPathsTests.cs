using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// Paths drawn to pixels: the tests use pages whose coordinates land on whole pixels, so what is drawn can be stated exactly (this pixel is red, that one is white).
/// </summary>
[TestClass]
public sealed class RenderPathsTests
{
    private static readonly XpsBrush Black = Solid(0, 0, 0);
    private static readonly XpsBrush Red = Solid(255, 0, 0);

    private static XpsPathGeometry Polyline(bool closed, params (double X, double Y)[] points)
    {
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(points[0].X, points[0].Y), IsClosed = closed };
        figure.Segments.Add(new XpsPolyLineSegment { Points = points.Skip(1).Select(p => new XpsPoint(p.X, p.Y)).ToArray() });
        var geometry = new XpsPathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    private static XpsPathNode Stroked(XpsPathGeometry geometry, double thickness, Action<XpsPathNode>? configure = null)
    {
        var node = new XpsPathNode { Data = geometry, Stroke = Black, StrokeThickness = thickness };
        configure?.Invoke(node);
        return node;
    }

    private static bool Dark(Rendered r, int x, int y) => r.Is(x, y, 0, 0, 0, 8);

    // ---- fills -----------------------------------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void FilledRectangle_CoversExactlyItsPixels_AtWholeScales(int scale)
    {
        using var r = Rendered.Of(t => t.Children.Add(Rect(10, 10, 30, 20, Red)), 100, 50, scale);

        Assert.AreEqual((100 * scale, 50 * scale), (r.Width, r.Height));
        var (left, top, right, bottom) = (10 * scale, 10 * scale, 40 * scale, 30 * scale);
        Assert.IsTrue(r.Is(left, top, 255, 0, 0), "top left pixel inside");
        Assert.IsTrue(r.Is(right - 1, bottom - 1, 255, 0, 0), "bottom right pixel inside");
        Assert.IsTrue(r.IsWhite(left - 1, top), "left of it");
        Assert.IsTrue(r.IsWhite(left, top - 1), "above it");
        Assert.IsTrue(r.IsWhite(right, top), "right of it");
        Assert.IsTrue(r.IsWhite(left, bottom), "below it");
        Assert.AreEqual(((right - left) * (bottom - top)), r.InkCount(), "exactly the area of the rectangle is drawn");
    }

    [DataTestMethod]
    [DataRow(96, 100, 50)]
    [DataRow(150, 156, 78)]
    [DataRow(300, 313, 156)]
    public void Dpi_GivesTheImageSizeOfOneUnitPerNinetySixthInch(int dpi, int expectedWidth, int expectedHeight)
    {
        var package = Package(t => t.Children.Add(Rect(0, 0, 100, 50, Red)), 100, 50);

        using var r = Rendered.Page(package, 0, 0, o => { o.Width = 0; o.Dpi = dpi; });

        Assert.AreEqual((expectedWidth, expectedHeight), (r.Width, r.Height));
        Assert.IsTrue(r.Is(expectedWidth / 2, expectedHeight / 2, 255, 0, 0));
    }

    [TestMethod]
    public void FractionalEdges_GiveProportionalCoverage()
    {
        // a rectangle from x = 10.5 to 20: the pixel column at 10 is half covered
        using var r = Rendered.Of(t => t.Children.Add(Rect(10.5, 10, 9.5, 10, Black)));

        var edge = r.At(10, 12);
        Assert.IsTrue(edge.R > 100 && edge.R < 155, "half covered black pixel is mid grey, was " + edge.R);
        Assert.IsTrue(Dark(r, 11, 12));
        Assert.IsTrue(r.IsWhite(9, 12));
    }

    [TestMethod]
    public void FillRule_DecidesWhetherTheCentreOfAStarIsFilled()
    {
        (double X, double Y)[] star = Enumerable.Range(0, 5)
            .Select(i => (50 + 22 * Math.Sin(i * 4 * Math.PI / 5), 25 - 22 * Math.Cos(i * 4 * Math.PI / 5)))
            .ToArray();

        using var evenOdd = Rendered.Of(t =>
        {
            var geometry = Polyline(true, star);
            geometry.FillRule = XpsFillRule.EvenOdd;
            t.Children.Add(new XpsPathNode { Data = geometry, Fill = Black });
        });
        using var nonZero = Rendered.Of(t =>
        {
            var geometry = Polyline(true, star);
            geometry.FillRule = XpsFillRule.NonZero;
            t.Children.Add(new XpsPathNode { Data = geometry, Fill = Black });
        });

        Assert.IsTrue(evenOdd.IsWhite(50, 25), "the pentagon in the middle of an even-odd star is a hole");
        Assert.IsTrue(Dark(nonZero, 50, 25), "and is filled with the non-zero rule");
        Assert.IsTrue(Dark(evenOdd, 50, 12), "a point of the star is filled in both");
        Assert.IsTrue(Dark(nonZero, 50, 12));
    }

    [TestMethod]
    public void Figure_WithIsFilledFalse_IsNotFilled()
    {
        using var r = Rendered.Of(t =>
        {
            var geometry = Polyline(true, (10, 10), (40, 10), (40, 40), (10, 40));
            geometry.Figures[0].IsFilled = false;
            var second = Polyline(true, (60, 10), (90, 10), (90, 40), (60, 40)).Figures[0];
            geometry.Figures.Add(second);
            t.Children.Add(new XpsPathNode { Data = geometry, Fill = Black });
        });

        Assert.IsTrue(r.IsWhite(25, 25), "the figure that is not filled leaves nothing");
        Assert.IsTrue(Dark(r, 75, 25), "the other one is filled");
    }

    [TestMethod]
    public void OpenFigure_IsFilledAsIfItWereClosed()
    {
        using var r = Rendered.Of(t => t.Children.Add(new XpsPathNode { Data = Polyline(false, (10, 10), (40, 10), (40, 40)), Fill = Black }));

        Assert.IsTrue(Dark(r, 30, 20), "inside the triangle that the closing line makes");
        Assert.IsTrue(r.IsWhite(15, 35), "outside it");
    }

    [TestMethod]
    public void Path_WithoutDataOrBrushes_DrawsNothing()
    {
        using var r = Rendered.Of(t =>
        {
            t.Children.Add(new XpsPathNode { Fill = Black });
            t.Children.Add(new XpsPathNode { Data = new XpsPathGeometry(), Fill = Black });
            t.Children.Add(new XpsPathNode { Data = Polyline(true, (10, 10), (40, 10), (40, 40)) });
        });

        Assert.AreEqual(0, r.InkCount());
        Assert.AreEqual(0, r.Diagnostics.Count);
    }

    // ---- strokes ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Stroke_IsCentredOnTheLineAndFlatEndsStopAtTheEndPoints()
    {
        using var r = Rendered.Of(t => t.Children.Add(Stroked(Polyline(false, (10, 25), (90, 25)), 4)));

        for (var y = 23; y <= 26; y++)
        {
            Assert.IsTrue(Dark(r, 50, y), "row " + y + " is covered");
        }

        Assert.IsTrue(r.IsWhite(50, 22) && r.IsWhite(50, 27), "two units wide on each side of the line, no more");
        Assert.IsTrue(Dark(r, 10, 25) && Dark(r, 89, 25));
        Assert.IsTrue(r.IsWhite(9, 25) && r.IsWhite(90, 25), "flat caps end at the end points");
        Assert.AreEqual(80 * 4, r.InkCount());
    }

    [TestMethod]
    public void Stroke_ThicknessIsInUnitsOfThePage_NotOfThePixels()
    {
        using var r = Rendered.Of(t => t.Children.Add(Stroked(Polyline(false, (10, 25), (90, 25)), 2)), 100, 50, 4);

        // thickness 2 at 4 pixels per unit: 8 rows, from 4 * 24 = 96 to 103
        Assert.IsTrue(Dark(r, 200, 96) && Dark(r, 200, 103));
        Assert.IsTrue(r.IsWhite(200, 95) && r.IsWhite(200, 104));
    }

    [TestMethod]
    public void Caps_ExtendTheLineByTheirShape()
    {
        using var square = Rendered.Of(t => t.Children.Add(Stroked(Polyline(false, (10, 25), (90, 25)), 4, n => { n.StrokeStartLineCap = XpsLineCap.Square; n.StrokeEndLineCap = XpsLineCap.Square; })));
        using var round = Rendered.Of(t => t.Children.Add(Stroked(Polyline(false, (10, 25), (90, 25)), 4, n => { n.StrokeStartLineCap = XpsLineCap.Round; n.StrokeEndLineCap = XpsLineCap.Round; })));
        using var triangle = Rendered.Of(t => t.Children.Add(Stroked(Polyline(false, (10, 25), (90, 25)), 4, n => { n.StrokeStartLineCap = XpsLineCap.Triangle; n.StrokeEndLineCap = XpsLineCap.Triangle; })));

        // a square cap adds half the thickness as a square: the corners of the extension are covered
        Assert.IsTrue(Dark(square, 8, 23) && Dark(square, 91, 26), "square");
        Assert.IsTrue(square.IsWhite(7, 25) && square.IsWhite(92, 25));

        // a round cap is a half disc: its centre row is covered and its corner is not
        Assert.IsTrue(round.At(8, 25).R < 140 && round.At(91, 24).R < 140, "round: the pixels at the middle of the cap are mostly covered");
        Assert.IsTrue(round.At(8, 23).R > 150, "the corner of the square that the half disc is inscribed in");
        Assert.IsTrue(round.IsWhite(7, 25));

        // a triangular cap is a point: wide at the end point, narrow at its tip
        Assert.IsTrue(Dark(triangle, 9, 25), "triangle");
        Assert.IsFalse(Dark(triangle, 9, 23));
        Assert.IsTrue(triangle.IsWhite(7, 25));
    }

    [TestMethod]
    public void Joins_ShapeTheOuterCornerOfAStroke()
    {
        XpsPathNode Corner(XpsLineJoin join) => Stroked(Polyline(false, (20, 40), (20, 10), (50, 10)), 8, n => n.StrokeLineJoin = join);
        using var miter = Rendered.Of(t => t.Children.Add(Corner(XpsLineJoin.Miter)));
        using var bevel = Rendered.Of(t => t.Children.Add(Corner(XpsLineJoin.Bevel)));
        using var round = Rendered.Of(t => t.Children.Add(Corner(XpsLineJoin.Round)));

        // the corner of the outline is at (16, 6): only a miter reaches it
        Assert.IsTrue(Dark(miter, 16, 6), "miter fills the outer corner");
        Assert.IsTrue(bevel.IsWhite(16, 6), "bevel cuts it off");
        Assert.IsTrue(round.IsWhite(16, 6) || round.At(16, 6).R > 200, "round rounds it");
        Assert.IsTrue(Dark(bevel, 18, 8) && Dark(round, 18, 8), "all three cover the middle of the join");
        Assert.IsTrue(miter.InkCount() > bevel.InkCount(), "a miter covers more than a bevel");
    }

    [TestMethod]
    public void MiterLimit_TurnsAToSharpMiterIntoABevel()
    {
        // an angle of 2 * atan(10 / 70) = 16.3 degrees: the miter is 1 / sin(8.13 degrees) = 7.07 times the stroke width long
        XpsPathNode Spike(double limit) => Stroked(Polyline(false, (10, 15), (80, 25), (10, 35)), 4, n => { n.StrokeLineJoin = XpsLineJoin.Miter; n.StrokeMiterLimit = limit; });
        using var allowed = Rendered.Of(t => t.Children.Add(Spike(10)));
        using var refused = Rendered.Of(t => t.Children.Add(Spike(2)));

        Assert.IsTrue(allowed.InkBounds()!.Value.Right >= 90, "with a limit of 10 the miter reaches about 14 units beyond the vertex at x = 80");
        Assert.IsTrue(refused.InkBounds()!.Value.Right <= 83, "with a limit of 2 the corner is bevelled at the vertex");
    }

    [TestMethod]
    public void Dashes_AreMultiplesOfTheThickness()
    {
        // thickness 2, dashes "2 2": dashes 4 units long with 4 units gaps, flat caps
        using var r = Rendered.Of(t => t.Children.Add(Stroked(Polyline(false, (0, 10), (80, 10)), 2, n => n.StrokeDashArray = new[] { 2.0, 2.0 })));

        for (var period = 0; period < 10; period++)
        {
            var x = period * 8;
            Assert.IsTrue(Dark(r, x + 1, 10) && Dark(r, x + 3, 9), "dash at " + x);
            Assert.IsTrue(r.IsWhite(x + 5, 10) && r.IsWhite(x + 7, 9), "gap after " + x);
        }
    }

    [TestMethod]
    public void DashOffset_ShiftsThePatternInUnitsOfTheThickness()
    {
        using var r = Rendered.Of(t => t.Children.Add(Stroked(Polyline(false, (0, 10), (80, 10)), 2, n => { n.StrokeDashArray = new[] { 2.0, 2.0 }; n.StrokeDashOffset = 1; })));

        // 2 units into the pattern: what is left of the first dash is 2 long, then a gap of 4
        Assert.IsTrue(Dark(r, 0, 10) && Dark(r, 1, 10));
        Assert.IsTrue(r.IsWhite(3, 10) && r.IsWhite(5, 10));
        Assert.IsTrue(Dark(r, 7, 10) && Dark(r, 9, 10));
    }

    [TestMethod]
    public void DashArray_OfOddLength_IsRepeated()
    {
        // "1" is "1 1": dashes and gaps of one thickness
        using var r = Rendered.Of(t => t.Children.Add(Stroked(Polyline(false, (0, 10), (40, 10)), 2, n => n.StrokeDashArray = new[] { 1.0 })));

        Assert.IsTrue(Dark(r, 0, 10) && Dark(r, 1, 10));
        Assert.IsTrue(r.IsWhite(2, 10) && r.IsWhite(3, 10));
        Assert.IsTrue(Dark(r, 4, 10));
    }

    [TestMethod]
    public void DashArray_TooFineToSee_FallsBackToASolidStrokeAndSaysSo()
    {
        using var r = Rendered.Of(t => t.Children.Add(Stroked(Polyline(false, (0, 10), (80, 10)), 2, n => n.StrokeDashArray = new[] { 0.0001, 0.0001 })));

        Assert.IsTrue(Dark(r, 40, 10));
        Assert.AreEqual(1, r.Diagnostics.Items.Count(d => d.Code == XpsRenderDiagnosticCodes.StrokeApproximated));
    }

    [TestMethod]
    public void DashArray_WithANegativeNumber_IsIgnored()
    {
        // the writer refuses a negative dash, so the markup is written by hand
        var package = PackageFromXml(PageXml("<Path Data=\"M 0,10 L 80,10\" Stroke=\"#FF000000\" StrokeThickness=\"2\" StrokeDashArray=\"2 -1\"/>"));

        using var r = Rendered.Page(package, 100);

        Assert.IsTrue(Dark(r, 5, 10) && Dark(r, 40, 10), "a solid stroke");
    }

    [TestMethod]
    public void Hairline_IsDrawnOnePixelWide()
    {
        using var r = Rendered.Of(t => t.Children.Add(Stroked(Polyline(false, (10, 10.5), (90, 10.5)), 0.01)));

        Assert.IsTrue(r.Is(50, 10, 0, 0, 0, 30), "the pixel row of the line is dark, was " + r.At(50, 10).R);
        Assert.IsTrue(r.IsWhite(50, 9, 10) && r.IsWhite(50, 11, 10), "and only that row");
    }

    [TestMethod]
    public void Hairline_StaysOnePixelWide_WhenThePageIsScaledDown()
    {
        var package = Package(t => t.Children.Add(Stroked(Polyline(false, (100, 205), (900, 205)), 1)), 1000, 500);

        using var r = Rendered.Page(package, 100); // a tenth: a thickness of 1 is 0.1 pixel

        var dark = Enumerable.Range(18, 5).Count(y => r.At(50, y).R < 100); // the line is at y = 20.5
        Assert.AreEqual(1, dark, "one pixel row is dark");
    }

    [TestMethod]
    public void ZeroThickness_DrawsNoStroke()
    {
        using var r = Rendered.Of(t => t.Children.Add(Stroked(Polyline(false, (10, 25), (90, 25)), 0)));

        Assert.AreEqual(0, r.InkCount());
    }

    [TestMethod]
    public void UnstrokedSegment_LeavesAGapInTheStroke()
    {
        using var r = Rendered.Of(t =>
        {
            var geometry = Polyline(false, (10, 25), (30, 25), (50, 25), (70, 25));
            var segment = (XpsPolyLineSegment)geometry.Figures[0].Segments[0];
            // split the polyline: stroked to 30, unstroked to 50, stroked to 70
            geometry.Figures[0].Segments.Clear();
            geometry.Figures[0].Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(30, 25) } });
            geometry.Figures[0].Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(50, 25) }, IsStroked = false });
            geometry.Figures[0].Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(70, 25) } });
            _ = segment;
            t.Children.Add(Stroked(geometry, 4));
        });

        Assert.IsTrue(Dark(r, 20, 25), "before the gap");
        Assert.IsTrue(r.IsWhite(40, 25), "the unstroked segment");
        Assert.IsTrue(Dark(r, 60, 25), "after the gap");
        Assert.IsTrue(Dark(r, 49, 24) == false && Dark(r, 50, 25), "the stroke after the gap starts at the end of the unstroked segment");
    }

    [TestMethod]
    public void ClosedFigure_IsStrokedAllAround_AndJoinedAtTheStart()
    {
        using var r = Rendered.Of(t => t.Children.Add(Stroked(Polyline(true, (20, 10), (80, 10), (80, 40), (20, 40)), 4)));

        Assert.IsTrue(Dark(r, 50, 10) && Dark(r, 80, 25) && Dark(r, 50, 40) && Dark(r, 20, 25), "all four sides, including the closing one");
        Assert.IsTrue(Dark(r, 18, 8), "the corner where the figure closes is mitred like the others");
        Assert.IsTrue(r.IsWhite(50, 25), "the inside is not filled");
    }

    [TestMethod]
    public void FillAndStroke_AreBothDrawn_StrokeOnTop()
    {
        using var r = Rendered.Of(t => t.Children.Add(new XpsPathNode
        {
            Data = Polyline(true, (20, 10), (80, 10), (80, 40), (20, 40)),
            Fill = Red,
            Stroke = Black,
            StrokeThickness = 4,
        }));

        Assert.IsTrue(r.Is(50, 25, 255, 0, 0), "filled");
        Assert.IsTrue(Dark(r, 50, 10) && Dark(r, 50, 11), "the stroke covers the edge, half of it inside");
        Assert.IsTrue(r.Is(50, 13, 255, 0, 0));
    }

    // ---- curves ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Arc_FillsTheEllipseItDescribes()
    {
        // two half-circle arcs of radius 20 around (50, 25)
        using var r = Rendered.Of(t =>
        {
            var figure = new XpsPathFigure { StartPoint = new XpsPoint(30, 25), IsClosed = true };
            figure.Segments.Add(new XpsArcSegment { Point = new XpsPoint(70, 25), Size = new XpsSize(20, 20), SweepDirection = XpsSweepDirection.Clockwise });
            figure.Segments.Add(new XpsArcSegment { Point = new XpsPoint(30, 25), Size = new XpsSize(20, 20), SweepDirection = XpsSweepDirection.Clockwise });
            var geometry = new XpsPathGeometry();
            geometry.Figures.Add(figure);
            t.Children.Add(new XpsPathNode { Data = geometry, Fill = Black });
        });

        Assert.IsTrue(Dark(r, 50, 25) && Dark(r, 50, 8) && Dark(r, 50, 41) && Dark(r, 32, 25) && Dark(r, 67, 25));
        Assert.IsTrue(r.IsWhite(31, 10) && r.IsWhite(69, 40), "the corners of the bounding square");
        var area = r.Coverage();
        Assert.IsTrue(Math.Abs(area - Math.PI * 400) < 8, "the area is that of a circle of radius 20: " + area);
    }

    [TestMethod]
    public void Bezier_AndQuadraticSegments_AreDrawn()
    {
        using var r = Rendered.Of(t =>
        {
            var cubic = new XpsPathFigure { StartPoint = new XpsPoint(10, 40), IsFilled = false };
            cubic.Segments.Add(new XpsPolyBezierSegment { Points = new[] { new XpsPoint(10, 0), new XpsPoint(40, 0), new XpsPoint(40, 40) } });
            var quadratic = new XpsPathFigure { StartPoint = new XpsPoint(60, 40), IsFilled = false };
            quadratic.Segments.Add(new XpsPolyQuadraticBezierSegment { Points = new[] { new XpsPoint(75, 0), new XpsPoint(90, 40) } });
            var geometry = new XpsPathGeometry();
            geometry.Figures.Add(cubic);
            geometry.Figures.Add(quadratic);
            t.Children.Add(Stroked(geometry, 2));
        });

        // the cubic peaks at 3/4 of the control height: y = 40 - 30 = 10, x = 25; the quadratic peaks at half: y = 20, x = 75
        Assert.IsTrue(r.InkCount(20, 8, 10, 6) > 10, "the cubic passes (25, 10)");
        Assert.IsTrue(r.InkCount(72, 18, 6, 6) > 8, "the quadratic passes (75, 20)");
        Assert.IsTrue(r.IsWhite(25, 30), "and neither is filled");
    }

    // ---- transforms and clips --------------------------------------------------------------------------------------

    [TestMethod]
    public void NestedCanvasTransforms_ComposeFromTheInsideOut()
    {
        using var r = Rendered.Of(t =>
        {
            var inner = new XpsCanvasNode { RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(1, 0, 0, 1, 5, 5) } };
            inner.Children.Add(Rect(0, 0, 10, 10, Red));
            var outer = new XpsCanvasNode { RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(2, 0, 0, 2, 10, 10) } };
            outer.Children.Add(inner);
            t.Children.Add(outer);
        });

        // (0..10) + 5 = 5..15, times 2 = 10..30, plus 10 = 20..40
        Assert.AreEqual((20, 20, 39, 39), r.InkBounds());
        Assert.AreEqual(20 * 20, r.InkCount());
    }

    [TestMethod]
    public void ElementTransform_AppliesToItsOwnGeometry_AndToItsStroke()
    {
        using var r = Rendered.Of(t =>
        {
            var line = Stroked(Polyline(false, (10, 10), (30, 10)), 1);
            line.RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(2, 0, 0, 4, 0, 0) };
            t.Children.Add(line);
        });

        // the line is at y = 40 and is 4 units thick (the thickness scales with the transform: here the y scale), from x = 20 to 60
        Assert.IsTrue(Dark(r, 40, 38) && Dark(r, 40, 41), "four rows around y = 40");
        Assert.IsTrue(r.IsWhite(40, 35) && r.IsWhite(40, 44));
        Assert.IsTrue(Dark(r, 20, 40) && Dark(r, 59, 40) && r.IsWhite(61, 40));
    }

    [TestMethod]
    public void Rotation_TurnsAnElement()
    {
        // a 20 x 10 rectangle turned 90 degrees clockwise about the origin and moved to (50, 0)
        using var r = Rendered.Of(t =>
        {
            var rect = Rect(0, 0, 20, 10, Red);
            rect.RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(0, 1, -1, 0, 50, 0) };
            t.Children.Add(rect);
        });

        Assert.AreEqual((40, 0, 49, 19), r.InkBounds(), "10 wide and 20 high, to the left of x = 50");
    }

    [TestMethod]
    public void Clip_OfACanvas_IsInTheCoordinatesOfTheCanvas_SoItsTransformTurnsTheClip()
    {
        using var r = Rendered.Of(t =>
        {
            var canvas = new XpsCanvasNode
            {
                RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(Math.Cos(Math.PI / 4), Math.Sin(Math.PI / 4), -Math.Sin(Math.PI / 4), Math.Cos(Math.PI / 4), 50, 0) },
                Clip = Polyline(true, (0, 0), (20, 0), (20, 20), (0, 20)),
            };
            canvas.Children.Add(Rect(-100, -100, 300, 300, Red));
            t.Children.Add(canvas);
        });

        // the 20 x 20 square, turned 45 degrees about (50, 0): a diamond with corners (50, 0), (64.1, 14.1), (50, 28.3), (35.9, 14.1)
        Assert.IsTrue(r.Is(50, 14, 255, 0, 0) && r.Is(50, 3, 255, 0, 0) && r.Is(50, 26, 255, 0, 0) && r.Is(40, 14, 255, 0, 0) && r.Is(60, 14, 255, 0, 0));
        Assert.IsTrue(r.IsWhite(42, 5) && r.IsWhite(58, 5) && r.IsWhite(50, 31) && r.IsWhite(20, 20) && r.IsWhite(80, 40), "outside the diamond but inside its bounding box");
        var area = r.InkCount();
        Assert.IsTrue(Math.Abs(area - 400) < 40, "the area of the clip is that of the square: " + area);
    }

    [TestMethod]
    public void Clip_OfAPath_LimitsItsFillAndItsStroke()
    {
        using var r = Rendered.Of(t =>
        {
            var node = Rect(0, 0, 100, 50, Red);
            node.Clip = Polyline(true, (10, 10), (30, 10), (30, 30), (10, 30));
            t.Children.Add(node);
        });

        Assert.AreEqual((10, 10, 29, 29), r.InkBounds());
    }

    [TestMethod]
    public void Clips_Intersect_WhenCanvasesAreNested()
    {
        using var r = Rendered.Of(t =>
        {
            var inner = new XpsCanvasNode { Clip = Polyline(true, (20, 20), (60, 20), (60, 40), (20, 40)) };
            inner.Children.Add(Rect(0, 0, 100, 50, Red));
            var outer = new XpsCanvasNode { Clip = Polyline(true, (0, 0), (40, 0), (40, 30), (0, 30)) };
            outer.Children.Add(inner);
            t.Children.Add(outer);
        });

        Assert.AreEqual((20, 20, 39, 29), r.InkBounds(), "the overlap of the two clips");
    }

    [TestMethod]
    public void EmptyClip_ShowsNothing()
    {
        using var r = Rendered.Of(t =>
        {
            var canvas = new XpsCanvasNode { Clip = new XpsPathGeometry() };
            canvas.Children.Add(Rect(0, 0, 100, 50, Red));
            t.Children.Add(canvas);
        });

        Assert.AreEqual(0, r.InkCount());
    }

    [TestMethod]
    public void NoStateLeaks_FromACanvasToItsSiblings()
    {
        using var r = Rendered.Of(t =>
        {
            var canvas = new XpsCanvasNode
            {
                RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(3, 0, 0, 3, 0, 0) },
                Clip = Polyline(true, (0, 0), (5, 0), (5, 5), (0, 5)),
                Opacity = 0.5,
            };
            canvas.Children.Add(Rect(0, 0, 100, 100, Red));
            t.Children.Add(canvas);
            t.Children.Add(Rect(60, 20, 20, 20, Black)); // after the canvas: no transform, no clip, no opacity
        });

        Assert.IsTrue(r.Is(70, 30, 0, 0, 0), "the sibling is drawn untransformed, unclipped and opaque");
        Assert.AreEqual(20 * 20, r.InkCount(60, 20, 20, 20));
    }

    [TestMethod]
    public void NonInvertibleTransform_SkipsTheElementAndSaysSo()
    {
        using var r = Rendered.Of(t =>
        {
            var node = Rect(10, 10, 30, 20, Red);
            node.RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(0, 0, 0, 0, 0, 0) };
            t.Children.Add(node);
            t.Children.Add(Rect(60, 10, 20, 20, Black));
        });

        Assert.AreEqual(400, r.InkCount(), "only the second rectangle");
        Assert.AreEqual(1, r.Diagnostics.Items.Count(d => d.Code == XpsRenderDiagnosticCodes.ElementSkipped));
    }

    // ---- colour and opacity ----------------------------------------------------------------------------------------

    [TestMethod]
    public void Alpha_OfAColour_BlendsWithTheBackground()
    {
        using var r = Rendered.Of(t => t.Children.Add(Rect(10, 10, 30, 20, Solid(0, 0, 0, 128))));

        Assert.IsTrue(r.Is(20, 20, 127, 127, 127, 2), "half black on white is grey, was " + r.At(20, 20).R);
    }

    [TestMethod]
    public void ElementOpacity_AndBrushOpacity_Multiply()
    {
        using var r = Rendered.Of(t =>
        {
            var node = Rect(10, 10, 30, 20, new XpsSolidColorBrush { Color = XpsColor.Black, Opacity = 0.5 });
            node.Opacity = 0.5;
            t.Children.Add(node);
        });

        Assert.IsTrue(r.Is(20, 20, 191, 191, 191, 3), "a quarter of black on white, was " + r.At(20, 20).R);
    }

    [TestMethod]
    public void ScRgbColour_IsConvertedWithTheSrgbTransfer()
    {
        using var r = Rendered.Of(t => t.Children.Add(Rect(10, 10, 30, 20, new XpsSolidColorBrush { Color = XpsColor.FromScRgb(1, 0.5f, 0.5f, 0.5f) })));

        Assert.IsTrue(r.Is(20, 20, 188, 188, 188, 1), "scRGB 0.5 is sRGB 188, was " + r.At(20, 20).R);
    }

    // ---- what is not drawn is said -------------------------------------------------------------------------------------

    [TestMethod]
    public void WhatIsNotDrawnYet_IsReported_AndTheRestOfThePageIsStillDrawn()
    {
        using var r = Rendered.Of(t =>
        {
            t.Children.Add(Rect(0, 0, 10, 10, new XpsImageBrush { ImageSource = "/i.png", Viewbox = new XpsRect(0, 0, 1, 1), Viewport = new XpsRect(0, 0, 10, 10) }));
            t.Children.Add(new XpsGlyphsNode { FontUri = "/f.odttf", FontRenderingEmSize = 12, OriginX = 10, OriginY = 30, UnicodeString = "A", Fill = Black });
            t.Children.Add(Rect(50, 0, 10, 10, new XpsSolidColorBrush { Color = XpsColor.FromContext("/profile.icc", 1, new[] { 0.1f, 0.2f, 0.3f, 0.4f }) }));
            t.Children.Add(Rect(70, 20, 10, 10, Black));
        });

        var codes = r.Diagnostics.Items.Select(d => d.Code).OrderBy(c => c, StringComparer.Ordinal).ToList();
        CollectionAssert.AreEqual(
            new[]
            {
                XpsRenderDiagnosticCodes.ImageUnavailable, XpsRenderDiagnosticCodes.ColorApproximated, XpsRenderDiagnosticCodes.FontUnavailable,
            }.OrderBy(c => c, StringComparer.Ordinal).ToList(),
            codes);
        Assert.IsTrue(Dark(r, 75, 25), "the element after them is drawn");
        Assert.AreEqual(100 + 100, r.InkCount(), "the one with the context colour and the last one only");
    }

    [TestMethod]
    public void Diagnostics_CountRepeats_PerPageAndKind()
    {
        using var r = Rendered.Of(t =>
        {
            for (var i = 0; i < 5; i++)
            {
                t.Children.Add(new XpsGlyphsNode { FontUri = "/f.odttf", FontRenderingEmSize = 12, OriginX = 10, OriginY = 30, UnicodeString = "A", Fill = Black });
            }
        });

        var entry = r.Diagnostics.Items.Single();
        Assert.AreEqual(XpsRenderDiagnosticCodes.FontUnavailable, entry.Code);
        Assert.AreEqual(5, entry.Count);
        Assert.AreEqual(0, entry.PageIndex);
    }

    [TestMethod]
    public void OpacityOfACanvasWithSeveralElements_IsOneObject_SoTheOverlapIsNotDarker()
    {
        using var r = Rendered.Of(t =>
        {
            var canvas = new XpsCanvasNode { Opacity = 0.5 };
            canvas.Children.Add(Rect(10, 10, 30, 30, Black));
            canvas.Children.Add(Rect(20, 20, 30, 30, Black));
            t.Children.Add(canvas);
        });

        Assert.AreEqual(0, r.Diagnostics.Count);
        Assert.IsTrue(r.Is(15, 15, 127, 127, 127, 2));
        Assert.IsTrue(r.Is(30, 30, 127, 127, 127, 2), "where the two rectangles overlap the canvas is not darker, was " + r.At(30, 30).R);
    }

    [TestMethod]
    public void OpacityOfACanvasWithOneElement_IsExact_AndNotReported()
    {
        using var r = Rendered.Of(t =>
        {
            var canvas = new XpsCanvasNode { Opacity = 0.5 };
            canvas.Children.Add(Rect(10, 10, 30, 30, Black));
            t.Children.Add(canvas);
        });

        Assert.AreEqual(0, r.Diagnostics.Count);
        Assert.IsTrue(r.Is(15, 15, 127, 127, 127, 2));
    }

    [TestMethod]
    public void OpacityOfAPathWithFillAndStroke_IsOneObject_SoTheStrokeDoesNotShowThroughTheFill()
    {
        using var r = Rendered.Of(t => t.Children.Add(new XpsPathNode
        {
            Data = Polyline(true, (20, 10), (80, 10), (80, 40), (20, 40)),
            Fill = Red,
            Stroke = Black,
            StrokeThickness = 4,
            Opacity = 0.5,
        }));

        Assert.AreEqual(0, r.Diagnostics.Count);
        Assert.IsTrue(r.Is(21, 25, 127, 127, 127, 3), "the inner half of the stroke is over the fill: half black, with no red under it, was " + r.At(21, 25).R + "," + r.At(21, 25).G);
        Assert.IsTrue(r.Is(40, 25, 255, 127, 127, 3), "the fill alone is half red");
    }
}
