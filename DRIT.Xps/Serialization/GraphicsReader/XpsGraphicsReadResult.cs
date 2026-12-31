using System.Collections.Generic;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Validation;

namespace DRIT.Xps.Serialization.GraphicsReader;

/// <summary>
/// What <see cref="XpsGraphicsReader"/> made of a page: the visual tree and what was wrong with the markup.
/// </summary>
public sealed class XpsGraphicsReadResult
{
    internal XpsGraphicsReadResult(XpsFixedPageVisualTree tree, IReadOnlyList<ValidationIssue> issues, IReadOnlyList<string> diagnostics)
    {
        Tree = tree;
        Issues = issues;
        Diagnostics = diagnostics;
    }

    /// <summary>The page as a visual tree. Whatever could not be read is left out or defaulted, and is reported in <see cref="Issues"/> and <see cref="Diagnostics"/>.</summary>
    public XpsFixedPageVisualTree Tree { get; }

    /// <summary>Problems found while the markup was turned into the tree (a missing required attribute, an unresolved resource reference, a value that is not valid).</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; }

    /// <summary>Structural problems found while the XML was read (an element in the wrong place, an entry without a key, a remote dictionary that was not loaded).</summary>
    public IReadOnlyList<string> Diagnostics { get; }
}
