using System;

namespace DRIT.Xps.Packaging.Opc;

/// <summary>A part read from a package: its name, its bytes, its content type and its relationships.</summary>
internal sealed class ZipPackagePart : ZipPackageRelationshipBase
{
    internal ZipPackagePart(Uri uri, byte[] bytes)
    {
        Uri = uri;
        Bytes = bytes;
    }

    /// <summary>The part name (with a leading <c>/</c>).</summary>
    internal Uri Uri { get; }

    /// <summary>The bytes of the part. They are shared, not copied: do not change them.</summary>
    internal byte[] Bytes { get; }

    /// <summary>The content type the package declares for the part (an <c>Override</c>, else the <c>Default</c> of its extension); empty when it declares none.</summary>
    internal string ContentType { get; set; } = string.Empty;

    public override string ToString() => Uri.OriginalString;
}
