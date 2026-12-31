namespace DRIT.Xps.Options;

/// <summary>
/// Reader behavior controls for XPS package loading.
/// </summary>
public sealed class XpsReadOptions
{
    /// <summary>
    /// When true, unsupported parts and namespaces are retained for pass-through write.
    /// </summary>
    public bool PreserveUnknownParts { get; set; } = true;

    /// <summary>
    /// When true, required relationship checks run during read.
    /// </summary>
    public bool ValidateRelationships { get; set; } = true;

    /// <summary>
    /// When true, malformed structures throw instead of reporting recoverable diagnostics.
    /// </summary>
    public bool ThrowOnInvalidStructure { get; set; }

    /// <summary>
    /// Maximum allowed uncompressed package size in bytes.
    /// </summary>
    public long MaxUncompressedPackageBytes { get; set; } = 256L * 1024L * 1024L;

    /// <summary>
    /// Maximum allowed uncompressed size of one part in bytes. Counted on the bytes actually inflated.
    /// </summary>
    public long MaxPartBytes { get; set; } = 128L * 1024L * 1024L;

    /// <summary>
    /// Maximum allowed package part count.
    /// </summary>
    public int MaxPartCount { get; set; } = 10000;
}