using System;
using System.Collections.Generic;
using System.IO;

namespace DRIT.Xps.Rendering.Conversion;

/// <summary>
/// A TrueType font file (outlines in a <c>glyf</c> table) read far enough to cut a subset from it: the glyphs of a text keep their glyph indices (an XPS run names glyphs by index), every
/// other glyph is empty, and the tables that a reader needs are written again. Fonts with PostScript outlines, collections and files that are not well formed are refused.
/// </summary>
internal sealed class TrueTypeSubset
{
    // tables that stay as they are (they hold instructions, names and rendering hints of the kept glyphs)
    private static readonly string[] KeptTables = { "OS/2", "name", "cvt ", "fpgm", "prep", "gasp" };

    private readonly Dictionary<string, byte[]> _tables;

    private TrueTypeSubset(Dictionary<string, byte[]> tables, int glyphCount, int unitsPerEm, int locaFormat, int metricCount)
    {
        _tables = tables;
        GlyphCount = glyphCount;
        UnitsPerEm = unitsPerEm;
        LocaFormat = locaFormat;
        MetricCount = metricCount;
    }

    /// <summary>The number of glyphs of the font.</summary>
    internal int GlyphCount { get; }

    internal int UnitsPerEm { get; }

    private int LocaFormat { get; }

    private int MetricCount { get; }

    /// <summary>The embedding bits of the OS/2 table (<c>fsType</c>), or 0 when the font has none (nothing is forbidden).</summary>
    internal int EmbeddingFlags => _tables.TryGetValue("OS/2", out var os2) && os2.Length >= 10 ? (os2[8] << 8) | os2[9] : 0;

    /// <summary>Whether the licence of the font lets it be embedded in a document, as a subset (restricted, bitmap-only and no-subsetting fonts may not).</summary>
    internal bool MayEmbedSubset
    {
        get
        {
            var flags = EmbeddingFlags;
            return (flags & 0x0002) == 0 && (flags & 0x0100) == 0 && (flags & 0x0200) == 0;
        }
    }

    /// <summary>The position of the top of the underline above the baseline, and its thickness, in em (the <c>post</c> table; a default when the font has none).</summary>
    internal (double Position, double Thickness) Underline
    {
        get
        {
            if (_tables.TryGetValue("post", out var post) && post.Length >= 12)
            {
                var position = (short)((post[8] << 8) | post[9]);
                var thickness = (short)((post[10] << 8) | post[11]);
                if (thickness > 0)
                {
                    return (position / (double)UnitsPerEm, thickness / (double)UnitsPerEm);
                }
            }

            return (-0.1, 0.05);
        }
    }

    /// <summary>The position of the top of the strike-out above the baseline, and its thickness, in em (the OS/2 table; a default when the font has none).</summary>
    internal (double Position, double Thickness) Strikeout
    {
        get
        {
            if (_tables.TryGetValue("OS/2", out var os2) && os2.Length >= 30)
            {
                var thickness = (short)((os2[26] << 8) | os2[27]);
                var position = (short)((os2[28] << 8) | os2[29]);
                if (thickness > 0)
                {
                    return (position / (double)UnitsPerEm, thickness / (double)UnitsPerEm);
                }
            }

            return (0.3, 0.05);
        }
    }

    /// <summary>Reads a TrueType font file; false when it is not one that a subset can be made of.</summary>
    internal static bool TryRead(byte[] file, out TrueTypeSubset? font)
    {
        font = null;
        try
        {
            if (file.Length < 12)
            {
                return false;
            }

            var version = U32(file, 0);
            if (version != 0x00010000 && version != 0x74727565)
            {
                return false;
            }

            var count = U16(file, 4);
            if (count == 0 || count > 64 || 12 + count * 16 > file.Length)
            {
                return false;
            }

            var tables = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            for (var i = 0; i < count; i++)
            {
                var at = 12 + i * 16;
                var tag = System.Text.Encoding.ASCII.GetString(file, at, 4);
                var offset = (long)U32(file, at + 8);
                var length = (long)U32(file, at + 12);
                if (offset < 0 || length < 0 || offset + length > file.Length)
                {
                    return false;
                }

                var data = new byte[length];
                Buffer.BlockCopy(file, (int)offset, data, 0, (int)length);
                tables[tag] = data;
            }

            foreach (var required in new[] { "head", "hhea", "maxp", "hmtx", "loca", "glyf" })
            {
                if (!tables.ContainsKey(required))
                {
                    return false;
                }
            }

            var head = tables["head"];
            var hhea = tables["hhea"];
            var maxp = tables["maxp"];
            if (head.Length < 54 || hhea.Length < 36 || maxp.Length < 6)
            {
                return false;
            }

            var unitsPerEm = U16(head, 18);
            var locaFormat = (short)U16(head, 50);
            var glyphCount = U16(maxp, 4);
            var metrics = U16(hhea, 34);
            if (unitsPerEm == 0 || (locaFormat != 0 && locaFormat != 1) || glyphCount == 0 || metrics == 0 || metrics > glyphCount)
            {
                return false;
            }

            var locaLength = (glyphCount + 1) * (locaFormat == 0 ? 2 : 4);
            if (tables["loca"].Length < locaLength || tables["hmtx"].Length < metrics * 4 + (glyphCount - metrics) * 2)
            {
                return false;
            }

            font = new TrueTypeSubset(tables, glyphCount, unitsPerEm, locaFormat, metrics);
            return true;
        }
        catch (Exception exception) when (exception is IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            font = null;
            return false;
        }
    }

