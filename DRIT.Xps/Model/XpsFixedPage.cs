using System.Collections.Generic;

namespace DRIT.Xps.Model;

/// <summary>
/// Represents one fixed page part in an XPS document.
/// </summary>
public sealed class XpsFixedPage
{
    /// <summary>
    /// One-based page index within the parent fixed document.
    /// </summary>
    public int PageIndex { get; set; }

    /// <summary>
    /// Page width in XPS units (typically 1/96 inch).
    /// </summary>
    public double Width { get; set; } = 816;

    /// <summary>
    /// Page height in XPS units (typically 1/96 inch).
    /// </summary>
    public double Height { get; set; } = 1056;

    /// <summary>
    /// Natural language of the page (<c>xml:lang</c>, a BCP 47 tag). The attribute is required on every FixedPage;
    /// <c>und</c> (undetermined) is written when the language is not known.
    /// </summary>
    public string Language { get; set; } = "und";

    /// <summary>
    /// Optional source part URI used when preserving original package topology.
    /// </summary>
    public string? PartUri { get; set; }

    /// <summary>
    /// Raw XML payload for unsupported or pass-through scenarios.
    /// </summary>
    /// <remarks>
    /// For a page read from a package the original bytes are kept as well and written back unchanged (so a page stored as UTF-16
    /// or with a byte order mark survives) as long as this text, <see cref="Width"/>, <see cref="Height"/> and
    /// <see cref="Language"/> are not changed; a change to the three attributes is applied to the XML, a change to the text is
    /// written as UTF-8.
    /// </remarks>
    public string? RawXml { get; set; }

    /// <summary>
    /// Relationships of the page part (fonts, images, print tickets, thumbnails: the resources the page names), carried for pass-through.
    /// </summary>
    public IList<XpsRelationship> Relationships { get; } = new List<XpsRelationship>();

    /// <summary>
    /// Names of elements on this page that hyperlinks and outline entries can point at (<c>LinkTarget</c> of the page's
    /// <c>PageContent</c> in the fixed document). The element itself carries the same <c>Name</c>.
    /// </summary>
    /// <remarks>
    /// A name starts with a letter or <c>_</c> and goes on with letters, digits, combining marks and <c>_</c>, and is used once in a
    /// fixed document. The package writer refuses a name that breaks this rule, unless the name came with the package that was read.
    /// </remarks>
    public IList<string> LinkTargets { get; } = new List<string>();

    // What the page looked like when it was read: the bytes, the decoded text and the three attributes. Used to write the page back
    // byte for byte when nothing changed, and to apply a changed Width, Height or Language to the XML.
    internal byte[]? SourceBytes { get; set; }

    internal string? SourceXml { get; set; }

    internal double? SourceWidth { get; set; }

    internal double? SourceHeight { get; set; }

    internal string? SourceLanguage { get; set; }
}