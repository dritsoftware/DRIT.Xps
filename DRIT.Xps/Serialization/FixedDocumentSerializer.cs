using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using DRIT.Xps.Model;

namespace DRIT.Xps.Serialization;

/// <summary>
/// Reads and writes FixedDocument XML (XPS and OpenXPS).
/// </summary>
internal sealed class FixedDocumentSerializer
{
    /// <summary>The pages the document names, in order, each with its link target names.</summary>
    public IReadOnlyList<(string Source, IReadOnlyList<string> LinkTargets)> ReadPageReferences(string xml)
    {
        var doc = XpsXml.Parse(xml);
        var root = doc.Root ?? throw new InvalidOperationException("FixedDocument XML has no root element.");

        return root
            .Elements()
            .Where(x => x.Name.LocalName == "PageContent" && XpsNamespaces.IsKnown(x.Name.NamespaceName))
            .Select(x => (Source: (string?)x.Attribute("Source"), Element: x))
            .Where(x => !string.IsNullOrWhiteSpace(x.Source))
            .Select(x => (x.Source!, XpsReferenceList.LinkTargetNames(x.Element)))
            .ToList();
    }

    /// <summary>A fixed document that names <paramref name="pageSources"/>; <paramref name="linkTargets"/> is parallel to it.</summary>
    public string WritePageReferences(IEnumerable<string> pageSources, IReadOnlyList<IReadOnlyList<string>> linkTargets, XpsFormat format)
    {
        var ns = (XNamespace)XpsNamespaces.For(format);
        var root = new XElement(
            ns + "FixedDocument",
            pageSources.Select((source, index) =>
            {
                var page = new XElement(ns + "PageContent", new XAttribute("Source", source));
                XpsReferenceList.SetLinkTargets(page, linkTargets[index]);
                return page;
            }));

        return XpsXmlText.Document(root);
    }
}
