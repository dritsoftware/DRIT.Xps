using System;

namespace DRIT.Xps.UnitTests;

[TestClass]
public sealed class XpsConventionsTests
{
    [TestMethod]
    public void RelationshipTypeConstants_AreCanonicalUris()
    {
        Assert.AreEqual("http://schemas.microsoft.com/xps/2005/06/fixedrepresentation", XpsRelationshipTypes.FixedRepresentation);
        Assert.AreEqual("http://schemas.openxps.org/oxps/v1.0/fixedrepresentation", XpsRelationshipTypes.OpenXpsFixedRepresentation);
        Assert.AreEqual("http://schemas.microsoft.com/xps/2005/06/required-resource", XpsRelationshipTypes.RequiredResource);
        Assert.AreEqual("http://schemas.openxps.org/oxps/v1.0/required-resource", XpsRelationshipTypes.OpenXpsRequiredResource);
        Assert.AreEqual("http://schemas.microsoft.com/xps/2005/06/printticket", XpsRelationshipTypes.PrintTicket);
        Assert.AreEqual("http://schemas.openxps.org/oxps/v1.0/printticket", XpsRelationshipTypes.OpenXpsPrintTicket);
        Assert.AreEqual("http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail", XpsRelationshipTypes.Thumbnail);
        Assert.AreEqual("http://schemas.microsoft.com/xps/2005/06/documentstructure", XpsRelationshipTypes.DocumentStructure);
        Assert.AreEqual("http://schemas.microsoft.com/xps/2005/06/storyfragments", XpsRelationshipTypes.StoryFragments);
    }

    [TestMethod]
    public void ContentTypeConstants_AreExpectedValues()
    {
        Assert.AreEqual("application/vnd.ms-package.xps-fixeddocumentsequence+xml", XpsContentTypes.FixedDocumentSequence);
        Assert.AreEqual("application/vnd.ms-package.xps-fixeddocument+xml", XpsContentTypes.FixedDocument);
        Assert.AreEqual("application/vnd.ms-package.xps-fixedpage+xml", XpsContentTypes.FixedPage);
    }

    [TestMethod]
    public void PartPathBuilder_GeneratesExpectedCanonicalPaths()
    {
        Assert.AreEqual("/FixedDocSeq.fdseq", XpsPartPaths.FixedDocumentSequence);
        Assert.AreEqual("/Documents/2/FixedDoc.fdoc", XpsPartPaths.FixedDocument(2));
        Assert.AreEqual("/Documents/3/Pages/5.fpage", XpsPartPaths.FixedPage(3, 5));
        Assert.AreEqual("/Documents/1/Resources/image1.png", XpsPartPaths.DocumentResource(1, "image1.png"));
    }

    [TestMethod]
    public void PartPathBuilder_ThrowsForInvalidIndices()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => XpsPartPaths.FixedDocument(0));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => XpsPartPaths.FixedPage(1, 0));
    }
}