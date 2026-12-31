using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Imaging;
using Graphics = DRIT.Drawing.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// Finds the hatch brush that made a tile: a hatch of the drawing library written to XPS is an image of 8 x 8 pixels that repeats. A format that has hatch brushes of its own (EMF, WMF)
/// writes that brush again instead of one image for each repeat.
/// </summary>
internal static class HatchTile
{
    private const int Size = 8;
    private const int Tolerance = 2;

    private static readonly object Gate = new();
    private static List<(HatchStyle Style, float[] Coverage)>? _styles;
    private static readonly ConcurrentDictionary<(ulong, ulong), (HatchStyle Style, Color Fore, Color Back)?> Known = new();

    /// <summary>The hatch (style and colours) that draws exactly <paramref name="tile"/> (8 x 8 pixels, not premultiplied), or null when there is none.</summary>
    internal static HatchBrush? Match(Bitmap tile)
    {
        if (tile.Width != Size || tile.Height != Size)
        {
            return null;
        }

        var pixels = new Color[Size * Size];
        ulong h1 = 14695981039346656037UL, h2 = 1099511628211UL;
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var color = tile.GetPixel(x, y);
                pixels[y * Size + x] = color;
                var value = (ulong)(uint)color.ToArgb();
                h1 = (h1 ^ value) * 1099511628211UL;
                h2 = (h2 + value + 0x9E3779B97F4A7C15UL) * 0xBF58476D1CE4E5B9UL;
            }
        }

        var found = Known.GetOrAdd((h1, h2), _ => Find(pixels));
        return found is { } f ? new HatchBrush(f.Style, f.Fore, f.Back) : null;
    }

    private static (HatchStyle, Color, Color)? Find(Color[] pixels)
    {
        foreach (var (style, coverage) in Styles())
        {
            if (Fit(pixels, style, coverage) is { } fit)
            {
                return fit;
            }
        }

        return null;
    }

    // the colours of a hatch from the pixels that are not covered (the background) and the most covered one (the foreground), checked by drawing the hatch
    private static (HatchStyle, Color, Color)? Fit(Color[] pixels, HatchStyle style, float[] coverage)
    {
        var back = -1;
        var top = -1;
        for (var i = 0; i < pixels.Length; i++)
        {
            if (coverage[i] <= 0f)
            {
                if (back < 0)
                {
                    back = i;
                }
            }
            else if (top < 0 || coverage[i] > coverage[top])
            {
                top = i;
            }
        }

        if (back < 0 || top < 0)
        {
            return null;
        }

        var b = pixels[back];
        var p = pixels[top];
        var c = coverage[top];
        Color fore;
        if (b.A == 0)
        {
            // over nothing: the colour of the foreground is the one of the pixel, its alpha is the covered share of it
            var alpha = (int)Math.Round(p.A / c);
            if (alpha > 255 || alpha < 1)
            {
                return null;
            }

            fore = Color.FromArgb(alpha, p.R, p.G, p.B);
        }
        else
        {
            fore = Color.FromArgb(
                Channel(b.A, p.A, c), Channel(b.R, p.R, c), Channel(b.G, p.G, c), Channel(b.B, p.B, c));
        }

        if (fore == b)
        {
            return null; // one colour is no hatch (every style draws it)
        }

        using var brush = new HatchBrush(style, fore, b);
        using var bitmap = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.FillRectangle(brush, new Rectangle(0, 0, Size, Size));
        }

        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var made = bitmap.GetPixel(x, y);
                var wanted = pixels[y * Size + x];
                if (Math.Abs(made.A - wanted.A) > Tolerance
                    || (wanted.A != 0 && (Math.Abs(made.R - wanted.R) > Tolerance || Math.Abs(made.G - wanted.G) > Tolerance || Math.Abs(made.B - wanted.B) > Tolerance)))
                {
                    return null;
                }
            }
        }

        return (style, fore, b);
    }

    private static int Channel(int back, int pixel, float coverage) => Math.Max(0, Math.Min(255, (int)Math.Round(back + (pixel - back) / coverage)));

    // the share of every pixel that each style covers (black on white, no smoothing), without the styles that draw the same as an earlier one
    private static List<(HatchStyle Style, float[] Coverage)> Styles()
    {
        lock (Gate)
        {
            if (_styles is not null)
            {
                return _styles;
            }

            var list = new List<(HatchStyle, float[])>();
            var seen = new HashSet<string>();
            foreach (HatchStyle style in Enum.GetValues(typeof(HatchStyle)))
            {
                using var brush = new HatchBrush(style, Color.Black, Color.White);
                using var bitmap = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.FillRectangle(brush, new Rectangle(0, 0, Size, Size));
                }

                var coverage = new float[Size * Size];
                var key = new char[Size * Size];
                for (var i = 0; i < coverage.Length; i++)
                {
                    var value = 1f - bitmap.GetPixel(i % Size, i / Size).R / 255f;
                    coverage[i] = value;
                    key[i] = (char)('a' + (int)Math.Round(value * 25));
                }

                if (seen.Add(new string(key)))
                {
                    list.Add((style, coverage));
                }
            }

            _styles = list;
            return list;
        }
    }
}
