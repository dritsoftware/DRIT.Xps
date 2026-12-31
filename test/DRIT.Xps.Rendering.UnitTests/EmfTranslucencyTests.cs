using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>A classic EMF has no alpha in its brushes and pens: a translucent colour has to be blended with what is under it by the file, not by mixing it with white.</summary>
[TestClass]
public sealed class EmfTranslucencyTests
{
    // a blue square with a half transparent red one half over it, and a half transparent green line across both
    private static XpsPackage Page() => Package(tree =>
    {
        tree.Children.Add(Rect(20, 20, 100, 100, Solid(0, 0, 255)));
        tree.Children.Add(Rect(70, 70, 100, 100, Solid(255, 0, 0, 128)));
        tree.Children.Add(Line(10, 100, 190, 100, Solid(0, 255, 0, 128), 20));
    }, 200, 200);

    private static (int R, int G, int B) PixelAt(byte[] metafile, XpsImageSaveFormat format, int x, int y)
    {
        using var bitmap = VectorRoundTrip.Rasterize(metafile, format, 200, 200);
        var c = bitmap.GetPixel(x, y);
        return (c.R, c.G, c.B);
    }

    [TestMethod]
    public void TranslucentRed_OverBlue_IsBlendedWithBlue_InAnEmf()
    {
        var diagnostics = new XpsRenderDiagnostics();
        var emf = VectorRoundTrip.Render(Page(), XpsImageSaveFormat.Emf, 200, diagnostics);

        var (r, g, b) = PixelAt(emf, XpsImageSaveFormat.Emf, 100, 115);

        Assert.IsTrue(r > 110 && r < 145 && b > 110 && b < 145 && g < 20, $"expected about (128, 0, 128), got ({r}, {g}, {b})");
        Assert.IsTrue(VectorRoundTrip.EmfRecordTypes(emf).Contains(114), "the translucent parts are alpha blended images (EMR_ALPHABLEND)");
    }

    [TestMethod]
    public void TranslucentRed_OverWhite_IsPink_AndOpaqueShapesStayVector()
    {
        var emf = VectorRoundTrip.Render(Page(), XpsImageSaveFormat.Emf, 200);

        var (r, g, b) = PixelAt(emf, XpsImageSaveFormat.Emf, 150, 150);

        Assert.IsTrue(r > 240 && g > 110 && g < 145 && b > 110 && b < 145, $"expected about (255, 127, 127), got ({r}, {g}, {b})");
        Assert.IsTrue(VectorRoundTrip.EmfRecordTypes(emf).Contains(59), "the blue square is still a filled path");
    }

    [TestMethod]
    public void ATranslucentStroke_IsBlendedWithWhatIsUnderIt()
    {
        var emf = VectorRoundTrip.Render(Page(), XpsImageSaveFormat.Emf, 200);

        var (r, g, b) = PixelAt(emf, XpsImageSaveFormat.Emf, 40, 100); // over the blue square: (0, 255, 0) at half over (0, 0, 255)

        Assert.IsTrue(r < 20 && g > 110 && g < 145 && b > 110 && b < 145, $"expected about (0, 127, 128), got ({r}, {g}, {b})");
    }
}
