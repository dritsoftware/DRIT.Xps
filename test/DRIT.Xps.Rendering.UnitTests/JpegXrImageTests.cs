using DRIT.Drawing.Colors;
using DRIT.Xps.Model;
using static DRIT.Xps.Rendering.UnitTests.ImagePages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// Pages with an image in JPEG XR (<c>.wdp</c>, content type image/vnd.ms-photo), the image format that XPS has besides PNG, JPEG and TIFF. The files are the ones DRIT.Drawing
/// tests its decoder with (the Windows encoder writes them, the Windows decoder returns their pixels): <c>DRIT_JXR_FIXTURES</c> names their folder, else the folder of the
/// sibling DRIT.Drawing repository is used. Without them the tests are inconclusive, or failures when DRIT_JXR_FIXTURES_REQUIRED is "true".
/// </summary>
[TestClass]
public sealed class JpegXrImageTests
{
    private const string Part = "/Resources/Images/photo.wdp";

    private static string Folder()
    {
        var named = Environment.GetEnvironmentVariable("DRIT_JXR_FIXTURES");
        if (!string.IsNullOrEmpty(named) && Directory.Exists(named))
        {
            return named;
        }

        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            var sibling = Path.Combine(directory.FullName, "DRIT.Drawing", "DRIT.Drawing.Tests", "TestAssets", "JpegXr");
            if (File.Exists(Path.Combine(sibling, "manifest.json")))
            {
                return sibling;
            }

            sibling = Path.Combine(directory.FullName, "..", "DRIT.Drawing", "DRIT.Drawing.Tests", "TestAssets", "JpegXr");
            if (File.Exists(Path.Combine(sibling, "manifest.json")))
            {
                return Path.GetFullPath(sibling);
            }
        }

        OracleGate.Unavailable(Oracle.JpegXrFixtures, "The JPEG XR fixtures of DRIT.Drawing were not found: generate them there (dotnet run --project internal/Tools/JxrFixtures -c Release -- DRIT.Drawing.Tests/TestAssets/JpegXr) or set DRIT_JXR_FIXTURES.");
        return string.Empty;
    }

    private static (byte[] Wdp, byte[] Bgra) Fixture(string name)
    {
        var folder = Folder();
        return (File.ReadAllBytes(Path.Combine(folder, name + ".wdp")), File.ReadAllBytes(Path.Combine(folder, name + ".bgra")));
    }

    private static Rendered Draw(byte[] wdp, int width, int height) =>
        Render(Filled(RectData(0, 0, width, height), Brush("0,0," + width + "," + height, "0,0," + width + "," + height, source: Part)), width, height, (Part, wdp, "image/vnd.ms-photo"));

    [DataTestMethod]
    [DataRow("bgr24_lossless")]
    [DataRow("bgr24_q90_444")]
    [DataRow("gray8_q100")]
    public void AJpegXrImage_IsDrawnWithItsPixels(string name)
    {
        var (wdp, bgra) = Fixture(name);
        using var r = Draw(wdp, 67, 45);

        var worst = 0;
        for (var y = 1; y < 44; y += 3)
        {
            for (var x = 1; x < 66; x += 3)
            {
                var (cr, cg, cb) = Rgb(r, x, y);
                var o = (y * 67 + x) * 4;
                worst = Math.Max(worst, Math.Max(Math.Abs(cr - bgra[o + 2]), Math.Max(Math.Abs(cg - bgra[o + 1]), Math.Abs(cb - bgra[o]))));
            }
        }

        Assert.IsTrue(worst <= 3, "the largest difference to the Windows decoder is " + worst);
        Assert.AreEqual(0, r.Diagnostics.Count, string.Join("; ", r.Diagnostics.Items));
    }

    [TestMethod]
    public void AJpegXrImageWithAlpha_ShowsThePageThroughItsTransparentPixels()
    {
        var (wdp, bgra) = Fixture("bgra32_lossless");
        using var r = Draw(wdp, 67, 45);

        var transparent = 0;
        for (var y = 1; y < 44; y += 2)
        {
            for (var x = 1; x < 66; x += 2)
            {
                var o = (y * 67 + x) * 4;
                var a = bgra[o + 3] / 255.0;
                if (a < 0.98) transparent++;
                // the page is white behind the image
                var expected = (R: bgra[o + 2] * a + 255 * (1 - a), G: bgra[o + 1] * a + 255 * (1 - a), B: bgra[o] * a + 255 * (1 - a));
                var (cr, cg, cb) = Rgb(r, x, y);
                Assert.IsTrue(Math.Abs(cr - expected.R) <= 4 && Math.Abs(cg - expected.G) <= 4 && Math.Abs(cb - expected.B) <= 4, "pixel " + x + "," + y + " is " + cr + "," + cg + "," + cb + ", expected " + (int)expected.R + "," + (int)expected.G + "," + (int)expected.B);
            }
        }

        Assert.IsTrue(transparent > 0, "the file has transparent pixels, or the test shows nothing");
    }

    [TestMethod]
    public void AJpegXrImage_InAWholeOtherSize_IsStretchedOverTheViewport()
    {
        var (wdp, _) = Fixture("bgr24_lossless");
        using var small = Draw(wdp, 67, 45);
        using var big = Render(Filled(RectData(0, 0, 134, 90), Brush("0,0,67,45", "0,0,134,90", source: Part)), 134, 90, (Part, wdp, "image/vnd.ms-photo"));

        // the middle of the big page shows what the middle of the small one shows
        var (sr, sg, sb) = Rgb(small, 33, 22);
        var (br, bg, bb) = Rgb(big, 67, 45);
        Assert.IsTrue(Math.Abs(sr - br) < 40 && Math.Abs(sg - bg) < 40 && Math.Abs(sb - bb) < 40, sr + "," + sg + "," + sb + " against " + br + "," + bg + "," + bb);
    }
}
