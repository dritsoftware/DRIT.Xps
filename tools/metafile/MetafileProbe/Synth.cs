// Writes synthetic EMF+ metafiles with GDI+ (System.Drawing), one scene per language feature, in the layout of the corpus folder (manifest.tsv, files/), so that
// `MetafileProbe render` plays them with GDI+ and with DRIT.Drawing and the pictures can be compared. GDI+ is the author of the records and the oracle of the result.
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;

internal static class Synth
{
    private const int W = 400, H = 300;

    private static readonly (string Name, Action<Graphics> Draw)[] Scenes =
    {
        ("shapes", Shapes),
        ("pens", PenStyles),
        ("paths", Paths),
        ("curves", Curves),
        ("gradients", Gradients),
        ("pathgradient", PathGradients),
        ("textures", Textures),
        ("hatches", Hatches),
        ("text", Text),
        ("textformats", TextFormats),
        ("transforms", Transforms),
        ("pageunits", PageUnits),
        ("clips", Clips),
        ("regions", RegionClips),
        ("containers", Containers),
        ("images", Images),
        ("imagepoints", ImagePoints),
        ("nestedmetafile", NestedMetafile),
        ("alpha", Alpha),
        ("alphaplain", AlphaPlain),
    };

    // frames and content that do not match, to find how GDI+ maps the EMF+ coordinates to the picture: a red rectangle of known size at a known place
    private static void Calibration(string files, StringBuilder manifest)
    {
        var cases = new (string Name, RectangleF Frame, MetafileFrameUnit Unit, RectangleF Rect, GraphicsUnit Page)[]
        {
            ("calib-px-same", new RectangleF(0, 0, 400, 300), MetafileFrameUnit.Pixel, new RectangleF(0, 0, 400, 300), GraphicsUnit.Pixel),
            ("calib-px-double-frame", new RectangleF(0, 0, 800, 600), MetafileFrameUnit.Pixel, new RectangleF(0, 0, 400, 300), GraphicsUnit.Pixel),
            ("calib-px-offset", new RectangleF(100, 50, 400, 300), MetafileFrameUnit.Pixel, new RectangleF(100, 50, 200, 150), GraphicsUnit.Pixel),
            ("calib-inch", new RectangleF(0, 0, 4, 3), MetafileFrameUnit.Inch, new RectangleF(0, 0, 4, 3), GraphicsUnit.Inch),
            ("calib-inch-pixelcontent", new RectangleF(0, 0, 4, 3), MetafileFrameUnit.Inch, new RectangleF(0, 0, 192, 144), GraphicsUnit.Pixel),
            ("calib-mm", new RectangleF(0, 0, 100, 75), MetafileFrameUnit.Millimeter, new RectangleF(0, 0, 50, 37.5f), GraphicsUnit.Millimeter),
            ("calib-point", new RectangleF(0, 0, 288, 216), MetafileFrameUnit.Point, new RectangleF(0, 0, 144, 108), GraphicsUnit.Point),
        };
        foreach (var c in cases)
        {
            var file = c.Name + ".emf";
            var path = Path.Combine(files, file);
            using (var reference = Graphics.FromHwnd(IntPtr.Zero))
            {
                var hdc = reference.GetHdc();
                try
                {
                    using var metafile = new Metafile(path, hdc, c.Frame, c.Unit, EmfType.EmfPlusOnly);
                    using var g = Graphics.FromImage(metafile);
                    g.PageUnit = c.Page;
                    g.FillRectangle(Brushes.Red, c.Rect);
                }
                finally
                {
                    reference.ReleaseHdc(hdc);
                }
            }

            manifest.Append($"{file}\t\temf+\tsynth\t{new FileInfo(path).Length}\t0\t\t\t{c.Name}\n");
        }
    }

