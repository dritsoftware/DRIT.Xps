using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using DRIT.Xps.Model;
using DRIT.Xps.Options;
using DRIT.Xps.Packaging.Opc;
using DRIT.Xps.Serialization;
using DRIT.Xps.Validation;

namespace DRIT.Xps.UnitTests;

/// <summary>
/// A package that is read and written again keeps what it had: its start part, the relationships and content types of its
/// parts, the XML of its sequence and documents, the bytes of its pages.
/// </summary>
[TestClass]
public sealed class PackageFidelityTests
{
    private const string Xps = "http://schemas.microsoft.com/xps/2005/06";
    private const string OpenXps = "http://schemas.openxps.org/oxps/v1.0";
    private const string RequiredResource = "http://schemas.microsoft.com/xps/2005/06/required-resource";
    private const string PrintTicketType = "application/vnd.ms-printing.printticket+xml";
    private const string CorePropertiesType = "application/vnd.openxmlformats-package.core-properties+xml";

    // ── A package the way other producers write it ─────────────────────────────────────────────────────────────────────

    private static string PageXml(string text = "x", string attributes = "xml:lang=\"en-US\"", string ns = Xps) =>
        $"<FixedPage xmlns=\"{ns}\" Width=\"816\" Height=\"1056\" {attributes}><Glyphs FontUri=\"/Resources/Fonts/a.odttf\" FontRenderingEmSize=\"12\" OriginX=\"10\" OriginY=\"20\" UnicodeString=\"{text}\" Fill=\"#FF000000\"/></FixedPage>";

