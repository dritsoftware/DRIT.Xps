using System;

namespace DRIT.Xps.Model;

/// <summary>
/// The obfuscation of embedded fonts. A font in an XPS package is usually stored as an <c>.odttf</c> part (content type
/// <see cref="XpsContentTypes.ObfuscatedFont"/>): the first 32 bytes of the font are combined with a key that the file name of the part
/// gives, so the bytes are not a usable font until they are de-obfuscated. The operation is its own inverse.
/// </summary>
/// <remarks>
/// The part name is <c>{GUID}.odttf</c>, for example <c>/Resources/Fonts/A7BE8484-D2DA-44B0-9A7C-482F26E78404.odttf</c>. The key is the 16 bytes of
/// the GUID, written as 32 hexadecimal digits without dashes and read in reverse order; byte <c>i</c> of the first 32 bytes of the font is combined
/// (exclusive or) with key byte <c>i mod 16</c>.
/// </remarks>
public static class XpsFontObfuscation
{
    private const int ObfuscatedLength = 32;

    /// <summary>
    /// <see langword="true"/> when <paramref name="partName"/> has a GUID as its file name (with or without braces and an extension), so that a key exists.
    /// </summary>
    public static bool HasKey(string partName) => TryGetKey(partName, out _);

    /// <summary>
    /// Returns the font that <paramref name="data"/>, the bytes of the part <paramref name="partName"/>, holds. The input array is not changed.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="partName"/> does not have a GUID as its file name.</exception>
    public static byte[] Deobfuscate(byte[] data, string partName) => Apply(data, partName);

    /// <summary>
    /// Returns the obfuscated form of the font <paramref name="data"/> for storing it as the part <paramref name="partName"/>. The input array is not changed.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="partName"/> does not have a GUID as its file name.</exception>
    public static byte[] Obfuscate(byte[] data, string partName) => Apply(data, partName);

    /// <summary>
    /// As <see cref="Deobfuscate"/>, returning <see langword="false"/> instead of throwing when the part name has no key.
    /// </summary>
    public static bool TryDeobfuscate(byte[] data, string partName, out byte[] font)
    {
        if (data is null) throw new ArgumentNullException(nameof(data));
        if (partName is null || !TryGetKey(partName, out var key))
        {
            font = data;
            return false;
        }

        font = Xor(data, key);
        return true;
    }

    private static byte[] Apply(byte[] data, string partName)
    {
        if (data is null) throw new ArgumentNullException(nameof(data));
        if (partName is null) throw new ArgumentNullException(nameof(partName));
        if (!TryGetKey(partName, out var key))
        {
            throw new ArgumentException("The part name '" + partName + "' does not have a GUID as its file name, so it has no obfuscation key.", nameof(partName));
        }

        return Xor(data, key);
    }

    private static byte[] Xor(byte[] data, byte[] key)
    {
        var result = (byte[])data.Clone();
        var count = Math.Min(ObfuscatedLength, result.Length);
        for (var i = 0; i < count; i++)
        {
            result[i] ^= key[i % 16];
        }

        return result;
    }

    // The key: the 32 hex digits of the GUID in the file name, taken as 16 bytes and reversed.
    private static bool TryGetKey(string partName, out byte[] key)
    {
        key = Array.Empty<byte>();
        var name = partName;
        var slash = Math.Max(name.LastIndexOf('/'), name.LastIndexOf('\\'));
        if (slash >= 0) name = name.Substring(slash + 1);
        var dot = name.LastIndexOf('.');
        if (dot >= 0) name = name.Substring(0, dot);
        name = name.Trim('{', '}');

        var hex = new char[32];
        var count = 0;
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (c == '-')
            {
                continue;
            }

            if (count == 32 || !Uri.IsHexDigit(c))
            {
                return false;
            }

            hex[count++] = c;
        }

        if (count != 32)
        {
            return false;
        }

        var bytes = new byte[16];
        for (var i = 0; i < 16; i++)
        {
            bytes[15 - i] = (byte)((Convert.ToInt32(hex[i * 2].ToString(), 16) << 4) | Convert.ToInt32(hex[i * 2 + 1].ToString(), 16));
        }

        key = bytes;
        return true;
    }
}
