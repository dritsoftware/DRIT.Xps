using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using DRIT.Xps.Model;
using DRIT.Xps.Options;
using DRIT.Xps.Packaging.Opc;
using DRIT.Xps.Validation;

namespace DRIT.Xps.Serialization;

/// <summary>
/// Reads an XPS or OpenXPS package into the DRIT.Xps model using OPC primitives.
/// </summary>
/// <remarks>
/// A package that cannot be read at all (no start part, a start part that is not a fixed document sequence, a damaged archive,
/// a DTD, hostile nesting or size) makes <see cref="Read(Stream, XpsReadOptions?)"/> throw
/// <see cref="InvalidDataException"/>. Problems that leave the rest readable (a page or document part that is missing, a page that
/// is not well-formed, a dangling relationship) are collected in <see cref="XpsPackage.Issues"/>, or throw when
/// <see cref="XpsReadOptions.ThrowOnInvalidStructure"/> is set.
/// </remarks>
public sealed class XpsPackageReader
{
    private readonly FixedDocumentSequenceSerializer _sequenceSerializer = new();
    private readonly FixedDocumentSerializer _documentSerializer = new();
    private readonly FixedPageSerializer _pageSerializer = new();

    /// <summary>
    /// Reads the XPS file at <paramref name="path"/>. The file is opened for reading only and closed again.
    /// </summary>
    public XpsPackage Read(string path) => Read(path, new XpsReadOptions());

    /// <summary>
    /// Reads the XPS file at <paramref name="path"/> with <paramref name="options"/>; the file is opened for reading only and closed again.
    /// </summary>
    public XpsPackage Read(string path, XpsReadOptions options)
    {
        if (path is null)
        {
            throw new ArgumentNullException(nameof(path));
        }

        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Read(file, options);
    }

    /// <summary>
    /// Reads an XPS package from <paramref name="stream"/>. The stream stays open: the caller owns it. A stream that cannot
    /// seek is copied into memory first (limited to <see cref="XpsReadOptions.MaxUncompressedPackageBytes"/>).
    /// </summary>
    public XpsPackage Read(Stream stream) => Read(stream, new XpsReadOptions());

    /// <summary>
    /// Reads an XPS package from <paramref name="stream"/> with <paramref name="options"/>; the stream stays open.
    /// </summary>
    public XpsPackage Read(Stream stream, XpsReadOptions options)
    {
        if (stream is null)
        {
            throw new ArgumentNullException(nameof(stream));
        }

        options ??= new XpsReadOptions();
        if (stream.CanSeek)
        {
            return ReadPackage(stream, options);
        }

        using var buffered = BufferNonSeekable(stream, options);
        return ReadPackage(buffered, options);
    }

    private XpsPackage ReadPackage(Stream stream, XpsReadOptions options)
    {
        var model = new XpsPackage();

        ApplySecurityGuards(stream, options);

        var limits = new ZipPackageReadLimits(options.MaxPartCount, options.MaxPartBytes, options.MaxUncompressedPackageBytes);
        using var package = new ZipPackage(stream, limits, leaveOpen: true);

        foreach (var problem in package.ReadProblems)
        {
            Report(model, options, ValidationSeverity.Warning, "XPS_RELATIONSHIP_DUPLICATE", "/_rels/.rels", problem);
        }

        CopyRelationships(package, model.RootRelationships);

        // the start part: the sequence of fixed documents
        var sequencePartUri = ResolveFixedDocumentSequencePartUri(package, model, options);
        var sequenceKey = NormalizePartKey(sequencePartUri.OriginalString);
        var sequencePart = package.GetPart(sequencePartUri);
        var sequenceBytes = ReadPartBytes(sequencePart);
        var sequenceXml = XpsXmlText.Decode(sequenceBytes);

        (IReadOnlyList<string> Sources, XpsFormat Format) sequence;
        try
        {
            sequence = _sequenceSerializer.Read(sequenceXml);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException("The fixed document sequence '" + sequenceKey + "' is not well-formed XML: " + ex.Message, ex);
        }

        model.Format = sequence.Format;
        model.SequencePartUri = sequenceKey;
        model.SequenceSourceUri = sequenceKey;
        model.SequenceSourceXml = sequenceXml;
        model.SequenceSourceBytes = sequenceBytes;
        CopyPartRelationships(sequencePart, sequenceKey, model.SequenceRelationships, model, options);

        var knownParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sequenceKey };

