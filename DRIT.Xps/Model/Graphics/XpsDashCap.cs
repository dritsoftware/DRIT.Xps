namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Shape applied to the ends of a dash in a dashed stroke.
/// Maps to XSD type <c>ST_DashCap</c>.
/// </summary>
public enum XpsDashCap
{
    /// <summary>Flat cap — no extension beyond the dash endpoint. XPS default.</summary>
    Flat,

    /// <summary>Semicircular cap centered on the dash endpoint.</summary>
    Round,

    /// <summary>Square cap extending half the stroke width beyond the endpoint.</summary>
    Square,

    /// <summary>Triangular cap extending half the stroke width beyond the endpoint.</summary>
    Triangle,
}
