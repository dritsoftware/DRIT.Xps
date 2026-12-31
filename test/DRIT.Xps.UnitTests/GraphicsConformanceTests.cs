using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Serialization.GraphicsReader;
using DRIT.Xps.Serialization.GraphicsWriter;
using DRIT.Xps.Serialization.Mapping;
using DRIT.Xps.Serialization.XsdDto;
using DRIT.Xps.Validation;

namespace DRIT.Xps.UnitTests;

/// <summary>
/// The graphics layer reads and writes the markup the XPS standard defines: units and mapping modes, resource dictionaries,
/// the number and colour grammars, and everything it writes is either valid or refused.
/// </summary>
[TestClass]
public sealed class GraphicsConformanceTests
{
    private const string Xps = "http://schemas.microsoft.com/xps/2005/06";
    private const string KeyNs = "http://schemas.microsoft.com/xps/2005/06/resourcedictionary-key";
    private const string WinFxNs = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly XNamespace XpsName = Xps;

    // ── Helpers ────────────────────────────────────────────────────────────────

    private static string Page(string body, string xNamespace = KeyNs) =>
        $"<FixedPage xmlns=\"{Xps}\" xmlns:x=\"{xNamespace}\" Width=\"100\" Height=\"100\" xml:lang=\"en-US\">{body}</FixedPage>";

    private sealed class Mapped
    {
        public XpsFixedPageVisualTree Tree { get; init; } = null!;
        public IReadOnlyList<ValidationIssue> Issues { get; init; } = Array.Empty<ValidationIssue>();
        public List<string> Diagnostics { get; init; } = new();

        public bool Has(string code) => Issues.Any(i => i.Code == code);
    }

    private static Mapped Map(string body, string xNamespace = KeyNs, XpsRemoteDictionaryLoader? loader = null)
    {
        var diagnostics = new List<string>();
        var xml = Page(body, xNamespace);
        var dto = loader is null
            ? new XpsGraphicsDtoReader().ReadFixedPage(xml, diagnostics)
            : new XpsGraphicsDtoReader().ReadFixedPage(xml, loader, diagnostics);
        var result = new XpsGraphicsMapper().MapFixedPage(dto);
        return new Mapped { Tree = result.Value, Issues = result.Issues, Diagnostics = diagnostics };
    }

    private static XpsFixedPageVisualTree NewTree() => new() { Width = 100, Height = 100, Language = "en-US" };

