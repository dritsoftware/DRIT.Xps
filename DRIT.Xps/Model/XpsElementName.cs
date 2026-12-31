using System.Globalization;

namespace DRIT.Xps.Model;

/// <summary>
/// The rule for element and link target names (<c>ST_Name</c> of the XPS schema), as isXPS applies it: stricter than WPF, which also
/// takes modifier letters and letter numbers.
/// </summary>
internal static class XpsElementName
{
    internal static bool IsValid(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        for (var i = 0; i < name!.Length; i++)
        {
            var c = name[i];
            if (c == '_')
            {
                continue;
            }

            switch (char.GetUnicodeCategory(c))
            {
                case UnicodeCategory.UppercaseLetter:
                case UnicodeCategory.LowercaseLetter:
                case UnicodeCategory.TitlecaseLetter:
                case UnicodeCategory.OtherLetter:
                    break;
                case UnicodeCategory.NonSpacingMark:
                case UnicodeCategory.SpacingCombiningMark:
                case UnicodeCategory.DecimalDigitNumber:
                    if (i == 0)
                    {
                        return false;
                    }

                    break;
                default:
                    return false;
            }
        }

        return true;
    }
}
