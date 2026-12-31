using System.IO.Compression;

namespace DRIT.Xps.Options;

/// <summary>
/// Writer behavior controls for XPS package serialization.
/// </summary>
public sealed class XpsWriteOptions
{
    /// <summary>
    /// When true, writer emits deterministic ordering for reproducible outputs.
    /// </summary>
    public bool DeterministicOutput { get; set; } = true;

    /// <summary>
    /// When true, unknown parts are preserved when available in the model.
    /// </summary>
    public bool PreserveUnknownParts { get; set; } = true;

    /// <summary>
    /// When true, write path blocks destructive rewrite behavior for signed packages by default.
    /// </summary>
    public bool PreventSignedPackageRewrite { get; set; } = true;

    /// <summary>
    /// Explicit opt-in for rewriting signed packages.
    /// </summary>
    public bool AllowSignedPackageRewrite { get; set; }

    /// <summary>
    /// Compression level used for generated package parts.
    /// </summary>
    public CompressionLevel CompressionLevel { get; set; } = CompressionLevel.Optimal;
}