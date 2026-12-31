using System.IO;
using System.Text;
using System.Xml;

namespace DRIT.Xps.Packaging.Opc;

internal static class XmlHelper
{
    public static void LoadXmlSafe(XmlDocument document, string xml, Encoding? encoding = null)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        };

        var actualEncoding = encoding ?? Encoding.UTF8;
        using var stream = new MemoryStream(actualEncoding.GetBytes(xml));
        using var reader = XmlReader.Create(stream, settings);
        document.Load(reader);
    }
}
