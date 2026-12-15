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

    public double InitialPercent { get; set; }

    public int StopKindIndex { get; set; }

    public double StopValue { get; set; }

    public string CustomPeerId { get; set; } = string.Empty;

    public string CustomKey { get; set; } = string.Empty;

    public int CustomPort { get; set; }

    public int CustomNumWant { get; set; }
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
            _logger.LogWarning("Could not read the torrent list: {Message}", ex.Message);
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
            File.WriteAllText(temp, JsonSerializer.Serialize(entries, JsonOptions));
            File.Move(temp, IndexPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Could not save the torrent list: {Message}", ex.Message);
        }
    }

    private string StoredPath(string infoHash) => Path.Combine(FilesDirectory, infoHash + ".torrent");
}