    private static XpsPathGeometry Line(bool filled = true)
    {
        var geometry = new XpsPathGeometry();
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(0, 0), IsFilled = filled };
        figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(10, 10) } });
        geometry.Figures.Add(figure);
        return geometry;
    }

    private static XDocument Write(XpsFixedPageVisualTree tree) => XDocument.Parse(new XpsGraphicsWriter().WriteFixedPage(tree));

    private static XpsSolidColorBrush Black() => new() { Color = XpsColor.Black };

    // ── Brush units and mapping mode (required, Absolute) ──────────────────────

    [TestMethod]
    public void Writer_ImageBrush_AlwaysWritesTheUnits()
    {
        var tree = NewTree();
        tree.Children.Add(new XpsPathNode
        {
            Data = Line(),
            Fill = new XpsImageBrush { ImageSource = "/i.png", Viewport = new XpsRect(0, 0, 10, 10), Viewbox = new XpsRect(0, 0, 1, 1) },
        });

        var brush = Write(tree).Descendants(XpsName + "ImageBrush").Single();

        Assert.AreEqual("Absolute", (string?)brush.Attribute("ViewportUnits"));
        Assert.AreEqual("Absolute", (string?)brush.Attribute("ViewboxUnits"));
    }

    [TestMethod]
    public void Writer_VisualBrush_AlwaysWritesTheUnits()
    {
        var tree = NewTree();
        tree.Children.Add(new XpsPathNode
        {
            Data = Line(),
            Fill = new XpsVisualBrush { Viewport = new XpsRect(0, 0, 10, 10), Viewbox = new XpsRect(0, 0, 10, 10), Visual = new XpsCanvasNode() },
        });

        var brush = Write(tree).Descendants(XpsName + "VisualBrush").Single();

        Assert.AreEqual("Absolute", (string?)brush.Attribute("ViewportUnits"));
        Assert.AreEqual("Absolute", (string?)brush.Attribute("ViewboxUnits"));
    }

    [TestMethod]
    public void Writer_GradientBrushes_AlwaysWriteTheMappingMode()
    {
        var tree = NewTree();
        var linear = new XpsLinearGradientBrush();
        var radial = new XpsRadialGradientBrush();
        foreach (var brush in new XpsGradientBrush[] { linear, radial })
        {
            brush.GradientStops.Add(new XpsGradientStop { Color = XpsColor.Black, Offset = 0 });
            brush.GradientStops.Add(new XpsGradientStop { Color = XpsColor.FromArgb(255, 255, 0, 0), Offset = 1 });
        }

        tree.Children.Add(new XpsPathNode { Data = Line(), Fill = linear, Stroke = radial });

        var document = Write(tree);

        Assert.AreEqual("Absolute", (string?)document.Descendants(XpsName + "LinearGradientBrush").Single().Attribute("MappingMode"));
        Assert.AreEqual("Absolute", (string?)document.Descendants(XpsName + "RadialGradientBrush").Single().Attribute("MappingMode"));
    }

    [TestMethod]
    public void Mapper_ImageBrushWithAbsoluteUnits_HasNoUnitsIssue()
    {
        var mapped = Map("<Path Data=\"M 0,0 L 5,5\"><Path.Fill><ImageBrush ImageSource=\"/i.png\" Viewport=\"0,0,10,10\" Viewbox=\"0,0,1,1\" ViewportUnits=\"Absolute\" ViewboxUnits=\"Absolute\" TileMode=\"None\"/></Path.Fill></Path>");

        Assert.AreEqual(0, mapped.Issues.Count, string.Join("; ", mapped.Issues.Select(i => i.Code)));
        var brush = (XpsImageBrush)((XpsPathNode)mapped.Tree.Children.Single()).Fill!;
        Assert.AreEqual(XpsBrushMappingMode.Absolute, brush.ViewportUnits);
        Assert.AreEqual(XpsViewboxUnits.Absolute, brush.ViewboxUnits);
    }

    [TestMethod]
    public void Mapper_ImageBrushWithoutUnits_ReportsTheRequiredAttributes()
    {
        var mapped = Map("<Path Data=\"M 0,0 L 5,5\"><Path.Fill><ImageBrush ImageSource=\"/i.png\" Viewport=\"0,0,10,10\" Viewbox=\"0,0,1,1\"/></Path.Fill></Path>");

        Assert.IsTrue(mapped.Has("IMAGEBRUSH_MISSING_VIEWPORTUNITS"));
        Assert.IsTrue(mapped.Has("IMAGEBRUSH_MISSING_VIEWBOXUNITS"));
    }

    [TestMethod]
    public void Mapper_UnitsThatAreNotInTheSchema_AreReportedAndReadAsAbsolute()
    {
        var mapped = Map("<Path Data=\"M 0,0 L 5,5\"><Path.Fill><ImageBrush ImageSource=\"/i.png\" Viewport=\"0,0,10,10\" Viewbox=\"0,0,1,1\" ViewportUnits=\"RelativeToBoundingBox\" ViewboxUnits=\"ObjectBoundingBox\"/></Path.Fill></Path>");

        Assert.IsTrue(mapped.Issues.Any(i => i.Code.StartsWith("INVALID_ENUM_", StringComparison.Ordinal)));
        var brush = (XpsImageBrush)((XpsPathNode)mapped.Tree.Children.Single()).Fill!;
        Assert.AreEqual(XpsBrushMappingMode.Absolute, brush.ViewportUnits);
    }

    [TestMethod]
    public void Mapper_GradientBrushWithoutMappingMode_ReportsTheRequiredAttribute()
    {
        var mapped = Map("<Path Data=\"M 0,0 L 5,5\"><Path.Fill><LinearGradientBrush StartPoint=\"0,0\" EndPoint=\"1,1\"><LinearGradientBrush.GradientStops><GradientStop Color=\"#FF000000\" Offset=\"0\"/><GradientStop Color=\"#FFFFFFFF\" Offset=\"1\"/></LinearGradientBrush.GradientStops></LinearGradientBrush></Path.Fill></Path>");

        Assert.IsTrue(mapped.Has("GRADIENTBRUSH_MISSING_MAPPINGMODE"));
    }

    // ── Resource dictionaries ──────────────────────────────────────────────────

    [TestMethod]
    public void Reader_DictionaryInTheStandardsShape_HasItsEntries()
    {
        var mapped = Map("<FixedPage.Resources><ResourceDictionary><SolidColorBrush x:Key=\"b0\" Color=\"#FF0000FF\"/></ResourceDictionary></FixedPage.Resources>"
            + "<Path Data=\"M 0,0 L 10,10\" Fill=\"{StaticResource b0}\"/>");

        Assert.AreEqual(0, mapped.Issues.Count, string.Join("; ", mapped.Issues.Select(i => i.Code)));
        Assert.AreEqual(1, mapped.Tree.Resources!.Entries.Count);
        var fill = (XpsSolidColorBrush)((XpsPathNode)mapped.Tree.Children.Single()).Fill!;
        Assert.AreEqual(XpsColor.FromArgb(255, 0, 0, 255), fill.Color);
    }

    [TestMethod]
    public void Reader_KeyInEitherNamespace_IsRead()
    {
        foreach (var ns in new[] { KeyNs, WinFxNs })
        {
            var mapped = Map("<FixedPage.Resources><ResourceDictionary><SolidColorBrush x:Key=\"b0\" Color=\"#FF0000FF\"/></ResourceDictionary></FixedPage.Resources>"
                + "<Path Data=\"M 0,0 L 10,10\" Fill=\"{StaticResource b0}\"/>", ns);

            Assert.AreEqual(1, mapped.Tree.Resources!.Entries.Count, ns);
            Assert.IsFalse(mapped.Has("UNRESOLVED_BRUSH_REF"), ns);
        }
    }

    [TestMethod]
    public void Reader_EntriesDirectlyUnderTheResourcesElement_AreReadWithADiagnostic()
    {
        var mapped = Map("<FixedPage.Resources><SolidColorBrush x:Key=\"b0\" Color=\"#FF0000FF\"/></FixedPage.Resources>");

        Assert.AreEqual(1, mapped.Tree.Resources!.Entries.Count);
        Assert.IsTrue(mapped.Diagnostics.Any(d => d.Contains("wrapped in a <ResourceDictionary>", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Mapper_EntryThatRefersToAnEarlierEntryOfItsOwnDictionary_ResolvesIt()
    {
        var mapped = Map("<FixedPage.Resources><ResourceDictionary><SolidColorBrush x:Key=\"b0\" Color=\"#FF00FF00\"/>"
            + "<Path x:Key=\"p0\" Data=\"M 0,0 L 5,5\" Fill=\"{StaticResource b0}\"/></ResourceDictionary></FixedPage.Resources>");

        Assert.IsFalse(mapped.Has("UNRESOLVED_BRUSH_REF"), string.Join("; ", mapped.Issues.Select(i => i.Message)));
        var path = (XpsPathNode)mapped.Tree.Resources!.Entries["p0"];
        Assert.IsInstanceOfType<XpsSolidColorBrush>(path.Fill);
    }

    private const string RemoteDictionary =
        "<ResourceDictionary xmlns=\"" + Xps + "\" xmlns:x=\"" + KeyNs + "\"><SolidColorBrush x:Key=\"rb\" Color=\"#FFFF0000\"/></ResourceDictionary>";

    private const string UsesRemote =
        "<FixedPage.Resources><ResourceDictionary Source=\"/Resources/d.dict\"/></FixedPage.Resources><Path Data=\"M 0,0 L 10,10\" Fill=\"{StaticResource rb}\"/>";

    [TestMethod]
    public void Reader_RemoteDictionary_IsLoadedAndResolvesReferences()
    {
        var mapped = Map(UsesRemote, loader: source => source == "/Resources/d.dict" ? RemoteDictionary : null);

        Assert.IsFalse(mapped.Has("UNRESOLVED_BRUSH_REF"));
        Assert.AreEqual("/Resources/d.dict", mapped.Tree.Resources!.Source);
        Assert.AreEqual(0, mapped.Tree.Resources.Entries.Count);
        Assert.AreEqual(1, mapped.Tree.Resources.RemoteEntries.Count);
        var fill = (XpsSolidColorBrush)((XpsPathNode)mapped.Tree.Children.Single()).Fill!;
        Assert.AreEqual(XpsColor.FromArgb(255, 255, 0, 0), fill.Color);
    }

    [TestMethod]
    public void Reader_RemoteDictionaryWithoutALoader_SaysWhyTheReferencesAreUnresolved()
    {
        var mapped = Map(UsesRemote);

        Assert.IsTrue(mapped.Diagnostics.Any(d => d.Contains("/Resources/d.dict", StringComparison.Ordinal) && d.Contains("not loaded", StringComparison.Ordinal)));
        Assert.IsTrue(mapped.Has("UNRESOLVED_BRUSH_REF"));
    }

    [TestMethod]
    public void Reader_RemoteDictionaryMissingFromThePackage_IsReported()
    {
        var mapped = Map(UsesRemote, loader: _ => null);

        Assert.IsTrue(mapped.Diagnostics.Any(d => d.Contains("is not in the package", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Reader_PageOfAPackage_LoadsItsRemoteDictionaryFromTheDocumentParts()
    {
        var document = new XpsPackage();
        document.UnknownParts["/Resources/d.dict"] = new UTF8Encoding(false).GetBytes(RemoteDictionary);
        var page = new XpsFixedPage
        {
            PartUri = "/Documents/1/Pages/1.fpage",
            RawXml = Page("<FixedPage.Resources><ResourceDictionary Source=\"../../../Resources/d.dict\"/></FixedPage.Resources><Path Data=\"M 0,0 L 10,10\" Fill=\"{StaticResource rb}\"/>"),
        };

        var dto = new XpsGraphicsDtoReader().ReadFixedPage(document, page);
        var result = new XpsGraphicsMapper().MapFixedPage(dto);

        Assert.AreEqual(1, dto.Resources!.RemoteEntries.Count);
        Assert.AreEqual(0, result.Issues.Count, string.Join("; ", result.Issues.Select(i => i.Message)));
    }

    [TestMethod]
    public void Writer_RemoteDictionary_IsWrittenAsTheReferenceAndReadBack()
    {
        var tree = NewTree();
        tree.Resources = new XpsResourceDictionary { Source = "/Resources/d.dict" };
        tree.Resources.RemoteEntries["rb"] = Black();

        var xml = new XpsGraphicsWriter().WriteFixedPage(tree);

        var dictionary = XDocument.Parse(xml).Root!.Element(XpsName + "FixedPage.Resources")!.Element(XpsName + "ResourceDictionary")!;
        Assert.AreEqual("/Resources/d.dict", (string?)dictionary.Attribute("Source"));
        Assert.IsFalse(dictionary.HasElements, "a remote dictionary is written empty");
        Assert.AreEqual("/Resources/d.dict", new XpsGraphicsDtoReader().ReadFixedPage(xml).Resources!.Source);
    }

    [TestMethod]
    public void Writer_OwnDictionary_ReadsBackWithTheSameEntriesAndTheStandardsKeyNamespace()
    {
        var tree = NewTree();
        tree.Resources = new XpsResourceDictionary();
        tree.Resources.Entries["b0"] = Black();
        tree.Resources.Entries["t0"] = new XpsMatrixTransform { Matrix = new XpsMatrix(1, 0, 0, 1, 5, 5) };

        var xml = new XpsGraphicsWriter().WriteFixedPage(tree);

        StringAssert.Contains(xml, "xmlns:x=\"" + KeyNs + "\"");
        var dto = new XpsGraphicsDtoReader().ReadFixedPage(xml);
        CollectionAssert.AreEquivalent(new[] { "b0", "t0" }, dto.Resources!.Entries.Keys.ToArray());
    }

    // ── What the writer refuses, and what it keeps ─────────────────────────────

    [TestMethod]
    public void Writer_UnfilledFigure_IsWrittenInTheStructuredFormAndComesBackUnfilled()
    {
        var tree = NewTree();
        tree.Children.Add(new XpsPathNode { Data = Line(filled: false), Fill = Black() });

        var xml = new XpsGraphicsWriter().WriteFixedPage(tree);

        StringAssert.Contains(xml, "IsFilled=\"false\"");
        var mapped = new XpsGraphicsMapper().MapFixedPage(new XpsGraphicsDtoReader().ReadFixedPage(xml));
        var geometry = ((XpsPathNode)mapped.Value.Children.Single()).Data!;
        Assert.IsFalse(geometry.Figures.Single().IsFilled);
    }

    [TestMethod]
    public void Writer_NumbersKeepAllTheirDigits()
    {
        var tree = NewTree();
        tree.Children.Add(new XpsPathNode { Data = Line(), Fill = Black(), StrokeThickness = 1234567.891 });

        var xml = new XpsGraphicsWriter().WriteFixedPage(tree);

        var mapped = new XpsGraphicsMapper().MapFixedPage(new XpsGraphicsDtoReader().ReadFixedPage(xml));
        Assert.AreEqual(1234567.891, ((XpsPathNode)mapped.Value.Children.Single()).StrokeThickness);
    }

    [TestMethod]
    public void Writer_SrgbColourOutsideTheRange_WritesAValidHexValueOrIsRefused()
    {
        Assert.AreEqual("#FFFF0000", XpsColor.FromSRgb(1f, 2f, 0f, 0f).ToString());
        Assert.AreEqual("#FF000000", XpsColor.FromSRgb(1f, float.NaN, 0f, 0f).ToString());

        var tree = NewTree();
        tree.Children.Add(new XpsPathNode { Data = Line(), Fill = new XpsSolidColorBrush { Color = XpsColor.FromSRgb(1f, 2f, 0f, 0f) } });

        var ex = Assert.ThrowsException<InvalidOperationException>(() => new XpsGraphicsWriter().WriteFixedPage(tree));
        StringAssert.Contains(ex.Message, "sRGB channel");
    }

    [TestMethod]
    public void Writer_NumberThatIsNotFinite_IsRefused()
    {
        foreach (var value in new[] { double.NaN, double.PositiveInfinity })
        {
            var tree = NewTree();
            tree.Children.Add(new XpsPathNode { Data = Line(), Fill = Black(), StrokeThickness = value });

            Assert.ThrowsException<InvalidOperationException>(() => new XpsGraphicsWriter().WriteFixedPage(tree));
        }
    }

    [TestMethod]
    public void Writer_EnumValueThatIsNotAMember_IsRefused()
    {
        var tree = NewTree();
        tree.Children.Add(new XpsPathNode { Data = Line(), Fill = Black(), StrokeStartLineCap = (XpsLineCap)99 });

        var ex = Assert.ThrowsException<InvalidOperationException>(() => new XpsGraphicsWriter().WriteFixedPage(tree));
        StringAssert.Contains(ex.Message, "XpsLineCap");
    }

    private sealed class UnknownNode : XpsVisualNode
    {
    }

    private sealed class UnknownBrush : XpsBrush
    {
    }

    [TestMethod]
    public void Writer_NodeOrBrushOfAnUnknownType_IsRefusedNotSkipped()
    {
        var node = NewTree();
        node.Children.Add(new UnknownNode());
        Assert.ThrowsException<InvalidOperationException>(() => new XpsGraphicsWriter().WriteFixedPage(node));

        var brush = NewTree();
        brush.Children.Add(new XpsPathNode { Data = Line(), Fill = new UnknownBrush() });
        Assert.ThrowsException<InvalidOperationException>(() => new XpsGraphicsWriter().WriteFixedPage(brush));
    }

    [TestMethod]
    public void Validate_ReportsWithoutThrowingAndWarningsDoNotStopTheWrite()
    {
        var tree = NewTree();
        tree.Children.Add(new XpsCanvasNode { Uid = "u1" });
        tree.Resources = new XpsResourceDictionary { Source = "/Resources/d.dict" };
        tree.Resources.Entries["b0"] = Black();
        tree.Children.Add(new XpsPathNode { Data = Line(), Fill = Black(), StrokeThickness = double.NaN });

        var issues = new XpsGraphicsWriter().Validate(tree);

        Assert.IsTrue(issues.Any(i => i.Code == "UID_NOT_WRITTEN" && i.Severity == ValidationSeverity.Warning));
        Assert.IsTrue(issues.Any(i => i.Code == "REMOTE_DICTIONARY_WITH_ENTRIES" && i.Severity == ValidationSeverity.Warning));
        Assert.IsTrue(issues.Any(i => i.Code == "NUMBER_NOT_FINITE" && i.Severity == ValidationSeverity.Error));

        tree.Children.RemoveAt(1);
        Assert.IsNotNull(new XpsGraphicsWriter().WriteFixedPage(tree)); // only warnings left
    }

    [TestMethod]
    public void Validate_TreeThatIsFine_HasNoIssues()
    {
        var tree = NewTree();
        tree.Children.Add(new XpsPathNode { Data = Line(), Fill = Black() });

        Assert.AreEqual(0, new XpsGraphicsWriter().Validate(tree).Count);
    }

    // ── The {} escape ──────────────────────────────────────────────────────────

    [TestMethod]
    public void UnicodeString_StartingWithABrace_IsWrittenWithTheEscape()
    {
        var tree = NewTree();
        tree.Children.Add(new XpsGlyphsNode { FontUri = "/f.odttf", FontRenderingEmSize = 12, UnicodeString = "{Hello}", Fill = Black() });
        tree.Children.Add(new XpsGlyphsNode { FontUri = "/f.odttf", FontRenderingEmSize = 12, UnicodeString = "Hello", Fill = Black() });

        var glyphs = Write(tree).Root!.Elements(XpsName + "Glyphs").ToList();

        Assert.AreEqual("{}{Hello}", (string?)glyphs[0].Attribute("UnicodeString"));
        Assert.AreEqual("Hello", (string?)glyphs[1].Attribute("UnicodeString"));
    }

    [TestMethod]
    public void UnicodeString_WithTheEscape_IsReadWithoutIt()
    {
        var mapped = Map("<Glyphs FontUri=\"/f.odttf\" FontRenderingEmSize=\"12\" OriginX=\"0\" OriginY=\"0\" UnicodeString=\"{}{Hello}\" Fill=\"#FF000000\"/>");

        Assert.AreEqual("{Hello}", ((XpsGlyphsNode)mapped.Tree.Children.Single()).UnicodeString);
    }

    [TestMethod]
    public void UnicodeString_RoundTripsThroughTheWriterAndTheReader()
    {
        var tree = NewTree();
        tree.Children.Add(new XpsGlyphsNode { FontUri = "/f.odttf", FontRenderingEmSize = 12, UnicodeString = "{}literal", Fill = Black() });

        var xml = new XpsGraphicsWriter().WriteFixedPage(tree);

        var mapped = new XpsGraphicsMapper().MapFixedPage(new XpsGraphicsDtoReader().ReadFixedPage(xml));
        Assert.AreEqual("{}literal", ((XpsGlyphsNode)mapped.Value.Children.Single()).UnicodeString);
    }

    // ── Colours ────────────────────────────────────────────────────────────────

    // null when the colour was not accepted (the path then has no fill)
    private static XpsColor? ColourOf(string colour, out Mapped mapped)
    {
        mapped = Map("<Path Data=\"M 0,0 L 5,5\" Fill=\"" + colour + "\"/>");
        return ((XpsPathNode)mapped.Tree.Children.Single()).Fill is XpsSolidColorBrush brush ? brush.Color : null;
    }

    [TestMethod]
    public void Colour_ScRgbWithThreeChannels_HasFullAlpha()
    {
        var colour = ColourOf("sc#1,0.5,0.25", out var mapped).Value;

        Assert.AreEqual(0, mapped.Issues.Count);
        Assert.AreEqual(XpsColorSpace.ScRgb, colour.ColorSpace);
        Assert.AreEqual(1f, colour.A);
        Assert.AreEqual(1f, colour.R);
        Assert.AreEqual(0.5f, colour.G);
        Assert.AreEqual(0.25f, colour.B);
    }

    [TestMethod]
    public void Colour_ScRgbWithFourChannels_ReadsTheAlphaFirst()
    {
        var colour = ColourOf("sc#0.5,1,0.5,0.25", out var mapped).Value;

        Assert.AreEqual(0, mapped.Issues.Count);
        Assert.AreEqual(0.5f, colour.A);
        Assert.AreEqual(1f, colour.R);
    }

    [TestMethod]
    public void Colour_ContextColour_KeepsTheProfileAndTheChannelsAndWritesThemBack()
    {
        var colour = ColourOf("ContextColor /Resources/p.icc 1,0.1,0.2,0.3", out var mapped).Value;

        Assert.AreEqual(0, mapped.Issues.Count, string.Join("; ", mapped.Issues.Select(i => i.Message)));
        Assert.AreEqual(XpsColorSpace.Context, colour.ColorSpace);
        Assert.AreEqual("/Resources/p.icc", colour.ProfileUri);
        CollectionAssert.AreEqual(new[] { 0.1f, 0.2f, 0.3f }, colour.Channels!.ToArray());
        Assert.AreEqual("ContextColor /Resources/p.icc 1,0.1,0.2,0.3", colour.ToString());
    }

    [DataTestMethod]
    [DataRow("#12345 ")]
    [DataRow(" #FFFFFF")]
    [DataRow("#GGGGGG")]
    [DataRow("#FFFFF")]
    [DataRow("sc#1,2")]
    [DataRow("sc#1,0,0,0,0")]
    [DataRow("sc#1e0,0,0")]
    [DataRow("sc#NaN,0,0")]
    [DataRow("ContextColor /p.icc")]
    [DataRow("ContextColor/p.icc 1,0.5")]
    public void Colour_ThatIsNotInTheGrammar_IsReported(string text)
    {
        ColourOf(text, out var mapped);

        Assert.IsTrue(mapped.Issues.Count > 0, text);
    }

    // ── Numbers ────────────────────────────────────────────────────────────────

    [DataTestMethod]
    [DataRow("NaN")]
    [DataRow("Infinity")]
    [DataRow("-Infinity")]
    [DataRow("1e400")]
    [DataRow(" 5")]
    [DataRow("5 ")]
    [DataRow("1,5")]
    [DataRow("")]
    public void Number_ThatIsNotInTheGrammar_IsNotTakenAsAValue(string text)
    {
        var mapped = Map("<Path Data=\"M 0,0 L 5,5\" Fill=\"#FF000000\" StrokeThickness=\"" + text + "\"/>");

        var thickness = ((XpsPathNode)mapped.Tree.Children.Single()).StrokeThickness;
        Assert.IsFalse(double.IsNaN(thickness) || double.IsInfinity(thickness), text);
        Assert.AreEqual(1.0, thickness, "an invalid value leaves the default (" + text + ")");
    }

    [DataTestMethod]
    [DataRow("5", 5.0)]
    [DataRow("-5.25", -5.25)]
    [DataRow("+.5", 0.5)]
    [DataRow("5.", 5.0)]
    [DataRow("2e2", 200.0)]
    [DataRow("1.5E-1", 0.15)]
    public void Number_InTheGrammar_IsRead(string text, double expected)
    {
        var mapped = Map("<Path Data=\"M 0,0 L 5,5\" Fill=\"#FF000000\" StrokeThickness=\"" + text + "\"/>");

        Assert.AreEqual(expected, ((XpsPathNode)mapped.Tree.Children.Single()).StrokeThickness, 1e-12);
    }

    // ── Points, relative moves, enums ──────────────────────────────────────────

    private static string PolyLine(string points) =>
        "<Path Fill=\"#FF000000\"><Path.Data><PathGeometry><PathFigure StartPoint=\"0,0\"><PolyLineSegment Points=\"" + points + "\"/></PathFigure></PathGeometry></Path.Data></Path>";

    private static IReadOnlyList<XpsPoint> PointsOf(Mapped mapped) =>
        ((XpsPolyLineSegment)((XpsPathNode)mapped.Tree.Children.Single()).Data!.Figures.Single().Segments.Single()).Points;

    [TestMethod]
    public void Points_WithWhiteSpaceAroundTheComma_AreRead()
    {
        var mapped = Map(PolyLine("1, 2 3 ,4"));

        Assert.AreEqual(2, PointsOf(mapped).Count);
        Assert.AreEqual(0, mapped.Issues.Count);
    }

    [TestMethod]
    public void Points_WithAMalformedToken_ReportItAndKeepTheRest()
    {
        var mapped = Map(PolyLine("1,2  3,4  5"));

        Assert.AreEqual(2, PointsOf(mapped).Count);
        Assert.IsTrue(mapped.Has("POLYLINESEGMENT_INVALID_POINT"));
    }

    [TestMethod]
    public void StrokeDashArray_WithAMalformedValue_ReportsIt()
    {
        var mapped = Map("<Path Data=\"M 0,0 L 5,5\" Fill=\"#FF000000\" StrokeDashArray=\"2 x 3\"/>");

        Assert.IsTrue(mapped.Has("STROKEDASHARRAY_INVALID"));
        CollectionAssert.AreEqual(new[] { 2.0, 3.0 }, ((XpsPathNode)mapped.Tree.Children.Single()).StrokeDashArray!.ToArray());
    }

    [TestMethod]
    public void AbbreviatedGeometry_RelativeMoveStartsFromTheEndOfThePreviousFigure()
    {
        var mapped = Map("<Path Data=\"M 10,10 L 20,20 m 5,5 l 1,1\" Fill=\"#FF000000\"/>");

        var figures = ((XpsPathNode)mapped.Tree.Children.Single()).Data!.Figures;
        Assert.AreEqual(2, figures.Count);
        Assert.AreEqual(new XpsPoint(25, 25), figures[1].StartPoint);
    }

    [TestMethod]
    public void AbbreviatedGeometry_RelativeMoveAfterAClosedFigureStartsFromItsStartPoint()
    {
        var mapped = Map("<Path Data=\"M 10,10 L 20,20 Z m 5,5 l 1,1\" Fill=\"#FF000000\"/>");

        var figures = ((XpsPathNode)mapped.Tree.Children.Single()).Data!.Figures;
        Assert.AreEqual(new XpsPoint(15, 15), figures[1].StartPoint);
    }

    [TestMethod]
    public void AbbreviatedGeometry_NumberThatOverflows_IsNotAStartPoint()
    {
        var mapped = Map("<Path Data=\"M 1e400,0 L 1,1\" Fill=\"#FF000000\"/>");

        Assert.IsTrue(mapped.Has("ABBREV_GEOM_MISSING_STARTPOINT"));
    }

    [DataTestMethod]
    [DataRow("1")]
    [DataRow("Miter,Bevel")]
    [DataRow("miter")]
    [DataRow(" Miter")]
    public void Enum_ThatIsNotTheNameOfAMember_IsReportedAndKeepsTheDefault(string text)
    {
        var mapped = Map("<Path Data=\"M 0,0 L 5,5\" Fill=\"#FF000000\" StrokeLineJoin=\"" + text + "\"/>");

        Assert.IsTrue(mapped.Issues.Any(i => i.Code == "INVALID_ENUM_XPSLINEJOIN"), text);
        Assert.AreEqual(XpsLineJoin.Miter, ((XpsPathNode)mapped.Tree.Children.Single()).StrokeLineJoin);
    }

    [TestMethod]
    public void Enum_NameOfAMember_IsRead()
    {
        var mapped = Map("<Path Data=\"M 0,0 L 5,5\" Fill=\"#FF000000\" StrokeLineJoin=\"Bevel\"/>");

        Assert.AreEqual(0, mapped.Issues.Count);
        Assert.AreEqual(XpsLineJoin.Bevel, ((XpsPathNode)mapped.Tree.Children.Single()).StrokeLineJoin);
    }
}
