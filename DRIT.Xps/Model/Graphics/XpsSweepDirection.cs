namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Direction of arc traversal for an <see cref="XpsArcSegment"/>.
/// Maps to XSD type <c>ST_SweepDirection</c>.
/// </summary>
public enum XpsSweepDirection
{
    /// <summary>Arc is drawn in the clockwise direction.</summary>
    Clockwise,

    /// <summary>Arc is drawn in the counter-clockwise direction.</summary>
    Counterclockwise,
}
