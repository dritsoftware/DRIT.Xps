namespace DRIT.Xps.Model;

/// <summary>Whether the target of a relationship is a part of the package or something outside it.</summary>
public enum XpsTargetMode
{
    /// <summary>The target is a part of the package.</summary>
    Internal,

    /// <summary>The target is outside the package (a web address, a file).</summary>
    External,
}
