using System;
using System.Globalization;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Immutable 2-D size (width × height) expressed in XPS units.
/// Maps to XSD type <c>ST_Size</c> (<c>"rx,ry"</c>); used for the ellipse radii
/// of an <see cref="XpsArcSegment"/>.
/// Both components must be positive.
/// </summary>
public readonly struct XpsSize : IEquatable<XpsSize>
{
    /// <summary>Horizontal radius (RX).</summary>
    public double Width { get; }

    /// <summary>Vertical radius (RY).</summary>
    public double Height { get; }

    /// <summary>Creates a size from its width and height.</summary>
    public XpsSize(double width, double height)
    {
        Width = width;
        Height = height;
    }

    /// <summary>True when width and height are equal to those of <paramref name="other"/>.</summary>
    public bool Equals(XpsSize other) => Width == other.Width && Height == other.Height;
    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is XpsSize s && Equals(s);
    /// <inheritdoc />
    public override int GetHashCode() => global::DRIT.Xps.XpsCompatibility.Hash(Width, Height);
    /// <summary>Compares two values for equality.</summary>
    public static bool operator ==(XpsSize l, XpsSize r) => l.Equals(r);
    /// <summary>Compares two values for inequality.</summary>
    public static bool operator !=(XpsSize l, XpsSize r) => !l.Equals(r);

    /// <summary>The value as written in XPS markup (invariant culture, numbers that read back as the same value).</summary>
    public override string ToString() =>
        global::DRIT.Xps.XpsNumber.Format(Width) + "," + global::DRIT.Xps.XpsNumber.Format(Height);
}
