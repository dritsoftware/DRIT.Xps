using System;
using DRIT.Drawing.Colors;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>Turns XPS colours into <c>DRIT.Drawing</c> colours.</summary>
internal static class ColorConverter
{
    /// <summary>A colour in the two forms an interpolation can need: sRGB (each channel clamped to 0..1) and linear (scRGB: not clamped), with the alpha.</summary>
    internal readonly struct Resolved
    {
        internal Resolved(float a, float r, float g, float b, float linearR, float linearG, float linearB)
        {
            A = a;
            R = r;
            G = g;
            B = b;
            LinearR = linearR;
            LinearG = linearG;
            LinearB = linearB;
        }

        internal float A { get; }

        internal float R { get; }

        internal float G { get; }

        internal float B { get; }

        internal float LinearR { get; }

        internal float LinearG { get; }

        internal float LinearB { get; }
    }

    /// <summary>
    /// The colour as sRGB and linear values. A context colour (one that names a colour profile) is not converted through the profile: its channels are taken for
    /// what the profile's data space is (gray, RGB as sRGB, CMYK by the naive formula; a profile that is missing or of another space is judged by the number of
    /// channels), and <paramref name="approximated"/> says so. False when nothing sensible can be made of it.
    /// </summary>
    internal static bool TryResolve(XpsColor color, ColorProfiles? profiles, XpsFixedPage? page, out Resolved resolved, out bool approximated)
    {
        resolved = default;
        approximated = false;
        float r, g, b, lr, lg, lb;
        switch (color.ColorSpace)
        {
            case XpsColorSpace.SRgb:
                r = Clamp01(color.R);
                g = Clamp01(color.G);
                b = Clamp01(color.B);
                lr = SrgbToLinear(r);
                lg = SrgbToLinear(g);
                lb = SrgbToLinear(b);
                break;
            case XpsColorSpace.ScRgb:
                lr = float.IsNaN(color.R) ? 0f : color.R;
                lg = float.IsNaN(color.G) ? 0f : color.G;
                lb = float.IsNaN(color.B) ? 0f : color.B;
                r = ScRgbToSrgb(lr);
                g = ScRgbToSrgb(lg);
                b = ScRgbToSrgb(lb);
                break;
            default:
                var channels = color.Channels;
                if (channels is null || channels.Count == 0)
                {
                    return false;
                }

                var space = profiles is not null && page is not null ? profiles.SpaceOf(color.ProfileUri, page) : ProfileSpace.Unknown;
                if (space == ProfileSpace.Unknown)
                {
                    space = channels.Count == 1 ? ProfileSpace.Gray : channels.Count == 3 ? ProfileSpace.Rgb : channels.Count == 4 ? ProfileSpace.Cmyk : ProfileSpace.Unknown;
                }

                var expected = space == ProfileSpace.Gray ? 1 : space == ProfileSpace.Rgb ? 3 : space == ProfileSpace.Cmyk ? 4 : -1;
                if (expected < 0 || channels.Count < expected)
                {
                    return false;
                }

                switch (space)
                {
                    case ProfileSpace.Gray:
                        r = g = b = Clamp01(channels[0]);
                        break;
                    case ProfileSpace.Rgb:
                        r = Clamp01(channels[0]);
                        g = Clamp01(channels[1]);
                        b = Clamp01(channels[2]);
                        break;
                    default:
                        CmykToSrgb(Clamp01(channels[0]), Clamp01(channels[1]), Clamp01(channels[2]), Clamp01(channels[3]), out r, out g, out b);
                        break;
                }

                lr = SrgbToLinear(r);
                lg = SrgbToLinear(g);
                lb = SrgbToLinear(b);
                approximated = true;
                break;
        }

        resolved = new Resolved(Clamp01(color.A), r, g, b, lr, lg, lb);
        return true;
    }