    /// <summary>
    /// The font with only the given glyphs (and the glyph 0 and the parts of composite glyphs): their indices are the same, so that an XPS run keeps naming them.
    /// <paramref name="characters"/> maps the characters of the text (BMP) to their glyphs, for the character map of the subset.
    /// </summary>
    internal byte[] Cut(IEnumerable<int> glyphs, IReadOnlyDictionary<int, int> characters)
    {
        var kept = new SortedSet<int> { 0 };
        foreach (var glyph in glyphs)
        {
            if (glyph >= 0 && glyph < GlyphCount)
            {
                kept.Add(glyph);
            }
        }

        var glyf = _tables["glyf"];
        var loca = _tables["loca"];
        (int Start, int End) Range(int glyph)
        {
            var start = LocaFormat == 0 ? U16(loca, glyph * 2) * 2 : (int)U32(loca, glyph * 4);
            var end = LocaFormat == 0 ? U16(loca, glyph * 2 + 2) * 2 : (int)U32(loca, glyph * 4 + 4);
            return end > start && start >= 0 && end <= glyf.Length ? (start, end) : (0, 0);
        }

        // the parts of composite glyphs are kept too
        var pending = new Stack<int>(kept);
        while (pending.Count > 0)
        {
            var glyph = pending.Pop();
            var (start, end) = Range(glyph);
            if (end - start < 10 || (short)U16(glyf, start) >= 0)
            {
                continue;
            }

            var at = start + 10;
            while (at + 4 <= end)
            {
                var flags = U16(glyf, at);
                var part = U16(glyf, at + 2);
                if (part < GlyphCount && kept.Add(part))
                {
                    pending.Push(part);
                }

                at += 4 + ((flags & 0x0001) != 0 ? 4 : 2);
                if ((flags & 0x0008) != 0)
                {
                    at += 2;
                }
                else if ((flags & 0x0040) != 0)
                {
                    at += 4;
                }
                else if ((flags & 0x0080) != 0)
                {
                    at += 8;
                }

                if ((flags & 0x0020) == 0)
                {
                    break;
                }
            }
        }

        var count = kept.Max + 1;
        var newGlyf = new MemoryStream();
        var newLoca = new byte[(count + 1) * 4];
        for (var glyph = 0; glyph < count; glyph++)
        {
            WriteU32(newLoca, glyph * 4, (uint)newGlyf.Length);
            if (kept.Contains(glyph))
            {
                var (start, end) = Range(glyph);
                newGlyf.Write(glyf, start, end - start);
                while (newGlyf.Length % 4 != 0)
                {
                    newGlyf.WriteByte(0);
                }
            }
        }

        WriteU32(newLoca, count * 4, (uint)newGlyf.Length);

        // every glyph gets its own advance and left side bearing
        var hmtx = _tables["hmtx"];
        var newHmtx = new byte[count * 4];
        for (var glyph = 0; glyph < count; glyph++)
        {
            int advance, bearing;
            if (glyph < MetricCount)
            {
                advance = U16(hmtx, glyph * 4);
                bearing = U16(hmtx, glyph * 4 + 2);
            }
            else
            {
                advance = U16(hmtx, (MetricCount - 1) * 4);
                bearing = U16(hmtx, MetricCount * 4 + (glyph - MetricCount) * 2);
            }

            if (!kept.Contains(glyph))
            {
                advance = 0;
                bearing = 0;
            }

            WriteU16(newHmtx, glyph * 4, advance);
            WriteU16(newHmtx, glyph * 4 + 2, bearing);
        }

        var head = (byte[])_tables["head"].Clone();
        WriteU32(head, 8, 0);
        WriteU16(head, 50, 1);
        var hhea = (byte[])_tables["hhea"].Clone();
        WriteU16(hhea, 34, count);
        var maxp = (byte[])_tables["maxp"].Clone();
        WriteU16(maxp, 4, count);

        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["head"] = head,
            ["hhea"] = hhea,
            ["maxp"] = maxp,
            ["hmtx"] = newHmtx,
            ["loca"] = newLoca,
            ["glyf"] = newGlyf.ToArray(),
            ["cmap"] = Cmap(characters, count),
            ["post"] = Post(),
        };
        foreach (var tag in KeptTables)
        {
            if (_tables.TryGetValue(tag, out var data))
            {
                tables[tag] = data;
            }
        }

