using System.Collections.ObjectModel;
using System.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Engine;
using RatioMaster.Core.Torrents;
using RatioMaster.Services;

namespace RatioMaster.ViewModels;

/// <summary>The views of the list offered in the navigation pane.</summary>
public enum TorrentFilter
{
    All,
    Active,
    Errors,
    Stopped,
}

public sealed partial class TorrentsViewModel : ObservableObject
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ProgressSaveInterval = TimeSpan.FromMinutes(1);

    private readonly IDialogService _dialogs;
    private readonly ISettingsService _settings;
    private readonly TorrentLibrary _library;
    private readonly ISessionFactory _factory;
    private readonly IClientMemoryReader _memoryReader;
    private readonly ClientCatalog _catalog;
    private readonly ILogger<TorrentsViewModel> _logger;
    private CancellationTokenSource? _saveDelayToken;
    private readonly DispatcherQueueTimer? _refresh;
    private DateTime _lastProgressSave = DateTime.UtcNow;

    public TorrentsViewModel(
        IDialogService dialogs,
        ISettingsService settings,
        TorrentLibrary library,
        ISessionFactory factory,
        IClientMemoryReader memoryReader,
        ClientCatalog catalog,
        ILogger<TorrentsViewModel> logger)
    {
        _dialogs = dialogs;
        _settings = settings;
        _library = library;
        _factory = factory;
        _memoryReader = memoryReader;
        _catalog = catalog;
        _logger = logger;

        foreach (var loaded in library.LoadAll())
        {
            Torrents.Add(CreateItem(loaded.Torrent, loaded.Entry));
        }

        RefreshView();

        // Counts, totals and the filtered list follow the sessions once a second rather than on every snapshot.
        _refresh = DispatcherQueue.GetForCurrentThread()?.CreateTimer();
        if (_refresh is not null)
        {
            _refresh.Interval = TimeSpan.FromSeconds(1);
            _refresh.Tick += (_, _) =>
            {
                RefreshView();
                SaveProgressIfDue();
            };
            _refresh.Start();
        }

        Torrents.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasTorrents));
            RefreshView();
            RemoveAllTorrentsCommand.NotifyCanExecuteChanged();
            StartAllTorrentsCommand.NotifyCanExecuteChanged();
            StopAllTorrentsCommand.NotifyCanExecuteChanged();
            OrderTorrentCommand.NotifyCanExecuteChanged();
            ScheduleSave();
        };
    }

    public ObservableCollection<TorrentItemViewModel> Torrents { get; } = [];

    /// <summary>The torrents of the current filter and search, in the order of <see cref="Torrents"/>.</summary>
    public ObservableCollection<TorrentItemViewModel> VisibleTorrents { get; } = [];

    public bool HasVisibleTorrents => VisibleTorrents.Count > 0;

    public string EmptyViewText => string.IsNullOrWhiteSpace(SearchText) ? "No torrents in this view." : "No torrents match this search.";

    public int ActiveCount => Torrents.Count(item => item.Status == TorrentStatus.Active);

    public int ErrorCount => Torrents.Count(item => item.Status is TorrentStatus.Retrying or TorrentStatus.Refused);

    public int StoppedCount => Torrents.Count(item => item.Status == TorrentStatus.Stopped);

    public string TotalUploadText => "↑ " + ByteSize.Format(Torrents.Sum(item => item.CurrentUploadRate)) + "/s";

    public string TotalDownloadText => "↓ " + ByteSize.Format(Torrents.Sum(item => item.CurrentDownloadRate)) + "/s";

    [ObservableProperty]
    public partial TorrentFilter Filter { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    partial void OnFilterChanged(TorrentFilter value) => RefreshView();

    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(EmptyViewText));
        RefreshView();
    }

    public static IReadOnlyList<string> StopOptions => TorrentItemViewModel.StopOptions;

    public bool HasTorrents => Torrents.Count > 0;

    public bool HasSelection => Selected is not null;

    public string AnnounceLabel => Selected?.AnnounceLabel ?? "Announce now";

    public string AnnounceCountdown => Selected?.AnnounceCountdown ?? string.Empty;

    public string TotalUploadedText =>
        $"Sent this session {ByteSize.Format(Torrents.Sum(item => item.IsRunning ? item.Snapshot?.Uploaded ?? 0 : 0))}  ·  all time {ByteSize.Format(Torrents.Sum(item => item.AllTimeUploaded))}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial TorrentItemViewModel? Selected { get; set; }

    partial void OnSelectedChanged(TorrentItemViewModel? oldValue, TorrentItemViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnSelectedItemChanged;
        }

        if (newValue is not null)
        {
            newValue.PropertyChanged += OnSelectedItemChanged;
        }

        NotifyCommands();
    }

    [RelayCommand]
    private async Task AddTorrentsAsync()
    {
        foreach (var path in await _dialogs.PickTorrentFilesAsync())
        {
            await AddAsync(path);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task RemoveSelectedAsync()
    {
        if (Selected is not { } item)
        {
            return;
        }

        var message = item.IsRunning
            ? $"{item.Name} is running. It will be stopped and removed from the list."
            : $"{item.Name} will be removed from the list.";
        if (!await _dialogs.ConfirmAsync("Remove this torrent?", message, "Remove"))
        {
            return;
        }

        await item.StopAsync();
        Torrents.Remove(item);
        _library.Delete(item.InfoHash);
        AppLog.Removed(_logger, item.Name);
    }

    [RelayCommand(CanExecute = nameof(CanStartSelected))]
    private void StartSelected() => Selected?.Start();

    [RelayCommand(CanExecute = nameof(CanStopSelected))]
    private async Task StopSelectedAsync()
    {
        if (Selected is { } item)
        {
            await item.StopAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(CanAnnounceSelected))]
    private void AnnounceSelected() => Selected?.AnnounceNow();

    [RelayCommand(CanExecute = nameof(CanStartAll))]
    private void StartAllTorrents()
    {
        foreach (var item in Torrents.Where(item => item.CanStart))
        {
            item.Start();
        }
    }

    [RelayCommand(CanExecute = nameof(CanStopAll))]
    private async Task StopAllTorrentsAsync() =>
        await Task.WhenAll(Torrents.Where(item => item.CanStop).Select(item => item.StopAsync()));

    [RelayCommand(CanExecute = nameof(CanAnnounceAll))]
    private void AnnounceAllTorrents()
    {
        foreach (var item in Torrents.Where(item => item.CanAnnounce))
        {
            item.AnnounceNow();
        }
    }

    [RelayCommand(CanExecute = nameof(HasTorrents))]
    private async Task RemoveAllTorrentsAsync()
    {
        var items = Torrents.ToList();
        if (items.Count == 0
            || !await _dialogs.ConfirmAsync("Remove all torrents?", $"The {items.Count} torrents will be stopped and removed from the list.", "Remove all"))
        {
            return;
        }

        await Task.WhenAll(items.Select(item => item.StopAsync()));
        foreach (var item in items)
        {
            Torrents.Remove(item);
            _library.Delete(item.InfoHash);
        }

        AppLog.RemovedMany(_logger, items.Count);
    }

    [RelayCommand(CanExecute = nameof(HasTorrents))]
    private void OrderTorrent(string? what)
    {
        var sorted = what switch
        {
            "nameaz" => Torrents.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            "nameza" => Torrents.OrderByDescending(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            "status" => Torrents.OrderBy(t => t.Status).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            _ => null
        };

        if (sorted is null)
        {
            return;
        }

        for (var i = 0; i < sorted.Count; i++)
        {
            var currentItem = sorted[i];
            if (!ReferenceEquals(Torrents[i], currentItem))
            {
                var from = Torrents.IndexOf(currentItem);
                Torrents.Move(from, i);
            }
        }
    }

    private bool CanAnnounceAll() => Torrents.Any(item => item.CanAnnounce);

    private bool CanStartAll() => Torrents.Any(item => item.CanStart);

    private bool CanStopAll() => Torrents.Any(item => item.CanStop);

    private bool CanStartSelected() => Selected is { CanStart: true };

    private bool CanStopSelected() => Selected is { CanStop: true };

    private bool CanAnnounceSelected() => Selected is { CanAnnounce: true };

    public async Task AddAsync(string path)
    {
        try
        {
            var torrent = _library.Import(path);
            if (Torrents.FirstOrDefault(item => item.InfoHash == torrent.InfoHashHex) is { } existing)
            {
                AppLog.AlreadyInList(_logger, torrent.Name);
                if (!Matches(existing))
                {
                    Filter = TorrentFilter.All;
                    SearchText = string.Empty;
                    RefreshView();
                }

                Selected = existing;
                return;
            }

            var defaults = _settings.Current;
            var item = CreateItem(torrent, new TorrentEntry
            {
                InfoHash = torrent.InfoHashHex,
                ClientName = defaults.ClientName,
                UploadRateKiB = defaults.UploadRateKiB,
                DownloadRateKiB = defaults.DownloadRateKiB,
            });
            if (!Matches(item))
            {
                Filter = TorrentFilter.All;
                SearchText = string.Empty;
            }

            Torrents.Add(item);
            Selected = item;
            AppLog.Added(_logger, torrent.Name, torrent.InfoHashHex);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogError("Could not open {Path}: {Message}", path, ex.Message);
            await _dialogs.ShowErrorAsync("Cannot open torrent", $"{Path.GetFileName(path)}\n\n{ex.Message}");
        }
    }

    /// <summary>Stops every session, giving each tracker a chance to receive the "stopped" event.</summary>
    public async Task StopAllAsync()
    {
        var stopping = Task.WhenAll(Torrents.Select(item => item.StopAsync(resumeNextTime: true)));
        if (await Task.WhenAny(stopping, Task.Delay(StopTimeout)) != stopping)
        {
            _logger.LogWarning("Some torrents did not stop within {Seconds} seconds.", StopTimeout.TotalSeconds);
        }

        // Observed here so a late failure is logged instead of reported as a crash.
        _ = stopping.ContinueWith(
            task => _logger.LogWarning("A torrent could not be stopped cleanly: {Message}", task.Exception?.GetBaseException().Message),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
        SaveNow();
    }

    /// <summary>Copies the name, the info hash or the tracker address of the selected torrent.</summary>
    [RelayCommand]
    private void CopySelected(string? what)
    {
        if (Selected is not { } item)
        {
            return;
        }

        var text = what switch
        {
            "hash" => item.InfoHash,
            "tracker" => item.Tracker,
            _ => item.Name,
        };
        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(text);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
    }

    /// <summary>Raised when a torrent stops by itself: refused by its tracker, or its stop condition met.</summary>
    public event Action<TorrentItemViewModel, SessionSnapshot>? TorrentEnded;

    /// <summary>Starts again the torrents that were running when RatioMaster last closed, when the settings ask for it.</summary>
    public void ResumeRunning()
    {
        if (!_settings.Current.ResumeTorrentsOnStart)
        {
            return;
        }

        var resumed = 0;
        foreach (var item in Torrents.Where(item => item.WasRunning).ToList())
        {
            item.Start();
            resumed++;
        }

        if (resumed > 0)
        {
            AppLog.Resumed(_logger, resumed);
        }
    }

    private TorrentItemViewModel CreateItem(TorrentMetadata torrent, TorrentEntry entry)
    {
        var item = new TorrentItemViewModel(torrent, entry, _factory, _memoryReader, _catalog, _logger);
        item.OptionsChanged += ScheduleSave;
        item.RunEnded += (ended, snapshot) => TorrentEnded?.Invoke(ended, snapshot);
        item.PropertyChanged += (_, e) =>
        {
            // The state of a torrent changes everything (empty name); otherwise only the announce can become possible.
            if (string.IsNullOrEmpty(e.PropertyName))
            {
                StartAllTorrentsCommand.NotifyCanExecuteChanged();
                StopAllTorrentsCommand.NotifyCanExecuteChanged();
                AnnounceAllTorrentsCommand.NotifyCanExecuteChanged();
                OrderTorrentCommand.NotifyCanExecuteChanged();
            }
            else if (e.PropertyName == nameof(TorrentItemViewModel.CanAnnounce))
            {
                AnnounceAllTorrentsCommand.NotifyCanExecuteChanged();
            }
        };
        return item;
    }

    private void OnSelectedItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName == nameof(TorrentItemViewModel.AnnounceCountdown))
        {
            NotifyCommands();
        }
    }

    private bool Matches(TorrentItemViewModel item) =>
        (Filter switch
        {
            TorrentFilter.Active => item.Status == TorrentStatus.Active,
            TorrentFilter.Errors => item.Status is TorrentStatus.Retrying or TorrentStatus.Refused,
            TorrentFilter.Stopped => item.Status == TorrentStatus.Stopped,
            _ => true,
        })
        && (string.IsNullOrWhiteSpace(SearchText) || item.Name.Contains(SearchText.Trim(), StringComparison.CurrentCultureIgnoreCase));

    /// <summary>Brings the visible list, the counts and the totals up to date, touching only what changed.</summary>
    private void RefreshView()
    {
        var wanted = Torrents.Where(Matches).ToList();
        if (!wanted.SequenceEqual(VisibleTorrents))
        {
            for (var i = VisibleTorrents.Count - 1; i >= 0; i--)
            {
                if (!wanted.Contains(VisibleTorrents[i]))
                {
                    VisibleTorrents.RemoveAt(i);
                }
            }

            for (var i = 0; i < wanted.Count; i++)
            {
                if (i >= VisibleTorrents.Count || !ReferenceEquals(VisibleTorrents[i], wanted[i]))
                {
                    VisibleTorrents.Remove(wanted[i]);
                    VisibleTorrents.Insert(i, wanted[i]);
                }
            }

            OnPropertyChanged(nameof(HasVisibleTorrents));
        }

        if (Selected is null || !VisibleTorrents.Contains(Selected))
        {
            Selected = VisibleTorrents.FirstOrDefault();
        }

        OnPropertyChanged(nameof(ActiveCount));
        OnPropertyChanged(nameof(ErrorCount));
        OnPropertyChanged(nameof(StoppedCount));
        OnPropertyChanged(nameof(TotalUploadText));
        OnPropertyChanged(nameof(TotalDownloadText));
        OnPropertyChanged(nameof(TotalUploadedText));
    }

    private void NotifyCommands()
    {
        StartSelectedCommand.NotifyCanExecuteChanged();
        StopSelectedCommand.NotifyCanExecuteChanged();
        AnnounceSelectedCommand.NotifyCanExecuteChanged();
        RemoveSelectedCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(AnnounceLabel));
        OnPropertyChanged(nameof(AnnounceCountdown));
    }

    /// <summary>Running torrents are saved now and then, so a crash or a Windows shutdown keeps most of their progress.</summary>
    private void SaveProgressIfDue()
    {
        if (DateTime.UtcNow - _lastProgressSave < ProgressSaveInterval)
        {
            return;
        }

        _lastProgressSave = DateTime.UtcNow;
        if (Torrents.Any(item => item.IsRunning))
        {
            SaveNow();
        }
    }

    /// <summary>Saves at once, for example when Windows ends the session.</summary>
    public void SaveNow()
    {
        _saveDelayToken?.Cancel();
        _library.Save(Torrents.Select(item => item.ToEntry()));
    }

    private async void ScheduleSave()
    {
        _saveDelayToken?.Cancel();
        var delay = _saveDelayToken = new CancellationTokenSource();
        try
        {
            await Task.Delay(SaveDelay, delay.Token);
            _library.Save(Torrents.Select(item => item.ToEntry()));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            _logger.LogWarning("Could not save the torrent list: {Message}", ex.Message);
        }
    }
}
