using System;
using System.Collections.Generic;
using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Font.Core;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Text;
using DRIT.Xps.Model.Graphics;
using DrawingGraphics = DRIT.Drawing.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// Writes a glyph run as text (<c>DrawString</c>, which an EMF holds as a text record) instead of as outlines, when that gives the same picture on the machine that opens the file: the
/// font of the run has a family of the same name installed here, with the same advances for the glyphs of the run, and the run is a plain line of upright, left-to-right text with the
/// glyphs that the character map of the font gives. Where the advances of the page part from the font's (justified text, kerning, advances of whole device pixels), the advances are written with the
/// string (the <c>dx</c> array of a text record), so that every letter is where the page has it and the run stays one string. A run that does not qualify is left to the outlines; the reason is reported.
/// </summary>
internal static class GlyphRunText
{
    // how far a glyph may be from where the font's own advances put it before the advances are written with the string: 2 % of the em, but not less than 0.6 units (1/160 inch), because the advances of text
    // that came from a metafile are whole device pixels and differ from the font's by up to half a pixel for every glyph
    private const double DriftTolerance = 0.02;
    private const double DriftToleranceFloor = 0.6;

    // how far (in em) the advance of the font of the page may be from the advance of the installed font of the same name before the installed font is taken for a different one
    private const double AdvanceTolerance = 0.01;

    /// <summary>Draws the run as text; returns <see langword="null"/> when it was, otherwise why it could not be (nothing was drawn).</summary>
    internal static string? TryDraw(DrawingGraphics graphics, XpsGlyphsNode node, FontEntry font, GlyphRunLayout.Result layout, double em, Color fill, Affine total)
    {
        if (node.IsSideways || (node.BidiLevel & 1) == 1)
        {
            return "the run is sideways or right-to-left";
        }

        if (fill.A != 255)
        {
            return "the colour is translucent, which a text record of an EMF cannot be";
        }

        if (node.StyleSimulations != XpsStyleSimulations.None)
        {
            return "the run asks for bold or italic simulation";
        }

        if (Math.Abs(total.M12) > 1e-9 * Math.Abs(total.M11) || Math.Abs(total.M21) > 1e-9 * Math.Abs(total.M11) || !(total.M11 > 0) || !(total.M22 > 0)
            || Math.Abs(total.M11 - total.M22) > 1e-6 * total.M11)
        {
            return "the run is rotated, skewed, mirrored or scaled unevenly";
        }

        var text = GlyphRunLayout.TextOf(node.UnicodeString);
        if (text.Length == 0 || layout.Glyphs.Count != text.Length)
        {
            return "the glyphs of the run do not match its characters one to one";
        }

        var glyphs = layout.Glyphs;
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsSurrogate(text[i]) || char.IsControl(text[i]))
            {
                return "the text has characters that need more than a character map";
            }

            if (glyphs[i].Y != 0)
            {
                return "the glyphs have vertical offsets";
            }

            if (font.Map(text[i]) is not { } mapped || mapped != glyphs[i].Glyph)
            {
                return "the glyphs are not the ones that the character map of the font gives for the text";
            }
        }

        if (font.Font is not { } face)
        {
            return "the font cannot be read";
        }

        var familyName = face.FontFamily;
        if (string.IsNullOrWhiteSpace(familyName) || DRIT.Drawing.Text.InstalledFontCollection.Default.FindFamily(familyName) is not { } family)
        {
            return "the font '" + familyName + "' is not installed on this machine, so a program that opens the file would not have it either";
        }

        var style = FontStyle.Regular;
        if ((face.Style & FontFaceStyle.Bold) != 0)
        {
            style |= FontStyle.Bold;
        }

        if ((face.Style & FontFaceStyle.Italic) != 0)
        {
            style |= FontStyle.Italic;
        }

        if (!family.IsStyleAvailable(style))
        {
            return "the installed font '" + familyName + "' has no " + style + " face";
        }

        using var measureFont = new DRIT.Drawing.Text.Font(family, (float)em, style, GraphicsUnit.Pixel);
        GlyphRun natural;
        try
        {
            natural = GlyphRun.FromText(text, measureFont, (float)em, new PointF(0, 0));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return exception.Message;
        }

        var installedAdvance = natural.AdvanceWidths;
        var installedGlyph = natural.GlyphIndices;
        if (installedAdvance.Length != text.Length)
        {
            return "the installed font does not lay the text out one glyph per character";
        }

        for (var i = 0; i < text.Length; i++)
        {
            var own = font.Advance(glyphs[i].Glyph) / font.UnitsPerEm * em;
            if (installedGlyph[i] == 0 || Math.Abs(installedAdvance[i] - own) > AdvanceTolerance * em)
            {
                return "the installed font '" + familyName + "' is not the font of the page (its glyphs are not as wide)";
            }
        }

        // the advances of the page, and whether the font alone would put every glyph where the page has it (to within the tolerance): then the text is a plain string, otherwise its advances are written with it
        var tolerance = Math.Max(DriftTolerance * em, DriftToleranceFloor);
        var follows = true;
        var pageAdvance = new double[text.Length];
        double natural0 = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (Math.Abs(glyphs[i].X - glyphs[0].X - natural0) > tolerance)
            {
                follows = false;
            }

            natural0 += installedAdvance[i];
            pageAdvance[i] = i + 1 < text.Length ? glyphs[i + 1].X - glyphs[i].X : installedAdvance[i];
        }

        // A metafile has whole-number coordinates and font heights, so the text is drawn in a world that is `fine` times finer than the page (and scaled back by the world transform): a size of
        // 11.5 units would be 12, a start at 20.7 would be 20.
        var fine = Math.Min(1024.0, Math.Max(1.0, Math.Ceiling(256.0 / em)));
        using var drawFont = new DRIT.Drawing.Text.Font(family, (float)(em * fine), style, GraphicsUnit.Pixel);
        var ascent = family.GetCellAscent(style) / (double)Math.Max(1, family.GetEmHeight(style)) * em;
        using var brush = new SolidBrush(fill);
        using var format = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };
        var state = graphics.Save();
        graphics.ScaleTransform((float)(1.0 / fine), (float)(1.0 / fine));
        var width = glyphs[text.Length - 1].X + installedAdvance[text.Length - 1] - glyphs[0].X;
        var rectangle = new RectangleF(
            (float)((node.OriginX + glyphs[0].X) * fine), (float)((node.OriginY - ascent) * fine), (float)((width + 2 * em) * fine), (float)(em * 2 * fine));
        if (follows)
        {
            graphics.DrawString(text, drawFont, brush, rectangle, format);
        }
        else
        {
            var advances = new float[text.Length];
            for (var i = 0; i < advances.Length; i++)
            {
                advances[i] = (float)(pageAdvance[i] * fine);
            }

            graphics.DrawString(text, drawFont, brush, rectangle, format, advances);
        }

        graphics.Restore(state);
        return null;
    }
}
