using System.Collections.Generic;
using System.Linq;
using DRIT.Xps.Serialization.XsdDto;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class XpsGraphicsDtoReaderTests
{
    private static readonly string XpsNs = "http://schemas.microsoft.com/xps/2005/06";
    private static readonly string XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string FixedPage(string content = "") =>
        $"""
        <FixedPage xmlns="{XpsNs}"
                   Width="816" Height="1056"
                   xml:lang="en-US">
          {content}
        </FixedPage>
        """;

    // -------------------------------------------------------------------------
    // FixedPage root
    // -------------------------------------------------------------------------

    [TestMethod]
    public void ReadFixedPage_MinimalPage_ParsesDimensions()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage());

        Assert.AreEqual(816d, dto.Width);
        Assert.AreEqual(1056d, dto.Height);
        Assert.AreEqual("en-US", dto.Language);
        Assert.AreEqual(0, dto.Children.Count);
    }

    [TestMethod]
    public void ReadFixedPage_MalformedXml_ReturnsDtoWithDiagnostic()
    {
        var diag = new List<string>();
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage("<broken xml><<", diag);

        Assert.IsNull(dto.Width);
        Assert.IsTrue(diag.Any(d => d.Contains("XML parse failure")));
    }

    [TestMethod]
    public void ReadFixedPage_WrongRootElement_EmitsDiagnostic()
    {
        var diag = new List<string>();
        var reader = new XpsGraphicsDtoReader();
        reader.ReadFixedPage(
            $"<NotFixedPage xmlns=\"{XpsNs}\" />", diag);

        Assert.IsTrue(diag.Any(d => d.Contains("<FixedPage>")));
    }

    [TestMethod]
    public void ReadFixedPage_MissingWidth_EmitsDiagnostic()
    {
        var diag = new List<string>();
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(
            $"<FixedPage xmlns=\"{XpsNs}\" Height=\"1056\" xml:lang=\"en\" />", diag);

        Assert.IsNull(dto.Width);
        Assert.AreEqual(1056d, dto.Height);
        Assert.IsTrue(diag.Any(d => d.Contains("Width") && d.Contains("missing")));
    }

    // -------------------------------------------------------------------------
    // Canvas
    // -------------------------------------------------------------------------

    [TestMethod]
    public void ReadFixedPage_CanvasChild_ParsesCanvas()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            "<Canvas Opacity=\"0.5\" Name=\"root\" />"));

        Assert.AreEqual(1, dto.Children.Count);
        var canvas = dto.Children[0] as XpsCanvasDto;
        Assert.IsNotNull(canvas);
        Assert.AreEqual(0.5, canvas.Opacity);
        Assert.AreEqual("root", canvas.Name);
    }

    [DataTestMethod]
    [DataRow("RenderOptions.EdgeMode=\"Aliased\"", true)]
    [DataRow("RenderOptions.EdgeMode=\"aliased\"", true)]
    [DataRow("RenderOptions.EdgeMode=\"Unspecified\"", false)]
    [DataRow("UseAliasedEdgeMode=\"true\"", true)] // what earlier versions of the library wrote
    [DataRow("", false)]
    public void ReadFixedPage_EdgeMode_IsTheAttributeOfTheStandard(string attribute, bool aliased)
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage("<Canvas " + attribute + " />"));

        var canvas = (XpsCanvasDto)dto.Children[0];
        Assert.AreEqual(aliased, canvas.UseAliasedEdgeMode ?? false);
    }

    [TestMethod]
    public void ReadFixedPage_NestedCanvas_ParsesChildrenRecursively()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            "<Canvas><Canvas Name=\"inner\" /></Canvas>"));

        var outer = dto.Children[0] as XpsCanvasDto;
        Assert.IsNotNull(outer);
        Assert.AreEqual(1, outer.Children.Count);
        var inner = outer.Children[0] as XpsCanvasDto;
        Assert.IsNotNull(inner);
        Assert.AreEqual("inner", inner.Name);
    }

    [TestMethod]
    public void ReadFixedPage_CanvasWithRenderTransformElement_PopulatesElement()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """
            <Canvas>
              <Canvas.RenderTransform>
                <MatrixTransform Matrix="1,0,0,1,10,20" />
              </Canvas.RenderTransform>
            </Canvas>
            """));

        var canvas = (XpsCanvasDto)dto.Children[0];
        Assert.IsNotNull(canvas.RenderTransformElement);
        Assert.AreEqual("1,0,0,1,10,20", canvas.RenderTransformElement!.Matrix);
    }

    [TestMethod]
    public void ReadFixedPage_CanvasWithClipElement_PopulatesGeometry()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """
            <Canvas>
              <Canvas.Clip>
                <PathGeometry FillRule="NonZero">
                  <PathFigure StartPoint="0,0">
                    <PolyLineSegment Points="100,0 100,100 0,100" />
                  </PathFigure>
                </PathGeometry>
              </Canvas.Clip>
            </Canvas>
            """));

        var canvas = (XpsCanvasDto)dto.Children[0];
        Assert.IsNotNull(canvas.ClipElement);
        Assert.AreEqual("NonZero", canvas.ClipElement!.FillRule);
        Assert.AreEqual(1, canvas.ClipElement.Figures.Count);
        Assert.AreEqual("0,0", canvas.ClipElement.Figures[0].StartPoint);
        Assert.AreEqual(1, canvas.ClipElement.Figures[0].Segments.Count);
    }

    // -------------------------------------------------------------------------
    // Path
    // -------------------------------------------------------------------------

    [TestMethod]
    public void ReadFixedPage_PathWithAttributeFill_Parsed()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """<Path Fill="#FF0000FF" StrokeThickness="2.5" Data="M 0,0 L 100,100" />"""));

        var path = dto.Children[0] as XpsPathDto;
        Assert.IsNotNull(path);
        Assert.AreEqual("#FF0000FF", path.FillAttribute);
        Assert.AreEqual(2.5, path.StrokeThickness);
        Assert.AreEqual("M 0,0 L 100,100", path.DataAttribute);
    }

    [TestMethod]
    public void ReadFixedPage_PathWithSolidColorFillElement_ParsesBrush()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """
            <Path>
              <Path.Fill>
                <SolidColorBrush Color="#FFFF0000" Opacity="0.8" />
              </Path.Fill>
            </Path>
            """));

        var path = (XpsPathDto)dto.Children[0];
        Assert.IsNull(path.FillAttribute);
        var brush = path.FillElement as XpsSolidColorBrushDto;
        Assert.IsNotNull(brush);
        Assert.AreEqual("#FFFF0000", brush.Color);
        Assert.AreEqual(0.8, brush.Opacity);
    }

    [TestMethod]
    public void ReadFixedPage_PathWithDataElement_ParsesPathGeometry()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """
            <Path>
              <Path.Data>
                <PathGeometry FillRule="EvenOdd">
                  <PathFigure StartPoint="10,10" IsClosed="true">
                    <PolyBezierSegment Points="20,0 40,20 30,30" IsStroked="false" />
                  </PathFigure>
                </PathGeometry>
              </Path.Data>
            </Path>
            """));

        var path = (XpsPathDto)dto.Children[0];
        var geom = path.DataElement;
        Assert.IsNotNull(geom);
        Assert.AreEqual("EvenOdd", geom!.FillRule);
        var figure = geom.Figures[0];
        Assert.AreEqual("10,10", figure.StartPoint);
        Assert.AreEqual(true, figure.IsClosed);
        var seg = figure.Segments[0] as XpsPolyBezierSegmentDto;
        Assert.IsNotNull(seg);
        Assert.AreEqual("20,0 40,20 30,30", seg!.Points);
        Assert.AreEqual(false, seg.IsStroked);
    }

    [TestMethod]
    public void ReadFixedPage_PathWithStrokeElement_ParsesBrush()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """
            <Path StrokeThickness="1" StrokeDashCap="Round" StrokeLineJoin="Bevel"
                  StrokeMiterLimit="4">
              <Path.Stroke>
                <SolidColorBrush Color="#FF000000" />
              </Path.Stroke>
            </Path>
            """));

        var path = (XpsPathDto)dto.Children[0];
        Assert.IsNotNull(path.StrokeElement as XpsSolidColorBrushDto);
        Assert.AreEqual("Round", path.StrokeDashCap);
        Assert.AreEqual("Bevel", path.StrokeLineJoin);
        Assert.AreEqual(4d, path.StrokeMiterLimit);
    }

    // -------------------------------------------------------------------------
    // Glyphs
    // -------------------------------------------------------------------------

    [TestMethod]
    public void ReadFixedPage_Glyphs_RequiredAttributesParsed()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """
            <Glyphs FontUri="/Resources/arial.ttf"
                    FontRenderingEmSize="12"
                    OriginX="72" OriginY="96"
                    UnicodeString="Hello"
                    Fill="#FF000000" />
            """));

        var glyphs = dto.Children[0] as XpsGlyphsDto;
        Assert.IsNotNull(glyphs);
        Assert.AreEqual("/Resources/arial.ttf", glyphs.FontUri);
        Assert.AreEqual(12d, glyphs.FontRenderingEmSize);
        Assert.AreEqual(72d, glyphs.OriginX);
        Assert.AreEqual(96d, glyphs.OriginY);
        Assert.AreEqual("Hello", glyphs.UnicodeString);
        Assert.AreEqual("#FF000000", glyphs.FillAttribute);
    }

    [TestMethod]
    public void ReadFixedPage_GlyphsMissingFontUri_EmitsDiagnostic()
    {
        var diag = new List<string>();
        var reader = new XpsGraphicsDtoReader();
        reader.ReadFixedPage(FixedPage(
            """
            <Glyphs FontRenderingEmSize="12" OriginX="0" OriginY="0"
                    UnicodeString="x" />
            """), diag);

        Assert.IsTrue(diag.Any(d => d.Contains("FontUri") && d.Contains("missing")));
    }

    // -------------------------------------------------------------------------
    // Segments
    // -------------------------------------------------------------------------

    [TestMethod]
    public void PathFigure_ArcSegment_AllRequiredAttributesParsed()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """
            <Path>
              <Path.Data>
                <PathGeometry>
                  <PathFigure StartPoint="0,0">
                    <ArcSegment Point="100,0" Size="50,50"
                                RotationAngle="0"
                                IsLargeArc="false"
                                SweepDirection="Clockwise" />
                  </PathFigure>
                </PathGeometry>
              </Path.Data>
            </Path>
            """));

        var geom = ((XpsPathDto)dto.Children[0]).DataElement!;
        var arc = geom.Figures[0].Segments[0] as XpsArcSegmentDto;
        Assert.IsNotNull(arc);
        Assert.AreEqual("100,0", arc!.Point);
        Assert.AreEqual("50,50", arc.Size);
        Assert.AreEqual(0d, arc.RotationAngle);
        Assert.AreEqual(false, arc.IsLargeArc);
        Assert.AreEqual("Clockwise", arc.SweepDirection);
    }

    [TestMethod]
    public void PathFigure_PolyQuadraticBezierSegment_Parsed()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """
            <Path>
              <Path.Data>
                <PathGeometry>
                  <PathFigure StartPoint="0,0">
                    <PolyQuadraticBezierSegment Points="50,0 100,50" />
                  </PathFigure>
                </PathGeometry>
              </Path.Data>
            </Path>
            """));

        var seg = ((XpsPathDto)dto.Children[0]).DataElement!
            .Figures[0].Segments[0] as XpsPolyQuadraticBezierSegmentDto;
        Assert.IsNotNull(seg);
        Assert.AreEqual("50,0 100,50", seg!.Points);
    }

    // -------------------------------------------------------------------------
    // Gradient brushes
    // -------------------------------------------------------------------------

    [TestMethod]
    public void Path_LinearGradientFill_ParsedWithStops()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """
            <Path>
              <Path.Fill>
                <LinearGradientBrush StartPoint="0,0" EndPoint="1,0"
                                     SpreadMethod="Pad"
                                     MappingMode="Absolute">
                  <LinearGradientBrush.GradientStops>
                    <GradientStop Color="#FFFF0000" Offset="0" />
                    <GradientStop Color="#FF0000FF" Offset="1" />
                  </LinearGradientBrush.GradientStops>
                </LinearGradientBrush>
              </Path.Fill>
            </Path>
            """));

        var brush = ((XpsPathDto)dto.Children[0]).FillElement as XpsLinearGradientBrushDto;
        Assert.IsNotNull(brush);
        Assert.AreEqual("0,0", brush!.StartPoint);
        Assert.AreEqual("1,0", brush.EndPoint);
        Assert.AreEqual("Pad", brush.SpreadMethod);
        Assert.AreEqual(2, brush.GradientStops.Count);
        Assert.AreEqual(0d, brush.GradientStops[0].Offset);
        Assert.AreEqual(1d, brush.GradientStops[1].Offset);
    }

    [TestMethod]
    public void Path_RadialGradientFill_ParsedWithStops()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """
            <Path>
              <Path.Fill>
                <RadialGradientBrush Center="0.5,0.5" RadiusX="0.5" RadiusY="0.5"
                                     GradientOrigin="0.5,0.5">
                  <RadialGradientBrush.GradientStops>
                    <GradientStop Color="#FFFFFFFF" Offset="0" />
                    <GradientStop Color="#FF000000" Offset="1" />
                  </RadialGradientBrush.GradientStops>
                </RadialGradientBrush>
              </Path.Fill>
            </Path>
            """));

        var brush = ((XpsPathDto)dto.Children[0]).FillElement as XpsRadialGradientBrushDto;
        Assert.IsNotNull(brush);
        Assert.AreEqual("0.5,0.5", brush!.Center);
        Assert.AreEqual(0.5, brush.RadiusX);
        Assert.AreEqual(0.5, brush.RadiusY);
        Assert.AreEqual(2, brush.GradientStops.Count);
    }

    [TestMethod]
    public void LinearGradientBrush_NoStops_EmitsDiagnostic()
    {
        var diag = new List<string>();
        var reader = new XpsGraphicsDtoReader();
        reader.ReadFixedPage(FixedPage(
            """
            <Path>
              <Path.Fill>
                <LinearGradientBrush StartPoint="0,0" EndPoint="1,0" />
              </Path.Fill>
            </Path>
            """), diag);

        Assert.IsTrue(diag.Any(d => d.Contains("GradientStop") && d.Contains("required")));
    }

    // -------------------------------------------------------------------------
    // ImageBrush
    // -------------------------------------------------------------------------

    [TestMethod]
    public void Path_ImageBrushFill_ParsedCorrectly()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """
            <Path>
              <Path.Fill>
                <ImageBrush ImageSource="/Resources/img.jpg"
                            Viewport="0,0,100,100"
                            Viewbox="0,0,640,480"
                            TileMode="Tile" />
              </Path.Fill>
            </Path>
            """));

        var brush = ((XpsPathDto)dto.Children[0]).FillElement as XpsImageBrushDto;
        Assert.IsNotNull(brush);
        Assert.AreEqual("/Resources/img.jpg", brush!.ImageSource);
        Assert.AreEqual("Tile", brush.TileMode);
    }

    // -------------------------------------------------------------------------
    // ResourceDictionary
    // -------------------------------------------------------------------------

    [TestMethod]
    public void FixedPage_Resources_ParsesBrushEntry()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(
            $"""
            <FixedPage xmlns="{XpsNs}"
                       xmlns:x="{XamlNs}"
                       Width="816" Height="1056"
                       xml:lang="en">
              <FixedPage.Resources>
                <SolidColorBrush x:Key="RedBrush" Color="#FFFF0000" />
              </FixedPage.Resources>
            </FixedPage>
            """);

        Assert.IsNotNull(dto.Resources);
        Assert.IsTrue(dto.Resources!.Entries.ContainsKey("RedBrush"));
        var brush = dto.Resources.Entries["RedBrush"] as XpsSolidColorBrushDto;
        Assert.IsNotNull(brush);
        Assert.AreEqual("#FFFF0000", brush!.Color);
    }

    [TestMethod]
    public void FixedPage_Resources_MissingKey_EmitsDiagnostic()
    {
        var diag = new List<string>();
        var reader = new XpsGraphicsDtoReader();
        reader.ReadFixedPage(
            $"""
            <FixedPage xmlns="{XpsNs}" Width="816" Height="1056" xml:lang="en">
              <FixedPage.Resources>
                <SolidColorBrush Color="#FFFF0000" />
              </FixedPage.Resources>
            </FixedPage>
            """, diag);

        Assert.IsTrue(diag.Any(d => d.Contains("x:Key")));
    }

    [TestMethod]
    public void Canvas_Resources_ParsesMatrixTransformEntry()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(
            $"""
            <FixedPage xmlns="{XpsNs}"
                       xmlns:x="{XamlNs}"
                       Width="816" Height="1056"
                       xml:lang="en">
              <Canvas>
                <Canvas.Resources>
                  <MatrixTransform x:Key="T1" Matrix="1,0,0,1,50,100" />
                </Canvas.Resources>
              </Canvas>
            </FixedPage>
            """);

        var canvas = (XpsCanvasDto)dto.Children[0];
        Assert.IsNotNull(canvas.Resources);
        var mt = canvas.Resources!.Entries["T1"] as XpsMatrixTransformDto;
        Assert.IsNotNull(mt);
        Assert.AreEqual("1,0,0,1,50,100", mt!.Matrix);
    }

    // -------------------------------------------------------------------------
    // OpacityMask
    // -------------------------------------------------------------------------

    [TestMethod]
    public void Canvas_OpacityMaskElement_ParsedAsBrush()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """
            <Canvas>
              <Canvas.OpacityMask>
                <SolidColorBrush Color="#80FFFFFF" />
              </Canvas.OpacityMask>
            </Canvas>
            """));

        var canvas = (XpsCanvasDto)dto.Children[0];
        var mask = canvas.OpacityMaskElement as XpsSolidColorBrushDto;
        Assert.IsNotNull(mask);
        Assert.AreEqual("#80FFFFFF", mask!.Color);
    }

    // -------------------------------------------------------------------------
    // PathGeometry with abbreviated Figures attribute
    // -------------------------------------------------------------------------

    [TestMethod]
    public void PathGeometry_FiguresAttribute_Preserved()
    {
        var reader = new XpsGraphicsDtoReader();
        var dto = reader.ReadFixedPage(FixedPage(
            """<Path Data="M 10,10 L 100,10 100,100 Z" />"""));

        var path = (XpsPathDto)dto.Children[0];
        Assert.AreEqual("M 10,10 L 100,10 100,100 Z", path.DataAttribute);
        Assert.IsNull(path.DataElement);
    }
}
