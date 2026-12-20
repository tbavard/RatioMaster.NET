using System.Collections.ObjectModel;
using System.Collections.Specialized;
using RatioMaster.Services;
using Windows.ApplicationModel.DataTransfer;

namespace RatioMaster.ViewModels;

public sealed partial class LogViewModel : ObservableObject
{
    private static readonly string[] LevelChoices = ["All levels", "Warnings and errors"];

    private readonly InMemoryLogStore _store;
    private readonly IDialogService _dialogs;

    public LogViewModel(InMemoryLogStore store, IDialogService dialogs)
    {
        _store = store;
        _dialogs = dialogs;
        foreach (var entry in store.Entries)
        {
            RegisterSource(entry);
        }

        Rebuild();
        store.Entries.CollectionChanged += OnStoreChanged;
    }

    /// <summary>The lines that match the filters.</summary>
    public ObservableCollection<LogEntry> Entries { get; } = [];

    public ObservableCollection<string> SourceOptions { get; } = [LogFilter.AllSources, LogEntry.ApplicationLabel];

    public static string[] LevelOptions => LevelChoices;

    public string CountText => Entries.Count == _store.Entries.Count
        ? $"{Entries.Count} lines"
        : $"{Entries.Count} of {_store.Entries.Count} lines";

    public bool IsEmpty => Entries.Count == 0;

    /// <summary>What the empty list says: nothing logged yet, or nothing matching the filters.</summary>
    public string EmptyText => _store.Entries.Count == 0 ? "Nothing logged yet." : "No log line matches.";

    [ObservableProperty]
    public partial string? SelectedSource { get; set; } = LogFilter.AllSources;

    [ObservableProperty]
    public partial int LevelIndex { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>Keep the newest line in view.</summary>
    [ObservableProperty]
    public partial bool Follow { get; set; } = true;

    partial void OnSelectedSourceChanged(string? value) => Rebuild();

    partial void OnLevelIndexChanged(int value) => Rebuild();

    partial void OnSearchTextChanged(string value) => Rebuild();

    [RelayCommand]
    private void Clear() => _store.Clear();

    /// <summary>Saves the visible lines (those matching the filters) to a text file.</summary>
    [RelayCommand]
    private async Task SaveAsync()
    {
        var path = await _dialogs.PickTextFileToSaveAsync($"RatioMaster log {DateTime.Now:yyyy-MM-dd HHmm}");
        if (path is null)
        {
            return;
        }

        try
        {
            await File.WriteAllLinesAsync(path, Entries.Select(entry => entry.ToString()));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync("Cannot save the log", ex.Message);
        }
    }

    /// <summary>Copies the selected lines, or every visible line when nothing is selected.</summary>
    public void Copy(IReadOnlyCollection<LogEntry> selected)
    {
        var lines = selected.Count > 0 ? selected : Entries;
        var package = new DataPackage();
        package.SetText(string.Join(Environment.NewLine, lines));
        Clipboard.SetContent(package);
    }

    private bool Matches(LogEntry entry) => LogFilter.Matches(entry, SelectedSource, LevelIndex == 1, SearchText);

    private void RegisterSource(LogEntry entry)
    {
        if (entry.IsTorrent && !SourceOptions.Contains(entry.Source))
        {
            SourceOptions.Add(entry.Source);
        }
    }

    private void Rebuild()
    {
        Entries.Clear();
        foreach (var entry in _store.Entries.Where(Matches))
        {
            Entries.Add(entry);
        }

        NotifyCounts();
    }

    private void OnStoreChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                foreach (LogEntry entry in e.NewItems!)
                {
                    RegisterSource(entry);
                    if (Matches(entry))
                    {
                        Entries.Add(entry);
                    }
                }

                break;
            case NotifyCollectionChangedAction.Remove:
                foreach (LogEntry entry in e.OldItems!)
                {
                    Entries.Remove(entry);
                }

                break;
            default:
                Rebuild();
                return;
        }

        NotifyCounts();
    }

    private void NotifyCounts()
    {
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
    }
}