    /// <summary>The colour with its alpha multiplied by <paramref name="opacity"/> (0 to 1: the opacity of the brush, the elements and canvases around it); see <see cref="TryResolve"/>.</summary>
    internal static bool TryConvert(XpsColor color, double opacity, ColorProfiles? profiles, XpsFixedPage? page, out Color result, out bool approximated)
    {
        result = default;
        if (!TryResolve(color, profiles, page, out var resolved, out approximated))
        {
            return false;
        }

        var alpha = resolved.A * Clamp01(opacity);
        result = Color.FromArgb(ToByte(alpha), ToByte(resolved.R), ToByte(resolved.G), ToByte(resolved.B));
        return true;
    }

    /// <summary>As the other overload, for colours that are not context colours.</summary>
    internal static bool TryConvert(XpsColor color, double opacity, out Color result) => TryConvert(color, opacity, null, null, out result, out _);

    // The sRGB colours of the 16 combinations of full and no ink (index = c * 8 + m * 4 + y * 2 + k), measured by rendering ContextColor fills that use a US Web
    // Coated SWOP profile (RSWOP.icm) with MuPDF's colour management: white, K, Y, ..., CMYK. A plain 1 - c formula gives (0, 255, 255) for cyan where the profile
    // gives (0, 173, 239), and a gray 128 for 50% of every ink where the profile gives a warm gray of about (143, 128, 124).
    private static readonly byte[] CmykCorners =
    {
        255, 255, 255,   34, 31, 31,   255, 241, 0,   27, 25, 0,
        236, 0, 139,   35, 0, 0,   237, 28, 36,   34, 0, 0,
        0, 173, 239,   0, 14, 35,   0, 165, 80,   0, 18, 0,
        46, 48, 146,   0, 0, 1,   54, 54, 57,   0, 0, 0,
    };

    /// <summary>
    /// CMYK to sRGB as a multilinear blend of the colours of the 16 corners of the ink cube (what a two-node colour table of a typical SWOP profile would do): within a
    /// few levels at full inks and about 10 levels off on average across the cube, against 25 for the plain formula. It is not a colour-managed conversion.
    /// </summary>
    internal static void CmykToSrgb(float c, float m, float y, float k, out float r, out float g, out float b)
    {
        float sr = 0, sg = 0, sb = 0;
        for (var i = 0; i < 16; i++)
        {
            var weight = ((i & 8) != 0 ? c : 1f - c) * ((i & 4) != 0 ? m : 1f - m) * ((i & 2) != 0 ? y : 1f - y) * ((i & 1) != 0 ? k : 1f - k);
            if (weight <= 0f)
            {
                continue;
            }

            sr += weight * CmykCorners[i * 3];
            sg += weight * CmykCorners[i * 3 + 1];
            sb += weight * CmykCorners[i * 3 + 2];
        }

        r = Clamp01(sr / 255f);
        g = Clamp01(sg / 255f);
        b = Clamp01(sb / 255f);
    }

    internal static float SrgbToLinear(float srgb)
    {
        if (float.IsNaN(srgb) || srgb <= 0f)
        {
            return 0f;
        }

        return srgb <= 0.04045f ? srgb / 12.92f : (float)Math.Pow((srgb + 0.055) / 1.055, 2.4);
    }

    private static float Clamp01(float value) => float.IsNaN(value) ? 0f : value < 0f ? 0f : value > 1f ? 1f : value;

    internal static float ScRgbToSrgb(float linear)
    {
        if (float.IsNaN(linear) || linear <= 0f)
        {
            return 0f;
        }

        if (linear >= 1f)
        {
            return 1f;
        }

        return linear <= 0.0031308f ? 12.92f * linear : (float)(1.055 * Math.Pow(linear, 1.0 / 2.4) - 0.055);
    }

    private static double Clamp01(double value) => double.IsNaN(value) ? 0 : value < 0 ? 0 : value > 1 ? 1 : value;

    private static byte ToByte(double channel)
    {
        if (double.IsNaN(channel)) return 0;
        var scaled = Math.Round(channel * 255.0, MidpointRounding.AwayFromZero);
        return (byte)(scaled < 0 ? 0 : scaled > 255 ? 255 : scaled);
    }
}
