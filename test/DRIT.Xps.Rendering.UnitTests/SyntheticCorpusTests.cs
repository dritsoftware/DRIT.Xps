using System.IO.Compression;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>The committed path-only corpus is what <see cref="SyntheticCorpus"/> makes, and it renders without anything left undrawn.</summary>
[TestClass]
public sealed class SyntheticCorpusTests
{
    private static string Folder()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "test", "corpus")))
        {
            directory = directory.Parent;
        }

        Assert.IsNotNull(directory, "test/corpus was not found above " + AppContext.BaseDirectory);
        return Path.Combine(directory!.FullName, "test", "corpus", "rendering");
    }

    [TestMethod]
    public void CommittedFiles_AreWhatTheGeneratorMakes()
    {
        var folder = Folder();
        if (Environment.GetEnvironmentVariable(SyntheticCorpus.WriteVariable) == "1")
        {
            Directory.CreateDirectory(folder);
            foreach (var (name, build) in SyntheticCorpus.Files)
            {
                File.WriteAllBytes(Path.Combine(folder, name), SyntheticCorpus.Write(build()));
            }

            return;
        }

        foreach (var (name, build) in SyntheticCorpus.Files)
        {
            var path = Path.Combine(folder, name);
            Assert.IsTrue(File.Exists(path), name + " is missing: run the tests once with " + SyntheticCorpus.WriteVariable + "=1");
            AssertSamePackage(SyntheticCorpus.Write(build()), File.ReadAllBytes(path), name + " differs from what the generator makes (run with " + SyntheticCorpus.WriteVariable + "=1 to rewrite it, and review the change)");
        }

        var extra = Directory.GetFiles(folder, "*.xps").Select(Path.GetFileName).Except(SyntheticCorpus.Files.Keys).ToList();
        Assert.AreEqual(0, extra.Count, "files nothing makes: " + string.Join(", ", extra));
    }

    // Every part is the same byte for byte, except a JPEG or a PNG: its bytes are what the encoder of DRIT.Drawing makes of the pixels, and another version of it may make other ones.
    // What the file pins is what the picture shows, so such a part has to be the same size and show the same pixels (the mean difference of a channel is at most 2).
    private static void AssertSamePackage(byte[] expected, byte[] actual, string message)
    {
        using var expectedZip = new ZipArchive(new MemoryStream(expected));
        using var actualZip = new ZipArchive(new MemoryStream(actual));
        CollectionAssert.AreEqual(expectedZip.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal).ToList(), actualZip.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal).ToList(), message + ": the parts");
        foreach (var entry in expectedZip.Entries)
        {
            var one = Read(entry);
            var other = Read(actualZip.GetEntry(entry.FullName)!);
            if (!entry.FullName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) && !entry.FullName.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) && !entry.FullName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                CollectionAssert.AreEqual(one, other, message + ": " + entry.FullName);
                continue;
            }

            using var left = new Bitmap(new MemoryStream(one));
            using var right = new Bitmap(new MemoryStream(other));
            Assert.AreEqual((left.Width, left.Height), (right.Width, right.Height), message + ": " + entry.FullName + " has another size");
            long sum = 0;
            for (var y = 0; y < left.Height; y++)
            {
                for (var x = 0; x < left.Width; x++)
                {
                    var a = left.GetPixel(x, y);
                    var b = right.GetPixel(x, y);
                    sum += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) + Math.Abs(a.A - b.A);
                }
            }

            var mean = sum / (4.0 * left.Width * left.Height);
            Assert.IsTrue(mean <= 2.0, message + ": " + entry.FullName + " shows other pixels (mean difference " + mean.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")");
        }
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    [DataTestMethod]
    [DataRow("paths-fills.xps")]
    [DataRow("paths-strokes.xps")]
    [DataRow("paths-clips-transforms.xps")]
    public void EachFile_RendersCompletely_WithNothingReportedAsNotDrawn(string name)
    {
        var package = XpsPackage.Load(Path.Combine(Folder(), name));
        var diagnostics = new XpsRenderDiagnostics();

        using var r = Rendered.Page(package, 800, 0, o => o.Diagnostics = diagnostics);

        Assert.AreEqual((800, 600), (r.Width, r.Height));
        Assert.AreEqual(0, diagnostics.Count, string.Join("; ", diagnostics.Items));
        Assert.IsTrue(r.InkCount() > 20_000, "something is drawn: " + r.InkCount());
    }

    [TestMethod]
    public void GradientFile_RendersCompletely_WithNothingReported()
    {
        var package = XpsPackage.Load(Path.Combine(Folder(), "gradients.xps"));
        var diagnostics = new XpsRenderDiagnostics();

        using var r = Rendered.Page(package, 610, 0, o => o.Diagnostics = diagnostics);

        Assert.AreEqual((610, 560), (r.Width, r.Height));
        Assert.AreEqual(0, diagnostics.Count, string.Join("; ", diagnostics.Items));
        Assert.IsTrue(r.InkCount() > 100_000, "gradients are drawn: " + r.InkCount());
    }

    [TestMethod]
    public void GradientPageOfTheCorpus_MatchesItsGoldenImage()
    {
        var package = XpsPackage.Load(Path.Combine(Folder(), "gradients.xps"));

        var png = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 400 });

        GoldenImages.Verify("gradients-400", png);
    }

    [TestMethod]
    public void CompositingFile_RendersCompletely_WithNothingReported()
    {
        var package = XpsPackage.Load(Path.Combine(Folder(), "compositing.xps"));
        var diagnostics = new XpsRenderDiagnostics();

        using var r = Rendered.Page(package, 610, 0, o => o.Diagnostics = diagnostics);

        Assert.AreEqual((610, 410), (r.Width, r.Height));
        Assert.AreEqual(0, diagnostics.Count, string.Join("; ", diagnostics.Items));
        Assert.IsTrue(r.InkCount() > 100_000, "the cells are drawn: " + r.InkCount());
    }

    [TestMethod]
    public void CompositingPageOfTheCorpus_MatchesItsGoldenImage()
    {
        var package = XpsPackage.Load(Path.Combine(Folder(), "compositing.xps"));

        var png = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 610 });

        GoldenImages.Verify("compositing-610", png);
    }

    [DataTestMethod]
    [DataRow("images-basic.xps")]
    [DataRow("images-tiles.xps")]
    public void EachImageFile_RendersCompletely_WithNothingReported(string name)
    {
        var package = XpsPackage.Load(Path.Combine(Folder(), name));
        var diagnostics = new XpsRenderDiagnostics();

        using var r = Rendered.Page(package, 600, 0, o => o.Diagnostics = diagnostics);

        Assert.AreEqual((600, 400), (r.Width, r.Height));
        Assert.AreEqual(0, diagnostics.Count, string.Join("; ", diagnostics.Items));
        Assert.IsTrue(r.InkCount() > 30_000, "images are drawn: " + r.InkCount());
    }

    [DataTestMethod]
    [DataRow("images-basic", "images-basic-400")]
    [DataRow("images-tiles", "images-tiles-400")]
    public void ImagePagesOfTheCorpus_MatchTheirGoldenImages(string file, string golden)
    {
        var package = XpsPackage.Load(Path.Combine(Folder(), file + ".xps"));

        var png = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 400 });

        GoldenImages.Verify(golden, png);
    }

    [DataTestMethod]
    [DataRow("text-latin.xps")]
    [DataRow("text-direction-style.xps")]
    public void EachTextFile_RendersCompletely_WithNothingReported(string name)
    {
        var package = XpsPackage.Load(Path.Combine(Folder(), name));
        var diagnostics = new XpsRenderDiagnostics();

        using var r = Rendered.Page(package, 600, 0, o => o.Diagnostics = diagnostics);

        Assert.AreEqual((600, 400), (r.Width, r.Height));
        Assert.AreEqual(0, diagnostics.Count, string.Join("; ", diagnostics.Items));
        Assert.IsTrue(r.InkCount() > 3_000, "text is drawn: " + r.InkCount());
    }
}
