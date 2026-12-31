using System.Text;
using DRIT.Xps.Model;
using static DRIT.Xps.Rendering.UnitTests.ImagePages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// Colours that name a colour profile (<c>ContextColor</c>). The profile is not applied: its colour space (bytes 16 to 19 of the header) says whether the channels
/// are gray, RGB (taken as sRGB) or CMYK (blended from the colours of the 16 corners of the ink cube, measured with a SWOP profile); without a usable profile the number of
/// channels decides. Every such colour is reported as <see cref="XpsRenderDiagnosticCodes.ColorApproximated"/>.
/// </summary>
[TestClass]
public sealed class ContextColorTests
{
    private const string ProfilePart = "/Resources/Profiles/p.icc";
    private const string ProfileType = "application/vnd.ms-color.iccprofile";

    // a profile that is only a header: 128 bytes with the data colour space where the standard puts it (all that the renderer reads)
    private static byte[] Profile(string space)
    {
        var bytes = new byte[128];
        Encoding.ASCII.GetBytes(space.PadRight(4)).CopyTo(bytes, 16);
        Encoding.ASCII.GetBytes("acsp").CopyTo(bytes, 36);
        return bytes;
    }

    private static Rendered Solid(string color, params (string Part, byte[] Bytes, string ContentType)[] parts) =>
        Rendered.Page(Page("<Path Data=\"M 0,0 L 100,0 L 100,50 L 0,50 Z\" Fill=\"" + color + "\"/>", 100, 50, parts), 100);

    private static void AssertColour(Rendered r, int r0, int g0, int b0, int tolerance = 1)
    {
        var c = r.At(50, 25);
        Assert.IsTrue(Math.Abs(c.R - r0) <= tolerance && Math.Abs(c.G - g0) <= tolerance && Math.Abs(c.B - b0) <= tolerance, c.R + "," + c.G + "," + c.B + " expected " + r0 + "," + g0 + "," + b0);
    }

