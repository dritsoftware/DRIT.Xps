namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Abstract base for the three XPS visual element types: <see cref="XpsCanvasNode"/>,
/// <see cref="XpsPathNode"/>, and <see cref="XpsGlyphsNode"/>.
/// Carries all properties shared across every visual element.
/// </summary>
public abstract class XpsVisualNode
{
    // ---- RenderTransform -------------------------------------------------------

    /// <summary>
    /// Affine transform applied to the element and all its descendants before
    /// rendering.  <see langword="null"/> is equivalent to the identity transform.
    /// </summary>
    public XpsMatrixTransform? RenderTransform { get; set; }

    // ---- Clip ------------------------------------------------------------------

    /// <summary>
    /// Clip geometry.  Only pixels inside this geometry are rendered.
    /// <see langword="null"/> means no clipping.
    /// </summary>
    public XpsPathGeometry? Clip { get; set; }

    // ---- Opacity ---------------------------------------------------------------

    /// <summary>
    /// Uniform opacity multiplier applied to the entire element subtree.
    /// XPS default: <c>1.0</c> (fully opaque).
    /// </summary>
    public double Opacity { get; set; } = 1.0;

    // ---- OpacityMask -----------------------------------------------------------

    /// <summary>
    /// Brush whose alpha channel is used as a per-pixel opacity mask.
    /// <see langword="null"/> means no mask.
    /// </summary>
    public XpsBrush? OpacityMask { get; set; }

    // ---- Identity and navigation -----------------------------------------------

    /// <summary>Element name used for resource dictionary lookup (<c>x:Name</c> or <c>Name</c>).</summary>
    public string? Name { get; set; }

    /// <summary>
    /// URI navigated to when the element is selected (<c>FixedPage.NavigateUri</c>). A place inside the package is named by the fixed
    /// document and a link target of it (<c>../FixedDoc.fdoc#name</c> from a page, see <see cref="DRIT.Xps.Model.XpsFixedPage.LinkTargets"/>).
    /// </summary>
    public string? NavigateUri { get; set; }

    // ---- Rendering hints -------------------------------------------------------

    /// <summary>
    /// When <see langword="true"/>, edges are rendered in aliased (non-anti-aliased) mode.
    /// XPS default: <see langword="false"/>.
    /// </summary>
    public bool UseAliasedEdgeMode { get; set; }

    // ---- Accessibility ---------------------------------------------------------

    /// <summary>Automation accessible name (<c>AutomationProperties.Name</c>).</summary>
    public string? AutomationName { get; set; }

    /// <summary>Automation help text (<c>AutomationProperties.HelpText</c>).</summary>
    public string? AutomationHelpText { get; set; }
}
