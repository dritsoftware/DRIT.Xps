using System.Collections.Generic;
using System.Linq;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Serialization.Mapping;
using DRIT.Xps.Serialization.XsdDto;
using DRIT.Xps.Validation;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class XpsGraphicsMapperTests
{
    private static readonly XpsGraphicsMapper Mapper = new();

    // ── Helpers ────────────────────────────────────────────────────────────────

    private static XpsFixedPageDto BasicPage(string? w = "816", string? h = "1056", string? lang = "en-US") =>
        new() { Width = w is null ? null : double.Parse(w), Height = h is null ? null : double.Parse(h), Language = lang };

    private static bool HasIssue(IReadOnlyList<ValidationIssue> issues, string codeContains, ValidationSeverity? sev = null) =>
        issues.Any(i => i.Code.Contains(codeContains) && (sev is null || i.Severity == sev));

    // =========================================================================
    // FixedPage
    // =========================================================================

    [TestMethod]
    public void MapFixedPage_MinimalPage_SetsWidthHeightLanguage()
    {
        var result = Mapper.MapFixedPage(BasicPage());

        Assert.AreEqual(816d, result.Value.Width);
        Assert.AreEqual(1056d, result.Value.Height);
        Assert.AreEqual("en-US", result.Value.Language);
        Assert.AreEqual(0, result.Issues.Count);
    }

    [TestMethod]
    public void MapFixedPage_MissingWidth_EmitsWarning()
    {
        var dto = new XpsFixedPageDto { Height = 1056d, Language = "en" };
        var result = Mapper.MapFixedPage(dto);

        Assert.IsTrue(HasIssue(result.Issues, "MISSING_WIDTH", ValidationSeverity.Warning));
    }

    [TestMethod]
    public void MapFixedPage_MissingHeight_EmitsWarning()
    {
        var dto = new XpsFixedPageDto { Width = 816d, Language = "en" };
        var result = Mapper.MapFixedPage(dto);

        Assert.IsTrue(HasIssue(result.Issues, "MISSING_HEIGHT", ValidationSeverity.Warning));
    }

    [TestMethod]
    public void MapFixedPage_ContentAndBleedBox_Parsed()
    {
        var dto = BasicPage();
        dto.ContentBox = "10,20,796,1016";
        dto.BleedBox   = "0,0,816,1056";
        var result = Mapper.MapFixedPage(dto);

        Assert.AreEqual(new XpsRect(10, 20, 796, 1016), result.Value.ContentBox);
        Assert.AreEqual(new XpsRect(0, 0, 816, 1056), result.Value.BleedBox);
        Assert.AreEqual(0, result.Issues.Count);
    }

    [TestMethod]
    public void MapFixedPage_InvalidContentBox_EmitsWarning()
    {
        var dto = BasicPage();
        dto.ContentBox = "not,valid";
        var result = Mapper.MapFixedPage(dto);

        Assert.IsNull(result.Value.ContentBox);
        Assert.IsTrue(HasIssue(result.Issues, "INVALID_CONTENTBOX", ValidationSeverity.Warning));
    }

    [TestMethod]
    public void MapFixedPage_NoResources_ResourcesNull()
    {
        var result = Mapper.MapFixedPage(BasicPage());
        Assert.IsNull(result.Value.Resources);
    }

    [TestMethod]
    public void MapFixedPage_NavigateUri_Copied()
    {
        var dto = BasicPage();
        dto.NavigateUri = "http://example.com";
        var result = Mapper.MapFixedPage(dto);

        Assert.AreEqual("http://example.com", result.Value.NavigateUri);
    }

    // =========================================================================
    // Canvas
    // =========================================================================

    [TestMethod]
    public void MapCanvas_DefaultProperties_AppliedCorrectly()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsCanvasDto());
        var result = Mapper.MapFixedPage(dto);

        var canvas = (XpsCanvasNode)result.Value.Children[0];
        Assert.IsFalse(canvas.SnapsToDevicePixels);
        Assert.IsNull(canvas.Uid);
        Assert.IsNull(canvas.Resources);
        Assert.AreEqual(0, canvas.Children.Count);
        Assert.AreEqual(1.0, canvas.Opacity);
    }

    [TestMethod]
    public void MapCanvas_WithUidAndSnapsToDevicePixels()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsCanvasDto { Uid = "canv1", SnapsToDevicePixels = true });
        var result = Mapper.MapFixedPage(dto);

        var canvas = (XpsCanvasNode)result.Value.Children[0];
        Assert.AreEqual("canv1", canvas.Uid);
        Assert.IsTrue(canvas.SnapsToDevicePixels);
    }

    [TestMethod]
    public void MapCanvas_NestedChildren_PreservesOrder()
    {
        var pageDto = BasicPage();
        var canvasDto = new XpsCanvasDto();
        canvasDto.Children.Add(new XpsPathDto());
        canvasDto.Children.Add(new XpsGlyphsDto
        {
            FontUri = "/fonts/a.ttf",
            FontRenderingEmSize = 12,
            OriginX = 10,
            OriginY = 20,
        });
        pageDto.Children.Add(canvasDto);
        var result = Mapper.MapFixedPage(pageDto);

        var canvas = (XpsCanvasNode)result.Value.Children[0];
        Assert.AreEqual(2, canvas.Children.Count);
        Assert.IsInstanceOfType<XpsPathNode>(canvas.Children[0]);
        Assert.IsInstanceOfType<XpsGlyphsNode>(canvas.Children[1]);
    }

    // =========================================================================
    // Path
    // =========================================================================

    [TestMethod]
    public void MapPath_FillAttributeColorShorthand_CreatesSolidColorBrush()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { FillAttribute = "#FFFF0000" });
        var result = Mapper.MapFixedPage(dto);

        var path = (XpsPathNode)result.Value.Children[0];
        var brush = (XpsSolidColorBrush)path.Fill!;
        Assert.AreEqual(XpsColor.FromArgb(0xFF, 0xFF, 0, 0), brush.Color);
    }

    [TestMethod]
    public void MapPath_StrokeAttribute_CreatesSolidColorBrush()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { StrokeAttribute = "#FF0000FF" });
        var result = Mapper.MapFixedPage(dto);

        var path = (XpsPathNode)result.Value.Children[0];
        var brush = (XpsSolidColorBrush)path.Stroke!;
        Assert.AreEqual(XpsColor.FromArgb(0xFF, 0, 0, 0xFF), brush.Color);
    }

    [TestMethod]
    public void MapPath_StrokeStylingDefaults_Applied()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto());
        var result = Mapper.MapFixedPage(dto);

        var path = (XpsPathNode)result.Value.Children[0];
        Assert.AreEqual(1.0, path.StrokeThickness);
        Assert.AreEqual(0.0, path.StrokeDashOffset);
        Assert.AreEqual(10.0, path.StrokeMiterLimit);
        Assert.AreEqual(XpsDashCap.Flat, path.StrokeDashCap);
        Assert.AreEqual(XpsLineCap.Flat, path.StrokeStartLineCap);
        Assert.AreEqual(XpsLineCap.Flat, path.StrokeEndLineCap);
        Assert.AreEqual(XpsLineJoin.Miter, path.StrokeLineJoin);
        Assert.IsNull(path.StrokeDashArray);
    }

    [TestMethod]
    public void MapPath_StrokeDashArray_ParsedAsDoubles()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { StrokeDashArray = "4 2 1 2" });
        var result = Mapper.MapFixedPage(dto);

        var path = (XpsPathNode)result.Value.Children[0];
        CollectionAssert.AreEqual(new[] { 4.0, 2.0, 1.0, 2.0 }, path.StrokeDashArray!.ToList());
    }

    [TestMethod]
    public void MapPath_StrokeEnums_ParsedCorrectly()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto
        {
            StrokeDashCap      = "Round",
            StrokeStartLineCap = "Square",
            StrokeEndLineCap   = "Triangle",
            StrokeLineJoin     = "Bevel",
        });
        var result = Mapper.MapFixedPage(dto);

        var path = (XpsPathNode)result.Value.Children[0];
        Assert.AreEqual(XpsDashCap.Round, path.StrokeDashCap);
        Assert.AreEqual(XpsLineCap.Square, path.StrokeStartLineCap);
        Assert.AreEqual(XpsLineCap.Triangle, path.StrokeEndLineCap);
        Assert.AreEqual(XpsLineJoin.Bevel, path.StrokeLineJoin);
    }

    // =========================================================================
    // Glyphs
    // =========================================================================

    [TestMethod]
    public void MapGlyphs_RequiredFields_Mapped()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsGlyphsDto
        {
            FontUri             = "/fonts/arial.ttf",
            FontRenderingEmSize = 24.0,
            OriginX             = 100.0,
            OriginY             = 200.0,
            UnicodeString       = "Hello",
        });
        var result = Mapper.MapFixedPage(dto);
        Assert.AreEqual(0, result.Issues.Count);

        var glyphs = (XpsGlyphsNode)result.Value.Children[0];
        Assert.AreEqual("/fonts/arial.ttf", glyphs.FontUri);
        Assert.AreEqual(24.0, glyphs.FontRenderingEmSize);
        Assert.AreEqual(100.0, glyphs.OriginX);
        Assert.AreEqual(200.0, glyphs.OriginY);
        Assert.AreEqual("Hello", glyphs.UnicodeString);
    }

    [TestMethod]
    public void MapGlyphs_MissingRequired_EmitsWarnings()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsGlyphsDto());
        var result = Mapper.MapFixedPage(dto);

        Assert.IsTrue(HasIssue(result.Issues, "MISSING_FONTURI"));
        Assert.IsTrue(HasIssue(result.Issues, "MISSING_EMSIZEX"));
        Assert.IsTrue(HasIssue(result.Issues, "MISSING_ORIGINX"));
        Assert.IsTrue(HasIssue(result.Issues, "MISSING_ORIGINY"));
    }

    [TestMethod]
    public void MapGlyphs_StyleSimulations_Parsed()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsGlyphsDto
        {
            FontUri = "/f.ttf", FontRenderingEmSize = 12, OriginX = 0, OriginY = 0,
            StyleSimulations = "BoldItalicSimulation",
        });
        var result = Mapper.MapFixedPage(dto);

        var glyphs = (XpsGlyphsNode)result.Value.Children[0];
        Assert.AreEqual(XpsStyleSimulations.BoldItalicSimulation, glyphs.StyleSimulations);
    }

    // =========================================================================
    // VisualNode base properties
    // =========================================================================

    [TestMethod]
    public void MapVisualNode_Opacity_AppliedFromDto()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { Opacity = 0.5 });
        var result = Mapper.MapFixedPage(dto);

        Assert.AreEqual(0.5, ((XpsPathNode)result.Value.Children[0]).Opacity);
    }

    [TestMethod]
    public void MapVisualNode_DefaultOpacity_IsOne()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto());
        var result = Mapper.MapFixedPage(dto);

        Assert.AreEqual(1.0, ((XpsPathNode)result.Value.Children[0]).Opacity);
    }

    [TestMethod]
    public void MapVisualNode_NameAndNavigateUri_Copied()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { Name = "path1", NavigateUri = "http://x.com" });
        var result = Mapper.MapFixedPage(dto);

        var node = (XpsPathNode)result.Value.Children[0];
        Assert.AreEqual("path1", node.Name);
        Assert.AreEqual("http://x.com", node.NavigateUri);
    }

    [TestMethod]
    public void MapVisualNode_RenderTransformAttributeMatrix_Parsed()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { RenderTransformAttribute = "2,0,0,2,10,20" });
        var result = Mapper.MapFixedPage(dto);

        var node = (XpsPathNode)result.Value.Children[0];
        var expected = new XpsMatrix(2, 0, 0, 2, 10, 20);
        Assert.AreEqual(expected, node.RenderTransform!.Matrix);
    }

    [TestMethod]
    public void MapVisualNode_RenderTransformElement_TakesPriorityOverAttribute()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto
        {
            RenderTransformElement  = new XpsMatrixTransformDto { Matrix = "3,0,0,3,0,0" },
            RenderTransformAttribute = "1,0,0,1,0,0",   // should be ignored
        });
        var result = Mapper.MapFixedPage(dto);

        var node = (XpsPathNode)result.Value.Children[0];
        Assert.AreEqual(new XpsMatrix(3, 0, 0, 3, 0, 0), node.RenderTransform!.Matrix);
    }

    // =========================================================================
    // SolidColorBrush
    // =========================================================================

    [TestMethod]
    public void MapSolidColorBrush_SRgbHex8_ParsedCorrectly()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto
        {
            FillElement = new XpsSolidColorBrushDto { Color = "#FF800040" }
        });
        var result = Mapper.MapFixedPage(dto);

        var brush = (XpsSolidColorBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.AreEqual(XpsColor.FromArgb(0xFF, 0x80, 0x00, 0x40), brush.Color);
    }

    [TestMethod]
    public void MapSolidColorBrush_ScRgb_ParsedCorrectly()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto
        {
            FillElement = new XpsSolidColorBrushDto { Color = "sc#1,0.5,0,0.5" }
        });
        var result = Mapper.MapFixedPage(dto);

        var brush = (XpsSolidColorBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.AreEqual(XpsColorSpace.ScRgb, brush.Color.ColorSpace);
        Assert.AreEqual(0.5f, brush.Color.R, 1e-5f);
    }

    [TestMethod]
    public void MapSolidColorBrush_InvalidColor_FallsBackToBlackWithWarning()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto
        {
            FillElement = new XpsSolidColorBrushDto { Color = "BADCOLOR" }
        });
        var result = Mapper.MapFixedPage(dto);

        var brush = (XpsSolidColorBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.AreEqual(XpsColor.Black, brush.Color);
        Assert.IsTrue(HasIssue(result.Issues, "SOLIDCOLOR_INVALID_COLOR", ValidationSeverity.Warning));
    }

    [TestMethod]
    public void MapSolidColorBrush_OpacityApplied()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto
        {
            FillElement = new XpsSolidColorBrushDto { Color = "#FFFFFFFF", Opacity = 0.7 }
        });
        var result = Mapper.MapFixedPage(dto);

        var brush = (XpsSolidColorBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.AreEqual(0.7, brush.Opacity, 1e-9);
    }

    // =========================================================================
    // LinearGradientBrush
    // =========================================================================

    [TestMethod]
    public void MapLinearGradientBrush_TwoStops_Mapped()
    {
        var brushDto = new XpsLinearGradientBrushDto
        {
            StartPoint = "0,0",
            EndPoint   = "1,1",
        };
        brushDto.GradientStops.Add(new XpsGradientStopDto { Color = "#FFFF0000", Offset = 0.0 });
        brushDto.GradientStops.Add(new XpsGradientStopDto { Color = "#FF0000FF", Offset = 1.0 });

        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { FillElement = brushDto });
        var result = Mapper.MapFixedPage(dto);

        var brush = (XpsLinearGradientBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.AreEqual(new XpsPoint(0, 0), brush.StartPoint);
        Assert.AreEqual(new XpsPoint(1, 1), brush.EndPoint);
        Assert.AreEqual(2, brush.GradientStops.Count);
        Assert.AreEqual(0.0, brush.GradientStops[0].Offset);
        Assert.AreEqual(1.0, brush.GradientStops[1].Offset);
    }

    [TestMethod]
    public void MapLinearGradientBrush_Defaults_Applied()
    {
        var brushDto = new XpsLinearGradientBrushDto();
        brushDto.GradientStops.Add(new XpsGradientStopDto { Color = "#FFFFFFFF", Offset = 0.5 });

        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { FillElement = brushDto });
        var result = Mapper.MapFixedPage(dto);

        var brush = (XpsLinearGradientBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.AreEqual(XpsSpreadMethod.Pad, brush.SpreadMethod);
        Assert.AreEqual(XpsBrushMappingMode.Absolute, brush.MappingMode);
        Assert.AreEqual(XpsColorInterpolationMode.SRgbLinearInterpolation, brush.ColorInterpolationMode);
        Assert.AreEqual(XpsPoint.Zero, brush.StartPoint);
        Assert.AreEqual(new XpsPoint(1, 0), brush.EndPoint);
    }

    // =========================================================================
    // RadialGradientBrush
    // =========================================================================

    [TestMethod]
    public void MapRadialGradientBrush_Defaults_Applied()
    {
        var brushDto = new XpsRadialGradientBrushDto();
        brushDto.GradientStops.Add(new XpsGradientStopDto { Color = "#FFFFFFFF", Offset = 0.0 });

        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { FillElement = brushDto });
        var result = Mapper.MapFixedPage(dto);

        var brush = (XpsRadialGradientBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.AreEqual(new XpsPoint(0.5, 0.5), brush.Center);
        Assert.AreEqual(0.5, brush.RadiusX);
        Assert.AreEqual(0.5, brush.RadiusY);
        Assert.AreEqual(new XpsPoint(0.5, 0.5), brush.GradientOrigin);
    }

    [TestMethod]
    public void MapRadialGradientBrush_ExplicitValues_Mapped()
    {
        var brushDto = new XpsRadialGradientBrushDto
        {
            Center = "0.3,0.4", RadiusX = 0.2, RadiusY = 0.1,
            GradientOrigin = "0.25,0.35",
        };
        brushDto.GradientStops.Add(new XpsGradientStopDto { Color = "#FFFFFFFF", Offset = 0.0 });

        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { FillElement = brushDto });
        var result = Mapper.MapFixedPage(dto);

        var brush = (XpsRadialGradientBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.AreEqual(new XpsPoint(0.3, 0.4), brush.Center);
        Assert.AreEqual(0.2, brush.RadiusX, 1e-9);
        Assert.AreEqual(0.1, brush.RadiusY, 1e-9);
        Assert.AreEqual(new XpsPoint(0.25, 0.35), brush.GradientOrigin);
    }

    // =========================================================================
    // ImageBrush
    // =========================================================================

    [TestMethod]
    public void MapImageBrush_AllFields_Mapped()
    {
        var brushDto = new XpsImageBrushDto
        {
            ImageSource  = "/images/photo.jpg",
            Viewport     = "0,0,1,1",
            ViewportUnits = "Absolute",
            Viewbox      = "0,0,100,100",
            ViewboxUnits = "Absolute",
            TileMode     = "Tile",
        };
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { FillElement = brushDto });
        var result = Mapper.MapFixedPage(dto);

        var brush = (XpsImageBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.AreEqual("/images/photo.jpg", brush.ImageSource);
        Assert.AreEqual(new XpsRect(0, 0, 1, 1), brush.Viewport);
        Assert.AreEqual(new XpsRect(0, 0, 100, 100), brush.Viewbox);
        Assert.AreEqual(XpsTileMode.Tile, brush.TileMode);
        Assert.AreEqual(XpsBrushMappingMode.Absolute, brush.ViewportUnits);
    }

    // =========================================================================
    // VisualBrush
    // =========================================================================

    [TestMethod]
    public void MapVisualBrush_VisualElementForm_Mapped()
    {
        var brushDto = new XpsVisualBrushDto
        {
            Viewport = "0,0,1,1",
            Viewbox  = "0,0,100,100",
            VisualElement = new XpsPathDto { FillAttribute = "#FFFF0000" },
        };
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { FillElement = brushDto });
        var result = Mapper.MapFixedPage(dto);

        var brush = (XpsVisualBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.IsInstanceOfType<XpsPathNode>(brush.Visual);
    }

    [TestMethod]
    public void MapVisualBrush_Defaults()
    {
        var brushDto = new XpsVisualBrushDto { Viewport = "0,0,1,1", Viewbox = "0,0,1,1" };
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { FillElement = brushDto });
        var result = Mapper.MapFixedPage(dto);

        var brush = (XpsVisualBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.AreEqual(XpsTileMode.None, brush.TileMode);
        Assert.AreEqual(XpsBrushMappingMode.Absolute, brush.ViewportUnits);
    }

    // =========================================================================
    // MatrixTransform
    // =========================================================================

    [TestMethod]
    public void MapTransform_ElementForm_Parsed()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto
        {
            RenderTransformElement = new XpsMatrixTransformDto { Matrix = "1,0,0,1,50,100" }
        });
        var result = Mapper.MapFixedPage(dto);

        var node = (XpsPathNode)result.Value.Children[0];
        Assert.AreEqual(new XpsMatrix(1, 0, 0, 1, 50, 100), node.RenderTransform!.Matrix);
    }

    [TestMethod]
    public void MapTransform_InvalidAttribute_EmitsWarning()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { RenderTransformAttribute = "not_a_matrix" });
        var result = Mapper.MapFixedPage(dto);

        Assert.IsNull(((XpsPathNode)result.Value.Children[0]).RenderTransform);
        Assert.IsTrue(HasIssue(result.Issues, "INVALID_TRANSFORM_ATTR", ValidationSeverity.Warning));
    }

    // =========================================================================
    // PathGeometry (element form)
    // =========================================================================

    [TestMethod]
    public void MapPathGeometry_ElementForm_WithFigures()
    {
        var figDto = new XpsPathFigureDto { StartPoint = "10,20", IsClosed = true };
        figDto.Segments.Add(new XpsPolyLineSegmentDto { Points = "50,20 50,60 10,60" });
        var geomDto = new XpsPathGeometryDto { FillRule = "NonZero" };
        geomDto.Figures.Add(figDto);

        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { DataElement = geomDto });
        var result = Mapper.MapFixedPage(dto);

        var path  = (XpsPathNode)result.Value.Children[0];
        var geom  = path.Data!;
        Assert.AreEqual(XpsFillRule.NonZero, geom.FillRule);
        Assert.AreEqual(1, geom.Figures.Count);

        var fig = geom.Figures[0];
        Assert.AreEqual(new XpsPoint(10, 20), fig.StartPoint);
        Assert.IsTrue(fig.IsClosed);
        Assert.AreEqual(1, fig.Segments.Count);

        var seg = (XpsPolyLineSegment)fig.Segments[0];
        Assert.AreEqual(3, seg.Points.Count);
        Assert.AreEqual(new XpsPoint(50, 20), seg.Points[0]);
    }

    [TestMethod]
    public void MapPathFigure_Defaults_Correct()
    {
        var figDto = new XpsPathFigureDto { StartPoint = "0,0" };
        var geomDto = new XpsPathGeometryDto();
        geomDto.Figures.Add(figDto);

        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { DataElement = geomDto });
        var result = Mapper.MapFixedPage(dto);

        var fig = ((XpsPathNode)result.Value.Children[0]).Data!.Figures[0];
        Assert.IsFalse(fig.IsClosed);
        Assert.IsTrue(fig.IsFilled);
    }

    [TestMethod]
    public void MapPolyBezierSegment_WrongPointCount_EmitsError()
    {
        // 4 points — not multiple of 3
        var figDto = new XpsPathFigureDto { StartPoint = "0,0" };
        figDto.Segments.Add(new XpsPolyBezierSegmentDto { Points = "1,0 2,0 3,0 4,0" });
        var geomDto = new XpsPathGeometryDto();
        geomDto.Figures.Add(figDto);

        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { DataElement = geomDto });
        var result = Mapper.MapFixedPage(dto);

        Assert.IsTrue(HasIssue(result.Issues, "POLYBEZIERSEGMENT_INVALID_POINT_COUNT", ValidationSeverity.Error));
        // Should be truncated to 3 points
        var seg = (XpsPolyBezierSegment)((XpsPathNode)result.Value.Children[0]).Data!.Figures[0].Segments[0];
        Assert.AreEqual(3, seg.Points.Count);
    }

    [TestMethod]
    public void MapArcSegment_AllFields_Mapped()
    {
        var figDto = new XpsPathFigureDto { StartPoint = "10,10" };
        figDto.Segments.Add(new XpsArcSegmentDto
        {
            Point          = "90,90",
            Size           = "40,40",
            RotationAngle  = 45,
            IsLargeArc     = true,
            SweepDirection = "Clockwise",
        });
        var geomDto = new XpsPathGeometryDto();
        geomDto.Figures.Add(figDto);

        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { DataElement = geomDto });
        var result = Mapper.MapFixedPage(dto);

        var arc = (XpsArcSegment)((XpsPathNode)result.Value.Children[0]).Data!.Figures[0].Segments[0];
        Assert.AreEqual(new XpsPoint(90, 90), arc.Point);
        Assert.AreEqual(new XpsSize(40, 40), arc.Size);
        Assert.AreEqual(45.0, arc.RotationAngle, 1e-9);
        Assert.IsTrue(arc.IsLargeArc);
        Assert.AreEqual(XpsSweepDirection.Clockwise, arc.SweepDirection);
    }

    // =========================================================================
    // Abbreviated geometry (Data attribute form)
    // =========================================================================

    [TestMethod]
    public void AbbreviatedGeometry_SimpleSquare_ProducesClosedFigure()
    {
        const string data = "M 0,0 L 100,0 100,100 0,100 Z";
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { DataAttribute = data });
        var result = Mapper.MapFixedPage(dto);

        var geom = ((XpsPathNode)result.Value.Children[0]).Data!;
        Assert.AreEqual(1, geom.Figures.Count);
        var fig = geom.Figures[0];
        Assert.AreEqual(new XpsPoint(0, 0), fig.StartPoint);
        Assert.IsTrue(fig.IsClosed);
        var seg = (XpsPolyLineSegment)fig.Segments[0];
        Assert.AreEqual(3, seg.Points.Count);
        Assert.AreEqual(new XpsPoint(100, 0), seg.Points[0]);
        Assert.AreEqual(new XpsPoint(100, 100), seg.Points[1]);
        Assert.AreEqual(new XpsPoint(0, 100), seg.Points[2]);
    }

    [TestMethod]
    public void AbbreviatedGeometry_FillRulePrefix_ExtractedToGeometry()
    {
        const string data = "F1 M 0,0 L 1,0 1,1 Z";
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { DataAttribute = data });
        var result = Mapper.MapFixedPage(dto);

        var geom = ((XpsPathNode)result.Value.Children[0]).Data!;
        Assert.AreEqual(XpsFillRule.NonZero, geom.FillRule);
    }

    [TestMethod]
    public void AbbreviatedGeometry_CubicBezier_ProducesPolyBezierSegment()
    {
        const string data = "M 0,0 C 10,0 20,10 20,20";
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { DataAttribute = data });
        var result = Mapper.MapFixedPage(dto);

        var seg = ((XpsPathNode)result.Value.Children[0]).Data!.Figures[0].Segments[0];
        Assert.IsInstanceOfType<XpsPolyBezierSegment>(seg);
        var bezier = (XpsPolyBezierSegment)seg;
        Assert.AreEqual(3, bezier.Points.Count);
        Assert.AreEqual(new XpsPoint(10, 0), bezier.Points[0]);
        Assert.AreEqual(new XpsPoint(20, 10), bezier.Points[1]);
        Assert.AreEqual(new XpsPoint(20, 20), bezier.Points[2]);
    }

    [TestMethod]
    public void AbbreviatedGeometry_ArcSegment_Parsed()
    {
        const string data = "M 100,200 A 100,50 45 0,1 300,200";
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { DataAttribute = data });
        var result = Mapper.MapFixedPage(dto);

        var seg = ((XpsPathNode)result.Value.Children[0]).Data!.Figures[0].Segments[0];
        Assert.IsInstanceOfType<XpsArcSegment>(seg);

        var arc = (XpsArcSegment)seg;
        Assert.AreEqual(new XpsPoint(300, 200), arc.Point);
        Assert.AreEqual(new XpsSize(100, 50), arc.Size);
        Assert.AreEqual(45.0, arc.RotationAngle, 1e-9);
        Assert.IsFalse(arc.IsLargeArc);
        Assert.AreEqual(XpsSweepDirection.Clockwise, arc.SweepDirection);
    }

    [TestMethod]
    public void AbbreviatedGeometry_MultipleFigures_BothParsed()
    {
        const string data = "M 0,0 L 1,0 M 2,2 L 3,2";
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { DataAttribute = data });
        var result = Mapper.MapFixedPage(dto);

        var geom = ((XpsPathNode)result.Value.Children[0]).Data!;
        Assert.AreEqual(2, geom.Figures.Count);
        Assert.AreEqual(new XpsPoint(0, 0), geom.Figures[0].StartPoint);
        Assert.AreEqual(new XpsPoint(2, 2), geom.Figures[1].StartPoint);
    }

    [TestMethod]
    public void AbbreviatedGeometry_RelativeLineTo_Computed()
    {
        const string data = "M 10,10 l 5,0 0,5";
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { DataAttribute = data });
        var result = Mapper.MapFixedPage(dto);

        var seg = (XpsPolyLineSegment)((XpsPathNode)result.Value.Children[0]).Data!.Figures[0].Segments[0];
        Assert.AreEqual(new XpsPoint(15, 10), seg.Points[0]);
        Assert.AreEqual(new XpsPoint(15, 15), seg.Points[1]);
    }

    [TestMethod]
    public void AbbreviatedGeometry_HorizontalAndVertical_YieldsPolyLineSegments()
    {
        const string data = "M 0,0 H 10 V 10 H 0 Z";
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { DataAttribute = data });
        var result = Mapper.MapFixedPage(dto);

        var fig = ((XpsPathNode)result.Value.Children[0]).Data!.Figures[0];
        Assert.AreEqual(3, fig.Segments.Count);
        foreach (var seg in fig.Segments)
            Assert.IsInstanceOfType<XpsPolyLineSegment>(seg);

        var h1 = (XpsPolyLineSegment)fig.Segments[0];
        Assert.AreEqual(new XpsPoint(10, 0), h1.Points[0]);
    }

    // =========================================================================
    // Resource resolution
    // =========================================================================

    [TestMethod]
    public void ResourceResolution_PageScopebrush_ResolvedForPath()
    {
        // Register a brush under key "myBrush" in the page resource dictionary.
        var pageResDto = new XpsResourceDictionaryDto();
        pageResDto.Entries["myBrush"] = new XpsSolidColorBrushDto { Color = "#FF123456" };

        var pageDto = BasicPage();
        pageDto.Resources = pageResDto;
        pageDto.Children.Add(new XpsPathDto { FillAttribute = "{StaticResource myBrush}" });
        var result = Mapper.MapFixedPage(pageDto);

        Assert.AreEqual(0, result.Issues.Count);
        var fill = (XpsSolidColorBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.AreEqual(XpsColor.FromArgb(0xFF, 0x12, 0x34, 0x56), fill.Color);
    }

    [TestMethod]
    public void ResourceResolution_CanvasScopeGeometry_ResolvedForChildPath()
    {
        var figDto = new XpsPathFigureDto { StartPoint = "0,0" };
        figDto.Segments.Add(new XpsPolyLineSegmentDto { Points = "1,0" });
        var geomDto = new XpsPathGeometryDto();
        geomDto.Figures.Add(figDto);

        var canvasResDto = new XpsResourceDictionaryDto();
        canvasResDto.Entries["myGeom"] = geomDto;

        var canvasDto = new XpsCanvasDto { Resources = canvasResDto };
        canvasDto.Children.Add(new XpsPathDto { DataAttribute = "{StaticResource myGeom}" });

        var pageDto = BasicPage();
        pageDto.Children.Add(canvasDto);
        var result = Mapper.MapFixedPage(pageDto);

        Assert.AreEqual(0, result.Issues.Count);
        var canvas = (XpsCanvasNode)result.Value.Children[0];
        var path   = (XpsPathNode)canvas.Children[0];
        Assert.IsNotNull(path.Data);
        Assert.AreEqual(1, path.Data!.Figures.Count);
    }

    [TestMethod]
    public void ResourceResolution_OuterScopeVisibleToInnerCanvas()
    {
        // Brush registered at page level, used by path inside a canvas.
        var pageResDto = new XpsResourceDictionaryDto();
        pageResDto.Entries["outerBrush"] = new XpsSolidColorBrushDto { Color = "#FFAABBCC" };

        var canvasDto = new XpsCanvasDto();
        canvasDto.Children.Add(new XpsPathDto { FillAttribute = "{StaticResource outerBrush}" });

        var pageDto = BasicPage();
        pageDto.Resources = pageResDto;
        pageDto.Children.Add(canvasDto);
        var result = Mapper.MapFixedPage(pageDto);

        Assert.AreEqual(0, result.Issues.Count);
        var path = (XpsPathNode)((XpsCanvasNode)result.Value.Children[0]).Children[0];
        Assert.IsNotNull(path.Fill);
    }

    [TestMethod]
    public void ResourceResolution_UnresolvedKey_EmitsWarningAndReturnsNull()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { FillAttribute = "{StaticResource doesNotExist}" });
        var result = Mapper.MapFixedPage(dto);

        var path = (XpsPathNode)result.Value.Children[0];
        Assert.IsNull(path.Fill);
        Assert.IsTrue(HasIssue(result.Issues, "UNRESOLVED_BRUSH_REF", ValidationSeverity.Warning));
    }

    [TestMethod]
    public void ResourceResolution_UnresolvedTransformRef_EmitsWarning()
    {
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { RenderTransformAttribute = "{StaticResource noSuchTransform}" });
        var result = Mapper.MapFixedPage(dto);

        Assert.IsNull(((XpsPathNode)result.Value.Children[0]).RenderTransform);
        Assert.IsTrue(HasIssue(result.Issues, "UNRESOLVED_TRANSFORM_REF", ValidationSeverity.Warning));
    }

    // =========================================================================
    // PathGeometry via FiguresAttribute (abbreviated form on PathGeometry element)
    // =========================================================================

    [TestMethod]
    public void MapPathGeometry_FiguresAttributeAbbreviated_WithExplicitFillRule()
    {
        // FillRule on the element overrides F0/F1 in the abbreviated path.
        var geomDto = new XpsPathGeometryDto
        {
            FiguresAttribute = "M 0,0 L 10,0 10,10 Z",
            FillRule         = "NonZero",
        };
        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { DataElement = geomDto });
        var result = Mapper.MapFixedPage(dto);

        var geom = ((XpsPathNode)result.Value.Children[0]).Data!;
        Assert.AreEqual(XpsFillRule.NonZero, geom.FillRule);
        Assert.AreEqual(1, geom.Figures.Count);
    }

    // =========================================================================
    // GradientBrush shared: SpreadMethod / ColorInterpolationMode
    // =========================================================================

    [TestMethod]
    public void MapLinearGradientBrush_NonDefaultEnums_Parsed()
    {
        var brushDto = new XpsLinearGradientBrushDto
        {
            SpreadMethod          = "Reflect",
            MappingMode           = "Absolute",
            ColorInterpolationMode = "ScRgbLinearInterpolation",
        };
        brushDto.GradientStops.Add(new XpsGradientStopDto { Color = "#FFFFFFFF", Offset = 0.0 });

        var dto = BasicPage();
        dto.Children.Add(new XpsPathDto { FillElement = brushDto });
        var result = Mapper.MapFixedPage(dto);

        var brush = (XpsLinearGradientBrush)((XpsPathNode)result.Value.Children[0]).Fill!;
        Assert.AreEqual(XpsSpreadMethod.Reflect, brush.SpreadMethod);
        Assert.AreEqual(XpsBrushMappingMode.Absolute, brush.MappingMode);
        Assert.AreEqual(XpsColorInterpolationMode.ScRgbLinearInterpolation, brush.ColorInterpolationMode);
    }

    // =========================================================================
    // MapResult
    // =========================================================================

    [TestMethod]
    public void MapResult_NoIssues_HasEmptyIssueList()
    {
        var result = Mapper.MapFixedPage(BasicPage());
        Assert.IsNotNull(result.Issues);
        Assert.AreEqual(0, result.Issues.Count);
    }

    [TestMethod]
    public void MapResult_WithIssues_IssueListNonEmpty()
    {
        var dto = new XpsFixedPageDto();   // missing Width + Height
        var result = Mapper.MapFixedPage(dto);
        Assert.IsTrue(result.Issues.Count >= 2);
    }
}
