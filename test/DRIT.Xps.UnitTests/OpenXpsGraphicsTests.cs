using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Serialization.GraphicsReader;
using DRIT.Xps.Serialization.GraphicsWriter;

namespace DRIT.Xps.UnitTests;

/// <summary>
/// An OpenXPS page (ECMA-388) is the same markup as an XPS 1.0 page in another namespace, with its own namespace for <c>x:Key</c>. The typed graphics layer reads
/// both into the same tree and writes either.
/// </summary>
[TestClass]
public sealed class OpenXpsGraphicsTests
{
    private const string Xps = "http://schemas.microsoft.com/xps/2005/06";
    private const string XpsKey = "http://schemas.microsoft.com/xps/2005/06/resourcedictionary-key";
    private const string OpenXps = "http://schemas.openxps.org/oxps/v1.0";
    private const string OpenXpsKey = "http://schemas.openxps.org/oxps/v1.0/resourcedictionary-key";

    // The same page in both families. It has a resource dictionary with a key, a brush that uses it, a canvas with a transform and clip, a path, a glyph run.
    private static string Page(string ns, string keyNs) =>
        $"<FixedPage xmlns=\"{ns}\" xmlns:x=\"{keyNs}\" Width=\"200\" Height=\"100\" xml:lang=\"en-US\">"
        + "<FixedPage.Resources><ResourceDictionary><SolidColorBrush x:Key=\"red\" Color=\"#FFFF0000\"/></ResourceDictionary></FixedPage.Resources>"
        + "<Canvas RenderTransform=\"1,0,0,1,5,5\" Opacity=\"0.5\">"
        + "<Canvas.Clip><PathGeometry Figures=\"M 0,0 L 50,0 L 50,50 Z\"/></Canvas.Clip>"
        + "<Path Data=\"M 10,10 L 40,10 L 40,40 Z\" Fill=\"{StaticResource red}\" Stroke=\"#FF000000\" StrokeThickness=\"2\"/>"
        + "<Glyphs FontUri=\"/f.odttf\" FontRenderingEmSize=\"12\" OriginX=\"10\" OriginY=\"60\" Indices=\"43,50;44\" UnicodeString=\"ab\" Fill=\"#FF0000FF\"/>"
        + "</Canvas></FixedPage>";

    private static XpsFixedPageVisualTree Read(string xml, XpsRemoteDictionaryLoader? loader = null)
    {
        var result = loader is null ? new XpsGraphicsReader().ReadFixedPage(xml) : new XpsGraphicsReader().ReadFixedPage(xml, loader);
        Assert.AreEqual(0, result.Diagnostics.Count, string.Join("; ", result.Diagnostics));
        return result.Tree;
    }

    [TestMethod]
    public void Reader_OpenXpsPage_GivesTheSameTreeAsTheXpsPage()
    {
        var fromXps = Read(Page(Xps, XpsKey));
        var fromOpenXps = Read(Page(OpenXps, OpenXpsKey));

        // equal trees write equal text
        var writer = new XpsGraphicsWriter();
        Assert.AreEqual(writer.WriteFixedPage(fromXps), writer.WriteFixedPage(fromOpenXps));
        Assert.AreEqual(3, fromOpenXps.Children.Count + CountDescendants(fromOpenXps), "canvas, path and glyph run were read");
        var canvas = (XpsCanvasNode)fromOpenXps.Children.Single();
        Assert.AreEqual(0.5, canvas.Opacity);
        Assert.IsInstanceOfType(canvas.Children[0], typeof(XpsPathNode));
        Assert.IsInstanceOfType(canvas.Children[1], typeof(XpsGlyphsNode));
    }

    private static int CountDescendants(XpsFixedPageVisualTree tree) =>
        tree.Children.OfType<XpsCanvasNode>().Sum(c => c.Children.Count);

    [TestMethod]
    public void Reader_OpenXpsResourceReference_IsResolvedThroughTheOpenXpsKey()
    {
        var tree = Read(Page(OpenXps, OpenXpsKey));

        var canvas = (XpsCanvasNode)tree.Children.Single();
        var path = (XpsPathNode)canvas.Children[0];
        var fill = (XpsSolidColorBrush)path.Fill!;
        Assert.AreEqual(XpsColor.FromArgb(255, 255, 0, 0), fill.Color);
    }

