using System.Runtime.InteropServices;

// Writes a WMF with GDI itself that has (nearly) every record that GDI can put in one: the fixture for reading and writing the records of a WMF byte for byte.
internal static class GdiAll
{
    [DllImport("gdi32.dll")] private static extern IntPtr CreateMetaFileW(string? file);
    [DllImport("gdi32.dll")] private static extern IntPtr CloseMetaFile(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern uint GetMetaFileBitsEx(IntPtr hmf, uint size, byte[]? bits);
    [DllImport("gdi32.dll")] private static extern bool DeleteMetaFile(IntPtr hmf);
    [DllImport("gdi32.dll")] private static extern int SetMapMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")] private static extern bool SetWindowExtEx(IntPtr hdc, int x, int y, IntPtr size);
    [DllImport("gdi32.dll")] private static extern bool SetWindowOrgEx(IntPtr hdc, int x, int y, IntPtr point);
    [DllImport("gdi32.dll")] private static extern bool SetViewportExtEx(IntPtr hdc, int x, int y, IntPtr size);
    [DllImport("gdi32.dll")] private static extern bool SetViewportOrgEx(IntPtr hdc, int x, int y, IntPtr point);
    [DllImport("gdi32.dll")] private static extern bool OffsetWindowOrgEx(IntPtr hdc, int x, int y, IntPtr point);
    [DllImport("gdi32.dll")] private static extern bool OffsetViewportOrgEx(IntPtr hdc, int x, int y, IntPtr point);
    [DllImport("gdi32.dll")] private static extern bool ScaleWindowExtEx(IntPtr hdc, int xn, int xd, int yn, int yd, IntPtr size);
    [DllImport("gdi32.dll")] private static extern bool ScaleViewportExtEx(IntPtr hdc, int xn, int xd, int yn, int yd, IntPtr size);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")] private static extern uint SetBkColor(IntPtr hdc, uint color);
    [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr hdc, uint color);
    [DllImport("gdi32.dll")] private static extern int SetROP2(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")] private static extern int SetPolyFillMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")] private static extern uint SetTextAlign(IntPtr hdc, uint mode);
    [DllImport("gdi32.dll")] private static extern int SetTextCharacterExtra(IntPtr hdc, int extra);
    [DllImport("gdi32.dll")] private static extern bool SetTextJustification(IntPtr hdc, int extra, int count);
    [DllImport("gdi32.dll")] private static extern uint SetMapperFlags(IntPtr hdc, uint flags);
    [DllImport("gdi32.dll")] private static extern int SaveDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool RestoreDC(IntPtr hdc, int saved);
    [DllImport("gdi32.dll")] private static extern IntPtr CreatePen(int style, int width, uint color);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(uint color);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateHatchBrush(int style, uint color);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBPatternBrushPt(byte[] packedDib, uint usage);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateFontW(int h, int w, int esc, int orient, int weight, uint italic, uint underline, uint strike, uint charset, uint outPrec, uint clipPrec, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateEllipticRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern IntPtr CreatePalette(byte[] logPalette);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectPalette(IntPtr hdc, IntPtr palette, bool background);
    [DllImport("gdi32.dll")] private static extern uint RealizePalette(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern int SelectClipRgn(IntPtr hdc, IntPtr rgn);
    [DllImport("gdi32.dll")] private static extern int IntersectClipRect(IntPtr hdc, int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern int ExcludeClipRect(IntPtr hdc, int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern int OffsetClipRgn(IntPtr hdc, int x, int y);
    [DllImport("gdi32.dll")] private static extern bool MoveToEx(IntPtr hdc, int x, int y, IntPtr point);
    [DllImport("gdi32.dll")] private static extern bool LineTo(IntPtr hdc, int x, int y);
    [DllImport("gdi32.dll")] private static extern bool Polyline(IntPtr hdc, int[] points, int count);
    [DllImport("gdi32.dll")] private static extern bool Polygon(IntPtr hdc, int[] points, int count);
    [DllImport("gdi32.dll")] private static extern bool PolyPolygon(IntPtr hdc, int[] points, int[] counts, int polygons);
    [DllImport("gdi32.dll")] private static extern bool Rectangle(IntPtr hdc, int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern bool RoundRect(IntPtr hdc, int l, int t, int r, int b, int w, int h);
    [DllImport("gdi32.dll")] private static extern bool Ellipse(IntPtr hdc, int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern bool Arc(IntPtr hdc, int l, int t, int r, int b, int x1, int y1, int x2, int y2);
    [DllImport("gdi32.dll")] private static extern bool Pie(IntPtr hdc, int l, int t, int r, int b, int x1, int y1, int x2, int y2);
    [DllImport("gdi32.dll")] private static extern bool Chord(IntPtr hdc, int l, int t, int r, int b, int x1, int y1, int x2, int y2);
    [DllImport("gdi32.dll")] private static extern uint SetPixel(IntPtr hdc, int x, int y, uint color);
    [DllImport("gdi32.dll")] private static extern bool ExtFloodFill(IntPtr hdc, int x, int y, uint color, uint type);
    [DllImport("gdi32.dll")] private static extern bool FloodFill(IntPtr hdc, int x, int y, uint color);
    [DllImport("gdi32.dll")] private static extern bool PatBlt(IntPtr hdc, int x, int y, int w, int h, uint rop);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr hdc, int x, int y, int w, int h, IntPtr src, int xs, int ys, uint rop);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr hdc, int x, int y, int w, int h, IntPtr src, int xs, int ys, int ws, int hs, uint rop);
    [DllImport("gdi32.dll")] private static extern int StretchDIBits(IntPtr hdc, int xd, int yd, int wd, int hd, int xs, int ys, int ws, int hs, byte[] bits, byte[] info, uint usage, uint rop);
    [DllImport("gdi32.dll")] private static extern int SetDIBitsToDevice(IntPtr hdc, int xd, int yd, uint w, uint h, int xs, int ys, uint start, uint lines, byte[] bits, byte[] info, uint usage);
    [DllImport("gdi32.dll")] private static extern bool TextOutA(IntPtr hdc, int x, int y, string text, int count);
    [DllImport("gdi32.dll")] private static extern bool ExtTextOutA(IntPtr hdc, int x, int y, uint options, ref Rect rect, string text, uint count, int[]? dx);
    [DllImport("gdi32.dll")] private static extern bool FillRgn(IntPtr hdc, IntPtr rgn, IntPtr brush);
    [DllImport("gdi32.dll")] private static extern bool FrameRgn(IntPtr hdc, IntPtr rgn, IntPtr brush, int w, int h);
    [DllImport("gdi32.dll")] private static extern bool InvertRgn(IntPtr hdc, IntPtr rgn);
    [DllImport("gdi32.dll")] private static extern bool PaintRgn(IntPtr hdc, IntPtr rgn);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bits, byte[]? data);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool GdiComment(IntPtr hdc, uint size, byte[] data);

    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    private static byte[] Dib(int width, int height, int bits, byte[] pixels)
    {
        var info = new byte[40];
        BitConverter.GetBytes(40).CopyTo(info, 0);
        BitConverter.GetBytes(width).CopyTo(info, 4);
        BitConverter.GetBytes(height).CopyTo(info, 8);
        BitConverter.GetBytes((short)1).CopyTo(info, 12);
        BitConverter.GetBytes((short)bits).CopyTo(info, 14);
        return info.Concat(pixels).ToArray();
    }

    internal static int Record(string path)
    {
        var hdc = CreateMetaFileW(null);
        SetMapMode(hdc, 8);
        SetWindowOrgEx(hdc, 0, 0, IntPtr.Zero);
        SetWindowExtEx(hdc, 200, 100, IntPtr.Zero);
        SetViewportOrgEx(hdc, 3, 4, IntPtr.Zero);
        SetViewportExtEx(hdc, 400, 200, IntPtr.Zero);
        OffsetWindowOrgEx(hdc, 1, 2, IntPtr.Zero);
        OffsetViewportOrgEx(hdc, 5, 6, IntPtr.Zero);
        ScaleWindowExtEx(hdc, 1, 1, 1, 1, IntPtr.Zero);
        ScaleViewportExtEx(hdc, 2, 1, 2, 1, IntPtr.Zero);

        SetBkMode(hdc, 1);
        SetBkColor(hdc, 0x00FFEEDD);
        SetTextColor(hdc, 0x00112233);
        SetROP2(hdc, 13);
        SetPolyFillMode(hdc, 2);
        SetStretchBltMode(hdc, 4);
        SetTextAlign(hdc, 24);
        SetTextCharacterExtra(hdc, 1);
        SetTextJustification(hdc, 4, 2);
        SetMapperFlags(hdc, 1);

        var saved = SaveDC(hdc);
        var pen = CreatePen(0, 3, 0x000000FF);
        var penDash = CreatePen(1, 1, 0x0000FF00);
        var solid = CreateSolidBrush(0x00FF0000);
        var hatch = CreateHatchBrush(2, 0x0000FFFF);
        var pixels = new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 0, 0, 255, 0, 0, 0, 0, 0 };
        var pattern = CreateDIBPatternBrushPt(Dib(2, 2, 24, pixels), 0);
        var font = CreateFontW(-12, 0, 0, 0, 700, 1, 0, 0, 0, 0, 0, 0, 0, "Arial");
        var palette = CreatePalette(new byte[] { 0, 3, 2, 0, 255, 0, 0, 0, 0, 255, 0, 0 });
        var rgn1 = CreateEllipticRgn(20, 10, 100, 90);
        var rgn2 = CreateRectRgn(120, 20, 180, 60);

        SelectObject(hdc, pen);
        SelectObject(hdc, solid);
        SelectObject(hdc, penDash);
        SelectObject(hdc, hatch);
        SelectObject(hdc, pattern);
        SelectObject(hdc, font);
        SelectPalette(hdc, palette, false);
        RealizePalette(hdc);

        SelectClipRgn(hdc, rgn1);
        IntersectClipRect(hdc, 0, 0, 190, 95);
        ExcludeClipRect(hdc, 40, 40, 50, 50);
        OffsetClipRgn(hdc, 1, 1);
        SelectClipRgn(hdc, IntPtr.Zero);

        MoveToEx(hdc, 5, 5, IntPtr.Zero);
        LineTo(hdc, 60, 40);
        Polyline(hdc, new[] { 10, 10, 30, 50, 50, 10 }, 3);
        Polygon(hdc, new[] { 70, 10, 90, 10, 90, 30, 70, 30 }, 4);
        PolyPolygon(hdc, new[] { 100, 10, 120, 10, 110, 30, 130, 40, 150, 40, 140, 60 }, new[] { 3, 3 }, 2);
        Rectangle(hdc, 5, 60, 40, 90);
        RoundRect(hdc, 45, 60, 80, 90, 8, 8);
        Ellipse(hdc, 85, 60, 120, 90);
        Arc(hdc, 125, 60, 160, 90, 125, 75, 160, 75);
        Pie(hdc, 160, 60, 195, 90, 160, 75, 195, 75);
        Chord(hdc, 160, 10, 195, 40, 160, 25, 195, 25);
        SetPixel(hdc, 3, 3, 0x000000FF);
        ExtFloodFill(hdc, 8, 62, 0x00FF0000, 1);
        FloodFill(hdc, 9, 63, 0x00FF0000);
        PatBlt(hdc, 150, 70, 20, 10, 0x00F00021);

        var memory = CreateCompatibleDC(IntPtr.Zero);
        var bitmap = CreateBitmap(4, 4, 1, 32, new byte[64]);
        var old = SelectObject(memory, bitmap);
        BitBlt(hdc, 20, 20, 4, 4, memory, 0, 0, 0x00CC0020);
        StretchBlt(hdc, 30, 20, 8, 8, memory, 0, 0, 4, 4, 0x00CC0020);
        SelectObject(memory, old);
        DeleteObject(bitmap);
        DeleteDC(memory);

        var info = Dib(2, 2, 24, pixels);
        StretchDIBits(hdc, 10, 10, 40, 40, 0, 0, 2, 2, pixels, info, 0, 0x00CC0020);
        SetDIBitsToDevice(hdc, 60, 60, 2, 2, 0, 0, 0, 2, pixels, info, 0);

        TextOutA(hdc, 10, 80, "Hello", 5);
        var clipRect = new Rect { Left = 10, Top = 70, Right = 80, Bottom = 90 };
        ExtTextOutA(hdc, 10, 70, 4, ref clipRect, "World", 5, new[] { 6, 6, 6, 6, 6 });

        FillRgn(hdc, rgn2, solid);
        FrameRgn(hdc, rgn2, solid, 2, 2);
        InvertRgn(hdc, rgn2);
        PaintRgn(hdc, rgn2);

        RestoreDC(hdc, saved);
        SelectObject(hdc, GetStock(0));
        DeleteObject(pen);
        DeleteObject(penDash);
        DeleteObject(solid);
        DeleteObject(hatch);
        DeleteObject(pattern);
        DeleteObject(font);
        DeleteObject(palette);
        DeleteObject(rgn1);
        DeleteObject(rgn2);

        var hmf = CloseMetaFile(hdc);
        var size = GetMetaFileBitsEx(hmf, 0, null);
        var data = new byte[size];
        GetMetaFileBitsEx(hmf, size, data);
        DeleteMetaFile(hmf);

        // the placeable header makes it a file that applications and our reader take
        var header = new byte[22];
        BitConverter.GetBytes(0x9AC6CDD7u).CopyTo(header, 0);
        BitConverter.GetBytes((short)200).CopyTo(header, 10);
        BitConverter.GetBytes((short)100).CopyTo(header, 12);
        BitConverter.GetBytes((ushort)96).CopyTo(header, 14);
        ushort checksum = 0;
        for (var i = 0; i < 20; i += 2)
        {
            checksum ^= BitConverter.ToUInt16(header, i);
        }

        BitConverter.GetBytes(checksum).CopyTo(header, 20);
        File.WriteAllBytes(path, header.Concat(data).ToArray());
        return 0;
    }

    [DllImport("gdi32.dll")] private static extern IntPtr GetStockObject(int index);

    private static IntPtr GetStock(int index) => GetStockObject(index);
}
