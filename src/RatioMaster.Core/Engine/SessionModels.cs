namespace RatioMaster.Core.Engine;

public enum SessionState
{
    Idle,
    Starting,
    Running,
    Stopping,
    Stopped,

    Faulted,
}

public enum StopKind
{
    Never,
    AfterSeconds,
    SeedersBelow,
    LeechersBelow,
    UploadedAboveMiB,
    DownloadedAboveMiB,
    LeechersPerSeederBelow,

    /// <summary>The ratio of the torrent over all its runs reached the value.</summary>
    RatioAbove,
}

public readonly record struct StopCondition(StopKind Kind, double Value)
{
    public static StopCondition Never { get; } = new(StopKind.Never, 0);

    public bool IsMet(SessionSnapshot s) => Kind switch
    {
        StopKind.AfterSeconds => Value > 0 && s.Elapsed.TotalSeconds >= Value,
        StopKind.SeedersBelow => s.Seeders is { } seeders && seeders < Value,
        StopKind.LeechersBelow => s.Leechers is { } leechers && leechers < Value,
        StopKind.UploadedAboveMiB => s.Uploaded > Value * 1024 * 1024,
        StopKind.DownloadedAboveMiB => s.Downloaded > Value * 1024 * 1024,
        StopKind.LeechersPerSeederBelow =>
            s.Seeders is > 0 && s.Leechers is { } l && (double)l / s.Seeders.Value < Value,
        StopKind.RatioAbove => Value > 0 && s.AllTimeRatio is { } ratio && ratio >= Value,
        _ => false,
    };
}

public sealed record SessionSettings
{
    /// <summary>Reported listening port; 0 picks a random one.</summary>
    public int Port { get; init; }

    /// <summary>Peers requested from the tracker; 0 uses the client's default.</summary>
    public int NumWant { get; init; }

    /// <summary>How often a new key is drawn, for clients that do it (uTorrent); null keeps the same key.</summary>
    public TimeSpan? KeyRefresh { get; init; }

    /// <summary>Bytes per second.</summary>
    public long UploadRate { get; init; } = 60 * 1024;

    /// <summary>Bytes per second.</summary>
    public long DownloadRate { get; init; } = 25 * 1024;

    public double InitialPercentComplete { get; init; }

    public int Interval { get; init; } = 1800;

    /// <summary>Per-second noise added to the upload rate.</summary>
    public RateJitter? UploadJitter { get; init; }

    public RateJitter? DownloadJitter { get; init; }

    /// <summary>When set, the upload rate is redrawn in this range (KiB/s) at every announce.</summary>
    public RateJitter? RandomizeUploadOnAnnounce { get; init; }

    public RateJitter? RandomizeDownloadOnAnnounce { get; init; }

    public bool RequestScrape { get; init; } = true;

    public bool PauseUploadWithoutLeechers { get; init; } = true;

    public bool IgnoreTrackerFailure { get; init; }

    /// <summary>Answer BitTorrent handshakes on the announced port while the session runs.</summary>
    public bool ListenForPeers { get; init; }

    public StopCondition StopCondition { get; init; } = StopCondition.Never;

    /// <summary>What earlier runs of this torrent sent, for the totals and the ratio over all runs.</summary>
    public long PriorUploaded { get; init; }

    /// <summary>What earlier runs of this torrent received.</summary>
    public long PriorDownloaded { get; init; }

    /// <summary>Value of the {localip} placeholder.</summary>
    public string LocalIp { get; init; } = "127.0.0.1";
}

public sealed record SessionSnapshot
{
    public SessionState State { get; init; }

    public long Uploaded { get; init; }

    public long Downloaded { get; init; }

    public long Left { get; init; }

    public long TotalSize { get; init; }

    public long UploadRate { get; init; }

    public long DownloadRate { get; init; }

    /// <summary>Upload speed of the last second, random variation included (bytes per second).</summary>
    public long ActualUploadRate { get; init; }

    /// <summary>Download speed of the last second, random variation included (bytes per second).</summary>
    public long ActualDownloadRate { get; init; }

    public int? Seeders { get; init; }

    public int? Leechers { get; init; }

    public int Interval { get; init; }

    public TimeSpan Elapsed { get; init; }

    public TimeSpan UntilNextAnnounce { get; init; }

    /// <summary>Zero when "Announce now" is allowed, otherwise the time left before it is.</summary>
    public TimeSpan UntilManualAnnounce { get; init; }

    public int Port { get; init; }

    public string? LastError { get; init; }

    /// <summary>True when the session ended because its stop condition was met.</summary>
    public bool StopConditionMet { get; init; }

    public long PriorUploaded { get; init; }

    public long PriorDownloaded { get; init; }

    public long AllTimeUploaded => PriorUploaded + Uploaded;

    public long AllTimeDownloaded => PriorDownloaded + Downloaded;

    /// <summary>The ratio over all runs: uploaded divided by what was downloaded, or by the size when it was already complete.</summary>
    public double? AllTimeRatio => RatioOf(AllTimeUploaded, AllTimeDownloaded, TotalSize);

    public double PercentComplete => TotalSize == 0 ? 100 : Math.Round((TotalSize - Left) * 100.0 / TotalSize, 2);

    /// <summary>
    /// The progress to start the next run from, rounded down to 0.01 % so a torrent never resumes as complete
    /// before it is; null when this run downloaded nothing.
    /// </summary>
    public double? ResumePercent => Downloaded > 0 && TotalSize > 0
        ? Math.Floor((TotalSize - Left) * 10000.0 / TotalSize) / 100
        : null;

    /// <summary>Uploaded divided by what was downloaded, or by the size of the torrent when it was already complete.</summary>
    public double? Ratio => RatioOf(Uploaded, Downloaded, TotalSize);

    private static double? RatioOf(long uploaded, long downloaded, long size)
    {
        var basis = downloaded / 1024 >= 100 ? downloaded : size;
        return basis / 1024 < 100 ? null : Math.Round((double)uploaded / basis, 2);
    }
}