        foreach (var documentSource in sequence.Sources)
        {
            var documentUri = package.ResolvePartUri(sequencePartUri, new Uri(documentSource, UriKind.RelativeOrAbsolute));
            EnsureSafePartUri(documentUri);
            var documentKey = NormalizePartKey(documentUri.OriginalString);
            if (!package.PartExists(documentUri))
            {
                Report(model, options, ValidationSeverity.Error, "XPS_PART_MISSING", sequenceKey,
                    "The fixed document '" + documentKey + "' named by the document sequence is not in the package; it was skipped.");
                continue;
            }

            var fixedDocumentPart = package.GetPart(documentUri);
            var documentBytes = ReadPartBytes(fixedDocumentPart);
            var documentXml = XpsXmlText.Decode(documentBytes);

            IReadOnlyList<(string Source, IReadOnlyList<string> LinkTargets)> pageReferences;
            try
            {
                pageReferences = _documentSerializer.ReadPageReferences(documentXml);
            }
            catch (XmlException ex)
            {
                Report(model, options, ValidationSeverity.Error, "XPS_DOCUMENT_XML", documentKey,
                    "The fixed document is not well-formed XML (" + ex.Message + "); it was skipped.");
                continue;
            }

            knownParts.Add(documentKey);
            var fixedDocument = new XpsFixedDocument
            {
                DocumentIndex = model.Documents.Count + 1,
                PartUri = documentKey,
                SourceUri = documentKey,
                SourceXml = documentXml,
                SourceBytes = documentBytes,
            };
            CopyPartRelationships(fixedDocumentPart, documentKey, fixedDocument.Relationships, model, options);

            foreach (var (pageSource, linkTargets) in pageReferences)
            {
                var pageUri = package.ResolvePartUri(documentUri, new Uri(pageSource, UriKind.RelativeOrAbsolute));
                EnsureSafePartUri(pageUri);
                var pageKey = NormalizePartKey(pageUri.OriginalString);
                if (!package.PartExists(pageUri))
                {
                    Report(model, options, ValidationSeverity.Error, "XPS_PART_MISSING", documentKey,
                        "The page '" + pageKey + "' named by the fixed document is not in the package; it was skipped.");
                    continue;
                }

                var pagePart = package.GetPart(pageUri);
                var pageBytes = ReadPartBytes(pagePart);
                var pageXml = XpsXmlText.Decode(pageBytes);

                var pageDiagnostics = new List<string>();
                var page = _pageSerializer.Read(pageXml, pageDiagnostics);
                foreach (var diagnostic in pageDiagnostics)
                {
                    var severity = diagnostic.StartsWith("FixedPage XML parse failure", StringComparison.Ordinal)
                        || diagnostic.StartsWith("FixedPage root element", StringComparison.Ordinal)
                        ? ValidationSeverity.Error
                        : ValidationSeverity.Warning;
                    Report(model, options, severity, "XPS_PAGE", pageKey, diagnostic);
                }

                page.PageIndex = fixedDocument.Pages.Count + 1;
                page.PartUri = pageKey;
                page.SourceBytes = pageBytes;
                page.SourceXml = pageXml;
                page.SourceWidth = page.Width;
                page.SourceHeight = page.Height;
                page.SourceLanguage = page.Language;
                CopyPartRelationships(pagePart, pageKey, page.Relationships, model, options);
                foreach (var linkTarget in linkTargets)
                {
                    page.LinkTargets.Add(linkTarget);
                }

                knownParts.Add(pageKey);
                fixedDocument.Pages.Add(page);
            }

            model.Documents.Add(fixedDocument);
        }

