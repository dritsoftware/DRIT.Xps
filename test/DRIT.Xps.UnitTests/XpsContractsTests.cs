using DRIT.Xps.Model;
using DRIT.Xps.Options;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class XpsContractsTests
{
    [TestMethod]
    public void ReadOptions_HaveSafeDefaultValues()
    {
        var options = new XpsReadOptions();

        Assert.IsTrue(options.PreserveUnknownParts);
        Assert.IsTrue(options.ValidateRelationships);
        Assert.IsFalse(options.ThrowOnInvalidStructure);
        Assert.IsTrue(options.MaxUncompressedPackageBytes > 0);
        Assert.IsTrue(options.MaxPartCount > 0);
    }

    [TestMethod]
    public void WriteOptions_HaveDeterministicDefaults()
    {
        var options = new XpsWriteOptions();

        Assert.IsTrue(options.DeterministicOutput);
        Assert.IsTrue(options.PreserveUnknownParts);
        Assert.IsTrue(options.PreventSignedPackageRewrite);
    }

    [TestMethod]
    public void DocumentModel_CanRepresentDocumentPageHierarchy()
    {
        var document = new XpsPackage();
        var fixedDocument = new XpsFixedDocument { DocumentIndex = 1, PartUri = "/Documents/1/FixedDoc.fdoc" };
        fixedDocument.Pages.Add(new XpsFixedPage { PageIndex = 1, Width = 816, Height = 1056, PartUri = "/Documents/1/Pages/1.fpage" });
        document.Documents.Add(fixedDocument);

        Assert.AreEqual(1, document.Documents.Count);
        Assert.AreEqual(1, document.Documents[0].Pages.Count);
        Assert.AreEqual(1, document.Documents[0].Pages[0].PageIndex);
    }
}