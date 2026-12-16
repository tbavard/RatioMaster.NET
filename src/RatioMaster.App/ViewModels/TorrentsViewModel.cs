using System.Collections.ObjectModel;
using System.ComponentModel;
using Microsoft.Extensions.Logging;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Torrents;
using RatioMaster.Services;

namespace RatioMaster.ViewModels;

public sealed partial class TorrentsViewModel : ObservableObject
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(10);

    private readonly IDialogService _dialogs;
    private readonly ISettingsService _settings;
    private readonly TorrentLibrary _library;
    private readonly ISessionFactory _factory;
    private readonly IClientMemoryReader _memoryReader;
    private readonly ClientCatalog _catalog;
    private readonly ILogger<TorrentsViewModel> _logger;
    private CancellationTokenSource? _saveDelay;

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
        ClientNames = catalog.Profiles.Select(profile => profile.Name).ToList();

        foreach (var loaded in library.LoadAll())
        {
            Torrents.Add(CreateItem(loaded.Torrent, loaded.Entry));
        }

        Torrents.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasTorrents));
            RemoveAllTorrentsCommand.NotifyCanExecuteChanged();
            StartAllTorrentsCommand.NotifyCanExecuteChanged();
            StopAllTorrentsCommand.NotifyCanExecuteChanged();
            ScheduleSave();
        };
    }

    public ObservableCollection<TorrentItemViewModel> Torrents { get; } = [];

    public IReadOnlyList<string> ClientNames { get; }

    public IReadOnlyList<string> StopOptions => TorrentItemViewModel.StopOptions;

    public bool HasTorrents => Torrents.Count > 0;

    public bool HasSelection => Selected is not null;

    public string AnnounceLabel => Selected?.AnnounceLabel ?? "Announce now";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial TorrentItemViewModel? Selected { get; set; }

    public bool AnyRunning => Torrents.Any(item => item.IsRunning);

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
        _logger.LogInformation("Removed {Name}", item.Name);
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

        _logger.LogInformation("Removed {Count} torrents", items.Count);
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
            if (Torrents.Any(item => item.InfoHash == torrent.InfoHashHex))
            {
                _logger.LogInformation("{Name} is already in the list", torrent.Name);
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
            Torrents.Add(item);
            Selected = item;
            _logger.LogInformation("Added {Name} ({Hash})", torrent.Name, torrent.InfoHashHex);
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
        var stopping = Task.WhenAll(Torrents.Select(item => item.StopAsync()));
        try
        {
            await Task.WhenAny(stopping, Task.Delay(StopTimeout));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogWarning("A session could not be stopped cleanly: {Message}", ex.Message);
        }
        _saveDelay?.Cancel();
        _library.Save(Torrents.Select(item => item.ToEntry()));
    }

    private TorrentItemViewModel CreateItem(TorrentMetadata torrent, TorrentEntry entry)
    {
        var item = new TorrentItemViewModel(torrent, entry, _factory, _memoryReader, _catalog, _logger);
        item.OptionsChanged += ScheduleSave;
        item.PropertyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(AnyRunning));
            StartAllTorrentsCommand.NotifyCanExecuteChanged();
            StopAllTorrentsCommand.NotifyCanExecuteChanged();
            AnnounceAllTorrentsCommand.NotifyCanExecuteChanged();
        };
        return item;
    }

    private void OnSelectedItemChanged(object? sender, PropertyChangedEventArgs e) => NotifyCommands();

    private void NotifyCommands()
    {
        StartSelectedCommand.NotifyCanExecuteChanged();
        StopSelectedCommand.NotifyCanExecuteChanged();
        AnnounceSelectedCommand.NotifyCanExecuteChanged();
        RemoveSelectedCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(AnnounceLabel));
    }

    private async void ScheduleSave()
    {
        _saveDelay?.Cancel();
        var delay = _saveDelay = new CancellationTokenSource();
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
