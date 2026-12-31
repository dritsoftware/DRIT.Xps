using DRIT.Xps.Model;
using static DRIT.Xps.Rendering.UnitTests.TextPages;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// Glyph runs placed by the rules of the standard (12.1), checked on the ink of the test font (see <see cref="TextPages"/>): with em 100 a font unit is 0.1 pixel,
/// glyph A is the box x 10..90, y 0..70 (above the baseline) of its advance box of 100, glyph B x 10..40 of 50, glyph D x 0..50 below the baseline (y 0..20).
/// </summary>
[TestClass]
public sealed class TextLayoutTests
{
    private static bool Ink(Rendered r, int x, int y) => r.Is(x, y, 0, 0, 0, 16);

    private static bool Blank(Rendered r, int x, int y) => r.IsWhite(x, y, 16);

    private static void AssertBounds(Rendered r, int left, int top, int right, int bottom)
    {
        var bounds = r.InkBounds();
        Assert.IsNotNull(bounds, "nothing was drawn");
        Assert.AreEqual((left, top, right, bottom), bounds.Value);
    }

    [TestMethod]
    public void CharacterFromTheCharacterMap_IsDrawnAtTheOrigin()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"A\""));

        AssertBounds(r, 60, 80, 139, 149);
        Assert.AreEqual(0, r.Diagnostics.Count);
    }

    [TestMethod]
    public void GlyphIndex_IsUsedInsteadOfTheCharacterMap()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"A\" Indices=\"2\""));

        AssertBounds(r, 60, 80, 89, 149); // glyph 2 is B: 30 pixels wide
    }

    [TestMethod]
    public void WithoutAnAdvance_TheNextGlyphFollowsByTheAdvanceOfTheFont()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"AB\""));

        Assert.IsTrue(Ink(r, 100, 120), "A");
        Assert.IsTrue(Blank(r, 145, 120), "the gap between the boxes");
        Assert.IsTrue(Ink(r, 165, 120), "B starts at 50 + 100 + 10");
        AssertBounds(r, 60, 80, 189, 149);
    }

    [TestMethod]
    public void AnAdvanceInTheIndices_IsInHundredthsOfTheEm()
    {
        using var r = Render(Glyphs(50, 150, "Indices=\"1,50;2\""));

        // A, then B 50 pixels later instead of 100
        Assert.IsTrue(Ink(r, 115, 120), "B starts at 50 + 50 + 10");
        AssertBounds(r, 60, 80, 139, 149);
    }

    [TestMethod]
    public void AnEmptyAdvance_FallsBackToTheFont()
    {
        using var r = Render(Glyphs(50, 150, "Indices=\"1;2\"")); // no metrics at all

        Assert.IsTrue(Ink(r, 165, 120));
        AssertBounds(r, 60, 80, 189, 149);
    }

    [TestMethod]
    public void ZeroAdvance_StacksTheGlyphs()
    {
        using var r = Render(Glyphs(50, 150, "Indices=\"2,0;2\""));

        AssertBounds(r, 60, 80, 89, 149); // both B at the same place
    }

    [TestMethod]
    public void Offsets_MoveTheGlyph_RightAndUp()
    {
        using var r = Render(Glyphs(50, 150, "Indices=\"1,,20,10\""));

        // uOffset 20 hundredths = 20 pixels right; vOffset 10 = 10 pixels up (a positive vOffset moves the glyph up)
        AssertBounds(r, 80, 70, 159, 139);
    }

    [TestMethod]
    public void NegativeOffsets_MoveTheGlyph_LeftAndDown()
    {
        using var r = Render(Glyphs(50, 150, "Indices=\"1,,-20,-10\""));

        AssertBounds(r, 40, 90, 119, 159);
    }

    [TestMethod]
    public void AnOffset_DoesNotChangeWhereTheNextGlyphGoes()
    {
        using var r = Render(Glyphs(50, 150, "Indices=\"1,,30;2\""));

        Assert.IsTrue(Ink(r, 165, 120), "B follows the nominal origin, not the moved glyph");
        AssertBounds(r, 90, 80, 189, 149);
    }

    [TestMethod]
    public void AClusterOfTwoCharactersAndOneGlyph_DrawsOnlyTheGlyph()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"AB\" Indices=\"(2:1)3\""));

        AssertBounds(r, 50, 70, 129, 149); // C is 80 x 80
    }

    [TestMethod]
    public void EntriesWithoutAGlyphIndex_TakeTheirCharacterFromTheirCluster()
    {
        // two clusters: "BA" is one cluster (two code units) with an empty index, then a plain entry takes the character after them
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"BAD\" Indices=\"(2:1);\""));

        Assert.IsTrue(Ink(r, 60, 140), "the first character of the first cluster is B");
        // D follows B (advance 50) and is below the baseline
        Assert.IsTrue(Ink(r, 105, 155), "D is below the baseline, after the cluster");
    }

    [TestMethod]
    public void IndicesThatStopBeforeTheText_LeaveTheRestToTheCharacterMap()
    {
        // as Office writes it: ";,50" covers the first two characters (the second with an advance of 50), the third has no entry and gets the font's advance
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"ABB\" Indices=\";,50\""));

        Assert.IsTrue(Ink(r, 100, 120), "A, advance 100 from the font");
        Assert.IsTrue(Ink(r, 175, 120), "the first B at 150: ink 160..190");
        Assert.IsTrue(Blank(r, 195, 120), "the advance of that B was 50");
        Assert.IsTrue(Ink(r, 225, 120), "the third character, which has no entry, at 200: ink 210..240");
        AssertBounds(r, 60, 80, 239, 149);
    }

    [TestMethod]
    public void IndicesThatStopInsideACluster_DoNotDrawTheCharactersOfTheCluster()
    {
        // "(3:1)3" is one glyph for three characters: nothing is left to draw after it
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"ABB\" Indices=\"(3:1)3\""));

        AssertBounds(r, 50, 70, 129, 149);
    }

    [TestMethod]
    public void AGlyphIndexOutsideTheFont_IsLeftOutAndReported()
    {
        using var r = Render(Glyphs(50, 150, "Indices=\"999;1\""));

        Assert.IsTrue(r.Diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.GlyphMissing));
        AssertBounds(r, 60, 80, 139, 149); // A is drawn where it would be with the first glyph not there at all
    }

    [TestMethod]
    public void ACharacterTheFontDoesNotHave_GetsTheNotDefinedGlyph_AndIsReported()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"Zz\"")); // .notdef of the test font is empty, advance 500

        Assert.IsTrue(r.Diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.GlyphMissing));
        Assert.IsNull(r.InkBounds());
    }

    [TestMethod]
    public void TextOutsideBraces_IsNotConfusedByTheEscape()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"{}A\""));

        AssertBounds(r, 60, 80, 139, 149);
    }

    [TestMethod]
    public void SurrogatePair_IsOneCharacter()
    {
        // the font has no glyph for U+1F600: one .notdef (advance 50), then A after it
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"😀A\""));

        AssertBounds(r, 110, 80, 189, 149); // A at 50 + 50 + 10
    }

    // ---- direction ----------------------------------------------------------------------

    [TestMethod]
    public void RightToLeft_TheOriginIsAtTheRight_AndTheRunGoesLeft()
    {
        using var r = Render(Glyphs(300, 150, "BidiLevel=\"1\" UnicodeString=\"AB\""));

        // A first: its box is 200..300 (ink 210..290); B follows to the left: its box (advance 50) is 150..200 (ink 160..190)
        Assert.IsTrue(Ink(r, 250, 120), "A");
        Assert.IsTrue(Ink(r, 175, 120), "B is left of A");
        Assert.IsTrue(Blank(r, 305, 120), "nothing right of the origin");
        AssertBounds(r, 160, 80, 289, 149);
    }

    [TestMethod]
    public void RightToLeft_APositiveUOffsetPointsLeft()
    {
        using var r = Render(Glyphs(300, 150, "BidiLevel=\"1\" Indices=\"1,,20\""));

        AssertBounds(r, 190, 80, 269, 149); // box 200..300 moved 20 left
    }

    [TestMethod]
    public void RightToLeft_AnAdvanceInTheIndices_MovesThePenOn_ButTheGlyphIsAlignedByItsOwnAdvance()
    {
        using var r = Render(Glyphs(300, 150, "BidiLevel=\"1\" Indices=\"2,100;2\""));

        // the first B (own advance 50) is right-aligned at the origin: its box is 250..300 (ink 260..290) although it advances the pen by 100; the
        // second B is right-aligned at 200: box 150..200 (ink 160..190). WPF and MuPDF place right-to-left glyphs the same way.
        Assert.IsTrue(Ink(r, 275, 120));
        Assert.IsTrue(Blank(r, 225, 120), "the pen moved 100, not 50");
        Assert.IsTrue(Ink(r, 175, 120));
        AssertBounds(r, 160, 80, 289, 149);
    }

    [TestMethod]
    public void AnEvenBidiLevelAbove0_IsLeftToRight_AnOddLevelAbove1_IsRightToLeft()
    {
        using var even = Render(Glyphs(100, 150, "BidiLevel=\"2\" UnicodeString=\"A\""));
        using var odd = Render(Glyphs(300, 150, "BidiLevel=\"3\" UnicodeString=\"A\""));

        AssertBounds(even, 110, 80, 189, 149);
        AssertBounds(odd, 210, 80, 289, 149);
    }

    // ---- sideways -------------------------------------------------------------------------

    [TestMethod]
    public void Sideways_TheGlyphIsTurnedAboutItsTopCentre()
    {
        using var r = Render(Glyphs(100, 100, "IsSideways=\"true\" UnicodeString=\"A\""));

        // the top centre of the unturned glyph (50 right of its origin, 80 above the baseline) goes to the run's origin and the glyph is turned
        // counter-clockwise: x = 100 + (80 - height) for heights 0..70 gives 110..180; y = 100 - (fx - 50) for fx 10..90 gives 60..140
        AssertBounds(r, 110, 60, 179, 139);
    }

    [TestMethod]
    public void Sideways_TheAdvanceIsTopOriginPlusDescender_AlongTheRun()
    {
        using var r = Render(Glyphs(50, 100, "IsSideways=\"true\" UnicodeString=\"BB\""));

        // advance (800 + 200) units = 100 pixels: the second B is turned about a point 100 pixels right of the first. A turned B covers x 60..130
        // (origin + 10..80) and y 85..115 (30 pixels: its width), the second 100 pixels further right
        Assert.IsTrue(Ink(r, 95, 100), "first B");
        Assert.IsTrue(Ink(r, 195, 100), "second B");
        Assert.IsTrue(Blank(r, 95, 125), "a turned B is only 30 pixels high");
        Assert.IsTrue(Blank(r, 145, 100), "between them");
    }

    // ---- style simulation -----------------------------------------------------------------

    [TestMethod]
    public void Bold_WidensTheOutlineByOnePercentOfTheEmOnEverySide()
    {
        using var plain = Render(Glyphs(50, 150, "UnicodeString=\"A\""));
        using var bold = Render(Glyphs(50, 150, "UnicodeString=\"A\" StyleSimulations=\"BoldSimulation\""));

        AssertBounds(plain, 60, 80, 139, 149);
        AssertBounds(bold, 59, 79, 140, 150); // 1 pixel more on each side
    }

    [TestMethod]
    public void Bold_AddsTwoPercentOfTheEmToTheFontAdvance()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"AB\" StyleSimulations=\"BoldSimulation\""));

        // B's box starts at 50 + 100 + 2; its ink grown by 1: 152 + 10 - 1 = 161
        Assert.IsTrue(Blank(r, 160, 120));
        Assert.IsTrue(Ink(r, 161, 120));
    }

    [TestMethod]
    public void Bold_DoesNotChangeAnAdvanceThatTheIndicesGive()
    {
        using var r = Render(Glyphs(50, 150, "Indices=\"1,100;2,50\" StyleSimulations=\"BoldSimulation\""));

        // B is at 50 + 100 as the indices say (no 2 extra): ink 160 grown by 1 is 159
        Assert.IsTrue(Blank(r, 158, 120));
        Assert.IsTrue(Ink(r, 159, 120));
    }

    [TestMethod]
    public void Italic_SkewsTheTopTwentyDegreesToTheRight_AndLeavesTheBaseline()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"A\" StyleSimulations=\"ItalicSimulation\""));

        var bounds = r.InkBounds()!.Value;
        Assert.AreEqual(80, bounds.Top);
        Assert.AreEqual(149, bounds.Bottom);
        Assert.IsTrue(bounds.Left is >= 60 and <= 61, "the baseline stays: " + bounds.Left);
        // the top is 70 pixels up: 70 * tan(20 degrees) = 25.5 to the right
        Assert.IsTrue(bounds.Right is >= 164 and <= 166, "right " + bounds.Right);
        Assert.IsTrue(Ink(r, 100 + 20, 85), "the top row has moved right");
        Assert.IsTrue(Blank(r, 62, 85));
    }

    [TestMethod]
    public void Italic_DoesNotChangeTheAdvance()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"AB\" StyleSimulations=\"ItalicSimulation\""));

        // B at the baseline starts at the same place as without italic: 150 + 10
        Assert.IsTrue(Ink(r, 162, 148));
        Assert.IsTrue(Blank(r, 157, 148));
    }

    [TestMethod]
    public void BoldItalic_AppliesBoth()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"A\" StyleSimulations=\"BoldItalicSimulation\""));

        var bounds = r.InkBounds()!.Value;
        Assert.AreEqual(79, bounds.Top);
        Assert.AreEqual(150, bounds.Bottom);
        Assert.IsTrue(bounds.Right >= 165);
    }

    [TestMethod]
    public void BoldWithATranslucentFill_IsReported()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"A\" StyleSimulations=\"BoldSimulation\"", fill: "#80000000"));

        Assert.IsTrue(r.Diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.TextApproximated));
    }

    // ---- outlines and fills ---------------------------------------------------------------

    [TestMethod]
    public void AGlyphWithAHole_HasAHole()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"C\""));

        Assert.IsTrue(Ink(r, 55, 100), "the ring");
        Assert.IsTrue(Blank(r, 90, 110), "the hole: x 20..60 (+50), y 20..60 above the baseline");
    }

    [TestMethod]
    public void OverlappingContours_AreFilledOnce_NotTwice()
    {
        // glyph F is two overlapping boxes: with half transparent black the overlap must be as grey as the rest
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"F\"", fill: "#80000000"));

        var single = r.At(52, 140); // only the first box
        var both = r.At(65, 140); // inside both boxes
        Assert.IsTrue(single.R is > 100 and < 156, "half grey: " + single.R);
        Assert.AreEqual(single.R, both.R);
    }

    [TestMethod]
    public void FillWithAlpha_BlendsWithThePage()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"A\"", fill: "#80FF0000"));

        var c = r.At(100, 120);
        Assert.IsTrue(c.R > 250 && c.G is > 120 and < 135 && c.B is > 120 and < 135, c.ToString());
    }

    [TestMethod]
    public void AVisualBrushFill_WithAnEmptyVisual_DrawsNothing()
    {
        var body = "<Glyphs FontUri=\"" + DefaultFontPart + "\" FontRenderingEmSize=\"100\" OriginX=\"50\" OriginY=\"150\" UnicodeString=\"A\"><Glyphs.Fill>"
            + "<VisualBrush Viewbox=\"0,0,1,1\" ViewboxUnits=\"Absolute\" Viewport=\"0,0,10,10\" ViewportUnits=\"Absolute\"><VisualBrush.Visual><Canvas/></VisualBrush.Visual></VisualBrush>"
            + "</Glyphs.Fill></Glyphs>";
        using var r = Render(body);

        Assert.AreEqual(0, r.Diagnostics.Count);
        Assert.IsNull(r.InkBounds());
    }

    [TestMethod]
    public void NoFill_DrawsNothing()
    {
        using var r = Render("<Glyphs FontUri=\"" + DefaultFontPart + "\" FontRenderingEmSize=\"100\" OriginX=\"50\" OriginY=\"150\" UnicodeString=\"A\"/>");

        Assert.IsNull(r.InkBounds());
    }

    // ---- transforms, clips, opacity -------------------------------------------------------

    [TestMethod]
    public void RenderTransform_MovesAndTurnsText()
    {
        using var r = Render("<Canvas RenderTransform=\"0,1,-1,0,300,0\">" + Glyphs(50, 150, "UnicodeString=\"A\"") + "</Canvas>");

        // turned 90 degrees clockwise: (x, y) -> (300 - y, x): the box x 60..140, y 80..150 becomes x 150..220, y 60..140
        AssertBounds(r, 150, 60, 219, 139);
    }

    [TestMethod]
    public void ScalingTransform_ScalesTheGlyph()
    {
        using var r = Render("<Canvas RenderTransform=\"0.5,0,0,0.5,0,0\">" + Glyphs(100, 300, "UnicodeString=\"A\"") + "</Canvas>");

        AssertBounds(r, 55, 115, 94, 149); // origin (50, 150), em 50: the box x 5..45, y 0..35
    }

    [TestMethod]
    public void AClip_CutsTheText()
    {
        using var r = Render("<Canvas><Canvas.Clip><PathGeometry Figures=\"M 0,0 L 100,0 L 100,200 L 0,200 Z\"/></Canvas.Clip>" + Glyphs(50, 150, "UnicodeString=\"A\"") + "</Canvas>");

        AssertBounds(r, 60, 80, 99, 149);
    }

    [TestMethod]
    public void Opacity_AppliesToText()
    {
        using var r = Render("<Canvas Opacity=\"0.5\">" + Glyphs(50, 150, "UnicodeString=\"A\"") + "</Canvas>");

        var c = r.At(100, 120);
        Assert.IsTrue(c.R is > 120 and < 135, c.ToString());
    }

    [TestMethod]
    public void GlyphsOwnOpacity_AppliesToText()
    {
        using var r = Render(Glyphs(50, 150, "UnicodeString=\"A\" Opacity=\"0.5\""));

        Assert.IsTrue(r.At(100, 120).R is > 120 and < 135);
    }

    [TestMethod]
    public void TextAtSmallSizes_LeavesInk()
    {
        using var r = Render(Glyphs(10, 20, "UnicodeString=\"ABABABAB\"", em: 8), 100, 30);

        Assert.IsTrue(r.InkCount() > 30);
    }

    [TestMethod]
    public void RenderTextOff_LeavesTheTextOut_AndSaysSo()
    {
        var package = Page(Glyphs(50, 150, "UnicodeString=\"A\"") + "<Path Data=\"M 0,0 L 20,0 L 20,20 L 0,20 Z\" Fill=\"#FF000000\"/>");
        using var r = Rendered.Page(package, 400, configure: o => o.RenderText = false);

        Assert.IsTrue(r.Diagnostics.Items.Any(d => d.Code == XpsRenderDiagnosticCodes.GlyphsNotDrawn));
        AssertBounds(r, 0, 0, 19, 19); // only the path
    }

    [TestMethod]
    public void RenderTextIsOnByDefault()
    {
        Assert.IsTrue(new XpsImageSaveOptions(XpsImageSaveFormat.Png).RenderText);
    }

    // ---- golden images of the text pages of the committed corpus ----------------------------------

    private static string CorpusFile(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "test", "corpus")))
        {
            directory = directory.Parent;
        }

        Assert.IsNotNull(directory);
        return Path.Combine(directory!.FullName, "test", "corpus", "rendering", name);
    }

    [DataTestMethod]
    [DataRow("text-latin", "text-latin-400")]
    [DataRow("text-direction-style", "text-direction-style-400")]
    public void TextPagesOfTheCorpus_MatchTheirGoldenImages(string file, string golden)
    {
        var package = XpsPackage.Load(CorpusFile(file + ".xps"));

        var png = package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 400 });

        GoldenImages.Verify(golden, png);
    }
}
