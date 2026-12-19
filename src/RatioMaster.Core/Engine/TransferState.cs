namespace RatioMaster.Core.Engine;

/// <summary>A random per-second bonus, in KiB/s, added to a transfer rate.</summary>
public readonly record struct RateJitter(int MinKiBPerSecond, int MaxKiBPerSecond)
{
    internal long NextBytes(Random random)
    {
        var low = Math.Min(MinKiBPerSecond, MaxKiBPerSecond);
        var high = Math.Max(MinKiBPerSecond, MaxKiBPerSecond);
        return (long)random.Next(low, high + 1) * 1024;
    }
}

/// <summary>
/// Counts what a client sends and receives. Like a real client, it only reports whole verified pieces as done:
/// "left" is the size minus those pieces, and nothing can be uploaded before the first piece is complete.
/// </summary>
public sealed class TransferState
{
    private readonly Random _random;
    private readonly long _pieceLength;

    /// <summary>Bytes on disk, the piece being downloaded included.</summary>
    private long _received;

    public TransferState(long totalSize, double initialPercentComplete, long uploadRate, long downloadRate, Random random, long pieceLength = 0)
    {
        _random = random;
        _pieceLength = Math.Max(0, pieceLength);
        TotalSize = Math.Max(0, totalSize);
        var percent = Math.Clamp(initialPercentComplete, 0, 100);
        _received = percent >= 100 ? TotalSize : Verified((long)(TotalSize * percent / 100));
        UploadRate = Math.Max(0, uploadRate);
        DownloadRate = Math.Max(0, downloadRate);
    }

    public long TotalSize { get; }

    public long Uploaded { get; private set; }

    /// <summary>What was downloaded since the session started, like a real client reports it; the part already on disk is not counted.</summary>
    public long Downloaded { get; private set; }

    /// <summary>The size minus the verified pieces, as a real client reports it to the tracker.</summary>
    public long Left => TotalSize - Verified(_received);

    /// <summary>Bytes per second.</summary>
    public long UploadRate { get; set; }

    /// <summary>Bytes per second.</summary>
    public long DownloadRate { get; set; }

    /// <summary>Bytes per second actually added during the last tick, random variation included.</summary>
    public long CurrentUploadRate { get; private set; }

    /// <summary>Bytes per second actually added during the last tick, random variation included.</summary>
    public long CurrentDownloadRate { get; private set; }

    public RateJitter? UploadJitter { get; set; }

    public RateJitter? DownloadJitter { get; set; }

    public bool UploadSuspended { get; set; }

    public bool IsSeeding => _received >= TotalSize;

    /// <summary>A client shares only the pieces it has.</summary>
    public bool HasPieces => Verified(_received) > 0;

    public bool Advance(TimeSpan elapsed)
    {
        var seconds = elapsed.TotalSeconds;
        if (seconds <= 0)
        {
            return false;
        }

        var uploadedNow = UploadSuspended || !HasPieces ? 0 : Scale(UploadRate + (UploadJitter?.NextBytes(_random) ?? 0), seconds);
        Uploaded += uploadedNow;
        CurrentUploadRate = (long)(uploadedNow / seconds);

        if (IsSeeding)
        {
            CurrentDownloadRate = 0;
            return false;
        }

        var downloadedNow = DownloadRate > 0
            ? Math.Min(TotalSize - _received, Scale(DownloadRate + (DownloadJitter?.NextBytes(_random) ?? 0), seconds))
            : 0;
        Downloaded += downloadedNow;
        _received += downloadedNow;
        CurrentDownloadRate = (long)(downloadedNow / seconds);

        if (!IsSeeding)
        {
            return false;
        }

        DownloadRate = 0;
        return true;
    }

    /// <summary>The whole pieces within <paramref name="bytes"/>; the last, shorter piece counts once all of it is there.</summary>
    private long Verified(long bytes)
    {
        if (bytes >= TotalSize)
        {
            return TotalSize;
        }

        return _pieceLength > 0 ? bytes / _pieceLength * _pieceLength : bytes;
    }

    private static long Scale(long bytesPerSecond, double seconds) =>
        bytesPerSecond <= 0 ? 0 : (long)(bytesPerSecond * seconds);
}
