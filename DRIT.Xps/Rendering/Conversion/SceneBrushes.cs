using System;
using System.Collections.Generic;
using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Geometry;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Rendering.Internal;

namespace DRIT.Xps.Rendering.Conversion;

/// <summary>
/// Turns the brushes of a scene into XPS brushes: a solid colour is a solid colour; linear, radial and path gradients are gradient brushes (blend factors and colour blends become stops, the wrap mode the spread);
/// a hatch is an image brush of its tile of 8 x 8 device pixels; a texture is an image brush of its tile.
/// </summary>
internal sealed class SceneBrushes
{
    private readonly SceneImages _images;
    private readonly ConversionLog _log;
    private readonly double _unitX;
    private readonly double _unitY;

    /// <summary>The device pixel where the cell (0, 0) of a hatch is (the rendering origin of the scene at this point of the commands).</summary>
    internal Point RenderingOrigin { get; set; }

    internal SceneBrushes(SceneImages images, ConversionLog log, double unitX, double unitY)
    {
        _images = images;
        _log = log;
        _unitX = unitX;
        _unitY = unitY;
    }

    /// <summary>
    /// The brush for paths whose coordinates reach XPS units by <paramref name="total"/> (a brush has the coordinates of the path it paints), or null when it paints nothing (a fully transparent colour).
    /// </summary>
    internal XpsBrush? Map(Brush brush, Affine total)
    {
        switch (brush)
        {
            case SolidBrush solid:
                return Solid(solid.Color);
            case TextureBrush texture:
                return _images.Texture(texture, _log) ?? Fallback(brush);
            case LinearGradientBrush linear:
                return Linear(linear) ?? Fallback(brush);
            case RadialGradientBrush radial:
                return Radial(radial) ?? Fallback(brush);
            case PathGradientBrush path:
                return PathGradient(path) ?? Fallback(brush);
            case HatchBrush hatch:
                return Hatch(hatch, total) ?? Fallback(brush);
            default:
                return Fallback(brush);
        }
    }

    private static XpsBrush? Solid(Color color) =>
        color.A == 0 ? null : new XpsSolidColorBrush { Color = XpsColor.FromArgb(color.A, color.R, color.G, color.B) };

    private XpsBrush? Fallback(Brush brush)
    {
        _log.Add(XpsConversionDiagnosticCodes.BrushApproximated);
        return Solid(Approximate(brush));
    }

    // ---- gradients ----------------------------------------------------------------------------------------------------------------------

    private static XpsSpreadMethod Spread(WrapMode mode) => mode switch
    {
        WrapMode.Clamp => XpsSpreadMethod.Pad,
        WrapMode.Tile => XpsSpreadMethod.Repeat,
        _ => XpsSpreadMethod.Reflect,
    };

    private static XpsMatrixTransform? Transform(Matrix matrix)
    {
        var m = Affine.From(matrix);
        if (!m.IsUsable || (m.M11 == 1 && m.M12 == 0 && m.M21 == 0 && m.M22 == 1 && m.Dx == 0 && m.Dy == 0))
        {
            return null;
        }

        return new XpsMatrixTransform { Matrix = new XpsMatrix(m.M11, m.M12, m.M21, m.M22, m.Dx, m.Dy) };
    }

    private static bool Finite(params float[] values)
    {
        foreach (var value in values)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AddStops(XpsGradientBrush brush, Color[]? colors, float[]? positions)
    {
        if (colors is null || positions is null || colors.Length < 2 || colors.Length != positions.Length)
        {
            return false;
        }

        var previous = 0.0;
        for (var i = 0; i < colors.Length; i++)
        {
            var offset = Math.Min(1.0, Math.Max(previous, Math.Min(1.0, Math.Max(0.0, positions[i]))));
            previous = offset;
            brush.GradientStops.Add(new XpsGradientStop { Color = XpsColor.FromArgb(colors[i].A, colors[i].R, colors[i].G, colors[i].B), Offset = offset });
        }

        return true;
    }

    // the colours of a blend of factors between two colours: a stop at each position of the blend
    private static bool AddBlendStops(XpsGradientBrush brush, Color from, Color to, Blend blend, bool light = false)
    {
        var factors = blend.Factors;
        var positions = blend.Positions;
        if (factors is null || positions is null || factors.Length < 2 || factors.Length != positions.Length)
        {
            return false;
        }

        var colors = new Color[factors.Length];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = light ? LerpAsLight(from, to, factors[i]) : Lerp(from, to, factors[i]);
        }

        return AddStops(brush, colors, positions);
    }

