using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace DRIT.Xps.Serialization;

/// <summary>
/// The one place where XPS XML parts are parsed. XML read from a package is untrusted: a document type declaration
/// is refused (it can declare entities that decide what is read), nothing external is resolved, and element nesting is
/// limited so that the recursive readers, mappers and writers cannot be driven into a stack overflow.
/// </summary>
internal static class XpsXml
{
    /// <summary>The deepest element nesting accepted. XPS pages are shallow; real files stay far below this.</summary>
    internal const int MaxDepth = 256;

    /// <summary>
    /// Parses <paramref name="xml"/>. Throws <see cref="InvalidDataException"/> when the document declares a DTD or is nested
    /// deeper than <see cref="MaxDepth"/>, and <see cref="XmlException"/> when it is not well-formed.
    /// </summary>
    internal static XDocument Parse(string xml, LoadOptions options = LoadOptions.PreserveWhitespace)
    {
        Inspect(xml);

        using var reader = XmlReader.Create(new StringReader(xml), CreateSettings(DtdProcessing.Prohibit));
        return XDocument.Load(reader, options);
    }

    // A cheap forward-only pass that stops at the first violation, so a hostile document never reaches the tree builder.
    // DtdProcessing.Ignore would skip the DOCTYPE without reporting it, so the pass uses Parse: the DocumentType node is
    // reported before any entity is expanded, nothing external is resolved (no resolver), and the pass stops right there.
    private static void Inspect(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), CreateSettings(DtdProcessing.Parse));
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.DocumentType:
                    throw new InvalidDataException("The XML part declares a document type (DTD), which is not allowed in an XPS package.");
                case XmlNodeType.Element when reader.Depth >= MaxDepth:
                    throw new InvalidDataException("The XML part is nested deeper than " + MaxDepth + " elements.");
            }
        }
    }

    /// <summary>
    /// Moves every element and attribute of <paramref name="root"/> that is in the markup family <paramref name="from"/> to the family <paramref name="to"/>
    /// (the page namespace and the namespace of <c>x:Key</c>), so that the readers and the writer work on one family and a page of the other
    /// differs only by this renaming: XPS 1.0 and OpenXPS (ECMA-388) define the same elements and attributes in two namespaces.
    /// </summary>
    internal static void Retarget(XElement root, string from, string to)
    {
        if (from == to) return;

        var fromKey = from + "/resourcedictionary-key";
        var toKey = to + "/resourcedictionary-key";
        var toNamespace = XNamespace.Get(to);
        var toKeyNamespace = XNamespace.Get(toKey);

        foreach (var element in root.DescendantsAndSelf().ToList())
        {
            if (element.Name.NamespaceName == from)
            {
                element.Name = toNamespace + element.Name.LocalName;
            }

            foreach (var attribute in element.Attributes().ToList())
            {
                if (attribute.IsNamespaceDeclaration)
                {
                    if (attribute.Value == from) attribute.Value = to;
                    else if (attribute.Value == fromKey) attribute.Value = toKey;
                }
                else if (attribute.Name.NamespaceName == fromKey)
                {
                    var value = attribute.Value;
                    var local = attribute.Name.LocalName;
                    attribute.Remove();
                    element.SetAttributeValue(toKeyNamespace + local, value);
                }
            }
        }
    }

    private static XmlReaderSettings CreateSettings(DtdProcessing dtd) => new()
    {
        DtdProcessing = dtd,
        XmlResolver = null,
    };
}

/// <summary>
/// Limits recursion depth on the current thread. Used by the recursive visual-tree walkers: input read from XML is already
/// bounded by <see cref="XpsXml.MaxDepth"/>, this protects trees that were built in code.
/// </summary>
internal static class NestingGuard
{
    [ThreadStatic]
    private static int s_depth;

    internal static Scope Enter()
    {
        if (s_depth >= XpsXml.MaxDepth)
        {
            throw new InvalidOperationException("The visual tree is nested deeper than " + XpsXml.MaxDepth + " levels.");
        }

        s_depth++;
        return default;
    }

    internal readonly struct Scope : IDisposable
    {
        public void Dispose() => s_depth--;
    }
}
