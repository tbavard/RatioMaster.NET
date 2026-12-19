using System.Diagnostics;
using Microsoft.Extensions.Logging;
using RatioMaster.Core.Updates;
using RatioMaster.Services;

namespace RatioMaster.ViewModels;

public sealed partial class UpdateViewModel(UpdateService service, ISettingsService settings, ILogger<UpdateViewModel> logger) : ObservableObject
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(5);

    private ReleaseInfo? _release;

    /// <summary>Raised when the check made at start finds a version to offer.</summary>
    public event Action<ReleaseInfo>? UpdateAvailable;
    private CancellationTokenSource? _download;

    public string CurrentVersionText => "Version " + service.CurrentVersion;

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Message { get; set; } = string.Empty;

    [ObservableProperty]
    public partial InfoBarSeverity Severity { get; set; } = InfoBarSeverity.Informational;

    /// <summary>True while the update is downloading or installing: nothing else can be done.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    [ObservableProperty]
    public partial bool CanInstall { get; set; }

    [ObservableProperty]
    public partial bool ShowActions { get; set; }

    [ObservableProperty]
    public partial bool IsChecking { get; set; }

    /// <summary>True while the archive downloads: it can still be cancelled.</summary>
    [ObservableProperty]
    public partial bool CanCancel { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    public bool CanDismiss => !IsBusy;

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanDismiss));

    /// <summary>Silent check shortly after the start; only an available version is shown.</summary>
    public async Task CheckOnStartupAsync()
    {
        if (!settings.Current.CheckForUpdates)
        {
            return;
        }

        await Task.Delay(StartupDelay);
        var outcome = await service.CheckAsync(userInitiated: false);
        if (outcome.Status == UpdateStatus.Available)
        {
            Offer(outcome.Release!);
            UpdateAvailable?.Invoke(outcome.Release!);
        }
    }

    [RelayCommand]
    private async Task CheckNowAsync()
    {
        if (IsBusy || IsChecking)
        {
            return;
        }

        IsChecking = true;
        StatusText = "Checking...";
        try
        {
            var outcome = await service.CheckAsync(userInitiated: true);
            StatusText = outcome.Message;
            if (outcome.Status == UpdateStatus.Available)
            {
                Offer(outcome.Release!);
            }
        }
        finally
        {
            IsChecking = false;
        }
    }

    [RelayCommand]
    private async Task InstallAsync()
    {
        if (_release is not { } release || IsBusy)
        {
            return;
        }

        IsBusy = true;
        ShowActions = false;
        Severity = InfoBarSeverity.Informational;
        Title = $"Downloading RatioMaster {release.Version}";
        Message = "RatioMaster restarts when the download is finished.";
        ProgressValue = 0;
        using var download = _download = new CancellationTokenSource();
        CanCancel = true;

        try
        {
            var progress = new Progress<double>(value =>
            {
                ProgressValue = value * 100;
                Message = $"{value:P0} downloaded";
            });
            var staged = await service.PrepareAsync(release, progress, download.Token);
            CanCancel = false;

            Title = "Installing the update";
            Message = "RatioMaster is closing and will start again in a moment.";
            service.LaunchInstaller(staged);
            App.MainWindow.CloseForUpdate();
        }
        catch (OperationCanceledException) when (download.IsCancellationRequested)
        {
            logger.LogInformation("The update download was cancelled");
            IsBusy = false;
            Offer(release);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogError("The update failed: {Message}", ex.Message);
            Severity = InfoBarSeverity.Error;
            Title = "The update failed";
            Message = ex.Message;
            IsBusy = false;
            ShowActions = true;
        }
        finally
        {
            CanCancel = false;
            _download = null;
        }
    }

    [RelayCommand]
    private void CancelDownload() => _download?.Cancel();

    [RelayCommand]
    private void Skip()
    {
        if (_release is { } release)
        {
            service.Skip(release);
        }

        IsOpen = false;
    }

    [RelayCommand]
    private void ShowNotes()
    {
        if (_release is not { } release)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(release.PageUrl.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            logger.LogWarning("Could not open the release page: {Message}", ex.Message);
        }
    }

    private void Offer(ReleaseInfo release)
    {
        if (IsBusy)
        {
            return;
        }

        _release = release;
        var reason = service.WhyCannotInstall;
        CanInstall = reason is null;
        Severity = InfoBarSeverity.Informational;
        Title = $"RatioMaster {release.Version} is available";
        Message = reason is null
            ? $"You are using {service.CurrentVersion}. Installing closes RatioMaster (running torrents are stopped properly) and starts it again."
            : $"You are using {service.CurrentVersion}. {reason} Download the new version from its release page.";
        ProgressValue = 0;
        IsBusy = false;
        ShowActions = true;
        IsOpen = true;
    }
}
