using System;
using System.IO;
using System.Linq;
using DRIT.Xps.Model;

namespace DRIT.Xps.UnitTests;

/// <summary>
/// An embedded font is stored obfuscated: the first 32 bytes are combined with a key that the GUID in the part name gives. De-obfuscating gives the font.
/// </summary>
[TestClass]
public sealed class XpsFontObfuscationTests
{
    private const string PartName = "/Resources/Fonts/A7BE8484-D2DA-44B0-9A7C-482F26E78404.odttf";

    // the GUID digits A7BE8484D2DA44B09A7C482F26E78404 as 16 bytes, reversed
    private static readonly byte[] ExpectedKey =
    {
        0x04, 0x84, 0xE7, 0x26, 0x2F, 0x48, 0x7C, 0x9A, 0xB0, 0x44, 0xDA, 0xD2, 0x84, 0x84, 0xBE, 0xA7,
    };

    [TestMethod]
    public void Obfuscate_ZeroBytes_GivesTheKeyTwiceThenTheRestUnchanged()
    {
        var data = new byte[100];

        var obfuscated = XpsFontObfuscation.Obfuscate(data, PartName);

        CollectionAssert.AreEqual(ExpectedKey, obfuscated.Take(16).ToArray());
        CollectionAssert.AreEqual(ExpectedKey, obfuscated.Skip(16).Take(16).ToArray());
        Assert.IsTrue(obfuscated.Skip(32).All(b => b == 0), "only the first 32 bytes are changed");
        Assert.IsTrue(data.All(b => b == 0), "the input is not changed");
    }

    [TestMethod]
    public void Deobfuscate_IsTheInverseOfObfuscate()
    {
        var random = new Random(5);
        var font = new byte[4096];
        random.NextBytes(font);

        var back = XpsFontObfuscation.Deobfuscate(XpsFontObfuscation.Obfuscate(font, PartName), PartName);

        CollectionAssert.AreEqual(font, back);
    }

    [DataTestMethod]
    [DataRow("/Resources/Fonts/A7BE8484-D2DA-44B0-9A7C-482F26E78404.odttf")]
    [DataRow("/Resources/Fonts/a7be8484-d2da-44b0-9a7c-482f26e78404.ODTTF")]
    [DataRow("Resources\\Fonts\\{A7BE8484-D2DA-44B0-9A7C-482F26E78404}.odttf")]
    [DataRow("A7BE8484D2DA44B09A7C482F26E78404.odttf")]
    [DataRow("/A7BE8484-D2DA-44B0-9A7C-482F26E78404")]
    public void Key_DoesNotDependOnCaseBracesDashesOrFolder(string partName)
    {
        CollectionAssert.AreEqual(ExpectedKey, XpsFontObfuscation.Obfuscate(new byte[32], partName).Take(16).ToArray());
    }

    [DataTestMethod]
    [DataRow("/Resources/Fonts/arial.ttf")]
    [DataRow("/Resources/Fonts/A7BE8484-D2DA-44B0-9A7C-482F26E7840.odttf")]
    [DataRow("/Resources/Fonts/A7BE8484-D2DA-44B0-9A7C-482F26E784041.odttf")]
    [DataRow("/Resources/Fonts/G7BE8484-D2DA-44B0-9A7C-482F26E78404.odttf")]
    [DataRow("")]
    public void PartNameWithoutAGuid_HasNoKey(string partName)
    {
        Assert.IsFalse(XpsFontObfuscation.HasKey(partName));
        Assert.ThrowsException<ArgumentException>(() => XpsFontObfuscation.Deobfuscate(new byte[40], partName));
        Assert.IsFalse(XpsFontObfuscation.TryDeobfuscate(new byte[40], partName, out _));
    }

    [TestMethod]
    public void TryDeobfuscate_WithAKey_ReturnsTheFont()
    {
        var font = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

        Assert.IsTrue(XpsFontObfuscation.TryDeobfuscate(XpsFontObfuscation.Obfuscate(font, PartName), PartName, out var result));
        CollectionAssert.AreEqual(font, result);
    }

    [TestMethod]
    public void ShortData_IsHandledWithoutAnException()
    {
        var obfuscated = XpsFontObfuscation.Obfuscate(new byte[5], PartName);

        CollectionAssert.AreEqual(ExpectedKey.Take(5).ToArray(), obfuscated);
        Assert.AreEqual(0, XpsFontObfuscation.Obfuscate(Array.Empty<byte>(), PartName).Length);
    }

    [TestMethod]
    public void NullArguments_AreRefused()
    {
        Assert.ThrowsException<ArgumentNullException>(() => XpsFontObfuscation.Deobfuscate(null!, PartName));
        Assert.ThrowsException<ArgumentNullException>(() => XpsFontObfuscation.Deobfuscate(new byte[40], null!));
        Assert.ThrowsException<ArgumentNullException>(() => XpsFontObfuscation.TryDeobfuscate(null!, PartName, out _));
    }

    // The fonts of a real package (Apache POI's sample, a PowerPoint file converted by Windows) must come out as fonts.
    [TestMethod]
    public void Deobfuscate_FontsOfARealPackage_AreOpenTypeOrTrueTypeFiles()
    {
        var package = XpsPackage.Load(Path.Combine(FindCorpusReal(), "apache-poi", "testPPT.xps"));

        var fonts = package.UnknownParts.Where(p => p.Key.EndsWith(".odttf", StringComparison.OrdinalIgnoreCase)).ToList();

        Assert.IsTrue(fonts.Count > 0, "the sample has embedded fonts");
        foreach (var part in fonts)
        {
            var font = XpsFontObfuscation.Deobfuscate(part.Value, part.Key);
            var tag = ((uint)font[0] << 24) | ((uint)font[1] << 16) | ((uint)font[2] << 8) | font[3];
            Assert.IsTrue(tag == 0x00010000 || tag == 0x74727565 || tag == 0x4F54544F || tag == 0x74746366,
                part.Key + " starts with 0x" + tag.ToString("X8") + ": not a font after de-obfuscation");
            Assert.IsFalse(part.Value.Take(4).SequenceEqual(font.Take(4)), "the stored bytes differ from the font in the first bytes");
            CollectionAssert.AreEqual(part.Value.Skip(32).ToArray(), font.Skip(32).ToArray(), "bytes after the 32nd are stored as they are");
        }
    }

    private static string FindCorpusReal()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "test", "corpus-real");
            if (Directory.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("test/corpus-real was not found above " + AppContext.BaseDirectory);
    }
}
