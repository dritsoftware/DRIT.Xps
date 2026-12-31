using System;
using System.Collections;
using System.Collections.Generic;

namespace DRIT.Xps.Packaging.Opc;

/// <summary>The relationships of one source, by id (ids are compared without regard to case), in the order they were read.</summary>
internal sealed class ZipPackageRelationshipCollection : IEnumerable<ZipPackageRelationship>
{
    private readonly Dictionary<string, ZipPackageRelationship> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ZipPackageRelationship> _order = new();

    internal int Count => _items.Count;

    internal void Add(ZipPackageRelationship relationship)
    {
        _items.Add(relationship.Id, relationship);
        _order.Add(relationship);
    }

    internal bool TryGetById(string id, out ZipPackageRelationship? relationship) => _items.TryGetValue(id, out relationship);

    public IEnumerator<ZipPackageRelationship> GetEnumerator() => _order.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
