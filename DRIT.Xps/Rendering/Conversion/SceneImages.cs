using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using DRIT.Drawing;
using DRIT.Drawing.Brushes;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Rendering.Internal;

namespace DRIT.Xps.Rendering.Conversion;

/// <summary>A resource of the page that is being written (an image, a font): the part name, its content type and its bytes.</summary>
internal sealed class SceneResourcePart
{
    internal SceneResourcePart(string partName, string contentType, byte[] data)
    {
        PartName = partName;
        ContentType = contentType;
        Data = data;
    }

    internal string PartName { get; }

    internal string ContentType { get; }

    internal byte[] Data { get; }
}

/// <summary>
/// The images of a scene as resource parts of an XPS page. An image is a PNG (the pixels are kept, with their alpha); the colour adjustments of an <see cref="ImageAttributes"/> are
/// baked into the pixels, and the same pixels are written once however often they are drawn.
/// The PNG has no resolution, so that a reader takes 96 dpi, and a pixel of the image is a unit of the viewbox of its brush.
/// </summary>
internal sealed class SceneImages
{
    // the XPS renderer does not decode images with more pixels
    private const long MaxPixels = 64L * 1024 * 1024;
    private const int MaxSide = 30000;

    private readonly List<SceneResourcePart> _parts = new();
    private readonly Dictionary<string, Entry> _byHash = new(StringComparer.Ordinal);
    private readonly Dictionary<(Image, ImageAttributes?), Entry?> _byReference = new(new ReferencePair());

    internal IReadOnlyList<SceneResourcePart> Parts => _parts;

    internal sealed class Entry
    {
        internal Entry(string partName, int width, int height)
        {
            PartName = partName;
            Width = width;
            Height = height;
        }

        internal string PartName { get; }

        /// <summary>How the page refers to the part: relative to the page, as the OpenXPS rules ask (and as XPS allows).</summary>
        internal string Source => "../../.." + PartName;

        internal int Width { get; }

        internal int Height { get; }
    }

    private sealed class ReferencePair : IEqualityComparer<(Image, ImageAttributes?)>
    {
        public bool Equals((Image, ImageAttributes?) x, (Image, ImageAttributes?) y) => ReferenceEquals(x.Item1, y.Item1) && ReferenceEquals(x.Item2, y.Item2);

