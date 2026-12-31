namespace DRIT.Xps.Validation;

/// <summary>One problem found by a validation: how serious it is, a stable code and a message.</summary>
public sealed class ValidationIssue
{
    /// <summary>How serious the problem is.</summary>
    public ValidationSeverity Severity { get; set; } = ValidationSeverity.Error;

    /// <summary>A stable identifier such as <c>XPS002</c>.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>What is wrong, in words.</summary>
    public string Message { get; set; } = string.Empty;
}
