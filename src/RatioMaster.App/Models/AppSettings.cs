using System.Text.Json.Serialization;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Tracker;

namespace RatioMaster.Models;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

public sealed class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>Where the window was, in screen pixels, when it was last not maximized; null until it has been closed once.</summary>
    public WindowPlacement? Window { get; set; }

    public bool MinimizeToTray { get; set; }

    public bool CloseToTray { get; set; }

    public string ClientName { get; set; } = ClientCatalog.DefaultClientName;

    /// <summary>The listening port of each emulated client, drawn once and kept, as a real client keeps its port.</summary>
    public Dictionary<string, int> ClientPorts { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A modest default: a home connection seldom uploads more to one swarm, and a high flat rate stands out.</summary>
    public int UploadRateKiB { get; set; } = 200;

    public int DownloadRateKiB { get; set; } = 25;

    public int IntervalSeconds { get; set; } = 1800;

    public bool UploadJitterEnabled { get; set; } = true;

    public int UploadJitterMinKiB { get; set; } = 100;

    public int UploadJitterMaxKiB { get; set; } = 1000;

    public bool DownloadJitterEnabled { get; set; } = true;

    public int DownloadJitterMinKiB { get; set; } = 1;

    public int DownloadJitterMaxKiB { get; set; } = 10;

    public bool AnnounceUploadRandomEnabled { get; set; }

    public int AnnounceUploadMinKiB { get; set; } = 100;

    public int AnnounceUploadMaxKiB { get; set; } = 1000;

    public bool AnnounceDownloadRandomEnabled { get; set; }

    public int AnnounceDownloadMinKiB { get; set; } = 10;

    public int AnnounceDownloadMaxKiB { get; set; } = 100;

    public bool RequestScrape { get; set; } = true;

    public bool PauseUploadWithoutLeechers { get; set; } = true;

    public bool IgnoreTrackerFailure { get; set; }

    public bool AcceptInvalidCertificates { get; set; }

    public bool ListenForPeers { get; set; }

    public bool CheckForUpdates { get; set; } = true;

    /// <summary>The torrents running when RatioMaster closed start again at the next launch.</summary>
    public bool ResumeTorrentsOnStart { get; set; } = true;

    /// <summary>RatioMaster starts when the user signs in to Windows, in the notification area when it is enabled.</summary>
    public bool StartWithWindows { get; set; }

    /// <summary>Windows notifications when a torrent is refused or reaches its stop condition, and when an update is available.</summary>
    public bool ShowNotifications { get; set; } = true;

    public bool IncludePreReleases { get; set; }

    public string SkippedUpdateVersion { get; set; } = string.Empty;

    public ProxyType ProxyType { get; set; } = ProxyType.None;

    public string ProxyHost { get; set; } = string.Empty;

    public int ProxyPort { get; set; }

    public string ProxyUser { get; set; } = string.Empty;

    [JsonConverter(typeof(ProtectedStringConverter))]
    public string ProxyPassword { get; set; } = string.Empty;
}

public sealed class WindowPlacement
{
    public int X { get; set; }

    public int Y { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public bool Maximized { get; set; }
}
