using System.Text;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>Builds a small Windows metafile (WMF, with a placeable header) from records, so that the importer is tested without files.</summary>
internal sealed class TinyWmf
{
    private readonly MemoryStream _records = new();
    private readonly BinaryWriter _writer;
    private int _largest;
    private int _objects;

    internal TinyWmf() => _writer = new BinaryWriter(_records);

    internal TinyWmf Record(ushort function, params short[] parameters)
    {
        var words = 3 + parameters.Length;
        _writer.Write(words);
        _writer.Write(function);
        foreach (var parameter in parameters)
        {
            _writer.Write(parameter);
        }

        _largest = Math.Max(_largest, words);
        return this;
    }

    internal TinyWmf WindowOrg(int x, int y) => Record(0x020B, (short)y, (short)x);

    internal TinyWmf WindowExt(int x, int y) => Record(0x020C, (short)y, (short)x);

    internal TinyWmf SolidBrush(byte r, byte g, byte b)
    {
        _objects++;
        return Record(0x02FC, 0, (short)(r | (g << 8)), b, 0);
    }

    internal TinyWmf SolidPen(byte r, byte g, byte b, int width)
    {
        _objects++;
        return Record(0x02FA, 0, (short)width, 0, (short)(r | (g << 8)), b);
    }

    internal TinyWmf Select(int index) => Record(0x012D, (short)index);

    internal TinyWmf Rectangle(int left, int top, int right, int bottom) => Record(0x041B, (short)bottom, (short)right, (short)top, (short)left);

    internal TinyWmf MoveTo(int x, int y) => Record(0x0214, (short)y, (short)x);

    internal TinyWmf LineTo(int x, int y) => Record(0x0213, (short)y, (short)x);

    internal TinyWmf IntersectClipRect(int left, int top, int right, int bottom) => Record(0x0416, (short)bottom, (short)right, (short)top, (short)left);

    /// <summary>A 24-bit picture of <paramref name="width"/> x <paramref name="height"/> pixels, stretched into the box (x, y, destWidth, destHeight) (META_STRETCHDIB).</summary>
    internal TinyWmf StretchDib(int x, int y, int destWidth, int destHeight, int width, int height, Func<int, int, (byte R, byte G, byte B)> pixel, uint rop = 0x00CC0020)
    {
        var stride = (width * 3 + 3) / 4 * 4;
        var dib = new byte[40 + stride * height];
        BitConverter.GetBytes(40).CopyTo(dib, 0);
        BitConverter.GetBytes(width).CopyTo(dib, 4);
        BitConverter.GetBytes(height).CopyTo(dib, 8);
        BitConverter.GetBytes((short)1).CopyTo(dib, 12);
        BitConverter.GetBytes((short)24).CopyTo(dib, 14);
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                var (r, g, b) = pixel(column, row);
                var at = 40 + (height - 1 - row) * stride + column * 3;
                dib[at] = b;
                dib[at + 1] = g;
                dib[at + 2] = r;
            }
        }

        var words = (6 + 4 + 2 + 16 + dib.Length) / 2;
        _writer.Write(words);
        _writer.Write((ushort)0x0F43);
        _writer.Write(rop);
        _writer.Write((ushort)0); // DIB_RGB_COLORS
        foreach (var value in new[] { height, width, 0, 0, destHeight, destWidth, y, x })
        {
            _writer.Write((short)value);
        }

        _writer.Write(dib);
        _largest = Math.Max(_largest, words);
        return this;
    }

    internal TinyWmf TextOut(string text, int x, int y)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        var padded = new byte[bytes.Length + bytes.Length % 2];
        Array.Copy(bytes, padded, bytes.Length);
        var words = 3 + 1 + padded.Length / 2 + 2;
        _writer.Write(words);
        _writer.Write((ushort)0x0521);
        _writer.Write((short)bytes.Length);
        _writer.Write(padded);
        _writer.Write((short)y);
        _writer.Write((short)x);
        _largest = Math.Max(_largest, words);
        return this;
    }

    /// <summary>The file: a placeable header whose box is (0, 0, width, height) in <paramref name="unitsPerInch"/> units per inch.</summary>
    internal byte[] ToBytes(int width, int height, short unitsPerInch = 96)
    {
        var all = new MemoryStream();
        var w = new BinaryWriter(all);
        w.Write(0x9AC6CDD7u);
        w.Write((short)0);
        w.Write((short)0);
        w.Write((short)0);
        w.Write((short)width);
        w.Write((short)height);
        w.Write(unitsPerInch);
        w.Write(0u);
        ushort checksum = 0;
        foreach (var v in new short[] { unchecked((short)0xCDD7), unchecked((short)0x9AC6), 0, 0, 0, (short)width, (short)height, unitsPerInch, 0, 0 })
        {
            checksum ^= unchecked((ushort)v);
        }

        w.Write(checksum);
        var body = _records.ToArray();
        w.Write((ushort)1);
        w.Write((ushort)9);
        w.Write((ushort)0x0300);
        w.Write(9 + (body.Length + 6) / 2);
        w.Write((ushort)Math.Max(1, _objects));
        w.Write(_largest);
        w.Write((ushort)0);
        w.Write(body);
        w.Write(3);
        w.Write((ushort)0);
        return all.ToArray();
    }
}