        return Assemble(tables);
    }

    // a format 4 character map (Windows, Unicode BMP) of the characters of the text, each in a segment of its own
    private static byte[] Cmap(IReadOnlyDictionary<int, int> characters, int glyphCount)
    {
        var entries = new SortedDictionary<int, int>();
        foreach (var pair in characters)
        {
            if (pair.Key > 0 && pair.Key < 0xFFFF && pair.Value > 0 && pair.Value < glyphCount)
            {
                entries[pair.Key] = pair.Value;
            }
        }

        var segments = entries.Count + 1;
        var length = 16 + segments * 8;
        var subtable = new byte[length];
        WriteU16(subtable, 0, 4);
        WriteU16(subtable, 2, length);
        WriteU16(subtable, 6, segments * 2);
        var power = 1;
        var log = 0;
        while (power * 2 <= segments)
        {
            power *= 2;
            log++;
        }

        WriteU16(subtable, 8, power * 2);
        WriteU16(subtable, 10, log);
        WriteU16(subtable, 12, segments * 2 - power * 2);
        var end = 14;
        var start = end + segments * 2 + 2;
        var delta = start + segments * 2;
        var range = delta + segments * 2;
        var index = 0;
        foreach (var pair in entries)
        {
            WriteU16(subtable, end + index * 2, pair.Key);
            WriteU16(subtable, start + index * 2, pair.Key);
            WriteU16(subtable, delta + index * 2, (pair.Value - pair.Key) & 0xFFFF);
            WriteU16(subtable, range + index * 2, 0);
            index++;
        }

        WriteU16(subtable, end + index * 2, 0xFFFF);
        WriteU16(subtable, start + index * 2, 0xFFFF);
        WriteU16(subtable, delta + index * 2, 1);
        WriteU16(subtable, range + index * 2, 0);

        var table = new byte[12 + length];
        WriteU16(table, 0, 0);
        WriteU16(table, 2, 1);
        WriteU16(table, 4, 3);
        WriteU16(table, 6, 1);
        WriteU32(table, 8, 12);
        Buffer.BlockCopy(subtable, 0, table, 12, length);
        return table;
    }

    // the header of the post table without glyph names (format 3)
    private byte[] Post()
    {
        var post = new byte[32];
        if (_tables.TryGetValue("post", out var original))
        {
            Buffer.BlockCopy(original, 0, post, 0, Math.Min(32, original.Length));
        }

        WriteU32(post, 0, 0x00030000);
        return post;
    }

    private static byte[] Assemble(SortedDictionary<string, byte[]> tables)
    {
        var count = tables.Count;
        var power = 1;
        var log = 0;
        while (power * 2 <= count)
        {
            power *= 2;
            log++;
        }

        var directory = 12 + count * 16;
        var total = directory;
        foreach (var table in tables.Values)
        {
            total += (table.Length + 3) / 4 * 4;
        }

        var file = new byte[total];
        WriteU32(file, 0, 0x00010000);
        WriteU16(file, 4, count);
        WriteU16(file, 6, power * 16);
        WriteU16(file, 8, log);
        WriteU16(file, 10, count * 16 - power * 16);
        var offset = directory;
        var at = 12;
        var headOffset = 0;
        foreach (var pair in tables)
        {
            var tag = System.Text.Encoding.ASCII.GetBytes(pair.Key);
            Buffer.BlockCopy(tag, 0, file, at, 4);
            WriteU32(file, at + 4, Checksum(pair.Value));
            WriteU32(file, at + 8, (uint)offset);
            WriteU32(file, at + 12, (uint)pair.Value.Length);
            Buffer.BlockCopy(pair.Value, 0, file, offset, pair.Value.Length);
            if (pair.Key == "head")
            {
                headOffset = offset;
            }

            offset += (pair.Value.Length + 3) / 4 * 4;
            at += 16;
        }

        if (headOffset != 0)
        {
            WriteU32(file, headOffset + 8, 0xB1B0AFBAu - Checksum(file));
        }

        return file;
    }

    private static uint Checksum(byte[] data)
    {
        uint sum = 0;
        for (var i = 0; i < data.Length; i += 4)
        {
            uint word = 0;
            for (var k = 0; k < 4; k++)
            {
                word = (word << 8) | (i + k < data.Length ? data[i + k] : (uint)0);
            }

            sum = unchecked(sum + word);
        }

        return sum;
    }

    private static int U16(byte[] data, int at) => (data[at] << 8) | data[at + 1];

    private static uint U32(byte[] data, int at) => ((uint)data[at] << 24) | ((uint)data[at + 1] << 16) | ((uint)data[at + 2] << 8) | data[at + 3];

    private static void WriteU16(byte[] data, int at, int value)
    {
        data[at] = (byte)(value >> 8);
        data[at + 1] = (byte)value;
    }

    private static void WriteU32(byte[] data, int at, uint value)
    {
        data[at] = (byte)(value >> 24);
        data[at + 1] = (byte)(value >> 16);
        data[at + 2] = (byte)(value >> 8);
        data[at + 3] = (byte)value;
    }
}
