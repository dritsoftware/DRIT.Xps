using System;
using DRIT.Xps.Model;

namespace DRIT.Xps.UnitTests;

/// <summary>
/// A reference in markup (<c>FontUri</c>, <c>ImageSource</c>, a dictionary <c>Source</c>) is a part name or a path relative to the page; the package finds the
/// part it names, without regard to case, with percent-escapes decoded, and ignoring a fragment.
/// </summary>
[TestClass]
public sealed class PartLookupTests
{
    private static readonly byte[] Font = { 1, 2, 3 };
    private static readonly byte[] Image = { 4, 5 };

    private static (XpsPackage Package, XpsFixedPage Page) Sample()
    {
        var package = new XpsPackage();
        var page = new XpsFixedPage { PartUri = "/Documents/1/Pages/1.fpage" };
        package.UnknownParts["/Documents/1/Resources/Fonts/A.odttf"] = Font;
        package.UnknownParts["/Resources/My Image.png"] = Image;
        package.PartContentTypes["/Documents/1/Resources/Fonts/A.odttf"] = XpsContentTypes.ObfuscatedFont;
        return (package, page);
    }

    [DataTestMethod]
    [DataRow("/Documents/1/Resources/Fonts/A.odttf")]
    [DataRow("../Resources/Fonts/A.odttf")]
    [DataRow("./../Resources/Fonts/./A.odttf")]
    [DataRow("../Resources/Fonts/a.ODTTF")]
    [DataRow("/documents/1/RESOURCES/fonts/a.odttf")]
    [DataRow("..\\Resources\\Fonts\\A.odttf")]
    [DataRow("../Resources/Fonts/A.odttf#0")]
    [DataRow("../Resources/Fonts/A.odttf#2")]
    [DataRow("  ../Resources/Fonts/A.odttf  ")]
    public void Reference_ToAStoredPart_IsFound(string reference)
    {
        var (package, page) = Sample();

        Assert.IsTrue(package.TryGetPartBytes(reference, page, out var bytes), reference);
        CollectionAssert.AreEqual(Font, bytes);
        Assert.IsTrue(package.TryResolvePartName(reference, page, out var name));
        Assert.AreEqual("/Documents/1/Resources/Fonts/A.odttf", name, "the key of the part, so UnknownParts and PartContentTypes can be indexed with it");
        Assert.AreEqual(XpsContentTypes.ObfuscatedFont, package.PartContentTypes[name]);
    }

    [DataTestMethod]
    [DataRow("/Resources/My%20Image.png")]
    [DataRow("/Resources/My Image.png")]
    [DataRow("../../../Resources/My%20Image.png")]
    [DataRow("/resources/my%20image.PNG")]
    public void PercentEscapes_AreComparedDecoded(string reference)
    {
        var (package, page) = Sample();

        Assert.IsTrue(package.TryGetPartBytes(reference, page, out var bytes), reference);
        CollectionAssert.AreEqual(Image, bytes);
    }

    [TestMethod]
    public void StoredNameWithEscapes_IsFoundByTheDecodedReference()
    {
        var package = new XpsPackage();
        package.UnknownParts["/Resources/My%20Image.png"] = Image;

        Assert.IsTrue(package.TryGetPartBytes("/Resources/My Image.png", null, out var bytes));
        CollectionAssert.AreEqual(Image, bytes);
    }

    [TestMethod]
    public void WithoutAPage_RelativeReferencesAreRelativeToTheRoot()
    {
        var (package, _) = Sample();

        Assert.IsTrue(package.TryGetPartBytes("Documents/1/Resources/Fonts/A.odttf", null, out _));
        Assert.IsTrue(package.TryGetPartBytes("../Documents/1/Resources/Fonts/A.odttf", null, out _), "a path that climbs out of the package stops at the root");
    }

    [DataTestMethod]
    [DataRow("../Resources/Fonts/B.odttf")]
    [DataRow("/Resources/Fonts/A.odttf")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("#2")]
    [DataRow("https://example.com/Documents/1/Resources/Fonts/A.odttf")]
    [DataRow("file:///Documents/1/Resources/Fonts/A.odttf")]
    public void Reference_ToNothing_IsNotFound(string reference)
    {
        var (package, page) = Sample();

        Assert.IsFalse(package.TryGetPartBytes(reference, page, out var bytes), reference);
        Assert.AreEqual(0, bytes.Length);
        Assert.IsFalse(package.TryResolvePartName(reference, page, out var name));
        Assert.AreEqual(string.Empty, name);
    }

    [TestMethod]
    public void NullReference_IsRefused()
    {
        var (package, page) = Sample();

        Assert.ThrowsException<ArgumentNullException>(() => package.TryGetPartBytes(null!, page, out _));
        Assert.ThrowsException<ArgumentNullException>(() => package.TryResolvePartName(null!, page, out _));
    }

    [TestMethod]
    public void MalformedEscape_DoesNotThrow()
    {
        var (package, page) = Sample();

        Assert.IsFalse(package.TryGetPartBytes("../Resources/%zz/%.png", page, out _));
        Assert.IsFalse(package.TryGetPartBytes("/Resources/%E0%A4%A.png", page, out _));
    }
}
