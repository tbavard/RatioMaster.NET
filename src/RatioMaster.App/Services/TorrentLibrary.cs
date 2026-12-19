using System.Text.Json;
using Microsoft.Extensions.Logging;
using RatioMaster.Core.Torrents;

namespace RatioMaster.Services;

public sealed class TorrentEntry
{
    public string InfoHash { get; set; } = string.Empty;

    public string ClientName { get; set; } = string.Empty;

    public int UploadRateKiB { get; set; }

    public int DownloadRateKiB { get; set; }

    public double InitialPercent { get; set; } = 100;

    public int StopKindIndex { get; set; }

    public double StopValue { get; set; }

    public string CustomPeerId { get; set; } = string.Empty;

    public string CustomKey { get; set; } = string.Empty;

    public int CustomPort { get; set; }

    public int CustomNumWant { get; set; }

    /// <summary>What all the runs of this torrent sent, in bytes.</summary>
    public long TotalUploaded { get; set; }

    /// <summary>What all the runs of this torrent received, in bytes.</summary>
    public long TotalDownloaded { get; set; }

    /// <summary>The torrent was running when RatioMaster closed (or Windows ended the session).</summary>
    public bool WasRunning { get; set; }

    /// <summary>Converts a value coming from a NumberBox (NaN when the box is empty) to a bounded integer.</summary>
    public static int ToInt(double value, int max = int.MaxValue) =>
        double.IsNaN(value) || double.IsInfinity(value) ? 0 : (int)Math.Clamp(Math.Round(value), 0, max);

    /// <summary>A copy that is always safe to serialize and to feed to a session.</summary>
    public TorrentEntry Normalized() => new()
    {
        InfoHash = InfoHash ?? string.Empty,
        ClientName = ClientName ?? string.Empty,
        UploadRateKiB = Math.Max(0, UploadRateKiB),
        DownloadRateKiB = Math.Max(0, DownloadRateKiB),
        InitialPercent = Clean(InitialPercent, 100),
        StopKindIndex = Math.Clamp(StopKindIndex, 0, MaxStopKindIndex),
        StopValue = Clean(StopValue, 1_000_000_000),
        CustomPeerId = CustomPeerId ?? string.Empty,
        CustomKey = CustomKey ?? string.Empty,
        CustomPort = Math.Clamp(CustomPort, 0, 65535),
        CustomNumWant = Math.Clamp(CustomNumWant, 0, 1000),
        TotalUploaded = Math.Max(0, TotalUploaded),
        TotalDownloaded = Math.Max(0, TotalDownloaded),
        WasRunning = WasRunning,
    };

    public const int MaxStopKindIndex = (int)Core.Engine.StopKind.RatioAbove;

    private static double Clean(double value, double max) =>
        double.IsNaN(value) || double.IsInfinity(value) ? 0 : Math.Clamp(value, 0, max);
}

public sealed record LoadedTorrent(TorrentMetadata Torrent, TorrentEntry Entry);

/// <summary>Keeps a private copy of every added .torrent file plus an index of per-torrent options.</summary>
public sealed class TorrentLibrary
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _root;
    private readonly ILogger<TorrentLibrary> _logger;

    public TorrentLibrary(ILogger<TorrentLibrary> logger, string? root = null)
    {
        _logger = logger;
        _root = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RatioMaster");
    }

    private string IndexPath => Path.Combine(_root, "torrents.json");

    private string FilesDirectory => Path.Combine(_root, "torrents");

    public IReadOnlyList<LoadedTorrent> LoadAll()
    {
        var loaded = new List<LoadedTorrent>();
        List<TorrentEntry> entries;
        try
        {
            entries = File.Exists(IndexPath)
                ? JsonSerializer.Deserialize<List<TorrentEntry>>(File.ReadAllText(IndexPath), JsonOptions) ?? []
                : [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            var kept = ex is JsonException ? CorruptFile.MoveAside(IndexPath) : null;
            _logger.LogWarning(
                "Could not read the torrent list: {Message}{Kept}",
                ex.Message,
                kept is null ? string.Empty : $" The unreadable file was kept as {Path.GetFileName(kept)}.");
            return loaded;
        }

        foreach (var entry in entries)
        {
            try
            {
                loaded.Add(new LoadedTorrent(TorrentMetadata.Load(StoredPath(entry.InfoHash)), entry));
            }
            catch (Exception ex) when (ex is TorrentFormatException or IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("Skipped torrent {Hash}: {Message}", entry.InfoHash, ex.Message);
            }
        }

        return loaded;
    }

    /// <summary>Parses a .torrent file and stores a private copy of it.</summary>
    public TorrentMetadata Import(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("The file path is empty.", nameof(path));
        }

        var bytes = File.ReadAllBytes(path);
        var torrent = TorrentMetadata.Parse(bytes);
        Directory.CreateDirectory(FilesDirectory);
        File.WriteAllBytes(StoredPath(torrent.InfoHashHex), bytes);
        return torrent;
    }

    public void Delete(string infoHash)
    {
        try
        {
            File.Delete(StoredPath(infoHash));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Could not delete the stored copy of {Hash}: {Message}", infoHash, ex.Message);
        }
    }

    public void Save(IEnumerable<TorrentEntry> entries)
    {
        try
        {
            Directory.CreateDirectory(_root);
            var temp = IndexPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(entries.Select(entry => entry.Normalized()).ToList(), JsonOptions));
            File.Move(temp, IndexPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _logger.LogWarning("Could not save the torrent list: {Message}", ex.Message);
        }
    }

    private string StoredPath(string infoHash) => Path.Combine(FilesDirectory, infoHash + ".torrent");
}
