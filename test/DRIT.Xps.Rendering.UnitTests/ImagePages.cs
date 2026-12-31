using DRIT.Drawing.Colors;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>Pages with image brushes and the images to put in them (made with the encoders of <c>DRIT.Drawing</c>).</summary>
internal static class ImagePages
{
    internal const string DefaultPart = "/Resources/Images/test.png";

    internal static readonly Color Red = Color.FromArgb(255, 255, 0, 0);
    internal static readonly Color Green = Color.FromArgb(255, 0, 160, 0);
    internal static readonly Color Blue = Color.FromArgb(255, 0, 0, 255);
    internal static readonly Color Yellow = Color.FromArgb(255, 255, 255, 0);

    /// <summary>An image of <paramref name="width"/> x <paramref name="height"/> pixels, encoded as <paramref name="format"/>.</summary>
    internal static byte[] Image(int width, int height, Func<int, int, Color> pixel, ImageFormat? format = null)
    {
        using var bitmap = new Bitmap(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, pixel(x, y));
            }
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, format ?? ImageFormat.Png);
        return stream.ToArray();
    }

    /// <summary>The 2 x 2 image with red and green on top, blue and yellow below.</summary>
    internal static byte[] FourColours(ImageFormat? format = null) => Image(2, 2, (x, y) => (x, y) switch
    {
        (0, 0) => Red,
        (1, 0) => Green,
        (0, 1) => Blue,
        _ => Yellow,
    }, format);

    /// <summary>The same PNG with another resolution in its pHYs chunk (pixels per inch).</summary>
    internal static byte[] WithPngDpi(byte[] png, double dpi)
    {
        var copy = (byte[])png.Clone();
        var ppm = (uint)Math.Round(dpi / 0.0254);
        for (var i = 8; i + 12 <= copy.Length;)
        {
            var length = (int)((uint)copy[i] << 24 | (uint)copy[i + 1] << 16 | (uint)copy[i + 2] << 8 | copy[i + 3]);
            var type = System.Text.Encoding.ASCII.GetString(copy, i + 4, 4);
            if (type == "pHYs")
            {
                for (var k = 0; k < 2; k++)
                {
                    copy[i + 8 + k * 4] = (byte)(ppm >> 24);
                    copy[i + 9 + k * 4] = (byte)(ppm >> 16);
                    copy[i + 10 + k * 4] = (byte)(ppm >> 8);
                    copy[i + 11 + k * 4] = (byte)ppm;
                }

                var crc = Crc32(copy, i + 4, 4 + length);
                copy[i + 8 + length] = (byte)(crc >> 24);
                copy[i + 9 + length] = (byte)(crc >> 16);
                copy[i + 10 + length] = (byte)(crc >> 8);
                copy[i + 11 + length] = (byte)crc;
                return copy;
            }

            i += 12 + length;
        }

        throw new InvalidOperationException("the encoder wrote no pHYs chunk");
    }

    /// <summary>The same TIFF with another value in its Compression tag (the data is left as it is: for a test of what a decoder says about a compression it does not have).</summary>
    internal static byte[] WithTiffCompression(byte[] tiff, int compression)
    {
        var copy = (byte[])tiff.Clone();
        var little = copy[0] == (byte)'I';
        int U16(int o) => little ? copy[o] | copy[o + 1] << 8 : copy[o] << 8 | copy[o + 1];
        var ifd = little ? copy[4] | copy[5] << 8 | copy[6] << 16 | copy[7] << 24 : copy[4] << 24 | copy[5] << 16 | copy[6] << 8 | copy[7];
        var count = U16(ifd);
        for (var i = 0; i < count; i++)
        {
            var entry = ifd + 2 + i * 12;
            if (U16(entry) == 259)
            {
                copy[entry + 8] = (byte)(little ? compression : compression >> 8);
                copy[entry + 9] = (byte)(little ? compression >> 8 : compression);
                return copy;
            }
        }

        throw new InvalidOperationException("the TIFF has no Compression tag");
    }

    private static uint Crc32(byte[] data, int offset, int count)
    {
        var crc = 0xFFFFFFFFu;
        for (var i = offset; i < offset + count; i++)
        {
            crc ^= data[i];
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }

    /// <summary>The markup of an image brush with all units absolute.</summary>
    internal static string Brush(string viewbox, string viewport, string mode = "None", string source = DefaultPart, string attributes = "") =>
        "<ImageBrush ImageSource=\"" + source + "\" Viewbox=\"" + viewbox + "\" ViewboxUnits=\"Absolute\" Viewport=\"" + viewport + "\" ViewportUnits=\"Absolute\" TileMode=\"" + mode + "\" " + attributes + "/>";

    internal static string RectData(double x, double y, double w, double h) =>
        "M " + TextPages.Number(x) + "," + TextPages.Number(y) + " L " + TextPages.Number(x + w) + "," + TextPages.Number(y) + " L " + TextPages.Number(x + w) + "," + TextPages.Number(y + h)
        + " L " + TextPages.Number(x) + "," + TextPages.Number(y + h) + " Z";

    /// <summary>A path of the given geometry filled with the brush markup.</summary>
    internal static string Filled(string data, string brush, string attributes = "") =>
        "<Path Data=\"" + data + "\" " + attributes + "><Path.Fill>" + brush + "</Path.Fill></Path>";

    /// <summary>A page with the body and the given parts (by default the 2 x 2 image under <see cref="DefaultPart"/>).</summary>
    internal static XpsPackage Page(string body, double width = 100, double height = 50, params (string Part, byte[] Bytes, string ContentType)[] parts)
    {
        var package = PackageFromXml(PageXml(body, width, height), width, height);
        var page = package.Documents[0].Pages[0];
        if (parts.Length == 0)
        {
            AddResource(package, page, DefaultPart, "image/png", FourColours());
        }

        foreach (var (part, bytes, type) in parts)
        {
            AddResource(package, page, part, type, bytes);
        }

        return package;
    }

    internal static Rendered Render(string body, double width = 100, double height = 50, params (string Part, byte[] Bytes, string ContentType)[] parts) =>
        Rendered.Page(Page(body, width, height, parts), (int)width);

    /// <summary>The colour of a pixel as r, g, b with the alpha ignored (pages are drawn on white).</summary>
    internal static (int R, int G, int B) Rgb(Rendered r, int x, int y)
    {
        var c = r.At(x, y);
        return (c.R, c.G, c.B);
    }
}