        public int GetHashCode((Image, ImageAttributes?) value) =>
            System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value.Item1) * 31 + (value.Item2 is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value.Item2));
    }

    /// <summary>The part of the pixels of an image (with the colour adjustments), or null when it cannot be written (and the log says so).</summary>
    internal Entry? Get(Image image, ImageAttributes? attributes, ConversionLog log)
    {
        if (_byReference.TryGetValue((image, attributes), out var known))
        {
            if (known is null)
            {
                log.Add(XpsConversionDiagnosticCodes.ImageNotWritten);
            }

            return known;
        }

        var entry = Create(image, attributes, log);
        _byReference[(image, attributes)] = entry;
        return entry;
    }

    private Entry? Create(Image image, ImageAttributes? attributes, ConversionLog log)
    {
        try
        {
            if (image.Width <= 0 || image.Height <= 0 || image.Width > MaxSide || image.Height > MaxSide || (long)image.Width * image.Height > MaxPixels)
            {
                log.Add(XpsConversionDiagnosticCodes.ImageNotWritten);
                return null;
            }

            var owned = new List<IDisposable>();
            try
            {
                var bitmap = image as Bitmap;
                if (bitmap is null)
                {
                    bitmap = new Bitmap(image);
                    owned.Add(bitmap);
                }

                if (attributes is not null)
                {
                    var adjusted = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb);
                    owned.Add(adjusted);
                    using (var graphics = Graphics.FromImage(adjusted))
                    {
                        graphics.DrawImage(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height), new Rectangle(0, 0, bitmap.Width, bitmap.Height), GraphicsUnit.Pixel, attributes);
                    }

                    bitmap = adjusted;
                }

                using var stream = new MemoryStream();
                bitmap.Save(stream, ImageFormat.Png);
                var png = WithoutResolution(stream.ToArray());
                var hash = Convert.ToBase64String(Hash(png));
                if (!_byHash.TryGetValue(hash, out var entry))
                {
                    var partName = "/Resources/Images/" + (_parts.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png";
                    _parts.Add(new SceneResourcePart(partName, "image/png", png));
                    entry = new Entry(partName, bitmap.Width, bitmap.Height);
                    _byHash[hash] = entry;
                }

                return entry;
            }
            finally
            {
                foreach (var item in owned)
                {
                    item.Dispose();
                }
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or InvalidDataException or NotSupportedException or OutOfMemoryException or IOException)
        {
            log.Add(XpsConversionDiagnosticCodes.ImageNotWritten, exception.Message);
            return null;
        }
    }

    private static byte[] Hash(byte[] data)
    {
        using var sha = SHA256.Create();
        return sha.ComputeHash(data);
    }

    /// <summary>The PNG without the chunk of its resolution (a reader takes 96 dpi, the resolution of XPS units).</summary>
    internal static byte[] WithoutResolution(byte[] png)
    {
        const int signature = 8;
        var position = signature;
        while (position + 12 <= png.Length)
        {
            var length = (png[position] << 24) | (png[position + 1] << 16) | (png[position + 2] << 8) | png[position + 3];
            if (length < 0 || position + 12L + length > png.Length)
            {
                return png;
            }

            if (png[position + 4] == (byte)'I' && png[position + 5] == (byte)'D' && png[position + 6] == (byte)'A' && png[position + 7] == (byte)'T')
            {
                return png;
            }

            if (png[position + 4] == (byte)'p' && png[position + 5] == (byte)'H' && png[position + 6] == (byte)'Y' && png[position + 7] == (byte)'s')
            {
                var size = 12 + length;
                var result = new byte[png.Length - size];
                Buffer.BlockCopy(png, 0, result, 0, position);
                Buffer.BlockCopy(png, position + size, result, position, png.Length - position - size);
                return result;
            }

            position += 12 + length;
        }

        return png;
    }

    private readonly Dictionary<(HatchStyle, int, int), Entry?> _hatches = new();

    /// <summary>The tile of a hatch brush, 8 x 8 pixels drawn by the library (null, and logged, when it cannot be made).</summary>
    internal Entry? Hatch(HatchBrush brush, ConversionLog log)
    {
        var key = (brush.HatchStyle, brush.ForegroundColor.ToArgb(), brush.BackgroundColor.ToArgb());
        if (_hatches.TryGetValue(key, out var known))
        {
            return known;
        }

        Entry? entry = null;
        try
        {
            using var tile = new Bitmap(8, 8, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(tile))
            {
                graphics.FillRectangle(brush, new Rectangle(0, 0, 8, 8));
            }

            entry = Get(tile, null, log);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            log.Add(XpsConversionDiagnosticCodes.ImageNotWritten, exception.Message);
        }

        _hatches[key] = entry;
        return entry;
    }

    /// <summary>The brush of a texture brush: the image of one tile at one pixel for each unit of the space of the brush, repeated as its wrap mode says.</summary>
    internal XpsBrush? Texture(TextureBrush brush, ConversionLog log)
    {
        Image image;
        try
        {
            image = brush.Image;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or ObjectDisposedException)
        {
            return null;
        }

        var entry = Get(image, null, log);
        if (entry is null)
        {
            return null;
        }

        var tile = brush.WrapMode switch
        {
            WrapMode.Tile => XpsTileMode.Tile,
            WrapMode.TileFlipX => XpsTileMode.FlipX,
            WrapMode.TileFlipY => XpsTileMode.FlipY,
            WrapMode.TileFlipXY => XpsTileMode.FlipXY,
            _ => XpsTileMode.None,
        };

        if (brush.WrapMode == WrapMode.Clamp)
        {
            log.Add(XpsConversionDiagnosticCodes.BrushApproximated, "A texture brush that clamps was written as one tile.");
        }

        var matrix = Affine.From(brush.Transform);
        var rect = new XpsRect(0, 0, entry.Width, entry.Height);
        return new XpsImageBrush
        {
            ImageSource = entry.Source,
            Viewport = rect,
            Viewbox = rect,
            TileMode = tile,
            Transform = matrix.IsUsable && !(matrix.M11 == 1 && matrix.M12 == 0 && matrix.M21 == 0 && matrix.M22 == 1 && matrix.Dx == 0 && matrix.Dy == 0)
                ? new XpsMatrixTransform { Matrix = new XpsMatrix(matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.Dx, matrix.Dy) }
                : null,
        };
    }
}