    public static int Generate(string output, string? filter)
    {
        var files = Path.Combine(output, "files");
        Directory.CreateDirectory(files);
        var manifest = new StringBuilder("file\tsha256\tkind\tgroup\tbytes\trecords\trecord_types\tplus_types\torigin\n");
        foreach (var (name, draw) in Scenes)
        {
            if (filter != null && !name.Contains(filter)) continue;
            foreach (var type in new[] { EmfType.EmfPlusOnly, EmfType.EmfPlusDual })
            {
                var file = name + (type == EmfType.EmfPlusOnly ? "-only" : "-dual") + ".emf";
                var path = Path.Combine(files, file);
                try
                {
                    Write(path, type, draw);
                    manifest.Append($"{file}\t\temf+\tsynth\t{new FileInfo(path).Length}\t0\t\t\t{name}\n");
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine("scene " + name + ": " + e.Message);
                }
            }
        }

        if (filter == null || filter.Contains("calib")) Calibration(files, manifest);
        File.WriteAllText(Path.Combine(output, "manifest.tsv"), manifest.ToString());
        Console.WriteLine("wrote " + output);
        return 0;
    }

    private static void Write(string path, EmfType type, Action<Graphics> draw)
    {
        using var reference = Graphics.FromHwnd(IntPtr.Zero);
        var hdc = reference.GetHdc();
        try
        {
            using var metafile = new Metafile(path, hdc, new RectangleF(0, 0, W, H), MetafileFrameUnit.Pixel, type);
            using var g = Graphics.FromImage(metafile);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            draw(g);
        }
        finally
        {
            reference.ReleaseHdc(hdc);
        }
    }

    // ── scenes ──

    private static void Shapes(Graphics g)
    {
        g.FillRectangle(Brushes.Crimson, 10, 10, 80, 60);
        g.DrawRectangle(new Pen(Color.Navy, 4), 110, 10, 80, 60);
        g.FillEllipse(Brushes.SeaGreen, 210, 10, 80, 60);
        g.DrawEllipse(new Pen(Color.DarkOrange, 3), 310, 10, 80, 60);
        g.FillPie(Brushes.Purple, 10, 90, 100, 100, 20, 250);
        g.DrawPie(new Pen(Color.Black, 2), 130, 90, 100, 100, 30, 120);
        g.DrawArc(new Pen(Color.Teal, 5), 250, 90, 100, 100, 200, 220);
        g.FillPolygon(Brushes.Gold, new[] { new Point(20, 220), new Point(80, 200), new Point(120, 270), new Point(40, 290) });
        g.DrawPolygon(new Pen(Color.Maroon, 3), new[] { new Point(160, 220), new Point(220, 200), new Point(260, 270), new Point(180, 290) });
        g.DrawLines(new Pen(Color.Blue, 2), new[] { new Point(290, 210), new Point(330, 280), new Point(370, 210), new Point(390, 290) });
        g.DrawRectangles(Pens.Black, new[] { new Rectangle(300, 150, 20, 20), new Rectangle(330, 150, 20, 20) });
        g.FillRectangles(Brushes.DarkCyan, new[] { new RectangleF(355.5f, 150.5f, 20, 20), new RectangleF(355.5f, 175.5f, 20, 20) });
    }

    private static void PenStyles(Graphics g)
    {
        int y = 15;
        foreach (var style in new[] { DashStyle.Solid, DashStyle.Dash, DashStyle.Dot, DashStyle.DashDot, DashStyle.DashDotDot })
        {
            g.DrawLine(new Pen(Color.Black, 4) { DashStyle = style }, 10, y, 190, y);
            y += 20;
        }

        var custom = new Pen(Color.Red, 3) { DashPattern = new[] { 4f, 1f, 2f, 3f }, DashOffset = 2 };
        g.DrawLine(custom, 10, y, 190, y); y += 20;
        foreach (var cap in new[] { LineCap.Flat, LineCap.Round, LineCap.Square, LineCap.Triangle })
        {
            g.DrawLine(new Pen(Color.Blue, 10) { StartCap = cap, EndCap = cap }, 30, y, 170, y);
            y += 25;
        }

        int x = 220;
        foreach (var join in new[] { LineJoin.Miter, LineJoin.Bevel, LineJoin.Round })
        {
            g.DrawLines(new Pen(Color.DarkGreen, 12) { LineJoin = join }, new[] { new Point(x, 100), new Point(x + 25, 30), new Point(x + 50, 100) });
            x += 60;
        }

        g.DrawLine(new Pen(Color.Black, 0), 220, 120, 390, 130);
        g.DrawLine(new Pen(Color.Black, 1), 220, 140, 390, 150);
        g.DrawRectangle(new Pen(Color.Black, 12) { Alignment = PenAlignment.Inset }, 230, 170, 60, 50);
        g.DrawRectangle(new Pen(Color.Black, 12) { Alignment = PenAlignment.Center }, 310, 170, 60, 50);
        var compound = new Pen(Color.Black, 12) { CompoundArray = new[] { 0f, 0.3f, 0.6f, 1f } };
        g.DrawLine(compound, 220, 260, 390, 260);
        var matrixPen = new Pen(Color.Purple, 6);
        matrixPen.ScaleTransform(3, 1);
        g.DrawEllipse(matrixPen, 230, 270, 120, 25);
    }

