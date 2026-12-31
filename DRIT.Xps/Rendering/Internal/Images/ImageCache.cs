using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// The images of one package, decoded once through <c>DRIT.Drawing</c> (its codec registry decides which formats exist) with decode limits, and kept as
/// premultiplied pixels. An image that cannot be decoded is kept too (with its reason), so a page that uses a broken image a hundred times reports it once. The
/// decoded pixels that are kept are limited; when the limit is reached the cache is emptied (entries that a render is still using stay valid).
/// </summary>
internal sealed class ImageCache
{
    internal const long MaxCachedBytes = 512L * 1024 * 1024;

    /// <summary>The limits an image is decoded with: 64 megapixels (256 MB as pixels) and 30,000 pixels on a side.</summary>
    internal static readonly ImageDecodeLimits DecodeLimits = new(maxPixels: 64_000_000, maxDimension: 30_000, maxDecodedBytes: 512L * 1024 * 1024);

    private readonly XpsPackage _package;
    private readonly object _gate = new();
    private readonly Dictionary<string, ImageEntry> _byPart = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageEntry> _byReference = new(StringComparer.Ordinal);
    private long _bytes;

    internal ImageCache(XpsPackage package) => _package = package;

    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return _byPart.Count;
            }
        }
    }

    /// <summary>
    /// The image that <paramref name="imageSource"/> names (the value of <c>ImageSource</c>: a part reference, or <c>{ColorConvertedBitmap image profile}</c>, whose
    /// profile is ignored), as seen from <paramref name="page"/>; never <see langword="null"/>: check <see cref="ImageEntry.Problem"/>.
    /// </summary>
    internal ImageEntry Get(string imageSource, XpsFixedPage page)
    {
        var referenceKey = (page.PartUri ?? string.Empty) + "|" + imageSource;
        lock (_gate)
        {
            if (_byReference.TryGetValue(referenceKey, out var known))
            {
                return known;
            }

            var entry = Open(imageSource, page);
            _byReference[referenceKey] = entry;
            return entry;
        }
    }

    // the image reference inside a ColorConvertedBitmap, or the text as it is
    internal static string ReferenceOf(string imageSource, out bool hasProfile)
    {
        hasProfile = false;
        var text = imageSource.Trim();
        const string Prefix = "{ColorConvertedBitmap";
        if (text.StartsWith(Prefix, StringComparison.Ordinal) && text.EndsWith("}", StringComparison.Ordinal))
        {
            hasProfile = true;
            var parts = text.Substring(Prefix.Length, text.Length - Prefix.Length - 1).Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length > 0 ? parts[0] : string.Empty;
        }

        return text;
    }

    private ImageEntry Open(string imageSource, XpsFixedPage page)
    {
        var reference = ReferenceOf(imageSource, out var hasProfile);
        if (reference.Length == 0)
        {
            return ImageEntry.Failed("An image brush has no image reference.");
        }

        if (!_package.TryResolvePartName(reference, page, out var partName))
        {
            return ImageEntry.Failed("The image part '" + reference + "' is not in the package.");
        }

        if (_byPart.TryGetValue(partName, out var existing))
        {
            return existing;
        }

        ImageEntry entry;
        try
        {
            entry = Decode(partName, hasProfile);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            entry = ImageEntry.Failed("The image part '" + partName + "' could not be decoded (" + ex.GetType().Name + ": " + ex.Message + ").");
        }

        if (_bytes + entry.Size > MaxCachedBytes)
        {
            _byPart.Clear();
            _byReference.Clear();
            _bytes = 0;
        }

        _bytes += entry.Size;
        _byPart[partName] = entry;
        return entry;
    }

    private ImageEntry Decode(string partName, bool hasProfile)
    {
        var bytes = _package.UnknownParts[partName];
        using var source = new MemoryStream(bytes, writable: false);
        using var bitmap = new Bitmap(source, DecodeLimits);
        var width = bitmap.Width;
        var height = bitmap.Height;
        if (width <= 0 || height <= 0)
        {
            return ImageEntry.Failed("The image part '" + partName + "' has no pixels.");
        }

        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] pixels;
        try
        {
            pixels = new byte[checked(width * 4 * height)];
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, y * width * 4, width * 4);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        // premultiply: interpolation of colours that have an alpha must weigh them by it
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = pixels[i + 3];
            if (a != 255)
            {
                pixels[i] = (byte)((pixels[i] * a + 127) / 255);
                pixels[i + 1] = (byte)((pixels[i + 1] * a + 127) / 255);
                pixels[i + 2] = (byte)((pixels[i + 2] * a + 127) / 255);
            }
        }

        var dpiX = bitmap.HorizontalResolution;
        var dpiY = bitmap.VerticalResolution;
        if (!(dpiX > 0) || float.IsInfinity(dpiX)) dpiX = 96f;
        if (!(dpiY > 0) || float.IsInfinity(dpiY)) dpiY = 96f;
        return ImageEntry.Decoded(width, height, dpiX, dpiY, pixels, hasProfile);
    }
}

/// <summary>One decoded image (or the reason it could not be): premultiplied BGRA pixels, the resolution, and the smaller versions that drawing at a reduced size samples.</summary>
internal sealed class ImageEntry
{
    private readonly object _gate = new();
    private readonly List<MipLevel> _levels = new();

    private ImageEntry(int width, int height, double dpiX, double dpiY, byte[]? pixels, string? problem, bool profileIgnored)
    {
        Width = width;
        Height = height;
        DpiX = dpiX;
        DpiY = dpiY;
        Problem = problem;
        ProfileIgnored = profileIgnored;
        if (pixels is not null)
        {
            _levels.Add(new MipLevel(width, height, pixels));
            Size = pixels.Length + pixels.Length / 3;
        }
    }

