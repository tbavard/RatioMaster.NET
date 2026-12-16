namespace RatioMaster.Core.Engine;

/// <summary>A random per-second bonus, in KiB/s, added to a transfer rate.</summary>
public readonly record struct RateJitter(int MinKiBPerSecond, int MaxKiBPerSecond)
{
    internal long NextBytes(Random random)
    {
        var low = Math.Min(MinKiBPerSecond, MaxKiBPerSecond);
        var high = Math.Max(MinKiBPerSecond, MaxKiBPerSecond);
        return (long)random.Next(low, high) * 1024;
    }
}

public sealed class TransferState
{
    private readonly Random _random;

    public TransferState(long totalSize, double initialPercentComplete, long uploadRate, long downloadRate, Random random)
    {
        _random = random;
        TotalSize = Math.Max(0, totalSize);
        var percent = Math.Clamp(initialPercentComplete, 0, 100);
        Left = TotalSize - (long)(TotalSize * percent / 100);
        UploadRate = Math.Max(0, uploadRate);
        DownloadRate = Math.Max(0, downloadRate);
    }

    public long TotalSize { get; }

    public long Uploaded { get; private set; }

    /// <summary>What was downloaded since the session started, like a real client reports it; the part already on disk is not counted.</summary>
    public long Downloaded { get; private set; }

    public long Left { get; private set; }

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

    public bool IsSeeding => Left <= 0;

    public bool Advance(TimeSpan elapsed)
    {
        var seconds = elapsed.TotalSeconds;
        if (seconds <= 0)
        {
            return false;
        }

        var uploadedNow = UploadSuspended ? 0 : Scale(UploadRate + (UploadJitter?.NextBytes(_random) ?? 0), seconds);
        Uploaded += uploadedNow;
        CurrentUploadRate = (long)(uploadedNow / seconds);

        if (IsSeeding)
        {
            CurrentDownloadRate = 0;
            return false;
        }

        var downloadedNow = DownloadRate > 0
            ? Math.Min(Left, Scale(DownloadRate + (DownloadJitter?.NextBytes(_random) ?? 0), seconds))
            : 0;
        Downloaded += downloadedNow;
        Left -= downloadedNow;
        CurrentDownloadRate = (long)(downloadedNow / seconds);

        if (Left > 0)
        {
            return false;
        }

        DownloadRate = 0;
        return true;
    }

    private static long Scale(long bytesPerSecond, double seconds) =>
        bytesPerSecond <= 0 ? 0 : (long)(bytesPerSecond * seconds);
}
