namespace DRIT.Xps.Model;

/// <summary>
/// The markup family of a package. It decides the namespace and the start-part relationship type that are written for the
/// parts the library generates; parts that are carried over keep their own.
/// </summary>
public enum XpsFormat
{
    /// <summary>XPS as Microsoft's XML Paper Specification (namespace <c>http://schemas.microsoft.com/xps/2005/06</c>).</summary>
    Xps = 0,

    /// <summary>OpenXPS, ECMA-388 (namespace <c>http://schemas.openxps.org/oxps/v1.0</c>), the default output of Windows 8 and later.</summary>
    OpenXps = 1,
}
