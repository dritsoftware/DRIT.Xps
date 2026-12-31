// Usage: ProbeGdi <file.emf|file.wmf> <out.png> <pixel-width> [pixel-height]
// Plays the metafile with GDI+ onto a white bitmap of the given size (the height follows the metafile's aspect ratio when it is not given) and writes a PNG.
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static class Program
{
    private static byte[] CopyData(IntPtr data, int size)
    {
        var bytes = new byte[size];
        System.Runtime.InteropServices.Marshal.Copy(data, bytes, 0, size);
        return bytes;
    }

    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--recordclip")
        {
            using (var screen = Graphics.FromHwnd(IntPtr.Zero))
            {
                var hdc = screen.GetHdc();
                using var recorded = new Metafile(Path.GetFullPath(args[1]), hdc, new RectangleF(0, 0, 200, 100), MetafileFrameUnit.Pixel, EmfType.EmfPlusDual);
                screen.ReleaseHdc(hdc);
                using var g = Graphics.FromImage(recorded);
                g.Clear(Color.FromArgb(255, 230, 230, 255));
                using var path = new System.Drawing.Drawing2D.GraphicsPath();
                path.AddEllipse(20, 10, 80, 80);
                g.SetClip(path, System.Drawing.Drawing2D.CombineMode.Replace);
                g.FillRectangle(Brushes.Red, 0, 0, 200, 100);
            }

            return 0;
        }

        if (args.Length == 5 && args[0] == "--gdiplay")
        {
            return Gdi.PlayWithGdi(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]), int.Parse(args[3]), int.Parse(args[4]));
        }

        if (args.Length == 2 && args[0] == "--recordwmfall")
        {
            return GdiAll.Record(Path.GetFullPath(args[1]));
        }

        if (args.Length == 2 && args[0] == "--recordwmf")
        {
            return Gdi.RecordWmf(Path.GetFullPath(args[1]));
        }

        if (args.Length == 2 && args[0] == "--enum")
        {
            using var file = new Metafile(Path.GetFullPath(args[1]));
            Console.WriteLine("type " + file.GetMetafileHeader().Type + " dpi " + file.GetMetafileHeader().DpiX + "x" + file.GetMetafileHeader().DpiY + " bounds " + file.GetMetafileHeader().Bounds + " size " + file.Width + "x" + file.Height);
            using var bmp = new Bitmap(200, 100);
            using var g = Graphics.FromImage(bmp);
            g.EnumerateMetafile(file, new Point(0, 0), (recordType, flags, dataSize, data, callbackData) =>
            {
                Console.WriteLine("  " + recordType + " flags=" + flags + " data=" + dataSize);
                file.PlayRecord(recordType, flags, dataSize, data == IntPtr.Zero ? null : CopyData(data, dataSize));
                return true;
            });
            return 0;
        }

        if (args.Length == 2 && args[0] == "--png")
        {
            using var png = new Bitmap(Path.GetFullPath(args[1]));
            Console.WriteLine(png.Width + "x" + png.Height + " " + png.PixelFormat + " pixel(2,2)=" + png.GetPixel(2, 2) + " pixel(15,2)=" + png.GetPixel(15, 2));
            return 0;
        }

        if (args.Length == 2 && args[0] == "--record")
        {
            // a reference: what GDI+ itself writes for a translucent image drawn into an EMF+ dual metafile
            using var reference = new Bitmap(20, 20, PixelFormat.Format32bppArgb);
            for (var y = 0; y < 20; y++) for (var x = 0; x < 20; x++) reference.SetPixel(x, y, x < 10 ? Color.FromArgb(255, 255, 0, 0) : Color.FromArgb(0, 0, 255, 0));
            using (var screen = Graphics.FromHwnd(IntPtr.Zero))
            {
                var hdc = screen.GetHdc();
                using var recorded = new Metafile(Path.GetFullPath(args[1]), hdc, new RectangleF(0, 0, 200, 100), MetafileFrameUnit.Pixel, EmfType.EmfPlusDual);
                screen.ReleaseHdc(hdc);
                using var g = Graphics.FromImage(recorded);
                g.Clear(Color.FromArgb(255, 230, 230, 255));
                g.DrawImage(reference, new RectangleF(10, 10, 80, 80));
            }

            return 0;
        }

        if (args.Length < 3)
        {
            Console.Error.WriteLine("usage: ProbeGdi <file.emf|file.wmf> <out.png> <pixel-width> [pixel-height]");
            return 2;
        }

        using var metafile = new Metafile(Path.GetFullPath(args[0]));
        var width = int.Parse(args[2]);
        var height = args.Length > 3 ? int.Parse(args[3]) : (int)Math.Round(width * (double)metafile.Height / metafile.Width);
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(metafile, new Rectangle(0, 0, width, height));
        }

        bitmap.Save(Path.GetFullPath(args[1]), ImageFormat.Png);
        Console.WriteLine(args[1] + " " + width + "x" + height);
        return 0;
    }
}
