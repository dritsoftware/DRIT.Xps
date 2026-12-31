using System.Collections.Generic;

namespace DRIT.Xps.Model;

/// <summary>
/// Represents one fixed document in an XPS document sequence.
/// </summary>
public sealed class XpsFixedDocument
{
    /// <summary>
    /// One-based document index within the package sequence.
    /// </summary>
    public int DocumentIndex { get; set; }

    /// <summary>
    /// Optional source part URI used when preserving original package topology.
    /// </summary>
    public string? PartUri { get; set; }

    /// <summary>
    /// Pages belonging to the fixed document.
    /// </summary>
    public IList<XpsFixedPage> Pages { get; } = new List<XpsFixedPage>();

    /// <summary>
    /// Relationships of the fixed document part (print tickets, document structure, signature definitions), carried for pass-through.
    /// </summary>
    public IList<XpsRelationship> Relationships { get; } = new List<XpsRelationship>();

    // The XML of the document part as it was read (and its bytes): kept, and edited in place when the page list changes.
    internal string? SourceXml { get; set; }

    internal byte[]? SourceBytes { get; set; }

    // The part name the XML was read from: its relative references are resolved against it.
    internal string? SourceUri { get; set; }
}