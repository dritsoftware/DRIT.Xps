using System.Collections.Generic;

namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// An XPS <c>Canvas</c> element: a grouping container for visual elements.
/// Maps to XSD type <c>CT_Canvas</c>.
/// </summary>
public sealed class XpsCanvasNode : XpsVisualNode
{
    /// <summary>
    /// When <see langword="true"/>, edges snap to device pixels.
    /// XPS default: <see langword="false"/>.
    /// </summary>
    public bool SnapsToDevicePixels { get; set; }

    /// <summary>
    /// The <c>x:Uid</c> attribute of a canvas as it was read. It is not part of the XPS schema, so the writer does not write it
    /// (<see cref="DRIT.Xps.Serialization.GraphicsWriter.XpsGraphicsWriter.Validate"/> reports that).
    /// </summary>
    public string? Uid { get; set; }

    /// <summary>
    /// Resource dictionary scoped to this canvas.
    /// Resources are visible to all descendants that do not shadow them with a
    /// closer-scoped dictionary.
    /// </summary>
    public XpsResourceDictionary? Resources { get; set; }

    /// <summary>
    /// Ordered list of visual children: <see cref="XpsCanvasNode"/>,
    /// <see cref="XpsPathNode"/>, or <see cref="XpsGlyphsNode"/>.
    /// </summary>
    public IList<XpsVisualNode> Children { get; } = new List<XpsVisualNode>();
}
