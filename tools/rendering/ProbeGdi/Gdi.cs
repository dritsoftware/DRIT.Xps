using System.Runtime.InteropServices;

// Writes a WMF with GDI itself (CreateMetaFile): what the records of a real metafile look like, to compare with the ones our writer makes byte by byte.
internal static class Gdi
{
    [DllImport("gdi32.dll")] private static extern IntPtr CreateMetaFileW(string? file);
    [DllImport("gdi32.dll")] private static extern IntPtr CloseMetaFile(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern uint GetMetaFileBitsEx(IntPtr hmf, uint size, byte[]? bits);
    [DllImport("gdi32.dll")] private static extern bool DeleteMetaFile(IntPtr hmf);
    [DllImport("gdi32.dll")] private static extern int SetMapMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")] private static extern bool SetWindowExtEx(IntPtr hdc, int x, int y, IntPtr size);
    [DllImport("gdi32.dll")] private static extern bool SetWindowOrgEx(IntPtr hdc, int x, int y, IntPtr point);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateEllipticRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern int CombineRgn(IntPtr dest, IntPtr a, IntPtr b, int mode);
    [DllImport("gdi32.dll")] private static extern int SelectClipRgn(IntPtr hdc, IntPtr rgn);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(int color);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern IntPtr GetStockObject(int index);
    [DllImport("gdi32.dll")] private static extern bool Polygon(IntPtr hdc, int[] points, int count);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")] private static extern int StretchDIBits(IntPtr hdc, int xd, int yd, int wd, int hd, int xs, int ys, int ws, int hs, byte[] bits, byte[] info, uint usage, uint rop);

    [DllImport("gdi32.dll")] private static extern IntPtr SetMetaFileBitsEx(uint size, byte[] data);
    [DllImport("gdi32.dll")] private static extern bool PlayMetaFile(IntPtr hdc, IntPtr hmf);
    [DllImport("gdi32.dll")] private static extern bool SetViewportExtEx(IntPtr hdc, int x, int y, IntPtr size);
    [DllImport("gdi32.dll")] private static extern bool SetViewportOrgEx(IntPtr hdc, int x, int y, IntPtr point);

    /// <summary>Plays a placeable WMF with GDI itself (PlayMetaFile) into a white bitmap: GDI is the reference for what a WMF means, GDI+ is only one consumer.</summary>
    internal static int PlayWithGdi(string path, string png, int width, int height)
    {
        var bytes = File.ReadAllBytes(path);
        var body = bytes.Skip(22).ToArray(); // the placeable header is for applications, not for the metafile
        using var bitmap = new System.Drawing.Bitmap(width, height);
        using (var g = System.Drawing.Graphics.FromImage(bitmap))
        {
            g.Clear(System.Drawing.Color.White);
            var hdc = g.GetHdc();
            SetMapMode(hdc, 8);
            SetViewportOrgEx(hdc, 0, 0, IntPtr.Zero);
            SetViewportExtEx(hdc, width, height, IntPtr.Zero);
            var hmf = SetMetaFileBitsEx((uint)body.Length, body);
            PlayMetaFile(hdc, hmf);
            DeleteMetaFile(hmf);
            g.ReleaseHdc(hdc);
        }

        bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        return 0;
    }

    internal static int RecordWmf(string path)
    {
        var hdc = CreateMetaFileW(null);
        SetMapMode(hdc, 8);
        SetWindowOrgEx(hdc, 0, 0, IntPtr.Zero);
        SetWindowExtEx(hdc, 200, 100, IntPtr.Zero);

        // a clip region of two parts (an ellipse and a rectangle), a polygon with a solid brush, an image
        var ellipse = CreateEllipticRgn(20, 10, 100, 90);
        var rectangle = CreateRectRgn(120, 20, 180, 60);
        var both = CreateRectRgn(0, 0, 0, 0);
        CombineRgn(both, ellipse, rectangle, 2); // RGN_OR
        SelectClipRgn(hdc, both);
        var brush = CreateSolidBrush(0x0000FF);
        var old = SelectObject(hdc, brush);
        Polygon(hdc, new[] { 0, 0, 200, 0, 200, 100, 0, 100 }, 4);
        SelectObject(hdc, old);

        var info = new byte[40];
        BitConverter.GetBytes(40).CopyTo(info, 0);
        BitConverter.GetBytes(2).CopyTo(info, 4);
        BitConverter.GetBytes(2).CopyTo(info, 8);
        BitConverter.GetBytes((short)1).CopyTo(info, 12);
        BitConverter.GetBytes((short)24).CopyTo(info, 14);
        var bits = new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 0, 0, 255, 0, 0, 0, 0, 0 }; // 2 rows of 2 pixels + padding
        SetStretchBltMode(hdc, 4);
        StretchDIBits(hdc, 10, 10, 40, 40, 0, 0, 2, 2, bits, info, 0, 0x00CC0020);

        var hmf = CloseMetaFile(hdc);
        var size = GetMetaFileBitsEx(hmf, 0, null);
        var data = new byte[size];
        GetMetaFileBitsEx(hmf, size, data);
        File.WriteAllBytes(path, data);
        DeleteMetaFile(hmf);
        DeleteObject(ellipse);
        DeleteObject(rectangle);
        DeleteObject(both);
        DeleteObject(brush);
        return 0;
    }
}
