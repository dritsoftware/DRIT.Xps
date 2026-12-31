using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using DRIT.Xps.Model;
using DRIT.Xps.Options;
using DRIT.Xps.Serialization;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class XpsSerializationTests
{
    [TestMethod]
    public void FixedDocumentSequenceSerializer_ReadWriteSymmetry()
    {
        var serializer = new FixedDocumentSequenceSerializer();
        var originalSources = new[]
        {
            "Documents/1/FixedDoc.fdoc",
            "Documents/2/FixedDoc.fdoc",
        };

        var xml = serializer.WriteDocumentReferences(originalSources);
        var parsedSources = serializer.ReadDocumentReferences(xml);

        CollectionAssert.AreEqual(originalSources, parsedSources.ToArray());
    }

    [TestMethod]
    public void FixedDocumentSerializer_ReadWriteSymmetry()
    {
        var serializer = new FixedDocumentSerializer();
        var originalSources = new[]
        {
            "Pages/1.fpage",
            "Pages/2.fpage",
            "Pages/3.fpage",
        };

        var linkTargets = new IReadOnlyList<string>[] { new[] { "a", "b" }, Array.Empty<string>(), new[] { "c" } };

        var xml = serializer.WritePageReferences(originalSources, linkTargets, XpsFormat.Xps);
        var parsed = serializer.ReadPageReferences(xml);

        CollectionAssert.AreEqual(originalSources, parsed.Select(page => page.Source).ToArray());
        CollectionAssert.AreEqual(new[] { "a b", "", "c" }, parsed.Select(page => string.Join(" ", page.LinkTargets)).ToArray());
    }

    [TestMethod]
    public void XpsPackageReader_MapsSequenceDocumentsAndPages()
    {
        using var stream = CreateSimpleXpsPackage(
            fixedPageXml: "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"816\" Height=\"1056\" />");

        var reader = new XpsPackageReader();
        var model = reader.Read(stream, new XpsReadOptions());

        Assert.AreEqual(1, model.Documents.Count);
        Assert.AreEqual(1, model.Documents[0].Pages.Count);
        Assert.AreEqual(816d, model.Documents[0].Pages[0].Width);
        Assert.AreEqual(1056d, model.Documents[0].Pages[0].Height);
    }

    [TestMethod]
    public void FixedPageReader_EmitsDiagnosticsForMalformedXml()
    {
        using var stream = CreateSimpleXpsPackage(
            fixedPageXml: "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"bad\" >");

        var reader = new XpsPackageReader();
        var model = reader.Read(stream, new XpsReadOptions());

        Assert.AreEqual(1, model.Documents.Count);
        Assert.AreEqual(1, model.Documents[0].Pages.Count);
        Assert.IsTrue(model.Diagnostics.Any(x => x.Contains("FixedPage XML parse failure", StringComparison.Ordinal)));
    }

    private static MemoryStream CreateSimpleXpsPackage(string fixedPageXml)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(
                zip,
                "[Content_Types].xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
                + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"fdseq\" ContentType=\"application/vnd.ms-package.xps-fixeddocumentsequence+xml\"/>"
                + "<Default Extension=\"fdoc\" ContentType=\"application/vnd.ms-package.xps-fixeddocument+xml\"/>"
                + "<Default Extension=\"fpage\" ContentType=\"application/vnd.ms-package.xps-fixedpage+xml\"/>"
                + "</Types>");

            WriteEntry(
                zip,
                "_rels/.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
                + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"http://schemas.microsoft.com/xps/2005/06/fixedrepresentation\" Target=\"FixedDocSeq.fdseq\"/>"
                + "</Relationships>");

            WriteEntry(
                zip,
                "FixedDocSeq.fdseq",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
                + "<FixedDocumentSequence xmlns=\"http://schemas.microsoft.com/xps/2005/06\">"
                + "<DocumentReference Source=\"Documents/1/FixedDoc.fdoc\"/>"
                + "</FixedDocumentSequence>");

            WriteEntry(
                zip,
                "Documents/1/FixedDoc.fdoc",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
                + "<FixedDocument xmlns=\"http://schemas.microsoft.com/xps/2005/06\">"
                + "<PageContent Source=\"Pages/1.fpage\"/>"
                + "</FixedDocument>");

            WriteEntry(zip, "Documents/1/Pages/1.fpage", fixedPageXml);
        }

        stream.Position = 0;
        return stream;
    }

    private static void WriteEntry(ZipArchive archive, string path, string content)
    {
        var entry = archive.CreateEntry(path);
        using var entryStream = entry.Open();
        var data = Encoding.UTF8.GetBytes(content);
        entryStream.Write(data, 0, data.Length);
    }
}
