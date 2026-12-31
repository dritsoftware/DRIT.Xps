namespace DRIT.Xps;

/// <summary>
/// Well-known relationship type URIs used by XPS and OpenXPS packages.
/// </summary>
public static class XpsRelationshipTypes
{
    /// <summary>The package's start part: the fixed document sequence (XPS).</summary>
    public const string FixedRepresentation = "http://schemas.microsoft.com/xps/2005/06/fixedrepresentation";

    /// <summary>The start-part relationship of an OpenXPS package.</summary>
    public const string OpenXpsFixedRepresentation = "http://schemas.openxps.org/oxps/v1.0/fixedrepresentation";

    /// <summary>A resource (a font, an image, a colour profile, a remote resource dictionary) that a page or document needs; the page's relationships list every one it names (XPS).</summary>
    public const string RequiredResource = "http://schemas.microsoft.com/xps/2005/06/required-resource";

    /// <summary>The OpenXPS form of <see cref="RequiredResource"/>.</summary>
    public const string OpenXpsRequiredResource = "http://schemas.openxps.org/oxps/v1.0/required-resource";

    /// <summary>A font whose use is restricted by its embedding rights.</summary>
    public const string RestrictedFont = "http://schemas.microsoft.com/xps/2005/06/restricted-font";

    /// <summary>A print ticket (XPS).</summary>
    public const string PrintTicket = "http://schemas.microsoft.com/xps/2005/06/printticket";

    /// <summary>The OpenXPS form of <see cref="PrintTicket"/>.</summary>
    public const string OpenXpsPrintTicket = "http://schemas.openxps.org/oxps/v1.0/printticket";

    /// <summary>A thumbnail image of the package or of a document.</summary>
    public const string Thumbnail = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail";

    /// <summary>The discard control part, which tells a consumer which resources it may discard after use.</summary>
    public const string DiscardControl = "http://schemas.microsoft.com/xps/2005/06/discard-control";

    /// <summary>The document structure of a fixed document.</summary>
    public const string DocumentStructure = "http://schemas.microsoft.com/xps/2005/06/documentstructure";

    /// <summary>The story fragments of a fixed document.</summary>
    public const string StoryFragments = "http://schemas.microsoft.com/xps/2005/06/storyfragments";

    /// <summary>The signature definitions of a fixed document.</summary>
    public const string SignatureDefinitions = "http://schemas.microsoft.com/xps/2005/06/signature-definitions";

    /// <summary>The core properties of the package.</summary>
    public const string CoreProperties = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";

    /// <summary>The origin of the package's digital signatures.</summary>
    public const string DigitalSignatureOrigin = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";
}
