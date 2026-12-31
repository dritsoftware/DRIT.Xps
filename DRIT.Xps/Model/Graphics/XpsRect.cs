using System;
using System.Globalization;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Immutable axis-aligned rectangle expressed in XPS units.
/// Maps to XSD type <c>ST_RscRefAbsRect</c> (<c>"left,top,width,height"</c>).
/// Used for <c>ContentBox</c>, <c>BleedBox</c>, brush viewport/viewbox, and similar properties.
/// </summary>
public readonly struct XpsRect : IEquatable<XpsRect>
{
    /// <summary>The x coordinate of the left edge.</summary>
    public double Left { get; }
    /// <summary>The y coordinate of the top edge.</summary>
    public double Top { get; }
    /// <summary>The width.</summary>
    public double Width { get; }
    /// <summary>The height.</summary>
    public double Height { get; }

    /// <summary>The x coordinate of the right edge (<see cref="Left"/> plus <see cref="Width"/>).</summary>
    public double Right => Left + Width;
    /// <summary>The y coordinate of the bottom edge (<see cref="Top"/> plus <see cref="Height"/>).</summary>
    public double Bottom => Top + Height;

    /// <summary>The rectangle at the origin that has no size.</summary>
    public static XpsRect Empty { get; } = new(0, 0, 0, 0);

    /// <summary>Creates a rectangle from its left and top edge and its size.</summary>
    public XpsRect(double left, double top, double width, double height)
    {
        Left = left; Top = top; Width = width; Height = height;
    }

    /// <summary>True when all four components are equal to those of <paramref name="other"/>.</summary>
    public bool Equals(XpsRect other) =>
        Left == other.Left && Top == other.Top
        && Width == other.Width && Height == other.Height;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is XpsRect r && Equals(r);
    /// <inheritdoc />
    public override int GetHashCode() => global::DRIT.Xps.XpsCompatibility.Hash(Left, Top, Width, Height);
    /// <summary>Compares two values for equality.</summary>
    public static bool operator ==(XpsRect l, XpsRect r) => l.Equals(r);
    /// <summary>Compares two values for inequality.</summary>
    public static bool operator !=(XpsRect l, XpsRect r) => !l.Equals(r);

    /// <summary>The value as written in XPS markup (invariant culture, numbers that read back as the same value).</summary>
    public override string ToString() =>
        string.Join(",", global::DRIT.Xps.XpsNumber.Format(Left), global::DRIT.Xps.XpsNumber.Format(Top),
            global::DRIT.Xps.XpsNumber.Format(Width), global::DRIT.Xps.XpsNumber.Format(Height));
}
