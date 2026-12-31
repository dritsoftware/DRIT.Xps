namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// A 2-D affine transform defined by a 3×3 matrix.
/// The only concrete transform type in XPS 1.0.
/// Maps to the <c>MatrixTransform</c> element (XSD type <c>CT_MatrixTransform</c>).
/// </summary>
public sealed class XpsMatrixTransform : XpsTransform
{
    /// <summary>
    /// The transform matrix (column-major 3×3 affine).
    /// XPS default when the element is omitted is the identity matrix.
    /// </summary>
    public XpsMatrix Matrix { get; set; } = XpsMatrix.Identity;

    /// <summary>Creates an instance representing the identity transform.</summary>
    public static XpsMatrixTransform Identity { get; } =
        new XpsMatrixTransform { Matrix = XpsMatrix.Identity };
}
