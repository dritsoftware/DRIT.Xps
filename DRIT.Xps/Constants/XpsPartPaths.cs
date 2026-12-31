using System;
using DRIT.Xps.Packaging.Opc;

namespace DRIT.Xps;

/// <summary>
/// Canonical part path builder for XPS package content.
/// </summary>
public static class XpsPartPaths
{
    /// <summary>The canonical part name of the fixed document sequence (<c>/FixedDocSeq.fdseq</c>).</summary>
    public static string FixedDocumentSequence => "/FixedDocSeq.fdseq";

    /// <summary>The canonical part name of fixed document <paramref name="documentIndex"/> (one-based).</summary>
    public static string FixedDocument(int documentIndex)
    {
        EnsureOneBased(documentIndex, nameof(documentIndex));
        return $"/Documents/{documentIndex}/FixedDoc.fdoc";
    }

    /// <summary>The canonical part name of page <paramref name="pageIndex"/> of fixed document <paramref name="documentIndex"/> (both one-based).</summary>
    public static string FixedPage(int documentIndex, int pageIndex)
    {
        EnsureOneBased(documentIndex, nameof(documentIndex));
        EnsureOneBased(pageIndex, nameof(pageIndex));
        return $"/Documents/{documentIndex}/Pages/{pageIndex}.fpage";
    }

    /// <summary>
    /// The part name of a resource of a document (<c>/Documents/n/Resources/fileName</c>).
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="fileName"/> makes the part name invalid (a separator, a space, a character outside ASCII that is not percent-encoded).</exception>
    public static string DocumentResource(int documentIndex, string fileName)
    {
        EnsureOneBased(documentIndex, nameof(documentIndex));
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("Value cannot be null or whitespace.", nameof(fileName));
        }

        if (fileName.IndexOf('/') >= 0 || fileName.IndexOf('\\') >= 0)
        {
            throw new ArgumentException("A file name has no folder: '" + fileName + "'.", nameof(fileName));
        }

        var partName = $"/Documents/{documentIndex}/Resources/{fileName}";
        var problem = OpcPartName.Validate(partName);
        if (problem is not null)
        {
            throw new ArgumentException("The part name '" + partName + "' is not valid: " + problem + ".", nameof(fileName));
        }

        return partName;
    }

    private static void EnsureOneBased(int value, string parameterName)
    {
        if (value < 1)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Index must be one-based and greater than zero.");
        }
    }
}