    [TestMethod]
    public void Reader_OpenXpsRemoteDictionary_IsLoadedAndRead()
    {
        var page = $"<FixedPage xmlns=\"{OpenXps}\" Width=\"10\" Height=\"10\" xml:lang=\"en\">"
            + "<FixedPage.Resources><ResourceDictionary Source=\"../Resources/Dict.dict\"/></FixedPage.Resources>"
            + "<Path Data=\"M 0,0 L 5,5\" Stroke=\"{StaticResource b1}\"/></FixedPage>";
        var dictionary = $"<ResourceDictionary xmlns=\"{OpenXps}\" xmlns:x=\"{OpenXpsKey}\"><SolidColorBrush x:Key=\"b1\" Color=\"#FF00FF00\"/></ResourceDictionary>";

        var tree = Read(page, source => source.EndsWith("Dict.dict", StringComparison.Ordinal) ? dictionary : null);

        var stroke = (XpsSolidColorBrush)((XpsPathNode)tree.Children.Single()).Stroke!;
        Assert.AreEqual(XpsColor.FromArgb(255, 0, 255, 0), stroke.Color);
    }

    [TestMethod]
    public void Writer_OpenXps_WritesEveryElementAndTheKeyInTheOpenXpsNamespaces()
    {
        var tree = Read(Page(Xps, XpsKey));

        var document = XDocument.Parse(new XpsGraphicsWriter().WriteFixedPage(tree, XpsFormat.OpenXps));

        Assert.AreEqual(OpenXps, document.Root!.Name.NamespaceName);
        Assert.IsTrue(document.Descendants().All(e => e.Name.NamespaceName == OpenXps), "every element is in the OpenXPS namespace");
        var key = document.Descendants().SelectMany(e => e.Attributes()).Single(a => a.Name.LocalName == "Key");
        Assert.AreEqual(OpenXpsKey, key.Name.NamespaceName);
        Assert.IsFalse(document.ToString().Contains("schemas.microsoft.com/xps", StringComparison.Ordinal), "nothing of the XPS 1.0 namespaces is left");
    }

    [TestMethod]
    public void Writer_Xps_IsUnchangedByTheFormatOverload()
    {
        var tree = Read(Page(Xps, XpsKey));
        var writer = new XpsGraphicsWriter();

        Assert.AreEqual(writer.WriteFixedPage(tree), writer.WriteFixedPage(tree, XpsFormat.Xps));
        Assert.AreEqual(Xps, XDocument.Parse(writer.WriteFixedPage(tree)).Root!.Name.NamespaceName);
    }

    [TestMethod]
    public void RoundTrip_XpsToOpenXpsAndBack_IsLossless()
    {
        var writer = new XpsGraphicsWriter();
        var original = writer.WriteFixedPage(Read(Page(Xps, XpsKey)));

        var openXps = writer.WriteFixedPage(Read(original), XpsFormat.OpenXps);
        var back = writer.WriteFixedPage(Read(openXps), XpsFormat.Xps);

        Assert.AreEqual(original, back);
    }

    [TestMethod]
    public void Reader_PackageOverload_ReadsAnOpenXpsPageAndItsRemoteDictionary()
    {
        var package = new XpsPackage { Format = XpsFormat.OpenXps };
        var page = new XpsFixedPage
        {
            PartUri = "/Documents/1/Pages/1.fpage",
            RawXml = $"<FixedPage xmlns=\"{OpenXps}\" Width=\"10\" Height=\"10\" xml:lang=\"en\">"
                + "<FixedPage.Resources><ResourceDictionary Source=\"../Resources/Dict.dict\"/></FixedPage.Resources>"
                + "<Path Data=\"M 0,0 L 5,5\" Stroke=\"{StaticResource b1}\"/></FixedPage>",
        };
        package.UnknownParts["/Documents/1/Resources/Dict.dict"] = System.Text.Encoding.UTF8.GetBytes(
            $"<ResourceDictionary xmlns=\"{OpenXps}\" xmlns:x=\"{OpenXpsKey}\"><SolidColorBrush x:Key=\"b1\" Color=\"#FF0000FF\"/></ResourceDictionary>");

        var result = new XpsGraphicsReader().ReadFixedPage(package, page);

        Assert.AreEqual(0, result.Diagnostics.Count, string.Join("; ", result.Diagnostics));
        Assert.AreEqual(XpsColor.FromArgb(255, 0, 0, 255), ((XpsSolidColorBrush)((XpsPathNode)result.Tree.Children.Single()).Stroke!).Color);
    }
}
