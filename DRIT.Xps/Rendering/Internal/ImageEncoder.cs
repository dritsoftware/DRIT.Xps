using System;
using System.IO;
using DRIT.Drawing.Imaging;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>Encodes the rendered bitmap in the requested format.</summary>
internal static class ImageEncoder
{
    /// <summary>True for the formats that keep an alpha channel: the others are always rendered on white.</summary>
    internal static bool HasAlpha(XpsImageSaveFormat format) => format == XpsImageSaveFormat.Png || format == XpsImageSaveFormat.Tiff || IsVector(format);

    /// <summary>True for SVG and EMF: the page is recorded as drawing commands and written, not drawn on a bitmap.</summary>
    internal static bool IsVector(XpsImageSaveFormat format) => format == XpsImageSaveFormat.Svg || format == XpsImageSaveFormat.Emf || format == XpsImageSaveFormat.Wmf;

    internal static void Save(Bitmap bitmap, Stream stream, XpsImageSaveFormat format, int jpegQuality)
    {
        switch (format)
        {
            case XpsImageSaveFormat.Jpeg:
            {
                var quality = Math.Min(100, Math.Max(1, jpegQuality));
                using var parameters = new EncoderParameters(1);
                parameters.Param[0] = new EncoderParameter(Encoder.Quality, quality);
                bitmap.Save(stream, ImageFormat.Jpeg, parameters);
                break;
            }

            case XpsImageSaveFormat.Tiff:
                bitmap.Save(stream, ImageFormat.Tiff);
                break;

            case XpsImageSaveFormat.Bmp:
                bitmap.Save(stream, ImageFormat.Bmp);
                break;

            case XpsImageSaveFormat.Gif:
                bitmap.Save(stream, ImageFormat.Gif);
                break;

            default:
                bitmap.Save(stream, ImageFormat.Png);
                break;
        }
    }

    internal static string DefaultExtension(XpsImageSaveFormat format) => format switch
    {
        XpsImageSaveFormat.Jpeg => ".jpg",
        XpsImageSaveFormat.Tiff => ".tiff",
        XpsImageSaveFormat.Bmp => ".bmp",
        XpsImageSaveFormat.Gif => ".gif",
        XpsImageSaveFormat.Svg => ".svg",
        XpsImageSaveFormat.Emf => ".emf",
        XpsImageSaveFormat.Wmf => ".wmf",
        _ => ".png",
    };
}
