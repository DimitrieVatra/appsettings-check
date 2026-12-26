using System.Globalization;

namespace AppSettingsCheck;

/// <summary>
/// Orders keys part by part, as .NET does: numbers first and by their size, so that 2 comes before 10,
/// then names without regard to case. The last step is only here to make the order the same every time.
/// </summary>
internal sealed class KeyOrder : IComparer<string?>
{
    public static KeyOrder Instance { get; } = new();

    public int Compare(string? x, string? y)
    {
        int order = CompareParts(x, y);
        return order != 0 ? order : string.CompareOrdinal(x, y);
    }

    private static int CompareParts(ReadOnlySpan<char> xRest, ReadOnlySpan<char> yRest)
    {
        while (true)
        {
            int xEnd = xRest.IndexOf(':');
            int yEnd = yRest.IndexOf(':');
            int order = ComparePart(xEnd < 0 ? xRest : xRest[..xEnd], yEnd < 0 ? yRest : yRest[..yEnd]);
            if (order != 0)
            {
                return order;
            }

            if (xEnd < 0 || yEnd < 0)
            {
                // A key comes before the keys below it.
                return (xEnd >= 0).CompareTo(yEnd >= 0);
            }

            xRest = xRest[(xEnd + 1)..];
            yRest = yRest[(yEnd + 1)..];
        }
    }

    private static int ComparePart(ReadOnlySpan<char> x, ReadOnlySpan<char> y)
    {
        bool xIsNumber = int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out int xNumber);
        bool yIsNumber = int.TryParse(y, NumberStyles.Integer, CultureInfo.InvariantCulture, out int yNumber);

        return (xIsNumber, yIsNumber) switch
        {
            (true, true) => xNumber.CompareTo(yNumber),
            (true, false) => -1,
            (false, true) => 1,
            _ => x.CompareTo(y, StringComparison.OrdinalIgnoreCase),
        };
    }
}
