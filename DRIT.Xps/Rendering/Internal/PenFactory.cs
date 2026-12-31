using System;
using System.Collections.Generic;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Pens;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>Makes the pen for the stroke of an <see cref="XpsPathNode"/>.</summary>
internal static class PenFactory
{
    /// <summary>A stroke is never thinner than this many device pixels: a hairline is drawn one pixel wide instead of as a faint half-covered line.</summary>
    internal const double MinimumPixels = 1.0;

    /// <summary>A dash pattern shorter than this many device pixels (a whole period) is drawn as a solid line: no one can tell the difference, and the dashes would number in the millions.</summary>
    internal const double MinimumDashPeriodPixels = 0.05;

    /// <summary>More dashes than this on one path are not drawn: the stroke is solid instead.</summary>
    internal const double MaximumDashes = 200_000;

    /// <summary>What was changed from the standard to be able to draw the stroke.</summary>
    internal sealed class Approximation
    {
        internal bool SquareDashCap;
        internal bool SolidInsteadOfDashes;
    }

    /// <summary>
    /// The pen. <paramref name="scale"/> is the scale of the total transform (device pixels per unit of the path's coordinate space); <paramref name="pathLength"/>
    /// is the length of the path in the same units (its control polygon: an upper bound), used to refuse dash patterns that would produce an absurd number of dashes.
    /// </summary>
    internal static Pen Create(XpsPathNode node, Color color, double scale, double pathLength, Approximation approximation)
    {
        var thickness = node.StrokeThickness;
        var width = Math.Max(thickness, MinimumPixels / scale);
        var pen = new Pen(color, (float)width)
        {
            StartCap = Map(node.StrokeStartLineCap),
            EndCap = Map(node.StrokeEndLineCap),
            LineJoin = Map(node.StrokeLineJoin),
            MiterLimit = (float)Math.Max(1.0, node.StrokeMiterLimit),
            Alignment = PenAlignment.Center,
        };

        switch (node.StrokeDashCap)
        {
            case XpsDashCap.Round:
                pen.DashCap = DashCap.Round;
                break;
            case XpsDashCap.Triangle:
                pen.DashCap = DashCap.Triangle;
                break;
            case XpsDashCap.Square:
                // GDI+ has no square dash cap
                pen.DashCap = DashCap.Flat;
                approximation.SquareDashCap = true;
                break;
            default:
                pen.DashCap = DashCap.Flat;
                break;
        }

        var pattern = DashPattern(node.StrokeDashArray);
        if (pattern is not null)
        {
            var period = 0.0;
            foreach (var length in pattern)
            {
                period += length;
            }

            // the pattern is in multiples of the stroke thickness; the pen's unit is the pen width, which is larger when the stroke was widened to a hairline
            var unit = thickness / width;
            var periodUnits = period * thickness;
            var tooFine = periodUnits * scale < MinimumDashPeriodPixels;
            var tooMany = periodUnits > 0 && pathLength / periodUnits * pattern.Length / 2.0 > MaximumDashes;
            if (period > 0 && !tooFine && !tooMany)
            {
                var scaled = new float[pattern.Length];
                for (var i = 0; i < pattern.Length; i++)
                {
                    scaled[i] = (float)(pattern[i] * unit);
                }

                pen.DashPattern = scaled;
                pen.DashOffset = (float)(NormalizeOffset(node.StrokeDashOffset, period) * unit);
            }
            else if (period > 0)
            {
                approximation.SolidInsteadOfDashes = true;
            }
        }

        return pen;
    }

    // the dash array of the standard has an even number of non-negative values; an odd number is repeated to make it even (as SVG does), a negative or
    // non-finite value makes the whole array unusable (a solid stroke)
    private static double[]? DashPattern(IReadOnlyList<double>? array)
    {
        if (array is null || array.Count == 0)
        {
            return null;
        }

        foreach (var value in array)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0)
            {
                return null;
            }
        }

        var odd = array.Count % 2 == 1;
        var result = new double[odd ? array.Count * 2 : array.Count];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = array[i % array.Count];
        }

        return result;
    }

    private static double NormalizeOffset(double offset, double period)
    {
        if (double.IsNaN(offset) || double.IsInfinity(offset) || period <= 0)
        {
            return 0;
        }

        var remainder = offset % period;
        return remainder < 0 ? remainder + period : remainder;
    }

    private static LineCap Map(XpsLineCap cap) => cap switch
    {
        XpsLineCap.Round => LineCap.Round,
        XpsLineCap.Square => LineCap.Square,
        XpsLineCap.Triangle => LineCap.Triangle,
        _ => LineCap.Flat,
    };

    private static LineJoin Map(XpsLineJoin join) => join switch
    {
        XpsLineJoin.Round => LineJoin.Round,
        XpsLineJoin.Bevel => LineJoin.Bevel,
        _ => LineJoin.Miter,
    };
}
