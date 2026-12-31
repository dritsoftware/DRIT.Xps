namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Shape applied to the start or end of an open path stroke.
/// Maps to XSD type <c>ST_LineCap</c>.
/// </summary>
public enum XpsLineCap
{
    /// <summary>Flat cap — no extension beyond the path endpoint. XPS default.</summary>
    Flat,

    /// <summary>Semicircular cap centered on the path endpoint.</summary>
    Round,

    /// <summary>Square cap extending half the stroke width beyond the endpoint.</summary>
    Square,

    /// <summary>Triangular cap extending half the stroke width beyond the endpoint.</summary>
    Triangle,
}
