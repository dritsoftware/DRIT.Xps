namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// DTO for the <c>MatrixTransform</c> element (XSD type <c>CT_MatrixTransform</c>).
/// This is the only concrete transform type in XPS 1.0.
/// </summary>
internal sealed class XpsMatrixTransformDto
{
    // R; six invariant-culture decimals: "m11,m12,m21,m22,dx,dy" (column-major 3×3 affine)
    public string? Matrix { get; set; }
}
