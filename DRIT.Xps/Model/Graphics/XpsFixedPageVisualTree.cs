using System.Collections.Generic;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// The curated runtime model for an XPS <c>FixedPage</c> visual tree.
/// Represents the root of the graphics object graph for one page.
/// Maps to XSD type <c>CT_FixedPage</c>.
/// </summary>
public sealed class XpsFixedPageVisualTree
{
    /// <summary>Page width in XPS units (1 unit = 1/96 inch). Required.</summary>
    public double Width { get; set; }

    /// <summary>Page height in XPS units. Required.</summary>
    public double Height { get; set; }

    /// <summary>
    /// Optional content box (<c>left,top,width,height</c>) bounding the printable region.
    /// <see langword="null"/> when absent.
    /// </summary>
    public XpsRect? ContentBox { get; set; }

    /// <summary>
    /// Optional bleed box (<c>left,top,width,height</c>) used for marks beyond the content area.
    /// <see langword="null"/> when absent.
    /// </summary>
    public XpsRect? BleedBox { get; set; }

    /// <summary>BCP-47 language tag from <c>xml:lang</c>. Required by the XPS spec.</summary>
    public string? Language { get; set; }

    /// <summary>
    /// A hyperlink found on the page element itself. XPS does not allow one there, so the writer refuses a tree that has it: put the
    /// URI on a node (<see cref="XpsVisualNode.NavigateUri"/>), for example a canvas that holds the page content.
    /// </summary>
    public string? NavigateUri { get; set; }

    /// <summary>
    /// Page-scoped resource dictionary.
    /// Resources here are in the outermost scope, visible to all children.
    /// </summary>
    public XpsResourceDictionary? Resources { get; set; }

    /// <summary>
    /// Ordered list of direct visual children:
    /// <see cref="XpsCanvasNode"/>, <see cref="XpsPathNode"/>, or <see cref="XpsGlyphsNode"/>.
    /// </summary>
    public IList<XpsVisualNode> Children { get; } = new List<XpsVisualNode>();
}
