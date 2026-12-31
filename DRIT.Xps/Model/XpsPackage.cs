using System.Collections.Generic;
using System.IO;
using DRIT.Xps.Options;
using DRIT.Xps.Serialization;

namespace DRIT.Xps.Model;

/// <summary>
/// Root model for a parsed or generated XPS package.
/// </summary>
public sealed class XpsPackage
{
    /// <summary>
    /// One or more fixed documents in reading order.
    /// </summary>
    public IList<XpsFixedDocument> Documents { get; } = new List<XpsFixedDocument>();

    /// <summary>
    /// Reads the XPS or OpenXPS file at <paramref name="path"/> (see <see cref="XpsPackageReader.Read(string, XpsReadOptions?)"/>).
    /// </summary>
    public static XpsPackage Load(string path) => new XpsPackageReader().Read(path);

    /// <summary>
    /// Reads the XPS or OpenXPS file at <paramref name="path"/> with <paramref name="options"/>.
    /// </summary>
    public static XpsPackage Load(string path, XpsReadOptions options) => new XpsPackageReader().Read(path, options);

    /// <summary>
    /// Reads an XPS or OpenXPS package from <paramref name="stream"/>, which stays open (see <see cref="XpsPackageReader.Read(Stream, XpsReadOptions?)"/>).
    /// </summary>
    public static XpsPackage Load(Stream stream) => new XpsPackageReader().Read(stream);

    /// <summary>
    /// Reads an XPS or OpenXPS package from <paramref name="stream"/> with <paramref name="options"/>; the stream stays open.
    /// </summary>
    public static XpsPackage Load(Stream stream, XpsReadOptions options) => new XpsPackageReader().Read(stream, options);

    /// <summary>
    /// Writes the package to the file at <paramref name="path"/>, replacing it (see <see cref="XpsPackageWriter.Write"/>).
    /// </summary>
    public void Save(string path) => Save(path, new XpsWriteOptions());

    /// <summary>
    /// Writes the package to the file at <paramref name="path"/> with <paramref name="options"/>, replacing it.
    /// </summary>
    public void Save(string path, XpsWriteOptions options)
    {
        if (path is null) throw new System.ArgumentNullException(nameof(path));

        // the package is built in memory first: a model that cannot be written must not leave a half-written file behind
        using var buffer = new MemoryStream();
        new XpsPackageWriter().Write(this, buffer, options);
        File.WriteAllBytes(path, buffer.ToArray());
    }

    /// <summary>
    /// Writes the package to <paramref name="stream"/>, which stays open (see <see cref="XpsPackageWriter.Write"/>).
    /// </summary>
    public void Save(Stream stream) => new XpsPackageWriter().Write(this, stream);

    /// <summary>
    /// Writes the package to <paramref name="stream"/> with <paramref name="options"/>; the stream stays open.
    /// </summary>
    public void Save(Stream stream, XpsWriteOptions options) => new XpsPackageWriter().Write(this, stream, options);

    /// <summary>
    /// The markup family: decides the namespace and start relationship written for generated parts.
    /// <see cref="DRIT.Xps.Serialization.XpsPackageReader"/> sets it from the package.
    /// </summary>
    public XpsFormat Format { get; set; } = XpsFormat.Xps;

    /// <summary>
    /// Part name of the fixed document sequence (the start part). <c>null</c> means the canonical <c>/FixedDocSeq.fdseq</c>;
    /// a package read from a file keeps the name it had, so that the start relationship stays valid.
    /// </summary>
    public string? SequencePartUri { get; set; }

    /// <summary>
    /// Relationships of the fixed document sequence part (<c>_rels/FixedDocSeq.fdseq.rels</c>), carried for pass-through.
    /// </summary>
    public IList<XpsRelationship> SequenceRelationships { get; } = new List<XpsRelationship>();

    /// <summary>
    /// Unknown package parts preserved for pass-through write scenarios.
    /// Key is normalized part URI.
    /// </summary>
    public IDictionary<string, byte[]> UnknownParts { get; } = new Dictionary<string, byte[]>(System.StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Content types of the unknown parts, as the package declared them (key is the part URI, as in
    /// <see cref="UnknownParts"/>). A part without an entry gets a type from its extension when it is written.
    /// </summary>
    public IDictionary<string, string> PartContentTypes { get; } = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Relationships of the unknown parts (key is the part URI, as in <see cref="UnknownParts"/>). Relationships of the
    /// sequence, documents and pages are on those objects.
    /// </summary>
    public IDictionary<string, IList<XpsRelationship>> PartRelationships { get; } = new Dictionary<string, IList<XpsRelationship>>(System.StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Root-level relationships captured from the package.
    /// </summary>
    public IList<XpsRelationship> RootRelationships { get; } = new List<XpsRelationship>();

    /// <summary>
    /// Non-fatal diagnostics collected while reading XPS content (the messages of <see cref="Issues"/> and of the page parsers).
    /// </summary>
    public IList<string> Diagnostics { get; } = new List<string>();

    /// <summary>
    /// Problems found while reading that did not stop the read, with the part they belong to.
    /// </summary>
    public IList<XpsReadIssue> Issues { get; } = new List<XpsReadIssue>();

    /// <summary>
    /// Finds the stored part that <paramref name="uri"/> (a <c>FontUri</c>, <c>ImageSource</c> or similar reference in markup) names, and returns its key
    /// in <see cref="UnknownParts"/> (and <see cref="PartContentTypes"/>). A relative reference is resolved against the part name of
    /// <paramref name="relativeTo"/> (a page; <see langword="null"/> resolves against the package root); names are compared without regard to case and
    /// with percent-escapes decoded; a fragment (<c>#2</c>) is ignored; an external reference (<c>https:</c>) names no part.
    /// </summary>
    /// <returns><see langword="true"/> when the package holds such a part.</returns>
    public bool TryResolvePartName(string uri, XpsFixedPage? relativeTo, out string partName)
    {
        if (uri is null) throw new System.ArgumentNullException(nameof(uri));
        var found = DRIT.Xps.Packaging.XpsPartResolver.Find(this, uri, relativeTo?.PartUri);
        partName = found ?? string.Empty;
        return found is not null;
    }

    /// <summary>
    /// The bytes of the stored part that <paramref name="uri"/> names (see <see cref="TryResolvePartName"/>). An embedded font is returned as stored, which
    /// is obfuscated for an <c>.odttf</c> part: pass it to <see cref="XpsFontObfuscation.Deobfuscate"/> with the part name.
    /// </summary>
    /// <returns><see langword="true"/> when the package holds such a part.</returns>
    public bool TryGetPartBytes(string uri, XpsFixedPage? relativeTo, out byte[] bytes)
    {
        if (TryResolvePartName(uri, relativeTo, out var name))
        {
            bytes = UnknownParts[name];
            return true;
        }

        bytes = System.Array.Empty<byte>();
        return false;
    }

    // The XML of the sequence part as it was read (and its bytes): written back unchanged while the document list is unchanged.
    internal string? SequenceSourceXml { get; set; }

    internal byte[]? SequenceSourceBytes { get; set; }

    // The part name the sequence XML was read from: its relative references are resolved against it.
    internal string? SequenceSourceUri { get; set; }
}