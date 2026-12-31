using System.Collections.Generic;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Validation;

namespace DRIT.Xps.Serialization.Mapping;

/// <summary>
/// Accumulates <see cref="ValidationIssue"/> entries and maintains the live
/// resource-dictionary scope chain during a single mapping pass.
/// </summary>
internal sealed class MappingContext
{
    private readonly List<ValidationIssue> _issues = new();
    private readonly List<XpsResourceDictionary> _scopeStack = new();

    // ── Scope management ──────────────────────────────────────────────────────

    /// <summary>Pushes a resource dictionary onto the scope chain (no-op when null).</summary>
    public void PushScope(XpsResourceDictionary? dict)
    {
        if (dict is not null) _scopeStack.Add(dict);
    }

    /// <summary>Removes the previously pushed dictionary (no-op when null).</summary>
    public void PopScope(XpsResourceDictionary? dict)
    {
        if (dict is not null && _scopeStack.Count > 0)
            _scopeStack.RemoveAt(_scopeStack.Count - 1);
    }

    /// <summary>
    /// Walks the scope chain from inner to outer to resolve a <c>StaticResource</c> key.
    /// Returns <see langword="true"/> and sets <paramref name="result"/> when found.
    /// </summary>
    public bool TryResolve<T>(string key, out T? result) where T : class
    {
        for (int i = _scopeStack.Count - 1; i >= 0; i--)
        {
            if (_scopeStack[i].Entries.TryGetValue(key, out object? obj) && obj is T typed)
            {
                result = typed;
                return true;
            }

            if (_scopeStack[i].RemoteEntries.TryGetValue(key, out object? remote) && remote is T remoteTyped)
            {
                result = remoteTyped;
                return true;
            }
        }
        result = null;
        return false;
    }

    // ── Issue accumulation ────────────────────────────────────────────────────

    public void AddError(string code, string message) =>
        _issues.Add(new ValidationIssue { Severity = ValidationSeverity.Error, Code = code, Message = message });

    public void AddWarning(string code, string message) =>
        _issues.Add(new ValidationIssue { Severity = ValidationSeverity.Warning, Code = code, Message = message });

    public IReadOnlyList<ValidationIssue> GetIssues() => _issues.AsReadOnly();
}
