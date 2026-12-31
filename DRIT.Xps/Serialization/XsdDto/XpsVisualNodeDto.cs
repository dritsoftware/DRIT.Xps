namespace DRIT.Xps.Serialization.XsdDto;

/// <summary>
/// Abstract DTO carrying the common visual-node attributes shared by <c>Canvas</c>,
/// <c>Path</c>, and <c>Glyphs</c>.  All attribute values are nullable: a null
/// value means the attribute was absent in the source XML.  Required-attribute
/// diagnostics are emitted by <see cref="XpsGraphicsDtoReader"/>, not here.
/// </summary>
internal abstract class XpsVisualNodeDto
{
    // ---- RenderTransform -------------------------------------------------------
    // Attribute form:  inline "m11,m12,m21,m22,dx,dy" string  OR  "{StaticResource key}"
    public string? RenderTransformAttribute { get; set; }
    // Property-element form: <Canvas.RenderTransform><MatrixTransform …/></Canvas.RenderTransform>
    public XpsMatrixTransformDto? RenderTransformElement { get; set; }

    // ---- Clip ------------------------------------------------------------------
    // Attribute form:  abbreviated path string  OR  "{StaticResource key}"
    public string? ClipAttribute { get; set; }
    // Property-element form: <Canvas.Clip><PathGeometry …/></Canvas.Clip>
    public XpsPathGeometryDto? ClipElement { get; set; }

    // ---- Opacity ---------------------------------------------------------------
    // O; null = not present; mapper applies XPS default of 1.0
    public double? Opacity { get; set; }

    // ---- OpacityMask -----------------------------------------------------------
    // Attribute form: "{StaticResource key}"
    public string? OpacityMaskAttribute { get; set; }
    // Property-element form: <Canvas.OpacityMask><[Brush]/></Canvas.OpacityMask>
    public XpsBrushDto? OpacityMaskElement { get; set; }

    // ---- Common identity / navigation -----------------------------------------
    public string? Name { get; set; }
    public string? NavigateUri { get; set; }

    // ---- Rendering hints -------------------------------------------------------
    // O; default false
    public bool? UseAliasedEdgeMode { get; set; }

    // ---- Automation ------------------------------------------------------------
    // From @AutomationProperties.Name
    public string? AutomationName { get; set; }
    // From @AutomationProperties.HelpText
    public string? AutomationHelpText { get; set; }
}
