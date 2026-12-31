using System;

namespace DRIT.Xps.Packaging.Opc;

/// <summary>
/// The part name grammar of the Open Packaging Conventions (ECMA-376 part 2, 9.1.1.1): a part name is an absolute path of
/// non-empty segments made of URI path characters, with everything else percent-encoded.
/// </summary>
internal static class OpcPartName
{
    /// <summary>The reason <paramref name="name"/> is not a valid part name, or <c>null</c> when it is valid.</summary>
    internal static string? Validate(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return "the name is empty";
        }

        if (name[0] != '/')
        {
            return "the name does not start with '/'";
        }

        if (name.Length == 1)
        {
            return "the name has no segment";
        }

        if (name[name.Length - 1] == '/')
        {
            return "the name ends with '/'";
        }

        var segmentStart = 1;
        for (var i = 1; i <= name.Length; i++)
        {
            if (i < name.Length && name[i] != '/')
            {
                continue;
            }

            var length = i - segmentStart;
            if (length == 0)
            {
                return "the name has an empty segment";
            }

            if (name[i - 1] == '.')
            {
                return "a segment ends with '.' ('.' and '..' segments are not allowed)";
            }

            segmentStart = i + 1;
        }

        for (var i = 1; i < name.Length; i++)
        {
            var c = name[i];
            if (c == '/')
            {
                continue;
            }

            if (c == '%')
            {
                if (i + 2 >= name.Length)
                {
                    return "a '%' is not followed by two hexadecimal digits";
                }

                var high = HexValue(name[i + 1]);
                var low = HexValue(name[i + 2]);
                if (high < 0 || low < 0)
                {
                    return "a '%' is not followed by two hexadecimal digits";
                }

                var decoded = (char)(high * 16 + low);
                if (decoded == '/' || decoded == '\\')
                {
                    return "a percent-encoded '/' or '\\' is not allowed";
                }

                if (IsUnreserved(decoded))
                {
                    return "the unreserved character '" + decoded + "' is percent-encoded";
                }

                i += 2;
                continue;
            }

            if (!IsPathCharacter(c))
            {
                return c == '\\'
                    ? "the name contains a backslash"
                    : "the character '" + (c < ' ' || c > '~' ? "U+" + ((int)c).ToString("X4") : c.ToString()) + "' must be percent-encoded";
            }
        }

        return null;
    }

    private static bool IsUnreserved(char c) =>
        (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '.' || c == '_' || c == '~';

    // pchar without pct-encoded: unreserved / sub-delims / ":" / "@"
    private static bool IsPathCharacter(char c) =>
        IsUnreserved(c) || c == '!' || c == '$' || c == '&' || c == '\'' || c == '(' || c == ')' || c == '*' || c == '+' || c == ','
        || c == ';' || c == '=' || c == ':' || c == '@';

    private static int HexValue(char c)
    {
        if (c >= '0' && c <= '9') return c - '0';
        if (c >= 'a' && c <= 'f') return c - 'a' + 10;
        if (c >= 'A' && c <= 'F') return c - 'A' + 10;
        return -1;
    }
}
