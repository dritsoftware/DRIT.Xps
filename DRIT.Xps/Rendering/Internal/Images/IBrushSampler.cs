namespace DRIT.Xps.Rendering.Internal;

/// <summary>A brush that has a colour at every device pixel: what <see cref="BrushRenderer"/> fills a shape with.</summary>
internal interface IBrushSampler
{
    /// <summary>False when the brush shows nothing at all.</summary>
    bool IsUsable { get; }

    /// <summary>
    /// The premultiplied colour (each channel 0 to 255, alpha included) at the device pixel (<paramref name="x"/>, <paramref name="y"/>): the square from
    /// (x, y) to (x + 1, y + 1); all zero where the brush is transparent.
    /// </summary>
    void Sample(int x, int y, out float b, out float g, out float r, out float a);
}