    internal static ImageEntry Failed(string problem) => new(0, 0, 96, 96, null, problem, false);

    internal static ImageEntry Decoded(int width, int height, double dpiX, double dpiY, byte[] pixels, bool profileIgnored) =>
        new(width, height, dpiX, dpiY, pixels, null, profileIgnored);

    internal int Width { get; }

    internal int Height { get; }

    /// <summary>Pixels per inch from the header of the image (96 when it has none): the unit of a viewbox is 1/96 inch of this.</summary>
    internal double DpiX { get; }

    internal double DpiY { get; }

    /// <summary>Why the image cannot be drawn; <see langword="null"/> when it can.</summary>
    internal string? Problem { get; }

    /// <summary>The image came with a colour profile (<c>{ColorConvertedBitmap}</c>) that is not applied.</summary>
    internal bool ProfileIgnored { get; }

    /// <summary>Bytes held by this entry, for the cache limit (the base pixels and, once made, the smaller levels).</summary>
    internal long Size { get; }

    private Bitmap? _whole;

    /// <summary>The whole image as a bitmap (straight alpha), made once: what a vector format embeds.</summary>
    internal Bitmap Whole
    {
        get
        {
            lock (_gate)
            {
                return _whole ??= Crop(0, 0, Width, Height, false, false);
            }
        }
    }

    /// <summary>
    /// A bitmap of the rectangle (<paramref name="x"/>, <paramref name="y"/>, <paramref name="width"/>, <paramref name="height"/>) of the image, which must be inside it; with
    /// <paramref name="mirrorX"/> or <paramref name="mirrorY"/> the bitmap is twice as wide or high and holds the rectangle and its mirror image (a tile of the flip modes).
    /// </summary>
    internal Bitmap Crop(int x, int y, int width, int height, bool mirrorX, bool mirrorY)
    {
        var level = Level(0);
        var outWidth = mirrorX ? width * 2 : width;
        var outHeight = mirrorY ? height * 2 : height;
        var bitmap = new Bitmap(outWidth, outHeight);
        var data = bitmap.LockBits(new Rectangle(0, 0, outWidth, outHeight), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[outWidth * 4];
            for (var oy = 0; oy < outHeight; oy++)
            {
                var sy = oy < height ? oy : mirrorY ? 2 * height - 1 - oy : oy;
                for (var ox = 0; ox < outWidth; ox++)
                {
                    var sx = ox < width ? ox : mirrorX ? 2 * width - 1 - ox : ox;
                    var o = ((y + sy) * level.Width + x + sx) * 4;
                    var a = level.Pixels[o + 3];
                    var p = ox * 4;
                    if (a == 0)
                    {
                        row[p] = row[p + 1] = row[p + 2] = row[p + 3] = 0;
                    }
                    else if (a == 255)
                    {
                        row[p] = level.Pixels[o];
                        row[p + 1] = level.Pixels[o + 1];
                        row[p + 2] = level.Pixels[o + 2];
                        row[p + 3] = 255;
                    }
                    else
                    {
                        // premultiplied back to straight
                        row[p] = (byte)Math.Min(255, (level.Pixels[o] * 255 + a / 2) / a);
                        row[p + 1] = (byte)Math.Min(255, (level.Pixels[o + 1] * 255 + a / 2) / a);
                        row[p + 2] = (byte)Math.Min(255, (level.Pixels[o + 2] * 255 + a / 2) / a);
                        row[p + 3] = a;
                    }
                }

                Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, oy * data.Stride), row.Length);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return bitmap;
    }

    internal int LevelCount
    {
        get
        {
            var levels = 1;
            var w = Width;
            var h = Height;
            while (w > 1 || h > 1)
            {
                w = Math.Max(1, (w + 1) / 2);
                h = Math.Max(1, (h + 1) / 2);
                levels++;
            }

            return levels;
        }
    }

    /// <summary>The image reduced <paramref name="level"/> times to half the size (a box filter, premultiplied): level 0 is the image.</summary>
    internal MipLevel Level(int level)
    {
        lock (_gate)
        {
            while (_levels.Count <= level && (_levels[_levels.Count - 1].Width > 1 || _levels[_levels.Count - 1].Height > 1))
            {
                _levels.Add(_levels[_levels.Count - 1].Halved());
            }

            return _levels[Math.Min(level, _levels.Count - 1)];
        }
    }
}

/// <summary>Premultiplied BGRA pixels of one size.</summary>
internal sealed class MipLevel
{
    internal MipLevel(int width, int height, byte[] pixels)
    {
        Width = width;
        Height = height;
        Pixels = pixels;
    }

    internal int Width { get; }

    internal int Height { get; }

    internal byte[] Pixels { get; }

    internal MipLevel Halved()
    {
        var w = Math.Max(1, (Width + 1) / 2);
        var h = Math.Max(1, (Height + 1) / 2);
        var result = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            var y0 = Math.Min(Height - 1, 2 * y);
            var y1 = Math.Min(Height - 1, 2 * y + 1);
            for (var x = 0; x < w; x++)
            {
                var x0 = Math.Min(Width - 1, 2 * x);
                var x1 = Math.Min(Width - 1, 2 * x + 1);
                var o = (y * w + x) * 4;
                var p00 = (y0 * Width + x0) * 4;
                var p10 = (y0 * Width + x1) * 4;
                var p01 = (y1 * Width + x0) * 4;
                var p11 = (y1 * Width + x1) * 4;
                for (var c = 0; c < 4; c++)
                {
                    result[o + c] = (byte)((Pixels[p00 + c] + Pixels[p10 + c] + Pixels[p01 + c] + Pixels[p11 + c] + 2) >> 2);
                }
            }
        }

        return new MipLevel(w, h, result);
    }
}
