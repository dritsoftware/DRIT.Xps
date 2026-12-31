namespace DRIT.Xps.Model;

/// <summary>
/// Represents an OPC relationship persisted in the XPS model for pass-through writes.
/// </summary>
public sealed class XpsRelationship
{
    /// <summary>The relationship id, unique among the relationships of its source (<c>rId1</c>, <c>R0</c>, ...).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>The relationship type URI; see <see cref="XpsRelationshipTypes"/> for the ones the standard defines.</summary>
    public string RelationshipType { get; set; } = string.Empty;

    /// <summary>The part that owns the relationship, as it was read; empty for the package itself or when not known. A relative <see cref="TargetUri"/> is relative to it.</summary>
    public string SourceUri { get; set; } = string.Empty;

    /// <summary>The target: a part name (absolute, or relative to the owner) or, for an external relationship, an address.</summary>
    public string TargetUri { get; set; } = string.Empty;

    /// <summary>Whether the target is a part of the package or outside it.</summary>
    public XpsTargetMode TargetMode { get; set; } = XpsTargetMode.Internal;
}
