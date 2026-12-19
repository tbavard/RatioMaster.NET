using System.Globalization;

namespace RatioMaster.Core.Clients;

/// <summary>Picks a listening port the way a client does, from ranges such as "10000-45099,45111-65535".</summary>
public static class PortRanges
{
    private const int AnyMin = 1025;
    private const int AnyMax = 65534;

    public static int Pick(string? ranges, Random random)
    {
        var parsed = Parse(ranges);
        if (parsed.Count == 0)
        {
            return random.Next(AnyMin, AnyMax + 1);
        }

        var index = random.Next(parsed.Sum(range => range.Max - range.Min + 1));
        foreach (var (min, max) in parsed)
        {
            if (index <= max - min)
            {
                return min + index;
            }

            index -= max - min + 1;
        }

        return parsed[^1].Max;
    }

    public static bool Contains(string? ranges, int port)
    {
        var parsed = Parse(ranges);
        return parsed.Count == 0 ? port is >= AnyMin and <= AnyMax : parsed.Any(range => port >= range.Min && port <= range.Max);
    }

    private static List<(int Min, int Max)> Parse(string? ranges)
    {
        var parsed = new List<(int Min, int Max)>();
        foreach (var part in (ranges ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var bounds = part.Split('-', 2, StringSplitOptions.TrimEntries);
            if (int.TryParse(bounds[0], NumberStyles.None, CultureInfo.InvariantCulture, out var min)
                && int.TryParse(bounds.Length > 1 ? bounds[1] : bounds[0], NumberStyles.None, CultureInfo.InvariantCulture, out var max)
                && min is >= 1 and <= 65535 && max >= min && max <= 65535)
            {
                parsed.Add((min, max));
            }
        }

        return parsed;
    }
}
