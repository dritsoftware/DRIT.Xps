using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using DRIT.Xps.Packaging.Opc;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class OpcContentTypeTests
{
    [TestMethod]
    public void ContentTypeResolution_PrefersOverrideThenFallsBackToExtension()
    {
        using var stream = CreateContentTypePackage();
        using var package = ZipPackage.Open(stream);

        var explicitPart = package.GetPart(new Uri("/Documents/1/FixedDoc.fdoc", UriKind.Relative));
        var extensionPart = package.GetPart(new Uri("/Resources/Images/photo.png", UriKind.Relative));

        Assert.AreEqual("application/vnd.ms-package.xps-fixeddocument+xml", explicitPart.ContentType);
        Assert.AreEqual("image/png", extensionPart.ContentType);
    }

    private static MemoryStream CreateContentTypePackage()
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
                + "<Default Extension=\"png\" ContentType=\"image/png\"/>"
                + "<Override PartName=\"/Documents/1/FixedDoc.fdoc\" ContentType=\"application/vnd.ms-package.xps-fixeddocument+xml\"/>"
                + "</Types>");

            WriteEntry(zip, "_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\" />");
            WriteEntry(zip, "Documents/1/FixedDoc.fdoc", "<FixedDocument xmlns=\"http://schemas.microsoft.com/xps/2005/06\" />");
            WriteEntry(zip, "Resources/Images/photo.png", "fakepng");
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