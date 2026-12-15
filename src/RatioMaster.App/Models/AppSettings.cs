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

    public string ClientName { get; set; } = ClientCatalog.DefaultClientName;

    public int UploadRateKiB { get; set; } = 60;

    public int DownloadRateKiB { get; set; } = 25;

    public int IntervalSeconds { get; set; } = 1800;

    public bool UploadJitterEnabled { get; set; } = true;

    public int UploadJitterMinKiB { get; set; } = 1;

    public int UploadJitterMaxKiB { get; set; } = 10;

    public bool DownloadJitterEnabled { get; set; } = true;

    public int DownloadJitterMinKiB { get; set; } = 1;

    public int DownloadJitterMaxKiB { get; set; } = 10;

    public bool RequestScrape { get; set; } = true;

    public bool PauseUploadWithoutLeechers { get; set; } = true;

    public bool IgnoreTrackerFailure { get; set; }

    public bool AcceptInvalidCertificates { get; set; }

    public ProxyType ProxyType { get; set; } = ProxyType.None;

    public string ProxyHost { get; set; } = string.Empty;

    public int ProxyPort { get; set; }

    public string ProxyUser { get; set; } = string.Empty;

    public string ProxyPassword { get; set; } = string.Empty;
}
