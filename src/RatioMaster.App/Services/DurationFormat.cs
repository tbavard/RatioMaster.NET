namespace RatioMaster.Services;

public static class DurationFormat
{
    public static string Format(TimeSpan duration)
    {
        var total = (long)Math.Max(0, duration.TotalSeconds);
        return total >= 3600
            ? $"{total / 3600}:{total % 3600 / 60:00}:{total % 60:00}"
            : $"{total / 60:00}:{total % 60:00}";
    }
}
