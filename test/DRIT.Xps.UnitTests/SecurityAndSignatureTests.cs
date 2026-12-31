using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using DRIT.Xps.Model;
using DRIT.Xps.Options;
using DRIT.Xps.Serialization;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class SecurityAndSignatureTests
{
    [TestMethod]
    public void Reader_RejectsPackageWhenPartCountLimitExceeded()
    {
        using var stream = CreatePackageWithManyEntries(3);
        var reader = new XpsPackageReader();

        Assert.ThrowsException<InvalidDataException>(() => reader.Read(stream, new XpsReadOptions { MaxPartCount = 2 }));
    }

    [TestMethod]
    public void Reader_RejectsPackageWhenUncompressedSizeExceeded()
    {
        using var stream = CreatePackageWithLargePayload(4000);
        var reader = new XpsPackageReader();

        Assert.ThrowsException<InvalidDataException>(() => reader.Read(stream, new XpsReadOptions { MaxUncompressedPackageBytes = 1000 }));
    }

    [TestMethod]
    public void Writer_BlocksSignedPackageRewriteByDefault()
    {
        var document = new XpsPackage();
        var fixedDocument = new XpsFixedDocument { DocumentIndex = 1 };
        fixedDocument.Pages.Add(new XpsFixedPage { PageIndex = 1 });
        document.Documents.Add(fixedDocument);
        document.RootRelationships.Add(new XpsRelationship
        {
            Id = "rIdSig",
            RelationshipType = XpsRelationshipTypes.DigitalSignatureOrigin,
            SourceUri = "\\",
            TargetUri = "_xmlsignatures/origin.sigs",
            TargetMode = Model.XpsTargetMode.Internal,
        });

        using var output = new MemoryStream();
        var writer = new XpsPackageWriter();

        Assert.ThrowsException<InvalidOperationException>(() => writer.Write(document, output, new XpsWriteOptions()));
    }

    [TestMethod]
    public void Writer_AllowsSignedPackageRewriteWhenExplicitlyEnabled()
    {
        var document = new XpsPackage();
        var fixedDocument = new XpsFixedDocument { DocumentIndex = 1 };
        fixedDocument.Pages.Add(new XpsFixedPage { PageIndex = 1 });
        document.Documents.Add(fixedDocument);
        document.RootRelationships.Add(new XpsRelationship
        {
            Id = "rIdSig",
            RelationshipType = XpsRelationshipTypes.DigitalSignatureOrigin,
            SourceUri = "\\",
            TargetUri = "_xmlsignatures/origin.sigs",
            TargetMode = Model.XpsTargetMode.Internal,
        });

        using var output = new MemoryStream();
        var writer = new XpsPackageWriter();

        writer.Write(document, output, new XpsWriteOptions
        {
            PreventSignedPackageRewrite = true,
            AllowSignedPackageRewrite = true,
        });

        Assert.IsTrue(output.Length > 0);
    }

    private static MemoryStream CreatePackageWithManyEntries(int totalEntries)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(zip, "[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/></Types>");
            AddEntry(zip, "_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\" />");
            for (var i = 0; i < totalEntries; i++)
            {
                AddEntry(zip, $"extra/{i}.bin", "x");
            }
        }

        stream.Position = 0;
        return stream;
    }

    private static MemoryStream CreatePackageWithLargePayload(int payloadSize)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(zip, "[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"fdseq\" ContentType=\"application/vnd.ms-package.xps-fixeddocumentsequence+xml\"/></Types>");
            AddEntry(zip, "_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.microsoft.com/xps/2005/06/fixedrepresentation\" Target=\"FixedDocSeq.fdseq\"/></Relationships>");
            AddEntry(zip, "FixedDocSeq.fdseq", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><FixedDocumentSequence xmlns=\"http://schemas.microsoft.com/xps/2005/06\"/>");
            AddEntry(zip, "payload.bin", new string('a', payloadSize));
        }

        stream.Position = 0;
        return stream;
    }

    private static void AddEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var stream = entry.Open();
        var bytes = Encoding.UTF8.GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }
}