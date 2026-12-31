using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using DRIT.Xps.Packaging.Opc;

namespace DRIT.Xps.Serialization;

/// <summary>
/// Keeps the XML of a sequence or document part and brings its list of references (<c>DocumentReference</c>,
/// <c>PageContent</c>) in line with the model, instead of generating the part again from the <c>Source</c> attributes: what the
/// references carry (<c>PageContent</c> size, link targets, print ticket references) and everything else in the part stays.
/// </summary>
internal static class XpsReferenceList
{
    /// <summary>
    /// Returns the part XML with its <paramref name="elementName"/> references replaced by <paramref name="desired"/> (absolute part
    /// names, in order), or <c>null</c> when the references already are exactly those and the part has not moved. A reference to a
    /// part that stays is kept as it was written; one to a new part is created; one to a removed part is dropped.
    /// </summary>
    internal static string? Reconcile(string sourceXml, string elementName, string sourceOwner, string newOwner, IReadOnlyList<string> desired)
    {
        var document = XpsXml.Parse(sourceXml);
        var root = document.Root;
        if (root is null)
        {
            return null;
        }

        var references = root.Elements().Where(e => e.Name.LocalName == elementName && XpsNamespaces.IsKnown(e.Name.NamespaceName)).ToList();
        var moved = !SamePart(sourceOwner, newOwner);

        var existing = new Dictionary<string, Queue<XElement>>(StringComparer.OrdinalIgnoreCase);
        var currentTargets = new List<string>();
        foreach (var reference in references)
        {
            var key = Resolve(sourceOwner, (string?)reference.Attribute("Source") ?? string.Empty);
            currentTargets.Add(key);
            if (!existing.TryGetValue(key, out var queue))
            {
                existing[key] = queue = new Queue<XElement>();
            }

            queue.Enqueue(reference);
        }

        if (!moved && currentTargets.SequenceEqual(desired.Select(Normalize), StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        // where the rebuilt references go: after the node that stood in front of the first original reference (taken before any
        // reference is detached)
        var anchor = references.Count > 0 ? references[0].PreviousNode : root.LastNode;
        var ns = references.Count > 0 ? references[0].Name.Namespace : root.Name.Namespace;
        var rebuilt = new List<XElement>();
        foreach (var target in desired.Select(Normalize))
        {
            if (existing.TryGetValue(target, out var queue) && queue.Count > 0)
            {
                var kept = queue.Dequeue();
                kept.Remove();
                if (moved)
                {
                    kept.SetAttributeValue("Source", ZipPackUriHelper.GetRelativeUri(new Uri(newOwner, UriKind.Relative), new Uri(target, UriKind.Relative)).OriginalString);
                }

                rebuilt.Add(kept);
                continue;
            }

            rebuilt.Add(new XElement(ns + elementName, new XAttribute("Source",
                ZipPackUriHelper.GetRelativeUri(new Uri(newOwner, UriKind.Relative), new Uri(target, UriKind.Relative)).OriginalString)));
        }

        foreach (var reference in references)
        {
            if (reference.Parent is not null)
            {
                reference.Remove(); // the ones that were kept are already out of the tree
            }
        }

        // the rebuilt references take the place of the first original one (after the node that stood in front of it)
        if (anchor is null)
        {
            root.AddFirst(rebuilt);
        }
        else if (references.Count > 0)
        {
            anchor.AddAfterSelf(rebuilt);
        }
        else
        {
            root.Add(rebuilt);
        }

        return XpsXmlText.Document(document);
    }

    /// <summary>
    /// Returns the fixed document XML with the link targets of its <c>PageContent</c> elements, in order, replaced by
    /// <paramref name="desired"/>, or <c>null</c> when every page already lists those names.
    /// </summary>
    internal static string? ReconcileLinkTargets(string documentXml, IReadOnlyList<IReadOnlyList<string>> desired)
    {
        var document = XpsXml.Parse(documentXml);
        var pages = document.Root?.Elements().Where(e => e.Name.LocalName == "PageContent" && XpsNamespaces.IsKnown(e.Name.NamespaceName)).ToList();
        if (pages is null)
        {
            return null;
        }

        var changed = false;
        for (var i = 0; i < pages.Count && i < desired.Count; i++)
        {
            if (!LinkTargetNames(pages[i]).SequenceEqual(desired[i], StringComparer.Ordinal))
            {
                SetLinkTargets(pages[i], desired[i]);
                changed = true;
            }
        }

        return changed ? XpsXmlText.Document(document) : null;
    }

    /// <summary>The names in <c>PageContent.LinkTargets</c> of a <c>PageContent</c> element.</summary>
    internal static IReadOnlyList<string> LinkTargetNames(XElement pageContent)
    {
        var ns = pageContent.Name.Namespace;
        return pageContent.Elements(ns + "PageContent.LinkTargets")
            .Elements(ns + "LinkTarget")
            .Select(e => (string?)e.Attribute("Name"))
            .Where(name => !string.IsNullOrEmpty(name))
            .Cast<string>()
            .ToList();
    }

    /// <summary>Makes <c>PageContent.LinkTargets</c> list <paramref name="names"/>; an element for a name that stays is kept as it was.</summary>
    internal static void SetLinkTargets(XElement pageContent, IReadOnlyList<string> names)
    {
        var ns = pageContent.Name.Namespace;
        var holder = pageContent.Element(ns + "PageContent.LinkTargets");
        if (names.Count == 0)
        {
            holder?.Remove();
            return;
        }

        var existing = holder?.Elements(ns + "LinkTarget").ToList() ?? new List<XElement>();
        var targets = names
            .Select(name => existing.FirstOrDefault(e => (string?)e.Attribute("Name") == name) ?? new XElement(ns + "LinkTarget", new XAttribute("Name", name)))
            .ToList();

        if (holder is null)
        {
            holder = new XElement(ns + "PageContent.LinkTargets");
            pageContent.Add(holder);
        }

        holder.ReplaceNodes(targets);
    }

    private static string Resolve(string owner, string source) =>
        Normalize(ZipPackUriHelper.ResolvePartUri(new Uri(owner, UriKind.Relative), new Uri(source, UriKind.RelativeOrAbsolute)).OriginalString);

    private static string Normalize(string partName)
    {
        var name = partName.Replace('\\', '/');
        return name.StartsWith("/", StringComparison.Ordinal) ? name : "/" + name;
    }

    private static bool SamePart(string left, string right) => string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);
}
