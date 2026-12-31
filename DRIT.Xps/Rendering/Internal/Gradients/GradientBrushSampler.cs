using System;
using System.Collections.Generic;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// The colour of a linear or radial gradient brush at a device pixel, as section 18.3 of the standard describes it. The gradient stops are pre-processed (sorted,
/// stops beyond 0 and 1 replaced by interpolated ones at 0 and 1, more than two stops at one offset reduced to the first and last), the colours between them
/// are blended in sRGB or in linear scRGB as the brush says (alpha always linearly) and kept in a table of 4,096 entries; a pixel is mapped to the space of the
/// brush by the inverse of the transform, to an offset t along the line (linear) or to the smallest of the ellipses between the gradient origin and the
/// circumference that contains it (radial: a quadratic, solved for any position of the origin, also on or outside the ellipse, where the gradient is a cone),
/// and t is spread by Pad, Repeat or Reflect. Nothing is built per tile or per shape: the cost per pixel is a handful of multiplications.
/// </summary>
internal sealed class GradientBrushSampler : IBrushSampler
{
    internal const int TableSize = 4096;

    private readonly float[] _table = new float[TableSize * 4]; // premultiplied B, G, R, A, 0..255
    private readonly XpsSpreadMethod _spread;
    private readonly bool _radial;
    private readonly bool _constant; // degenerate geometry: the colour of the last stop everywhere
    private readonly Affine _brushFromDevice;

    // linear: the start point and the vector to the end point
    private readonly double _sx, _sy, _dx, _dy, _inverseLength2;

    // radial: the origin, the radii, and the offset of the centre from the origin in units of the radii
    private readonly double _ox, _oy, _rx, _ry, _cx, _cy, _a;

    /// <param name="brush">The brush.</param>
    /// <param name="stops">Its stops with the colours resolved (the offsets as in the markup).</param>
    /// <param name="deviceFromElement">The transform from the coordinate space of the filled element to the device.</param>
    internal GradientBrushSampler(XpsGradientBrush brush, IReadOnlyList<(double Offset, ColorConverter.Resolved Color)> stops, Affine deviceFromElement)
    {
        _spread = brush.SpreadMethod;
        if (stops.Count == 0)
        {
            return;
        }

        var local = brush.Transform is { } t && !t.Matrix.IsIdentity ? Affine.From(t.Matrix) : Affine.Identity;
        var deviceFromBrush = Affine.Compose(local, deviceFromElement);
        if (!deviceFromBrush.IsUsable || !deviceFromBrush.TryInvert(out _brushFromDevice))
        {
            return;
        }

        BuildTable(stops, brush.ColorInterpolationMode == XpsColorInterpolationMode.ScRgbLinearInterpolation);

        if (brush is XpsLinearGradientBrush linear)
        {
            _sx = linear.StartPoint.X;
            _sy = linear.StartPoint.Y;
            _dx = linear.EndPoint.X - _sx;
            _dy = linear.EndPoint.Y - _sy;
            var length2 = _dx * _dx + _dy * _dy;
            if (!(length2 > 1e-24) || double.IsInfinity(length2))
            {
                _constant = true;
            }
            else
            {
                _inverseLength2 = 1.0 / length2;
            }
        }
        else if (brush is XpsRadialGradientBrush radial)
        {
            _radial = true;
            _ox = radial.GradientOrigin.X;
            _oy = radial.GradientOrigin.Y;
            _rx = radial.RadiusX;
            _ry = radial.RadiusY;
            if (!(_rx > 0) || !(_ry > 0) || double.IsInfinity(_rx) || double.IsInfinity(_ry))
            {
                _constant = true;
            }
            else
            {
                _cx = (radial.Center.X - _ox) / _rx;
                _cy = (radial.Center.Y - _oy) / _ry;
                _a = 1.0 - (_cx * _cx + _cy * _cy);
            }
        }
        else
        {
            return;
        }

        IsUsable = true;
    }

    public bool IsUsable { get; }

    /// <summary>
    /// The stops after the pre-processing of the standard, as a vector format writes them: offset 0 to 1 and the straight (not premultiplied) sRGB colour; blended in linear scRGB, the
    /// gradient is not a straight line between the stops in sRGB, so those segments get <see cref="LinearSubdivisions"/> stops inside them.
    /// </summary>
    internal IReadOnlyList<(double Offset, float A, float R, float G, float B)> VectorStops { get; private set; } = Array.Empty<(double, float, float, float, float)>();

