using System;
using System.Collections.Generic;
using DRIT.Xps.Model;
using DRIT.Xps.Packaging.Opc;

namespace DRIT.Xps.Packaging;

/// <summary>
/// Finds the part that a reference in markup (a <c>FontUri</c>, an <c>ImageSource</c>, a resource dictionary <c>Source</c>) names. A reference is a
/// part name (absolute, starting with <c>/</c>) or a path relative to the part that holds it; part names are compared without regard to case, and a
/// name may be written with percent-escapes. A fragment (<c>#2</c>, the face of a font collection) is not part of the name.
/// </summary>
internal static class XpsPartResolver
{
    /// <summary>The reference without its fragment (and query), and the fragment without the <c>#</c> (empty when there is none).</summary>
    internal static string SplitFragment(string reference, out string fragment)
    {
        fragment = string.Empty;
        var hash = reference.IndexOf('#');
        if (hash >= 0)
        {
            fragment = reference.Substring(hash + 1);
            reference = reference.Substring(0, hash);
        }

        var query = reference.IndexOf('?');
        return query >= 0 ? reference.Substring(0, query) : reference;
    }

    /// <summary>
    /// The names under which the part might be stored, most likely first: the resolved name, its percent-decoded form, and the percent-encoded form
    /// of that. Empty when <paramref name="reference"/> names nothing in the package (empty, or an external URI with a scheme).
    /// </summary>
    internal static IEnumerable<string> Candidates(string reference, string? ownerPartName)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            yield break;
        }

        var path = SplitFragment(reference.Trim(), out _);
        if (path.Length == 0)
        {
            yield break;
        }

        var owner = new Uri(string.IsNullOrWhiteSpace(ownerPartName) ? "/" : ownerPartName!, UriKind.RelativeOrAbsolute);
        var resolved = ZipPackUriHelper.ResolvePartUri(owner, new Uri(path, UriKind.RelativeOrAbsolute));
        var name = resolved.OriginalString.Replace('\\', '/');
        if (name.Contains("://") || (name.IndexOf(':') > 1))
        {
            yield break; // an external reference
        }

        if (!name.StartsWith("/", StringComparison.Ordinal))
        {
            name = "/" + name;
        }

        yield return name;

        string decoded;
        try
        {
            decoded = Uri.UnescapeDataString(name);
        }
        catch (UriFormatException)
        {
            yield break;
        }

        if (!string.Equals(decoded, name, StringComparison.Ordinal))
        {
            yield return decoded;
        }

        var encoded = EscapeSegments(decoded);
        if (!string.Equals(encoded, name, StringComparison.Ordinal) && !string.Equals(encoded, decoded, StringComparison.Ordinal))
        {
            yield return encoded;
        }
    }

    /// <summary>The key under which <paramref name="package"/> stores the part that <paramref name="reference"/> names, or <see langword="null"/>.</summary>
    internal static string? Find(XpsPackage package, string reference, string? ownerPartName)
    {
        foreach (var candidate in Candidates(reference, ownerPartName))
        {
            if (!package.UnknownParts.ContainsKey(candidate))
            {
                continue;
            }

            // the key as the package stores it (the dictionary ignores case, so callers that cache by name get one entry per part)
            foreach (var key in package.UnknownParts.Keys)
            {
                if (string.Equals(key, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    return key;
                }
            }

            return candidate;
        }

        return null;
    }

    private static string EscapeSegments(string name)
    {
        var segments = name.Split('/');
        for (var i = 0; i < segments.Length; i++)
        {
            segments[i] = Uri.EscapeDataString(segments[i]);
        }

        return string.Join("/", segments);
    }
}
