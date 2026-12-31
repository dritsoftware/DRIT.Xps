using System;
using System.Collections.Generic;
using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>What a colour profile (the part a <c>ContextColor</c> names) says about the colours that use it: the colour space of its data, read from the header
/// (bytes 16 to 19 of an ICC profile). The profile itself is not applied (see <see cref="ColorConverter"/>).</summary>
internal enum ProfileSpace
{
    /// <summary>The profile is missing or unreadable, or its data space is one that is not handled: the number of channels decides.</summary>
    Unknown,
    Gray,
    Rgb,
    Cmyk,
}

/// <summary>The colour spaces of the profiles of one package, read once.</summary>
internal sealed class ColorProfiles
{
    private readonly XpsPackage _package;
    private readonly object _gate = new();
    private readonly Dictionary<string, ProfileSpace> _spaces = new(StringComparer.Ordinal);

    internal ColorProfiles(XpsPackage package) => _package = package;

    internal ProfileSpace SpaceOf(string? profileUri, XpsFixedPage page)
    {
        if (string.IsNullOrWhiteSpace(profileUri))
        {
            return ProfileSpace.Unknown;
        }

        var key = (page.PartUri ?? string.Empty) + "|" + profileUri;
        lock (_gate)
        {
            if (_spaces.TryGetValue(key, out var known))
            {
                return known;
            }

            var space = ProfileSpace.Unknown;
            if (_package.TryGetPartBytes(profileUri!, page, out var bytes) && bytes.Length >= 20)
            {
                var signature = System.Text.Encoding.ASCII.GetString(bytes, 16, 4);
                space = signature switch
                {
                    "GRAY" => ProfileSpace.Gray,
                    "RGB " => ProfileSpace.Rgb,
                    "CMYK" => ProfileSpace.Cmyk,
                    _ => ProfileSpace.Unknown,
                };
            }

            _spaces[key] = space;
            return space;
        }
    }
}
