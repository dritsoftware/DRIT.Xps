// Usage: MetafileProbe play <file.emf|wmf> <out-prefix> <pixel-width>
// Draws one metafile with GDI+ (out-prefix.gdi.png, the oracle) and with DRIT.Drawing (out-prefix.ours.png) at the same size.
using Ours = DRIT.Drawing;
using OursImaging = DRIT.Drawing.Imaging;

internal static class PlayOne
{
    internal static int Run(string path, string prefix, int width)
    {
        using (var metafile = new System.Drawing.Imaging.Metafile(path))
        {
            var height = Math.Max(1, (int)Math.Round(width * (double)metafile.Height / Math.Max(1, metafile.Width)));
            using var bitmap = new System.Drawing.Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(bitmap))
            {
                g.Clear(System.Drawing.Color.White);
                g.DrawImage(metafile, new System.Drawing.Rectangle(0, 0, width, height));
            }

            bitmap.Save(prefix + ".gdi.png", System.Drawing.Imaging.ImageFormat.Png);
            using var ours = new OursImaging.Metafile(new MemoryStream(File.ReadAllBytes(path)));
            using var bitmap2 = new OursImaging.Bitmap(width, height, DRIT.Drawing.Enums.PixelFormat.Format32bppArgb);
            using (var g = Ours.Graphics.FromImage(bitmap2))
            {
                g.Clear(DRIT.Drawing.Colors.Color.White);
                g.DrawImage(ours, new DRIT.Drawing.Geometry.Rectangle(0, 0, width, height));
            }

            bitmap2.Save(prefix + ".ours.png", OursImaging.ImageFormat.Png);
        }

        return 0;
    }
}
