using System.Diagnostics;
using Microsoft.Extensions.Logging;
using RatioMaster.Core.Updates;

namespace RatioMaster.Services;

public enum UpdateStatus
{
    UpToDate,
    Available,

    /// <summary>A newer version exists but the user chose to skip it.</summary>
    Skipped,
    Failed,
}

public sealed record UpdateCheckOutcome(UpdateStatus Status, ReleaseInfo? Release, string Message);

public sealed record UpdateOptions(
    string Owner,
    string Repository,
    SemanticVersion CurrentVersion,
    string InstallDirectory,
    string StagingRoot,
    Uri? ApiBase = null,
    Func<Uri, bool>? IsAllowedDownload = null);

/// <summary>Looks for a newer release on GitHub, downloads it and starts the process that installs it.</summary>
public sealed class UpdateService
{
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(30);

    private readonly ISettingsService _settings;
    private readonly UpdateOptions _options;
    private readonly ILogger<UpdateService> _logger;
    private readonly UpdateChecker _checker;
    private readonly UpdateDownloader _downloader;

    public UpdateService(ISettingsService settings, HttpClient http, UpdateOptions options, ILogger<UpdateService> logger)
    {
        _settings = settings;
        _options = options;
        _logger = logger;
        _checker = new UpdateChecker(new GitHubReleaseClient(http, options.Owner, options.Repository, options.ApiBase));
        _downloader = new UpdateDownloader(http, options.IsAllowedDownload);
    }

    public SemanticVersion CurrentVersion => _options.CurrentVersion;

    /// <summary>Null when this copy can replace itself, otherwise the reason it cannot.</summary>
    public string? WhyCannotInstall => UpdateEnvironment.WhyCannotUpdate(_options.InstallDirectory);

    /// <param name="userInitiated">When false, a version the user chose to skip is not reported.</param>
    public async Task<UpdateCheckOutcome> CheckAsync(bool userInitiated, CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(CheckTimeout);

            var release = await _checker.CheckAsync(CurrentVersion, _settings.Current.IncludePreReleases, timeout.Token).ConfigureAwait(false);
            if (release is null)
            {
                _logger.LogInformation("RatioMaster {Version} is up to date", CurrentVersion);
                return new UpdateCheckOutcome(UpdateStatus.UpToDate, null, $"You have the latest version ({CurrentVersion}).");
            }

            _logger.LogInformation("Version {Version} is available (installed: {Current})", release.Version, CurrentVersion);
            if (!userInitiated && string.Equals(_settings.Current.SkippedUpdateVersion, release.Version.ToString(), StringComparison.Ordinal))
            {
                return new UpdateCheckOutcome(UpdateStatus.Skipped, release, $"Version {release.Version} was skipped.");
            }

            return new UpdateCheckOutcome(UpdateStatus.Available, release, $"Version {release.Version} is available.");
        }
        catch (UpdateException ex)
        {
            _logger.LogWarning("Update check failed: {Message}", ex.Message);
            return new UpdateCheckOutcome(UpdateStatus.Failed, null, ex.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Update check timed out");
            return new UpdateCheckOutcome(UpdateStatus.Failed, null, "The update check timed out.");
        }
    }

    public void Skip(ReleaseInfo release)
    {
        _settings.Current.SkippedUpdateVersion = release.Version.ToString();
        _settings.Save();
    }

    /// <summary>Downloads and checks the release and returns the folder holding the new application.</summary>
    public async Task<string> PrepareAsync(ReleaseInfo release, IProgress<double>? progress, CancellationToken cancellationToken = default)
    {
        TryDeleteStaging();
        var work = Path.Combine(_options.StagingRoot, release.Version.ToString());
        _logger.LogInformation("Downloading {Asset} ({Size} bytes)", release.Asset.Name, release.Asset.Size);
        return await _downloader.PrepareAsync(release, work, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Starts the new version in update mode. The caller must then close this application.</summary>
    public void LaunchInstaller(string stagedDirectory)
    {
        var info = UpdateApplier.CreateStartInfo(stagedDirectory, _options.InstallDirectory, Environment.ProcessId);
        _logger.LogInformation("Starting the installer from {Folder}", stagedDirectory);
        try
        {
            Process.Start(info);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new UpdateException("The installer could not be started: " + ex.Message, ex);
        }
    }

    private void TryDeleteStaging()
    {
        try
        {
            if (Directory.Exists(_options.StagingRoot))
            {
                Directory.Delete(_options.StagingRoot, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug("Could not clear {Folder}: {Message}", _options.StagingRoot, ex.Message);
        }
    }
}
