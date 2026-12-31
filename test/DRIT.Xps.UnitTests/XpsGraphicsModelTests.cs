using System;
using System.Collections.Generic;
using System.Linq;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class XpsGraphicsModelTests
{
    // =========================================================================
    // Enums — value presence
    // =========================================================================

    [TestMethod]
    public void XpsFillRule_HasExpectedValues()
    {
        Assert.IsTrue(Enum.IsDefined(typeof(XpsFillRule), XpsFillRule.NonZero));
        Assert.IsTrue(Enum.IsDefined(typeof(XpsFillRule), XpsFillRule.EvenOdd));
    }

    [TestMethod]
    public void XpsDashCap_HasFourValues() =>
        Assert.AreEqual(4, Enum.GetValues<XpsDashCap>().Length);

    [TestMethod]
    public void XpsLineCap_HasFourValues() =>
        Assert.AreEqual(4, Enum.GetValues<XpsLineCap>().Length);

    [TestMethod]
    public void XpsLineJoin_HasThreeValues() =>
        Assert.AreEqual(3, Enum.GetValues<XpsLineJoin>().Length);

    [TestMethod]
    public void XpsSweepDirection_HasTwoValues() =>
        Assert.AreEqual(2, Enum.GetValues<XpsSweepDirection>().Length);

    [TestMethod]
    public void XpsSpreadMethod_HasThreeValues() =>
        Assert.AreEqual(3, Enum.GetValues<XpsSpreadMethod>().Length);

    [TestMethod]
    public void XpsTileMode_HasFiveValues() =>
        Assert.AreEqual(5, Enum.GetValues<XpsTileMode>().Length);

    [TestMethod]
    public void XpsStyleSimulations_FlagCombinations()
    {
        Assert.AreEqual(0, (int)XpsStyleSimulations.None);
        Assert.AreEqual(
            XpsStyleSimulations.ItalicSimulation | XpsStyleSimulations.BoldSimulation,
            XpsStyleSimulations.BoldItalicSimulation);
    }

    [TestMethod]
    public void XpsColorInterpolationMode_HasTwoValues() =>
        Assert.AreEqual(2, Enum.GetValues<XpsColorInterpolationMode>().Length);

    // =========================================================================
    // XpsColor
    // =========================================================================

    [TestMethod]
    public void XpsColor_FromSRgb_StoresChannels()
    {
        var c = XpsColor.FromSRgb(1f, 0.5f, 0.25f, 0.1f);
        Assert.AreEqual(XpsColorSpace.SRgb, c.ColorSpace);
        Assert.AreEqual(1f, c.A);
        Assert.AreEqual(0.5f, c.R);
        Assert.AreEqual(0.25f, c.G);
        Assert.AreEqual(0.1f, c.B);
    }

    [TestMethod]
    public void XpsColor_FromArgb_ConvertsToFloat()
    {
        var c = XpsColor.FromArgb(255, 255, 0, 0);
        Assert.AreEqual(XpsColorSpace.SRgb, c.ColorSpace);
        Assert.AreEqual(1f, c.A, 0.002f);
        Assert.AreEqual(1f, c.R, 0.002f);
        Assert.AreEqual(0f, c.G, 0.002f);
        Assert.AreEqual(0f, c.B, 0.002f);
    }

    [TestMethod]
    public void XpsColor_FromScRgb_ClampsAlpha()
    {
        var c = XpsColor.FromScRgb(2.0f, 1.5f, -0.1f, 0.4f);
        Assert.AreEqual(1f, c.A);         // clamped
        Assert.AreEqual(1.5f, c.R);       // HDR — not clamped
        Assert.AreEqual(XpsColorSpace.ScRgb, c.ColorSpace);
    }

    [TestMethod]
    public void XpsColor_Black_IsOpaqueSRgbBlack()
    {
        var b = XpsColor.Black;
        Assert.AreEqual(1f, b.A);
        Assert.AreEqual(0f, b.R);
        Assert.AreEqual(0f, b.G);
        Assert.AreEqual(0f, b.B);
        Assert.AreEqual(XpsColorSpace.SRgb, b.ColorSpace);
    }

    [TestMethod]
    public void XpsColor_Equality()
    {
        var a = XpsColor.FromSRgb(1f, 0.5f, 0.5f, 0.5f);
        var b = XpsColor.FromSRgb(1f, 0.5f, 0.5f, 0.5f);
        var c = XpsColor.FromSRgb(1f, 0f, 0f, 0f);
        Assert.AreEqual(a, b);
        Assert.AreNotEqual(a, c);
        Assert.IsTrue(a == b);
        Assert.IsTrue(a != c);
    }

    [TestMethod]
    public void XpsColor_ToString_SRgb_ProducesHexForm()
    {
        var c = XpsColor.FromArgb(255, 255, 0, 0);
        var s = c.ToString();
        // Should produce something like #FFFF0000
        Assert.IsTrue(s.StartsWith("#", StringComparison.Ordinal));
        Assert.AreEqual(9, s.Length);
    }

    [TestMethod]
    public void XpsColor_ToString_ScRgb_ProducesScForm()
    {
        var c = XpsColor.FromScRgb(1f, 0.5f, 0.5f, 0.5f);
        Assert.IsTrue(c.ToString().StartsWith("sc#", StringComparison.Ordinal));
    }

    // =========================================================================
    // XpsPoint
    // =========================================================================

    [TestMethod]
    public void XpsPoint_StoresCoordinates()
    {
        var p = new XpsPoint(3.5, 7.0);
        Assert.AreEqual(3.5, p.X);
        Assert.AreEqual(7.0, p.Y);
    }

    [TestMethod]
    public void XpsPoint_Zero_IsOrigin()
    {
        Assert.AreEqual(0, XpsPoint.Zero.X);
        Assert.AreEqual(0, XpsPoint.Zero.Y);
    }

    [TestMethod]
    public void XpsPoint_Equality()
    {
        var a = new XpsPoint(1, 2);
        var b = new XpsPoint(1, 2);
        var c = new XpsPoint(1, 3);
        Assert.AreEqual(a, b);
        Assert.AreNotEqual(a, c);
        Assert.IsTrue(a == b);
        Assert.IsTrue(a != c);
    }

    // =========================================================================
    // XpsMatrix
    // =========================================================================

    [TestMethod]
    public void XpsMatrix_Identity_HasCorrectValues()
    {
        var id = XpsMatrix.Identity;
        Assert.AreEqual(1, id.M11);
        Assert.AreEqual(0, id.M12);
        Assert.AreEqual(0, id.M21);
        Assert.AreEqual(1, id.M22);
        Assert.AreEqual(0, id.DX);
        Assert.AreEqual(0, id.DY);
        Assert.IsTrue(id.IsIdentity);
    }

    [TestMethod]
    public void XpsMatrix_NonIdentity_IsIdentityReturnsFalse()
    {
        var m = new XpsMatrix(1, 0, 0, 1, 10, 20);
        Assert.IsFalse(m.IsIdentity);
        Assert.AreEqual(10, m.DX);
        Assert.AreEqual(20, m.DY);
    }

    [TestMethod]
    public void XpsMatrix_Equality()
    {
        var a = new XpsMatrix(1, 0, 0, 1, 5, 5);
        var b = new XpsMatrix(1, 0, 0, 1, 5, 5);
        var c = new XpsMatrix(2, 0, 0, 2, 0, 0);
        Assert.AreEqual(a, b);
        Assert.AreNotEqual(a, c);
    }

    // =========================================================================
    // XpsRect
    // =========================================================================

    [TestMethod]
    public void XpsRect_StoresDimensions()
    {
        var r = new XpsRect(10, 20, 100, 200);
        Assert.AreEqual(10, r.Left);
        Assert.AreEqual(20, r.Top);
        Assert.AreEqual(100, r.Width);
        Assert.AreEqual(200, r.Height);
        Assert.AreEqual(110, r.Right);
        Assert.AreEqual(220, r.Bottom);
    }

    [TestMethod]
    public void XpsRect_Empty_IsZero()
    {
        var e = XpsRect.Empty;
        Assert.AreEqual(0, e.Width);
        Assert.AreEqual(0, e.Height);
    }

    // =========================================================================
    // XpsSize
    // =========================================================================

    [TestMethod]
    public void XpsSize_StoresWidthAndHeight()
    {
        var s = new XpsSize(50, 30);
        Assert.AreEqual(50, s.Width);
        Assert.AreEqual(30, s.Height);
    }

    // =========================================================================
    // Geometry class hierarchy and defaults
    // =========================================================================

    [TestMethod]
    public void XpsPathSegment_IsAbstract()
    {
        Assert.IsTrue(typeof(XpsPathSegment).IsAbstract);
    }

    [TestMethod]
    public void XpsPolyLineSegment_DefaultIsStroked()
    {
        var seg = new XpsPolyLineSegment();
        Assert.IsTrue(seg.IsStroked);
        Assert.IsNotNull(seg.Points);
        Assert.AreEqual(0, seg.Points.Count);
    }

    [TestMethod]
    public void XpsPolyBezierSegment_Inherits_XpsPathSegment()
    {
        Assert.IsInstanceOfType<XpsPathSegment>(new XpsPolyBezierSegment());
    }

    [TestMethod]
    public void XpsPolyQuadraticBezierSegment_Inherits_XpsPathSegment()
    {
        Assert.IsInstanceOfType<XpsPathSegment>(new XpsPolyQuadraticBezierSegment());
    }

    [TestMethod]
    public void XpsArcSegment_Inherits_XpsPathSegment_AndDefaultIsStroked()
    {
        var seg = new XpsArcSegment();
        Assert.IsInstanceOfType<XpsPathSegment>(seg);
        Assert.IsTrue(seg.IsStroked);
    }

    [TestMethod]
    public void XpsPathFigure_Defaults()
    {
        var fig = new XpsPathFigure();
        Assert.IsFalse(fig.IsClosed);
        Assert.IsTrue(fig.IsFilled);
        Assert.IsNotNull(fig.Segments);
        Assert.AreEqual(0, fig.Segments.Count);
    }

    [TestMethod]
    public void XpsPathGeometry_Defaults()
    {
        var geom = new XpsPathGeometry();
        Assert.AreEqual(XpsFillRule.EvenOdd, geom.FillRule);
        Assert.IsNull(geom.Transform);
        Assert.IsNotNull(geom.Figures);
        Assert.AreEqual(0, geom.Figures.Count);
    }

    // =========================================================================
    // Transform hierarchy and defaults
    // =========================================================================

    [TestMethod]
    public void XpsTransform_IsAbstract()
    {
        Assert.IsTrue(typeof(XpsTransform).IsAbstract);
    }

    [TestMethod]
    public void XpsMatrixTransform_Inherits_XpsTransform()
    {
        Assert.IsInstanceOfType<XpsTransform>(new XpsMatrixTransform());
    }

    [TestMethod]
    public void XpsMatrixTransform_DefaultIsIdentity()
    {
        var mt = new XpsMatrixTransform();
        Assert.IsTrue(mt.Matrix.IsIdentity);
    }

    [TestMethod]
    public void XpsMatrixTransform_IdentityProperty()
    {
        Assert.IsTrue(XpsMatrixTransform.Identity.Matrix.IsIdentity);
    }

    // =========================================================================
    // Brush hierarchy and defaults
    // =========================================================================

    [TestMethod]
    public void XpsBrush_IsAbstract()
    {
        Assert.IsTrue(typeof(XpsBrush).IsAbstract);
    }

    [TestMethod]
    public void XpsSolidColorBrush_Inherits_XpsBrush_DefaultOpacity()
    {
        var brush = new XpsSolidColorBrush();
        Assert.IsInstanceOfType<XpsBrush>(brush);
        Assert.AreEqual(1.0, brush.Opacity);
    }

    [TestMethod]
    public void XpsGradientBrush_IsAbstract()
    {
        Assert.IsTrue(typeof(XpsGradientBrush).IsAbstract);
    }

    [TestMethod]
    public void XpsLinearGradientBrush_Defaults()
    {
        var brush = new XpsLinearGradientBrush();
        Assert.IsInstanceOfType<XpsGradientBrush>(brush);
        Assert.AreEqual(XpsSpreadMethod.Pad, brush.SpreadMethod);
        Assert.AreEqual(XpsBrushMappingMode.Absolute, brush.MappingMode);
        Assert.AreEqual(
            XpsColorInterpolationMode.SRgbLinearInterpolation,
            brush.ColorInterpolationMode);
        Assert.AreEqual(XpsPoint.Zero, brush.StartPoint);
        Assert.AreEqual(new XpsPoint(1, 0), brush.EndPoint);
        Assert.IsNull(brush.Transform);
        Assert.IsNotNull(brush.GradientStops);
        Assert.AreEqual(0, brush.GradientStops.Count);
        Assert.AreEqual(1.0, brush.Opacity);
    }

    [TestMethod]
    public void XpsRadialGradientBrush_Defaults()
    {
        var brush = new XpsRadialGradientBrush();
        Assert.IsInstanceOfType<XpsGradientBrush>(brush);
        Assert.AreEqual(new XpsPoint(0.5, 0.5), brush.Center);
        Assert.AreEqual(0.5, brush.RadiusX);
        Assert.AreEqual(0.5, brush.RadiusY);
        Assert.AreEqual(new XpsPoint(0.5, 0.5), brush.GradientOrigin);
    }

    [TestMethod]
    public void XpsGradientStop_StoresColorAndOffset()
    {
        var stop = new XpsGradientStop
        {
            Color = XpsColor.FromArgb(255, 255, 0, 0),
            Offset = 0.5,
        };
        Assert.AreEqual(0.5, stop.Offset);
    }

    [TestMethod]
    public void XpsImageBrush_Defaults()
    {
        var brush = new XpsImageBrush();
        Assert.IsInstanceOfType<XpsBrush>(brush);
        Assert.AreEqual(XpsBrushMappingMode.Absolute, brush.ViewportUnits);
        Assert.AreEqual(XpsViewboxUnits.Absolute, brush.ViewboxUnits);
        Assert.AreEqual(XpsTileMode.None, brush.TileMode);
        Assert.IsNull(brush.Transform);
        Assert.AreEqual(1.0, brush.Opacity);
    }

    [TestMethod]
    public void XpsVisualBrush_Defaults()
    {
        var brush = new XpsVisualBrush();
        Assert.IsInstanceOfType<XpsBrush>(brush);
        Assert.IsNull(brush.Visual);
        Assert.AreEqual(XpsBrushMappingMode.Absolute, brush.ViewportUnits);
        Assert.AreEqual(XpsViewboxUnits.Absolute, brush.ViewboxUnits);
        Assert.AreEqual(XpsTileMode.None, brush.TileMode);
        Assert.IsNull(brush.Transform);
    }

    // =========================================================================
    // Visual node hierarchy and defaults
    // =========================================================================

    [TestMethod]
    public void XpsVisualNode_IsAbstract()
    {
        Assert.IsTrue(typeof(XpsVisualNode).IsAbstract);
    }

    [TestMethod]
    public void XpsCanvasNode_Inherits_XpsVisualNode_Defaults()
    {
        var canvas = new XpsCanvasNode();
        Assert.IsInstanceOfType<XpsVisualNode>(canvas);
        Assert.AreEqual(1.0, canvas.Opacity);
        Assert.IsFalse(canvas.UseAliasedEdgeMode);
        Assert.IsFalse(canvas.SnapsToDevicePixels);
        Assert.IsNull(canvas.RenderTransform);
        Assert.IsNull(canvas.Clip);
        Assert.IsNull(canvas.OpacityMask);
        Assert.IsNull(canvas.Resources);
        Assert.IsNotNull(canvas.Children);
        Assert.AreEqual(0, canvas.Children.Count);
    }

    [TestMethod]
    public void XpsPathNode_Inherits_XpsVisualNode_Defaults()
    {
        var path = new XpsPathNode();
        Assert.IsInstanceOfType<XpsVisualNode>(path);
        Assert.AreEqual(1.0, path.Opacity);
        Assert.AreEqual(1.0, path.StrokeThickness);
        Assert.AreEqual(0.0, path.StrokeDashOffset);
        Assert.AreEqual(10.0, path.StrokeMiterLimit);
        Assert.AreEqual(XpsDashCap.Flat, path.StrokeDashCap);
        Assert.AreEqual(XpsLineCap.Flat, path.StrokeStartLineCap);
        Assert.AreEqual(XpsLineCap.Flat, path.StrokeEndLineCap);
        Assert.AreEqual(XpsLineJoin.Miter, path.StrokeLineJoin);
        Assert.IsNull(path.Data);
        Assert.IsNull(path.Fill);
        Assert.IsNull(path.Stroke);
        Assert.IsNull(path.StrokeDashArray);
    }

    [TestMethod]
    public void XpsGlyphsNode_Inherits_XpsVisualNode_Defaults()
    {
        var glyphs = new XpsGlyphsNode();
        Assert.IsInstanceOfType<XpsVisualNode>(glyphs);
        Assert.AreEqual(1.0, glyphs.Opacity);
        Assert.AreEqual(string.Empty, glyphs.FontUri);
        Assert.AreEqual(XpsStyleSimulations.None, glyphs.StyleSimulations);
        Assert.AreEqual(0, glyphs.BidiLevel);
        Assert.IsFalse(glyphs.IsSideways);
        Assert.IsNull(glyphs.Fill);
    }

    // =========================================================================
    // XpsFixedPageVisualTree
    // =========================================================================

    [TestMethod]
    public void XpsFixedPageVisualTree_ChildrenCollectionInitialized()
    {
        var tree = new XpsFixedPageVisualTree { Width = 816, Height = 1056 };
        Assert.AreEqual(816, tree.Width);
        Assert.AreEqual(1056, tree.Height);
        Assert.IsNotNull(tree.Children);
        Assert.AreEqual(0, tree.Children.Count);
        Assert.IsNull(tree.ContentBox);
        Assert.IsNull(tree.BleedBox);
        Assert.IsNull(tree.Resources);
    }

    // =========================================================================
    // XpsResourceDictionary
    // =========================================================================

    [TestMethod]
    public void XpsResourceDictionary_AcceptsTypedEntries()
    {
        var dict = new XpsResourceDictionary();
        var brush = new XpsSolidColorBrush { Color = XpsColor.Black };
        dict.Entries["RedBrush"] = brush;

        Assert.IsTrue(dict.Entries.ContainsKey("RedBrush"));
        Assert.IsInstanceOfType<XpsSolidColorBrush>(dict.Entries["RedBrush"]);
    }

    [TestMethod]
    public void XpsResourceDictionary_KeyComparison_IsOrdinal()
    {
        var dict = new XpsResourceDictionary();
        dict.Entries["key"] = new XpsSolidColorBrush();
        Assert.IsTrue(dict.Entries.ContainsKey("key"));
        Assert.IsFalse(dict.Entries.ContainsKey("KEY"));
    }

    // =========================================================================
    // Object graph: build a small scene and verify topology
    // =========================================================================

    [TestMethod]
    public void BuildScene_CanvasWithPathChild_TopologyIsCorrect()
    {
        var tree = new XpsFixedPageVisualTree { Width = 816, Height = 1056, Language = "en" };

        var canvas = new XpsCanvasNode
        {
            RenderTransform = new XpsMatrixTransform
            {
                Matrix = new XpsMatrix(1, 0, 0, 1, 50, 100),
            },
        };

        var path = new XpsPathNode
        {
            Data = new XpsPathGeometry
            {
                FillRule = XpsFillRule.NonZero,
                Figures =
                {
                    new XpsPathFigure
                    {
                        StartPoint = new XpsPoint(0, 0),
                        IsClosed = true,
                        Segments =
                        {
                            new XpsPolyLineSegment
                            {
                                Points = new List<XpsPoint>
                                {
                                    new(100, 0), new(100, 100), new(0, 100),
                                },
                            },
                        },
                    },
                },
            },
            Fill = new XpsSolidColorBrush
            {
                Color = XpsColor.FromArgb(255, 255, 0, 0),
            },
            Stroke = new XpsLinearGradientBrush
            {
                StartPoint = new XpsPoint(0, 0),
                EndPoint = new XpsPoint(1, 0),
                GradientStops =
                {
                    new XpsGradientStop { Color = XpsColor.Black, Offset = 0 },
                    new XpsGradientStop { Color = XpsColor.FromArgb(255, 255, 255, 255), Offset = 1 },
                },
            },
        };

        canvas.Children.Add(path);
        tree.Children.Add(canvas);

        // Verify topology
        Assert.AreEqual(1, tree.Children.Count);
        var topCanvas = (XpsCanvasNode)tree.Children[0];
        Assert.IsNotNull(topCanvas.RenderTransform);
        Assert.AreEqual(50, topCanvas.RenderTransform!.Matrix.DX);

        var childPath = (XpsPathNode)topCanvas.Children[0];
        var figure = childPath.Data!.Figures[0];
        Assert.AreEqual(new XpsPoint(0, 0), figure.StartPoint);
        Assert.IsTrue(figure.IsClosed);

        var polyLine = (XpsPolyLineSegment)figure.Segments[0];
        Assert.AreEqual(3, polyLine.Points.Count);

        var gradient = (XpsLinearGradientBrush)childPath.Stroke!;
        Assert.AreEqual(2, gradient.GradientStops.Count);
        Assert.AreEqual(0.0, gradient.GradientStops[0].Offset);
        Assert.AreEqual(1.0, gradient.GradientStops[1].Offset);
    }

    [TestMethod]
    public void BuildScene_GlyphsWithFill()
    {
        var glyphs = new XpsGlyphsNode
        {
            FontUri = "/Resources/Fonts/arial.ttf",
            FontRenderingEmSize = 12,
            OriginX = 72,
            OriginY = 96,
            UnicodeString = "Hello world",
            Fill = new XpsSolidColorBrush { Color = XpsColor.Black },
        };

        Assert.IsNotNull(glyphs.Fill);
        Assert.IsInstanceOfType<XpsSolidColorBrush>(glyphs.Fill);
        Assert.AreEqual("Hello world", glyphs.UnicodeString);
        Assert.AreEqual("/Resources/Fonts/arial.ttf", glyphs.FontUri);
    }

    [TestMethod]
    public void BuildScene_ArcSegmentInFigure()
    {
        var arc = new XpsArcSegment
        {
            Point = new XpsPoint(100, 0),
            Size = new XpsSize(50, 50),
            RotationAngle = 45,
            IsLargeArc = true,
            SweepDirection = XpsSweepDirection.Clockwise,
            IsStroked = true,
        };

        var figure = new XpsPathFigure
        {
            StartPoint = new XpsPoint(0, 0),
            Segments = { arc },
        };

        Assert.AreEqual(1, figure.Segments.Count);
        var segment = (XpsArcSegment)figure.Segments[0];
        Assert.AreEqual(XpsSweepDirection.Clockwise, segment.SweepDirection);
        Assert.AreEqual(new XpsSize(50, 50), segment.Size);
    }
}
