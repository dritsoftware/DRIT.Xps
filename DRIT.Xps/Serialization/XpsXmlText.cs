using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DRIT.Xps.Serialization;

/// <summary>
/// Moves XML parts between bytes and text without losing the encoding they were written in, and writes the parts the library
/// generates as UTF-8 with an XML declaration.
/// </summary>
internal static class XpsXmlText
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly Regex Declaration = new(
        "^\\s*<\\?xml\\s[^>]*?encoding\\s*=\\s*(?<q>[\"'])(?<name>[^\"']+)\\k<q>",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal const string Utf8Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";

    /// <summary>
    /// Decodes an XML part: by its byte order mark, else by the encoding its XML declaration names (UTF-16 without a mark is
    /// recognised by its first characters), else as UTF-8.
    /// </summary>
    internal static string Decode(byte[] bytes)
    {
        var encoding = DetectEncoding(bytes, out var preamble);
        return encoding.GetString(bytes, preamble, bytes.Length - preamble);
    }

    private static Encoding DetectEncoding(byte[] b, out int preamble)
    {
        preamble = 0;
        if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xFE && b[2] == 0 && b[3] == 0) { preamble = 4; return new UTF32Encoding(false, true); }
        if (b.Length >= 4 && b[0] == 0 && b[1] == 0 && b[2] == 0xFE && b[3] == 0xFF) { preamble = 4; return new UTF32Encoding(true, true); }
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) { preamble = 3; return Utf8NoBom; }
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) { preamble = 2; return Encoding.Unicode; }
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) { preamble = 2; return Encoding.BigEndianUnicode; }

        // no mark: "<?" in UTF-16 is 3C 00 3F 00 (little endian) or 00 3C 00 3F (big endian)
        if (b.Length >= 4 && b[0] == 0x3C && b[1] == 0 && b[2] == 0x3F && b[3] == 0) return Encoding.Unicode;
        if (b.Length >= 4 && b[0] == 0 && b[1] == 0x3C && b[2] == 0 && b[3] == 0x3F) return Encoding.BigEndianUnicode;

        var head = Encoding.ASCII.GetString(b, 0, Math.Min(b.Length, 200));
        var match = Declaration.Match(head);
        if (match.Success)
        {
            var name = match.Groups["name"].Value;
            if (!name.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    return Encoding.GetEncoding(name);
                }
                catch (ArgumentException)
                {
                    // an encoding this runtime does not know: read it as UTF-8, the XML parser reports what is wrong
                }
            }
        }

        return Utf8NoBom;
    }

    internal static byte[] EncodeUtf8(string text) => Utf8NoBom.GetBytes(text);

    /// <summary>
    /// The text with its XML declaration (if it has one) naming UTF-8, because the text is going to be written as UTF-8.
    /// </summary>
    internal static string ForUtf8(string xml)
    {
        var match = Declaration.Match(xml);
        if (!match.Success)
        {
            return xml;
        }

        var name = match.Groups["name"];
        return name.Value.Equals("utf-8", StringComparison.OrdinalIgnoreCase)
            ? xml
            : xml.Substring(0, name.Index) + "utf-8" + xml.Substring(name.Index + name.Length);
    }

    /// <summary>The element as a standalone XML document: a UTF-8 declaration, no formatting.</summary>
    internal static string Document(XElement root) => Utf8Declaration + root.ToString(SaveOptions.DisableFormatting);

    /// <summary>The document as text that will be written as UTF-8: its declaration (added when missing) says so.</summary>
    internal static string Document(XDocument document)
    {
        var declaration = document.Declaration;
        var standalone = declaration?.Standalone;
        var header = "<?xml version=\"" + (declaration?.Version ?? "1.0") + "\" encoding=\"utf-8\""
            + (string.IsNullOrEmpty(standalone) ? string.Empty : " standalone=\"" + standalone + "\"") + "?>";
        var body = document.Root is null ? string.Empty : document.Root.ToString(SaveOptions.DisableFormatting);
        return header + body;
    }
}
