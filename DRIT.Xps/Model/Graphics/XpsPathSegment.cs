namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Abstract base for all XPS path-segment types.
/// Maps to the segment children of <see cref="XpsPathFigure"/>.
/// </summary>
public abstract class XpsPathSegment
{
    /// <summary>
    /// Whether the segment contributes to stroke rendering.
    /// XPS default: <see langword="true"/>.
    /// </summary>
    public bool IsStroked { get; set; } = true;
}
