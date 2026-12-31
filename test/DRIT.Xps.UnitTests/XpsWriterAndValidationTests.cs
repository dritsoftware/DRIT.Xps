using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using DRIT.Xps.Model;
using DRIT.Xps.Options;
using DRIT.Xps.Serialization;
using DRIT.Xps.Validation;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class XpsWriterAndValidationTests
{
    [TestMethod]
    public void WriteReadRoundTrip_PreservesFixedPageRawXmlAndDimensions()
    {
        var document = new XpsPackage();
        var fixedDocument = new XpsFixedDocument { DocumentIndex = 1 };
        fixedDocument.Pages.Add(new XpsFixedPage
        {
            PageIndex = 1,
            Width = 320,
            Height = 200,
            RawXml = "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"320\" Height=\"200\"><Canvas Name=\"keep\"/></FixedPage>",
        });
        document.Documents.Add(fixedDocument);

        using var stream = new MemoryStream();
        var writer = new XpsPackageWriter();
        writer.Write(document, stream, new XpsWriteOptions());

        stream.Position = 0;
        var reader = new XpsPackageReader();
        var roundTripped = reader.Read(stream, new XpsReadOptions());

        Assert.AreEqual(1, roundTripped.Documents.Count);
        Assert.AreEqual(1, roundTripped.Documents[0].Pages.Count);
        Assert.AreEqual(320d, roundTripped.Documents[0].Pages[0].Width);
        Assert.AreEqual(200d, roundTripped.Documents[0].Pages[0].Height);
        Assert.IsTrue(roundTripped.Documents[0].Pages[0].RawXml?.Contains("Canvas", StringComparison.Ordinal) == true);
    }

    [TestMethod]
    public void Writer_PreservesUnknownParts_WhenEnabled()
    {
        var document = CreateMinimalDocumentModel();
        document.UnknownParts["/Custom/data.bin"] = new byte[] { 1, 2, 3, 4 };

        using var stream = new MemoryStream();
        new XpsPackageWriter().Write(document, stream, new XpsWriteOptions { PreserveUnknownParts = true });

        stream.Position = 0;
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var unknown = archive.GetEntry("Custom/data.bin");
        Assert.IsNotNull(unknown);
    }

    [TestMethod]
    public void Writer_PreservesUnknownRootRelationshipTypes_WhenEnabled()
    {
        var document = CreateMinimalDocumentModel();
        document.RootRelationships.Add(new XpsRelationship
        {
            Id = "rId99",
            RelationshipType = "urn:vendor:custom-relationship",
            SourceUri = "\\",
            TargetUri = "Custom/data.xml",
            TargetMode = Model.XpsTargetMode.Internal,
        });
        document.UnknownParts["/Custom/data.xml"] = Encoding.UTF8.GetBytes("<custom />");

        using var stream = new MemoryStream();
        new XpsPackageWriter().Write(document, stream, new XpsWriteOptions { PreserveUnknownParts = true });

        stream.Position = 0;
        var relXml = ReadEntryText(stream, "_rels/.rels");
        Assert.IsTrue(relXml.Contains("urn:vendor:custom-relationship", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Writer_UsesDeterministicEntryOrdering()
    {
        var document = CreateMinimalDocumentModel();
        document.UnknownParts["/z-last.bin"] = new byte[] { 9 };
        document.UnknownParts["/a-first.bin"] = new byte[] { 1 };

        using var stream = new MemoryStream();
        new XpsPackageWriter().Write(document, stream, new XpsWriteOptions { DeterministicOutput = true });

        stream.Position = 0;
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var names = archive.Entries.Select(e => e.FullName).ToList();

        // the content types and the root relationships come first (a reader that streams needs them before any part), then the
        // parts by name
        Assert.AreEqual("[Content_Types].xml", names[0]);
        Assert.AreEqual("_rels/.rels", names[1]);
        var parts = names.Skip(2).ToList();
        CollectionAssert.AreEqual(parts.OrderBy(x => x, StringComparer.Ordinal).ToList(), parts);
    }

    [TestMethod]
    public void Validator_FlagsMissingMandatoryRootRelationship()
    {
        var document = CreateMinimalDocumentModel();
        document.RootRelationships.Clear();

        var result = new XpsValidator().Validate(document);

        Assert.IsTrue(result.Issues.Any(x => x.Code == "XPS001"));
    }

    [TestMethod]
    public void Validator_FlagsMissingRelationshipTarget()
    {
        var document = CreateMinimalDocumentModel();
        document.RootRelationships.Add(new XpsRelationship
        {
            Id = "rId200",
            RelationshipType = "urn:test:missing",
            SourceUri = "\\",
            TargetUri = "missing/part.xml",
            TargetMode = Model.XpsTargetMode.Internal,
        });

        var result = new XpsValidator().Validate(document);

        Assert.IsTrue(result.Issues.Any(x => x.Code == "XPS002"));
    }

    private static XpsPackage CreateMinimalDocumentModel()
    {
        var document = new XpsPackage();
        var fixedDocument = new XpsFixedDocument { DocumentIndex = 1 };
        fixedDocument.Pages.Add(new XpsFixedPage { PageIndex = 1, Width = 816, Height = 1056 });
        document.Documents.Add(fixedDocument);

        document.RootRelationships.Add(new XpsRelationship
        {
            Id = "rId1",
            RelationshipType = XpsRelationshipTypes.FixedRepresentation,
            SourceUri = "\\",
            TargetUri = "FixedDocSeq.fdseq",
            TargetMode = Model.XpsTargetMode.Internal,
        });

        return document;
    }

    private static string ReadEntryText(Stream zipStream, string entryName)
    {
        zipStream.Position = 0;
        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);
        var entry = archive.GetEntry(entryName) ?? throw new InvalidOperationException("Missing entry: " + entryName);
        using var entryStream = entry.Open();
        using var reader = new StreamReader(entryStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: false);
        return reader.ReadToEnd();
    }
}
