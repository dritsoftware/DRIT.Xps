// Usage: MetafileProbe emfplus <out-folder>
// Writes small pictures with SvgImage as EMF with EMF+ records (dual) and as classic EMF, and plays each with GDI+ (the oracle) and DRIT.Drawing: out/<scene>.<mode>.emf, .gdi.png, .ours.png.
using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Drawing.Pens;
using DRIT.Drawing.Vector.Emf;
using Ours = DRIT.Drawing;
using Color = DRIT.Drawing.Colors.Color;
using SolidBrush = DRIT.Drawing.Brushes.SolidBrush;
using Pen = DRIT.Drawing.Pens.Pen;
using RectangleF = DRIT.Drawing.Geometry.RectangleF;
using PointF = DRIT.Drawing.Geometry.PointF;
using OursImaging = DRIT.Drawing.Imaging;

internal static class EmfPlusExperiment
{
    internal static int Run(string output)
    {
        Directory.CreateDirectory(output);
        var scenes = new Dictionary<string, Action<Ours.Graphics>>
        {
            ["alpha-fill"] = g =>
            {
                g.FillRectangle(new SolidBrush(Color.FromArgb(255, 0, 0, 200)), 20, 20, 100, 100);
                g.FillRectangle(new SolidBrush(Color.FromArgb(128, 255, 0, 0)), 70, 70, 100, 100);
            },
            ["alpha-stroke"] = g =>
            {
                g.DrawLine(new Pen(Color.FromArgb(128, 255, 0, 0), 20f), 20, 20, 180, 180);
            },
            ["clip-path"] = g =>
            {
                using var clip = new GraphicsPath();
                clip.AddEllipse(30, 30, 140, 140);
                g.SetClip(clip);
                g.FillRectangle(new SolidBrush(Color.FromArgb(255, 220, 120, 0)), 0, 0, 200, 100);
                g.FillRectangle(new SolidBrush(Color.FromArgb(255, 0, 90, 160)), 0, 100, 200, 100);
            },
            ["clip-rect"] = g =>
            {
                g.SetClip(new RectangleF(50, 50, 100, 100));
                g.FillEllipse(new SolidBrush(Color.FromArgb(255, 100, 0, 160)), 20, 20, 160, 160);
            },
            ["gradient"] = g =>
            {
                using var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(200, 0), Color.FromArgb(255, 255, 0, 0), Color.FromArgb(255, 0, 0, 255));
                g.FillRectangle(brush, 10, 10, 180, 180);
            },
            ["scaled-world"] = g =>
            {
                g.ScaleTransform(2f, 2f);
                g.FillRectangle(new SolidBrush(Color.FromArgb(255, 20, 140, 200)), 10, 10, 60, 60);
                g.DrawEllipse(new Pen(Color.Black, 3f), 20, 40, 60, 40);
            },
            ["path-fill"] = g =>
            {
                using var path = new GraphicsPath();
                path.AddEllipse(20, 20, 160, 100);
                path.AddRectangle(new RectangleF(60, 60, 80, 120));
                g.FillPath(new SolidBrush(Color.FromArgb(255, 30, 120, 30)), path);
            },
        };

        foreach (var (name, draw) in scenes)
        {
            // "lo": a canvas of 200 pixels at 96 dpi (logical units are pixels); "hi": the same picture on a canvas of 1,250 pixels at 600 dpi under a world scale, which is what a converted XPS page is
            foreach (var (variant, canvas, dpi, scale) in new[] { ("lo", 200, 96f, 1f), ("hi", 1250, 600f, 6.25f) })
            foreach (var mode in new[] { EmfOutputMode.Classic, EmfOutputMode.EmfPlusDual })
            {
                try
                {
                    using var image = new SvgImage(canvas, canvas, dpi, dpi) { EmfOutputMode = mode };
                    using (var g = image.CreateGraphics())
                    {
                        g.Clear(Color.White);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.ScaleTransform(scale, scale);
                        draw(g);
                    }

                    var prefix = Path.Combine(output, name + "-" + variant + "." + (mode == EmfOutputMode.Classic ? "classic" : "plus"));
                    using (var stream = File.Create(prefix + ".emf")) image.Save(stream, OursImaging.ImageFormat.Emf);
                    if (mode != EmfOutputMode.Classic)
                    {
                        using var gdi = new System.Drawing.Imaging.Metafile(prefix + ".emf");
                        var header = gdi.GetMetafileHeader();
                        Console.WriteLine(name + "-" + variant + ": GDI+ sees " + header.Type + " plus=" + header.IsEmfPlus() + " dual=" + header.IsEmfPlusDual() + " dpi " + header.DpiX + "x" + header.DpiY + " bounds " + header.Bounds);
                    }
                    PlayOne.Run(prefix + ".emf", prefix, 200);
                }
                catch (Exception e)
                {
                    Console.WriteLine(name + " " + mode + ": " + e.GetType().Name + " " + e.Message);
                }
            }
        }

        return 0;
    }
}
