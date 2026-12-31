using System;
using System.Linq;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.UnitTests;

/// <summary>
/// The <c>Indices</c> attribute follows the grammar of the standard (XPS 1.0 section 5.1.3): glyph indices, cluster mappings and glyph metrics in hundredths
/// of an em. The parser reads what is valid, reports what is not, and the formatter writes what the parser reads.
/// </summary>
[TestClass]
public sealed class XpsGlyphIndicesTests
{
    [TestMethod]
    public void Parse_IndicesOfARealWindowsPrint_ReadsEveryEntry()
    {
        // from the first page of a Windows OpenXPS print (test/corpus-real is checked by the gate; this text is its first glyph run)
        var parsed = XpsGlyphIndices.Parse("94,48;258;373,81;393;367;286,51;3,22;24;381;272;437;373,81;286,51;374;410;3");

        Assert.IsTrue(parsed.IsValid, string.Join("; ", parsed.Errors));
        Assert.AreEqual(16, parsed.Entries.Count);
        Assert.AreEqual(94, parsed.Entries[0].GlyphIndex);
        Assert.AreEqual(48.0, parsed.Entries[0].AdvanceWidth);
        Assert.IsNull(parsed.Entries[1].AdvanceWidth, "no advance: the font's own");
        Assert.AreEqual(81.0, parsed.Entries[2].AdvanceWidth);
        Assert.AreEqual(16, parsed.TotalCodeUnits, "one code unit per glyph without cluster mappings");
    }

    [TestMethod]
    public void Parse_ClusterMappings_AreReadWithTheirDefaults()
    {
        var parsed = XpsGlyphIndices.Parse("(2:1)35;(1:2)10,50;11;(3)12");

        Assert.IsTrue(parsed.IsValid, string.Join("; ", parsed.Errors));
        Assert.AreEqual(2, parsed.Entries[0].ClusterCodeUnitCount);
        Assert.AreEqual(1, parsed.Entries[0].ClusterGlyphCount);
        Assert.AreEqual(1, parsed.Entries[1].ClusterCodeUnitCount);
        Assert.AreEqual(2, parsed.Entries[1].ClusterGlyphCount);
        Assert.AreEqual(50.0, parsed.Entries[1].AdvanceWidth);
        Assert.AreEqual(1, parsed.Entries[2].ClusterCodeUnitCount, "no mapping: one code unit");
        Assert.AreEqual(3, parsed.Entries[3].ClusterCodeUnitCount, "(3) is (3:1)");
        Assert.AreEqual(1, parsed.Entries[3].ClusterGlyphCount);
        Assert.AreEqual(7, parsed.TotalCodeUnits);
    }

    [TestMethod]
    public void Parse_Offsets_KeepTheirSignsAndEmptyFieldsAreDefaults()
    {
        var parsed = XpsGlyphIndices.Parse("5,100,-3.5,+2;6,,,-7;7,,4;8,60,1e1,2E-1");

        Assert.IsTrue(parsed.IsValid, string.Join("; ", parsed.Errors));
        Assert.AreEqual((100.0, -3.5, 2.0), (parsed.Entries[0].AdvanceWidth, parsed.Entries[0].UOffset, parsed.Entries[0].VOffset));
        Assert.IsNull(parsed.Entries[1].AdvanceWidth);
        Assert.AreEqual((0.0, -7.0), (parsed.Entries[1].UOffset, parsed.Entries[1].VOffset));
        Assert.AreEqual(4.0, parsed.Entries[2].UOffset);
        Assert.AreEqual((60.0, 10.0, 0.2), (parsed.Entries[3].AdvanceWidth, parsed.Entries[3].UOffset, parsed.Entries[3].VOffset));
    }

