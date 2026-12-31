using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Options;
using DRIT.Xps.Packaging.Opc;
using DRIT.Xps.Serialization;
using DRIT.Xps.Serialization.GraphicsWriter;
using DRIT.Xps.Serialization.Mapping;
using DRIT.Xps.Serialization.XsdDto;

namespace DRIT.Xps.UnitTests;

/// <summary>
/// Files that are malformed or hostile must be refused or survived, never hang, crash the process or exhaust memory.
/// </summary>
[TestClass]
public sealed class HostileInputTests
{
    private const string XpsNs = "http://schemas.microsoft.com/xps/2005/06";

    // ── Helpers ────────────────────────────────────────────────────────────────

    private static string Page(string body, string attributes = "xml:lang=\"en-US\"") =>
        $"<FixedPage xmlns=\"{XpsNs}\" Width=\"96\" Height=\"96\" {attributes}>{body}</FixedPage>";

    private static byte[] BuildXps(string pageXml, string? sequenceXml = null, params string[] folderEntries)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml",
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"fdseq\" ContentType=\"" + XpsContentTypes.FixedDocumentSequence + "\"/>"
                + "<Default Extension=\"fdoc\" ContentType=\"" + XpsContentTypes.FixedDocument + "\"/>"
                + "<Default Extension=\"fpage\" ContentType=\"" + XpsContentTypes.FixedPage + "\"/></Types>");
            Add(zip, "_rels/.rels",
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"" + XpsRelationshipTypes.FixedRepresentation + "\" Target=\"/FixedDocSeq.fdseq\"/></Relationships>");
            Add(zip, "FixedDocSeq.fdseq",
                sequenceXml ?? $"<FixedDocumentSequence xmlns=\"{XpsNs}\"><DocumentReference Source=\"/Documents/1/FixedDoc.fdoc\"/></FixedDocumentSequence>");
            Add(zip, "Documents/1/FixedDoc.fdoc",
                $"<FixedDocument xmlns=\"{XpsNs}\"><PageContent Source=\"Pages/1.fpage\"/></FixedDocument>");
            Add(zip, "Documents/1/Pages/1.fpage", pageXml);
            foreach (var folder in folderEntries)
            {
                zip.CreateEntry(folder);
            }
        }

        return buffer.ToArray();
    }

    private static void Add(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name);
        using var stream = entry.Open();
        var bytes = new UTF8Encoding(false).GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }

    private static string NestedCanvases(int depth) =>
        string.Concat(Enumerable.Repeat("<Canvas>", depth)) + string.Concat(Enumerable.Repeat("</Canvas>", depth));

    /// <summary>Runs <paramref name="action"/> and fails the test when it does not finish: a hang must not stall the run.</summary>
    private static T FinishesWithin<T>(Func<T> action, int seconds = 10)
    {
        var task = Task.Run(action);
        Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(seconds)), "the operation did not finish");
        return task.Result;
    }

    private static MapResult<XpsFixedPageVisualTree> MapPath(string data)
    {
        var dto = new XpsGraphicsDtoReader().ReadFixedPage(Page($"<Path Data=\"{data}\" Fill=\"#FF000000\"/>"));
        return new XpsGraphicsMapper().MapFixedPage(dto);
    }

    private sealed class NonSeekableStream : Stream
    {
        private readonly Stream _inner;

        public NonSeekableStream(byte[] bytes) => _inner = new MemoryStream(bytes);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // ── Abbreviated geometry ───────────────────────────────────────────────────

    [DataTestMethod]
    [DataRow("M 0,0 L 5")]
    [DataRow("M 0,0 C 1,1 2,2")]
    [DataRow("M 0,0 A 1 1 0 0")]
    [DataRow("M 0,0 L 1,1 7")]
    public void AbbreviatedGeometry_IncompleteCommand_FinishesAndReportsIt(string data)
    {
        var result = FinishesWithin(() => MapPath(data));

        Assert.IsTrue(result.Issues.Any(i => i.Code == "ABBREV_GEOM_INCOMPLETE"), "no incomplete-command issue was reported");
    }

    [TestMethod]
    public void AbbreviatedGeometry_IncompleteCommand_ParsingContinuesWithTheNextCommand()
    {
        var result = FinishesWithin(() => MapPath("M 0,0 L 1,1 7 L 2,2 Z"));

        var path = (XpsPathNode)result.Value.Children[0];
        var figure = path.Data!.Figures.Single();
        Assert.IsTrue(figure.IsClosed);
        var points = figure.Segments.OfType<XpsPolyLineSegment>().SelectMany(s => s.Points).ToList();
        CollectionAssert.AreEqual(new[] { 1d, 2d }, points.Select(p => p.X).ToArray());
    }

    // ── Nesting depth ──────────────────────────────────────────────────────────

    [TestMethod]
    public void GraphicsReader_PageNestedFarTooDeep_IsRefused()
    {
        var xml = Page(NestedCanvases(4000));

        Assert.ThrowsException<InvalidDataException>(() => new XpsGraphicsDtoReader().ReadFixedPage(xml));
    }

    [TestMethod]
    public void PackageReader_PageNestedFarTooDeep_IsRefused()
    {
        using var stream = new MemoryStream(BuildXps(Page(NestedCanvases(4000))));

        Assert.ThrowsException<InvalidDataException>(() => new XpsPackageReader().Read(stream));
    }

    [TestMethod]
    public void GraphicsReader_PageWithRealisticNesting_IsRead()
    {
        var dto = new XpsGraphicsDtoReader().ReadFixedPage(Page(NestedCanvases(100)));

        Assert.AreEqual(1, dto.Children.Count);
    }

    [TestMethod]
    public void GraphicsWriter_TreeNestedFarTooDeepInCode_IsRefused()
    {
        var tree = new XpsFixedPageVisualTree { Width = 96, Height = 96 };
        var canvas = new XpsCanvasNode();
        tree.Children.Add(canvas);
        for (var i = 0; i < 1000; i++)
        {
            var child = new XpsCanvasNode();
            canvas.Children.Add(child);
            canvas = child;
        }

        Assert.ThrowsException<InvalidOperationException>(() => new XpsGraphicsWriter().WriteFixedPage(tree));
    }

    // ── DTD ────────────────────────────────────────────────────────────────────

    [TestMethod]
    public void PackageReader_PageWithDocumentTypeDeclaration_IsRefused()
    {
        var page = "<!DOCTYPE FixedPage [<!ENTITY w \"816\">]>" + Page(string.Empty).Replace("Width=\"96\"", "Width=\"&w;\"");
        using var stream = new MemoryStream(BuildXps(page));

        Assert.ThrowsException<InvalidDataException>(() => new XpsPackageReader().Read(stream));
    }

    [TestMethod]
    public void PackageReader_SequenceWithDocumentTypeDeclaration_IsRefused()
    {
        var sequence = "<!DOCTYPE s [<!ENTITY d \"/Documents/1/FixedDoc.fdoc\">]>"
            + $"<FixedDocumentSequence xmlns=\"{XpsNs}\"><DocumentReference Source=\"&d;\"/></FixedDocumentSequence>";
        using var stream = new MemoryStream(BuildXps(Page(string.Empty), sequence));

        Assert.ThrowsException<InvalidDataException>(() => new XpsPackageReader().Read(stream));
    }

    [TestMethod]
    public void GraphicsReader_PageWithDocumentTypeDeclaration_IsRefused()
    {
        var xml = "<!DOCTYPE FixedPage []>" + Page(string.Empty);

        Assert.ThrowsException<InvalidDataException>(() => new XpsGraphicsDtoReader().ReadFixedPage(xml));
    }

    // ── Inflated size ──────────────────────────────────────────────────────────

    [TestMethod]
    public void PackageReader_PartLargerThanThePartLimit_IsRefused()
    {
        var page = Page("<Canvas Name=\"" + new string('x', 20_000) + "\"/>");
        using var stream = new MemoryStream(BuildXps(page));

        var ex = Assert.ThrowsException<InvalidDataException>(
            () => new XpsPackageReader().Read(stream, new XpsReadOptions { MaxPartBytes = 4_000 }));
        StringAssert.Contains(ex.Message, "maximum part size");
    }

    [TestMethod]
    public void PackageReader_PartWithinTheLimits_IsRead()
    {
        using var stream = new MemoryStream(BuildXps(Page("<Canvas/>")));

        var model = new XpsPackageReader().Read(stream, new XpsReadOptions { MaxPartBytes = 4_000 });

        Assert.AreEqual(1, model.Documents.Single().Pages.Count);
    }

    // ── Stream ownership and file access ───────────────────────────────────────

    [TestMethod]
    public void PackageReader_ReadingAStream_LeavesItOpen()
    {
        using var stream = new MemoryStream(BuildXps(Page("<Canvas/>")));

        new XpsPackageReader().Read(stream);

        Assert.IsTrue(stream.CanRead, "the reader closed the caller's stream");
        stream.Position = 0;
    }

    [TestMethod]
    public void PackageReader_NonSeekableStream_IsRead()
    {
        using var stream = new NonSeekableStream(BuildXps(Page("<Canvas/>")));

        var model = new XpsPackageReader().Read(stream);

        Assert.AreEqual(1, model.Documents.Single().Pages.Count);
    }

    [TestMethod]
    public void PackageReader_ReadOnlyFile_IsReadAndReleased()
    {
        var path = Path.Combine(Path.GetTempPath(), "drit-xps-" + Guid.NewGuid().ToString("N") + ".xps");
        File.WriteAllBytes(path, BuildXps(Page("<Canvas/>")));
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            var model = new XpsPackageReader().Read(path);

            Assert.AreEqual(1, model.Documents.Single().Pages.Count);
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path); // would throw if the reader still held the file
            Assert.IsFalse(File.Exists(path));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
        }
    }

    [TestMethod]
    public void ZipPackageOpen_FileThatIsNotAPackage_DoesNotKeepItLocked()
    {
        var path = Path.Combine(Path.GetTempPath(), "drit-xps-" + Guid.NewGuid().ToString("N") + ".xps");
        File.WriteAllText(path, "this is not a zip archive");
        try
        {
            Assert.ThrowsException<InvalidDataException>(() => ZipPackage.Open(path));

            File.Delete(path);
            Assert.IsFalse(File.Exists(path));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    // ── Folder entries ─────────────────────────────────────────────────────────

    [TestMethod]
    public void PackageReader_FolderEntries_AreNotParts()
    {
        using var stream = new MemoryStream(BuildXps(Page("<Canvas/>"), null, "Documents/", "Documents/1/", "Documents/1/Pages/"));

        var model = new XpsPackageReader().Read(stream);

        Assert.IsFalse(model.UnknownParts.Keys.Any(k => k.EndsWith("/", StringComparison.Ordinal)),
            "folder entries became parts: " + string.Join(", ", model.UnknownParts.Keys));
    }

    [TestMethod]
    public void RoundTrip_FolderEntries_AreNotWrittenBack()
    {
        using var source = new MemoryStream(BuildXps(Page("<Canvas/>"), null, "Documents/", "Documents/1/"));
        var model = new XpsPackageReader().Read(source);

        using var output = new MemoryStream();
        new XpsPackageWriter().Write(model, output);

        output.Position = 0;
        using var zip = new ZipArchive(output, ZipArchiveMode.Read);
        Assert.IsFalse(zip.Entries.Any(e => e.FullName.EndsWith("/", StringComparison.Ordinal)));
    }

    // ── xml:lang ───────────────────────────────────────────────────────────────

    [TestMethod]
    public void PageWrittenFromTheModel_HasTheRequiredLanguage()
    {
        var xml = new FixedPageSerializer().Write(new XpsFixedPage { Width = 96, Height = 96 });

        Assert.AreEqual("und", (string?)XDocument.Parse(xml).Root!.Attribute(XNamespace.Xml + "lang"));
    }

    [TestMethod]
    public void PageLanguage_SurvivesWriteAndRead()
    {
        var serializer = new FixedPageSerializer();
        var xml = serializer.Write(new XpsFixedPage { Width = 96, Height = 96, Language = "hu-HU" });

        Assert.AreEqual("hu-HU", serializer.Read(xml).Language);
    }

    [TestMethod]
    public void PageLanguage_DefaultsToUndeterminedWhenThePageHasNone()
    {
        var page = new FixedPageSerializer().Read(Page(string.Empty, attributes: string.Empty));

        Assert.AreEqual("und", page.Language);
    }

    [TestMethod]
    public void GraphicsWriter_TreeWithoutALanguage_WritesTheRequiredLanguage()
    {
        var xml = new XpsGraphicsWriter().WriteFixedPage(new XpsFixedPageVisualTree { Width = 96, Height = 96 });

        Assert.AreEqual("und", (string?)XDocument.Parse(xml).Root!.Attribute(XNamespace.Xml + "lang"));
    }

    // ── Glyphs language ────────────────────────────────────────────────────────

    [TestMethod]
    public void GlyphsLanguage_IsWrittenAsXmlLangAndReadBack()
    {
        var tree = new XpsFixedPageVisualTree { Width = 96, Height = 96, Language = "en-US" };
        tree.Children.Add(new XpsGlyphsNode
        {
            FontUri = "/Resources/Fonts/f.odttf",
            FontRenderingEmSize = 12,
            OriginX = 10,
            OriginY = 20,
            UnicodeString = "Szia",
            Language = "hu-HU",
        });

        var xml = new XpsGraphicsWriter().WriteFixedPage(tree);

        var glyphs = XDocument.Parse(xml).Root!.Elements(XName.Get("Glyphs", XpsNs)).Single();
        Assert.AreEqual("hu-HU", (string?)glyphs.Attribute(XNamespace.Xml + "lang"));
        var dto = new XpsGraphicsDtoReader().ReadFixedPage(xml);
        Assert.AreEqual("hu-HU", ((XpsGlyphsDto)dto.Children.Single()).Language);
    }
}
