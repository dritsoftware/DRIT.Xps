namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Color space in which gradient color stop interpolation is performed.
/// Maps to XSD type <c>ST_ColorInterpolationMode</c>.
/// </summary>
public enum XpsColorInterpolationMode
{
    /// <summary>
    /// Interpolation is performed in linearised scRGB color space.
    /// </summary>
    ScRgbLinearInterpolation,

    /// <summary>
    /// Interpolation is performed in sRGB color space.
    /// XPS default.
    /// </summary>
    SRgbLinearInterpolation,
}