    private static void Paths(Graphics g)
    {
        var star = new GraphicsPath(FillMode.Alternate);
        var points = new List<PointF>();
        for (int i = 0; i < 5; i++)
        {
            double a = -Math.PI / 2 + i * 4 * Math.PI / 5;
            points.Add(new PointF(100 + 80 * (float)Math.Cos(a), 100 + 80 * (float)Math.Sin(a)));
        }

        star.AddPolygon(points.ToArray());
        g.FillPath(Brushes.Orange, star);
        g.DrawPath(new Pen(Color.Black, 2), star);

        var winding = new GraphicsPath(FillMode.Winding);
        winding.AddPolygon(points.Select(p => new PointF(p.X + 200, p.Y)).ToArray());
        g.FillPath(Brushes.LightBlue, winding);
        g.DrawPath(new Pen(Color.Black, 2), winding);

        var figures = new GraphicsPath();
        figures.AddRectangle(new Rectangle(20, 200, 80, 60));
        figures.StartFigure();
        figures.AddEllipse(60, 220, 60, 60);
        figures.StartFigure();
        figures.AddLine(150, 210, 250, 280);
        figures.AddBezier(250, 280, 280, 200, 320, 300, 380, 210);
        figures.CloseFigure();
        g.FillPath(new SolidBrush(Color.FromArgb(160, Color.Green)), figures);
        g.DrawPath(new Pen(Color.DarkRed, 3), figures);
    }

    private static void Curves(Graphics g)
    {
        var pts = new[] { new Point(20, 100), new Point(80, 20), new Point(140, 110), new Point(200, 30), new Point(260, 100) };
        g.DrawCurve(new Pen(Color.Blue, 3), pts);
        g.DrawCurve(new Pen(Color.Red, 3), pts, 1, 2, 0.2f);
        g.DrawClosedCurve(new Pen(Color.Green, 3), new[] { new Point(300, 30), new Point(380, 50), new Point(340, 120) });
        g.FillClosedCurve(Brushes.Gold, new[] { new Point(40, 180), new Point(120, 160), new Point(160, 260), new Point(60, 280) }, FillMode.Winding, 0.7f);
        g.DrawBeziers(new Pen(Color.Purple, 3), new[] { new Point(200, 200), new Point(240, 140), new Point(280, 260), new Point(320, 200), new Point(340, 150), new Point(360, 250), new Point(390, 200) });
    }

