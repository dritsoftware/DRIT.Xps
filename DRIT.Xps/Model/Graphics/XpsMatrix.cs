using System;
using System.Globalization;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Immutable 3×3 affine transform matrix stored in column-major order.
/// Maps to XSD type <c>ST_Matrix</c> (<c>"m11,m12,m21,m22,dx,dy"</c>).
/// </summary>
/// <remarks>
/// The six elements correspond to the upper 2×3 portion of the transform:
/// <code>
/// | M11  M12  0 |
/// | M21  M22  0 |
/// | DX   DY   1 |
/// </code>
/// </remarks>
public readonly struct XpsMatrix : IEquatable<XpsMatrix>
{
    /// <summary>The scale and rotation element in the first row and column.</summary>
    public double M11 { get; }
    /// <summary>The shear and rotation element in the first row, second column.</summary>
    public double M12 { get; }
    /// <summary>The shear and rotation element in the second row, first column.</summary>
    public double M21 { get; }
    /// <summary>The scale and rotation element in the second row and column.</summary>
    public double M22 { get; }

    /// <summary>X translation component.</summary>
    public double DX { get; }

    /// <summary>Y translation component.</summary>
    public double DY { get; }

    /// <summary>The identity transform (no scale, no rotation, no translation).</summary>
    public static XpsMatrix Identity { get; } = new(1, 0, 0, 1, 0, 0);

    /// <summary>Creates a matrix from its six elements (<c>m11,m12,m21,m22,dx,dy</c> of <c>ST_Matrix</c>).</summary>
    public XpsMatrix(double m11, double m12, double m21, double m22, double dx, double dy)
    {
        M11 = m11; M12 = m12; M21 = m21; M22 = m22; DX = dx; DY = dy;
    }

    /// <summary>True when the matrix leaves every point where it is.</summary>
    public bool IsIdentity =>
        M11 == 1 && M12 == 0 && M21 == 0 && M22 == 1 && DX == 0 && DY == 0;

    /// <summary>True when all six elements are equal to those of <paramref name="o"/>.</summary>
    public bool Equals(XpsMatrix o) =>
        M11 == o.M11 && M12 == o.M12 && M21 == o.M21 && M22 == o.M22
        && DX == o.DX && DY == o.DY;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is XpsMatrix m && Equals(m);
    /// <inheritdoc />
    public override int GetHashCode() => global::DRIT.Xps.XpsCompatibility.Hash(M11, M12, M21, M22, DX, DY);
    /// <summary>Compares two values for equality.</summary>
    public static bool operator ==(XpsMatrix l, XpsMatrix r) => l.Equals(r);
    /// <summary>Compares two values for inequality.</summary>
    public static bool operator !=(XpsMatrix l, XpsMatrix r) => !l.Equals(r);

    /// <summary>The value as written in XPS markup (invariant culture, numbers that read back as the same value).</summary>
    public override string ToString() =>
        string.Join(",", global::DRIT.Xps.XpsNumber.Format(M11), global::DRIT.Xps.XpsNumber.Format(M12),
            global::DRIT.Xps.XpsNumber.Format(M21), global::DRIT.Xps.XpsNumber.Format(M22),
            global::DRIT.Xps.XpsNumber.Format(DX), global::DRIT.Xps.XpsNumber.Format(DY));
}
