namespace DRIT.Xps.Packaging.Opc;

/// <summary>
/// Limits applied while a package is read. They bound memory and time for hostile archives; the byte limits count what is
/// actually inflated, not what the zip central directory declares.
/// </summary>
internal sealed class ZipPackageReadLimits
{
    internal static readonly ZipPackageReadLimits Default = new(10_000, 128L * 1024L * 1024L, 256L * 1024L * 1024L);

    internal ZipPackageReadLimits(int maxEntryCount, long maxPartBytes, long maxTotalBytes)
    {
        MaxEntryCount = maxEntryCount;
        MaxPartBytes = maxPartBytes;
        MaxTotalBytes = maxTotalBytes;
    }

    /// <summary>Most entries an archive may hold.</summary>
    internal int MaxEntryCount { get; }

    /// <summary>Most bytes one entry may inflate to.</summary>
    internal long MaxPartBytes { get; }

    /// <summary>Most bytes all entries together may inflate to.</summary>
    internal long MaxTotalBytes { get; }
}
