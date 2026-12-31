namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Synthetic font-style simulation applied to <see cref="XpsGlyphsNode"/> rendering.
/// Maps to XSD type <c>ST_StyleSimulations</c>.
/// </summary>
[Flags]
public enum XpsStyleSimulations
{
    /// <summary>No simulation.  XPS default.</summary>
    None = 0,

    /// <summary>Synthetic italic is applied by shearing the glyph outlines.</summary>
    ItalicSimulation = 1,

    /// <summary>Synthetic bold is applied by stroking the glyph outlines.</summary>
    BoldSimulation = 2,

    /// <summary>Both italic and bold simulations are applied.</summary>
    BoldItalicSimulation = ItalicSimulation | BoldSimulation,
}
