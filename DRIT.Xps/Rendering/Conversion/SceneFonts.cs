using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Text;
using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.Conversion;

/// <summary>The fonts of a scene as resource parts of an XPS page: one subset of the font file for each face, with the glyphs that the text of the page uses, obfuscated as XPS asks.</summary>
internal sealed class SceneFonts
{
    private readonly Dictionary<string, FontEntry?> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _reasons = new(StringComparer.Ordinal);
    private readonly List<FontEntry> _used = new();

    /// <summary>One face of a font: the subset that is being collected.</summary>
    internal sealed class FontEntry
    {
        internal FontEntry(string partName, TrueTypeSubset face)
        {
            PartName = partName;
            Face = face;
        }

        internal string PartName { get; }

        /// <summary>How the page refers to the part: relative to the page, as for images.</summary>
        internal string Source => "../../.." + PartName;

        internal TrueTypeSubset Face { get; }

        internal HashSet<int> Glyphs { get; } = new();

        internal Dictionary<int, int> Characters { get; } = new();
    }

    /// <summary>The face that the font draws with, or null (<paramref name="reason"/> says why it cannot be embedded).</summary>
    internal FontEntry? Get(Font font, out string reason)
    {
        var key = font.FontFamily.Name + "|" + ((font.Style & FontStyle.Bold) != 0 ? "b" : "") + ((font.Style & FontStyle.Italic) != 0 ? "i" : "");
        if (_entries.TryGetValue(key, out var known))
        {
            reason = known is null ? _reasons[key] : string.Empty;
            return known;
        }

        var entry = Create(font, key, out reason);
        _entries[key] = entry;
        if (entry is null)
        {
            _reasons[key] = reason;
        }
        else
        {
            _used.Add(entry);
        }

        return entry;
    }

    private static FontEntry? Create(Font font, string key, out string reason)
    {
        reason = string.Empty;
        if (!font.TryGetFontFile(out var file) || file is null)
        {
            reason = "the font '" + font.FontFamily.Name + "' has no font file";
            return null;
        }

        if (!TrueTypeSubset.TryRead(file, out var face) || face is null)
        {
            reason = "the font '" + font.FontFamily.Name + "' is not a TrueType font";
            return null;
        }

        if (!face.MayEmbedSubset)
        {
            reason = "the font '" + font.FontFamily.Name + "' does not allow embedding";
            return null;
        }

        using var sha = SHA256.Create();
        var identifier = new byte[16];
        Array.Copy(sha.ComputeHash(Encoding.UTF8.GetBytes(key)), identifier, 16);
        return new FontEntry("/Resources/Fonts/" + new Guid(identifier).ToString("D", CultureInfo.InvariantCulture) + ".odttf", face);
    }

    /// <summary>The parts of the fonts that the page used (call it once, when the page is written).</summary>
    internal IReadOnlyList<SceneResourcePart> Parts()
    {
        var parts = new List<SceneResourcePart>();
        foreach (var entry in _used)
        {
            if (entry.Glyphs.Count == 0)
            {
                continue;
            }

            var subset = entry.Face.Cut(entry.Glyphs, entry.Characters);
            parts.Add(new SceneResourcePart(entry.PartName, XpsContentTypes.ObfuscatedFont, XpsFontObfuscation.Obfuscate(subset, entry.PartName)));
        }

        return parts;
    }
}

/// <summary>What the page that is being written needs besides its markup: the image parts, the font parts and the choice of how text is written.</summary>
internal sealed class SceneResources
{
    internal SceneResources()
        : this(XpsMetafileTextMode.Glyphs)
    {
    }

    internal SceneResources(XpsMetafileTextMode text)
    {
        Text = text;
    }

    internal XpsMetafileTextMode Text { get; }

    internal SceneImages Images { get; } = new();

    internal SceneFonts Fonts { get; } = new();

    /// <summary>Every part that the page refers to (call it once, after the page is written).</summary>
    internal IReadOnlyList<SceneResourcePart> Parts()
    {
        var parts = new List<SceneResourcePart>(Images.Parts);
        parts.AddRange(Fonts.Parts());
        return parts;
    }
}
