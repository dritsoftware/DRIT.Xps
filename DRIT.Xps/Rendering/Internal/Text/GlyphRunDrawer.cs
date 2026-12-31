using System;
using System.Collections.Generic;
using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Pens;
using DRIT.Xps.Model.Graphics;
using DrawingGraphics = DRIT.Drawing.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// Turns a glyph run into one path (the outlines of its glyphs placed by <see cref="GlyphRunLayout"/>, in page units) and fills it. One path per run
/// means a pixel where two glyphs touch is covered once, however many outlines cross it. Text is therefore outlines in every output format, with exact
/// positions; hinting is not applied.
/// </summary>
internal static class GlyphRunDrawer
{
    /// <summary>The tangent of the 20 degrees that italic simulation skews the top of the glyph by (XPS 1.0.1, 12.1.5).</summary>
    internal static readonly double ItalicSlant = Math.Tan(20.0 * Math.PI / 180.0);

    /// <summary>Bold simulation widens the strokes by 1% of the em on every side (the black box grows by 2%).</summary>
    internal const double BoldGrowth = 0.01;

    /// <summary>The run as a path in page units (y down), or <see langword="null"/> when nothing of it is visible. <paramref name="reportSkipped"/> is set when
    /// coordinates were out of range.</summary>
    internal static GraphicsPath? BuildPath(XpsGlyphsNode node, FontEntry font, double em, GlyphRunLayout.Result layout, out bool reportSkipped)
    {
        reportSkipped = false;
        var points = new List<PointF>();
        var types = new List<byte>();

        var scale = em / font.UnitsPerEm;
        var italic = (node.StyleSimulations & XpsStyleSimulations.ItalicSimulation) != 0;
        var slant = italic ? ItalicSlant : 0.0;
        var sideways = node.IsSideways;

        foreach (var placed in layout.Glyphs)
        {
            var outline = font.Outline(placed.Glyph);
            if (outline.PointCount == 0)
            {
                continue;
            }

            // the sideways glyph turns about the top centre of the unturned glyph: that point goes to the nominal origin
            var centre = sideways ? font.Advance(placed.Glyph) / 2.0 : 0.0;
            var top = sideways ? font.TopOrigin : 0.0;
            var baseX = node.OriginX + placed.X;
            var baseY = node.OriginY + placed.Y;

            for (var i = 0; i < outline.PointCount; i++)
            {
                var fx = outline.Xy[2 * i];
                var fy = outline.Xy[2 * i + 1];
                fx += slant * fy; // the top edge goes to the right; the baseline stays

                double x, y;
                if (sideways)
                {
                    // relative to the top centre, y down: (fx - centre, top - fy); turned 90 degrees counter-clockwise on the page: (x, y) -> (y, -x)
                    x = baseX + (top - fy) * scale;
                    y = baseY - (fx - centre) * scale;
                }
                else
                {
                    x = baseX + fx * scale;
                    y = baseY - fy * scale;
                }

                if (double.IsNaN(x) || double.IsNaN(y) || Math.Abs(x) > Affine.Limit || Math.Abs(y) > Affine.Limit)
                {
                    reportSkipped = true;
                    return null;
                }

                points.Add(new PointF((float)x, (float)y));
                types.Add(outline.Types[i]);
            }
        }

        if (points.Count == 0)
        {
            return null;
        }

        return new GraphicsPath(points.ToArray(), types.ToArray(), FillMode.Winding);
    }

    /// <summary>Fills the path of a run with a brush (a gradient or a pattern); with bold simulation the outline is also stroked with it.</summary>
    internal static void Fill(DrawingGraphics graphics, GraphicsPath path, Brush brush, bool bold, double em)
    {
        graphics.FillPath(brush, path);
        if (bold)
        {
            using var pen = new Pen(brush, (float)(2 * BoldGrowth * em)) { LineJoin = LineJoin.Miter };
            graphics.DrawPath(pen, path);
        }
    }

    /// <summary>Fills the path of a run; with bold simulation the outline is also stroked, which widens every stroke of every glyph by the same amount.</summary>
    internal static void Fill(DrawingGraphics graphics, GraphicsPath path, Color color, bool bold, double em)
    {
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, path);
        if (bold)
        {
            using var pen = new Pen(color, (float)(2 * BoldGrowth * em)) { LineJoin = LineJoin.Miter };
            graphics.DrawPath(pen, path);
        }
    }
}