    internal static SortedDictionary<string, byte[]> SampleEntries(string ns = Xps, string startType = "http://schemas.microsoft.com/xps/2005/06/fixedrepresentation")
    {
        byte[] Text(string value) => new UTF8Encoding(false).GetBytes(value);
        return new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["[Content_Types].xml"] = Text(
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"fpage\" ContentType=\"" + XpsContentTypes.FixedPage + "\"/>"
                + "<Default Extension=\"odttf\" ContentType=\"application/vnd.ms-package.obfuscated-opentype\"/>"
                + "<Default Extension=\"png\" ContentType=\"image/png\"/>"
                + "<Default Extension=\"xml\" ContentType=\"" + PrintTicketType + "\"/>"
                + "<Override PartName=\"/FixedDocumentSequence.fdseq\" ContentType=\"" + XpsContentTypes.FixedDocumentSequence + "\"/>"
                + "<Override PartName=\"/Documents/1/FixedDocument.fdoc\" ContentType=\"" + XpsContentTypes.FixedDocument + "\"/>"
                + "<Override PartName=\"/docProps/core.xml\" ContentType=\"" + CorePropertiesType + "\"/></Types>"),
            ["_rels/.rels"] = Text(
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"R0\" Type=\"" + startType + "\" Target=\"FixedDocumentSequence.fdseq\"/>"
                + "<Relationship Id=\"R1\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/></Relationships>"),
            ["FixedDocumentSequence.fdseq"] = Text($"<FixedDocumentSequence xmlns=\"{ns}\"><DocumentReference Source=\"Documents/1/FixedDocument.fdoc\"/></FixedDocumentSequence>"),
            ["Documents/1/FixedDocument.fdoc"] = Text(
                $"<FixedDocument xmlns=\"{ns}\">"
                + "<PageContent Source=\"Pages/1.fpage\" Width=\"816\" Height=\"1056\"><PageContent.LinkTargets><LinkTarget Name=\"top\"/></PageContent.LinkTargets></PageContent>"
                + "<PageContent Source=\"Pages/2.fpage\"/></FixedDocument>"),
            ["Documents/1/Pages/1.fpage"] = Text(PageXml("one", ns: ns)),
            ["Documents/1/Pages/2.fpage"] = Text(PageXml("two", ns: ns)),
            ["Documents/1/Pages/_rels/1.fpage.rels"] = Text(
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"" + RequiredResource + "\" Target=\"/Resources/Fonts/a.odttf\"/>"
                + "<Relationship Id=\"rId2\" Type=\"" + RequiredResource + "\" Target=\"../Resources/Images/1.png\"/></Relationships>"),
            ["Resources/Fonts/a.odttf"] = new byte[] { 1, 2, 3, 4 },
            ["Documents/1/Resources/Images/1.png"] = new byte[] { 5, 6, 7 },
            ["docProps/core.xml"] = Text("<coreProperties/>"),
            ["Metadata/Job_PT.xml"] = Text("<PrintTicket/>"),
        };
    }

    internal static byte[] Zip(IDictionary<string, byte[]> entries)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in entries)
            {
                using var stream = zip.CreateEntry(entry.Key).Open();
                stream.Write(entry.Value, 0, entry.Value.Length);
            }
        }

        return buffer.ToArray();
    }

    private static XpsPackage Read(byte[] package, XpsReadOptions? options = null)
    {
        using var stream = new MemoryStream(package);
        return new XpsPackageReader().Read(stream, options);
    }

    private static byte[] Write(XpsPackage document, XpsWriteOptions? options = null)
    {
        using var output = new MemoryStream();
        new XpsPackageWriter().Write(document, output, options);
        return output.ToArray();
    }

    private static Dictionary<string, byte[]> EntriesOf(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        return zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        });
    }

    private static string Text(byte[] bytes) => new UTF8Encoding(false).GetString(bytes);

    private static byte[] RoundTrip(byte[] package) => Write(Read(package));

    // ── Start part (a start relationship must name a part that exists) ─────────────────────────────────────────────────

    [TestMethod]
    public void RoundTrip_StartPartWithAnotherName_KeepsTheNameAndTheRelationship()
    {
        var output = RoundTrip(Zip(SampleEntries()));

        var entries = EntriesOf(output);
        Assert.IsTrue(entries.ContainsKey("FixedDocumentSequence.fdseq"), "the start part was renamed");
        Assert.IsFalse(entries.ContainsKey("FixedDocSeq.fdseq"), "a second start part appeared");
        StringAssert.Contains(Text(entries["_rels/.rels"]), "Target=\"FixedDocumentSequence.fdseq\"");

        var again = Read(output);
        Assert.AreEqual("/FixedDocumentSequence.fdseq", again.SequencePartUri);
        Assert.AreEqual(2, again.Documents.Single().Pages.Count);
    }

    [TestMethod]
    public void Write_ModelWithoutSequenceName_UsesTheCanonicalStartPart()
    {
        var model = new XpsPackage();
        model.Documents.Add(new XpsFixedDocument());
        model.Documents[0].Pages.Add(new XpsFixedPage());

        var entries = EntriesOf(Write(model));

        Assert.IsTrue(entries.ContainsKey("FixedDocSeq.fdseq"));
        StringAssert.Contains(Text(entries["_rels/.rels"]), "Target=\"FixedDocSeq.fdseq\"");
    }

    [TestMethod]
    public void Write_StartRelationshipToAnotherPart_IsReplacedByOneToTheStartPart()
    {
        var model = Read(Zip(SampleEntries()));
        model.SequencePartUri = "/Start/Sequence.fdseq"; // the start part moves: the old start relationship would dangle

        var output = Write(model);

        var root = XDocument.Parse(Text(EntriesOf(output)["_rels/.rels"]));
        var starts = root.Root!.Elements().Where(e => ((string?)e.Attribute("Type"))!.EndsWith("fixedrepresentation", StringComparison.Ordinal)).ToList();
        Assert.AreEqual(1, starts.Count);
        Assert.AreEqual("Start/Sequence.fdseq", (string?)starts[0].Attribute("Target"));
        Assert.AreEqual(2, Read(output).Documents.Single().Pages.Count);
    }

    // ── Part-level relationships ───────────────────────────────────────────────────────────────────────────────────────

    [TestMethod]
    public void Read_PageRelationships_AreInTheModel()
    {
        var model = Read(Zip(SampleEntries()));

        var page = model.Documents.Single().Pages[0];
        CollectionAssert.AreEqual(new[] { "rId1", "rId2" }, page.Relationships.Select(r => r.Id).ToArray());
        Assert.IsTrue(page.Relationships.All(r => r.RelationshipType == RequiredResource));
        Assert.AreEqual(0, model.Documents.Single().Pages[1].Relationships.Count);
    }

    [TestMethod]
    public void RoundTrip_PageRelationships_AreWritten()
    {
        var entries = EntriesOf(RoundTrip(Zip(SampleEntries())));

        var rels = XDocument.Parse(Text(entries["Documents/1/Pages/_rels/1.fpage.rels"]));
        var written = rels.Root!.Elements().Select(e => ((string?)e.Attribute("Id"), (string?)e.Attribute("Target"))).ToList();
        CollectionAssert.AreEqual(
            new[] { ("rId1", "/Resources/Fonts/a.odttf"), ("rId2", "../Resources/Images/1.png") },
            written);
        Assert.IsFalse(entries.ContainsKey("Documents/1/Pages/_rels/2.fpage.rels"), "a page without relationships got a rels part");
    }

    [TestMethod]
    public void Write_RelationshipOfARenamedPage_StillPointsToTheSameResource()
    {
        var model = Read(Zip(SampleEntries()));
        model.Documents.Single().Pages[0].PartUri = "/Documents/1/Pages/Moved/First.fpage";

        var output = Write(model);

        var rels = XDocument.Parse(Text(EntriesOf(output)["Documents/1/Pages/Moved/_rels/First.fpage.rels"]));
        var image = rels.Root!.Elements().Single(e => (string?)e.Attribute("Id") == "rId2");
        Assert.AreEqual("../../Resources/Images/1.png", (string?)image.Attribute("Target")); // /Documents/1/Resources/Images/1.png, from /Documents/1/Pages/Moved/
    }

    [TestMethod]
    public void RoundTrip_UnknownPartRelationships_AreKept()
    {
        var entries = SampleEntries();
        entries["Metadata/_rels/Job_PT.xml.rels"] = new UTF8Encoding(false).GetBytes(
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + "<Relationship Id=\"rId9\" Type=\"urn:test/other\" Target=\"../docProps/core.xml\"/></Relationships>");

        var output = RoundTrip(Zip(entries));

        StringAssert.Contains(Text(EntriesOf(output)["Metadata/_rels/Job_PT.xml.rels"]), "Id=\"rId9\"");
    }

    [TestMethod]
    public void Read_RelationshipIdUsedTwice_ReadsTheFirstAndReportsTheOther()
    {
        var entries = SampleEntries();
        entries["Documents/1/Pages/_rels/1.fpage.rels"] = new UTF8Encoding(false).GetBytes(
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + "<Relationship Id=\"rId1\" Type=\"" + RequiredResource + "\" Target=\"/Resources/Fonts/a.odttf\"/>"
            + "<Relationship Id=\"rId1\" Type=\"" + RequiredResource + "\" Target=\"/Resources/Fonts/b.odttf\"/></Relationships>");

        var model = Read(Zip(entries));

        Assert.AreEqual(1, model.Documents.Single().Pages[0].Relationships.Count);
        Assert.IsTrue(model.Issues.Any(i => i.Code == "XPS_RELATIONSHIP_DUPLICATE" && i.PartUri == "/Documents/1/Pages/1.fpage"));
    }

    // ── Content types ──────────────────────────────────────────────────────────────────────────────────────────────────

    [TestMethod]
    public void RoundTrip_ContentTypesOfPreservedParts_AreTheSourcesDeclarations()
    {
        var output = RoundTrip(Zip(SampleEntries()));

        using var package = ZipPackage.Open(new MemoryStream(output));
        string TypeOf(string part) => package.GetPart(new Uri(part, UriKind.Relative)).ContentType;
        Assert.AreEqual(CorePropertiesType, TypeOf("/docProps/core.xml"));
        Assert.AreEqual(PrintTicketType, TypeOf("/Metadata/Job_PT.xml"));
        Assert.AreEqual("application/vnd.ms-package.obfuscated-opentype", TypeOf("/Resources/Fonts/a.odttf"));
        Assert.AreEqual("image/png", TypeOf("/Documents/1/Resources/Images/1.png"));
        Assert.AreEqual(XpsContentTypes.FixedDocument, TypeOf("/Documents/1/FixedDocument.fdoc"));
        Assert.AreEqual(XpsContentTypes.FixedDocumentSequence, TypeOf("/FixedDocumentSequence.fdseq"));
    }

    [TestMethod]
    public void Write_ContentTypes_DeclareTheXpsPartTypesAsDefaults()
    {
        var model = new XpsPackage();
        model.Documents.Add(new XpsFixedDocument());
        model.Documents[0].Pages.Add(new XpsFixedPage());

        var types = XDocument.Parse(Text(EntriesOf(Write(model))["[Content_Types].xml"]));

        var defaults = types.Root!.Elements().Where(e => e.Name.LocalName == "Default").ToDictionary(e => (string)e.Attribute("Extension")!, e => (string)e.Attribute("ContentType")!);
        Assert.AreEqual(XpsContentTypes.FixedDocumentSequence, defaults["fdseq"]);
        Assert.AreEqual(XpsContentTypes.FixedDocument, defaults["fdoc"]);
        Assert.AreEqual(XpsContentTypes.FixedPage, defaults["fpage"]);
        Assert.AreEqual(0, types.Root.Elements().Count(e => e.Name.LocalName == "Override"));
    }

    [TestMethod]
    public void Write_PartAddedInCodeWithoutAContentType_GetsOneFromItsExtension()
    {
        var model = Read(Zip(SampleEntries()));
        model.UnknownParts["/Resources/Images/new.jpg"] = new byte[] { 1 };
        model.UnknownParts["/Resources/blob.bin"] = new byte[] { 2 };

        using var package = ZipPackage.Open(new MemoryStream(Write(model)));

        Assert.AreEqual("image/jpeg", package.GetPart(new Uri("/Resources/Images/new.jpg", UriKind.Relative)).ContentType);
        Assert.AreEqual("application/octet-stream", package.GetPart(new Uri("/Resources/blob.bin", UriKind.Relative)).ContentType);
    }

    // ── The XML of the sequence and the documents ──────────────────────────────────────────────────────────────────────

    [TestMethod]
    public void RoundTrip_SequenceAndDocument_AreWrittenAsTheyWere()
    {
        var source = SampleEntries();

        var entries = EntriesOf(RoundTrip(Zip(source)));

        CollectionAssert.AreEqual(source["FixedDocumentSequence.fdseq"], entries["FixedDocumentSequence.fdseq"]);
        CollectionAssert.AreEqual(source["Documents/1/FixedDocument.fdoc"], entries["Documents/1/FixedDocument.fdoc"]);
    }

    [TestMethod]
    public void Write_PageRemoved_TheOtherReferenceKeepsItsAttributesAndChildren()
    {
        var model = Read(Zip(SampleEntries()));
        model.Documents.Single().Pages.RemoveAt(1);

        var document = XDocument.Parse(Text(EntriesOf(Write(model))["Documents/1/FixedDocument.fdoc"]));

        var pages = document.Root!.Elements().Where(e => e.Name.LocalName == "PageContent").ToList();
        Assert.AreEqual(1, pages.Count);
        Assert.AreEqual("Pages/1.fpage", (string?)pages[0].Attribute("Source"));
        Assert.AreEqual("816", (string?)pages[0].Attribute("Width"));
        Assert.AreEqual("top", (string?)pages[0].Descendants().Single(e => e.Name.LocalName == "LinkTarget").Attribute("Name"));
    }

    [TestMethod]
    public void Write_PagesReordered_TheReferencesFollowWithTheirContent()
    {
        var model = Read(Zip(SampleEntries()));
        var pages = model.Documents.Single().Pages;
        (pages[0], pages[1]) = (pages[1], pages[0]);

        var document = XDocument.Parse(Text(EntriesOf(Write(model))["Documents/1/FixedDocument.fdoc"]));

        var sources = document.Root!.Elements().Where(e => e.Name.LocalName == "PageContent").ToList();
        Assert.AreEqual("Pages/2.fpage", (string?)sources[0].Attribute("Source"));
        Assert.AreEqual("Pages/1.fpage", (string?)sources[1].Attribute("Source"));
        Assert.AreEqual(1, sources[1].Descendants().Count(e => e.Name.LocalName == "LinkTarget"), "the link target stayed with its page");
    }

    [TestMethod]
    public void Write_PageAdded_GetsAReferenceInTheNamespaceOfTheDocument()
    {
        var model = Read(Zip(SampleEntries()));
        model.Documents.Single().Pages.Add(new XpsFixedPage { PartUri = "/Documents/1/Pages/3.fpage" });

        var output = Write(model);

        var document = XDocument.Parse(Text(EntriesOf(output)["Documents/1/FixedDocument.fdoc"]));
        var last = document.Root!.Elements().Last();
        Assert.AreEqual(XName.Get("PageContent", Xps), last.Name);
        Assert.AreEqual("Pages/3.fpage", (string?)last.Attribute("Source"));
        Assert.AreEqual(3, Read(output).Documents.Single().Pages.Count);
    }

    // ── The bytes of the pages ─────────────────────────────────────────────────────────────────────────────────────────

    private static byte[] Utf16Page(string text)
    {
        var xml = "<?xml version=\"1.0\" encoding=\"utf-16\"?>" + PageXml(text);
        return Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(xml)).ToArray();
    }

    [TestMethod]
    public void RoundTrip_Utf16Page_IsWrittenByteForByte()
    {
        var entries = SampleEntries();
        entries["Documents/1/Pages/1.fpage"] = Utf16Page("Árvíztűrő");

        var output = EntriesOf(RoundTrip(Zip(entries)));

        CollectionAssert.AreEqual(entries["Documents/1/Pages/1.fpage"], output["Documents/1/Pages/1.fpage"]);
    }

    [TestMethod]
    public void Read_Utf16PageWithoutAByteOrderMark_IsDecodedByItsFirstCharacters()
    {
        var entries = SampleEntries();
        entries["Documents/1/Pages/1.fpage"] = Encoding.Unicode.GetBytes("<?xml version=\"1.0\" encoding=\"utf-16\"?>" + PageXml("Árvíztűrő"));

        var page = Read(Zip(entries)).Documents.Single().Pages[0];

        StringAssert.Contains(page.RawXml, "Árvíztűrő");
        Assert.AreEqual(816d, page.Width);
    }

    [TestMethod]
    public void Write_EditedPageText_IsWrittenAsUtf8WithAMatchingDeclaration()
    {
        var entries = SampleEntries();
        entries["Documents/1/Pages/1.fpage"] = Utf16Page("old");
        var model = Read(Zip(entries));
        var page = model.Documents.Single().Pages[0];
        page.RawXml = page.RawXml!.Replace("old", "új");

        var bytes = EntriesOf(Write(model))["Documents/1/Pages/1.fpage"];

        var text = new UTF8Encoding(false, true).GetString(bytes); // strict: the bytes are UTF-8
        StringAssert.Contains(text, "encoding=\"utf-8\"");
        StringAssert.Contains(text, "új");
        Assert.IsNotNull(XDocument.Parse(text).Root);
    }

    [TestMethod]
    public void Write_EditedPageSize_IsAppliedToTheXmlAndNothingElseChanges()
    {
        var model = Read(Zip(SampleEntries()));
        var page = model.Documents.Single().Pages[0];
        page.Width = 595;
        page.Height = 842;
        page.Language = "hu-HU";

        var written = XDocument.Parse(Text(EntriesOf(Write(model))["Documents/1/Pages/1.fpage"])).Root!;

        Assert.AreEqual("595", (string?)written.Attribute("Width"));
        Assert.AreEqual("842", (string?)written.Attribute("Height"));
        Assert.AreEqual("hu-HU", (string?)written.Attribute(XNamespace.Xml + "lang"));
        Assert.AreEqual("one", (string?)written.Elements().Single().Attribute("UnicodeString"));
        var reread = Read(Write(model)).Documents.Single().Pages[0];
        Assert.AreEqual(595d, reread.Width);
    }

    // ── OpenXPS ────────────────────────────────────────────────────────────────────────────────────────────────────────

    [TestMethod]
    public void Read_OpenXpsPackage_IsRecognisedAndRead()
    {
        var model = Read(Zip(SampleEntries(OpenXps, "http://schemas.openxps.org/oxps/v1.0/fixedrepresentation")));

        Assert.AreEqual(XpsFormat.OpenXps, model.Format);
        Assert.AreEqual(2, model.Documents.Single().Pages.Count);
        Assert.AreEqual(816d, model.Documents.Single().Pages[0].Width);
    }

    [TestMethod]
    public void RoundTrip_OpenXpsPackage_KeepsItsNamespaceAndRelationshipType()
    {
        var source = SampleEntries(OpenXps, "http://schemas.openxps.org/oxps/v1.0/fixedrepresentation");

        var entries = EntriesOf(RoundTrip(Zip(source)));

        CollectionAssert.AreEqual(source["FixedDocumentSequence.fdseq"], entries["FixedDocumentSequence.fdseq"]);
        StringAssert.Contains(Text(entries["_rels/.rels"]), "http://schemas.openxps.org/oxps/v1.0/fixedrepresentation");
    }

    [TestMethod]
    public void Write_OpenXpsModel_GeneratesOpenXpsParts()
    {
        var model = new XpsPackage { Format = XpsFormat.OpenXps };
        model.Documents.Add(new XpsFixedDocument());
        model.Documents[0].Pages.Add(new XpsFixedPage { Width = 100, Height = 100 });

        var entries = EntriesOf(Write(model));

        Assert.AreEqual(XName.Get("FixedDocumentSequence", OpenXps), XDocument.Parse(Text(entries["FixedDocSeq.fdseq"])).Root!.Name);
        Assert.AreEqual(XName.Get("FixedPage", OpenXps), XDocument.Parse(Text(entries["Documents/1/Pages/1.fpage"])).Root!.Name);
        StringAssert.Contains(Text(entries["_rels/.rels"]), "http://schemas.openxps.org/oxps/v1.0/fixedrepresentation");
        Assert.AreEqual(XpsFormat.OpenXps, Read(Write(model)).Format);
    }

    [TestMethod]
    public void Read_StartPartThatIsNotAFixedDocumentSequence_IsRefused()
    {
        var entries = SampleEntries();
        entries["FixedDocumentSequence.fdseq"] = new UTF8Encoding(false).GetBytes("<Other xmlns=\"urn:unknown\"/>");

        var ex = Assert.ThrowsException<InvalidDataException>(() => Read(Zip(entries)));

        StringAssert.Contains(ex.Message, "not a fixed document sequence");
    }

    // ── Output: order, time, declaration ───────────────────────────────────────────────────────────────────────────────

    [TestMethod]
    public void Write_Deterministic_EntriesHaveAFixedTimeAndTwoWritesAreIdentical()
    {
        var model = Read(Zip(SampleEntries()));

        var first = Write(model);
        var second = Write(model);

        CollectionAssert.AreEqual(first, second);
        using var zip = new ZipArchive(new MemoryStream(first), ZipArchiveMode.Read);
        Assert.IsTrue(zip.Entries.All(e => e.LastWriteTime.DateTime == new DateTime(1980, 1, 1)), "an entry carries a time");
    }

    [TestMethod]
    public void Write_GeneratedXmlParts_HaveAnXmlDeclaration()
    {
        var model = new XpsPackage();
        model.Documents.Add(new XpsFixedDocument());
        model.Documents[0].Pages.Add(new XpsFixedPage());

        var entries = EntriesOf(Write(model));

        foreach (var name in new[] { "[Content_Types].xml", "_rels/.rels", "FixedDocSeq.fdseq", "Documents/1/FixedDoc.fdoc", "Documents/1/Pages/1.fpage" })
        {
            StringAssert.StartsWith(Text(entries[name]), "<?xml version=\"1.0\" encoding=\"utf-8\"?>", name);
        }
    }

    // ── Names and collisions ───────────────────────────────────────────────────────────────────────────────────────────

    [DataTestMethod]
    [DataRow("/Documents/1/Pages/a b.fpage")]
    [DataRow("/Documents/1/Pages/á.fpage")]
    [DataRow("Documents\\1\\Pages\\x y.fpage")]
    [DataRow("/Documents/1/Pages/x.fpage/")]
    [DataRow("/Documents//1.fpage")]
    [DataRow("/Documents/1/Pages/x.")]
    public void Write_PageWithAnInvalidPartName_IsRefused(string partUri)
    {
        var model = new XpsPackage();
        model.Documents.Add(new XpsFixedDocument());
        model.Documents[0].Pages.Add(new XpsFixedPage { PartUri = partUri });

        var ex = Assert.ThrowsException<InvalidDataException>(() => Write(model));

        StringAssert.Contains(ex.Message, "not a valid part name");
    }

    [TestMethod]
    public void Write_TwoDocumentsWithTheSamePartName_IsRefused()
    {
        var model = new XpsPackage();
        model.Documents.Add(new XpsFixedDocument { PartUri = "/Documents/1/FixedDoc.fdoc" });
        model.Documents.Add(new XpsFixedDocument { PartUri = "/documents/1/fixeddoc.fdoc" });

        var ex = Assert.ThrowsException<InvalidDataException>(() => Write(model));

        StringAssert.Contains(ex.Message, "used by");
    }

    [TestMethod]
    public void Write_PageNamedLikeAnUnknownPart_IsRefused()
    {
        var model = Read(Zip(SampleEntries()));
        model.Documents.Single().Pages[0].PartUri = "/Resources/Fonts/a.odttf";

        Assert.ThrowsException<InvalidDataException>(() => Write(model));
    }

    [DataTestMethod]
    [DataRow("/a/b.xml", true)]
    [DataRow("/Documents/1/Pages/1.fpage", true)]
    [DataRow("/a%20b.xml", true)]
    [DataRow("/a/b~c-d_e.f.xml", true)]
    [DataRow("/a/", false)]
    [DataRow("/a//b.xml", false)]
    [DataRow("/a/./b.xml", false)]
    [DataRow("/a/../b.xml", false)]
    [DataRow("/a b.xml", false)]
    [DataRow("/á.xml", false)]
    [DataRow("/a%2Fb.xml", false)]
    [DataRow("/a%5Cb.xml", false)]
    [DataRow("/a%41b.xml", false)]
    [DataRow("/a%zzb.xml", false)]
    [DataRow("/a%2", false)]
    [DataRow("/a.", false)]
    public void PartName_FollowsTheOpcGrammar(string name, bool valid)
    {
        var model = new XpsPackage();
        model.Documents.Add(new XpsFixedDocument());
        model.Documents[0].Pages.Add(new XpsFixedPage { PartUri = name });

        if (valid)
        {
            Write(model); // does not throw
        }
        else
        {
            Assert.ThrowsException<InvalidDataException>(() => Write(model), name);
        }
    }

    // ── Reading problems ───────────────────────────────────────────────────────────────────────────────────────────────

    [TestMethod]
    public void Read_NoStartPart_ThrowsInvalidData()
    {
        var entries = SampleEntries();
        entries.Remove("FixedDocumentSequence.fdseq");

        var ex = Assert.ThrowsException<InvalidDataException>(() => Read(Zip(entries)));

        StringAssert.Contains(ex.Message, "FixedDocumentSequence.fdseq");
    }

    [TestMethod]
    public void Read_MissingPage_IsReportedAndSkipped()
    {
        var entries = SampleEntries();
        entries.Remove("Documents/1/Pages/2.fpage");

        var model = Read(Zip(entries));

        Assert.AreEqual(1, model.Documents.Single().Pages.Count);
        var issue = model.Issues.Single(i => i.Code == "XPS_PART_MISSING");
        Assert.AreEqual("/Documents/1/FixedDocument.fdoc", issue.PartUri);
        Assert.AreEqual(ValidationSeverity.Error, issue.Severity);
        Assert.IsTrue(model.Diagnostics.Any(d => d.Contains("/Documents/1/Pages/2.fpage", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Read_MissingPage_ThrowsWhenTheOptionSaysSo()
    {
        var entries = SampleEntries();
        entries.Remove("Documents/1/Pages/2.fpage");

        Assert.ThrowsException<InvalidDataException>(() => Read(Zip(entries), new XpsReadOptions { ThrowOnInvalidStructure = true }));
    }

    [TestMethod]
    public void Read_RelationshipToAMissingPart_IsReportedUnlessValidationIsOff()
    {
        var entries = SampleEntries();
        entries.Remove("Resources/Fonts/a.odttf");

        var checkedModel = Read(Zip(entries));
        var unchecked_ = Read(Zip(entries), new XpsReadOptions { ValidateRelationships = false });

        Assert.IsTrue(checkedModel.Issues.Any(i => i.Code == "XPS_RELATIONSHIP_TARGET_MISSING" && i.PartUri == "/Documents/1/Pages/1.fpage"));
        Assert.IsFalse(unchecked_.Issues.Any(i => i.Code == "XPS_RELATIONSHIP_TARGET_MISSING"));
    }

    [TestMethod]
    public void Read_PackageThatIsFineHasNoIssues()
    {
        Assert.AreEqual(0, Read(Zip(SampleEntries())).Issues.Count);
    }

    [TestMethod]
    public void Read_TwoEntriesWithTheSamePartName_IsRefused()
    {
        var entries = SampleEntries();
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in entries.Concat(new[] { new KeyValuePair<string, byte[]>("DOCPROPS/core.xml", new byte[] { 1 }) }))
            {
                using var stream = zip.CreateEntry(entry.Key).Open();
                stream.Write(entry.Value, 0, entry.Value.Length);
            }
        }

        Assert.ThrowsException<InvalidDataException>(() => Read(buffer.ToArray()));
    }

    // ── Validator ──────────────────────────────────────────────────────────────────────────────────────────────────────

    [TestMethod]
    public void Validator_ModelWithoutDocuments_IsReported()
    {
        var model = new XpsPackage();
        model.RootRelationships.Add(new XpsRelationship { Id = "rId1", RelationshipType = XpsRelationshipTypes.FixedRepresentation, TargetUri = "FixedDocSeq.fdseq" });

        var result = new XpsValidator().Validate(model);

        Assert.IsTrue(result.Issues.Any(i => i.Code == "XPS003"));
    }

    [TestMethod]
    public void Validator_PageRelationshipToAMissingPart_IsReported()
    {
        var model = Read(Zip(SampleEntries()));
        model.UnknownParts.Remove("/Resources/Fonts/a.odttf");

        var result = new XpsValidator().Validate(model);

        Assert.IsTrue(result.Issues.Any(i => i.Code == "XPS002" && i.Message.Contains("/Resources/Fonts/a.odttf", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Validator_MalformedRelationshipTarget_IsReportedNotThrown()
    {
        var model = Read(Zip(SampleEntries()));
        model.RootRelationships.Add(new XpsRelationship { Id = "bad", RelationshipType = "urn:test", TargetUri = "http://[bad" });

        var result = new XpsValidator().Validate(model);

        Assert.IsTrue(result.Issues.Any(i => i.Code == "XPS005"));
    }

    [TestMethod]
    public void Validator_ReadPackage_HasNoIssues()
    {
        var result = new XpsValidator().Validate(Read(Zip(SampleEntries())));

        Assert.IsTrue(result.IsValid, string.Join("; ", result.Issues.Select(i => i.Code + " " + i.Message)));
    }

    // ── Signatures ─────────────────────────────────────────────────────────────────────────────────────────────────────

    private static XpsPackage SignedModel()
    {
        var entries = SampleEntries();
        var text = new UTF8Encoding(false);
        entries["_rels/.rels"] = text.GetBytes(Text(entries["_rels/.rels"]).Replace("</Relationships>",
            "<Relationship Id=\"R2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin\" Target=\"_xmlsignatures/origin.psdsor\"/></Relationships>"));
        entries["_xmlsignatures/origin.psdsor"] = new byte[] { 0 };
        entries["_xmlsignatures/_rels/origin.psdsor.rels"] = text.GetBytes(
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature\" Target=\"sig1.psdsxs\"/></Relationships>");
        entries["_xmlsignatures/sig1.psdsxs"] = new byte[] { 1 };
        var types = Text(entries["[Content_Types].xml"]).Replace("</Types>",
            "<Default Extension=\"psdsor\" ContentType=\"application/vnd.openxmlformats-package.digital-signature-origin\"/>"
            + "<Default Extension=\"psdsxs\" ContentType=\"application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml\"/></Types>");
        entries["[Content_Types].xml"] = text.GetBytes(types);
        return Read(Zip(entries));
    }

    [TestMethod]
    public void Write_SignedPackage_IsRefusedByDefault()
    {
        Assert.ThrowsException<InvalidOperationException>(() => Write(SignedModel()));
    }

    [TestMethod]
    public void Write_SignedPackageOnRequest_DoesNotCarryTheSignature()
    {
        var output = Write(SignedModel(), new XpsWriteOptions { AllowSignedPackageRewrite = true });

        var entries = EntriesOf(output);
        Assert.IsFalse(entries.Keys.Any(k => k.StartsWith("_xmlsignatures", StringComparison.Ordinal)), "a signature part was carried");
        Assert.IsFalse(Text(entries["_rels/.rels"]).Contains("digital-signature", StringComparison.Ordinal));
        Assert.IsFalse(Text(entries["[Content_Types].xml"]).Contains("digital-signature", StringComparison.Ordinal));
        Assert.IsTrue(entries.ContainsKey("docProps/core.xml"), "an ordinary part was dropped with the signature");
        Assert.AreEqual(2, Read(output).Documents.Single().Pages.Count);
    }

    // ── URI resolution ─────────────────────────────────────────────────────────────────────────────────────────────────

    [DataTestMethod]
    [DataRow("/Documents/1/FixedDoc.fdoc", "Pages/./1.fpage", "/Documents/1/Pages/1.fpage")]
    [DataRow("/Documents/1/FixedDoc.fdoc", "Pages/x/../1.fpage", "/Documents/1/Pages/1.fpage")]
    [DataRow("/a/b.xml", "../../../c.xml", "/c.xml")]
    [DataRow("/a/b.xml", "c\\d.xml", "/a/c/d.xml")]
    [DataRow("/a/b.xml", "mailto:x@y.z", "mailto:x@y.z")]
    [DataRow("/a/b.xml", "/x//y/./z.xml", "/x/y/z.xml")]
    [DataRow("/folder/sub/", "./a.xml", "/folder/sub/a.xml")]
    [DataRow("\\", "FixedDocSeq.fdseq", "FixedDocSeq.fdseq")]
    public void ResolvePartUri_FollowsTheRulesOfRelativeReferences(string source, string target, string expected)
    {
        var actual = ZipPackUriHelper.ResolvePartUri(new Uri(source, UriKind.Relative), new Uri(target, UriKind.RelativeOrAbsolute));

        Assert.AreEqual(expected, actual.OriginalString);
    }

    [DataTestMethod]
    [DataRow("/Documents/1/FixedDoc.fdoc", "/documents/1/Pages/1.fpage", "Pages/1.fpage")]
    [DataRow("/FixedDocSeq.fdseq", "/Documents/1/FixedDoc.fdoc", "Documents/1/FixedDoc.fdoc")]
    [DataRow("/a/b/c.xml", "/a/d/e.xml", "../d/e.xml")]
    [DataRow("a/b.xml", "/a/c.xml", "c.xml")]
    [DataRow("/a%20b/c.xml", "/A B/d.xml", "d.xml")]
    public void GetRelativeUri_ComparesFoldersLikePartNames(string source, string target, string expected)
    {
        var actual = ZipPackUriHelper.GetRelativeUri(new Uri(source, UriKind.Relative), new Uri(target, UriKind.Relative));

        Assert.AreEqual(expected, actual.OriginalString);
    }
}
