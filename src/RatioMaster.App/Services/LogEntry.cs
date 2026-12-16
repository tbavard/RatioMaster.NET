using Microsoft.Extensions.Logging;

namespace RatioMaster.Services;

public sealed record LogEntry(DateTime Time, LogLevel Level, string Category, string Message)
{
    public const string ApplicationLabel = "Application";
    public const string TorrentCategoryPrefix = "Torrent/";
    public const int PaletteSize = 8;

    /// <summary>Position of the torrent's color in the palette; unused for application messages.</summary>
    public int ColorIndex { get; init; }

    /// <summary>The torrent a line belongs to, or an empty string for messages of the application itself.</summary>
    public string Source => Category.StartsWith(TorrentCategoryPrefix, StringComparison.Ordinal)
        ? Category[TorrentCategoryPrefix.Length..]
        : string.Empty;

    public string SourceLabel => Source.Length == 0 ? ApplicationLabel : Source;

    public bool IsApplication => Source.Length == 0;

    public bool IsTorrent => Source.Length > 0;

    public bool IsWarning => Level == LogLevel.Warning;

    public bool IsError => Level is LogLevel.Error or LogLevel.Critical;

    public bool IsProblem => IsWarning || IsError;

    public string TimeText => Time.ToString("HH:mm:ss");

    public string LevelText => Level switch
    {
        LogLevel.Warning => "WARN",
        LogLevel.Error or LogLevel.Critical => "ERROR",
        LogLevel.Debug or LogLevel.Trace => "DEBUG",
        _ => "INFO",
    };

    /// <summary>The line as copied to the clipboard.</summary>
    public override string ToString() => $"{Time:yyyy-MM-dd HH:mm:ss} {LevelText,-5} [{SourceLabel}] {Message}";
}

public static class LogFilter
{
    public const string AllSources = "All sources";

    /// <param name="source">"All sources", "Application", or the name of a torrent.</param>
    public static bool Matches(LogEntry entry, string? source, bool onlyProblems, string? search)
    {
        if (onlyProblems && !entry.IsProblem)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(source) && source != AllSources && entry.SourceLabel != source)
        {
            return false;
        }

        return string.IsNullOrWhiteSpace(search)
            || entry.Message.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)
            || entry.SourceLabel.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Gives every torrent its own color, in order of first appearance.</summary>
public sealed class LogSourceColors
{
    private readonly object _gate = new();
    private readonly Dictionary<string, int> _indexes = new(StringComparer.Ordinal);

    public int IndexFor(string source)
    {
        if (source.Length == 0)
        {
            return 0;
        }

        lock (_gate)
        {
            if (!_indexes.TryGetValue(source, out var index))
            {
                index = _indexes.Count % LogEntry.PaletteSize;
                _indexes[source] = index;
            }

            return index;
        }
    }
}
