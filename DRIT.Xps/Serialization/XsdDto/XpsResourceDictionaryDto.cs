using System;
using System.Collections.Generic;

namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for a <c>*.Resources</c> property element (XSD type <c>CT_ResourceDictionary</c>).
/// Each entry is keyed by the <c>x:Key</c> attribute value and holds a parsed DTO
/// of the appropriate type: <see cref="XpsBrushDto"/>, <see cref="XpsMatrixTransformDto"/>,
/// <see cref="XpsPathGeometryDto"/>, or a visual-node DTO.
/// </summary>
internal sealed class XpsResourceDictionaryDto
{
    /// <summary>
    /// Resource entries keyed by <c>x:Key</c> attribute value.
    /// Values are typed DTO instances (brush, transform, geometry, or visual node).
    /// </summary>
    public IDictionary<string, object> Entries { get; } =
        new Dictionary<string, object>(StringComparer.Ordinal);

    /// <summary>
    /// The part name given by the <c>Source</c> attribute when the dictionary is held in another part (a remote resource
    /// dictionary); <c>null</c> for an inline dictionary.
    /// </summary>
    public string? Source { get; set; }

    /// <summary>
    /// The entries of the remote dictionary, when a loader supplied it (see <see cref="XpsGraphicsDtoReader"/>); empty otherwise.
    /// </summary>
    public IDictionary<string, object> RemoteEntries { get; } =
        new Dictionary<string, object>(StringComparer.Ordinal);
}
