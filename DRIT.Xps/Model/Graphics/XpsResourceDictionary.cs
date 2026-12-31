using System;
using System.Collections.Generic;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Resource dictionary attached to a <see cref="XpsFixedPageVisualTree"/> or
/// <see cref="XpsCanvasNode"/> via their <c>*.Resources</c> property element.
/// Maps to XSD type <c>CT_ResourceDictionary</c>.
/// </summary>
/// <remarks>
/// Entries are keyed by the <c>x:Key</c> attribute value.  Values are typed
/// curated-model objects: <see cref="XpsBrush"/>, <see cref="XpsMatrixTransform"/>,
/// <see cref="XpsPathGeometry"/>, or <see cref="XpsVisualNode"/> subtypes.
/// </remarks>
public sealed class XpsResourceDictionary
{
    /// <summary>
    /// Resource entries keyed by <c>x:Key</c> value.  Key comparisons are ordinal.
    /// </summary>
    public IDictionary<string, object> Entries { get; } =
        new Dictionary<string, object>(StringComparer.Ordinal);

    /// <summary>
    /// The part name of the dictionary when it is a remote resource dictionary (<c>&lt;ResourceDictionary Source="..."/&gt;</c>);
    /// <c>null</c> for an inline dictionary. A remote dictionary is written as that reference and holds no inline entries.
    /// </summary>
    public string? Source { get; set; }

    /// <summary>
    /// The entries of the remote dictionary as they were loaded when the page was read. They are used to resolve references,
    /// and are not written: the remote part holds them.
    /// </summary>
    public IDictionary<string, object> RemoteEntries { get; } =
        new Dictionary<string, object>(StringComparer.Ordinal);
}