    private static void Gradients(Graphics g)
    {
        using (var b = new LinearGradientBrush(new Rectangle(10, 10, 180, 80), Color.Red, Color.Blue, LinearGradientMode.Horizontal))
            g.FillRectangle(b, 10, 10, 180, 80);
        using (var b = new LinearGradientBrush(new Rectangle(210, 10, 180, 80), Color.Yellow, Color.Green, 45f, true))
            g.FillRectangle(b, 210, 10, 180, 80);
        using (var b = new LinearGradientBrush(new Rectangle(10, 110, 180, 80), Color.White, Color.Black, LinearGradientMode.Vertical))
        {
            b.SetBlendTriangularShape(0.3f);
            g.FillRectangle(b, 10, 110, 180, 80);
        }

        using (var b = new LinearGradientBrush(new Rectangle(210, 110, 180, 80), Color.Red, Color.Blue, LinearGradientMode.Horizontal))
        {
            b.InterpolationColors = new ColorBlend { Colors = new[] { Color.Red, Color.Yellow, Color.Lime, Color.Blue }, Positions = new[] { 0f, 0.3f, 0.7f, 1f } };
            g.FillRectangle(b, 210, 110, 180, 80);
        }

        using (var b = new LinearGradientBrush(new Rectangle(10, 210, 90, 40), Color.Orange, Color.Purple, LinearGradientMode.Horizontal))
        {
            b.WrapMode = WrapMode.TileFlipX;
            b.RotateTransform(20);
            b.ScaleTransform(0.6f, 1);
            g.FillRectangle(b, 10, 210, 380, 80);
        }

        using (var b = new LinearGradientBrush(new Rectangle(250, 215, 130, 70), Color.FromArgb(255, Color.Red), Color.FromArgb(0, Color.Red), LinearGradientMode.Horizontal))
            g.FillEllipse(b, 250, 215, 130, 70);
    }

    private static void PathGradients(Graphics g)
    {
        var path = new GraphicsPath();
        path.AddEllipse(10, 10, 180, 130);
        using (var b = new PathGradientBrush(path))
        {
            b.CenterColor = Color.White;
            b.SurroundColors = new[] { Color.DarkBlue };
            g.FillEllipse(b, 10, 10, 180, 130);
        }

        using (var b = new PathGradientBrush(new[] { new PointF(300, 10), new PointF(390, 80), new PointF(340, 140), new PointF(250, 130), new PointF(220, 60) }))
        {
            b.CenterColor = Color.Yellow;
            b.CenterPoint = new PointF(290, 70);
            b.SurroundColors = new[] { Color.Red, Color.Green, Color.Blue, Color.Black, Color.Orange };
            g.FillRectangle(b, 210, 5, 190, 150);
        }

        var star = new GraphicsPath();
        star.AddPolygon(new[] { new PointF(100, 160), new PointF(130, 230), new PointF(200, 230), new PointF(145, 270), new PointF(165, 295), new PointF(100, 255), new PointF(35, 295), new PointF(55, 270), new PointF(0, 230), new PointF(70, 230) });
        using (var b = new PathGradientBrush(star))
        {
            b.CenterColor = Color.Red;
            b.SurroundColors = new[] { Color.Yellow };
            b.FocusScales = new PointF(0.3f, 0.3f);
            g.FillPath(b, star);
        }
    }

    private static Bitmap CheckerBitmap()
    {
        var bmp = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
                bmp.SetPixel(x, y, ((x / 4 + y / 4) % 2 == 0) ? Color.FromArgb(255, 220, 40, 40) : Color.FromArgb(200, 30, 30, 200));
        return bmp;
    }

    private static void Textures(Graphics g)
    {
        using var bmp = CheckerBitmap();
        using (var b = new TextureBrush(bmp)) g.FillRectangle(b, 10, 10, 180, 130);
        using (var b = new TextureBrush(bmp, WrapMode.TileFlipXY))
        {
            b.ScaleTransform(2, 2);
            g.FillEllipse(b, 210, 10, 180, 130);
        }

        using (var b = new TextureBrush(bmp, WrapMode.Clamp)) { b.TranslateTransform(60, 170); g.FillRectangle(b, 10, 160, 180, 130); }
    }

    private static void Hatches(Graphics g)
    {
        int i = 0;
        foreach (var style in new[] { HatchStyle.Horizontal, HatchStyle.Vertical, HatchStyle.ForwardDiagonal, HatchStyle.Cross, HatchStyle.DiagonalCross, HatchStyle.Percent50,
                     HatchStyle.LightUpwardDiagonal, HatchStyle.WideDownwardDiagonal, HatchStyle.DashedHorizontal, HatchStyle.SmallCheckerBoard, HatchStyle.Trellis, HatchStyle.Divot })
        {
            using var b = new HatchBrush(style, Color.Black, Color.LightYellow);
            g.FillRectangle(b, 10 + (i % 4) * 98, 10 + (i / 4) * 98, 90, 90);
            i++;
        }
    }