    private XpsBrush? Linear(LinearGradientBrush source)
    {
        var start = source.Point1;
        var end = source.Point2;
        if (!Finite(start.X, start.Y, end.X, end.Y) || (start.X == end.X && start.Y == end.Y))
        {
            return null;
        }

        var brush = new XpsLinearGradientBrush
        {
            StartPoint = new XpsPoint(start.X, start.Y),
            EndPoint = new XpsPoint(end.X, end.Y),
            SpreadMethod = Spread(source.WrapMode),
            MappingMode = XpsBrushMappingMode.Absolute,
            ColorInterpolationMode = source.GammaCorrection ? XpsColorInterpolationMode.ScRgbLinearInterpolation : XpsColorInterpolationMode.SRgbLinearInterpolation,
            Transform = Transform(source.Transform),
        };
        var colors = source.LinearColors;
        var ok = source.Blend is { } blend
            ? AddBlendStops(brush, colors[0], colors[1], blend, source.GammaCorrection)
            : AddStops(brush, source.InterpolationColors.Colors, source.InterpolationColors.Positions);
        return ok ? brush : null;
    }

    private XpsBrush? Radial(RadialGradientBrush source)
    {
        var center = source.Center;
        var origin = source.GradientOrigin;
        if (!Finite(center.X, center.Y, origin.X, origin.Y, source.RadiusX, source.RadiusY) || !(source.RadiusX > 0) || !(source.RadiusY > 0))
        {
            return null;
        }

        var brush = new XpsRadialGradientBrush
        {
            Center = new XpsPoint(center.X, center.Y),
            GradientOrigin = new XpsPoint(origin.X, origin.Y),
            RadiusX = source.RadiusX,
            RadiusY = source.RadiusY,
            SpreadMethod = Spread(source.WrapMode),
            MappingMode = XpsBrushMappingMode.Absolute,
            Transform = Transform(source.Transform),
        };
        return AddStops(brush, source.InterpolationColors.Colors, source.InterpolationColors.Positions) ? brush : null;
    }

    // a path gradient is drawn the way the library draws it: from the colour of the centre to the colour of the edge over the ellipse of its bounds, with the focus inside it
    private XpsBrush? PathGradient(PathGradientBrush source)
    {
        var rect = source.Rectangle;
        var center = source.CenterPoint;
        var focus = source.FocusScales;
        var radiusX = rect.Width * 0.5f;
        var radiusY = rect.Height * 0.5f;
        if (!Finite(rect.X, rect.Y, rect.Width, rect.Height, center.X, center.Y, focus.X, focus.Y) || !(radiusX > 0) || !(radiusY > 0))
        {
            return null;
        }

        var inside = (focus.X != 0f || focus.Y != 0f) && focus.X * focus.X + focus.Y * focus.Y < 0.998f;
        var brush = new XpsRadialGradientBrush
        {
            Center = new XpsPoint(center.X, center.Y),
            GradientOrigin = inside ? new XpsPoint(center.X + focus.X * radiusX, center.Y + focus.Y * radiusY) : new XpsPoint(center.X, center.Y),
            RadiusX = radiusX,
            RadiusY = radiusY,
            SpreadMethod = source.WrapMode == WrapMode.Clamp ? XpsSpreadMethod.Pad : Spread(source.WrapMode),
            MappingMode = XpsBrushMappingMode.Absolute,
            Transform = Transform(source.Transform),
        };

        var blend = source.InterpolationColors;
        if (blend is not null && blend.Colors is { Length: > 0 })
        {
            return AddStops(brush, blend.Colors, blend.Positions) ? brush : null;
        }

        var edge = Average(source.SurroundColors);
        if (source.Blend is { } factors)
        {
            return AddBlendStops(brush, source.CenterColor, edge, factors) ? brush : null;
        }

        return AddStops(brush, new[] { source.CenterColor, edge }, new[] { 0f, 1f }) ? brush : null;
    }

