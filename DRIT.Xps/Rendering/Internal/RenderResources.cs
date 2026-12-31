using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>What drawing needs from the package besides the visual tree: the page (references are relative to it), the font and image caches of the renderer and the
/// <c>RenderText</c> and <c>RenderImages</c> switches.</summary>
internal sealed class RenderResources
{
    internal RenderResources(XpsFixedPage page, PackageCaches caches, bool textEnabled, bool imagesEnabled)
    {
        Page = page;
        Fonts = caches.Fonts;
        Images = caches.Images;
        Profiles = caches.Profiles;
        TextEnabled = textEnabled;
        ImagesEnabled = imagesEnabled;
    }

    internal XpsFixedPage Page { get; }

    internal FontCache Fonts { get; }

    internal ImageCache Images { get; }

    internal ColorProfiles Profiles { get; }

    internal bool TextEnabled { get; }

    internal bool ImagesEnabled { get; }
}
