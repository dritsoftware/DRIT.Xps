using System;
using System.Globalization;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Immutable 2-D point expressed in XPS units.
/// Maps to XSD type <c>ST_Point</c> (<c>"x,y"</c> invariant-culture string).
/// </summary>
public readonly struct XpsPoint : IEquatable<XpsPoint>
{
    /// <summary>The x coordinate.</summary>
    public double X { get; }
    /// <summary>The y coordinate.</summary>
    public double Y { get; }

    /// <summary>The origin.</summary>
    public static XpsPoint Zero { get; } = new(0, 0);

    /// <summary>Creates a point from its coordinates.</summary>
    public XpsPoint(double x, double y) { X = x; Y = y; }

    /// <summary>True when both coordinates are equal to those of <paramref name="other"/>.</summary>
    public bool Equals(XpsPoint other) => X == other.X && Y == other.Y;
    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is XpsPoint p && Equals(p);
    /// <inheritdoc />
    public override int GetHashCode() => global::DRIT.Xps.XpsCompatibility.Hash(X, Y);
    /// <summary>Compares two values for equality.</summary>
    public static bool operator ==(XpsPoint l, XpsPoint r) => l.Equals(r);
    /// <summary>Compares two values for inequality.</summary>
    public static bool operator !=(XpsPoint l, XpsPoint r) => !l.Equals(r);

    /// <summary>The value as written in XPS markup (invariant culture, numbers that read back as the same value).</summary>
    public override string ToString() =>
        global::DRIT.Xps.XpsNumber.Format(X) + "," + global::DRIT.Xps.XpsNumber.Format(Y);
}
