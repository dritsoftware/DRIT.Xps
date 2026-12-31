using System.Collections.Generic;
using DRIT.Xps.Validation;

namespace DRIT.Xps.Serialization.Mapping;

/// <summary>
/// The result of a single mapping pass: the produced value together with
/// any <see cref="ValidationIssue"/> entries emitted during mapping.
/// </summary>
/// <typeparam name="T">The type of the mapped value.</typeparam>
internal sealed class MapResult<T>
{
    /// <summary>The mapped (curated-model) value.</summary>
    public T Value { get; }

    /// <summary>Zero or more issues emitted during the mapping pass.</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; }

    public MapResult(T value, IReadOnlyList<ValidationIssue> issues)
    {
        Value = value;
        Issues = issues;
    }
}
