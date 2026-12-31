using System.Collections.Generic;
using System.Linq;

namespace DRIT.Xps.Validation;

/// <summary>The outcome of <see cref="XpsValidator.Validate"/>.</summary>
public sealed class ValidationResult
{
    /// <summary>The problems found; empty when the package is fine.</summary>
    public IList<ValidationIssue> Issues { get; } = new List<ValidationIssue>();

    /// <summary>True when no issue is an <see cref="ValidationSeverity.Error"/> (warnings and infos do not make a package invalid).</summary>
    public bool IsValid => Issues.All(x => x.Severity != ValidationSeverity.Error);
}
