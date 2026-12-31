using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using DRIT.Xps.Packaging.Opc;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class OpcPrimitiveTests
{
    [TestMethod]
    public void ResolvePartUri_CombinesSiblingPath()
    {
        var source = new Uri("/xl/workbook.xml", UriKind.Relative);
        var target = new Uri("worksheets/sheet1.xml", UriKind.Relative);

        var resolved = ZipPackUriHelper.ResolvePartUri(source, target);

        Assert.AreEqual("/xl/worksheets/sheet1.xml", resolved.OriginalString);
    }

    [TestMethod]
    public void ResolvePartUri_HandlesParentTraversal()
    {
        var source = new Uri("/xl/worksheets/sheet1.xml", UriKind.Relative);
        var target = new Uri("../media/image1.png", UriKind.Relative);

        var resolved = ZipPackUriHelper.ResolvePartUri(source, target);

        Assert.AreEqual("/xl/media/image1.png", resolved.OriginalString);
    }

    [TestMethod]
    public void ResolvePartUri_PreservesAbsoluteTarget()
    {
        var source = new Uri("/fixed/document.fdoc", UriKind.Relative);
        var target = new Uri("/resources/font.odttf", UriKind.Relative);

        var resolved = ZipPackUriHelper.ResolvePartUri(source, target);

        Assert.AreEqual("/resources/font.odttf", resolved.OriginalString);
    }

    [TestMethod]
    public void GetRelativeUri_ComputesExpectedValue()
    {
        var source = new Uri("/xl/worksheets/sheet1.xml", UriKind.Relative);
        var target = new Uri("/xl/media/image1.png", UriKind.Relative);

        var relative = ZipPackUriHelper.GetRelativeUri(source, target);

        Assert.AreEqual("../media/image1.png", relative.OriginalString);
    }

    [TestMethod]
    public void OpenPackage_ReadsPartsAndContentTypes()
    {
        using var stream = CreateMinimalPackage();
        using var package = ZipPackage.Open(stream);

        Assert.AreEqual(2, package.GetParts().Count());

        var workbook = package.GetPart(new Uri("/xl/workbook.xml", UriKind.Relative));
        var image = package.GetPart(new Uri("/xl/media/image1.png", UriKind.Relative));

        Assert.AreEqual("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml", workbook.ContentType);
        Assert.AreEqual("image/png", image.ContentType);
    }

    [TestMethod]
    public void OpenPackage_ReadsRootRelationships()
    {
        using var stream = CreateMinimalPackage();
        using var package = ZipPackage.Open(stream);

        Assert.IsTrue(package.Relationships.TryGetById("rId1", out var found));
        var rel = found!;
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", rel.RelationshipType);
        Assert.AreEqual("xl/workbook.xml", rel.TargetUri.OriginalString);

        var resolvedPartUri = package.ResolvePartUri(rel.SourceUri, rel.TargetUri);
        var part = package.GetPart(resolvedPartUri);
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml", part.ContentType);
    }

    private static MemoryStream CreateMinimalPackage()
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
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
                + "<Default Extension=\"png\" ContentType=\"image/png\"/>"
                + "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>"
                + "</Types>");

            WriteEntry(
                zip,
                "_rels/.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
                + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>"
                + "</Relationships>");

            WriteEntry(zip, "xl/workbook.xml", "<workbook xmlns=\"urn:test\" />");
            WriteEntry(zip, "xl/media/image1.png", "fakepng");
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