    // ---- hatches ------------------------------------------------------------------------------------------------------------------------

    /// <summary>The tile of the hatch (8 x 8 device pixels, made by the library) as an image brush that repeats it; the brush keeps its size in device pixels whatever the transformation of the path is.</summary>
    private XpsBrush? Hatch(HatchBrush source, Affine total)
    {
        var entry = _images.Hatch(source, _log);
        if (entry is null)
        {
            return null;
        }

        // the brush space is the one of the path: the transformation that brings it back to the device pixels (one pixel is `unit` XPS units) is the inverse of the one of the path
        if (!total.TryInvert(out var inverse))
        {
            return null;
        }

        var matrix = Affine.Compose(Affine.Compose(Affine.Translation(RenderingOrigin.X, RenderingOrigin.Y), Affine.Scaling(_unitX, _unitY)), inverse);
        var rect = new XpsRect(0, 0, entry.Width, entry.Height);
        return new XpsImageBrush
        {
            ImageSource = entry.Source,
            Viewport = rect,
            Viewbox = rect,
            TileMode = XpsTileMode.Tile,
            Transform = new XpsMatrixTransform { Matrix = new XpsMatrix(matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.Dx, matrix.Dy) },
        };
    }

    // ---- colours ------------------------------------------------------------------------------------------------------------------------

    private static Color Approximate(Brush brush)
    {
        switch (brush)
        {
            case HatchBrush hatch:
                return Average(hatch.ForegroundColor, hatch.BackgroundColor);
            case LinearGradientBrush linear:
                return Average(linear.LinearColors);
            case RadialGradientBrush radial:
                return Average(radial.InterpolationColors.Colors);
            case PathGradientBrush path:
            {
                var colors = new List<Color> { path.CenterColor };
                colors.AddRange(path.SurroundColors);
                return Average(colors.ToArray());
            }

            default:
                return Color.FromArgb(255, 128, 128, 128);
        }
    }

    private static Color Lerp(Color from, Color to, float t)
    {
        t = Math.Max(0f, Math.Min(1f, t));
        int Mix(int a, int b) => (int)Math.Round(a + (b - a) * (double)t);
        return Color.FromArgb(Mix(from.A, to.A), Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B));
    }

    // a gradient with gamma correction mixes its colours as light (a gamma of 2.2), which the stops of a blend of factors have to say themselves
    private static Color LerpAsLight(Color from, Color to, float t)
    {
        t = Math.Max(0f, Math.Min(1f, t));
        int Mix(int a, int b)
        {
            var x = Math.Pow(a / 255.0, 2.2);
            var y = Math.Pow(b / 255.0, 2.2);
            return (int)Math.Max(0, Math.Min(255, Math.Round(Math.Pow(x + (y - x) * t, 1.0 / 2.2) * 255.0)));
        }

        return Color.FromArgb((int)Math.Round(from.A + (to.A - from.A) * (double)t), Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B));
    }

    private static Color Average(params Color[] colors)
    {
        if (colors.Length == 0)
        {
            return Color.FromArgb(255, 128, 128, 128);
        }

        long a = 0, r = 0, g = 0, b = 0;
        foreach (var c in colors)
        {
            a += c.A;
            r += c.R;
            g += c.G;
            b += c.B;
        }

        var n = colors.Length;
        return Color.FromArgb((int)(a / n), (int)(r / n), (int)(g / n), (int)(b / n));
    }
}
