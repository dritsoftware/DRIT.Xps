using System;
using System.Globalization;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Color space used when representing an <see cref="XpsColor"/>.
/// </summary>
public enum XpsColorSpace
{
    /// <summary>Standard sRGB (hex form: <c>#AARRGGBB</c> or <c>#RRGGBB</c>).</summary>
    SRgb,

    /// <summary>Linear scRGB (string form: <c>sc#a,r,g,b</c> or <c>sc#r,g,b</c>).</summary>
    ScRgb,

    /// <summary>
    /// A colour in an ICC profile (string form: <c>ContextColor ProfileURI Alpha,Chan0,...,ChanN</c>); see
    /// <see cref="XpsColor.ProfileUri"/> and <see cref="XpsColor.Channels"/>.
    /// </summary>
    Context,
}

/// <summary>
/// Immutable representation of an XPS color value.
/// Supports both sRGB (hex) and scRGB (<c>sc#</c>) forms per XSD type <c>ST_Color</c>.
/// Channel values are stored as <see cref="float"/>:
/// <list type="bullet">
///   <item><description>sRGB channels: [0.0, 1.0]</description></item>
///   <item><description>scRGB channels: can exceed [0.0, 1.0] for HDR values; alpha is always clamped to [0.0, 1.0]</description></item>
/// </list>
/// </summary>
public readonly struct XpsColor : IEquatable<XpsColor>
{
    /// <summary>Alpha channel (0 = transparent, 1 = opaque).</summary>
    public float A { get; }

    /// <summary>Red channel.</summary>
    public float R { get; }

    /// <summary>Green channel.</summary>
    public float G { get; }

    /// <summary>Blue channel.</summary>
    public float B { get; }

    /// <summary>For a <see cref="XpsColorSpace.Context"/> colour: the part name of the ICC profile; otherwise <c>null</c>.</summary>
    public string? ProfileUri { get; }

    /// <summary>For a <see cref="XpsColorSpace.Context"/> colour: the channel values in the profile's colour space; otherwise <c>null</c>.</summary>
    public System.Collections.Generic.IReadOnlyList<float>? Channels { get; }

    /// <summary>Color space the channel values are defined in.</summary>
    public XpsColorSpace ColorSpace { get; }

    /// <summary>Opaque black in sRGB.</summary>
    public static XpsColor Black { get; } = FromSRgb(1f, 0f, 0f, 0f);

    private XpsColor(float a, float r, float g, float b, XpsColorSpace colorSpace, string? profileUri = null, float[]? channels = null)
    {
        A = a; R = r; G = g; B = b; ColorSpace = colorSpace; ProfileUri = profileUri; Channels = channels;
    }

    /// <summary>A colour given in the colour space of an ICC profile (<c>ContextColor</c>).</summary>
    public static XpsColor FromContext(string profileUri, float alpha, System.Collections.Generic.IEnumerable<float> channels)
    {
        if (string.IsNullOrWhiteSpace(profileUri))
        {
            throw new ArgumentException("A profile part name is required.", nameof(profileUri));
        }

        return new(global::DRIT.Xps.XpsCompatibility.Clamp(alpha, 0f, 1f), 0f, 0f, 0f, XpsColorSpace.Context, profileUri,
            System.Linq.Enumerable.ToArray(channels));
    }

    /// <summary>
    /// Creates an sRGB color with explicit alpha channel (channels in [0.0, 1.0]).
    /// </summary>
    public static XpsColor FromSRgb(float a, float r, float g, float b) =>
        new(a, r, g, b, XpsColorSpace.SRgb);

    /// <summary>
    /// Creates an scRGB color (channels may exceed [0.0, 1.0] for HDR).
    /// Alpha is clamped to [0.0, 1.0].
    /// </summary>
    public static XpsColor FromScRgb(float a, float r, float g, float b) =>
        new(global::DRIT.Xps.XpsCompatibility.Clamp(a, 0f, 1f), r, g, b, XpsColorSpace.ScRgb);

    /// <summary>
    /// Creates an sRGB color from packed 8-bit ARGB integer components (0–255 per channel).
    /// </summary>
    public static XpsColor FromArgb(byte a, byte r, byte g, byte b) =>
        FromSRgb(a / 255f, r / 255f, g / 255f, b / 255f);

    /// <summary>True when the colour space, the channels and (for a context colour) the profile are equal to those of <paramref name="other"/>.</summary>
    public bool Equals(XpsColor other) =>
        A == other.A && R == other.R && G == other.G && B == other.B
        && ColorSpace == other.ColorSpace
        && string.Equals(ProfileUri, other.ProfileUri, StringComparison.Ordinal)
        && ((Channels is null && other.Channels is null)
            || (Channels is not null && other.Channels is not null && System.Linq.Enumerable.SequenceEqual(Channels, other.Channels)));

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is XpsColor c && Equals(c);
    /// <inheritdoc />
    public override int GetHashCode() => global::DRIT.Xps.XpsCompatibility.Hash(A, R, G, B, ColorSpace);
    /// <summary>Compares two values for equality.</summary>
    public static bool operator ==(XpsColor left, XpsColor right) => left.Equals(right);
    /// <summary>Compares two values for inequality.</summary>
    public static bool operator !=(XpsColor left, XpsColor right) => !left.Equals(right);

    /// <summary>The value as written in XPS markup (invariant culture, numbers that read back as the same value).</summary>
    public override string ToString()
    {
        switch (ColorSpace)
        {
            case XpsColorSpace.ScRgb:
                return "sc#" + string.Join(",", global::DRIT.Xps.XpsNumber.Format(A), global::DRIT.Xps.XpsNumber.Format(R),
                    global::DRIT.Xps.XpsNumber.Format(G), global::DRIT.Xps.XpsNumber.Format(B));
            case XpsColorSpace.Context:
                return "ContextColor " + ProfileUri + " " + global::DRIT.Xps.XpsNumber.Format(A)
                    + string.Concat(System.Linq.Enumerable.Select(Channels ?? Array.Empty<float>(), c => "," + global::DRIT.Xps.XpsNumber.Format(c)));
            default:
                // a channel outside 0..1 (or not a number) cannot be written as a two-digit hex value: it is clamped
                return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}{3:X2}", ToByte(A), ToByte(R), ToByte(G), ToByte(B));
        }
    }

    private static int ToByte(float channel) =>
        float.IsNaN(channel) ? 0 : (int)Math.Round(global::DRIT.Xps.XpsCompatibility.Clamp(channel, 0f, 1f) * 255);
}
