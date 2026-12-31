namespace DRIT.Xps;

internal static class XpsCompatibility
{
    internal static float Clamp(float value, float minimum, float maximum)
    {
        return value < minimum ? minimum : value > maximum ? maximum : value;
    }

    internal static int Hash(params object?[] values)
    {
        unchecked
        {
            int hash = 17;
            foreach (object? value in values)
            {
                hash = hash * 31 + (value == null ? 0 : value.GetHashCode());
            }
            return hash;
        }
    }
}
