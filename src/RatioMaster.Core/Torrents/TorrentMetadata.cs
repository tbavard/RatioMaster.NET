using System.Security.Cryptography;
using RatioMaster.Core.Bencode;

namespace RatioMaster.Core.Torrents;

public sealed record TorrentFileEntry(string Path, long Length);

public sealed class TorrentMetadata
{
    private TorrentMetadata(
        string name,
        IReadOnlyList<Uri> trackers,
        byte[] infoHash,
        long totalLength,
        long pieceLength,
        int pieceCount,
        bool isPrivate,
        string? comment,
        string? createdBy,
        IReadOnlyList<TorrentFileEntry> files)
    {
        Name = name;
        Trackers = trackers;
        InfoHash = infoHash;
        TotalLength = totalLength;
        PieceLength = pieceLength;
        PieceCount = pieceCount;
        IsPrivate = isPrivate;
        Comment = comment;
        CreatedBy = createdBy;
        Files = files;
    }

    public string Name { get; }

    public IReadOnlyList<Uri> Trackers { get; }

    public Uri Announce => Trackers[0];

    /// <summary>SHA-1 of the bencoded info dictionary, exactly as it appears in the file.</summary>
    public byte[] InfoHash { get; }

    public string InfoHashHex => Convert.ToHexString(InfoHash);

    public long TotalLength { get; }

    public long PieceLength { get; }

    public int PieceCount { get; }

    public bool IsPrivate { get; }

    public string? Comment { get; }

    public string? CreatedBy { get; }

    public IReadOnlyList<TorrentFileEntry> Files { get; }

    public static TorrentMetadata Load(string path) => Parse(File.ReadAllBytes(path));

    public static TorrentMetadata Parse(ReadOnlyMemory<byte> data)
    {
        BDictionary root;
        try
        {
            root = BencodeParser.ParseDictionary(data);
        }
        catch (BencodeException ex)
        {
            throw new TorrentFormatException("The file is not a valid torrent: " + ex.Message, ex);
        }

        var info = root.Get<BDictionary>("info")
            ?? throw new TorrentFormatException("The torrent has no 'info' dictionary.");

        var trackers = ReadTrackers(root, out var listed);
        if (trackers.Count == 0)
        {
            throw new TorrentFormatException(listed
                ? "The torrent only lists trackers that are not supported. Only HTTP, HTTPS and UDP trackers can be used."
                : "The torrent does not declare any tracker.");
        }

        var pieces = info.Get<BString>("pieces")
            ?? throw new TorrentFormatException("The torrent has no piece hashes (BitTorrent v2-only torrents are not supported).");
        if (pieces.Length % 20 != 0)
        {
            throw new TorrentFormatException("The piece hashes are damaged.");
        }

        var name = info.GetString("name.utf-8") ?? info.GetString("name") ?? string.Empty;
        var files = ReadFiles(info, name);
        long total;
        try
        {
            total = files.Aggregate(0L, (sum, file) => checked(sum + file.Length));
        }
        catch (OverflowException ex)
        {
            throw new TorrentFormatException("The torrent describes an impossible total size.", ex);
        }

        return new TorrentMetadata(
            name,
            trackers,
            SHA1.HashData(info.Raw.Span),
            total,
            info.GetInteger("piece length") ?? 0,
            pieces.Length / 20,
            info.GetInteger("private") == 1,
            root.GetString("comment"),
            root.GetString("created by"),
            files);
    }

    private static List<Uri> ReadTrackers(BDictionary root, out bool listed)
    {
        var candidates = new List<string>();
        if (root.GetString("announce") is { Length: > 0 } announce)
        {
            candidates.Add(announce);
        }

        if (root.Get<BList>("announce-list") is { } tiers)
        {
            foreach (var tier in tiers.OfType<BList>())
            {
                candidates.AddRange(tier.OfType<BString>().Select(url => url.Text));
            }
        }

        listed = candidates.Count > 0;
        var trackers = new List<Uri>();
        foreach (var candidate in candidates)
        {
            if (Uri.TryCreate(candidate.Trim(), UriKind.Absolute, out var uri)
                && uri.Scheme is "http" or "https" or "udp"
                && !trackers.Contains(uri))
            {
                trackers.Add(uri);
            }
        }

        return trackers;
    }

    private static List<TorrentFileEntry> ReadFiles(BDictionary info, string name)
    {
        if (info.GetInteger("length") is { } length)
        {
            return length >= 0
                ? [new TorrentFileEntry(name, length)]
                : throw new TorrentFormatException("The torrent has a negative length.");
        }

        var list = info.Get<BList>("files")
            ?? throw new TorrentFormatException("The torrent describes neither a single file nor a file list.");

        var files = new List<TorrentFileEntry>();
        foreach (var entry in list.OfType<BDictionary>())
        {
            var fileLength = entry.GetInteger("length")
                ?? throw new TorrentFormatException("A file entry has no length.");
            if (fileLength < 0)
            {
                throw new TorrentFormatException("A file entry has a negative length.");
            }
            var parts = (entry.Get<BList>("path.utf-8") ?? entry.Get<BList>("path"))?.OfType<BString>().Select(part => part.Text)
                ?? throw new TorrentFormatException("A file entry has no path.");
            files.Add(new TorrentFileEntry(string.Join('/', parts), fileLength));
        }

        return files;
    }
}

public sealed class TorrentFormatException : FormatException
{
    public TorrentFormatException(string message)
        : base(message)
    {
    }

    public TorrentFormatException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
