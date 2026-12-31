using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Serialization;
using DRIT.Xps.Serialization.GraphicsReader;
using DRIT.Xps.Serialization.GraphicsWriter;
using DRIT.Xps.Validation;

namespace DRIT.Xps.UnitTests;

/// <summary>Hyperlinks on page content (<c>FixedPage.NavigateUri</c>) and the link targets a fixed document names for its pages.</summary>
[TestClass]
public sealed class HyperlinkAndLinkTargetTests
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/xps/2005/06";

    // ── Hyperlinks ──────────────────────────────────────────────────────────────

    [TestMethod]
    public void Write_HyperlinkOnCanvasPathAndGlyphs_UsesTheAttributeOfTheStandard()
    {
        var tree = new XpsFixedPageVisualTree { Width = 100, Height = 100 };
        var canvas = new XpsCanvasNode { NavigateUri = "https://example.com/canvas" };
        canvas.Children.Add(new XpsPathNode { NavigateUri = "https://example.com/path" });
        canvas.Children.Add(new XpsGlyphsNode
        {
            NavigateUri = "../FixedDoc.fdoc#chapter", FontUri = "/Resources/f.ttf", FontRenderingEmSize = 10, UnicodeString = "a",
        });
        tree.Children.Add(canvas);

        var xml = new XpsGraphicsWriter().WriteFixedPage(tree);

        var elements = XDocument.Parse(xml).Root!.Descendants().Where(e => e.Name.LocalName is "Canvas" or "Path" or "Glyphs").ToList();
        CollectionAssert.AreEqual(
            new[] { "https://example.com/canvas", "https://example.com/path", "../FixedDoc.fdoc#chapter" },
            elements.Select(e => (string?)e.Attribute("FixedPage.NavigateUri")).ToArray());
        Assert.IsFalse(elements.Any(e => e.Attribute("NavigateUri") is not null));

        var read = new XpsGraphicsReader().ReadFixedPage(xml).Tree;
        var readCanvas = (XpsCanvasNode)read.Children.Single();
        Assert.AreEqual("https://example.com/canvas", readCanvas.NavigateUri);
        CollectionAssert.AreEqual(
            new[] { "https://example.com/path", "../FixedDoc.fdoc#chapter" },
            readCanvas.Children.Select(node => node.NavigateUri).ToArray());
    }

    [TestMethod]
    public void Read_HyperlinkUnderTheNameEarlierVersionsWrote_IsStillRead()
    {
        var xml = $"<FixedPage xmlns=\"{Ns}\" Width=\"100\" Height=\"100\" xml:lang=\"und\"><Path NavigateUri=\"https://example.com/\"/></FixedPage>";

        var tree = new XpsGraphicsReader().ReadFixedPage(xml).Tree;

        Assert.AreEqual("https://example.com/", tree.Children.Single().NavigateUri);
    }

    [DataTestMethod]
    [DataRow("FixedPage.NavigateUri")]
    [DataRow("NavigateUri")]
    public void Write_HyperlinkOnThePageElement_IsRefused(string attribute)
    {
        var xml = $"<FixedPage xmlns=\"{Ns}\" Width=\"100\" Height=\"100\" xml:lang=\"und\" {attribute}=\"https://example.com/\"/>";
        var tree = new XpsGraphicsReader().ReadFixedPage(xml).Tree;
        var writer = new XpsGraphicsWriter();

        Assert.AreEqual("https://example.com/", tree.NavigateUri);
        Assert.AreEqual("NAVIGATEURI_ON_FIXEDPAGE", writer.Validate(tree).Single().Code);
        Assert.ThrowsException<InvalidOperationException>(() => writer.WriteFixedPage(tree));
    }

    // ── Link targets ────────────────────────────────────────────────────────────

    private static XpsPackage TwoPages(XpsFormat format = XpsFormat.Xps)
    {
        var package = new XpsPackage { Format = format };
        var document = new XpsFixedDocument();
        document.Pages.Add(new XpsFixedPage());
        document.Pages.Add(new XpsFixedPage());
        package.Documents.Add(document);
        return package;
    }

    private static byte[] Write(XpsPackage package)
    {
        using var output = new MemoryStream();
        new XpsPackageWriter().Write(package, output);
        return output.ToArray();
    }

    private static XpsPackage Read(byte[] bytes)
    {
        using var input = new MemoryStream(bytes);
        return new XpsPackageReader().Read(input);
    }

    private static byte[] Entry(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var stream = zip.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // a package whose fixed document gives its first page a size and the link target "top"
    private static byte[] Source(string firstTarget = "top")
    {
        var entries = PackageFidelityTests.SampleEntries();
        const string part = "Documents/1/FixedDocument.fdoc";
        entries[part] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(entries[part]).Replace("Name=\"top\"", "Name=\"" + firstTarget + "\""));
        return PackageFidelityTests.Zip(entries);
    }

    private static XElement[] PageContents(byte[] package) =>
        XDocument.Parse(Encoding.UTF8.GetString(Entry(package, "Documents/1/FixedDocument.fdoc")).TrimStart('﻿'))
            .Root!.Elements().Where(e => e.Name.LocalName == "PageContent").ToArray();

    private static string Targets(XElement pageContent) =>
        string.Join(" ", pageContent.Descendants().Where(e => e.Name.LocalName == "LinkTarget").Select(e => (string?)e.Attribute("Name")));

    [DataTestMethod]
    [DataRow(XpsFormat.Xps)]
    [DataRow(XpsFormat.OpenXps)]
    public void LinkTargets_OfANewPackage_AreWrittenAndReadBack(XpsFormat format)
    {
        var package = TwoPages(format);
        package.Documents[0].Pages[1].LinkTargets.Add("chapter_1");
        package.Documents[0].Pages[1].LinkTargets.Add("_Ábra2");

        var read = Read(Write(package));

        Assert.AreEqual(0, read.Documents[0].Pages[0].LinkTargets.Count);
        CollectionAssert.AreEqual(new[] { "chapter_1", "_Ábra2" }, read.Documents[0].Pages[1].LinkTargets.ToArray());
    }

    [TestMethod]
    public void LinkTargets_OfAPackageThatWasRead_AreInTheModelAndTheDocumentPartIsNotRewritten()
    {
        var source = Source();

        var model = Read(source);
        var output = Write(model);

        CollectionAssert.AreEqual(new[] { "top" }, model.Documents[0].Pages[0].LinkTargets.ToArray());
        Assert.AreEqual(0, model.Documents[0].Pages[1].LinkTargets.Count);
        CollectionAssert.AreEqual(Entry(source, "Documents/1/FixedDocument.fdoc"), Entry(output, "Documents/1/FixedDocument.fdoc"));
    }

    [TestMethod]
    public void LinkTargets_ChangedOnAPageThatWasRead_AreWritten()
    {
        var model = Read(Source());
        model.Documents[0].Pages[0].LinkTargets.Add("second");
        model.Documents[0].Pages[1].LinkTargets.Add("third");

        var pages = PageContents(Write(model));

        Assert.AreEqual("top second", Targets(pages[0]));
        Assert.AreEqual("third", Targets(pages[1]));
        Assert.AreEqual("816", (string?)pages[0].Attribute("Width"), "what the reference carried besides the targets is gone");
    }

    [TestMethod]
    public void LinkTargets_RemovedFromAPageThatWasRead_LeaveNoElement()
    {
        var model = Read(Source());
        model.Documents[0].Pages[0].LinkTargets.Clear();

        var pages = PageContents(Write(model));

        Assert.IsFalse(pages[0].HasElements);
    }

    [TestMethod]
    public void LinkTargets_FollowTheirPageWhenPagesAreReorderedOrAdded()
    {
        var model = Read(Source());
        var document = model.Documents[0];
        var first = document.Pages[0];
        document.Pages.RemoveAt(0);
        document.Pages.Add(first);
        var added = new XpsFixedPage { PartUri = "/Documents/1/Pages/3.fpage" };
        added.LinkTargets.Add("added");
        document.Pages.Add(added);

        var read = Read(Write(model)).Documents[0].Pages;

        CollectionAssert.AreEqual(new[] { "", "top", "added" }, read.Select(page => string.Join(" ", page.LinkTargets)).ToArray());
    }

    [DataTestMethod]
    [DataRow("")]
    [DataRow("1st")]
    [DataRow("a-b")]
    [DataRow("a.b")]
    [DataRow("a b")]
    [DataRow("ʰa")]
    public void Write_LinkTargetThatIsNotAName_IsRefused(string name)
    {
        var package = TwoPages();
        package.Documents[0].Pages[0].LinkTargets.Add(name);

        Assert.ThrowsException<InvalidDataException>(() => Write(package));
        Assert.IsTrue(new XpsValidator().Validate(package).Issues.Any(issue => issue.Code == "XPS006"));
    }

    [TestMethod]
    public void Write_LinkTargetUsedOnTwoPages_IsRefused()
    {
        var package = TwoPages();
        package.Documents[0].Pages[0].LinkTargets.Add("twice");
        package.Documents[0].Pages[1].LinkTargets.Add("twice");

        Assert.ThrowsException<InvalidDataException>(() => Write(package));
        Assert.IsTrue(new XpsValidator().Validate(package).Issues.Any(issue => issue.Code == "XPS006"));
    }

    [TestMethod]
    public void Write_InvalidNameThatCameWithThePackage_IsKeptAlsoWhenOtherTargetsChange()
    {
        var model = Read(Source(firstTarget: "not-a-name"));
        model.Documents[0].Pages[1].LinkTargets.Add("added");

        var pages = PageContents(Write(model));

        Assert.AreEqual("not-a-name", Targets(pages[0]));
        Assert.AreEqual("added", Targets(pages[1]));
    }
}
