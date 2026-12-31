using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using DRIT.Xps.Model;
using DRIT.Xps.Options;
using DRIT.Xps.Packaging.Opc;

namespace DRIT.Xps.Serialization;

/// <summary>
/// Writes DRIT.Xps model objects into an XPS-compatible OPC package.
/// </summary>
/// <remarks>
/// The package is built from the model: the start part keeps the name it was read with, every part keeps the content type
/// and the relationships it was read with, the sequence and document parts keep their XML (the references are brought in line
/// with the model), and a page that was not changed is written byte for byte. Names that are not valid part names and two parts
/// with the same name make <see cref="Write"/> throw <see cref="InvalidDataException"/>.
/// </remarks>
public sealed class XpsPackageWriter
{
    private static readonly DateTimeOffset FixedEntryTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly FixedDocumentSequenceSerializer _sequenceSerializer = new();
    private readonly FixedDocumentSerializer _documentSerializer = new();
    private readonly FixedPageSerializer _pageSerializer = new();

    private sealed class Part
    {
        public Part(string name, byte[] bytes, string contentType, IReadOnlyList<XpsRelationship>? relationships)
        {
            Name = name;
            Bytes = bytes;
            ContentType = contentType;
            Relationships = relationships;
        }

        public string Name { get; }

        public byte[] Bytes { get; }

        public string ContentType { get; }

        public IReadOnlyList<XpsRelationship>? Relationships { get; }
    }