    [TestMethod]
    public void Parse_EmptyGlyphIndex_MeansLookUpTheCharacter()
    {
        var parsed = XpsGlyphIndices.Parse(";,50;(2:1);7");

        Assert.IsTrue(parsed.IsValid, string.Join("; ", parsed.Errors));
        Assert.AreEqual(4, parsed.Entries.Count);
        Assert.IsNull(parsed.Entries[0].GlyphIndex);
        Assert.IsNull(parsed.Entries[1].GlyphIndex);
        Assert.AreEqual(50.0, parsed.Entries[1].AdvanceWidth);
        Assert.IsNull(parsed.Entries[2].GlyphIndex);
        Assert.AreEqual(2, parsed.Entries[2].ClusterCodeUnitCount);
        Assert.AreEqual(7, parsed.Entries[3].GlyphIndex);
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void Parse_AbsentIndices_GivesNoEntries(string? text)
    {
        var parsed = XpsGlyphIndices.Parse(text);

        Assert.IsTrue(parsed.IsValid);
        Assert.AreEqual(0, parsed.Entries.Count);
    }

    [TestMethod]
    public void Parse_FourthValue_IsKeptAsFlags()
    {
        var parsed = XpsGlyphIndices.Parse("9,10,0,0,3");

        Assert.IsTrue(parsed.IsValid, string.Join("; ", parsed.Errors));
        Assert.AreEqual(3, parsed.Entries[0].Flags);
    }

    [DataTestMethod]
    [DataRow("70000", "larger than 65535")]
    [DataRow("65536", "larger than 65535")]
    [DataRow("(2", "not closed")]
    [DataRow("(0)5", "cluster code unit count")]
    [DataRow("(a)5", "cluster code unit count")]
    [DataRow("(2:0)5", "cluster glyph count")]
    [DataRow("12x", "unexpected character")]
    [DataRow("1,-5", "advance width")]
    [DataRow("1,abc", "advance width")]
    [DataRow("1,5,x", "u offset")]
    [DataRow("1,5,1,y", "v offset")]
    [DataRow("1,5,1,2,z", "flags")]
    [DataRow("1,5,1,2,3,4", "at most 4")]
    [DataRow("1;2;99999999999", "larger than 65535")]
    public void Parse_BrokenGrammar_ReportsTheProblemAndKeepsReading(string text, string expected)
    {
        var parsed = XpsGlyphIndices.Parse(text);

        Assert.IsFalse(parsed.IsValid);
        Assert.IsTrue(parsed.Errors.Any(e => e.Contains(expected, StringComparison.Ordinal)), string.Join("; ", parsed.Errors));
        Assert.IsTrue(parsed.Entries.Count >= 1, "an entry is returned for every ';' separated part");
    }

    [TestMethod]
    public void Parse_ErrorsNameTheEntry()
    {
        var parsed = XpsGlyphIndices.Parse("1;2;x;4");

        Assert.AreEqual(4, parsed.Entries.Count);
        Assert.AreEqual(1, parsed.Errors.Count);
        StringAssert.Contains(parsed.Errors[0], "entry 3");
        Assert.AreEqual(4, parsed.Entries[3].GlyphIndex, "the entries after a broken one are still read");
    }

    [TestMethod]
    public void Parse_HugeInput_FinishesQuicklyAndLinearly()
    {
        var text = string.Join(";", Enumerable.Repeat("(2:1)12345,100,-5,3", 200_000));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var parsed = XpsGlyphIndices.Parse(text);
        watch.Stop();

        Assert.AreEqual(200_000, parsed.Entries.Count);
        Assert.IsTrue(parsed.IsValid);
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "took " + watch.Elapsed);
    }

    [DataTestMethod]
    [DataRow("94,48;258;373,81;393;3")]
    [DataRow("(2)35;(1:2)10,50;11;(3)12")]
    [DataRow("5,100,-3.5,2;6,,,-7;7,,4")]
    [DataRow(";,50;(2);7")]
    [DataRow("9,10,,,3")]
    [DataRow("")]
    public void Format_OfParsedText_GivesTheSameTextBack(string text)
    {
        var parsed = XpsGlyphIndices.Parse(text);

        Assert.IsTrue(parsed.IsValid, string.Join("; ", parsed.Errors));
        Assert.AreEqual(text, XpsGlyphIndices.Format(parsed.Entries));
    }

    [TestMethod]
    public void Format_ThenParse_GivesTheSameEntries()
    {
        var entries = new[]
        {
            new XpsGlyphIndexEntry(10, 55.5, 1.25, -2.5, 1, 1),
            new XpsGlyphIndexEntry(null, null, 0, 0, 4, 2),
            new XpsGlyphIndexEntry(65535, 0, 0, 0, 1, 1, 7),
            new XpsGlyphIndexEntry(0, 1e-7, 1e9),
        };

        var parsed = XpsGlyphIndices.Parse(XpsGlyphIndices.Format(entries));

        Assert.IsTrue(parsed.IsValid, string.Join("; ", parsed.Errors));
        Assert.AreEqual(entries.Length, parsed.Entries.Count);
        for (var i = 0; i < entries.Length; i++)
        {
            Assert.AreEqual(entries[i].GlyphIndex, parsed.Entries[i].GlyphIndex, "glyph " + i);
            Assert.AreEqual(entries[i].AdvanceWidth, parsed.Entries[i].AdvanceWidth, "advance " + i);
            Assert.AreEqual(entries[i].UOffset, parsed.Entries[i].UOffset, "u " + i);
            Assert.AreEqual(entries[i].VOffset, parsed.Entries[i].VOffset, "v " + i);
            Assert.AreEqual(entries[i].ClusterCodeUnitCount, parsed.Entries[i].ClusterCodeUnitCount, "units " + i);
            Assert.AreEqual(entries[i].ClusterGlyphCount, parsed.Entries[i].ClusterGlyphCount, "glyphs " + i);
            Assert.AreEqual(entries[i].Flags, parsed.Entries[i].Flags, "flags " + i);
        }
    }

    [TestMethod]
    public void Format_RefusesEntriesThatCannotBeWritten()
    {
        Assert.ThrowsException<ArgumentException>(() => XpsGlyphIndices.Format(new[] { new XpsGlyphIndexEntry(70000) }));
        Assert.ThrowsException<ArgumentException>(() => XpsGlyphIndices.Format(new[] { new XpsGlyphIndexEntry(1, -1) }));
        Assert.ThrowsException<ArgumentException>(() => XpsGlyphIndices.Format(new[] { new XpsGlyphIndexEntry(1, double.NaN) }));
        Assert.ThrowsException<ArgumentException>(() => XpsGlyphIndices.Format(new[] { new XpsGlyphIndexEntry(1, 5, double.PositiveInfinity) }));
        Assert.ThrowsException<ArgumentException>(() => XpsGlyphIndices.Format(new[] { new XpsGlyphIndexEntry(1, clusterCodeUnitCount: 0) }));
        Assert.ThrowsException<ArgumentNullException>(() => XpsGlyphIndices.Format(null!));
    }
}
