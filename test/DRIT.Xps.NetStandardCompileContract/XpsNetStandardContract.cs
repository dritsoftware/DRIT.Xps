using System.IO;
using DRIT.Xps.Model;
using DRIT.Xps.Serialization;

namespace DRIT.Xps.NetStandardCompileContract;

internal static class XpsNetStandardContract
{
    internal static XpsPackage WriteThenRead()
    {
        var document = new XpsPackage();
        var fixedDocument = new XpsFixedDocument();
        fixedDocument.Pages.Add(new XpsFixedPage
        {
            Width = 96,
            Height = 96,
            RawXml = "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"96\" Height=\"96\" />",
        });
        document.Documents.Add(fixedDocument);

        using var stream = new MemoryStream();
        new XpsPackageWriter().Write(document, stream);
        stream.Position = 0;
        return new XpsPackageReader().Read(stream);
    }
}
