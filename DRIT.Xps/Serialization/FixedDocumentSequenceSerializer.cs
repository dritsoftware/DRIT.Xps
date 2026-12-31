using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using DRIT.Xps.Model;

namespace DRIT.Xps.Serialization;

/// <summary>
/// Reads and writes FixedDocumentSequence XML (XPS and OpenXPS).
/// </summary>
internal sealed class FixedDocumentSequenceSerializer
{
    public IReadOnlyList<string> ReadDocumentReferences(string xml) => Read(xml).Sources;

    internal (IReadOnlyList<string> Sources, XpsFormat Format) Read(string xml)
    {
        var doc = XpsXml.Parse(xml);
        var root = doc.Root ?? throw new InvalidDataException("FixedDocumentSequence XML has no root element.");
        if (root.Name.LocalName != "FixedDocumentSequence" || !XpsNamespaces.IsKnown(root.Name.NamespaceName))
        {
            throw new InvalidDataException("The start part is not a fixed document sequence: its root element is <" + root.Name.LocalName
                + "> in the namespace '" + root.Name.NamespaceName + "' (XPS and OpenXPS are supported).");
        }

        var sources = root
            .Elements()
            .Where(x => x.Name.LocalName == "DocumentReference" && x.Name.NamespaceName == root.Name.NamespaceName)
            .Select(x => (string?)x.Attribute("Source"))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Cast<string>()
            .ToList();

        return (sources, XpsNamespaces.FormatOf(root.Name.NamespaceName));
    }

    public string WriteDocumentReferences(IEnumerable<string> documentSources) => WriteDocumentReferences(documentSources, XpsFormat.Xps);

    public string WriteDocumentReferences(IEnumerable<string> documentSources, XpsFormat format)
    {
        var ns = (XNamespace)XpsNamespaces.For(format);
        var root = new XElement(
            ns + "FixedDocumentSequence",
            documentSources.Select(source => new XElement(
                ns + "DocumentReference",
                new XAttribute("Source", source))));

        return XpsXmlText.Document(root);
    }
}