    /// <summary>Writes <paramref name="document"/> to <paramref name="output"/> as an XPS or OpenXPS package; the stream stays open.</summary>
    public void Write(XpsPackage document, Stream output, XpsWriteOptions? options = null)
    {
        if (document is null)
        {
            throw new ArgumentNullException(nameof(document));
        }

        if (output is null)
        {
            throw new ArgumentNullException(nameof(output));
        }

        options ??= new XpsWriteOptions();

        var signed = document.RootRelationships.Any(r =>
            string.Equals(r.RelationshipType, XpsRelationshipTypes.DigitalSignatureOrigin, StringComparison.OrdinalIgnoreCase));
        if (signed && options.PreventSignedPackageRewrite && !options.AllowSignedPackageRewrite)
        {
            throw new InvalidOperationException("Refusing to rewrite signed package unless AllowSignedPackageRewrite is true.");
        }

        var parts = new List<Part>();
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var sequenceName = AddKnownParts(document, options, parts, names);
        AddUnknownParts(document, options, signed, parts, names);

        var rootRelationships = BuildRootRelationships(document, options, signed, sequenceName);

        var entries = new List<KeyValuePair<string, byte[]>>();
        foreach (var part in parts)
        {
            entries.Add(new KeyValuePair<string, byte[]>(ToEntryName(part.Name), part.Bytes));
            if (part.Relationships is { Count: > 0 })
            {
                entries.Add(new KeyValuePair<string, byte[]>(RelationshipsEntryName(part.Name), EncodeRelationships(part.Relationships, part.Name)));
            }
        }

        if (options.DeterministicOutput)
        {
            entries = entries.OrderBy(x => x.Key, StringComparer.Ordinal).ToList();
        }

        // [Content_Types].xml and the root relationships come first: a reader that streams the package needs them before any part
        entries.Insert(0, new KeyValuePair<string, byte[]>("_rels/.rels", EncodeRelationships(rootRelationships, "/")));
        entries.Insert(0, new KeyValuePair<string, byte[]>("[Content_Types].xml", XpsXmlText.EncodeUtf8(BuildContentTypes(parts))));

        using var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var entry in entries)
        {
            EnsureSafeZipPath(entry.Key);
            var archiveEntry = archive.CreateEntry(entry.Key, options.CompressionLevel);
            if (options.DeterministicOutput)
            {
                archiveEntry.LastWriteTime = FixedEntryTime;
            }

            using var stream = archiveEntry.Open();
            stream.Write(entry.Value, 0, entry.Value.Length);
        }
    }

    // ── Parts the model knows: the sequence, the documents, the pages ──────────────────────────────────────────────────

    private string AddKnownParts(XpsPackage document, XpsWriteOptions options, List<Part> parts, Dictionary<string, string> names)
    {
        var format = document.Format;
        var sequenceName = ChooseName(document.SequencePartUri, XpsPartPaths.FixedDocumentSequence, "the fixed document sequence");
        Reserve(names, sequenceName, "the fixed document sequence");

        var documentNames = new List<string>();
        for (var docIndex = 0; docIndex < document.Documents.Count; docIndex++)
        {
            var fixedDocument = document.Documents[docIndex];
            var documentName = ChooseName(fixedDocument.PartUri, XpsPartPaths.FixedDocument(docIndex + 1), "fixed document " + (docIndex + 1));
            Reserve(names, documentName, "fixed document " + (docIndex + 1));

            var pageNames = new List<string>();
            for (var pageIndex = 0; pageIndex < fixedDocument.Pages.Count; pageIndex++)
            {
                var page = fixedDocument.Pages[pageIndex];
                var description = "page " + (pageIndex + 1) + " of fixed document " + (docIndex + 1);
                var pageName = ChooseName(page.PartUri, XpsPartPaths.FixedPage(docIndex + 1, pageIndex + 1), description);
                Reserve(names, pageName, description);

                parts.Add(new Part(pageName, _pageSerializer.WriteBytes(page, format), XpsContentTypes.FixedPage, CarryRelationships(page.Relationships, options)));
                pageNames.Add(pageName);
            }

            CheckLinkTargets(fixedDocument, docIndex + 1);
            var linkTargets = fixedDocument.Pages.Select(page => (IReadOnlyList<string>)page.LinkTargets.ToList()).ToList();
            var documentBytes = ReferencePart(
                fixedDocument.SourceXml, fixedDocument.SourceBytes, fixedDocument.SourceUri, "PageContent", documentName, pageNames,
                sources => _documentSerializer.WritePageReferences(sources, linkTargets, format),
                xml => XpsReferenceList.ReconcileLinkTargets(xml, linkTargets));
            parts.Add(new Part(documentName, documentBytes, XpsContentTypes.FixedDocument, CarryRelationships(fixedDocument.Relationships, options)));
            documentNames.Add(documentName);
        }

        var sequenceBytes = ReferencePart(
            document.SequenceSourceXml, document.SequenceSourceBytes, document.SequenceSourceUri, "DocumentReference", sequenceName, documentNames,
            sources => _sequenceSerializer.WriteDocumentReferences(sources, format));
        parts.Add(new Part(sequenceName, sequenceBytes, XpsContentTypes.FixedDocumentSequence, CarryRelationships(document.SequenceRelationships, options)));
        return sequenceName;
    }

    private static IReadOnlyList<XpsRelationship>? CarryRelationships(IList<XpsRelationship> relationships, XpsWriteOptions options) =>
        options.PreserveUnknownParts ? relationships.ToList() : null;

    // The XML of a sequence or document part: the one that was read with its references brought in line with the model, or a new one.
    private static byte[] ReferencePart(
        string? sourceXml, byte[]? sourceBytes, string? sourceOwner, string elementName, string ownerName, IReadOnlyList<string> targets,
        Func<IEnumerable<string>, string> generate, Func<string, string?>? amend = null)
    {
        if (sourceXml is not null && sourceBytes is not null && sourceOwner is not null)
        {
            var edited = XpsReferenceList.Reconcile(sourceXml, elementName, sourceOwner, ownerName, targets);
            edited = amend?.Invoke(edited ?? sourceXml) ?? edited;
            return edited is null ? sourceBytes : XpsXmlText.EncodeUtf8(edited);
        }

        return XpsXmlText.EncodeUtf8(generate(targets.Select(target => MakeRelative(ownerName, target)).ToList()));
    }

    // A link target name is an ID of the fixed document: it follows the name rule and is used once. What the package that was read
    // already had, right or wrong, is written back.
    private void CheckLinkTargets(XpsFixedDocument fixedDocument, int documentNumber)
    {
        if (fixedDocument.Pages.All(page => page.LinkTargets.Count == 0))
        {
            return;
        }

        var asRead = new Dictionary<string, int>(StringComparer.Ordinal);
        if (fixedDocument.SourceXml is not null)
        {
            foreach (var name in _documentSerializer.ReadPageReferences(fixedDocument.SourceXml).SelectMany(page => page.LinkTargets))
            {
                asRead[name] = asRead.TryGetValue(name, out var count) ? count + 1 : 1;
            }
        }

        var written = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var pageIndex = 0; pageIndex < fixedDocument.Pages.Count; pageIndex++)
        {
            foreach (var name in fixedDocument.Pages[pageIndex].LinkTargets)
            {
                var where = " of page " + (pageIndex + 1) + " of fixed document " + documentNumber;
                if (string.IsNullOrEmpty(name))
                {
                    throw new InvalidDataException("A link target name" + where + " is empty.");
                }

                asRead.TryGetValue(name, out var before);
                if (before == 0 && !XpsElementName.IsValid(name))
                {
                    throw new InvalidDataException("The link target name '" + name + "'" + where
                        + " is not a valid XPS name: it must start with a letter or '_' and go on with letters, digits, combining marks and '_'.");
                }

                written[name] = written.TryGetValue(name, out var count) ? count + 1 : 1;
                if (written[name] > Math.Max(1, before))
                {
                    throw new InvalidDataException("The link target name '" + name + "'" + where + " is already used in that fixed document.");
                }
            }
        }
    }

    private static string ChooseName(string? requested, string canonical, string description)
    {
        var name = NormalizeName(string.IsNullOrWhiteSpace(requested) ? canonical : requested!);
        var problem = OpcPartName.Validate(name);
        if (problem is not null)
        {
            throw new InvalidDataException("The part name '" + name + "' of " + description + " is not a valid part name: " + problem + ".");
        }

        return name;
    }

    private static void Reserve(Dictionary<string, string> names, string name, string description)
    {
        if (names.TryGetValue(name, out var existing))
        {
            throw new InvalidDataException("The part name '" + name + "' is used by " + existing + " and by " + description + "; part names are compared without regard to case.");
        }

        names[name] = description;
    }

    // ── Parts the model carries without understanding them ─────────────────────────────────────────────────────────────

    private static void AddUnknownParts(XpsPackage document, XpsWriteOptions options, bool signed, List<Part> parts, Dictionary<string, string> names)
    {
        if (!options.PreserveUnknownParts)
        {
            return;
        }

        var dropped = signed ? SignatureParts(document) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var unknown in document.UnknownParts)
        {
            var name = NormalizeName(unknown.Key);
            if (dropped.Contains(name))
            {
                continue;
            }

            if (name.Equals("/[Content_Types].xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)
                && name.IndexOf("/_rels/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                throw new InvalidDataException("The part '" + name + "' is reserved for the package (content types or relationships) and cannot be an ordinary part.");
            }

            EnsureSafeZipPath(name.TrimStart('/'));
            Reserve(names, name, "the unknown part '" + name + "'");

            var contentType = document.PartContentTypes.TryGetValue(unknown.Key, out var declared) && !string.IsNullOrWhiteSpace(declared)
                ? declared
                : GuessContentType(name);
            document.PartRelationships.TryGetValue(unknown.Key, out var relationships);
            parts.Add(new Part(name, unknown.Value, contentType, relationships?.ToList()));
        }
    }

    // A digital signature signs the bytes of the parts; the package is being rewritten, so the signature would no longer verify.
    // The signature origin, the signature parts and the certificates reachable from the origin are not carried.
    private static HashSet<string> SignatureParts(XpsPackage document)
    {
        var dropped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Queue<string>();
        foreach (var relationship in document.RootRelationships)
        {
            if (string.Equals(relationship.RelationshipType, XpsRelationshipTypes.DigitalSignatureOrigin, StringComparison.OrdinalIgnoreCase)
                && relationship.TargetMode == XpsTargetMode.Internal)
            {
                pending.Enqueue(Resolve("/", relationship.TargetUri));
            }
        }

        while (pending.Count > 0)
        {
            var part = pending.Dequeue();
            if (!dropped.Add(part))
            {
                continue;
            }

            var key = document.PartRelationships.Keys.FirstOrDefault(k => NormalizeName(k).Equals(part, StringComparison.OrdinalIgnoreCase));
            if (key is null)
            {
                continue;
            }

            foreach (var relationship in document.PartRelationships[key])
            {
                if (relationship.TargetMode == XpsTargetMode.Internal)
                {
                    pending.Enqueue(Resolve(part, relationship.TargetUri));
                }
            }
        }

        return dropped;
    }

    // ── Package-level XML ────────────────────────────────────────────────────────────────────────────────────────────

    private static List<XpsRelationship> BuildRootRelationships(XpsPackage document, XpsWriteOptions options, bool signed, string sequenceName)
    {
        var relationships = new List<XpsRelationship>();
        var startKept = false;
        if (options.PreserveUnknownParts)
        {
            foreach (var relationship in document.RootRelationships)
            {
                if (signed && string.Equals(relationship.RelationshipType, XpsRelationshipTypes.DigitalSignatureOrigin, StringComparison.OrdinalIgnoreCase))
                {
                    continue; // not carried: see SignatureParts
                }

                if (XpsNamespaces.IsStartRelationship(relationship.RelationshipType))
                {
                    // exactly one start relationship, and it names the part that is written as the start part
                    if (startKept
                        || relationship.TargetMode != XpsTargetMode.Internal
                        || !Resolve("/", relationship.TargetUri).Equals(sequenceName, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    startKept = true;
                }

                relationships.Add(relationship);
            }
        }

        if (!startKept)
        {
            var id = "rId1";
            for (var n = 2; relationships.Any(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase)); n++)
            {
                id = "rId" + n;
            }

            relationships.Add(new XpsRelationship
            {
                Id = id,
                RelationshipType = XpsNamespaces.StartRelationshipType(document.Format),
                SourceUri = "\\",
                TargetUri = sequenceName.TrimStart('/'),
                TargetMode = XpsTargetMode.Internal,
            });
        }

        return relationships;
    }

    private static byte[] EncodeRelationships(IEnumerable<XpsRelationship> relationships, string ownerName)
    {
        var ns = (XNamespace)"http://schemas.openxmlformats.org/package/2006/relationships";
        var root = new XElement(ns + "Relationships");

        foreach (var relationship in relationships
                     .GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
                     .Select(x => x.First())
                     .OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            var element = new XElement(
                ns + "Relationship",
                new XAttribute("Id", relationship.Id),
                new XAttribute("Type", relationship.RelationshipType),
                new XAttribute("Target", RebaseTarget(relationship, ownerName)));

            if (relationship.TargetMode == XpsTargetMode.External)
            {
                element.Add(new XAttribute("TargetMode", "External"));
            }

            root.Add(element);
        }

        return XpsXmlText.EncodeUtf8(XpsXmlText.Document(root));
    }

    // A relative target is relative to the part that owns the relationship. When that part is written under another name than
    // the one it was read with, the target is made relative to the new place.
    private static string RebaseTarget(XpsRelationship relationship, string ownerName)
    {
        var source = relationship.SourceUri;
        if (relationship.TargetMode != XpsTargetMode.Internal
            || string.IsNullOrWhiteSpace(source)
            || source == "\\"
            || source == "/"
            || relationship.TargetUri.StartsWith("/", StringComparison.Ordinal))
        {
            return relationship.TargetUri;
        }

        var sourceName = NormalizeName(source);
        if (sourceName.Equals(ownerName, StringComparison.OrdinalIgnoreCase))
        {
            return relationship.TargetUri;
        }

        var resolved = Resolve(sourceName, relationship.TargetUri);
        return MakeRelative(ownerName, resolved);
    }

    // [Content_Types].xml: a Default for every extension (the content type most of its parts have) and an Override for each part
    // whose type differs, so the declarations stay what the source package declared.
    private static string BuildContentTypes(IReadOnlyList<Part> parts)
    {
        var ns = (XNamespace)"http://schemas.openxmlformats.org/package/2006/content-types";
        var defaults = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["rels"] = XpsContentTypes.Relationships,
        };

        var overrides = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in parts.GroupBy(p => ExtensionOf(p.Name)).Where(g => g.Key.Length > 0))
        {
            var chosen = group
                .GroupBy(p => p.ContentType, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.Ordinal)
                .First().Key;
            defaults[group.Key] = chosen;
        }

        foreach (var part in parts)
        {
            var extension = ExtensionOf(part.Name);
            if (extension.Length == 0 || !string.Equals(defaults[extension], part.ContentType, StringComparison.OrdinalIgnoreCase))
            {
                overrides[part.Name] = part.ContentType;
            }
        }

        var root = new XElement(ns + "Types");
        foreach (var pair in defaults)
        {
            root.Add(new XElement(ns + "Default", new XAttribute("Extension", pair.Key), new XAttribute("ContentType", pair.Value)));
        }

        foreach (var pair in overrides)
        {
            root.Add(new XElement(ns + "Override", new XAttribute("PartName", pair.Key), new XAttribute("ContentType", pair.Value)));
        }

        return XpsXmlText.Document(root);
    }

    private static string ExtensionOf(string partName)
    {
        var file = partName.Substring(partName.LastIndexOf('/') + 1);
        var dot = file.LastIndexOf('.');
        return dot < 0 ? string.Empty : file.Substring(dot + 1).ToLowerInvariant();
    }

    // Only for parts the package did not declare a type for (a part added in code): the types XPS uses for what it carries.
    private static string GuessContentType(string partName)
    {
        switch (ExtensionOf(partName))
        {
            case "png": return "image/png";
            case "jpg":
            case "jpeg":
            case "jpe": return "image/jpeg";
            case "gif": return "image/gif";
            case "bmp": return "image/bmp";
            case "tif":
            case "tiff": return "image/tiff";
            case "wdp": return "image/vnd.ms-photo";
            case "odttf": return "application/vnd.ms-package.obfuscated-opentype";
            case "ttf": return "application/x-font-ttf";
            case "otf": return "application/vnd.ms-opentype";
            case "icc":
            case "icm": return "application/vnd.ms-color.iccprofile";
            case "struct": return "application/vnd.ms-package.xps-documentstructure+xml";
            case "frag": return "application/vnd.ms-package.xps-storyfragments+xml";
            case "dict": return "application/vnd.ms-package.xps-resourcedictionary+xml";
            case "psmdcp": return XpsContentTypes.CoreProperties;
            case "xml": return "application/xml";
            default: return "application/octet-stream";
        }
    }

    // ── Names ────────────────────────────────────────────────────────────────────────────────────────────────────────

    private static string NormalizeName(string path)
    {
        var normalized = path.Replace('\\', '/');
        return normalized.StartsWith("/", StringComparison.Ordinal) ? normalized : "/" + normalized;
    }

    private static string ToEntryName(string partName) => partName.Substring(1);

    private static string RelationshipsEntryName(string partName)
    {
        var slash = partName.LastIndexOf('/');
        return partName.Substring(1, slash) + "_rels/" + partName.Substring(slash + 1) + ".rels";
    }

    private static string Resolve(string owner, string target) =>
        NormalizeName(ZipPackUriHelper.ResolvePartUri(new Uri(owner == "/" ? "\\" : owner, UriKind.Relative), new Uri(target, UriKind.RelativeOrAbsolute)).OriginalString);

    private static string MakeRelative(string sourcePartPath, string targetPartPath)
    {
        var relative = ZipPackUriHelper.GetRelativeUri(
            new Uri(NormalizeName(sourcePartPath), UriKind.Relative),
            new Uri(NormalizeName(targetPartPath), UriKind.Relative));
        return relative.OriginalString;
    }

    private static void EnsureSafeZipPath(string path)
    {
        var normalized = path.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal) ||
            normalized.IndexOf("../", StringComparison.Ordinal) >= 0 ||
            normalized.IndexOf("://", StringComparison.Ordinal) >= 0)
        {
            throw new InvalidDataException("Unsafe zip entry path detected: " + path);
        }
    }
}
