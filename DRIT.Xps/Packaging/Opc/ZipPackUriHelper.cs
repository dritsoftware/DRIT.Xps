using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace DRIT.Xps.Packaging.Opc;

internal static class ZipPackUriHelper
{
    /// <summary>
    ///     The part name that <paramref name="targetUri"/>, a relationship target found in the relationships of
    ///     <paramref name="sourceUri"/>, leads to. A target with a scheme (<c>https:</c>, <c>mailto:</c>) is returned as it is;
    ///     any other target is resolved against the folder of the source: <c>.</c> is skipped, <c>..</c> goes one folder up (and
    ///     stops at the root: a target that climbs out of the package names the part below the root), repeated and backslash
    ///     separators count as one <c>/</c>, and a target that starts with <c>/</c> is relative to the root. The result keeps a
    ///     leading <c>/</c> when the target or the source part had one.
    /// </summary>
    public static Uri ResolvePartUri(Uri sourceUri, Uri targetUri)
    {
        var target = targetUri.OriginalString;
        if (HasScheme(target))
        {
            return targetUri;
        }

        var segments = new List<string>();
        var source = sourceUri == null ? string.Empty : sourceUri.OriginalString.Replace('\\', '/');
        var rooted = target.StartsWith("/", StringComparison.Ordinal) || target.StartsWith("\\", StringComparison.Ordinal);
        if (!rooted)
        {
            // the folder of the source part (the package itself, written as a separator, has none)
            var folder = source.EndsWith("/", StringComparison.Ordinal) ? source : source.Substring(0, source.LastIndexOf('/') + 1);
            rooted = source.Length > 1 && source.StartsWith("/", StringComparison.Ordinal);
            Walk(segments, folder, false);
        }

        Walk(segments, target.Replace('\\', '/'), true);
        var path = string.Join("/", segments);
        return new Uri(rooted ? "/" + path : path, UriKind.RelativeOrAbsolute);
    }

    private static void Walk(List<string> segments, string path, bool isTarget)
    {
        foreach (var segment in path.Split('/'))
        {
            if (segment.Length == 0 || segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (segments.Count > 0)
                {
                    segments.RemoveAt(segments.Count - 1);
                }
                else if (isTarget)
                {
                    Trace.TraceWarning("ZipPackUriHelper.ResolvePartUri: the target {0} climbs out of the package; it names the part below the root", path);
                }

                continue;
            }

            segments.Add(segment);
        }
    }

    /// <summary>True for a target that starts with a URI scheme (<c>https:</c>, <c>mailto:</c>, <c>file:</c>), which names no part of the package.</summary>
    private static bool HasScheme(string target)
    {
        var colon = target.IndexOf(':');
        if (colon < 2)
        {
            return false; // no scheme; a single letter is a drive, not a scheme
        }

        for (var i = 0; i < colon; i++)
        {
            var c = target[i];
            var letter = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
            if (!(letter || (i > 0 && ((c >= '0' && c <= '9') || c == '+' || c == '-' || c == '.'))))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     The relative target that leads from the part (or folder, when it ends with <c>/</c>) <paramref name="sourceUri"/> to
    ///     <paramref name="targetUri"/>: <c>../</c> for each folder of the source that the target is not in, then the rest of the
    ///     target. Folders are the same folder when their names are the same after the percent-escapes are decoded and the case
    ///     is ignored (as part names are compared), and the target keeps the spelling it was given.
    /// </summary>
    public static Uri GetRelativeUri(Uri sourceUri, Uri targetUri)
    {
        var sourceText = sourceUri.OriginalString.Replace('\\', '/');
        var source = Segments(sourceText);
        var target = Segments(targetUri.OriginalString);
        var sourceFolders = sourceText.EndsWith("/", StringComparison.Ordinal) ? source.Count : Math.Max(0, source.Count - 1);

        var common = 0;
        while (common < sourceFolders && common < target.Count - 1 && SameName(source[common], target[common]))
        {
            common++;
        }

        var relative = new StringBuilder();
        for (var folder = common; folder < sourceFolders; folder++)
        {
            relative.Append("../");
        }

        relative.Append(string.Join("/", target.GetRange(common, target.Count - common)));
        return new Uri(relative.ToString(), UriKind.Relative);
    }

    /// <summary>The names of a path, without empty and <c>.</c> segments and with <c>..</c> applied.</summary>
    private static List<string> Segments(string path)
    {
        var segments = new List<string>();
        Walk(segments, path.Replace('\\', '/'), false);
        return segments;
    }

    private static bool SameName(string left, string right)
    {
        return string.Equals(Decode(left), Decode(right), StringComparison.OrdinalIgnoreCase);
    }

    private static string Decode(string name)
    {
        if (name.IndexOf('%') < 0)
        {
            return name;
        }

        try
        {
            return Uri.UnescapeDataString(name);
        }
        catch (UriFormatException)
        {
            return name; // a name that cannot be decoded is compared as it is
        }
    }
}