        if (options.PreserveUnknownParts)
        {
            PreserveUnknownParts(model, package, knownParts, options);
        }

        if (options.ValidateRelationships)
        {
            ValidateRelationshipTargets(model, package, options);
        }

        return model;
    }

    private static void PreserveUnknownParts(XpsPackage model, ZipPackage package, HashSet<string> knownParts, XpsReadOptions options)
    {
        foreach (var part in package.GetParts())
        {
            var partKey = NormalizePartKey(part.Uri.OriginalString);
            if (knownParts.Contains(partKey))
            {
                continue;
            }

            model.UnknownParts[partKey] = ReadPartBytes(part);
            if (!string.IsNullOrEmpty(part.ContentType))
            {
                model.PartContentTypes[partKey] = part.ContentType;
            }

            var relationships = new List<XpsRelationship>();
            CopyPartRelationships(part, partKey, relationships, model, options);
            if (relationships.Count > 0)
            {
                model.PartRelationships[partKey] = relationships;
            }
        }
    }

    private static void CopyRelationships(ZipPackageRelationshipBase source, ICollection<XpsRelationship> target)
    {
        foreach (var relationship in source.Relationships)
        {
            target.Add(new XpsRelationship
            {
                Id = relationship.Id,
                RelationshipType = relationship.RelationshipType,
                SourceUri = relationship.SourceUri.OriginalString,
                TargetUri = relationship.TargetUri.OriginalString,
                TargetMode = relationship.TargetMode,
            });
        }
    }

    private static void CopyPartRelationships(
        ZipPackagePart part, string partKey, ICollection<XpsRelationship> target, XpsPackage model, XpsReadOptions options)
    {
        foreach (var problem in part.ReadProblems)
        {
            Report(model, options, ValidationSeverity.Warning, "XPS_RELATIONSHIP_DUPLICATE", partKey, problem);
        }

        CopyRelationships(part, target);

        var nameProblem = OpcPartName.Validate(partKey);
        if (nameProblem is not null)
        {
            Report(model, options, ValidationSeverity.Warning, "XPS_PART_NAME_INVALID", partKey, "'" + partKey + "' is not a valid part name: " + nameProblem + ".");
        }
    }

    private static Uri ResolveFixedDocumentSequencePartUri(ZipPackage package, XpsPackage model, XpsReadOptions options)
    {
        var fixedRepRel = package
            .Relationships
            .FirstOrDefault(r => r.TargetMode == XpsTargetMode.Internal && XpsNamespaces.IsStartRelationship(r.RelationshipType));

        if (fixedRepRel is not null)
        {
            var uri = package.ResolvePartUri(fixedRepRel.SourceUri, fixedRepRel.TargetUri);
            EnsureSafePartUri(uri);
            if (!package.PartExists(uri))
            {
                throw new InvalidDataException("The start relationship '" + fixedRepRel.Id + "' points to '" + NormalizePartKey(uri.OriginalString)
                    + "', which is not in the package.");
            }

            return uri;
        }

        var canonical = new Uri(XpsPartPaths.FixedDocumentSequence, UriKind.Relative);
        if (!package.PartExists(canonical))
        {
            throw new InvalidDataException("The package has no start part: there is no fixed-representation relationship and no "
                + XpsPartPaths.FixedDocumentSequence + ".");
        }

        Report(model, options, ValidationSeverity.Warning, "XPS_START_RELATIONSHIP_MISSING", null,
            "FixedRepresentation root relationship was missing; fell back to canonical FixedDocSeq path.");
        return canonical;
    }

    private static void ValidateRelationshipTargets(XpsPackage model, ZipPackage package, XpsReadOptions options)
    {
        void Check(string owner, IEnumerable<XpsRelationship> relationships)
        {
            foreach (var relationship in relationships)
            {
                if (relationship.TargetMode == XpsTargetMode.External)
                {
                    continue;
                }

                var target = new Uri(relationship.TargetUri, UriKind.RelativeOrAbsolute);
                if (target.IsAbsoluteUri)
                {
                    continue; // names something outside the package
                }

                var resolved = package.ResolvePartUri(new Uri(owner == "/" ? "\\" : owner, UriKind.Relative), target);
                if (!package.PartExists(resolved))
                {
                    Report(model, options, ValidationSeverity.Error, "XPS_RELATIONSHIP_TARGET_MISSING", owner == "/" ? null : owner,
                        "The relationship '" + relationship.Id + "' (" + relationship.RelationshipType + ") points to '"
                        + NormalizePartKey(resolved.OriginalString) + "', which is not in the package.");
                }
            }
        }

        Check("/", model.RootRelationships);
        Check(model.SequencePartUri!, model.SequenceRelationships);
        foreach (var document in model.Documents)
        {
            Check(document.PartUri!, document.Relationships);
            foreach (var page in document.Pages)
            {
                Check(page.PartUri!, page.Relationships);
            }
        }

        foreach (var pair in model.PartRelationships)
        {
            Check(pair.Key, pair.Value);
        }
    }

    private static void Report(XpsPackage model, XpsReadOptions options, ValidationSeverity severity, string code, string? partUri, string message)
    {
        model.Issues.Add(new XpsReadIssue(severity, code, partUri, message));
        model.Diagnostics.Add(message);
        if (severity == ValidationSeverity.Error && options.ThrowOnInvalidStructure)
        {
            throw new InvalidDataException((partUri is null ? string.Empty : partUri + ": ") + message);
        }
    }

    // The bytes are shared with the package part (the package is not used after the read): no copy.
    private static byte[] ReadPartBytes(ZipPackagePart part) => part.Bytes;

    private static MemoryStream BufferNonSeekable(Stream source, XpsReadOptions options)
    {
        var memory = new MemoryStream();
        try
        {
            var buffer = new byte[81920];
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (memory.Length + read > options.MaxUncompressedPackageBytes)
                {
                    throw new InvalidDataException("Package exceeds max uncompressed byte limit.");
                }

                memory.Write(buffer, 0, read);
            }

            memory.Position = 0;
            return memory;
        }
        catch
        {
            memory.Dispose();
            throw;
        }
    }

    // A quick refusal from what the central directory declares. It is not the protection: the limits that count are applied
    // to the bytes actually inflated while the entries are read (see ZipPackage).
    private static void ApplySecurityGuards(Stream stream, XpsReadOptions options)
    {
        var originalPosition = stream.Position;
        stream.Position = 0;

        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);

            if (archive.Entries.Count > options.MaxPartCount)
            {
                throw new InvalidDataException("Package contains too many parts.");
            }

            long totalBytes = 0;
            foreach (var entry in archive.Entries)
            {
                totalBytes += entry.Length;
                if (totalBytes > options.MaxUncompressedPackageBytes)
                {
                    throw new InvalidDataException("Package exceeds max uncompressed byte limit.");
                }
            }
        }
        finally
        {
            stream.Position = originalPosition;
        }
    }

    private static void EnsureSafePartUri(Uri partUri)
    {
        var value = partUri.OriginalString.Replace('\\', '/');
        var normalized = value.StartsWith("/", StringComparison.Ordinal) ? value : "/" + value;
        if (normalized.IndexOf("../", StringComparison.Ordinal) >= 0 ||
            normalized.IndexOf("://", StringComparison.Ordinal) >= 0)
        {
            throw new InvalidDataException("Unsafe part URI detected: " + partUri.OriginalString);
        }
    }

    private static string NormalizePartKey(string value)
    {
        var normalized = value.Replace('\\', '/');
        return normalized.StartsWith("/", StringComparison.Ordinal) ? normalized : "/" + normalized;
    }
}
