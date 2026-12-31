using System;
using System.Collections.Generic;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Pens;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.Conversion;

/// <summary>Turns the pens of a scene into the stroke properties of an XPS path.</summary>
internal static class ScenePens
{
    /// <summary>
    /// A path node with the stroke of <paramref name="pen"/> (the geometry is set by the caller), or null when the pen paints nothing. <paramref name="transformScale"/> is the scale of the
    /// transformation from the coordinates of the path to XPS units and <paramref name="pixel"/> the length of one device pixel in XPS units: a pen of no width is one pixel wide.
    /// </summary>
    internal static XpsPathNode? Create(Pen pen, XpsBrush? stroke, double transformScale, double pixel, ConversionLog log)
    {
        if (stroke is null)
        {
            return null;
        }

        var width = pen.Width;
        double thickness = width > 0 ? width : (transformScale > 0 ? pixel / transformScale : 0);
        if (!(thickness > 0) || double.IsInfinity(thickness))
        {
            return null;
        }

        var node = new XpsPathNode
        {
            Stroke = stroke,
            StrokeThickness = thickness,
            StrokeStartLineCap = Cap(pen.StartCap, log),
            StrokeEndLineCap = Cap(pen.EndCap, log),
            StrokeDashCap = pen.DashCap switch
            {
                DashCap.Round => XpsDashCap.Round,
                DashCap.Triangle => XpsDashCap.Triangle,
                _ => XpsDashCap.Flat,
            },
            StrokeLineJoin = pen.LineJoin switch
            {
                LineJoin.Bevel => XpsLineJoin.Bevel,
                LineJoin.Round => XpsLineJoin.Round,
                _ => XpsLineJoin.Miter,
            },
            StrokeMiterLimit = Math.Max(1.0, double.IsNaN(pen.MiterLimit) ? 10.0 : pen.MiterLimit),
        };

        if (pen.DashStyle != DashStyle.Solid)
        {
            var pattern = pen.DashPattern;
            if (pattern.Length > 0)
            {
                var length = pattern.Length % 2 == 0 ? pattern.Length : pattern.Length * 2;
                var dashes = new double[length];
                for (var i = 0; i < length; i++)
                {
                    dashes[i] = pattern[i % pattern.Length];
                }

                node.StrokeDashArray = dashes;
                node.StrokeDashOffset = pen.DashOffset;
            }
        }

        if (pen.Alignment != PenAlignment.Center)
        {
            log.Add(XpsConversionDiagnosticCodes.PenAlignmentIgnored);
        }

        if (!pen.Transform.IsIdentity)
        {
            log.Add(XpsConversionDiagnosticCodes.PenTransformIgnored);
        }

        return node;
    }

    private static XpsLineCap Cap(LineCap cap, ConversionLog log)
    {
        switch (cap)
        {
            case LineCap.Flat:
            case LineCap.NoAnchor:
                return XpsLineCap.Flat;
            case LineCap.Square:
                return XpsLineCap.Square;
            case LineCap.Round:
                return XpsLineCap.Round;
            case LineCap.Triangle:
                return XpsLineCap.Triangle;
            default:
                log.Add(XpsConversionDiagnosticCodes.LineCapApproximated);
                return XpsLineCap.Flat;
        }
    }
}
