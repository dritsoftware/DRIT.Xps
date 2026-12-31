using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Serialization.GraphicsReader;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// The helpers that every later rendering test leans on must be right themselves: the page builder produces what it says, and the golden comparison
/// notices a difference.
/// </summary>
[TestClass]
public sealed class TestHelpersTests
{
    [DataTestMethod]
    [DataRow(XpsFormat.Xps)]
    [DataRow(XpsFormat.OpenXps)]
    public void SyntheticPage_RoundTripsThroughAFileAndBackIntoTheSameTree(XpsFormat format)
    {
        var package = SyntheticPages.Package(tree =>
        {
            tree.Children.Add(SyntheticPages.Rect(10, 20, 30, 40, SyntheticPages.Solid(255, 0, 0)));
            tree.Children.Add(SyntheticPages.Line(0, 5, 100, 5, SyntheticPages.Solid(0, 0, 255), 3));
        }, 200, 100, format);

        var reloaded = SyntheticPages.SavedAndReloaded(package);

        Assert.AreEqual(format, reloaded.Format);
        var page = reloaded.Documents.Single().Pages.Single();
        Assert.AreEqual((200d, 100d), (page.Width, page.Height));
        var tree = new XpsGraphicsReader().ReadFixedPage(reloaded, page).Tree;
        Assert.AreEqual(2, tree.Children.Count);
        var rect = (XpsPathNode)tree.Children[0];
        Assert.AreEqual(XpsColor.FromArgb(255, 255, 0, 0), ((XpsSolidColorBrush)rect.Fill!).Color);
        Assert.AreEqual(3.0, ((XpsPathNode)tree.Children[1]).StrokeThickness);
    }

    [TestMethod]
    public void SyntheticPage_ResourcesAreFoundThroughTheRelativeReferenceOfThePage()
    {
        var package = SyntheticPages.Package(tree => { });
        var page = package.Documents[0].Pages[0];

        SyntheticPages.AddResource(package, page, "/Resources/Images/1.png", "image/png", new byte[] { 1, 2, 3 });

        Assert.IsTrue(package.TryGetPartBytes("../../../Resources/Images/1.png", page, out var bytes));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, bytes);
        Assert.AreEqual(1, page.Relationships.Count);
    }

    [TestMethod]
    public void Golden_OfEqualImages_Passes_AndOfDifferentImages_ReportsThePixel()
    {
        var white = Png(4, 4, 255);
        var almost = Png(4, 4, 254);
        var black = Png(4, 4, 0);

        Assert.AreEqual(0.0, GoldenImages.Compare(GoldenImages.Signature(white), GoldenImages.Signature(white), 0, out _));
        Assert.AreEqual(0.0, GoldenImages.Compare(GoldenImages.Signature(white), GoldenImages.Signature(almost), 2, out _), "a difference within the tolerance is equal");
        Assert.AreEqual(1.0, GoldenImages.Compare(GoldenImages.Signature(white), GoldenImages.Signature(almost), 0, out var message));
        StringAssert.Contains(message, "first difference in the square at x 0, y 0");
        Assert.AreEqual(1.0, GoldenImages.Compare(GoldenImages.Signature(white), GoldenImages.Signature(black), 2, out _));
        Assert.AreEqual(1.0, GoldenImages.Compare(GoldenImages.Signature(white), GoldenImages.Signature(Png(5, 4, 255)), 2, out message));
        StringAssert.Contains(message, "size");
    }

    [TestMethod]
    public void Golden_MissingFile_FailsWithTheWayToCreateIt()
    {
        var exception = Assert.ThrowsException<AssertFailedException>(() => GoldenImages.Verify("does-not-exist", Png(2, 2, 255)));

        StringAssert.Contains(exception.Message, GoldenImages.UpdateVariable);
    }

    private static byte[] Png(int width, int height, byte value)
    {
        using var bitmap = new DRIT.Drawing.Imaging.Bitmap(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, DRIT.Drawing.Colors.Color.FromArgb(255, value, value, value));
            }
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, DRIT.Drawing.Imaging.ImageFormat.Png);
        return stream.ToArray();
    }
}
