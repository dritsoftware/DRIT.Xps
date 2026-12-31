using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Serialization.GraphicsWriter;
using DRIT.Xps.Serialization.Mapping;
using DRIT.Xps.Serialization.XsdDto;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class XpsGraphicsWriterTests
{
    private static readonly XpsGraphicsWriter Writer = new();
    private static readonly XpsGraphicsDtoReader Reader = new();
    private static readonly XpsGraphicsMapper Mapper = new();

    private static readonly XNamespace Ns =
        "http://schemas.microsoft.com/xps/2005/06";

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static XpsFixedPageVisualTree BasicTree(double w = 816, double h = 1056) =>
        new() { Width = w, Height = h, Language = "en-US" };

    /// <summary>
    /// Round-trips a model through write → XML parse, returns the parsed XDocument.
    /// </summary>
    private static XDocument WriteAndParse(XpsFixedPageVisualTree tree)
    {
        string xml = Writer.WriteFixedPage(tree);
        return XDocument.Parse(xml);
    }

    /// <summary>
    /// Round-trips a model via write → read → map and returns the second model.
    /// </summary>
    private static XpsFixedPageVisualTree Roundtrip(XpsFixedPageVisualTree tree)
    {
        string xml = Writer.WriteFixedPage(tree);
        var dto = Reader.ReadFixedPage(xml);
        return Mapper.MapFixedPage(dto).Value;
    }

    // =========================================================================
    // FixedPage root element
    // =========================================================================

    [TestMethod]
    public void WriteFixedPage_RootElement_HasCorrectNamespace()
    {
        var doc = WriteAndParse(BasicTree());
        Assert.AreEqual(Ns + "FixedPage", doc.Root!.Name);
    }

    [TestMethod]
    public void WriteFixedPage_WidthHeight_RoundTrip()
    {
        var tree = BasicTree(595.28, 841.89);
        var rt = Roundtrip(tree);

        Assert.AreEqual(595.28, rt.Width,  1e-6);
        Assert.AreEqual(841.89, rt.Height, 1e-6);
    }

    [TestMethod]
    public void WriteFixedPage_Language_RoundTrip()
    {
        var tree = BasicTree();
        tree.Language = "fr-FR";
        var rt = Roundtrip(tree);
        Assert.AreEqual("fr-FR", rt.Language);
    }

    [TestMethod]
    public void WriteFixedPage_ContentAndBleedBox_RoundTrip()
    {
        var tree = BasicTree();
        tree.ContentBox = new XpsRect(10, 20, 796, 1016);
        tree.BleedBox   = new XpsRect(0, 0, 816, 1056);

        var rt = Roundtrip(tree);

        Assert.AreEqual(new XpsRect(10, 20, 796, 1016), rt.ContentBox);
        Assert.AreEqual(new XpsRect(0, 0, 816, 1056),   rt.BleedBox);
    }

    [TestMethod]
    public void WriteFixedPage_AbsentOptionals_NotEmitted()
    {
        var doc = WriteAndParse(BasicTree());
        var root = doc.Root!;

        Assert.IsNull(root.Attribute("ContentBox"));
        Assert.IsNull(root.Attribute("BleedBox"));
        Assert.IsNull(root.Attribute("NavigateUri"));
    }

    [TestMethod]
    public void WriteFixedPage_EmptyPage_NoChildElements()
    {
        var doc = WriteAndParse(BasicTree());
        // The only children should be property elements, not visual nodes.
        var visualChildren = doc.Root!.Elements(Ns + "Canvas")
            .Concat(doc.Root.Elements(Ns + "Path"))
            .Concat(doc.Root.Elements(Ns + "Glyphs"));
        Assert.AreEqual(0, visualChildren.Count());
    }

    // =========================================================================
    // Canvas
    // =========================================================================

    [TestMethod]
    public void WriteCanvas_BasicCanvas_RoundTrip()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsCanvasNode());
        var rt = Roundtrip(tree);

        Assert.AreEqual(1, rt.Children.Count);
        Assert.IsInstanceOfType<XpsCanvasNode>(rt.Children[0]);
    }

    [TestMethod]
    public void WriteCanvas_DefaultsElided()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsCanvasNode());
        var doc = WriteAndParse(tree);

        var canvas = doc.Root!.Element(Ns + "Canvas")!;
        Assert.IsNull(canvas.Attribute("SnapsToDevicePixels"));
        Assert.IsNull(canvas.Attribute("Opacity"));
        Assert.IsNull(canvas.Attribute("RenderOptions.EdgeMode"));
    }

    [TestMethod]
    public void WriteCanvas_NonDefaultAttributes_Emitted()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsCanvasNode
        {
            SnapsToDevicePixels = true,
            Opacity             = 0.5,
            UseAliasedEdgeMode  = true,
            Name                = "c1",
        });
        var doc = WriteAndParse(tree);
        var canvas = doc.Root!.Element(Ns + "Canvas")!;

        Assert.AreEqual("true", (string?)canvas.Attribute("SnapsToDevicePixels"));
        Assert.AreEqual("0.5",  (string?)canvas.Attribute("Opacity"));
        Assert.AreEqual("Aliased", (string?)canvas.Attribute("RenderOptions.EdgeMode"));
        Assert.AreEqual("c1",   (string?)canvas.Attribute("Name"));
    }

    [TestMethod]
    public void WriteCanvas_NestedCanvas_RoundTrip()
    {
        var tree = BasicTree();
        var outer = new XpsCanvasNode();
        outer.Children.Add(new XpsCanvasNode { Opacity = 0.75 });
        tree.Children.Add(outer);

        var rt = Roundtrip(tree);

        Assert.AreEqual(1, rt.Children.Count);
        var outerNode = (XpsCanvasNode)rt.Children[0];
        Assert.AreEqual(1, outerNode.Children.Count);
        Assert.AreEqual(0.75, ((XpsCanvasNode)outerNode.Children[0]).Opacity, 1e-9);
    }

    // =========================================================================
    // Path + SolidColorBrush (inline attribute form)
    // =========================================================================

    [TestMethod]
    public void WritePath_SolidFill_EmittedAsAttribute()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsPathNode
        {
            Fill = new XpsSolidColorBrush { Color = XpsColor.FromArgb(255, 255, 0, 0) },
        });

        var doc = WriteAndParse(tree);
        var path = doc.Root!.Element(Ns + "Path")!;

        // Inline attribute, no property element
        Assert.IsNotNull(path.Attribute("Fill"));
        Assert.IsNull(path.Element(Ns + "Path.Fill"));
    }

    [TestMethod]
    public void WritePath_SolidFillOpacity_EmittedAsPropertyElement()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsPathNode
        {
            Fill = new XpsSolidColorBrush
            {
                Color   = XpsColor.FromArgb(255, 255, 0, 0),
                Opacity = 0.5,
            },
        });

        var doc = WriteAndParse(tree);
        var path = doc.Root!.Element(Ns + "Path")!;

        // Must use property-element form since opacity != 1.0
        Assert.IsNull(path.Attribute("Fill"));
        Assert.IsNotNull(path.Element(Ns + "Path.Fill"));
    }

    [TestMethod]
    public void WritePath_StrokeDefaults_Elided()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsPathNode
        {
            Stroke          = new XpsSolidColorBrush { Color = XpsColor.Black },
            StrokeThickness = 1.0,   // default
            StrokeDashOffset = 0.0,  // default
            StrokeMiterLimit = 10.0, // default
        });

        var doc  = WriteAndParse(tree);
        var path = doc.Root!.Element(Ns + "Path")!;

        Assert.IsNull(path.Attribute("StrokeThickness"));
        Assert.IsNull(path.Attribute("StrokeDashOffset"));
        Assert.IsNull(path.Attribute("StrokeMiterLimit"));
    }

    [TestMethod]
    public void WritePath_NonDefaultStroke_Emitted()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsPathNode
        {
            Stroke           = new XpsSolidColorBrush { Color = XpsColor.Black },
            StrokeThickness  = 2.5,
            StrokeDashOffset = 1.0,
            StrokeMiterLimit = 5.0,
            StrokeDashCap    = XpsDashCap.Round,
            StrokeStartLineCap = XpsLineCap.Round,
            StrokeEndLineCap   = XpsLineCap.Round,
            StrokeLineJoin     = XpsLineJoin.Bevel,
            StrokeDashArray    = new List<double> { 2.0, 1.0 },
        });

        var doc  = WriteAndParse(tree);
        var path = doc.Root!.Element(Ns + "Path")!;

        Assert.AreEqual("2.5",   (string?)path.Attribute("StrokeThickness"));
        Assert.AreEqual("1",     (string?)path.Attribute("StrokeDashOffset"));
        Assert.AreEqual("5",     (string?)path.Attribute("StrokeMiterLimit"));
        Assert.AreEqual("Round", (string?)path.Attribute("StrokeDashCap"));
        Assert.AreEqual("Round", (string?)path.Attribute("StrokeStartLineCap"));
        Assert.AreEqual("Round", (string?)path.Attribute("StrokeEndLineCap"));
        Assert.AreEqual("Bevel", (string?)path.Attribute("StrokeLineJoin"));
        Assert.IsNotNull(path.Attribute("StrokeDashArray"));
    }

    // =========================================================================
    // Path + abbreviated PathGeometry
    // =========================================================================

    [TestMethod]
    public void WritePath_PolyLineGeometry_AbbreviatedAttributeForm()
    {
        var tree = BasicTree();
        var geom = new XpsPathGeometry();
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(10, 20) };
        figure.Segments.Add(new XpsPolyLineSegment
        {
            Points = new[] { new XpsPoint(50, 20), new XpsPoint(50, 80) },
        });
        geom.Figures.Add(figure);

        tree.Children.Add(new XpsPathNode { Data = geom });

        var doc  = WriteAndParse(tree);
        var path = doc.Root!.Element(Ns + "Path")!;

        // Geometry must be in the Data attribute, not a property element.
        Assert.IsNotNull(path.Attribute("Data"));
        Assert.IsNull(path.Element(Ns + "Path.Data"));

        string data = (string)path.Attribute("Data")!;
        Assert.IsTrue(data.StartsWith("M", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public void WritePath_PolyLineGeometry_RoundTrip()
    {
        var tree  = BasicTree();
        var geom  = new XpsPathGeometry();
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(10, 20), IsClosed = true };
        figure.Segments.Add(new XpsPolyLineSegment
        {
            Points = new[] { new XpsPoint(50, 20), new XpsPoint(50, 80) },
        });
        geom.Figures.Add(figure);
        tree.Children.Add(new XpsPathNode { Data = geom });

        var rt   = Roundtrip(tree);
        var path = (XpsPathNode)rt.Children[0];

        Assert.IsNotNull(path.Data);
        Assert.AreEqual(1, path.Data!.Figures.Count);
        var fig = path.Data.Figures[0];
        Assert.AreEqual(new XpsPoint(10, 20), fig.StartPoint);
        Assert.IsTrue(fig.IsClosed);
        Assert.AreEqual(1, fig.Segments.Count);
        var seg = (XpsPolyLineSegment)fig.Segments[0];
        Assert.AreEqual(2, seg.Points.Count);
        Assert.AreEqual(new XpsPoint(50, 20), seg.Points[0]);
        Assert.AreEqual(new XpsPoint(50, 80), seg.Points[1]);
    }

    [TestMethod]
    public void WritePath_NonZeroFillRule_EmittedAsPrefix()
    {
        var tree  = BasicTree();
        var geom  = new XpsPathGeometry { FillRule = XpsFillRule.NonZero };
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(0, 0) };
        figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(10, 0) } });
        geom.Figures.Add(figure);
        tree.Children.Add(new XpsPathNode { Data = geom });

        var doc  = WriteAndParse(tree);
        var path = doc.Root!.Element(Ns + "Path")!;

        string data = (string)path.Attribute("Data")!;
        Assert.IsTrue(data.TrimStart().StartsWith("F1", StringComparison.Ordinal));
    }

    [TestMethod]
    public void WritePath_BezierGeometry_RoundTrip()
    {
        var tree   = BasicTree();
        var geom   = new XpsPathGeometry();
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(0, 0) };
        figure.Segments.Add(new XpsPolyBezierSegment
        {
            Points = new[]
            {
                new XpsPoint(10, 40), new XpsPoint(30, 40), new XpsPoint(40, 0),
            },
        });
        geom.Figures.Add(figure);
        tree.Children.Add(new XpsPathNode { Data = geom });

        var rt   = Roundtrip(tree);
        var path = (XpsPathNode)rt.Children[0];

        Assert.AreEqual(1, path.Data!.Figures[0].Segments.Count);
        var seg = (XpsPolyBezierSegment)path.Data.Figures[0].Segments[0];
        Assert.AreEqual(3, seg.Points.Count);
        Assert.AreEqual(new XpsPoint(10, 40), seg.Points[0]);
        Assert.AreEqual(new XpsPoint(40, 0),  seg.Points[2]);
    }

    [TestMethod]
    public void WritePath_QuadraticGeometry_RoundTrip()
    {
        var tree   = BasicTree();
        var geom   = new XpsPathGeometry();
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(0, 0) };
        figure.Segments.Add(new XpsPolyQuadraticBezierSegment
        {
            Points = new[] { new XpsPoint(20, 40), new XpsPoint(40, 0) },
        });
        geom.Figures.Add(figure);
        tree.Children.Add(new XpsPathNode { Data = geom });

        var rt   = Roundtrip(tree);
        var path = (XpsPathNode)rt.Children[0];
        var seg  = (XpsPolyQuadraticBezierSegment)path.Data!.Figures[0].Segments[0];
        Assert.AreEqual(2, seg.Points.Count);
        Assert.AreEqual(new XpsPoint(20, 40), seg.Points[0]);
        Assert.AreEqual(new XpsPoint(40, 0),  seg.Points[1]);
    }

    [TestMethod]
    public void WritePath_ArcGeometry_RoundTrip()
    {
        var tree   = BasicTree();
        var geom   = new XpsPathGeometry();
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(0, 0) };
        figure.Segments.Add(new XpsArcSegment
        {
            Point          = new XpsPoint(100, 0),
            Size           = new XpsSize(50, 50),
            RotationAngle  = 0,
            IsLargeArc     = false,
            SweepDirection = XpsSweepDirection.Clockwise,
        });
        geom.Figures.Add(figure);
        tree.Children.Add(new XpsPathNode { Data = geom });

        var rt   = Roundtrip(tree);
        var seg  = (XpsArcSegment)((XpsPathNode)rt.Children[0]).Data!.Figures[0].Segments[0];
        Assert.AreEqual(new XpsPoint(100, 0), seg.Point);
        Assert.AreEqual(new XpsSize(50, 50),  seg.Size);
        Assert.IsFalse(seg.IsLargeArc);
        Assert.AreEqual(XpsSweepDirection.Clockwise, seg.SweepDirection);
    }

    [TestMethod]
    public void WritePath_StructuredArc_AlwaysWritesTheRequiredRotationAngle()
    {
        // a figure that is not filled cannot be written as abbreviated data, so the arc is a structured element
        var tree   = BasicTree();
        var geom   = new XpsPathGeometry();
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(0, 0), IsFilled = false };
        figure.Segments.Add(new XpsArcSegment { Point = new XpsPoint(100, 0), Size = new XpsSize(50, 50), SweepDirection = XpsSweepDirection.Clockwise });
        geom.Figures.Add(figure);
        tree.Children.Add(new XpsPathNode { Data = geom, Stroke = new XpsSolidColorBrush { Color = XpsColor.Black } });

        var xml = new XpsGraphicsWriter().WriteFixedPage(tree);
        var arc = System.Xml.Linq.XDocument.Parse(xml).Descendants(Ns + "ArcSegment").Single();

        Assert.AreEqual("0", (string?)arc.Attribute("RotationAngle"));
        var read = new DRIT.Xps.Serialization.GraphicsReader.XpsGraphicsReader().ReadFixedPage(xml);
        Assert.AreEqual(0, read.Diagnostics.Count, string.Join("; ", read.Diagnostics));
        Assert.AreEqual(0, ((XpsArcSegment)((XpsPathNode)read.Tree.Children[0]).Data!.Figures[0].Segments[0]).RotationAngle);
    }

    [TestMethod]
    public void WritePath_GeometryWithTransform_UsesStructuredElementForm()
    {
        var tree   = BasicTree();
        var geom   = new XpsPathGeometry
        {
            Transform = new XpsMatrixTransform { Matrix = new XpsMatrix(1, 0, 0, 1, 10, 20) },
        };
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(0, 0) };
        figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(10, 0) } });
        geom.Figures.Add(figure);
        tree.Children.Add(new XpsPathNode { Data = geom });

        var doc  = WriteAndParse(tree);
        var path = doc.Root!.Element(Ns + "Path")!;

        // Must use property-element form since geometry has a transform.
        Assert.IsNull(path.Attribute("Data"));
        var dataEl = path.Element(Ns + "Path.Data");
        Assert.IsNotNull(dataEl);
        var geomEl = dataEl!.Element(Ns + "PathGeometry");
        Assert.IsNotNull(geomEl);
    }

    [TestMethod]
    public void WritePath_GeometryWithTransform_RoundTrip()
    {
        var tree   = BasicTree();
        var geom   = new XpsPathGeometry
        {
            Transform = new XpsMatrixTransform { Matrix = new XpsMatrix(2, 0, 0, 2, 5, 10) },
            FillRule  = XpsFillRule.NonZero,
        };
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(0, 0) };
        figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(10, 0) } });
        geom.Figures.Add(figure);
        tree.Children.Add(new XpsPathNode { Data = geom });

        var rt   = Roundtrip(tree);
        var path = (XpsPathNode)rt.Children[0];

        Assert.IsNotNull(path.Data!.Transform);
        Assert.AreEqual(new XpsMatrix(2, 0, 0, 2, 5, 10), path.Data.Transform!.Matrix);
        Assert.AreEqual(XpsFillRule.NonZero, path.Data.FillRule);
    }

    // =========================================================================
    // Path + gradient brushes
    // =========================================================================

    [TestMethod]
    public void WritePath_LinearGradientBrush_PropertyElement()
    {
        var tree  = BasicTree();
        var brush = new XpsLinearGradientBrush
        {
            StartPoint = new XpsPoint(0, 0),
            EndPoint   = new XpsPoint(1, 0),
        };
        brush.GradientStops.Add(new XpsGradientStop
        {
            Color  = XpsColor.Black,
            Offset = 0,
        });
        brush.GradientStops.Add(new XpsGradientStop
        {
            Color  = XpsColor.FromArgb(255, 255, 255, 255),
            Offset = 1,
        });
        tree.Children.Add(new XpsPathNode { Fill = brush });

        var doc  = WriteAndParse(tree);
        var path = doc.Root!.Element(Ns + "Path")!;

        Assert.IsNull(path.Attribute("Fill"));
        var fillEl   = path.Element(Ns + "Path.Fill")!;
        var brushEl  = fillEl.Element(Ns + "LinearGradientBrush")!;
        Assert.IsNotNull(brushEl);
    }

    [TestMethod]
    public void WritePath_LinearGradientBrush_RoundTrip()
    {
        var tree  = BasicTree();
        var brush = new XpsLinearGradientBrush
        {
            StartPoint = new XpsPoint(0, 0),
            EndPoint   = new XpsPoint(1, 0),
            SpreadMethod = XpsSpreadMethod.Reflect,
        };
        brush.GradientStops.Add(new XpsGradientStop { Color = XpsColor.Black, Offset = 0 });
        brush.GradientStops.Add(new XpsGradientStop
        {
            Color  = XpsColor.FromArgb(255, 255, 0, 0),
            Offset = 1,
        });
        tree.Children.Add(new XpsPathNode { Fill = brush });

        var rt   = Roundtrip(tree);
        var path = (XpsPathNode)rt.Children[0];

        var rgb = (XpsLinearGradientBrush)path.Fill!;
        Assert.AreEqual(new XpsPoint(0, 0), rgb.StartPoint);
        Assert.AreEqual(new XpsPoint(1, 0), rgb.EndPoint);
        Assert.AreEqual(XpsSpreadMethod.Reflect, rgb.SpreadMethod);
        Assert.AreEqual(2, rgb.GradientStops.Count);
        Assert.AreEqual(0.0, rgb.GradientStops[0].Offset, 1e-9);
        Assert.AreEqual(1.0, rgb.GradientStops[1].Offset, 1e-9);
    }

    [TestMethod]
    public void WritePath_RadialGradientBrush_RoundTrip()
    {
        var tree  = BasicTree();
        var brush = new XpsRadialGradientBrush
        {
            Center         = new XpsPoint(0.5, 0.5),
            GradientOrigin = new XpsPoint(0.3, 0.3),
            RadiusX        = 0.4,
            RadiusY        = 0.4,
        };
        brush.GradientStops.Add(new XpsGradientStop { Color = XpsColor.Black, Offset = 0 });
        brush.GradientStops.Add(new XpsGradientStop
        {
            Color  = XpsColor.FromArgb(255, 255, 255, 255),
            Offset = 1,
        });
        tree.Children.Add(new XpsPathNode { Fill = brush });

        var rt = Roundtrip(tree);
        var node = (XpsPathNode)rt.Children[0];
        var rb = (XpsRadialGradientBrush)node.Fill!;

        Assert.AreEqual(0.3, rb.GradientOrigin.X, 1e-6);
        Assert.AreEqual(0.4, rb.RadiusX, 1e-6);
    }

    // =========================================================================
    // Path + ImageBrush
    // =========================================================================

    [TestMethod]
    public void WritePath_ImageBrush_RoundTrip()
    {
        var tree  = BasicTree();
        var brush = new XpsImageBrush
        {
            ImageSource  = "/Resources/Images/img.png",
            Viewport     = new XpsRect(0, 0, 1, 1),
            Viewbox      = new XpsRect(0, 0, 200, 100),
            TileMode     = XpsTileMode.Tile,
        };
        tree.Children.Add(new XpsPathNode { Fill = brush });

        var rt   = Roundtrip(tree);
        var node = (XpsPathNode)rt.Children[0];
        var ib   = (XpsImageBrush)node.Fill!;

        Assert.AreEqual("/Resources/Images/img.png", ib.ImageSource);
        Assert.AreEqual(new XpsRect(0, 0, 1, 1),    ib.Viewport);
        Assert.AreEqual(new XpsRect(0, 0, 200, 100), ib.Viewbox);
        Assert.AreEqual(XpsTileMode.Tile, ib.TileMode);
    }

    // =========================================================================
    // Path + VisualBrush
    // =========================================================================

    [TestMethod]
    public void WritePath_VisualBrush_RoundTrip()
    {
        var tree  = BasicTree();
        var inner = new XpsPathNode
        {
            Fill = new XpsSolidColorBrush { Color = XpsColor.Black },
        };
        var brush = new XpsVisualBrush
        {
            Visual   = inner,
            Viewport = new XpsRect(0, 0, 50, 50),
            Viewbox  = new XpsRect(0, 0, 50, 50),
        };
        tree.Children.Add(new XpsPathNode { Fill = brush });

        var rt   = Roundtrip(tree);
        var node = (XpsPathNode)rt.Children[0];
        var vb   = (XpsVisualBrush)node.Fill!;

        Assert.IsNotNull(vb.Visual);
        Assert.IsInstanceOfType<XpsPathNode>(vb.Visual);
        Assert.AreEqual(new XpsRect(0, 0, 50, 50), vb.Viewport);
    }

    // =========================================================================
    // Glyphs
    // =========================================================================

    [TestMethod]
    public void WriteGlyphs_RequiredAttributes_RoundTrip()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsGlyphsNode
        {
            FontUri             = "/fonts/Arial.ttf",
            FontRenderingEmSize = 12.0,
            OriginX             = 100.0,
            OriginY             = 200.0,
            UnicodeString       = "Hello",
        });

        var rt    = Roundtrip(tree);
        var glyph = (XpsGlyphsNode)rt.Children[0];

        Assert.AreEqual("/fonts/Arial.ttf", glyph.FontUri);
        Assert.AreEqual(12.0,  glyph.FontRenderingEmSize, 1e-9);
        Assert.AreEqual(100.0, glyph.OriginX, 1e-9);
        Assert.AreEqual(200.0, glyph.OriginY, 1e-9);
        Assert.AreEqual("Hello", glyph.UnicodeString);
    }

    [TestMethod]
    public void WriteGlyphs_Defaults_Elided()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsGlyphsNode
        {
            FontUri             = "/fonts/Arial.ttf",
            FontRenderingEmSize = 12.0,
            OriginX             = 0,
            OriginY             = 0,
        });

        var doc   = WriteAndParse(tree);
        var glyph = doc.Root!.Element(Ns + "Glyphs")!;

        Assert.IsNull(glyph.Attribute("StyleSimulations"));
        Assert.IsNull(glyph.Attribute("BidiLevel"));
        Assert.IsNull(glyph.Attribute("IsSideways"));
    }

    [TestMethod]
    public void WriteGlyphs_NonDefaultAttributes_Emitted()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsGlyphsNode
        {
            FontUri             = "/fonts/Arial.ttf",
            FontRenderingEmSize = 12.0,
            OriginX             = 0,
            OriginY             = 0,
            StyleSimulations    = XpsStyleSimulations.BoldSimulation,
            BidiLevel           = 1,
            IsSideways          = true,
        });

        var doc   = WriteAndParse(tree);
        var glyph = doc.Root!.Element(Ns + "Glyphs")!;

        Assert.AreEqual("BoldSimulation", (string?)glyph.Attribute("StyleSimulations"));
        Assert.AreEqual("1",              (string?)glyph.Attribute("BidiLevel"));
        Assert.AreEqual("true",           (string?)glyph.Attribute("IsSideways"));
    }

    // =========================================================================
    // RenderTransform
    // =========================================================================

    [TestMethod]
    public void WriteRenderTransform_NonIdentity_EmittedAsAttribute()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsPathNode
        {
            RenderTransform = new XpsMatrixTransform
            {
                Matrix = new XpsMatrix(2, 0, 0, 2, 10, 20),
            },
        });

        var doc  = WriteAndParse(tree);
        var path = doc.Root!.Element(Ns + "Path")!;

        Assert.IsNotNull(path.Attribute("RenderTransform"));
    }

    [TestMethod]
    public void WriteRenderTransform_NonIdentity_RoundTrip()
    {
        var tree = BasicTree();
        var matrix = new XpsMatrix(1, 0.5, 0, 1, 50, 100);
        tree.Children.Add(new XpsPathNode
        {
            RenderTransform = new XpsMatrixTransform { Matrix = matrix },
        });

        var rt   = Roundtrip(tree);
        var path = (XpsPathNode)rt.Children[0];

        Assert.IsNotNull(path.RenderTransform);
        Assert.AreEqual(matrix, path.RenderTransform!.Matrix);
    }

    [TestMethod]
    public void WriteRenderTransform_Identity_Elided()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsPathNode
        {
            RenderTransform = XpsMatrixTransform.Identity,
        });

        var doc  = WriteAndParse(tree);
        var path = doc.Root!.Element(Ns + "Path")!;

        Assert.IsNull(path.Attribute("RenderTransform"));
    }

    // =========================================================================
    // Clip geometry
    // =========================================================================

    [TestMethod]
    public void WriteClip_Abbreviated_EmittedAsAttribute()
    {
        var tree = BasicTree();
        var clip = new XpsPathGeometry();
        var fig  = new XpsPathFigure { StartPoint = new XpsPoint(0, 0), IsClosed = true };
        fig.Segments.Add(new XpsPolyLineSegment
        {
            Points = new[] { new XpsPoint(100, 0), new XpsPoint(100, 100), new XpsPoint(0, 100) },
        });
        clip.Figures.Add(fig);

        tree.Children.Add(new XpsPathNode { Clip = clip });

        var doc  = WriteAndParse(tree);
        var path = doc.Root!.Element(Ns + "Path")!;

        Assert.IsNotNull(path.Attribute("Clip"));
        Assert.IsNull(path.Element(Ns + "Path.Clip"));
    }

    // =========================================================================
    // OpacityMask
    // =========================================================================

    [TestMethod]
    public void WriteOpacityMask_SolidBrush_EmittedAsAttribute()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsCanvasNode
        {
            OpacityMask = new XpsSolidColorBrush { Color = XpsColor.Black },
        });

        var doc    = WriteAndParse(tree);
        var canvas = doc.Root!.Element(Ns + "Canvas")!;

        Assert.IsNotNull(canvas.Attribute("OpacityMask"));
    }

    // =========================================================================
    // Resource dictionary
    // =========================================================================

    [TestMethod]
    public void WriteResourceDictionary_SolidBrushEntry_RoundTrip()
    {
        var tree = BasicTree();
        tree.Resources = new XpsResourceDictionary();
        tree.Resources.Entries["redBrush"] =
            new XpsSolidColorBrush { Color = XpsColor.FromArgb(255, 200, 0, 0) };

        var doc  = WriteAndParse(tree);
        var resPropEl = doc.Root!.Element(Ns + "FixedPage.Resources");
        Assert.IsNotNull(resPropEl);
        var dictEl = resPropEl!.Element(Ns + "ResourceDictionary");
        Assert.IsNotNull(dictEl);
        var solidEl = dictEl!.Element(Ns + "SolidColorBrush");
        Assert.IsNotNull(solidEl);
    }

    [TestMethod]
    public void WriteResourceDictionary_TransformEntry_HasXKey()
    {
        var xNs = "http://schemas.microsoft.com/xps/2005/06/resourcedictionary-key"; // the namespace the standard gives x:Key

        var tree = BasicTree();
        tree.Resources = new XpsResourceDictionary();
        tree.Resources.Entries["myTransform"] =
            new XpsMatrixTransform { Matrix = new XpsMatrix(1, 0, 0, 1, 50, 50) };

        var doc   = WriteAndParse(tree);
        var dictEl = doc.Root!
            .Element(Ns + "FixedPage.Resources")!
            .Element(Ns + "ResourceDictionary")!;

        var matrixEl = dictEl.Element(Ns + "MatrixTransform");
        Assert.IsNotNull(matrixEl);
        Assert.AreEqual("myTransform",
            (string?)matrixEl!.Attribute(XNamespace.Get(xNs) + "Key"));
    }

    // =========================================================================
    // Multiple children / ordering
    // =========================================================================

    [TestMethod]
    public void WriteFixedPage_MultipleChildren_OrderPreserved()
    {
        var tree = BasicTree();
        tree.Children.Add(new XpsCanvasNode { Name = "first" });
        tree.Children.Add(new XpsPathNode  { });
        tree.Children.Add(new XpsGlyphsNode
        {
            FontUri             = "/f.ttf",
            FontRenderingEmSize = 10,
            OriginX             = 0,
            OriginY             = 0,
            Name                = "third",
        });

        var rt = Roundtrip(tree);

        Assert.AreEqual(3, rt.Children.Count);
        Assert.IsInstanceOfType<XpsCanvasNode>(rt.Children[0]);
        Assert.IsInstanceOfType<XpsPathNode>(rt.Children[1]);
        Assert.IsInstanceOfType<XpsGlyphsNode>(rt.Children[2]);
        Assert.AreEqual("first", rt.Children[0].Name);
        Assert.AreEqual("third", rt.Children[2].Name);
    }

    // =========================================================================
    // Full round-trip: parse → map → write → parse → map
    // =========================================================================

    [TestMethod]
    public void FullRoundTrip_TypicalPath_SemanticEquivalence()
    {
        const string source = """
            <FixedPage xmlns="http://schemas.microsoft.com/xps/2005/06"
                       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                       Width="816" Height="1056" xml:lang="en-US">
              <Path Fill="#FFFF0000"
                    Data="M10,20 L100,20 100,80 Z"/>
            </FixedPage>
            """;

        var dto1  = Reader.ReadFixedPage(source);
        var model1 = Mapper.MapFixedPage(dto1).Value;

        string xml2  = Writer.WriteFixedPage(model1);
        var dto2     = Reader.ReadFixedPage(xml2);
        var model2   = Mapper.MapFixedPage(dto2).Value;

        Assert.AreEqual(model1.Width,  model2.Width,  1e-9);
        Assert.AreEqual(model1.Height, model2.Height, 1e-9);
        Assert.AreEqual(1, model2.Children.Count);

        var path1 = (XpsPathNode)model1.Children[0];
        var path2 = (XpsPathNode)model2.Children[0];

        Assert.IsNotNull(path2.Fill);
        Assert.IsInstanceOfType<XpsSolidColorBrush>(path2.Fill);

        Assert.IsNotNull(path2.Data);
        Assert.AreEqual(path1.Data!.Figures.Count, path2.Data!.Figures.Count);
        Assert.AreEqual(path1.Data.Figures[0].StartPoint, path2.Data.Figures[0].StartPoint);
        Assert.IsTrue(path2.Data.Figures[0].IsClosed);
    }

    [TestMethod]
    public void FullRoundTrip_LinearGradient_StopsPreserved()
    {
        const string source = """
            <FixedPage xmlns="http://schemas.microsoft.com/xps/2005/06"
                       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                       Width="816" Height="1056" xml:lang="en-US">
              <Path>
                <Path.Fill>
                  <LinearGradientBrush StartPoint="0,0" EndPoint="1,0">
                    <LinearGradientBrush.GradientStops>
                      <GradientStop Color="#FF000000" Offset="0"/>
                      <GradientStop Color="#FFFFFFFF" Offset="1"/>
                    </LinearGradientBrush.GradientStops>
                  </LinearGradientBrush>
                </Path.Fill>
              </Path>
            </FixedPage>
            """;

        var model1 = Mapper.MapFixedPage(Reader.ReadFixedPage(source)).Value;
        var model2 = Mapper.MapFixedPage(Reader.ReadFixedPage(Writer.WriteFixedPage(model1))).Value;

        var brush2 = (XpsLinearGradientBrush)((XpsPathNode)model2.Children[0]).Fill!;
        Assert.AreEqual(2, brush2.GradientStops.Count);
        Assert.AreEqual(0.0, brush2.GradientStops[0].Offset, 1e-9);
        Assert.AreEqual(1.0, brush2.GradientStops[1].Offset, 1e-9);
    }
}
