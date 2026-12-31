namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// An elliptical arc segment.
/// Maps to the <c>ArcSegment</c> element (XSD type <c>CT_ArcSegment</c>).
/// </summary>
public sealed class XpsArcSegment : XpsPathSegment
{
    /// <summary>Arc endpoint coordinate.</summary>
    public XpsPoint Point { get; set; }

    /// <summary>
    /// Ellipse radii: <see cref="XpsSize.Width"/> = X-radius, <see cref="XpsSize.Height"/> = Y-radius.
    /// Both values must be positive.
    /// </summary>
    public XpsSize Size { get; set; }

    /// <summary>
    /// Clockwise rotation of the ellipse's X-axis relative to the current coordinate
    /// system, in degrees.
    /// </summary>
    public double RotationAngle { get; set; }

    /// <summary>
    /// <see langword="true"/> → use the arc spanning ≥ 180°;
    /// <see langword="false"/> → use the arc spanning &lt; 180°.
    /// </summary>
    public bool IsLargeArc { get; set; }

    /// <summary>Direction in which the arc is drawn.</summary>
    public XpsSweepDirection SweepDirection { get; set; }
}
