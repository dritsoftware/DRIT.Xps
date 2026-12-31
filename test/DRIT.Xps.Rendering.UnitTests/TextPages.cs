using System.Globalization;
using DRIT.Xps.Model;
using static DRIT.Xps.Rendering.UnitTests.SyntheticPages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// Pages with text, built around the test fonts in <c>Fonts/</c> (made by <c>make_fonts.py</c>: boxes of known size, so a test can say where the ink of a run must
/// be). With the em size 100 and one pixel per unit, a font unit is 0.1 pixel: glyph A (x 100..900, y 0..700) is 80 pixels wide and 70 high, its left edge
/// 10 pixels right of the origin.
/// </summary>
internal static class TextPages
{
    /// <summary>The part that the default font is stored under: an obfuscated font, as every producer writes it.</summary>
    internal const string DefaultFontPart = "/Resources/Fonts/0A1B2C3D-4E5F-6071-8293-A4B5C6D7E8F9.odttf";

    internal const string ObfuscatedType = "application/vnd.ms-package.obfuscated-opentype";

    internal static byte[] FontFile(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", name));

    internal static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>The markup of a glyph run with the origin at (x, y), in the default font, em size 100 and black unless the arguments say otherwise; <paramref name="attributes"/> are added as they are.</summary>
    internal static string Glyphs(double x, double y, string attributes, string fontUri = DefaultFontPart, double em = 100, string fill = "#FF000000") =>
        "<Glyphs FontUri=\"" + fontUri + "\" FontRenderingEmSize=\"" + Number(em) + "\" Fill=\"" + fill + "\" OriginX=\"" + Number(x) + "\" OriginY=\"" + Number(y) + "\" " + attributes + "/>";

    /// <summary>A page whose body is <paramref name="body"/>, with the default font (and any more fonts) added as parts of the package.</summary>
    internal static XpsPackage Page(string body, double width = 400, double height = 200, params (string Part, byte[] Bytes, string ContentType)[] fonts)
    {
        var package = PackageFromXml(PageXml(body, width, height), width, height);
        var page = package.Documents[0].Pages[0];
        if (fonts.Length == 0)
        {
            AddObfuscated(package, page, DefaultFontPart, FontFile("XpsBox.ttf"));
        }

        foreach (var (part, bytes, type) in fonts)
        {
            AddResource(package, page, part, type, bytes);
        }

        return package;
    }

    /// <summary>Adds a font as an obfuscated part, the way it is stored in a package: the key is in the GUID of the part name.</summary>
    internal static void AddObfuscated(XpsPackage package, XpsFixedPage page, string partName, byte[] font) =>
        AddResource(package, page, partName, ObfuscatedType, XpsFontObfuscation.Obfuscate(font, partName));

    internal static Rendered Render(string body, double width = 400, double height = 200, params (string Part, byte[] Bytes, string ContentType)[] fonts) =>
        Rendered.Page(Page(body, width, height, fonts), (int)width);
}
