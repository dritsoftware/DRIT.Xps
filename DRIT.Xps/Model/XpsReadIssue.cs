using DRIT.Xps.Validation;

namespace DRIT.Xps.Model;

/// <summary>
/// A problem found while a package was read that did not stop the read: where it is, what it is and how serious.
/// </summary>
public sealed class XpsReadIssue
{
    /// <summary>Creates an issue.</summary>
    public XpsReadIssue(ValidationSeverity severity, string code, string? partUri, string message)
    {
        Severity = severity;
        Code = code;
        PartUri = partUri;
        Message = message;
    }

    /// <summary>How serious the problem is; an <see cref="ValidationSeverity.Error"/> throws when <see cref="DRIT.Xps.Options.XpsReadOptions.ThrowOnInvalidStructure"/> is set.</summary>
    public ValidationSeverity Severity { get; }

    /// <summary>A stable identifier such as <c>XPS_PART_MISSING</c>.</summary>
    public string Code { get; }

    /// <summary>The part the issue belongs to (<c>null</c> for the package as a whole).</summary>
    public string? PartUri { get; }

    /// <summary>What is wrong, in words.</summary>
    public string Message { get; }

    /// <inheritdoc />
    public override string ToString() => (PartUri is null ? string.Empty : PartUri + ": ") + Message;
}
