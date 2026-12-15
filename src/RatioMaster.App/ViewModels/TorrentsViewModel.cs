using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;
using RatioMaster.Core.Torrents;
using RatioMaster.Services;

namespace RatioMaster.ViewModels;

public sealed class TorrentItemViewModel(TorrentMetadata torrent, string path)
{
    public TorrentMetadata Torrent { get; } = torrent;

    public string Path { get; } = path;

    public string Name => Torrent.Name;

    public string SizeText => ByteSize.Format(Torrent.TotalLength);

    public string TrackerHost => Torrent.Announce.Host;

    public string Details => $"{SizeText}  ·  {Torrent.Files.Count} file(s)  ·  {TrackerHost}";

    public string Status => "Ready";
}

public sealed partial class TorrentsViewModel : ObservableObject
{
    private readonly IDialogService _dialogs;
    private readonly ILogger<TorrentsViewModel> _logger;

    public TorrentsViewModel(IDialogService dialogs, ILogger<TorrentsViewModel> logger)
    {
        _dialogs = dialogs;
        _logger = logger;
        Torrents.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasTorrents));
    }

    public ObservableCollection<TorrentItemViewModel> Torrents { get; } = [];

    public bool HasTorrents => Torrents.Count > 0;

    [ObservableProperty]
    public partial TorrentItemViewModel? Selected { get; set; }

    [RelayCommand]
    private async Task AddTorrentsAsync()
    {
        foreach (var path in await _dialogs.PickTorrentFilesAsync())
        {
            await AddAsync(path);
        }
    }

    [RelayCommand]
    private void RemoveSelected()
    {
        if (Selected is { } item)
        {
            Torrents.Remove(item);
            _logger.LogInformation("Removed {Name}", item.Name);
        }
    }

    public async Task AddAsync(string path)
    {
        if (Torrents.Any(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        try
        {
            var torrent = TorrentMetadata.Load(path);
            Torrents.Add(new TorrentItemViewModel(torrent, path));
            _logger.LogInformation("Loaded {Name} ({Hash})", torrent.Name, torrent.InfoHashHex);
        }
        catch (Exception ex) when (ex is TorrentFormatException or IOException or UnauthorizedAccessException)
        {
            _logger.LogError("Could not open {Path}: {Message}", path, ex.Message);
            await _dialogs.ShowErrorAsync("Cannot open torrent", $"{Path.GetFileName(path)}\n\n{ex.Message}");
        }
    }
}
