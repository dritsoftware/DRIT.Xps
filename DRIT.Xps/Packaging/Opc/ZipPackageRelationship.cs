using System;
using DRIT.Xps.Model;

namespace DRIT.Xps.Packaging.Opc;

/// <summary>One relationship as it was read from a <c>.rels</c> part.</summary>
internal sealed class ZipPackageRelationship
{
    internal string Id { get; set; } = string.Empty;

    internal string RelationshipType { get; set; } = string.Empty;

    /// <summary>The part the relationship belongs to (<c>\</c> for the package itself).</summary>
    internal Uri SourceUri { get; set; } = new("/", UriKind.Relative);

    internal Uri TargetUri { get; set; } = new("/", UriKind.Relative);

    internal XpsTargetMode TargetMode { get; set; } = XpsTargetMode.Internal;
}