    internal bool IsRadial => _radial;

    internal XpsSpreadMethod SpreadMethod => _spread;

    /// <summary>Degenerate geometry: the colour of the last stop everywhere.</summary>
    internal bool IsConstant => _constant;

    /// <summary>For a radial gradient whose origin is inside the ellipse: the origin as a position in the unit circle that the ellipse is made from (0, 0 is the centre); false when it is on or outside the ellipse.</summary>
    internal bool TryGetFocalPosition(out double x, out double y)
    {
        x = -_cx;
        y = -_cy;
        return _radial && _a > 1e-3;
    }

    /// <summary>The number of stops put inside each segment of a gradient blended in linear scRGB.</summary>
    internal const int LinearSubdivisions = 15;

    public void Sample(int x, int y, out float b, out float g, out float r, out float a)
    {
        var (px, py) = _brushFromDevice.Apply(x + 0.5, y + 0.5);
        int index;
        if (_constant)
        {
            index = TableSize - 1;
        }
        else if (_radial)
        {
            index = RadialIndex(px, py);
        }
        else
        {
            var t = ((px - _sx) * _dx + (py - _sy) * _dy) * _inverseLength2;
            index = Spread(t);
        }

        var o = index * 4;
        b = _table[o];
        g = _table[o + 1];
        r = _table[o + 2];
        a = _table[o + 3];
    }

    private int RadialIndex(double px, double py)
    {
        // the point in units of the radii, from the origin; the ellipse at t has its centre at t * (cx, cy) and the radius t: |p - t c| = t
        var u = (px - _ox) / _rx;
        var v = (py - _oy) / _ry;
        var p2 = u * u + v * v;
        var pc = u * _cx + v * _cy;
        double t;
        if (p2 == 0)
        {
            t = 0;
        }
        else if (Math.Abs(_a) < 1e-12)
        {
            // the origin is on the ellipse: |p|^2 = 2 t p.c
            if (!(pc > 0))
            {
                return OutsideIndex();
            }

            t = p2 / (2 * pc);
        }
        else
        {
            // (1 - |c|^2) t^2 + 2 (p.c) t - |p|^2 = 0
            var discriminant = pc * pc + _a * p2;
            if (discriminant < 0)
            {
                return OutsideIndex();
            }

            var root = Math.Sqrt(discriminant);
            if (_a > 0)
            {
                t = (-pc + root) / _a;
            }
            else
            {
                // the origin is outside: a cone; the smaller positive root is the first ellipse that reaches the point
                var t1 = (-pc + root) / _a;
                var t2 = (-pc - root) / _a;
                var low = Math.Min(t1, t2);
                var high = Math.Max(t1, t2);
                if (high < 0)
                {
                    return OutsideIndex();
                }

                t = low >= 0 ? low : high;
            }
        }

        return Spread(t);
    }

    // beyond the boundary of a radial gradient: the colour at offset 0 when it reflects, at offset 1 otherwise
    private int OutsideIndex() => _spread == XpsSpreadMethod.Reflect ? 0 : TableSize - 1;

    private int Spread(double t)
    {
        if (double.IsNaN(t))
        {
            return 0;
        }

        switch (_spread)
        {
            case XpsSpreadMethod.Repeat:
                t -= Math.Floor(t);
                break;
            case XpsSpreadMethod.Reflect:
                t = Math.Abs(t % 2.0);
                if (t > 1)
                {
                    t = 2 - t;
                }

                break;
            default:
                t = t < 0 ? 0 : t > 1 ? 1 : t;
                break;
        }

        var index = (int)(t * (TableSize - 1) + 0.5);
        return index < 0 ? 0 : index >= TableSize ? TableSize - 1 : index;
    }

    private struct Stop
    {
        internal double Offset;
        internal float A, C0, C1, C2; // alpha and the three colour channels in the space the colours are blended in
    }