    private static void Text(Graphics g)
    {
        using var arial = new Font("Arial", 20, FontStyle.Regular, GraphicsUnit.Pixel);
        using var times = new Font("Times New Roman", 24, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel);
        using var small = new Font("Arial", 10, FontStyle.Underline | FontStyle.Strikeout, GraphicsUnit.Point);
        g.DrawString("Hello, EMF+ world", arial, Brushes.Black, 10, 10);
        g.DrawString("Bold italic serif", times, Brushes.DarkBlue, 10, 50);
        g.DrawString("Points, underline", small, Brushes.DarkRed, 10, 100);
        using var big = new Font("Verdana", 36, GraphicsUnit.Pixel);
        g.DrawString("Gradient", big, new LinearGradientBrush(new Rectangle(10, 130, 200, 50), Color.Red, Color.Blue, LinearGradientMode.Horizontal), 10, 130);
        g.RotateTransform(-20);
        g.DrawString("Rotated text", arial, Brushes.Green, 20, 250);
        g.ResetTransform();
        g.DrawString("Wrapped text in a layout rectangle that is quite narrow", arial, Brushes.Black, new RectangleF(230, 20, 160, 150));
        g.DrawRectangle(Pens.Gray, 230, 20, 160, 150);
        g.DrawString("Äöü ÿ € ✓ 日本", arial, Brushes.Black, 10, 200);
    }

    private static void TextFormats(Graphics g)
    {
        using var font = new Font("Arial", 16, GraphicsUnit.Pixel);
        int i = 0;
        foreach (var align in new[] { StringAlignment.Near, StringAlignment.Center, StringAlignment.Far })
        {
            foreach (var line in new[] { StringAlignment.Near, StringAlignment.Center, StringAlignment.Far })
            {
                var rect = new RectangleF(10 + (i % 3) * 130, 10 + (i / 3) * 70, 120, 60);
                using var format = new StringFormat { Alignment = align, LineAlignment = line };
                g.DrawRectangle(Pens.LightGray, Rectangle.Round(rect));
                g.DrawString("Abc def", font, Brushes.Black, rect, format);
                i++;
            }
        }

        using var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
        g.DrawString("A long line that does not fit and is trimmed", font, Brushes.DarkRed, new RectangleF(10, 240, 200, 24), nowrap);
        using var vertical = new StringFormat(StringFormatFlags.DirectionVertical);
        g.DrawString("Vertical", font, Brushes.DarkBlue, new RectangleF(360, 10, 30, 200), vertical);
        using var tabs = new StringFormat();
        tabs.SetTabStops(0, new[] { 50f, 50f });
        g.DrawString("a\tb\tc", font, Brushes.Black, new RectangleF(230, 240, 150, 24), tabs);
    }

    private static void Transforms(Graphics g)
    {
        var pen = new Pen(Color.Black, 4);
        g.TranslateTransform(60, 60);
        g.DrawRectangle(pen, -40, -30, 80, 60);
        g.RotateTransform(30);
        g.DrawRectangle(pen, -40, -30, 80, 60);
        g.ScaleTransform(1.5f, 0.5f);
        g.FillEllipse(Brushes.Orange, -40, -30, 80, 60);
        g.ResetTransform();
        g.MultiplyTransform(new Matrix(1, 0.3f, 0, 1, 200, 40));
        g.DrawRectangle(new Pen(Color.Blue, 3), 0, 0, 80, 60);
        g.TranslateTransform(100, 100, MatrixOrder.Append);
        g.FillRectangle(Brushes.Green, 0, 0, 40, 40);
        g.ResetTransform();
        g.ScaleTransform(2, 1);
        g.DrawEllipse(new Pen(Color.Red, 5), 10, 200, 60, 60);
    }

