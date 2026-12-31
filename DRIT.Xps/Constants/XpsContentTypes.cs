namespace DRIT.Xps;

/// <summary>
/// Well-known content types used by XPS package parts.
/// </summary>
public static class XpsContentTypes
{
    /// <summary>The fixed document sequence (the start part).</summary>
    public const string FixedDocumentSequence = "application/vnd.ms-package.xps-fixeddocumentsequence+xml";

    /// <summary>A fixed document.</summary>
    public const string FixedDocument = "application/vnd.ms-package.xps-fixeddocument+xml";

    /// <summary>A fixed page.</summary>
    public const string FixedPage = "application/vnd.ms-package.xps-fixedpage+xml";

    /// <summary>A <c>.rels</c> part.</summary>
    public const string Relationships = "application/vnd.openxmlformats-package.relationships+xml";

    /// <summary>The core properties part.</summary>
    public const string CoreProperties = "application/vnd.openxmlformats-package.core-properties+xml";

    /// <summary>A font in the obfuscated OpenType form (<c>.odttf</c>, named by a GUID) that XPS embeds.</summary>
    public const string ObfuscatedFont = "application/vnd.ms-package.obfuscated-opentype";

    /// <summary>A remote resource dictionary (<c>.dict</c>).</summary>
    public const string ResourceDictionary = "application/vnd.ms-package.xps-resourcedictionary+xml";

    /// <summary>The document structure of a fixed document.</summary>
    public const string DocumentStructure = "application/vnd.ms-package.xps-documentstructure+xml";

    /// <summary>The story fragments of a fixed document.</summary>
    public const string StoryFragments = "application/vnd.ms-package.xps-storyfragments+xml";

    /// <summary>A print ticket.</summary>
    public const string PrintTicket = "application/vnd.ms-printing.printticket+xml";

    /// <summary>A JPEG image.</summary>
    public const string Jpeg = "image/jpeg";

    /// <summary>A PNG image.</summary>
    public const string Png = "image/png";

    /// <summary>A TIFF image.</summary>
    public const string Tiff = "image/tiff";

    /// <summary>JPEG XR (Windows Media Photo, <c>.wdp</c>).</summary>
    public const string JpegXr = "image/vnd.ms-photo";

    /// <summary>An ICC colour profile.</summary>
    public const string IccProfile = "application/vnd.ms-color.iccprofile";
}
