using System;
using System.Collections.Generic;
using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>The pages of a package as the rendering API counts them: all pages of all documents, in reading order.</summary>
internal static class PageList
{
    internal static IReadOnlyList<XpsFixedPage> Pages(XpsPackage package)
    {
        if (package is null) throw new ArgumentNullException(nameof(package));

        var pages = new List<XpsFixedPage>();
        foreach (var document in package.Documents)
        {
            pages.AddRange(document.Pages);
        }

        return pages;
    }

    /// <summary>The page at <paramref name="pageIndex"/>, or an <see cref="ArgumentOutOfRangeException"/> that says how many pages there are.</summary>
    internal static XpsFixedPage Get(XpsPackage package, int pageIndex, string parameterName)
    {
        var pages = Pages(package);
        if (pageIndex < 0 || pageIndex >= pages.Count)
        {
            throw new ArgumentOutOfRangeException(parameterName, pageIndex, "Page index " + pageIndex + " is out of range (the package has " + pages.Count + " page(s)).");
        }

        return pages[pageIndex];
    }

    /// <summary>The first page and the number of pages that <paramref name="pageIndex"/> and <paramref name="pageCount"/> select (a count of 0 or less means all remaining pages).</summary>
    internal static (int Start, int Count) Range(XpsPackage package, int pageIndex, int pageCount)
    {
        var total = Pages(package).Count;
        if (total == 0)
        {
            throw new InvalidOperationException("The package has no pages.");
        }

        if (pageIndex < 0 || pageIndex >= total)
        {
            throw new ArgumentOutOfRangeException("options", pageIndex, "Page index " + pageIndex + " is out of range (the package has " + total + " page(s)).");
        }

        var remaining = total - pageIndex;
        return (pageIndex, pageCount <= 0 ? remaining : Math.Min(pageCount, remaining));
    }
}