    private static void PageUnits(Graphics g)
    {
        g.PageUnit = GraphicsUnit.Millimeter;
        g.DrawRectangle(new Pen(Color.Black, 0.5f), 5, 5, 40, 20);
        g.PageUnit = GraphicsUnit.Inch;
        g.PageScale = 1;
        g.FillRectangle(Brushes.Orange, 0.3f, 0.5f, 0.8f, 0.5f);
        g.PageUnit = GraphicsUnit.Point;
        g.PageScale = 2;
        g.DrawEllipse(new Pen(Color.Blue, 1.5f), 40, 40, 60, 40);
        g.PageUnit = GraphicsUnit.Pixel;
        g.PageScale = 1;
        g.DrawRectangle(Pens.Red, 300, 200, 50, 50);
    }

    private static void Clips(Graphics g)
    {
        g.SetClip(new Rectangle(20, 20, 160, 120));
        g.FillRectangle(Brushes.CornflowerBlue, 0, 0, 400, 300);
        g.SetClip(new Rectangle(100, 80, 160, 120), CombineMode.Exclude);
        g.FillEllipse(Brushes.OrangeRed, 0, 0, 300, 300);
        g.ResetClip();
        var path = new GraphicsPath();
        path.AddEllipse(220, 20, 160, 120);
        g.SetClip(path);
        g.FillRectangle(Brushes.Green, 200, 0, 200, 300);
        g.TranslateClip(0, 150);
        g.FillRectangle(Brushes.Purple, 200, 0, 200, 300);
        g.ResetClip();
        g.TranslateTransform(20, 200);
        g.SetClip(new Rectangle(0, 0, 100, 60));
        g.RotateTransform(15);
        g.FillRectangle(Brushes.Black, 0, 0, 300, 300);
    }

    private static void RegionClips(Graphics g)
    {
        using var a = new Region(new Rectangle(20, 20, 150, 120));
        a.Union(new Rectangle(100, 80, 150, 120));
        g.SetClip(a, CombineMode.Replace);
        g.FillRectangle(Brushes.SteelBlue, 0, 0, 400, 300);
        using var b = new Region(new Rectangle(20, 20, 150, 120));
        b.Xor(new Rectangle(60, 60, 150, 120));
        g.ResetClip();
        g.TranslateTransform(150, 0);
        g.SetClip(b, CombineMode.Replace);
        g.FillRectangle(Brushes.Tomato, 0, 0, 400, 300);
        g.ResetClip();
        using var c = new Region(new Rectangle(20, 200, 200, 80));
        c.Complement(new Rectangle(60, 220, 100, 40));
        g.FillRegion(Brushes.Gold, c);
        using var path = new GraphicsPath();
        path.AddEllipse(260, 190, 120, 90);
        using var d = new Region(path);
        g.FillRegion(new HatchBrush(HatchStyle.Cross, Color.Black, Color.White), d);
    }

    private static void Containers(Graphics g)
    {
        g.DrawRectangle(Pens.Black, 10, 10, 380, 280);
        var s = g.Save();
        g.TranslateTransform(50, 50);
        g.SetClip(new Rectangle(0, 0, 100, 60));
        g.FillRectangle(Brushes.Red, 0, 0, 200, 200);
        g.Restore(s);
        var c = g.BeginContainer(new RectangleF(200, 20, 160, 120), new RectangleF(0, 0, 100, 100), GraphicsUnit.Pixel);
        g.FillRectangle(Brushes.Blue, 0, 0, 100, 100);
        g.DrawEllipse(new Pen(Color.Yellow, 4), 10, 10, 80, 80);
        g.EndContainer(c);
        var d = g.BeginContainer();
        g.ScaleTransform(0.5f, 0.5f);
        g.FillRectangle(Brushes.Green, 100, 400, 200, 100);
        g.EndContainer(d);
        g.FillRectangle(Brushes.Black, 20, 270, 30, 15);
    }

