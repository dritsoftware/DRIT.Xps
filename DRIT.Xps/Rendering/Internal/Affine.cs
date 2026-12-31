using System;
using DRIT.Drawing.Drawing2D;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// An affine transform in double precision, in the row-vector convention of XPS and GDI+: <c>x' = x*M11 + y*M21 + Dx</c>, <c>y' = x*M12 + y*M22 + Dy</c>.
/// The renderer tracks the total transform with it (for the width of hairlines and to find transforms that cannot be inverted) next to the one that
/// <c>Graphics</c> holds in single precision.
/// </summary>
internal readonly struct Affine
{
    /// <summary>The largest coordinate or matrix entry the renderer accepts: beyond it the single-precision rasteriser loses all precision.</summary>
    internal const double Limit = 1e9;

    internal Affine(double m11, double m12, double m21, double m22, double dx, double dy)
    {
        M11 = m11;
        M12 = m12;
        M21 = m21;
        M22 = m22;
        Dx = dx;
        Dy = dy;
    }

    internal double M11 { get; }

    internal double M12 { get; }

    internal double M21 { get; }

    internal double M22 { get; }

    internal double Dx { get; }

    internal double Dy { get; }

    internal static Affine Identity => new(1, 0, 0, 1, 0, 0);

    internal static Affine From(XpsMatrix m) => new(m.M11, m.M12, m.M21, m.M22, m.DX, m.DY);

    internal static Affine From(Matrix m)
    {
        var e = m.Elements;
        return new Affine(e[0], e[1], e[2], e[3], e[4], e[5]);
    }

    internal static Affine Translation(double dx, double dy) => new(1, 0, 0, 1, dx, dy);

    internal static Affine Scaling(double sx, double sy) => new(sx, 0, 0, sy, 0, 0);

    /// <summary>The transform that applies <paramref name="local"/> first and then <paramref name="outer"/> (the effective transform of a child in its parent).</summary>
    internal static Affine Compose(Affine local, Affine outer) => new(
        local.M11 * outer.M11 + local.M12 * outer.M21,
        local.M11 * outer.M12 + local.M12 * outer.M22,
        local.M21 * outer.M11 + local.M22 * outer.M21,
        local.M21 * outer.M12 + local.M22 * outer.M22,
        local.Dx * outer.M11 + local.Dy * outer.M21 + outer.Dx,
        local.Dx * outer.M12 + local.Dy * outer.M22 + outer.Dy);

    internal double Determinant => M11 * M22 - M12 * M21;

    /// <summary>The length that a unit length becomes on average (the square root of the area scale): used to keep hairlines one pixel wide.</summary>
    internal double Scale => Math.Sqrt(Math.Abs(Determinant));

    /// <summary>True when every entry is finite and moderate and the transform can be inverted: anything else cannot be drawn.</summary>
    internal bool IsUsable
    {
        get
        {
            foreach (var v in new[] { M11, M12, M21, M22, Dx, Dy })
            {
                if (double.IsNaN(v) || Math.Abs(v) > Limit)
                {
                    return false;
                }
            }

            return Math.Abs(Determinant) > 1e-18;
        }
    }

    /// <summary>The inverse (row vector convention: the point (x, y) goes to (x * M11 + y * M21 + Dx, x * M12 + y * M22 + Dy)), or false when there is none.</summary>
    internal bool TryInvert(out Affine inverse)
    {
        var det = Determinant;
        if (double.IsNaN(det) || double.IsInfinity(det) || Math.Abs(det) < 1e-18)
        {
            inverse = Identity;
            return false;
        }

        inverse = new Affine(M22 / det, -M12 / det, -M21 / det, M11 / det, (M21 * Dy - M22 * Dx) / det, (M12 * Dx - M11 * Dy) / det);
        return true;
    }

    /// <summary>The image of a point.</summary>
    internal (double X, double Y) Apply(double x, double y) => (x * M11 + y * M21 + Dx, x * M12 + y * M22 + Dy);

    internal Matrix ToMatrix() => new((float)M11, (float)M12, (float)M21, (float)M22, (float)Dx, (float)Dy);
}
