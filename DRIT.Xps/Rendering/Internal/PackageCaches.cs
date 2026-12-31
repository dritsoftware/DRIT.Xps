using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>What a renderer keeps for the package it renders: the decoded fonts and images and the colour spaces of the profiles.</summary>
internal sealed class PackageCaches
{
    internal PackageCaches(XpsPackage package)
    {
        Fonts = new FontCache(package);
        Images = new ImageCache(package);
        Profiles = new ColorProfiles(package);
    }

    internal FontCache Fonts { get; }

    internal ImageCache Images { get; }

    internal ColorProfiles Profiles { get; }
}