    private static void Images(Graphics g)
    {
        using var bmp = CheckerBitmap();
        g.DrawImage(bmp, new Rectangle(10, 10, 160, 160));
        g.DrawImage(bmp, new Rectangle(190, 10, 80, 80), new Rectangle(4, 4, 8, 8), GraphicsUnit.Pixel);
        using var indexed = new Bitmap(8, 8, PixelFormat.Format8bppIndexed);
        var palette = indexed.Palette;
        for (int i = 0; i < 256; i++) palette.Entries[i] = Color.FromArgb(255, i, 255 - i, 128);
        indexed.Palette = palette;
        var data = indexed.LockBits(new Rectangle(0, 0, 8, 8), ImageLockMode.WriteOnly, PixelFormat.Format8bppIndexed);
        var bytes = new byte[data.Stride * 8];
        for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) bytes[y * data.Stride + x] = (byte)((x + y * 8) * 4);
        Marshal.Copy(bytes, 0, data.Scan0, bytes.Length);
        indexed.UnlockBits(data);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(indexed, new Rectangle(290, 10, 90, 90));
        var attributes = new ImageAttributes();
        attributes.SetColorMatrix(new ColorMatrix(new[] { new[] { 0f, 0, 1, 0, 0 }, new[] { 0f, 1, 0, 0, 0 }, new[] { 1f, 0, 0, 0, 0 }, new[] { 0f, 0, 0, 0.5f, 0 }, new[] { 0f, 0, 0, 0, 1 } }));
        g.DrawImage(bmp, new Rectangle(10, 190, 100, 100), 0, 0, 16, 16, GraphicsUnit.Pixel, attributes);
        g.DrawImage(bmp, 130, 190);
    }

    private static void ImagePoints(Graphics g)
    {
        using var bmp = CheckerBitmap();
        g.DrawImage(bmp, new[] { new PointF(40, 20), new PointF(180, 50), new PointF(20, 140) });
        g.DrawImage(bmp, new[] { new PointF(250, 20), new PointF(380, 20), new PointF(250, 120) }, new Rectangle(0, 0, 16, 16), GraphicsUnit.Pixel);
        g.RotateTransform(10);
        g.DrawImage(bmp, new Rectangle(100, 190, 120, 80));
    }

    private static void NestedMetafile(Graphics g)
    {
        var inner = Path.Combine(Path.GetTempPath(), "inner-" + Guid.NewGuid().ToString("N") + ".emf");
        using (var reference = Graphics.FromHwnd(IntPtr.Zero))
        {
            var hdc = reference.GetHdc();
            try
            {
                using var mf = new Metafile(inner, hdc, new RectangleF(0, 0, 100, 100), MetafileFrameUnit.Pixel, EmfType.EmfPlusOnly);
                using var ig = Graphics.FromImage(mf);
                ig.FillEllipse(Brushes.Red, 5, 5, 90, 90);
                ig.DrawLine(new Pen(Color.Black, 6), 0, 0, 100, 100);
            }
            finally
            {
                reference.ReleaseHdc(hdc);
            }
        }

        using (var image = new Metafile(inner))
        {
            g.DrawImage(image, new Rectangle(20, 20, 160, 160));
            g.DrawImage(image, new Rectangle(220, 40, 100, 200));
        }

        File.Delete(inner);
    }

    private static void AlphaPlain(Graphics g)
    {
        g.Clear(Color.FromArgb(255, 230, 240, 255));
        g.FillRectangle(new SolidBrush(Color.FromArgb(128, Color.Red)), 20, 20, 150, 150);
        g.FillRectangle(new SolidBrush(Color.FromArgb(128, Color.Blue)), 100, 80, 150, 150);
        g.DrawLine(new Pen(Color.FromArgb(100, Color.Black), 20), 20, 250, 380, 250);
    }

    private static void Alpha(Graphics g)
    {
        g.Clear(Color.FromArgb(255, 230, 240, 255));
        g.FillRectangle(new SolidBrush(Color.FromArgb(128, Color.Red)), 20, 20, 150, 150);
        g.FillRectangle(new SolidBrush(Color.FromArgb(128, Color.Blue)), 100, 80, 150, 150);
        g.DrawLine(new Pen(Color.FromArgb(100, Color.Black), 20), 20, 250, 380, 250);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.FillRectangle(new SolidBrush(Color.FromArgb(128, Color.Green)), 280, 20, 100, 100);
        g.CompositingMode = CompositingMode.SourceOver;
        using var hatch = new HatchBrush(HatchStyle.Percent50, Color.FromArgb(200, Color.Black), Color.FromArgb(0, Color.White));
        g.FillRectangle(hatch, 280, 140, 100, 80);
    }
}