    private static bool Approximated(Rendered r) => r.Diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.ColorApproximated);

    [TestMethod]
    public void RgbProfile_TakesTheChannelsAsSRgb()
    {
        using var r = Solid("ContextColor " + ProfilePart + " 1.0,0.5,0.25,0.75", (ProfilePart, Profile("RGB"), ProfileType));

        AssertColour(r, 128, 64, 191);
        Assert.IsTrue(Approximated(r));
    }

    [TestMethod]
    public void GrayProfile_MakesAGray()
    {
        using var r = Solid("ContextColor " + ProfilePart + " 1.0,0.5", (ProfilePart, Profile("GRAY"), ProfileType));

        AssertColour(r, 128, 128, 128);
    }

    [TestMethod]
    public void CmykProfile_UsesTheColoursOfTheInkCorners()
    {
        // pure cyan, magenta, yellow and black of a SWOP profile as sRGB, to within a level
        var cases = new[]
        {
            ("1,0,0,0", 0, 173, 239), ("0,1,0,0", 236, 0, 139), ("0,0,1,0", 255, 241, 0), ("0,0,0,1", 34, 31, 31), ("0,0,0,0", 255, 255, 255),
            ("1,1,0,0", 46, 48, 146), ("0,1,1,0", 237, 28, 36), ("1,0,1,0", 0, 165, 80),
        };
        foreach (var (channels, red, green, blue) in cases)
        {
            using var r = Solid("ContextColor " + ProfilePart + " 1.0," + channels, (ProfilePart, Profile("CMYK"), ProfileType));

            AssertColour(r, red, green, blue);
            Assert.IsTrue(Approximated(r));
        }
    }

    [TestMethod]
    public void CmykProfile_MidtonesAreBlendedBetweenTheCorners()
    {
        // 50% black: half way between white and the black corner
        using var r = Solid("ContextColor " + ProfilePart + " 1.0,0,0,0,0.5", (ProfilePart, Profile("CMYK"), ProfileType));

        AssertColour(r, 144, 143, 143, 2);
    }

    [TestMethod]
    public void TheAlphaOfAContextColour_IsKept()
    {
        using var r = Solid("ContextColor " + ProfilePart + " 0.5,0,0,0,1", (ProfilePart, Profile("CMYK"), ProfileType));

        AssertColour(r, 144, 143, 143, 2); // the black corner at half alpha over white
    }

    [TestMethod]
    public void WithoutAProfilePart_TheNumberOfChannelsDecides()
    {
        using var gray = Solid("ContextColor /Resources/missing.icc 1.0,0.25");
        using var rgb = Solid("ContextColor /Resources/missing.icc 1.0,0.1,0.2,0.3");
        using var cmyk = Solid("ContextColor /Resources/missing.icc 1.0,1,0,0,0");

        AssertColour(gray, 64, 64, 64);
        AssertColour(rgb, 26, 51, 77);
        AssertColour(cmyk, 0, 173, 239);
    }

    [TestMethod]
    public void AProfileOfAnotherSpace_FallsBackToTheChannels()
    {
        // a Lab profile with three channels: judged as RGB
        using var r = Solid("ContextColor " + ProfilePart + " 1.0,0.1,0.2,0.3", (ProfilePart, Profile("Lab"), ProfileType));

        AssertColour(r, 26, 51, 77);
    }

    [TestMethod]
    public void ChannelsThatDoNotFitTheSpace_ArePutRightOrRefused()
    {
        // a CMYK profile with two channels is no colour: not drawn and said so
        using var r = Solid("ContextColor " + ProfilePart + " 1.0,0.1,0.2", (ProfilePart, Profile("CMYK"), ProfileType));

        Assert.IsNull(r.InkBounds());
        Assert.IsTrue(r.Diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.ColorNotDrawn));
    }

    [TestMethod]
    public void ChannelsOutsideZeroToOne_AreClamped()
    {
        using var r = Solid("ContextColor " + ProfilePart + " 1.0,2,-1,0.5", (ProfilePart, Profile("RGB"), ProfileType));

        AssertColour(r, 255, 0, 128);
    }

    [TestMethod]
    public void AProfileThatIsTooShortOrDamaged_IsTreatedAsAbsent()
    {
        using var r = Solid("ContextColor " + ProfilePart + " 1.0,1,0,0,0", (ProfilePart, new byte[] { 1, 2, 3 }, ProfileType));

        AssertColour(r, 0, 173, 239);
    }

    [TestMethod]
    public void ContextColourInAGradientStop_IsDrawn_AndSaid()
    {
        var stops = "<GradientStop Color=\"ContextColor " + ProfilePart + " 1.0,1,0,0,0\" Offset=\"0\"/><GradientStop Color=\"ContextColor " + ProfilePart + " 1.0,0,1,0,0\" Offset=\"1\"/>";
        var body = "<Path Data=\"M 0,0 L 100,0 L 100,50 L 0,50 Z\"><Path.Fill><LinearGradientBrush MappingMode=\"Absolute\" StartPoint=\"0,0\" EndPoint=\"100,0\"><LinearGradientBrush.GradientStops>"
            + stops + "</LinearGradientBrush.GradientStops></LinearGradientBrush></Path.Fill></Path>";
        using var r = Rendered.Page(Page(body, 100, 50, (ProfilePart, Profile("CMYK"), ProfileType)), 100);

        var left = r.At(0, 25);
        var right = r.At(99, 25);
        Assert.IsTrue(left.G > 160 && left.B > 220 && left.R < 20, left.ToString()); // cyan
        Assert.IsTrue(right.R > 225 && right.G < 20 && right.B is > 120 and < 160, right.ToString()); // magenta
        Assert.IsTrue(Approximated(r));
    }

    [TestMethod]
    public void GradientStopWithAColourThatCannotBeConverted_IsLeftOut_AndSaid()
    {
        var stops = "<GradientStop Color=\"#FFFF0000\" Offset=\"0\"/><GradientStop Color=\"ContextColor " + ProfilePart + " 1.0,1,0\" Offset=\"0.5\"/><GradientStop Color=\"#FF0000FF\" Offset=\"1\"/>";
        var body = "<Path Data=\"M 0,0 L 100,0 L 100,50 L 0,50 Z\"><Path.Fill><LinearGradientBrush MappingMode=\"Absolute\" StartPoint=\"0,0\" EndPoint=\"100,0\"><LinearGradientBrush.GradientStops>"
            + stops + "</LinearGradientBrush.GradientStops></LinearGradientBrush></Path.Fill></Path>";
        using var r = Rendered.Page(Page(body, 100, 50), 100);

        var middle = r.At(50, 25);
        Assert.IsTrue(middle.R is > 110 and < 145 && middle.B is > 110 and < 145, middle.ToString()); // red to blue without the middle stop
        Assert.IsTrue(r.Diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.ColorNotDrawn));
    }

    [TestMethod]
    public void ProfileSpaces_AreReadOncePerPart()
    {
        var package = Page("<Path Data=\"M 0,0 L 1,0 L 1,1 Z\" Fill=\"#FF000000\"/>", 100, 50, (ProfilePart, Profile("CMYK"), ProfileType));
        var profiles = new Internal.ColorProfiles(package);
        var page = package.Documents[0].Pages[0];

        Assert.AreEqual(Internal.ProfileSpace.Cmyk, profiles.SpaceOf(ProfilePart, page));
        Assert.AreEqual(Internal.ProfileSpace.Cmyk, profiles.SpaceOf("../../../Resources/Profiles/p.icc", page));
        Assert.AreEqual(Internal.ProfileSpace.Unknown, profiles.SpaceOf("/nothing.icc", page));
        Assert.AreEqual(Internal.ProfileSpace.Unknown, profiles.SpaceOf(null, page));
    }
}