    // the stops of the pre-processing of the standard and the table of the colours between them
    private void BuildTable(IReadOnlyList<(double Offset, ColorConverter.Resolved Color)> stops, bool linear)
    {
        var list = new List<Stop>(stops.Count);
        foreach (var (offset, color) in stops)
        {
            list.Add(new Stop
            {
                Offset = double.IsNaN(offset) ? 0 : offset,
                A = color.A,
                C0 = linear ? color.LinearR : color.R,
                C1 = linear ? color.LinearG : color.G,
                C2 = linear ? color.LinearB : color.B,
            });
        }

        // stable sort by offset (List.Sort is not stable: an insertion sort keeps the order of equal offsets)
        for (var i = 1; i < list.Count; i++)
        {
            var item = list[i];
            var j = i - 1;
            while (j >= 0 && list[j].Offset > item.Offset)
            {
                list[j + 1] = list[j];
                j--;
            }

            list[j + 1] = item;
        }

        // of more than two stops at one offset only the first and the last stay
        for (var i = list.Count - 2; i >= 1; i--)
        {
            if (list[i - 1].Offset == list[i].Offset && list[i].Offset == list[i + 1].Offset)
            {
                list.RemoveAt(i);
            }
        }

        // stops at 0 and 1: those that are there, or ones with the colour that the sorted stops give at 0 and at 1; what lies outside 0..1 goes
        var atZero = list.Exists(s => s.Offset == 0);
        var atOne = list.Exists(s => s.Offset == 1);
        var first = atZero ? default : Evaluate(list, 0);
        var last = atOne ? default : Evaluate(list, 1);
        list.RemoveAll(s => s.Offset < 0 || s.Offset > 1);
        if (!atZero)
        {
            first.Offset = 0;
            list.Insert(0, first);
        }

        if (!atOne)
        {
            last.Offset = 1;
            list.Add(last);
        }

        var vectorStops = new List<(double, float, float, float, float)>(list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            if (linear && i > 0 && list[i].Offset > list[i - 1].Offset)
            {
                for (var k = 1; k <= LinearSubdivisions; k++)
                {
                    var t = list[i - 1].Offset + (list[i].Offset - list[i - 1].Offset) * k / (LinearSubdivisions + 1);
                    vectorStops.Add(VectorStop(Evaluate(list, t), t, true));
                }
            }

            vectorStops.Add(VectorStop(list[i], list[i].Offset, linear));
        }

        VectorStops = vectorStops;

        for (var i = 0; i < TableSize; i++)
        {
            var c = Evaluate(list, i / (double)(TableSize - 1));
            float r, g, b;
            if (linear)
            {
                r = ColorConverter.ScRgbToSrgb(c.C0);
                g = ColorConverter.ScRgbToSrgb(c.C1);
                b = ColorConverter.ScRgbToSrgb(c.C2);
            }
            else
            {
                r = Clamp01(c.C0);
                g = Clamp01(c.C1);
                b = Clamp01(c.C2);
            }

            var alpha = Clamp01(c.A);
            var o = i * 4;
            _table[o] = b * alpha * 255f;
            _table[o + 1] = g * alpha * 255f;
            _table[o + 2] = r * alpha * 255f;
            _table[o + 3] = alpha * 255f;
        }
    }

    private static (double, float, float, float, float) VectorStop(Stop s, double offset, bool linear) => linear
        ? (offset, Clamp01(s.A), ColorConverter.ScRgbToSrgb(s.C0), ColorConverter.ScRgbToSrgb(s.C1), ColorConverter.ScRgbToSrgb(s.C2))
        : (offset, Clamp01(s.A), Clamp01(s.C0), Clamp01(s.C1), Clamp01(s.C2));

    // the colour of the sorted stops at t: the first or the last colour beyond them, otherwise blended between the closest enclosing stops
    private static Stop Evaluate(List<Stop> sorted, double t)
    {
        if (t < sorted[0].Offset)
        {
            return sorted[0];
        }

        var lo = -1;
        for (var i = 0; i < sorted.Count; i++)
        {
            if (sorted[i].Offset <= t)
            {
                lo = i;
            }
            else
            {
                break;
            }
        }

        if (lo == sorted.Count - 1)
        {
            return sorted[lo];
        }

        var a = sorted[lo];
        var b = sorted[lo + 1];
        var span = b.Offset - a.Offset;
        var f = span > 0 ? (float)((t - a.Offset) / span) : 0f;
        return new Stop
        {
            Offset = t,
            A = a.A + (b.A - a.A) * f,
            C0 = a.C0 + (b.C0 - a.C0) * f,
            C1 = a.C1 + (b.C1 - a.C1) * f,
            C2 = a.C2 + (b.C2 - a.C2) * f,
        };
    }

    private static float Clamp01(float value) => float.IsNaN(value) ? 0f : value < 0f ? 0f : value > 1f ? 1f : value;
}
