using DRIT.Drawing.Imaging;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>Every page of the committed corpus renders; one page with every kind of path feature is compared with a golden image.</summary>
[TestClass]
public sealed class CorpusRenderingTests
{
    internal static IEnumerable<string> CorpusFiles()
    {
        var root = AppContext.BaseDirectory;
        var directory = new DirectoryInfo(root);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "test", "corpus")))
        {
            directory = directory.Parent;
        }

        Assert.IsNotNull(directory, "test/corpus was not found above " + root);
        var test = Path.Combine(directory!.FullName, "test");
        return new[] { "corpus", "corpus-real" }
            .Select(folder => Path.Combine(test, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories))
            .Where(f => f.EndsWith(".xps", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".oxps", StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Contains("malformed", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.Ordinal);
    }

    [TestMethod]
    public void EveryPageOfTheCommittedCorpus_Renders_AtTheSizeThePageGives()
    {
        var files = CorpusFiles().ToList();
        Assert.IsTrue(files.Count >= 5, "the committed corpus has files");

        var pages = 0;
        foreach (var file in files)
        {
            var package = XpsPackage.Load(file);
            using var renderer = new XpsRenderer(package);
            for (var i = 0; i < renderer.PageCount; i++)
            {
                var size = renderer.GetPageSize(i);
                var options = new XpsImageSaveOptions(XpsImageSaveFormat.Png) { PageIndex = i, Width = 160, Diagnostics = new XpsRenderDiagnostics() };
                using var bitmap = new Bitmap(new MemoryStream(renderer.RenderToImage(options)));
                var expectedHeight = (int)Math.Round(160 * size.Height / size.Width, MidpointRounding.AwayFromZero);
                Assert.AreEqual((160, Math.Max(1, expectedHeight)), (bitmap.Width, bitmap.Height), Path.GetFileName(file) + " page " + i);
                pages++;
            }
        }

        Assert.IsTrue(pages >= 5, "pages were rendered: " + pages);
    }

    // a page with fills, strokes with every cap, join and dash, arcs and curves, clips, transforms, alpha and nested canvases
    private static XpsPackage ShapesPage()
    {
        return Package(t =>
        {
            t.Children.Add(Rect(0, 0, 200, 100, Solid(250, 248, 240)));

            // fills: a rectangle, a circle from two arcs, a star with a hole
            t.Children.Add(Rect(10, 10, 40, 30, Solid(200, 40, 40)));
            var circle = new XpsPathFigure { StartPoint = new XpsPoint(60, 25), IsClosed = true };
            circle.Segments.Add(new XpsArcSegment { Point = new XpsPoint(90, 25), Size = new XpsSize(15, 15), SweepDirection = XpsSweepDirection.Clockwise });
            circle.Segments.Add(new XpsArcSegment { Point = new XpsPoint(60, 25), Size = new XpsSize(15, 15), SweepDirection = XpsSweepDirection.Clockwise });
            t.Children.Add(new XpsPathNode { Data = Geometry(circle), Fill = Solid(40, 90, 200), Stroke = Solid(0, 0, 0), StrokeThickness = 2 });
            var star = new XpsPathFigure { StartPoint = new XpsPoint(125, 8), IsClosed = true };
            star.Segments.Add(new XpsPolyLineSegment
            {
                Points = new[] { new XpsPoint(134, 42), new XpsPoint(107, 20), new XpsPoint(143, 20), new XpsPoint(116, 42) },
            });
            t.Children.Add(new XpsPathNode { Data = Geometry(star), Fill = Solid(30, 140, 60) });

            // strokes: caps, joins and dashes
            XpsPathFigure Zigzag(double x, double y)
            {
                var figure = new XpsPathFigure { StartPoint = new XpsPoint(x, y + 20) };
                figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(x + 12, y), new XpsPoint(x + 24, y + 20) } });
                return figure;
            }

            var y0 = 55.0;
            foreach (var (join, cap, x) in new[] { (XpsLineJoin.Miter, XpsLineCap.Flat, 8.0), (XpsLineJoin.Round, XpsLineCap.Round, 45.0), (XpsLineJoin.Bevel, XpsLineCap.Square, 82.0), (XpsLineJoin.Miter, XpsLineCap.Triangle, 119.0) })
            {
                t.Children.Add(new XpsPathNode
                {
                    Data = Geometry(Zigzag(x, y0)), Stroke = Solid(0, 0, 0), StrokeThickness = 6, StrokeLineJoin = join,
                    StrokeStartLineCap = cap, StrokeEndLineCap = cap,
                });
            }

            var dashed = new XpsPathFigure { StartPoint = new XpsPoint(150, 15) };
            dashed.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(190, 15), new XpsPoint(190, 45), new XpsPoint(150, 45) } });
            t.Children.Add(new XpsPathNode { Data = Geometry(dashed), Stroke = Solid(120, 0, 120), StrokeThickness = 3, StrokeDashArray = new[] { 2.0, 1.0 }, StrokeDashCap = XpsDashCap.Round });

            // a clipped, rotated canvas with half-transparent content
            var canvas = new XpsCanvasNode
            {
                RenderTransform = new XpsMatrixTransform { Matrix = new XpsMatrix(0.9, 0.35, -0.35, 0.9, 160, 55) },
                Clip = Geometry(new XpsPathFigure { StartPoint = new XpsPoint(0, 0), IsClosed = true, Segments = { new XpsPolyLineSegment { Points = new[] { new XpsPoint(30, 0), new XpsPoint(30, 30), new XpsPoint(0, 30) } } } }),
            };
            canvas.Children.Add(Rect(-10, -10, 60, 60, Solid(255, 140, 0, 160)));
            canvas.Children.Add(Rect(10, 10, 40, 40, Solid(0, 100, 255, 120)));
            t.Children.Add(canvas);

            // a curve
            var curve = new XpsPathFigure { StartPoint = new XpsPoint(10, 95), IsFilled = false };
            curve.Segments.Add(new XpsPolyBezierSegment { Points = new[] { new XpsPoint(40, 60), new XpsPoint(70, 100), new XpsPoint(100, 70) } });
            t.Children.Add(new XpsPathNode { Data = Geometry(curve), Stroke = Solid(0, 0, 0), StrokeThickness = 0.5 });
        }, 200, 100);
    }

    private static XpsPathGeometry Geometry(XpsPathFigure figure)
    {
        var geometry = new XpsPathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    [TestMethod]
    public void ShapesPage_MatchesItsGoldenImage()
    {
        var png = ShapesPage().RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 400 });

        GoldenImages.Verify("shapes-400x200", png);
    }

    [TestMethod]
    public void ShapesPage_DrawsSomethingOfEveryKind_AndReportsNothing()
    {
        var diagnostics = new XpsRenderDiagnostics();
        using var r = Rendered.Page(ShapesPage(), 400, 0, o => o.Diagnostics = diagnostics);

        Assert.AreEqual(0, diagnostics.Count, string.Join("; ", diagnostics.Items));
        Assert.IsTrue(r.Is(60, 40, 200, 40, 40), "the red rectangle");
        Assert.IsTrue(r.InkCount() > 10_000);
    }
}
