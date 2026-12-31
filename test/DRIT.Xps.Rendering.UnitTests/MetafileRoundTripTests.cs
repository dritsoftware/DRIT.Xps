using System.Text;
using DRIT.Drawing;
using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Drawing.Pens;
using DRIT.Drawing.Text;
using DRIT.Xps.Rendering.Conversion;
using DrawingFont = DRIT.Drawing.Text.Font;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// A metafile that is converted to XPS and written back as a metafile draws what it drew before, record family by record family. Both are drawn by the same player at the same size, so the
/// difference is what the two conversions add.
/// </summary>
[TestClass]
public sealed class MetafileRoundTripTests
{
    private const int Width = 400;
    private const int Height = 300;

    // a metafile of the picture that `draw` makes, in the format asked for
    private static byte[] Original(XpsImageSaveFormat format, Action<Graphics> draw)
    {
        using var image = new SvgImage(Width, Height, 96f, 96f);
        using (var graphics = image.CreateGraphics())
        {
            graphics.Clear(Color.White);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            draw(graphics);
        }

        using var stream = new MemoryStream();
        image.Save(stream, format == XpsImageSaveFormat.Wmf ? ImageFormat.Wmf : ImageFormat.Emf);
        return stream.ToArray();
    }

    // the way back: the metafile to XPS and from there to a metafile again
    private static byte[] Back(byte[] original, XpsImageSaveFormat format, bool textAsText = false, XpsRenderDiagnostics? diagnostics = null)
    {
        var imported = XpsMetafileImporter.Import(original);
        return imported.Package.RenderToImage(new XpsImageSaveOptions(format) { TextAsText = textAsText, Diagnostics = diagnostics });
    }

    private static double Difference(byte[] original, byte[] back, XpsImageSaveFormat format)
    {
        using var a = VectorRoundTrip.Rasterize(original, format, Width, Height);
        using var b = VectorRoundTrip.Rasterize(back, format, Width, Height);
        Assert.IsTrue(Ink(a) > 0.01, format + ": the original is blank, so nothing is compared");
        Assert.IsTrue(Ink(b) > 0.01, format + ": the way back is blank");
        return VectorRoundTrip.TolerantDifference(a, b);
    }

    // the share of pixels that are not white
    private static double Ink(Bitmap bitmap)
    {
        var count = 0;
        for (var y = 0; y < bitmap.Height; y += 2)
        {
            for (var x = 0; x < bitmap.Width; x += 2)
            {
                var c = bitmap.GetPixel(x, y);
                if (c.A > 0 && (c.R < 240 || c.G < 240 || c.B < 240)) count++;
            }
        }

        return count / (bitmap.Width / 2.0 * (bitmap.Height / 2.0));
    }

    private static void AssertSame(Action<Graphics> draw, XpsImageSaveFormat format, double tolerance = 0.01)
    {
        var original = Original(format, draw);
        var back = Back(original, format);
        var difference = Difference(original, back, format);
        Assert.IsTrue(difference <= tolerance, format + ": " + difference.ToString("P2") + " of the pixels differ (limit " + tolerance.ToString("P2") + ")");
    }

    private static void ForBoth(Action<Graphics> draw, double emf = 0.01, double wmf = 0.01)
    {
        AssertSame(draw, XpsImageSaveFormat.Emf, emf);
        AssertSame(draw, XpsImageSaveFormat.Wmf, wmf);
    }

    [TestMethod]
    public void FilledAndStrokedShapes_AreTheSameAfterTheRoundTrip()
    {
        ForBoth(g =>
        {
            using var fill = new SolidBrush(Color.FromArgb(255, 200, 40, 40));
            using var blue = new SolidBrush(Color.FromArgb(255, 30, 60, 200));
            using var pen = new Pen(Color.FromArgb(255, 10, 120, 10), 6f);
            g.FillRectangle(fill, 30, 30, 140, 90);
            g.FillEllipse(blue, 200, 40, 150, 100);
            g.DrawEllipse(pen, 40, 160, 120, 100);
            g.DrawLine(pen, 200, 180, 360, 270);
            g.FillPolygon(fill, new[] { new PointF(250, 160), new PointF(330, 200), new PointF(280, 280) });
        });
    }

