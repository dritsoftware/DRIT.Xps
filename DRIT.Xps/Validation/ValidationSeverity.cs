namespace DRIT.Xps.Validation;

/// <summary>How serious a problem found by validation or reading is.</summary>
public enum ValidationSeverity
{
    /// <summary>A remark; nothing is wrong.</summary>
    Info,
    /// <summary>Something is not as the standard wants it, but the content is still usable.</summary>
    Warning,
    /// <summary>The package or the content is invalid or unusable as it is.</summary>
    Error,
}
