namespace DRIT.Xps.Rendering;

/// <summary>The part of a fixed page that is rendered.</summary>
public enum XpsPageBox
{
    /// <summary>The whole page: <c>(0, 0)</c> to <c>(Width, Height)</c>. This is what a viewer shows.</summary>
    Page = 0,

    /// <summary>The <c>ContentBox</c> of the page: where its content is meant to be. A page without a content box is rendered whole.</summary>
    Content = 1,

    /// <summary>The <c>BleedBox</c> of the page: the area that is still printed beyond the trim. A page without a bleed box is rendered whole.</summary>
    Bleed = 2,
}