    [TestMethod]
    public void CurvesAndDashes_AreTheSameAfterTheRoundTrip()
    {
        ForBoth(g =>
        {
            using var pen = new Pen(Color.Black, 4f) { DashStyle = DashStyle.Dash };
            using var path = new GraphicsPath();
            path.AddBezier(20, 250, 100, 20, 250, 280, 380, 40);
            g.DrawPath(pen, path);
            using var round = new Pen(Color.FromArgb(255, 160, 0, 120), 10f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(round, new[] { new PointF(40, 60), new PointF(120, 140), new PointF(60, 200) });
        });
    }

    [TestMethod]
    public void ARotatedAndScaledWorld_IsTheSameAfterTheRoundTrip()
    {
        ForBoth(g =>
        {
            using var fill = new SolidBrush(Color.FromArgb(255, 20, 140, 200));
            g.TranslateTransform(200, 150);
            g.RotateTransform(30);
            g.ScaleTransform(1.5f, 0.6f);
            g.FillRectangle(fill, -80, -50, 160, 100);
        });
    }

    [TestMethod]
    [DataRow(HatchStyle.ForwardDiagonal)]
    [DataRow(HatchStyle.BackwardDiagonal)]
    [DataRow(HatchStyle.Cross)]
    [DataRow(HatchStyle.DiagonalCross)]
    [DataRow(HatchStyle.Percent50)]
    [DataRow(HatchStyle.LargeCheckerBoard)]
    public void AHatchBrush_IsAHatchBrushAgainAfterTheRoundTrip(HatchStyle style)
    {
        void Draw(Graphics g)
        {
            using var hatch = new HatchBrush(style, Color.FromArgb(255, 200, 30, 30), Color.White);
            g.FillRectangle(hatch, 30, 30, 340, 240);
        }

        var original = Original(XpsImageSaveFormat.Emf, Draw);
        var back = Back(original, XpsImageSaveFormat.Emf);

        var types = VectorRoundTrip.EmfRecordTypes(back);
        Assert.IsTrue(types.Contains(39) || types.Contains(94), "a brush of the hatch (EMR_CREATEBRUSHINDIRECT or EMR_CREATEDIBPATTERNBRUSHPT)");
        Assert.IsFalse(types.Contains(81), "no image for the repeats of the tile (EMR_STRETCHDIBITS)");
        Assert.IsTrue(Difference(original, back, XpsImageSaveFormat.Emf) < 0.05, "the hatch is the one that was drawn");
    }

    [TestMethod]
    public void AClippedFill_IsTheSameAfterTheRoundTrip_AndStaysAClip()
    {
        void Draw(Graphics g)
        {
            using var clip = new GraphicsPath();
            clip.AddEllipse(60, 40, 280, 220);
            g.SetClip(clip);
            using var fill = new SolidBrush(Color.FromArgb(255, 220, 120, 0));
            g.FillRectangle(fill, 0, 0, 400, 150);
            using var other = new SolidBrush(Color.FromArgb(255, 0, 90, 160));
            g.FillRectangle(other, 0, 150, 400, 150);
        }

        ForBoth(Draw);

        var back = Back(Original(XpsImageSaveFormat.Emf, Draw), XpsImageSaveFormat.Emf);
        Assert.IsTrue(VectorRoundTrip.EmfRecordTypes(back).Contains(67), "the clip path is still a clip (EMR_SELECTCLIPPATH), not baked into the shapes");
    }

    [TestMethod]
    public void ARectangularClip_IsTheSameAfterTheRoundTrip()
    {
        ForBoth(g =>
        {
            g.SetClip(new RectangleF(50, 50, 200, 120));
            using var fill = new SolidBrush(Color.FromArgb(255, 100, 0, 160));
            g.FillEllipse(fill, 20, 20, 300, 220);
        });
    }

    [TestMethod]
    public void AnImage_IsTheSameAfterTheRoundTrip()
    {
        using var bitmap = new Bitmap(8, 8);
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                bitmap.SetPixel(x, y, ((x + y) & 1) == 0 ? Color.FromArgb(255, 220, 30, 30) : Color.FromArgb(255, 30, 30, 220));
            }
        }

        var draw = (Graphics g) =>
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(bitmap, new RectangleF(40, 40, 160, 160));
        };
        ForBoth(draw, emf: 0.02, wmf: 0.02);
    }

    [TestMethod]
    public void AGradient_IsAboutTheSameAfterTheRoundTrip()
    {
        // a gradient is bands in the way back (an EMF has none that readers agree on): near, not equal
        AssertSame(g =>
        {
            using var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(400, 0), Color.FromArgb(255, 255, 0, 0), Color.FromArgb(255, 0, 0, 255));
            g.FillRectangle(brush, 20, 20, 360, 260);
        }, XpsImageSaveFormat.Emf, 0.10);
    }

    [TestMethod]
    public void Text_IsTheSameAfterTheRoundTrip_AndStaysTextWhenAsked()
    {
        var family = new FontFamily(GenericFontFamilies.SansSerif);
        if (InstalledFontCollection.Default.FindFamily(family.Name) is null)
        {
            Assert.Inconclusive("No installed font.");
        }

        void Draw(Graphics g)
        {
            using var font = new DrawingFont(family, 44f, FontStyle.Regular, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(Color.Black);
            using var format = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString("Round trip 123", font, brush, new RectangleF(20, 60, 380, 80), format);
        }

        var original = Original(XpsImageSaveFormat.Emf, Draw);

        var outlines = Back(original, XpsImageSaveFormat.Emf);
        Assert.IsTrue(Difference(original, outlines, XpsImageSaveFormat.Emf) <= 0.01, "as outlines");

        var text = Back(original, XpsImageSaveFormat.Emf, textAsText: true);
        Assert.IsTrue(Contains(text, "Round trip 123"), "as text");
        Assert.IsTrue(Difference(original, text, XpsImageSaveFormat.Emf) <= 0.01, "as text, the picture is the same");
    }

    [TestMethod]
    public void TheWayBack_KeepsThePageSize()
    {
        var original = Original(XpsImageSaveFormat.Emf, g => g.FillRectangle(Brushes.Black, 10, 10, 50, 50));

        var back = Back(original, XpsImageSaveFormat.Emf);

        var header = new DRIT.Drawing.Imaging.Metafile(new MemoryStream(back));
        var first = new DRIT.Drawing.Imaging.Metafile(new MemoryStream(original));
        Assert.AreEqual(first.Width / (double)first.Height, header.Width / (double)header.Height, 0.002);
    }

    private static bool Contains(byte[] bytes, string text)
    {
        var needle = Encoding.Unicode.GetBytes(text);
        for (var i = 0; i + needle.Length <= bytes.Length; i++)
        {
            var j = 0;
            while (j < needle.Length && bytes[i + j] == needle[j]) j++;
            if (j == needle.Length) return true;
        }

        return false;
    }
}
